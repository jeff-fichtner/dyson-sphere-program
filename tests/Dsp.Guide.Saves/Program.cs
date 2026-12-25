using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using Dsp.Extract;
using Dsp.Guide;
using Newtonsoft.Json;

// What the guide says at each save given, and what it costs. Arguments: the game's folder, the mod's DLL, then saves
// (copies: they are only read). It also makes sure that looking changed nothing in the game. With --facts <folder> it also writes what it read, for the tests; with --all, every step it found.
Console.OutputEncoding = System.Text.Encoding.UTF8;
var words = args.ToList();
var all = words.Remove("--all");
string? factsFolder = null;
var option = words.IndexOf("--facts");
if (option >= 0)
{
    factsFolder = words[option + 1];
    words.RemoveRange(option, 2);
}
if (words.Count < 3)
{
    Console.Error.WriteLine("Usage: Dsp.Guide.Saves [--all] [--facts <folder>] <game folder> <Dsp.Guide.Mod.dll> <save>...");
    return 1;
}

var host = GameCode.For(words[0]);
var context = AssemblyLoadContext.GetLoadContext(host.GetType().Assembly)!;
var open = host.GetType().Assembly.GetType("Dsp.GameCode.LoadedGame")!.GetMethod("Open")!;
var mod = context.LoadFromAssemblyPath(Path.GetFullPath(words[1]));
var play = Playbook.Load(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(words[1]))!, "playbook.json"));
var book = (Book)mod.GetType("Dsp.Guide.Mod.GameBook")!.GetMethod("Read")!.Invoke(null, null)!;
var judge = new Judge(play, book);
var gameAssembly = context.LoadFromAssemblyName(new AssemblyName("Assembly-CSharp"));
// The game's own timing of its parts, which only a running game has set up.
gameAssembly.GetType("DeepProfiler")!.GetField("watchEnabled")!.SetValue(null, false);
var readerType = mod.GetType("Dsp.Guide.Mod.GameReader")!;

var failed = false;

foreach (var save in words.Skip(2))
{
    var game = open.Invoke(null, [save])!;
    dynamic data = game.GetType().GetProperty("Data")!.GetValue(game)!;
    var tick = (long)gameAssembly.GetType("GameMain")!.GetProperty("gameTick")!.GetValue(null)!;
    data.galaxy.UpdatePoses(tick / 60.0);
    ShareSunlight(data, tick);
    CountAttackers(data);

    // The first writing settles what the game works out as it saves.
    Written(data);
    byte[] before = Written(data);
    var reader = Activator.CreateInstance(readerType, play)!;
    var costs = new List<(double Total, double Worst, int Steps, double Judging)>();
    Facts facts = null!;
    Advice advice = null!;
    for (var round = 0; round < 9; round++)
    {
        var steps = ((IEnumerable<int>)readerType.GetMethod("Read")!.Invoke(reader, [data])!).GetEnumerator();
        var watch = Stopwatch.StartNew();
        double total = 0;
        double worst = 0;
        var count = 0;
        while (true)
        {
            watch.Restart();
            var more = steps.MoveNext();
            var took = watch.Elapsed.TotalMilliseconds;
            total += took;
            worst = Math.Max(worst, took);
            count++;
            if (!more)
            {
                break;
            }
        }
        facts = (Facts)readerType.GetProperty("Latest")!.GetValue(reader)!;
        watch.Restart();
        advice = judge.Choose(facts);
        costs.Add((total, worst, count, watch.Elapsed.TotalMilliseconds));
    }
    // What the game would save now is, byte for byte, what it would have saved before the looks.
    byte[] after = Written(data);
    var changed = !before.SequenceEqual(after);

    Console.WriteLine($"## {Path.GetFileNameWithoutExtension(save)}: {facts.Hours:0.0} h, {facts.Planets.Count(p => p.Built)} planets built on, Dark Fog {(facts.DarkFog ? "on" : "off")}, research {(facts.Research.Current == 0 ? "none" : book.Tech(facts.Research.Current).Name)}{(facts.MissionDone ? ", mission done" : "")}");
    var cost = costs.Skip(2).ToList();
    Console.WriteLine($"cost: a look {Middle(cost.Select(c => c.Total)):0.00} ms in {cost[0].Steps} steps, the longest step {Middle(cost.Select(c => c.Worst)):0.00} ms; the judgment {Middle(cost.Select(c => c.Judging)):0.00} ms; the game is {(changed ? "CHANGED" : "unchanged")}");
    var shown = all ? advice.Found.SelectMany(f => f.Value) : advice.Top;
    foreach (var step in shown)
    {
        Console.WriteLine(string.Join(Environment.NewLine, Panel.Lines(step, facts, book).Select(l => "  " + l)));
    }
    if (factsFolder != null)
    {
        Directory.CreateDirectory(factsFolder);
        File.WriteAllText(Path.Combine(factsFolder, Path.GetFileNameWithoutExtension(save) + ".json"), JsonConvert.SerializeObject(facts, Formatting.None, new JsonSerializerSettings { DefaultValueHandling = DefaultValueHandling.Ignore }));
    }
    failed |= changed;
    Console.WriteLine();
}
return failed ? 1 : 0;

