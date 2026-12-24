using Dsp.Core.Blueprints;
using Dsp.Core.Game;
using Dsp.Extract;

namespace Dsp.Real.Tests;

public class GameDataTests
{
    private static GameData Data => Machine.Fresh;

    [Fact]
    public void InstalledVersion_LooksLikeAGameBuild()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", Machine.Settings.InstalledGameVersion());
    }

    [Fact]
    public void Tables_HoldTheWholeGame()
    {
        Assert.True(Data.Items.Count > 150, $"{Data.Items.Count} items");
        Assert.True(Data.Recipes.Count > 140, $"{Data.Recipes.Count} recipes");
        Assert.True(Data.Techs.Count > 200, $"{Data.Techs.Count} techs");
        Assert.True(Data.Buildings.Count > 50, $"{Data.Buildings.Count} buildings");
    }

    [Fact]
    public void HashBuckets_ComeFromTheGamesBucketMap()
    {
        Assert.InRange(Data.HashBuckets, 1, 1_000_000);
    }

    [Fact]
    public void Ids_AreUnique()
    {
        Assert.Equal(Data.Items.Count, Data.ItemsById.Count);
        Assert.Equal(Data.Recipes.Count, Data.RecipesById.Count);
        Assert.Equal(Data.Techs.Count, Data.TechsById.Count);
        Assert.Equal(Data.Buildings.Count, Data.BuildingsByModel.Count);
    }

    [Fact]
    public void EveryRecipe_UsesKnownItems()
    {
        foreach (var recipe in Data.Recipes)
        {
            Assert.All(recipe.Inputs.Concat(recipe.Outputs), c => Assert.True(Data.ItemsById.ContainsKey(c.Item), $"{recipe.Name} uses item {c.Item}"));
            Assert.NotEmpty(recipe.Outputs);
        }
    }

    [Fact]
    public void EveryName_IsInEnglish()
    {
        var names = Data.Items.Select(i => i.Name).Concat(Data.Recipes.Select(r => r.Name)).Concat(Data.Buildings.Select(b => b.Name));
        Assert.All(names, n => Assert.DoesNotMatch(@"\p{IsCJKUnifiedIdeographs}", n));
    }

    [Theory]
    [InlineData("Assembling Machine Mk.I", 0.75)]
    [InlineData("Assembling Machine Mk.II", 1.0)]
    [InlineData("Assembling Machine Mk.III", 1.5)]
    [InlineData("Arc Smelter", 1.0)]
    [InlineData("Plane Smelter", 2.0)]
    [InlineData("Chemical Plant", 1.0)]
    public void MachineSpeeds_MatchTheGame(string name, double speed)
    {
        var building = Data.Buildings.Single(b => b.Name == name);

        Assert.Equal(speed, building.Assembler!.Speed);
    }

    [Fact]
    public void Belts_RunAtOneTwoAndFive()
    {
        var speeds = Data.Buildings.Where(b => b.Belt is not null).OrderBy(b => b.ItemId).Select(b => b.Belt!.Speed);

        Assert.Equal([1, 2, 5], speeds);
    }

    [Fact]
    public void CircuitBoard_IsKnownFromTheStart_AndGrapheneIsResearched()
    {
        var circuit = Data.Recipes.Single(r => r.Name == "Circuit Board");
        var graphene = Data.Recipes.Single(r => r.Name == "Graphene");

        Assert.Null(circuit.UnlockedBy);
        Assert.NotNull(graphene.UnlockedBy);
        Assert.Contains(graphene.Id, Data.TechsById[graphene.UnlockedBy!.Value].UnlockRecipes);
    }

    [Fact]
    public void EveryBuildingInTheGamesBlueprints_IsAKnownBuilding()
    {
        var files = Directory.EnumerateFiles(Machine.Settings.GameBlueprints, "*.txt", SearchOption.AllDirectories).ToList();
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var bp = BlueprintCodec.Parse(File.ReadAllText(file));
            Assert.All(bp.Buildings, b =>
            {
                Assert.True(Data.ItemsById.TryGetValue(b.ItemId, out var item), $"{file}: item {b.ItemId}");
                Assert.True(item!.CanBuild, $"{file}: {item.Name} is not a building");
            });
        }
    }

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
