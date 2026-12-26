using UnityEngine;

namespace Dsp.GameCode;

/// <summary>A save, loaded by the game's own code. The game keeps one game at a time, so opening one drops the one before.</summary>
internal sealed class LoadedGame
{
    /// <summary>The file's head, up to where the game's own data starts.</summary>
    private readonly byte[] _head;

    private LoadedGame(byte[] head, GameData data)
    {
        _head = head;
        Data = data;
    }

    public GameData Data { get; }

    public static LoadedGame Open(string path)
    {
        using var stream = new WholeReads(path);
        using var reader = new BinaryReader(stream);
        SkipHead(reader);
        var head = new byte[stream.Position];
        stream.Position = 0;
        stream.ReadExactly(head);
        var main = (GameMain)UnityObjects.AddPart(new GameObject("Game"), typeof(GameMain));
        Hidden.Set(typeof(GameMain), null, nameof(GameMain.instance), main);
        GameMain.data = new GameData();
        GameMain.data.Import(reader);
        return stream.Position == stream.Length
            ? new LoadedGame(head, GameMain.data)
            : throw new InvalidDataException($"The game's code read {Path.GetFileName(path)} up to byte {stream.Position} of {stream.Length}");
    }

    /// <summary>Writes the game as it is now to a new file, as the game writes a save.</summary>
    public void Write(string path)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 20);
        using var writer = new BinaryWriter(stream);
        writer.Write(_head);
        Data.Export(writer);
        writer.Flush();
        var length = stream.Length;
        stream.Position = Core.Saves.SaveHeaderReader.SizeOffset;
        writer.Write(length);
    }

    /// <summary>Goes over the head as the game does when it loads a save.</summary>
    private static void SkipHead(BinaryReader reader)
    {
        reader.BaseStream.Position = Core.Saves.SaveHeaderReader.SizeOffset + sizeof(long);
        var version = reader.ReadInt32();
        if (version is < 5 or > 8)
        {
            throw new InvalidDataException($"The save's head is of version {version}; this program knows versions 5 to 8");
        }
        var modes = version switch
        {
            8 => 3,
            7 => 2,
            _ => 0,
        };
        var gameVersion = (version >= 6 ? 4 : 3) * sizeof(int);
        reader.BaseStream.Position += modes + gameVersion + (2 * sizeof(long));
        var picture = reader.ReadInt32();
        reader.BaseStream.Position += picture;
        AccountData.NULL.Import(reader);
        reader.ReadUInt64();
    }
}