static double Middle(IEnumerable<double> times)
{
    var ordered = times.Order().ToList();
    return ordered[ordered.Count / 2];
}

// The game as it would be saved now, down to its checksum.
static byte[] Written(dynamic data)
{
    using var bytes = new MemoryStream();
    using var writer = new BinaryWriter(bytes);
    data.Export(writer);
    writer.Flush();
    bytes.Position = 0;
    return SHA256.HashData(bytes);
}

// Also worked out at each tick: how many units of the Dark Fog are on their way, from each base and hive.
static void CountAttackers(dynamic data)
{
    for (var i = 0; i < data.factoryCount; i++)
    {
        var ground = data.factories[i].enemySystem;
        for (var u = 1; u < ground.units.cursor; u++)
        {
            var unit = ground.units.buffer[u];
            var foe = data.factories[i].enemyPool[unit.enemyId];
            var sender = ground.bases.buffer[unit.baseId];
            if (unit.id == u && (int)unit.behavior >= 4 && foe.isAssaultingUnit && sender != null)
            {
                sender!.currentIncomingAssaultingUnitCount++;
            }
        }
    }
    foreach (var first in data.spaceSector.dfHives)
    {
        for (var hive = first; hive != null; hive = hive.nextSibling)
        {
            for (var u = 1; u < hive.units.cursor; u++)
            {
                var unit = hive.units.buffer[u];
                if (unit.id == u && (int)unit.behavior >= 4 && data.spaceSector.enemyPool[unit.enemyId].isAssaultingUnit && unit.assaults.targetAstroId > 0)
                {
                    hive.currentIncomingAssaultingUnitCount++;
                }
            }
        }
    }
}

// What a running game has worked out by its first tick and a save leaves out: how much of its swarm and sphere each ray receiver gets.
static void ShareSunlight(dynamic data, long tick)
{
    foreach (var sphere in data.dysonSpheres)
    {
        if (sphere != null)
        {
            sphere.needRecalculatePower = true;
            sphere.BeforeGameTick(tick);
        }
    }
    for (var i = 0; i < data.factoryCount; i++)
    {
        data.factories[i].powerSystem.RequestDysonSpherePower();
    }
    for (var i = 0; i < data.factoryCount; i++)
    {
        var share = data.factories[i].dysonSphere == null ? 0f : (float)data.factories[i].dysonSphere.energyRespCoef;
        var plants = data.factories[i].powerSystem.genPool;
        for (var p = 1; p < data.factories[i].powerSystem.genCursor; p++)
        {
            if (plants[p].gamma)
            {
                var plant = plants[p];
                plant.EnergyCap_Gamma(share);
                plants[p] = plant;
            }
        }
    }
}
