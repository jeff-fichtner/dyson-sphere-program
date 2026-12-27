using System.Diagnostics;
using System.Reflection;
using Dsp.Chores;
using Dsp.Core.Tests.Chores;

/// <summary>The mod's tool in the hands of a player who stands on a planet of a loaded save.</summary>
internal sealed class Bench(Assembly parts, Assembly mod, Assembly game, dynamic data)
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private readonly Type _toolType = mod.GetType("Dsp.Chores.Mod.ChoreTool")!;
    private object _tool = null!;
    private dynamic _factory = null!;

    /// <param name="record">Where to write what the mod read at the last place.</param>
    public bool Run(string chore, bool all, bool texts, string? record)
    {
        var good = true;
        object planet = data.localPlanet;
        using var underfoot = (IDisposable)Activator.CreateInstance(parts.GetType("Dsp.GameCode.PlanetUnderfoot")!, Any, null, [data, planet, true], null)!;
        _factory = data.localPlanet.factory;
        game.GetType("GameMain")!.GetField("gameScenario", Any)?.SetValue(null, Activator.CreateInstance(game.GetType("GameScenarioLogic")!, (object)data));
        _tool = Activator.CreateInstance(_toolType)!;
        Call("_Init", (object)data);
        Call("SetFactoryReferences");
        var targets = Targets(chore, all);
        // As many launchers and receivers are shown as the player carries.
        if (chore is "Launchers" or "Receivers")
        {
            Give(chore == "Launchers" ? 2311 : 2208, 20);
        }
        if (record != null && targets.Count > 0)
        {
            Record(targets[^1].At).Write(record);
        }
        foreach (var (name, at) in targets)
        {
            good &= Try(chore, name, at, texts);
        }
        return good;
    }

    /// <summary>Where a player would point: ore patches, outposts, and for the sky the place they stand at.</summary>
    private List<(string Name, Vec At)> Targets(string chore, bool all)
    {
        Vec here = Of(data.mainPlayer.position);
        if (chore == "Miners")
        {
            var veins = new List<(int Patch, string Ore, Vec At)>();
            for (var i = 1; i < _factory.veinCursor; i++)
            {
                var vein = _factory.veinPool[i];
                if (vein.id == i && (int)vein.type != 7 && vein.amount > 0)
                {
                    veins.Add(((int)vein.groupIndex, (string)Items.Select((int)vein.productId).name, Of(vein.pos)));
                }
            }
            return veins
                .GroupBy(v => v.Patch)
                .Where(g => g.Count() > 5)
                .Select(g => (Name: g.First().Ore, At: g.OrderBy(v => g.Sum(o => o.At.To(v.At))).First().At))
                .OrderBy(p => p.At.To(here))
                .Take(all ? int.MaxValue : 3)
                .ToList();
        }
        if (chore == "Turrets")
        {
            var houses = new List<Vec>();
            for (var i = 1; i < _factory.entityCursor; i++)
            {
                var entity = _factory.entityPool[i];
                if (entity.id == i && entity.beltId == 0 && entity.inserterId == 0 && entity.turretId == 0)
                {
                    houses.Add(Of(entity.pos));
                }
            }
            if (houses.Count == 0)
            {
                return [];
            }
            var near = houses.OrderBy(h => h.To(here)).First();
            var far = houses.OrderByDescending(h => h.To(here)).First();
            return near.To(far) < 60 ? [("nearest building", near)] : [("nearest building", near), ("farthest building", far)];
        }
        return [("where they stand", here)];
    }

    private dynamic Items => game.GetType("LDB")!.GetProperty("items")!.GetValue(null)!;

    private bool Try(string chore, string name, Vec at, bool texts)
    {
        // The player stands beside what they point at.
        var place = To(at);
        data.mainPlayer.transform.localPosition = place;
        Fields("_chore").SetValue(_tool, Enum.Parse(mod.GetType("Dsp.Chores.Mod.Chore")!, chore));
        Fields("_kind").SetValue(_tool, 0);
        Fields("_limit").SetValue(_tool, null);
        var watch = Stopwatch.StartNew();
        Call("Aim", (object)place);
        var read = watch.Elapsed.TotalMilliseconds;
        dynamic outcome = null!;
        var reckon = 0.0;
        var refused = 0;
        var rounds = 0;
        var refusals = new List<string>();
        // Nothing is built while the places are tried, which lets the stand-ins find what is near faster.
        var still = (IDisposable)parts.GetType("Dsp.GameCode.UnityPhysics")!.GetMethod("HoldStill", Any)!.Invoke(null, null)!;
        for (; rounds < 6; rounds++)
        {
            watch.Restart();
            outcome = Call("Reckon")!;
            reckon = Math.Max(reckon, watch.Elapsed.TotalMilliseconds);
            Show(outcome);
            refused = (int)Call("Try")!;
            if (refused == 0)
            {
                break;
            }
            if (texts)
            {
                var conditions = Conditions();
                var shown = ((IEnumerable<Spot>)outcome.Spots).ToList();
                Enumerable.Range(0, shown.Count).Where(i => conditions[i] is not ("Ok" or "NotEnoughItem")).ToList().ForEach(i => Console.WriteLine($"      refused: {shown[i].Kind.Name} at {shown[i].At}: {conditions[i]}"));
            }
            refusals.AddRange(Conditions().Where(c => c is not ("Ok" or "NotEnoughItem")));
        }
        Settle();
        Call("Check");
        still.Dispose();
        var carried = Conditions().Count(c => c == "Ok");
        var lines = ((IEnumerable<string>)outcome.Lines).ToList();
        var spots = ((IEnumerable<Spot>)outcome.Spots).ToList();
        Console.WriteLine($"  {chore}, {name}: {lines[0]}");
        if (texts)
        {
            lines.Skip(1).ToList().ForEach(l => Console.WriteLine($"      {l}"));
        }
        Console.WriteLine($"      reading {read:0.0} ms, reckoning {reckon:0} ms beside the game; {spots.Count} shown, {carried} affordable, {rounds} rounds, {refused} refused at the end{(refusals.Count > 0 ? $" (on the way: {string.Join(", ", refusals.GroupBy(r => r).Select(g => $"{g.Count()} {g.Key}"))})" : "")}");
        if (spots.Count == 0)
        {
            return true;
        }
        return Build(chore, spots, lines.Any(l => l.StartsWith("Power: ", StringComparison.Ordinal))) && refused == 0;
    }

    private Recorded Record(Vec at)
    {
        data.mainPlayer.transform.localPosition = To(at);
        var type = mod.GetType("Dsp.Chores.Mod.GameFacts")!;
        var facts = Activator.CreateInstance(type, (object)data, (object)_factory)!;
        object Read(string what, params object[] with)
        {
            return type.GetMethod(what, with.Select(w => w.GetType()).ToArray())!.Invoke(facts, with)!;
        }
        var ground = (Ground)Read("Ground");
        bool Near(Vec place)
        {
            return place.To(at) < 95;
        }
        return new Recorded
        {
            Pointed = at,
            Radius = ground.Radius,
            Reach = ground.Reach,
            Standing = ground.Standing.Where(r => Near(r.Centre)).ToList(),
            Grid = ground.Grid.Where(n => n.At.To(at) < 150).ToList(),
            Veins = ((List<Vein>)Read("Veins", (object)To(at))).Where(v => Near(v.At)).ToList(),
            Drill = ((List<Drill>)Read("Drills")).FirstOrDefault(),
            Tower = (Kind)Read("Tower", true),
            Houses = ((List<House>)Read("Houses")).Where(h => Near(h.At)).ToList(),
            Guards = (List<Guard>)Read("Guards"),
            Guns = (List<Gun>)Read("Guns"),
            Threat = (Threat)Read("Threat"),
            Sky = (Sky)Read("Sky"),
            Launcher = (Dish)Read("Dish", true),
            Receiver = (Dish)Read("Dish", false),
        };
    }

    private void Give(int item, int count)
    {
        data.mainPlayer.package.SetSize(Math.Max((int)data.mainPlayer.package.size, 200));
        int given = data.mainPlayer.TryAddItemToPackage(item, count, 0, false, 0, false);
        if (given != count)
        {
            throw new InvalidOperationException($"The player took {given} of {count} of item {item}");
        }
    }

    /// <summary>The player is given what is missing, the tool places, and the game builds.</summary>
    /// <param name="lit">Whether the text says that everything gets power.</param>
    private bool Build(string chore, List<Spot> spots, bool lit)
    {
        foreach (var kind in spots.GroupBy(s => s.Kind.Item))
        {
            Give(kind.Key, kind.Count());
        }
        Settle();
        Call("Check");
        var standing = Standing();
        var plansBefore = Plans();
        Call("CreatePrebuilds");
        var plans = Plans().Except(plansBefore).ToList();
        var same = standing.SequenceEqual(Standing());
        // The towers the save had planned already count as part of the grid, so they are built first.
        foreach (var tower in plansBefore.Where(id => (bool)Items.Select((int)_factory.prebuildPool[id].protoId).prefabDesc.isPowerNode))
        {
            _factory.BuildFinally(data.mainPlayer, tower);
        }
        var before = Entities();
        foreach (var plan in plans)
        {
            _factory.BuildFinally(data.mainPlayer, plan);
        }
        var built = Entities().Except(before).ToList();
        var powered = 0;
        var needy = 0;
        var veins = new List<int>();
        foreach (var id in built)
        {
            var entity = _factory.entityPool[id];
            // A receiver is no consumer: it joins the grid as a tower does.
            if (entity.powerConId > 0 || entity.powerGenId > 0)
            {
                needy++;
                int net = entity.powerConId > 0
                    ? _factory.powerSystem.consumerPool[entity.powerConId].networkId
                    : _factory.powerSystem.nodePool[entity.powerNodeId].networkId;
                powered += net > 0 && Fed(net, built) ? 1 : 0;
            }
            if (entity.minerId > 0)
            {
                veins.Add((int)_factory.factorySystem.minerPool[entity.minerId].veinCount);
            }
        }
        var blocked = Blocked(built);
        Console.WriteLine($"      the game planned {plans.Count} of {spots.Count} and built {built.Count}; {powered} of {needy} have power{(veins.Count > 0 ? $"; veins for each miner: {string.Join(" ", veins)}" : "")}; what stood is {(same ? "unchanged" : "CHANGED")}{(blocked > 0 ? $"; {blocked} TOO NEAR to a launcher" : "")}");
        return same && blocked == 0 && (!lit || powered == needy) && plans.Count == spots.Count && built.Count == spots.Count;
    }

    /// <summary>Whether something that stood before feeds a grid: a generator, or an exchanger that gives out what accumulators hold.</summary>
    private bool Fed(int net, List<int> built)
    {
        var power = _factory.powerSystem;
        foreach (int generator in power.netPool[net].generators)
        {
            if (!built.Contains((int)power.genPool[generator].entityId))
            {
                return true;
            }
        }
        foreach (int exchanger in power.netPool[net].exchangers)
        {
            if ((double)power.excPool[exchanger].targetState < 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>How many of the new buildings a player couldn't have placed one by one, because a launcher stands too near.</summary>
    private int Blocked(List<int> built)
    {
        var launchers = Entities().Where(id => _factory.entityPool[id].ejectorId > 0).ToList();
        return built.Count(id =>
        {
            var desc = Items.Select((int)_factory.entityPool[id].protoId).prefabDesc;
            if ((bool)desc.isInserter || 0.2 + (double)desc.cullingHeight <= 4.9)
            {
                return false;
            }
            Vec half = Of(desc.buildCollider.ext);
            var from = Of(_factory.entityPool[id].pos);
            if ((bool)desc.isVeinCollector)
            {
                Vec forward = Of(_factory.entityPool[id].rot * To(new Vec(0, 0, 1)));
                from -= forward * 10;
            }
            var apart = (bool)desc.isVeinCollector ? 14.6 : (bool)desc.isEjector ? 10.6 : 7.2 + Math.Sqrt((half.X * half.X) + (half.Z * half.Z));
            return launchers.Any(l => l != id && from.To(Of(_factory.entityPool[l].pos)) < apart);
        });
    }

    private void Show(object outcome)
    {
        Call("Show", outcome);
        var hasModel = parts.GetType("Dsp.GameCode.UnityResources")!.GetMethod("HasModel", Any)!;
        foreach (var preview in (System.Collections.IEnumerable)Previews)
        {
            // Only what has a model is in the way of the rest, and here none is loaded.
            dynamic shown = preview;
            shown.needModel = (bool)hasModel.Invoke(null, [(object)shown.desc.prefab])!;
        }
        // The tool shows them each tick; this is the part of it that the check needs.
        dynamic model = data.mainPlayer.controller.actionBuild.model;
        model.ClearAllPreviewsModels();
        foreach (var preview in (System.Collections.IEnumerable)Previews)
        {
            if (((dynamic)preview).needModel)
            {
                model.AddPreviewModel((dynamic)preview, true);
            }
        }
    }

    /// <summary>What the game does before each tick of a tool: it counts what the player carries.</summary>
    private void Settle()
    {
        var bag = Activator.CreateInstance(game.GetType("StorageComponent")!, (int)data.mainPlayer.package.size)!;
        dynamic copy = bag;
        Array.Copy(data.mainPlayer.package.grids, copy.grids, (int)data.mainPlayer.package.size);
        Fields("tmpPackage").SetValue(_tool, bag);
    }

    private object Previews => _toolType.GetProperty("buildPreviews", Any)!.GetValue(_tool)!;

    private List<string> Conditions()
    {
        return ((System.Collections.IEnumerable)Previews)
            .Cast<dynamic>()
            .Select(p => (string)p.condition.ToString())
            .ToList();
    }

    /// <summary>Everything that stands: what it is, where, and how it is turned.</summary>
    private List<string> Standing()
    {
        return Entities()
            .Select(id => _factory.entityPool[id])
            .Select(e => $"{e.id} {e.protoId} {e.pos} {e.rot}")
            .ToList();
    }

    private List<int> Entities()
    {
        return Enumerable.Range(1, (int)_factory.entityCursor - 1)
            .Where(i => _factory.entityPool[i].id == i)
            .ToList();
    }

    private List<int> Plans()
    {
        return Enumerable.Range(1, Math.Max(0, (int)_factory.prebuildCursor - 1))
            .Where(i => _factory.prebuildPool[i].id == i)
            .ToList();
    }

    private object? Call(string method, params object[] with)
    {
        var found = _toolType.GetMethods(Any).First(m => m.Name == method && m.GetParameters().Length == with.Length);
        try
        {
            return found.Invoke(_tool, with);
        }
        catch (TargetInvocationException e)
        {
            throw new InvalidOperationException($"{method}: {e.InnerException}", e.InnerException);
        }
    }

    private FieldInfo Fields(string name)
    {
        for (var type = _toolType; type != null; type = type.BaseType)
        {
            if (type.GetField(name, Any) is { } field)
            {
                return field;
            }
        }
        throw new MissingFieldException(_toolType.Name, name);
    }

    private dynamic To(Vec at)
    {
        var vector = context.LoadFromAssemblyName(new AssemblyName("UnityEngine.CoreModule")).GetType("UnityEngine.Vector3")!;
        return Activator.CreateInstance(vector, (float)at.X, (float)at.Y, (float)at.Z)!;
    }

    private readonly System.Runtime.Loader.AssemblyLoadContext context = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(game)!;

    private static Vec Of(dynamic at)
    {
        return new Vec((double)at.x, (double)at.y, (double)at.z);
    }
}
