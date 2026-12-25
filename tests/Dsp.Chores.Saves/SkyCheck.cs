using System.Reflection;
using Dsp.Chores;
using Dsp.Core.Tests.Chores;

/// <summary>
/// The reckoned shares beside the game's own machines: ejectors and ray receivers that stand are run by the game's code at moments
/// through the long run, and at each of them what they do is set beside what the chores say of that place.
/// </summary>
internal sealed class SkyCheck(Assembly mod, Assembly game, dynamic data)
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private const int Moments = 300;

    /// <summary>How many machines of each kind are run on a planet.</summary>
    private const int Machines = 12;

    /// <summary>What the machines did, by planet, at a few moments of each.</summary>
    public Dictionary<int, List<Recorded.Did>> Seen { get; } = [];

    public bool Run()
    {
        var good = true;
        double now = (double)game.GetType("GameMain")!.GetProperty("gameTime")!.GetValue(null)!;
        for (var i = 0; i < data.factoryCount; i++)
        {
            var factory = data.factories[i];
            good &= Launchers(factory) & Receivers(factory);
        }
        data.galaxy.UpdatePoses(now);
        return good;
    }

    private bool Launchers(dynamic factory)
    {
        if (factory.dysonSphere == null)
        {
            return true;
        }
        var facts = new Facts(mod, (object)data, (object)factory, true);
        var update = game.GetType("EjectorComponent")!.GetMethod("InternalUpdate")!;
        var used = new int[20000];
        var results = new List<(double Mine, double Game, int Differ)>();
        for (var i = 1; i < factory.factorySystem.ejectorCursor && results.Count < Machines; i++)
        {
            object machine = factory.factorySystem.ejectorPool[i];
            dynamic seen = machine;
            if (seen.id != i || facts.Sky.Orbits.All(o => o.Id != (int)seen.orbitId))
            {
                continue;
            }
            Set(machine, "autoOrbit", false);
            Set(machine, "needFindNextOrbit", false);
            var orbit = facts.Sky.Orbits.Single(o => o.Id == (int)seen.orbitId);
            Vec at = Of(factory.entityPool[(int)seen.entityId].pos);
            results.Add(Compare(facts, orbit, at, time =>
            {
                // It looks for planets in the way only with a sail to shoot, and starts to charge anew at each moment so that it never
                // shoots. The muzzle follows its aim over many ticks; the moment counts once it has got there.
                Set(machine, "bulletCount", 10);
                Set(machine, "direction", 0);
                Set(machine, "time", 0);
                for (var tick = 0; tick < 40; tick++)
                {
                    update.Invoke(machine, [1f, 0L, factory.dysonSphere.swarm, data.galaxy.astrosData, factory.entityAnimPool, used]);
                }
                return ((dynamic)machine).targetState.ToString() == "OK" ? 1.0 : 0.0;
            }));
        }
        return Tell(factory, "ejectors", results);
    }

    private bool Receivers(dynamic factory)
    {
        var facts = new Facts(mod, (object)data, (object)factory, false);
        var energy = game.GetType("PowerGeneratorComponent")!.GetMethod("EnergyCap_Gamma_Req")!;
        var results = new List<(double Mine, double Game, int Differ)>();
        for (var i = 1; i < factory.powerSystem.genCursor && results.Count < Machines; i++)
        {
            object machine = factory.powerSystem.genPool[i];
            dynamic seen = machine;
            if (seen.id != i || !(bool)seen.gamma)
            {
                continue;
            }
            // The chores reckon without a lens.
            Set(machine, "catalystPoint", 0);
            Set(machine, "catalystCount", 0);
            Vec at = Of(factory.entityPool[(int)seen.entityId].pos);
            results.Add(Compare(facts, null, at, _ =>
            {
                var sun = factory.planet.runtimeLocalSunDirection.normalized;
                energy.Invoke(machine, [sun.x, sun.y, sun.z, (float)facts.Sky.Glow, 1f]);
                return (double)((dynamic)machine).currentStrength;
            }));
        }
        return Tell(factory, "receivers", results);
    }

    private (double Mine, double Game, int Differ) Compare(Facts facts, SailOrbit? orbit, Vec at, Func<double, double> machine)
    {
        var times = facts.Sky.Times(Moments);
        var ground = new Ground { Radius = at.Length };
        var differ = 0;
        var sum = 0.0;
        var sampled = 0;
        foreach (var time in times)
        {
            data.galaxy.UpdatePoses(time);
            var does = machine(time);
            sum += does;
            if (sampled++ % 15 == 0)
            {
                Of(facts.Sky.Here).Add(new Recorded.Did { At = at, Orbit = orbit?.Id ?? 0, Time = time, Works = does });
            }
            differ += Math.Abs(does - SkyWork.Share(ground, facts.Sky, facts.Dish, orbit, at, [time])) > 0.02 ? 1 : 0;
        }
        return (SkyWork.Share(ground, facts.Sky, facts.Dish, orbit, at, facts.Sky.Times(SkyWork.Moments)), sum / times.Length, differ);
    }

    private List<Recorded.Did> Of(int planet)
    {
        return Seen.TryGetValue(planet, out var seen) ? seen : Seen[planet] = [];
    }

    private static bool Tell(dynamic factory, string what, List<(double Mine, double Game, int Differ)> results)
    {
        if (results.Count == 0)
        {
            return true;
        }
        var off = results.Max(r => Math.Abs(r.Mine - r.Game));
        var differ = results.Sum(r => r.Differ);
        Console.WriteLine($"  check: {results.Count} {what} on planet {factory.planet.id}: the game has them work {results.Min(r => r.Game):0%} to {results.Max(r => r.Game):0%} of the time, the chores say {results.Min(r => r.Mine):0%} to {results.Max(r => r.Mine):0%}; {off:0.0%} apart at most, and {differ} of {results.Count * Moments} moments differ");
        // Three hundred moments give a share that is right to about three in a hundred; the moments themselves have to agree.
        return off < 0.1 && differ <= results.Count * Moments / 100;
    }

    private static void Set(object machine, string field, object value)
    {
        var found = machine.GetType().GetField(field, Any)!;
        found.SetValue(machine, Convert.ChangeType(value, found.FieldType));
    }

    private static Vec Of(dynamic at)
    {
        return new Vec((double)at.x, (double)at.y, (double)at.z);
    }

    /// <summary>What the mod reads of a planet's sky.</summary>
    private sealed class Facts
    {
        public Facts(Assembly mod, object data, object factory, bool launches)
        {
            var reader = Activator.CreateInstance(mod.GetType("Dsp.Chores.Mod.GameFacts")!, data, factory)!;
            Sky = (Sky)reader.GetType().GetMethod("Sky")!.Invoke(reader, null)!;
            Dish = (Dish)reader.GetType().GetMethod("Dish")!.Invoke(reader, [launches])!;
        }

        public Sky Sky { get; }

        public Dish Dish { get; }
    }
}
