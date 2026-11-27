using Dsp.Core.Saves;

namespace Dsp.Real.Tests;

public class SaveTests
{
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
        var reader = Dsp.Extract.SaveProgressReader.For(Machine.Settings.Install, data.AchievementData);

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
        Assert.NotEmpty(progress.Production);
        Assert.All(progress.Production.Values, f => Assert.All(f.Made.Concat(f.Used), n => Assert.True(n >= 0)));
        // Each window holds at most what was made in all.
        Assert.All(progress.Production.Values, f => Assert.All(f.Made.Take(6), n => Assert.True(n <= f.Made[6])));
    }

    [Fact]
    public void ReadingProgress_ChangesNothing()
    {
        var data = Machine.Fresh;
        var reader = Dsp.Extract.SaveProgressReader.For(Machine.Settings.Install, data.AchievementData);
        var before = Directory.EnumerateFiles(Machine.Settings.Saves).ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)));

        foreach (var path in before.Keys.Where(p => p.EndsWith(".dsv", StringComparison.Ordinal)))
        {
            reader.Read(path);
        }

        Assert.Equal(before, Directory.EnumerateFiles(Machine.Settings.Saves).ToDictionary(f => f, f => (new FileInfo(f).Length, File.GetLastWriteTimeUtc(f))));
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
