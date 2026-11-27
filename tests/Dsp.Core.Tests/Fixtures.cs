using Dsp.Core.Blueprints;
using Dsp.Core.Game;

namespace Dsp.Core.Tests;

/// <summary>
/// Game data for unit tests: the items, recipes and buildings of game build 0.10.35.29151, as the
/// extractor wrote them (descriptions and unrelated research left out).
/// </summary>
internal static class Fixtures
{
    private static readonly Lazy<GameData> LazyData = new(() =>
        GameData.Load(Path.Combine(AppContext.BaseDirectory, "fixtures", "game-data.json")));

    public static GameData Data => LazyData.Value;

    public static Blueprint Library(string relativePath)
    {
        return BlueprintCodec.Parse(File.ReadAllText(Path.Combine(Repo.Library, relativePath)));
    }
}
