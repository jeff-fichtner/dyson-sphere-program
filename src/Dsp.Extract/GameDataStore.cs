using Dsp.Core;
using Dsp.Core.Game;

namespace Dsp.Extract;

/// <summary>
/// The game data for the installed build: read from its file when it has been extracted,
/// extracted from the game (and written) when it has not. Servers share the file, so one at a time
/// reads or writes it: a server that finds another extracting waits, then reads what it wrote.
/// </summary>
public static class GameDataStore
{
    private const int SharingViolation = unchecked((int)0x80070020);

    public static GameData Load(Settings settings)
    {
        return Load(settings, version => Extract(settings, version));
    }

    internal static GameData Load(Settings settings, Func<string, GameData> extract)
    {
        var version = settings.InstalledGameVersion();
        var path = settings.GameDataFile(version);
        using var turn = WaitForTurn(path);
        return File.Exists(path) && GameData.FormatOf(path) == GameData.CurrentFormat
            ? GameData.Load(path)
            : ExtractAndSave(path, version, extract);
    }

    public static GameData ExtractAndSave(Settings settings)
    {
        var version = settings.InstalledGameVersion();
        var path = settings.GameDataFile(version);
        using var turn = WaitForTurn(path);
        return ExtractAndSave(path, version, v => Extract(settings, v));
    }

    private static GameData ExtractAndSave(string path, string version, Func<string, GameData> extract)
    {
        var data = extract(version);
        data.Save(path);
        return data;
    }

    /// <summary>
    /// Holds a lock file beside the data file until disposed. Windows lets go of it when the process
    /// ends, however it ends, so the file left behind blocks nobody.
    /// </summary>
    private static FileStream WaitForTurn(string path)
    {
        while (true)
        {
            try
            {
                return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex) when (ex.HResult == SharingViolation)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static GameData Extract(Settings settings, string version)
    {
        return new GameDataExtractor(settings.Install).Extract(version);
    }
}
