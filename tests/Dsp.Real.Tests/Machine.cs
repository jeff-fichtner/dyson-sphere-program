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
    private static readonly Lazy<string> LazySaveWithEveryKind = new(FindSaveWithEveryKind);

    public static Settings Settings => LazySettings.Value;

    /// <summary>Game data extracted for this test run, into a temporary folder.</summary>
    public static GameData Fresh => LazyFresh.Value;

    /// <summary>
    /// The path of the newest complete save whose factories have machines on recipes. The newest
    /// save itself may be of a game that has only just started, with nothing built in it.
    /// </summary>
    public static string SaveWithMachines => LazySaveWithMachines.Value;

    /// <summary>The smallest complete save with a building of every kind an edit works on, holding something.</summary>
    public static string SaveWithEveryKind => LazySaveWithEveryKind.Value;

    /// <summary>For an editor whose edits don't need the game's code: using it fails the test.</summary>
    public static IGameCode NoGameCode()
    {
        throw new InvalidOperationException("This edit shouldn't need the game's own code");
    }

    private static string FindSaveWithEveryKind()
    {
        var inspector = new SaveInspector(SaveProgressReader.For(Settings.Install, Fresh), Fresh);
        Func<BuildingView, bool>[] kinds =
        [
            b => b.Building == "Storage Tank" && b.Holds!.Count == 1,
            b => b.StationSlots?.Any(s => s.Item != "none" && s.Count > 1 && s.Limit >= 1000) == true,
            b => b.Researching == true,
            b => b.Slots > 2 && b.BlockedSlots == 0 && b.Holds!.Count == 1,
            b => b.Building.StartsWith("Sorter", StringComparison.Ordinal) && b.Filter == "none",
        ];
        return Directory.EnumerateFiles(Settings.Saves, "*.dsv")
            .Where(p => SaveHeaderReader.Read(p).Complete)
            .OrderBy(p => new FileInfo(p).Length)
            .First(p =>
            {
                var buildings = inspector.Save(p).Planets
                    .SelectMany(planet => inspector.Buildings(p, planet.Planet, null, null))
                    .ToList();
                return kinds.All(buildings.Any);
            });
    }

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
