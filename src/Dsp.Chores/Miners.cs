namespace Dsp.Chores;

public sealed class Vein
{
    public int Id { get; set; }

    public Vec At { get; set; }

    /// <summary>What comes out of it, by the game's number for the item.</summary>
    public int Ore { get; set; }

    public double Amount { get; set; }

    /// <summary>The patch it lies in.</summary>
    public int Patch { get; set; }

    /// <summary>A miner works it, or is planned to.</summary>
    public bool Mined { get; set; }
}

/// <summary>A machine that mines veins.</summary>
public sealed class Drill
{
    public Kind Kind { get; set; } = new();

    /// <summary>The large one, that reaches under a box in front of it; the small one reaches in a fan.</summary>
    public bool Advanced { get; set; }

    /// <summary>Where the ore comes out, from the machine's middle: a belt leaves it straight ahead.</summary>
    public Vec? Outlet { get; set; }

    /// <summary>Whether a machine there reaches a vein, as the game reckons it (<c>MinerComponent.IsTargetVeinInRange</c>).</summary>
    public bool Covers(Vec at, Turn turn, Vec vein)
    {
        const double measured = 200;
        var forward = turn * new Vec(0, 0, 1);
        var from = (at.Unit * measured) - (forward * (Advanced ? 10 : 1.2));
        var to = (vein.Unit * measured) - from;
        if (Advanced)
        {
            return to.Length < 9.99 && Math.Abs(to.Dot(forward)) < 7.74 && Math.Abs(to.Dot(turn * new Vec(1, 0, 0))) < 6.24;
        }
        var up = turn * Vec.Up;
        var height = to.Dot(up);
        var flat = to - (up * height);
        return Math.Abs(height) < 1.99 && flat.Length < 7.74 && flat.Unit.Dot(-forward) > 0.731;
    }
}

/// <summary>The miners for one patch.</summary>
public sealed class MinerPlan
{
    public int Ore { get; internal set; }

    public Drill Drill { get; internal set; } = null!;

    /// <summary>The best first: with fewer of them, the first ones are the ones to place.</summary>
    public List<Spot> Miners { get; internal set; } = [];

    /// <summary>The veins each miner reaches.</summary>
    public List<int> Reaches { get; internal set; } = [];

    public Wires Wires { get; internal set; } = new();

    /// <summary>Every vein in the patch.</summary>
    public int Veins { get; internal set; }

    public double Amount { get; internal set; }

    /// <summary>The veins that miners work already.</summary>
    public int MinedVeins { get; internal set; }

    public double MinedAmount { get; internal set; }

    /// <summary>The veins this plan adds.</summary>
    public int NewVeins { get; internal set; }

    public double NewAmount { get; internal set; }

    /// <summary>How many more miners would find something left to mine.</summary>
    public bool More { get; internal set; }

    /// <summary>The veins too far away to build at from here.</summary>
    public int FarVeins { get; internal set; }
}

/// <summary>Covers an ore patch with the fewest miners for the most ore.</summary>
public static class Miners
{
    /// <summary>How far from the place pointed at a patch is looked for, in metres.</summary>
    public const double Pointed = 20;

    /// <summary>A miner that adds fewer veins than this isn't worth its place and its belt.</summary>
    private const int Worth = 3;

    /// <summary>How many veins one patch is reckoned with; the game's largest have about half.</summary>
    private const int Most = 128;

    private const double Step = 1;

    private const int Yaws = 24;

    /// <summary>The clear way a belt gets from a miner's outlet, in metres.</summary>
    private const double Way = 3;

    /// <summary>The patch pointed at: the one with the vein nearest to that place.</summary>
    public static int? PatchAt(IEnumerable<Vein> veins, Vec at)
    {
        return veins
            .Where(v => v.At.To(at) < Pointed)
            .OrderBy(v => v.At.To(at))
            .FirstOrDefault()?.Patch;
    }

