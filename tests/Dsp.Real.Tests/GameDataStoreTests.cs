using Dsp.Extract;

namespace Dsp.Real.Tests;

/// <summary>
/// The game data on file. Extracting it opens the game's files, which another test checks are free, so it runs beside no other test.
/// </summary>
[Collection(LiveSaves.Name)]
public class GameDataStoreTests
{
    [Fact]
    public void Store_ReplacesAFileOfAnOlderFormatAndReadsItsOwnBack()
    {
        var folder = Directory.CreateTempSubdirectory("dsp-data-");
        try
        {
            var settings = new Dsp.Core.Settings
            {
                Install = Machine.Settings.Install,
                GameBlueprints = Machine.Settings.GameBlueprints,
                RepoBlueprints = Machine.Settings.RepoBlueprints,
                GameData = folder.FullName,
                Saves = Machine.Settings.Saves,
                EditedSaves = Machine.Settings.EditedSaves,
            };

            var file = settings.GameDataFile(settings.InstalledGameVersion());
            File.WriteAllText(file, """{ "format": 8, "techs": [{ "id": 1 }] }""");

            var extracted = GameDataStore.Load(settings);
            var written = File.GetLastWriteTimeUtc(file);
            var loaded = GameDataStore.Load(settings);

            Assert.Equal(written, File.GetLastWriteTimeUtc(file));
            Assert.Equal(extracted.Items.Count, loaded.Items.Count);
            Assert.Equal(extracted.Recipes.Select(r => r.UnlockedBy), loaded.Recipes.Select(r => r.UnlockedBy));
            Assert.Equal(extracted.Buildings, loaded.Buildings);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}

public class BlueprintLocationTests
{
    [Fact]
    public void EveryBlueprintOnThisMachine_IsReadable_AndEveryFileIsListed()
    {
        var entries = Dsp.Core.Blueprints.BlueprintLocations.Scan(Machine.Settings.GameBlueprints, Machine.Settings.RepoBlueprints);
        var fileCount = Directory.EnumerateFiles(Machine.Settings.GameBlueprints, "*.txt", SearchOption.AllDirectories).Count()
            + Directory.EnumerateFiles(Machine.Settings.RepoBlueprints, "*.txt", SearchOption.AllDirectories).Count();

        Assert.DoesNotContain(entries, e => e.Status == Dsp.Core.Blueprints.CopyStatus.Unreadable);
        Assert.Equal(fileCount, entries.Sum(e => e.Copies.Count));
    }
}
