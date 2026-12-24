using System.Text;

namespace Dsp.Core.Saves;

/// <summary>
/// Reads the start of a save (.dsv) the way the game's own save list does: the header, then the
/// galaxy description, without reading the world. Account fields are read past and never kept.
/// </summary>
public static class SaveHeaderReader
{
    private const string Magic = "VFSAVE";

    /// <summary>Where a save records its own size, right after the text it starts with.</summary>
    public const int SizeOffset = 6;

    public static SaveHeader Read(string path)
    {
        return Read(path, out _, withScreenshot: false);
    }

    /// <summary>The header, with the save's screenshot (a PNG), or null when it has none.</summary>
    public static SaveHeader ReadWithScreenshot(string path, out byte[]? screenshot)
    {
        return Read(path, out screenshot, withScreenshot: true);
    }

    private static SaveHeader Read(string path, out byte[]? screenshot, bool withScreenshot)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var r = new BinaryReader(stream, Encoding.UTF8);
        return Read(r, path, out screenshot, withScreenshot);
    }

    /// <summary>
    /// Reads a save's header and galaxy description from an open reader at the file's start, and
    /// leaves the reader just past the galaxy description (at the game tick).
    /// </summary>
    public static SaveHeader Read(BinaryReader r, string path, out byte[]? screenshot, bool withScreenshot)
    {
        screenshot = null;
        var stream = r.BaseStream;
        var magic = new string(r.ReadChars(Magic.Length));
        if (magic != Magic)
        {
            throw new InvalidDataException($"{path} is not a Dyson Sphere Program save (it doesn't start with {Magic})");
        }
        var recordedSize = r.ReadInt64();
        var headerVersion = r.ReadInt32();
        if (headerVersion < 1)
        {
            throw new InvalidDataException($"{path} has header version {headerVersion}");
        }
        var sandbox = false;
        var peaceful = true;
        if (headerVersion >= 7)
        {
            sandbox = r.ReadBoolean();
            peaceful = r.ReadBoolean();
        }
        if (headerVersion >= 8)
        {
            // Whether the environment does damage.
            r.ReadBoolean();
        }
        var major = r.ReadInt32();
        var minor = r.ReadInt32();
        var release = r.ReadInt32();
        var build = headerVersion >= 6 ? r.ReadInt32() : 0;
        var gameTick = r.ReadInt64();
        var savedTicks = r.ReadInt64();
        var savedAt = DateTime.SpecifyKind(new DateTime(savedTicks), headerVersion >= 6 ? DateTimeKind.Utc : DateTimeKind.Local);
        var imageLength = r.ReadInt32();
        if (imageLength > 0)
        {
            if (withScreenshot)
            {
                screenshot = r.ReadBytes(imageLength);
            }
            else
            {
                stream.Seek(imageLength, SeekOrigin.Current);
            }
        }
        GalaxyDescription? galaxy = null;
        if (headerVersion >= 5)
        {
            SkipAccount(r);
            r.ReadUInt64();
            galaxy = ReadGalaxy(r);
        }
        return new SaveHeader
        {
            Name = System.IO.Path.GetFileNameWithoutExtension(path),
            Path = path,
            SizeBytes = stream.Length,
            Complete = recordedSize == stream.Length,
            HeaderVersion = headerVersion,
            GameVersion = $"{major}.{minor}.{release}.{build}",
            PlayTime = TimeSpan.FromSeconds(gameTick / 60.0),
            SavedAt = savedAt,
            Sandbox = sandbox,
            Peaceful = peaceful,
            ScreenshotBytes = Math.Max(0, imageLength),
            Galaxy = galaxy,
        };
    }

    /// <summary>The account that saved the game: a version, platform, user id and name, none of them kept.</summary>
    private static void SkipAccount(BinaryReader r)
    {
        r.ReadInt32();
        r.ReadInt32();
        r.ReadUInt64();
        r.ReadString();
    }

    private static GalaxyDescription ReadGalaxy(BinaryReader r)
    {
        var dataVersion = r.ReadInt32();
        var patch = 0;
        if (dataVersion >= 4)
        {
            patch = r.ReadInt32();
        }
        if (dataVersion >= 3)
        {
            SkipAccount(r);
        }
        r.ReadString();

        var version = r.ReadInt32();
        var createdAt = version >= 3 ? new DateTime(r.ReadInt64()) : new DateTime(2021, 1, 21, 6, 58, 30);
        var createdWith = "0.0.0.0";
        if (version >= 6)
        {
            createdWith = $"{r.ReadInt32()}.{r.ReadInt32()}.{r.ReadInt32()}.{r.ReadInt32()}";
        }
        else if (version >= 5)
        {
            createdWith = $"0.0.0.{r.ReadInt32()}";
        }
        r.ReadInt32();
        var seed = r.ReadInt32();
        var stars = r.ReadInt32();
        if (version >= 10)
        {
            r.ReadInt32();
        }
        r.ReadInt32();
        var resources = version >= 2 ? r.ReadSingle() : 1f;
        if (version >= 1)
        {
            var themes = r.ReadInt32();
            for (var i = 0; i < themes; i++)
            {
                r.ReadInt32();
            }
        }
        if (version >= 4)
        {
            r.ReadBoolean();
        }
        if (version >= 7)
        {
            r.ReadBoolean();
            r.ReadBoolean();
        }
        CombatDescription? combat = null;
        if (version >= 8)
        {
            r.ReadInt32();
            combat = new CombatDescription(
                Round(r.ReadSingle()), Round(r.ReadSingle()), Round(r.ReadSingle()), Round(r.ReadSingle()), Round(r.ReadSingle()),
                Round(r.ReadSingle()), Round(r.ReadSingle()), Round(r.ReadSingle()), Round(r.ReadSingle()));
        }
        int? goal = version >= 9 ? r.ReadInt32() : null;
        if (version >= 11)
        {
            // Two settings about damage from the environment.
            r.ReadBoolean();
            r.ReadBoolean();
        }
        return new GalaxyDescription
        {
            CreatedAt = DateTime.SpecifyKind(createdAt, DateTimeKind.Utc),
            CreatedWithVersion = createdWith,
            Seed = seed,
            StarCount = stars,
            ResourceMultiplier = Round(resources),
            Combat = combat,
            GoalLevel = goal,
            DataPatch = patch,
            DataVersion = dataVersion,
        };
    }

    private static double Round(float value)
    {
        return Math.Round(value, 4);
    }
}