    /// <param name="limit">How many miners at most; as many as are worth it when it has no value.</param>
    public static MinerPlan Plan(Ground ground, IReadOnlyList<Vein> veins, int patch, Drill drill, Kind tower, int? limit = null)
    {
        var mine = veins
            .Where(v => v.Patch == patch)
            .ToList();
        var ore = mine[0].Ore;
        var open = mine
            .Where(v => !v.Mined)
            .OrderByDescending(v => v.Amount)
            .Take(Most)
            .ToList();
        var land = new Site(ground);
        // A belt can't cross a vein, so an outlet's way keeps clear of them; and so do towers and the miners themselves.
        foreach (var vein in veins)
        {
            land.Add(Room.Ball(vein.At + (vein.At.Unit * 0.4), 0.5));
        }

        var places = Places(ground, land, drill, open, veins.Where(v => v.Ore != ore).ToList());
        var amounts = open.Select(v => Math.Max(v.Amount, 1)).ToArray();
        var chosen = Choose(places, amounts, limit, out var more);

        var plan = new MinerPlan
        {
            Ore = ore,
            Drill = drill,
            Miners = chosen.Select(c => c.Spot).ToList(),
            Reaches = chosen.Select(c => c.Cover.Count).ToList(),
            Veins = mine.Count,
            Amount = mine.Sum(v => v.Amount),
            MinedVeins = mine.Count(v => v.Mined),
            MinedAmount = mine.Where(v => v.Mined).Sum(v => v.Amount),
            FarVeins = open.Count(v => !ground.InReach(v.At)),
            More = more,
        };
        var covered = chosen.Aggregate(default(Set), (all, c) => all.With(c.Cover));
        plan.NewVeins = covered.Count;
        plan.NewAmount = Enumerable.Range(0, open.Count).Where(covered.Has).Sum(i => open[i].Amount);

        foreach (var place in chosen)
        {
            land.Add(place.Spot);
            if (place.Way is { } way)
            {
                land.Add(way);
            }
        }
        plan.Wires = Wiring.Lay(ground, land, tower, plan.Miners, []);
        return plan;
    }

    /// <summary>Every place where a miner fits and reaches something, with only the best few for the same veins.</summary>
    private static List<Place> Places(Ground ground, Site land, Drill drill, List<Vein> open, List<Vein> others)
    {
        var best = new Dictionary<Set, List<Place>>();
        if (open.Count == 0)
        {
            return [];
        }
        var middle = open.Aggregate(default(Vec), (sum, v) => sum + v.At.Unit);
        var flat = new Flat(middle, ground.Radius);
        var spots = open.Select(v => flat.Of(v.At)).ToList();
        var far = drill.Advanced ? 21 : 10;
        var tried = new List<(int Count, Set Cover, Spot Spot)>();
        for (var east = spots.Min(s => s.East) - far; east <= spots.Max(s => s.East) + far; east += Step)
        {
            for (var north = spots.Min(s => s.North) - far; north <= spots.Max(s => s.North) + far; north += Step)
            {
                var near = Enumerable.Range(0, spots.Count)
                    .Where(i => Square(spots[i].East - east) + Square(spots[i].North - north) < far * far)
                    .ToList();
                if (near.Count == 0)
                {
                    continue;
                }
                var at = flat.At(east, north);
                var othersNear = others.Where(o => o.At.To(at) < far + 2).ToList();
                for (var turn = 0; turn < Yaws; turn++)
                {
                    var standing = Turn.Standing(at, turn * 360.0 / Yaws);
                    var cover = near
                        .Where(i => drill.Covers(at, standing, open[i].At))
                        .Aggregate(default(Set), (all, i) => all.With(i));
                    // The game refuses a miner that reaches two kinds of ore.
                    if (cover.Count > 0 && !othersNear.Any(o => drill.Covers(at, standing, o.At)))
                    {
                        tried.Add((cover.Count, cover, new Spot(drill.Kind, at, standing)));
                    }
                }
            }
        }

        const int kept = 6;
        foreach (var (_, cover, spot) in tried.OrderByDescending(t => t.Count))
        {
            var known = best.TryGetValue(cover, out var same) ? same : null;
            // A few places for the same veins are enough, as long as they aren't the same place.
            if (known != null && (known.Count >= kept || known.Any(k => k.Spot.At.To(spot.At) < 1.5)))
            {
                continue;
            }
            var way = WayOut(drill, spot);
            if (!land.Takes(spot) || (way is { } clear && !land.Free(clear)))
            {
                continue;
            }
            if (known == null)
            {
                best[cover] = known = [];
            }
            known.Add(new Place(spot, cover, way));
        }
        return best.Values.SelectMany(v => v).ToList();
    }

    private static Room? WayOut(Drill drill, Spot spot)
    {
        // The box's front, past which the belt runs.
        return drill.Outlet is { } outlet
            ? new Room(new Vec(outlet.X, 0.5, outlet.Z + 1 + (Way / 2)), new Vec(0.5, 0.4, Way / 2), Turn.None).At(spot.At, spot.Turn)
            : null;
    }

    private static List<Place> Choose(List<Place> places, double[] amounts, int? limit, out bool more)
    {
        var most = limit ?? int.MaxValue;
        var best = Fill(places, amounts, [], most, limit == null);
        // Taking one or two out and filling up again finds what choosing one at a time misses.
        for (var better = true; better;)
        {
            better = false;
            for (var i = 0; i < best.Count && !better; i++)
            {
                for (var j = i; j < best.Count && !better; j++)
                {
                    var kept = best.Where((_, k) => k != i && k != j).ToList();
                    var tried = Fill(places, amounts, kept, most, limit == null);
                    if (Compare(tried, best, amounts) > 0)
                    {
                        best = tried;
                        better = true;
                    }
                }
            }
        }
        var ordered = InOrder(best, amounts);
        var all = ordered.Aggregate(default(Set), (sum, p) => sum.With(p.Cover));
        more = places.Any(p => p.Cover.Without(all).Count > 0 && !best.Any(b => b.Hits(p)));
        return ordered;
    }

