using Dsp.Core;
using Dsp.Core.Game;
using Dsp.Core.Saves;
using Dsp.Extract;

namespace Dsp.Real.Tests;

/// <summary>This machine's game, blueprints and game data, from the settings check.ps1 loads out of .env.</summary>
internal static class Machine
{
    private static readonly Lazy<Settings> LazySettings = new(Settings.FromEnvironment);
    private static readonly Lazy<GameData> LazyFresh = new(ExtractFresh);
    private static readonly Lazy<string> LazySaveWithMachines = new(FindSaveWithMachines);

    public static Settings Settings => LazySettings.Value;

    /// <summary>Game data extracted for this test run, into a temporary folder.</summary>
    public static GameData Fresh => LazyFresh.Value;

    /// <summary>
    /// The path of the newest complete save whose factories have machines on recipes. The newest
    /// save itself may be of a game that has only just started, with nothing built in it.
    /// </summary>
    public static string SaveWithMachines => LazySaveWithMachines.Value;

    private static string FindSaveWithMachines()
    {
        var reader = SaveProgressReader.For(Settings.Install, Fresh);
        return Directory.EnumerateFiles(Settings.Saves, "*.dsv")
            .Where(p => SaveHeaderReader.Read(p).Complete)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .First(p => reader.Read(p, withFactories: true).Built!.Any(f => f.Machines.Any(m => m.RecipeId > 0)));
    }

    private static GameData ExtractFresh()
    {
        return new GameDataExtractor(Settings.Install).Extract(Settings.InstalledGameVersion());
    }
}
