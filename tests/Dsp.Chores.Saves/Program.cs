using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Dsp.Chores;
using Dsp.Core.Tests.Chores;
using Dsp.Extract;

// What each chore would place at each save given, and whether the game agrees. Arguments: the game's folder, the mod's DLL, then
// saves (copies: they are only read). The tool plans, the game's own check judges, the game's own code builds the plan, and what
// then stands is looked at: the veins each miner has, and whether everything is on a grid that has power.
Console.OutputEncoding = System.Text.Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var words = args.ToList();
// Every patch on the planet the player is on, instead of the three nearest.
var all = words.Remove("--all");
var texts = words.Remove("--text");
// Writes what the mod read, for the unit tests: at the nearest patch, at the farthest building, and of the sky.
string? records = null;
var option = words.IndexOf("--facts");
if (option >= 0)
{
    records = words[option + 1];
    words.RemoveRange(option, 2);
    Directory.CreateDirectory(records);
}
if (words.Count < 3)
{
    Console.Error.WriteLine("Usage: Dsp.Chores.Saves [--all] [--text] [--facts <folder>] <game folder> <Dsp.Chores.Mod.dll> <save>...");
    return 1;
}

var host = GameCode.For(words[0]);
var parts = host.GetType().Assembly;
var context = AssemblyLoadContext.GetLoadContext(parts)!;
var open = parts.GetType("Dsp.GameCode.LoadedGame")!.GetMethod("Open")!;
var mod = context.LoadFromAssemblyPath(Path.GetFullPath(words[1]));
var game = context.LoadFromAssemblyName(new AssemblyName("Assembly-CSharp"));
game.GetType("DeepProfiler")!.GetField("watchEnabled")!.SetValue(null, false);
// Outside the game the buildings' models aren't loaded, and with them the height that the ejectors' rule goes by.
var heights = JsonSerializer.Deserialize<Dictionary<int, float>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "heights.json")))!;

var failed = false;
foreach (var save in words.Skip(2))
{
    Console.WriteLine($"## {Path.GetFileNameWithoutExtension(save)}");
    // Building changes the game that is loaded, so each chore gets the save afresh.
    foreach (var chore in new[] { "Miners", "Turrets", "Launchers", "Receivers" })
    {
        var loaded = open.Invoke(null, [save])!;
        dynamic data = loaded.GetType().GetProperty("Data")!.GetValue(loaded)!;
        if (data.localPlanet == null)
        {
            Console.WriteLine("  in space");
            break;
        }
        dynamic items = game.GetType("LDB")!.GetProperty("items")!.GetValue(null)!;
        foreach (var (item, height) in heights)
        {
            items.Select(item).prefabDesc.cullingHeight = height;
        }
        var bench = new Bench(parts, mod, game, data);
        failed |= !bench.Run(chore, all, texts, records == null ? null : Path.Combine(records, $"{chore.ToLowerInvariant()}.json"));
        if (chore == "Launchers")
        {
            var check = new SkyCheck(mod, game, data);
            failed |= !check.Run();
            if (records != null)
            {
                var file = Path.Combine(records, "launchers.json");
                var sky = Recorded.Read(file);
                // The machines of the planet the player is on: the others have a sky of their own.
                sky.Machines = check.Seen.TryGetValue((int)data.localPlanet.id, out var seen) ? seen : [];
                sky.Write(file);
            }
        }
    }
}
return failed ? 1 : 0;
