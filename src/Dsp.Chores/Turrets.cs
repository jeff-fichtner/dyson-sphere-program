namespace Dsp.Chores;

/// <summary>A turret the player can build, with what it can hit and what it fires.</summary>
public sealed class Gun
{
    public Kind Kind { get; set; } = new();

    /// <summary>How far it hits what comes over the ground or the air, in metres; 0 when it can't.</summary>
    public double Range { get; set; }

    /// <summary>Whether it hits what comes from space.</summary>
    public bool HitsSpace { get; set; }

    /// <summary>What it fires, the best first; empty when it needs nothing but power.</summary>
    public List<Ammunition> Ammunition { get; set; } = [];

    /// <summary>What it uses while it fires, in watts.</summary>
    public double Power { get; set; }

    public bool Armed => Ammunition.Count == 0 || Ammunition.Any(a => a.Carried > 0);
}

public sealed class Ammunition
{
    public string Name { get; set; } = "";

    public int Carried { get; set; }
}

/// <summary>A turret that stands or is planned.</summary>
public sealed class Guard
{
    public Vec At { get; set; }

    public double Range { get; set; }
}

/// <summary>A building of an outpost: where it stands and how much ground it takes.</summary>
public sealed class House
{
    public Vec At { get; set; }

    public double Size { get; set; }
}

/// <summary>What threatens the planet.</summary>
public sealed class Threat
{
    public bool DarkFog { get; set; }

    /// <summary>The Dark Fog's bases on this planet.</summary>
    public List<Nest> Nests { get; set; } = [];

    /// <summary>Whether a hive in this system has reached the level from which it attacks from space.</summary>
    public bool FromSpace { get; set; }
}

public sealed class Nest
{
    public Vec At { get; set; }

    public int Level { get; set; }
}

public sealed class TurretPlan
{
    public Gun Gun { get; internal set; } = null!;

    /// <summary>The best first: the side of the nearest base, then the widest gap that is left.</summary>
    public List<Spot> Turrets { get; internal set; } = [];

    public Wires Wires { get; internal set; } = new();

    public int Houses { get; internal set; }

    /// <summary>Turrets that stand near enough to guard the outpost already.</summary>
    public int Standing { get; internal set; }

    /// <summary>Buildings within range of a turret, before the plan and with it.</summary>
    public int GuardedBefore { get; internal set; }

    public int Guarded { get; internal set; }

    /// <summary>Buildings within range of two turrets or more.</summary>
    public int GuardedTwice { get; internal set; }

    /// <summary>The part of the ground up to <see cref="Turrets.Apron"/> metres round the outpost that is within range.</summary>
    public double GroundBefore { get; internal set; }

    public double Ground { get; internal set; }

    /// <summary>Planned turrets that no other turret covers.</summary>
    public int Alone { get; internal set; }

    /// <summary>Places in the ring that are too far away to build at from here.</summary>
    public int Far { get; internal set; }

    public Nest? Nearest { get; internal set; }

    /// <summary>How far that base is from the outpost, in metres.</summary>
    public double NearestAway { get; internal set; }
}

/// <summary>Sets a ring of turrets round an outpost: each one covered by the next, and every building by one at least.</summary>
public static class Turrets
{
    /// <summary>How far round an outpost the ground is looked at, in metres.</summary>
    public const double Apron = 20;

    /// <summary>How far from the place pointed at an outpost is looked for, in metres.</summary>
    private const double Pointed = 30;

    /// <summary>Buildings nearer to each other than this belong together, in metres.</summary>
    private const double Together = 18;

    /// <summary>How far from the building pointed at an outpost goes on. A large factory is guarded a part at a time.</summary>
    private const double Widest = 60;

    /// <summary>How far outside the buildings the ring runs, in metres.</summary>
    private const double Outside = 7;

    private const double Cell = 2;

    /// <summary>The widest gap in a ring, as a part of a turret's range: two neighbours are less than twice this apart, and so cover each other.</summary>
    private const double Gap = 0.45;

    /// <summary>How far from an outpost's middle the ground is laid out, in metres.</summary>
    private const double Edge = (2 * Widest) + Apron + 20;

