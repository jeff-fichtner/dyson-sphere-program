using Dsp.Core.Saves;

namespace Dsp.Real.Tests;

public class SaveTests
{
    /// <summary>The playing time after which a save is expected to hold a factory. A game's first minutes have nothing built.</summary>
    private static readonly TimeSpan HasBuiltBy = TimeSpan.FromHours(1);

    public static TheoryData<string> Saves()
    {
        var data = new TheoryData<string>();
        foreach (var path in Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(path));
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public void EverySaveOnThisMachine_HasAPlausibleHeader(string file)
    {
        var h = SaveHeaderReader.Read(Path.Combine(Machine.Settings.Saves, file));

        Assert.StartsWith("0.", h.GameVersion, StringComparison.Ordinal);
        Assert.True(h.PlayTime > TimeSpan.Zero);
        Assert.InRange(h.SavedAt, new DateTime(2021, 1, 1), DateTime.UtcNow.AddDays(1));
        Assert.True(h.ScreenshotBytes > 0);
        Assert.NotNull(h.Galaxy);
        Assert.InRange(h.Galaxy.StarCount, 8, 1024);
        Assert.True(h.Galaxy.ResourceMultiplier > 0);
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public void EverySaveOnThisMachine_ReadsAsFarAsItsUnlockedRecipes(string file)
    {
        var data = Machine.Fresh;
        var reader = Dsp.Extract.SaveProgressReader.For(Machine.Settings.Install, data);

        var progress = reader.Read(Path.Combine(Machine.Settings.Saves, file));

        Assert.InRange(progress.RecipesUnlocked.Count, 1, data.Recipes.Count);
        Assert.All(progress.RecipesUnlocked, id => Assert.True(data.RecipesById.ContainsKey(id), $"recipe {id}"));
        Assert.Contains(data.FindRecipe("Iron Ingot").Id, progress.RecipesUnlocked);
        Assert.True(progress.GameTick > 0);
        Assert.InRange(progress.Upgrades.MiningSpeedScale, 1f, 10f);
        Assert.InRange(progress.Upgrades.LabLevel, 1, 100);
        if (progress.Header.Galaxy!.DataVersion >= 13)
        {
            Assert.NotEmpty(progress.ScannedPlanets);
            var veinTypes = data.Veins.Select(v => v.Type).ToHashSet();
            Assert.All(progress.ScannedPlanets.Values.SelectMany(g => g), g => Assert.Contains(g.Type, veinTypes));
            Assert.All(progress.ScannedPlanets.Keys, id => Assert.InRange(id % 100, 1, 99));
        }
        else
        {
            Assert.Empty(progress.ScannedPlanets);
        }
        Assert.True(progress.Factories > 0);
        if (progress.Header.PlayTime > HasBuiltBy)
        {
            Assert.NotEmpty(progress.Production);
        }
        Assert.All(progress.Production.Values, f => Assert.All(f.Made.Concat(f.Used), n => Assert.True(n >= 0)));
        // Each window holds at most what was made in all.
        Assert.All(progress.Production.Values, f => Assert.All(f.Made.Take(6), n => Assert.True(n <= f.Made[6])));
    }

    [Fact]
    public void ReadingProgress_ChangesNothing()
    {
        var data = Machine.Fresh;
        var reader = Dsp.Extract.SaveProgressReader.For(Machine.Settings.Install, data);
        var before = Directory.EnumerateFiles(Machine.Settings.Saves).ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)));

        foreach (var path in before.Keys.Where(p => p.EndsWith(".dsv", StringComparison.Ordinal)))
        {
            reader.Read(path, withFactories: SaveHeaderReader.Read(path).Complete);
        }

