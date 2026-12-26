using Dsp.Core.Game;
using Dsp.Extract;
using Dsp.Mcp;

namespace Dsp.Core.Tests;

/// <summary>The game data file as several servers share it, in a folder standing in for the install and the data.</summary>
public sealed class GameDataStoreTests : IDisposable
{
    private const string Version = "0.10.35.29151";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("dsp-store-");
    private readonly Settings _settings;

    public GameDataStoreTests()
    {
        _settings = new Settings
        {
            Install = _folder.FullName,
            GameBlueprints = _folder.FullName,
            RepoBlueprints = _folder.FullName,
            GameData = _folder.FullName,
            Saves = _folder.FullName,
            EditedSaves = _folder.FullName,
        };
        _folder.CreateSubdirectory("Updates");
        File.WriteAllText(Path.Combine(_folder.FullName, "Updates", "Versions.txt"), $"{Version},2026-01-01");
    }

    public void Dispose()
    {
        _folder.Delete(recursive: true);
    }

    [Fact]
    public async Task ALoadWhileAnotherExtracts_WaitsAndReadsWhatItWrote()
    {
        var cancel = TestContext.Current.CancellationToken;
        using var extracting = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        var extractions = 0;
        GameData Extract(string version)
        {
            Interlocked.Increment(ref extractions);
            extracting.Set();
            finish.Wait(cancel);
            return Extracted(version);
        }

        var first = Task.Run(() => GameDataStore.Load(_settings, Extract), cancel);
        extracting.Wait(cancel);
        var second = Task.Run(() => GameDataStore.Load(_settings, Extract), cancel);
        await Task.WhenAny(second, Task.Delay(300, cancel));
        finish.Set();
        var loaded = await Task.WhenAll(first, second);

        Assert.Equal(1, extractions);
        Assert.All(loaded, d => Assert.Equal(Version, d.GameVersion));
    }

    [Fact]
    public void AfterALoadThatFailed_TheDataIsLoadedAgain()
    {
        var path = _settings.GameDataFile(Version);
        File.WriteAllText(path, "{");
        var context = new GameContext(_settings);
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => context.Data);

        Extracted(Version).Save(path);

        Assert.Equal(Version, context.Data.GameVersion);
    }

    private static GameData Extracted(string version)
    {
        return new GameData
        {
            GameVersion = version,
            Format = GameData.CurrentFormat,
            Items = [],
            Recipes = [],
            Techs = [],
            Buildings = [],
            AchievementData = [],
            Veins = [],
        };
    }
}
