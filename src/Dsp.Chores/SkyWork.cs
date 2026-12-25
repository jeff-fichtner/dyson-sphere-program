namespace Dsp.Chores;

/// <summary>A building that works by the sky over it.</summary>
public sealed class Dish
{
    public Kind Kind { get; set; } = new();

    /// <summary>It shoots sails, and needs power; otherwise it receives rays, and carries power itself.</summary>
    public bool Launches { get; set; }

    /// <summary>How high over the ground a launcher turns, and its muzzle is.</summary>
    public double Pivot { get; set; }

    public double Muzzle { get; set; }

    /// <summary>How far apart two of them stand, in metres.</summary>
    public double Apart { get; set; }
}

/// <summary>Launchers or receivers where they work the longest.</summary>
public sealed class SkyPlan
{
    public Dish Dish { get; internal set; } = null!;

    /// <summary>The best first.</summary>
    public List<Spot> Dishes { get; internal set; } = [];

    /// <summary>The part of the time each of them works, in the long run; for a receiver, the part of its full strength.</summary>
    public List<double> Shares { get; internal set; } = [];

    /// <summary>How many of them would work at this moment.</summary>
    public int WorkNow { get; internal set; }

    /// <summary>The swarm's orbit the launchers shoot at.</summary>
    public SailOrbit? Orbit { get; internal set; }

    public Wires Wires { get; internal set; } = new();

    /// <summary>The part of the time at the place pointed at.</summary>
    public double Here { get; internal set; }

    /// <summary>The best on this planet: the part of the time, and where.</summary>
    public double Best { get; internal set; }

    public Vec BestAt { get; internal set; }
}

/// <summary>Finds where launchers and receivers work the longest part of the time.</summary>
public static class SkyWork
{
    /// <summary>How many moments stand for the long run: the share they give is right to about one in a hundred.</summary>
    public const int Moments = 2500;

    /// <summary>How many are enough to tell a good place or orbit from a bad one.</summary>
    private const int Few = 400;

    /// <summary>Shares nearer to each other than this count as the same, and the place nearer to the one pointed at is taken.</summary>
    private const double Same = 0.02;

    /// <summary>How many places all over the planet are looked at for the best.</summary>
    private const int Everywhere = 500;

    public static SkyPlan Plan(Ground ground, Sky sky, Dish dish, Vec pointed, Kind tower, int count)
    {
        var plan = new SkyPlan { Dish = dish };
        var land = new Site(ground);
        var flat = new Flat(pointed, ground.Radius);
        var rows = (int)(2 * ground.Reach / dish.Apart) + 1;
        var places = Enumerable.Range(-rows, (2 * rows) + 1)
            .SelectMany(i => Enumerable.Range(-rows, (2 * rows) + 1).Select(j => ground.Snap(flat.At(i * dish.Apart, j * dish.Apart))))
            .Where(ground.InReach)
            .Select(at => new Spot(dish.Kind, at, Turn.Standing(at, 0)))
            .Where(land.Takes)
            .ToList();
        var few = sky.Times(Few);
        var globe = Enumerable.Range(0, Everywhere).Select(i => Spread(i) * ground.Radius).ToList();
        if (dish.Launches)
        {
            // The orbit that does best from here, and the first of those that do as well.
            plan.Orbit = sky.Orbits
                .OrderByDescending(o => Math.Round(Top(Look(sky, dish, o, ground, few), places.Count > 0 ? places.Select(p => p.At) : [pointed]).Share / Same))
                .ThenBy(o => o.Id)
                .First();
        }
        var rough = Look(sky, dish, plan.Orbit, ground, few);
        var full = Look(sky, dish, plan.Orbit, ground, sky.Times(Moments));
        plan.BestAt = globe
            .OrderByDescending(rough.Share)
            .Take(20)
            .OrderByDescending(full.Share)
            .First();
        plan.Best = full.Share(plan.BestAt);
        plan.Here = full.Share(pointed);

        var ordered = places
            .Select(p => (Spot: p, Share: full.Share(p.At)))
            .Where(p => p.Share > 0)
            .OrderByDescending(p => Math.Floor(p.Share / Same))
            .ThenBy(p => p.Spot.At.To(pointed));
        foreach (var (spot, share) in ordered)
        {
            if (plan.Dishes.Count == count)
            {
                break;
            }
            if (plan.Dishes.All(d => d.At.To(spot.At) > dish.Apart - 0.7) && land.Free(spot))
            {
                plan.Dishes.Add(spot);
                plan.Shares.Add(share);
                land.Add(spot);
            }
        }
        var now = Look(sky, dish, plan.Orbit, ground, [sky.Now]);
        plan.WorkNow = plan.Dishes.Count(d => now.Share(d.At) > 0);
        plan.Wires = dish.Launches
            ? Wiring.Lay(ground, land, tower, plan.Dishes, [])
            : Wiring.Lay(ground, land, tower, [], plan.Dishes);
        return plan;
    }

    /// <summary>The part of the given moments one of them works at a place; for a receiver, the part of its full strength.</summary>
    public static double Share(Ground ground, Sky sky, Dish dish, SailOrbit? orbit, Vec at, double[] times)
    {
        return Look(sky, dish, orbit, ground, times).Share(at);
    }

    private static Watcher Look(Sky sky, Dish dish, SailOrbit? orbit, Ground ground, double[] times)
    {
        return dish.Launches
            ? new LauncherSky(sky, orbit!, ground.Radius, dish.Pivot, dish.Muzzle, times)
            : new ReceiverSky(sky, times);
    }

    private static (double Share, Vec At) Top(Watcher look, IEnumerable<Vec> places)
    {
        return places
            .Select(at => (Share: look.Share(at), At: at))
            .OrderByDescending(p => p.Share)
            .First();
    }

    /// <summary>Directions spread evenly over a globe.</summary>
    private static Vec Spread(int i)
    {
        var y = 1 - ((i + 0.5) * 2 / Everywhere);
        var wide = Math.Sqrt(1 - (y * y));
        var angle = i * Math.PI * (3 - Math.Sqrt(5));
        return new Vec(Math.Cos(angle) * wide, y, Math.Sin(angle) * wide);
    }
}