    /// <summary>The buildings that belong with the one nearest to the place pointed at.</summary>
    public static List<House> Outpost(IReadOnlyList<House> houses, Vec at)
    {
        var first = houses
            .Where(h => h.At.To(at) < Pointed + h.Size)
            .OrderBy(h => h.At.To(at))
            .FirstOrDefault();
        if (first == null)
        {
            return [];
        }
        var left = houses.Where(h => h != first && h.At.To(first.At) < Widest).ToList();
        var outpost = new List<House> { first };
        for (var i = 0; i < outpost.Count; i++)
        {
            var from = outpost[i];
            var joined = left.Where(h => h.At.To(from.At) < Together + h.Size + from.Size).ToList();
            outpost.AddRange(joined);
            left = left.Except(joined).ToList();
        }
        return outpost;
    }

    /// <summary>
    /// The turrets for what threatens, the most fitting first: one that is carried before one that isn't, then one that hits what
    /// comes, then one that has something to fire. Among equals the order given counts.
    /// </summary>
    public static List<Gun> Order(IReadOnlyList<Gun> guns, Threat threat)
    {
        return guns
            .Where(g => g.Range > 0 && (g.Kind.Known || g.Kind.Carried > 0))
            .OrderByDescending(g => g.Kind.Carried > 0)
            .ThenByDescending(g => !threat.FromSpace || g.HitsSpace)
            .ThenByDescending(g => g.Armed)
            .ToList();
    }

    /// <param name="limit">How many turrets at most; as many as the ring takes when it has no value.</param>
    public static TurretPlan Plan(Ground ground, IReadOnlyList<House> outpost, IReadOnlyList<Guard> standing, Threat threat, Gun gun, Kind tower, int? limit = null)
    {
        var middle = outpost.Aggregate(default(Vec), (sum, h) => sum + h.At.Unit).Unit * ground.Radius;
        var flat = new Flat(middle, ground.Radius);
        var plan = new TurretPlan
        {
            Gun = gun,
            Houses = outpost.Count,
            Nearest = threat.Nests.OrderBy(n => n.At.To(middle)).FirstOrDefault(),
        };
        plan.NearestAway = plan.Nearest?.At.To(middle) ?? 0;
        var guards = standing
            .Where(g => outpost.Any(h => h.At.To(g.At) < g.Range))
            .ToList();
        plan.Standing = guards.Count;

        var land = new Site(ground);
        var ring = Ring(flat, outpost);
        var most = limit ?? int.MaxValue;
        var gap = gun.Range * Gap;

        void Put(Spot spot)
        {
            plan.Turrets.Add(spot);
            land.Add(spot);
            guards.Add(new Guard { At = spot.At, Range = gun.Range });
        }

        // The first one stands towards the nearest base; each next one goes where the ring is most open.
        var toward = plan.Nearest?.At ?? middle;
        var open = ring.Where(ground.InReach).ToList();
        plan.Far = ring.Count - open.Count;
        void Close(double widest)
        {
            while (plan.Turrets.Count < most && open.Count > 0)
            {
                var (at, away) = Openest(open, guards, toward);
                if (away < widest)
                {
                    break;
                }
                open.Remove(at);
                if (Stand(ground, land, gun, at, middle) is { } spot)
                {
                    Put(spot);
                }
            }
        }

        Close(gap);
        // What the ring is too wide to cover gets a turret in its midst.
        while (plan.Turrets.Count < most && outpost.Where(h => !Covered(h.At, guards)).ToList() is { Count: > 0 } bare)
        {
            var spot = bare
                .Where(h => ground.InReach(h.At))
                .Take(40)
                .OrderByDescending(h => bare.Count(b => b.At.To(h.At) < gun.Range))
                .Take(5)
                .Select(h => Stand(ground, land, gun, h.At, middle))
                .FirstOrDefault(s => s != null);
            if (spot == null || !bare.Any(b => b.At.To(spot.At) < gun.Range))
            {
                break;
            }
            Put(spot);
        }

        if (limit != null)
        {
            // More than it takes was asked for: they make the ring closer.
            Close(0);
        }

        var before = guards.Take(plan.Standing).ToList();
        plan.GuardedBefore = outpost.Count(h => Covered(h.At, before));
        plan.Guarded = outpost.Count(h => Covered(h.At, guards));
        plan.GuardedTwice = outpost.Count(h => guards.Count(g => g.At.To(h.At) < g.Range) > 1);
        plan.Alone = plan.Turrets.Count(t => guards.Count(g => g.At.To(t.At) < g.Range) < 2);
        var around = Cells(flat, outpost, Apron);
        plan.GroundBefore = Part(around, before);
        plan.Ground = Part(around, guards);
        plan.Wires = Wiring.Lay(ground, land, tower, plan.Turrets, []);
        return plan;
    }

