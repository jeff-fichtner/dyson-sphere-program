using Dsp.Core;
using Dsp.Core.Game;

namespace Dsp.Extract;

/// <summary>
/// The game data for the installed build: read from its file when it has been extracted,
/// extracted from the game (and written) when it has not.
/// </summary>
public static class GameDataStore
{
    public static GameData Load(Settings settings)
    {
        var version = settings.InstalledGameVersion();
        var path = settings.GameDataFile(version);
        if (File.Exists(path))
        {
            var cached = GameData.Load(path);
            if (cached.Format == GameData.CurrentFormat)
            {
                return cached;
            }
        }
        return ExtractAndSave(settings);
    }

    public static GameData ExtractAndSave(Settings settings)
    {
        var version = settings.InstalledGameVersion();
        var data = new GameDataExtractor(settings.Install).Extract(version);
        data.Save(settings.GameDataFile(version));
        return data;
    }
}