    private static List<Place> Fill(List<Place> places, double[] amounts, List<Place> start, int most, bool worthOnly)
    {
        var chosen = start.ToList();
        var covered = chosen.Aggregate(default(Set), (all, p) => all.With(p.Cover));
        var left = places.Where(p => !chosen.Any(c => c.Hits(p))).ToList();
        while (chosen.Count < most && left.Count > 0)
        {
            Place? next = null;
            var gain = 0.0;
            var size = 0;
            foreach (var place in left)
            {
                var added = place.Cover.Without(covered);
                var worth = added.Sum(amounts);
                if (worth > gain || (worth == gain && worth > 0 && place.Cover.Count > size))
                {
                    next = place;
                    gain = worth;
                    size = place.Cover.Count;
                }
            }
            if (next == null || (worthOnly && chosen.Count > 0 && next.Cover.Without(covered).Count < Worth))
            {
                break;
            }
            chosen.Add(next);
            covered = covered.With(next.Cover);
            left.RemoveAll(p => p.Hits(next) || p.Cover.Without(covered).Count == 0);
        }
        return chosen;
    }

    /// <summary>More ore first, then fewer miners, then more veins for each of them: a miner is as fast as it has veins.</summary>
    private static int Compare(List<Place> a, List<Place> b, double[] amounts)
    {
        double Ore(List<Place> places)
        {
            return Math.Round(places.Aggregate(default(Set), (all, p) => all.With(p.Cover)).Sum(amounts));
        }
        var ore = Ore(a).CompareTo(Ore(b));
        if (ore != 0)
        {
            return ore;
        }
        var fewer = b.Count.CompareTo(a.Count);
        return fewer != 0 ? fewer : a.Sum(p => p.Cover.Count).CompareTo(b.Sum(p => p.Cover.Count));
    }

    /// <summary>The one that brings the most first.</summary>
    private static List<Place> InOrder(List<Place> places, double[] amounts)
    {
        var left = places.ToList();
        var ordered = new List<Place>();
        var covered = default(Set);
        while (left.Count > 0)
        {
            var next = left.OrderByDescending(p => p.Cover.Without(covered).Sum(amounts)).First();
            left.Remove(next);
            ordered.Add(next);
            covered = covered.With(next.Cover);
        }
        return ordered;
    }

    private static double Square(double x)
    {
        return x * x;
    }

    /// <summary>A miner where it fits, the veins it reaches and the way its belt takes.</summary>
    private sealed class Place(Spot spot, Set cover, Room? way)
    {
        private readonly List<Room> _rooms = spot.Kind.Rooms.Select(r => r.At(spot.At, spot.Turn)).ToList();

        public Spot Spot { get; } = spot;

        public Set Cover { get; } = cover;

        public Room? Way { get; } = way;

        public bool Hits(Place other)
        {
            if (Spot.At.To(other.Spot.At) > Spot.Kind.Reach + other.Spot.Kind.Reach + Miners.Way)
            {
                return false;
            }
            return _rooms.Any(r => other._rooms.Any(o => o.Touches(r)))
                || (Way is { } way && other._rooms.Any(o => o.Touches(way)))
                || (other.Way is { } theirs && _rooms.Any(r => r.Touches(theirs)));
        }
    }

    /// <summary>Some of a patch's veins, by their place in its list.</summary>
    private readonly struct Set(ulong low, ulong high) : IEquatable<Set>
    {
        private readonly ulong _low = low;
        private readonly ulong _high = high;

        public int Count => Bits(_low) + Bits(_high);

        public bool Has(int i)
        {
            return i < 64 ? (_low >> i & 1) != 0 : (_high >> (i - 64) & 1) != 0;
        }

        public Set With(int i)
        {
            return i < 64 ? new Set(_low | (1UL << i), _high) : new Set(_low, _high | (1UL << (i - 64)));
        }

        public Set With(Set other)
        {
            return new Set(_low | other._low, _high | other._high);
        }

        public Set Without(Set other)
        {
            return new Set(_low & ~other._low, _high & ~other._high);
        }

        public double Sum(double[] amounts)
        {
            var sum = 0.0;
            for (var i = 0; i < amounts.Length; i++)
            {
                sum += Has(i) ? amounts[i] : 0;
            }
            return sum;
        }

        public bool Equals(Set other)
        {
            return _low == other._low && _high == other._high;
        }

        public override bool Equals(object? obj)
        {
            return obj is Set other && Equals(other);
        }

        public override int GetHashCode()
        {
            return (_low * 31 + _high).GetHashCode();
        }

        private static int Bits(ulong x)
        {
            var count = 0;
            for (; x != 0; x &= x - 1)
            {
                count++;
            }
            return count;
        }
    }
}
