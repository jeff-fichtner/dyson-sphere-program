using System.Text.Json;
using Dsp.Core;
using Dsp.Core.Analysis;
using Dsp.Core.Blueprints;
using Dsp.Core.Game;
using Dsp.Core.Planning;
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

if (args.Length > 2 && args[0] == "plan")
{
    var data = GameDataStore.Load(settings);
    var targets = new List<PlanTarget>();
    for (var i = 1; i + 1 < args.Length; i += 2)
    {
        targets.Add(new PlanTarget(data.FindItem(args[i]).Id, double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture)));
    }
    Console.WriteLine(JsonSerializer.Serialize(new ProductionPlanner(data).Make(targets), GameData.Json));
    return;
}
