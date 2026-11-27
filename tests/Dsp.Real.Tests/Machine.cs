using Dsp.Core;
using Dsp.Core.Game;
using Dsp.Extract;

namespace Dsp.Real.Tests;

/// <summary>This machine's game, blueprints and game data, from the settings check.ps1 loads out of .env.</summary>
internal static class Machine
{
    private static readonly Lazy<Settings> LazySettings = new(Settings.FromEnvironment);
    private static readonly Lazy<GameData> LazyFresh = new(ExtractFresh);

    public static Settings Settings => LazySettings.Value;

    /// <summary>Game data extracted for this test run, into a temporary folder.</summary>
    public static GameData Fresh => LazyFresh.Value;

    private static GameData ExtractFresh()
    {
        return new GameDataExtractor(Settings.Install).Extract(Settings.InstalledGameVersion());
    }
}
