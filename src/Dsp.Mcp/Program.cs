using Dsp.Core;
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