        Assert.Equal(before, Directory.EnumerateFiles(Machine.Settings.Saves).ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f))));
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public void EveryCompleteSave_ReadsThroughItsFactories(string file)
    {
        var data = Machine.Fresh;
        var reader = Dsp.Extract.SaveProgressReader.For(Machine.Settings.Install, data);
        var path = Path.Combine(Machine.Settings.Saves, file);
        if (!SaveHeaderReader.Read(path).Complete)
        {
            var ex = Assert.Throws<InvalidDataException>(() => reader.Read(path, withFactories: true));
            Assert.Contains("incomplete", ex.Message, StringComparison.Ordinal);
            return;
        }

        var progress = reader.Read(path, withFactories: true);

        // The reader itself checks the Dyson sphere block after the factories; reaching here means every factory was read whole.
        var built = progress.Built!;
        Assert.Equal(progress.Factories, built.Count);
        Assert.Equal(built.Count, built.Select(f => f.PlanetId).Distinct().Count());
        Assert.All(built, f => Assert.InRange(f.PlanetId % 100, 1, 99));
        if (progress.Header.PlayTime > HasBuiltBy)
        {
            Assert.Contains(built, f => f.Buildings.Count > 0);
        }
        var buildable = data.Items.Where(i => i.CanBuild).Select(i => i.Id).ToHashSet();
        Assert.All(built.SelectMany(f => f.Buildings.Keys.Concat(f.Planned.Keys)), id => Assert.Contains(id, buildable));
        Assert.All(built, f => Assert.All(f.Machines, m =>
        {
            Assert.True(f.Buildings.ContainsKey(m.BuildingItem));
            Assert.True(m.RecipeId == 0 || data.RecipesById.ContainsKey(m.RecipeId), $"recipe {m.RecipeId}");
            Assert.False(m.Researching && m.RecipeId != 0);
        }));
        Assert.All(built, f => Assert.True(f.Machines.Count <= f.Buildings.Values.Sum()));
        // What is carried, stored and held in stations is known items, each a positive count.
        var items = data.ItemsById;
        var holdings = progress.Carried!.Concat(built.SelectMany(f => f.Stored.Concat(f.InStations))).ToList();
        Assert.All(holdings, h => Assert.True(items.ContainsKey(h.Key) && h.Value > 0, $"item {h.Key} × {h.Value}"));
        // Each planet's statistics add up to the save's.
        Assert.All(progress.Production, p => Assert.Equal(p.Value.Made, built.Select(f => f.Production.GetValueOrDefault(p.Key)?.Made ?? new long[7]).Aggregate(new long[7], (s, m) => s.Zip(m, (a, b) => a + b).ToArray())));
        Assert.Equal(progress.Power.Used, built.Select(f => f.Power.Used).Aggregate(new long[7], (s, m) => s.Zip(m, (a, b) => a + b).ToArray()));
    }

    [Fact]
    public void MachinesInASave_AreOnRecipesTheyCanMake()
    {
        var data = Machine.Fresh;

        var progress = Dsp.Extract.SaveProgressReader.For(Machine.Settings.Install, data).Read(Machine.SaveWithMachines, withFactories: true);

        var machines = progress.Built!.SelectMany(f => f.Machines).ToList();
        Assert.Contains(machines, m => m.RecipeId > 0);
        // Every machine set to a recipe is a building that can make it.
        Assert.All(machines.Where(m => m.RecipeId > 0), m =>
        {
            var recipe = data.RecipesById[m.RecipeId];
            var building = data.BuildingsByItem[m.BuildingItem].First();
            var makes = building.Lab is not null ? Dsp.Core.Game.RecipeType.Research : building.Assembler?.RecipeType;
            Assert.Equal(recipe.Type, makes);
        });
    }

    [Fact]
    public void TheNewestSave_IsNoNewerThanTheInstalledGame()
    {
        var newest = Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv").MaxBy(File.GetLastWriteTimeUtc)!;

        var h = SaveHeaderReader.Read(newest);

        Assert.True(Version.Parse(h.GameVersion) <= Version.Parse(Machine.Settings.InstalledGameVersion()));
    }

    [Fact]
    public void ReadingSaves_ChangesNothing()
    {
        var before = Directory.EnumerateFiles(Machine.Settings.Saves).ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)));

        foreach (var path in before.Keys.Where(p => p.EndsWith(".dsv", StringComparison.Ordinal)))
        {
            SaveHeaderReader.ReadWithScreenshot(path, out _);
        }

        Assert.Equal(before, Directory.EnumerateFiles(Machine.Settings.Saves).ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f))));
    }
}
