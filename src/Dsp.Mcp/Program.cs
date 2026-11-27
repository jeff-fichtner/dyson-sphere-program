using System.Globalization;
using System.Text.Json;
using Dsp.Core;
using Dsp.Core.Analysis;
using Dsp.Core.Blueprints;
using Dsp.Core.Game;
using Dsp.Core.Planning;
using Dsp.Extract;
using Dsp.Mcp;
using Dsp.Mcp.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Settings are read before anything else, so a missing or wrong one stops the server at start.
var settings = Settings.FromEnvironment();

switch (args.FirstOrDefault())
{
    case "extract":
        {
            var started = DateTime.UtcNow;
            var data = GameDataStore.ExtractAndSave(settings);
            Console.WriteLine($"Game {data.GameVersion}: {data.Items.Count} items, {data.Recipes.Count} recipes, {data.Techs.Count} techs, {data.Buildings.Count} buildings in {(DateTime.UtcNow - started).TotalSeconds:F1}s");
            Console.WriteLine($"Written to {settings.GameDataFile(data.GameVersion)}");
            return;
        }
    case "inspect" when args.Length > 1:
        {
            var data = GameDataStore.Load(settings);
            foreach (var file in args.Skip(1))
            {
                var report = BlueprintAnalysis.Analyze(BlueprintCodec.Parse(File.ReadAllText(file)), data);
                Console.WriteLine(JsonSerializer.Serialize(report, GameData.Json));
            }
            return;
        }
    case "plan" when args.Length > 2:
        {
            var data = GameDataStore.Load(settings);
            var targets = new List<PlanTarget>();
            for (var i = 1; i + 1 < args.Length; i += 2)
            {
                targets.Add(new PlanTarget(data.FindItem(args[i]).Id, double.Parse(args[i + 1], CultureInfo.InvariantCulture)));
            }
            Console.WriteLine(JsonSerializer.Serialize(new ProductionPlanner(data).Make(targets), GameData.Json));
            return;
        }
    case null:
        break;
    default:
        Console.Error.WriteLine($"Unknown command \"{args[0]}\". Run with no arguments to serve MCP over stdio, or: extract | inspect <file>... | plan <item> <per minute>...");
        Environment.Exit(2);
        break;
}

var builder = Host.CreateApplicationBuilder(args);

// Standard output carries the protocol, so every log line goes to standard error.
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton<GameContext>();
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<BlueprintTools>(GameData.Json)
    .WithTools<GameTools>(GameData.Json)
    .WithTools<BuilderTools>(GameData.Json);

await builder.Build().RunAsync();
