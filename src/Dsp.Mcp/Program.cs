using System.Text.Json;
using Dsp.Core;
using Dsp.Core.Analysis;
using Dsp.Core.Blueprints;
using Dsp.Core.Game;
using Dsp.Extract;

var settings = Settings.FromEnvironment();

if (args.Length > 0 && args[0] == "extract")
{
    var started = DateTime.UtcNow;
    var data = GameDataStore.ExtractAndSave(settings);
    Console.WriteLine($"Game {data.GameVersion}: {data.Items.Count} items, {data.Recipes.Count} recipes, {data.Techs.Count} techs, {data.Buildings.Count} buildings in {(DateTime.UtcNow - started).TotalSeconds:F1}s");
    Console.WriteLine($"Written to {settings.GameDataFile(data.GameVersion)}");
    return;
}

if (args.Length > 1 && args[0] == "inspect")
{
    var data = GameDataStore.Load(settings);
    foreach (var file in args.Skip(1))
    {
        var report = BlueprintAnalysis.Analyze(BlueprintCodec.Parse(File.ReadAllText(file)), data);
        Console.WriteLine(JsonSerializer.Serialize(report, GameData.Json));
    }
    return;
}