    private static bool Covered(Vec at, IEnumerable<Guard> guards)
    {
        return guards.Any(g => g.At.To(at) < g.Range);
    }

    private static double Part(List<Vec> cells, List<Guard> guards)
    {
        return cells.Count == 0 ? 0 : cells.Count(c => Covered(c, guards)) / (double)cells.Count;
    }

    private static (Vec At, double Away) Openest(List<Vec> open, List<Guard> guards, Vec toward)
    {
        if (guards.Count == 0)
        {
            return (open.OrderBy(o => o.To(toward)).First(), double.MaxValue);
        }
        var best = open[0];
        var most = -1.0;
        foreach (var at in open)
        {
            var away = guards.Min(g => g.At.To(at));
            if (away > most)
            {
                most = away;
                best = at;
            }
        }
        return (best, most);
    }

    /// <summary>The free place nearest to a point in the ring, looking away from the outpost.</summary>
    private static Spot? Stand(Ground ground, Site land, Gun gun, Vec near, Vec middle)
    {
        const int steps = 5;
        var flat = new Flat(near, ground.Radius);
        return Enumerable.Range(-steps, (2 * steps) + 1)
            .SelectMany(i => Enumerable.Range(-steps, (2 * steps) + 1).Select(j => (I: i, J: j)))
            .OrderBy(c => (c.I * c.I) + (c.J * c.J))
            .Select(c => ground.Snap(flat.At(c.I * 1.5, c.J * 1.5)))
            .Select(at => new Spot(gun.Kind, at, Turn.Standing(at, Away(at, middle, ground.Radius))))
            .FirstOrDefault(land.Takes);
    }

    /// <summary>The quarter turn that looks away from a place best: straight with the building grid.</summary>
    private static double Away(Vec at, Vec from, double radius)
    {
        var (east, north) = new Flat(at, radius).Of(from);
        var yaw = Math.Atan2(-east, -north) * 180 / Math.PI;
        return Math.Round(yaw / 90) * 90;
    }

    /// <summary>The line round an outpost from outside: yards that its buildings close in are no part of it.</summary>
    private static List<Vec> Ring(Flat flat, IReadOnlyList<House> outpost)
    {
        var size = (int)(Edge / Cell);
        var near = new bool[(2 * size) + 1, (2 * size) + 1];
        foreach (var (i, j) in Near(flat, outpost, Outside, size))
        {
            near[i + size, j + size] = true;
        }
        var seen = new bool[(2 * size) + 1, (2 * size) + 1];
        var ring = new List<Vec>();
        var next = new Queue<(int I, int J)>();
        next.Enqueue((-size, -size));
        seen[0, 0] = true;
        while (next.Count > 0)
        {
            var (i, j) = next.Dequeue();
            var beside = false;
            foreach (var (di, dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var (a, b) = (i + di, j + dj);
                if (Math.Abs(a) > size || Math.Abs(b) > size)
                {
                    continue;
                }
                if (near[a + size, b + size])
                {
                    beside = true;
                }
                else if (!seen[a + size, b + size])
                {
                    seen[a + size, b + size] = true;
                    next.Enqueue((a, b));
                }
            }
            if (beside)
            {
                ring.Add(flat.At(i * Cell, j * Cell));
            }
        }
        return ring;
    }

    /// <summary>The ground no farther than that from a building.</summary>
    private static List<Vec> Cells(Flat flat, IReadOnlyList<House> outpost, double far)
    {
        return Near(flat, outpost, far, (int)(Edge / Cell))
            .Select(c => flat.At(c.I * Cell, c.J * Cell))
            .ToList();
    }

    private static HashSet<(int I, int J)> Near(Flat flat, IReadOnlyList<House> outpost, double far, int size)
    {
        var cells = new HashSet<(int I, int J)>();
        foreach (var house in outpost)
        {
            var (east, north) = flat.Of(house.At);
            var reach = far + house.Size;
            var steps = (int)Math.Ceiling(reach / Cell);
            var (i, j) = ((int)Math.Round(east / Cell), (int)Math.Round(north / Cell));
            for (var a = i - steps; a <= i + steps; a++)
            {
                for (var b = j - steps; b <= j + steps; b++)
                {
                    var (x, y) = ((a * Cell) - east, (b * Cell) - north);
                    if ((x * x) + (y * y) < reach * reach && Math.Abs(a) < size && Math.Abs(b) < size)
                    {
                        cells.Add((a, b));
                    }
                }
            }
        }
        return cells;
    }
}
