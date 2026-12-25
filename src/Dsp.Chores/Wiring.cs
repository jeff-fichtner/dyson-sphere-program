namespace Dsp.Chores;

/// <summary>The power towers a plan needs, and what comes of them.</summary>
public sealed class Wires
{
    public List<Spot> Towers { get; } = [];

    /// <summary>Whether everything in the plan ends up on a grid that has power.</summary>
    public bool Connected { get; internal set; }

    /// <summary>How far the nearest power is from the plan, in metres; none on this planet when it has no value.</summary>
    public double? Away { get; internal set; }
}

/// <summary>Brings power to what is planned, with towers from the nearest grid.</summary>
internal static class Wiring
{
    /// <summary>How many towers a line to the grid may take before it is left to the player.</summary>
    private const int LongestLine = 12;

    /// <summary>How far apart the places looked at for a tower are, in metres.</summary>
    private const double Step = 2;

    /// <summary>A little less than the game allows, for the rounding on its side.</summary>
    private const double Margin = 0.3;

    /// <param name="site">The land with the plan on it; the towers are added to it.</param>
    /// <param name="needy">What is to get power.</param>
    /// <param name="carriers">What is planned and carries power itself.</param>
    public static Wires Lay(Ground ground, Site site, Kind tower, IReadOnlyList<Spot> needy, IReadOnlyList<Spot> carriers)
    {
        var wires = new Wires();
        var planned = carriers.Select(NodeOf).ToList();
        if (needy.Count + planned.Count == 0)
        {
            return wires;
        }
        var all = needy.Concat(carriers).ToList();
        // Towers stand within the player's reach, so what is farther than a line past that can't be joined.
        var grid = ground.Grid.Where(n => n.At.To(ground.Player) < ground.Reach + Math.Max(n.Connects, tower.Connects)).ToList();
        wires.Away = ground.Grid.Count == 0 ? null : all.Min(s => ground.Grid.Min(n => n.At.To(s.At)));

        Tower? Best(IReadOnlyList<Vec> open)
        {
            Tower? best = null;
            foreach (var at in open.Take(6).SelectMany(o => Around(ground, o, tower.Powers - Margin)))
            {
                var spot = new Spot(tower, at, Turn.Standing(at, 0));
                var powers = open.Count(o => o.To(at) < tower.Powers - Margin);
                if (powers == 0 || (best != null && powers < best.Powers))
                {
                    continue;
                }
                // Among equals the one nearest to power makes the shortest line.
                var line = grid.Concat(planned).Select(n => n.At.To(at)).DefaultIfEmpty(0).Min();
                if ((best == null || powers > best.Powers || line < best.Line) && Fits(grid, site, planned, spot))
                {
                    best = new Tower(spot, powers, line);
                }
            }
            return best;
        }

        void Put(Spot spot)
        {
            wires.Towers.Add(spot);
            planned.Add(NodeOf(spot));
            site.Add(spot);
        }

        while (true)
        {
            var open = needy
                .Select(n => n.At)
                .Where(at => !grid.Concat(planned).Any(n => n.At.To(at) < n.Powers - Margin))
                .ToList();
            if (open.Count == 0)
            {
                break;
            }
            if (Best(open) is not { } next)
            {
                return wires;
            }
            Put(next.Spot);
        }

        wires.Connected = Join(ground, grid, site, tower, planned, Put);
        return wires;
    }

    /// <summary>Joins the planned towers to the grid and to each other, the shortest gap first.</summary>
    private static bool Join(Ground ground, List<Node> grid, Site site, Kind tower, List<Node> planned, Action<Spot> put)
    {
        if (planned.Count == 0)
        {
            return true;
        }
        var live = grid.ToList();
        if (live.Count == 0)
        {
            // Without a grid the towers still become one, for the player to feed.
            live.Add(planned[0]);
        }
        var loose = planned.Except(live).ToList();
        for (var line = 0; loose.Count > 0;)
        {
            var (from, to) = Nearest(live, loose);
            var gap = from.At.To(to.At);
            if (gap < Math.Max(from.Connects, to.Connects) - Margin)
            {
                loose.Remove(to);
                live.Add(to);
                continue;
            }
            if (++line > LongestLine || Toward(ground, grid, site, tower, planned, from, to) is not { } next)
            {
                return false;
            }
            put(next);
            live.Add(planned[planned.Count - 1]);
        }
        return grid.Count > 0;
    }

    private static (Node From, Node To) Nearest(List<Node> live, List<Node> loose)
    {
        var best = (From: live[0], To: loose[0]);
        var least = double.MaxValue;
        foreach (var to in loose)
        {
            foreach (var from in live)
            {
                var gap = from.At.To(to.At);
                if (gap < least)
                {
                    least = gap;
                    best = (from, to);
                }
            }
        }
        return best;
    }

    /// <summary>The next tower of a line: as far on as a line reaches, and beside the straight way where that is taken.</summary>
    private static Spot? Toward(Ground ground, List<Node> grid, Site site, Kind tower, List<Node> planned, Node from, Node to)
    {
        var reach = Math.Max(from.Connects, tower.Connects) - Margin;
        return Around(ground, from.At, reach)
            .Where(at => at.To(to.At) < from.At.To(to.At) - Step)
            .OrderBy(at => at.To(to.At))
            .Select(at => new Spot(tower, at, Turn.Standing(at, 0)))
            .FirstOrDefault(s => Fits(grid, site, planned, s));
    }

    private static bool Fits(List<Node> grid, Site site, List<Node> planned, Spot spot)
    {
        // The game keeps power lines' ends 3.5 m apart.
        return !grid.Concat(planned).Any(n => n.At.To(spot.At) < 3.6) && site.Takes(spot);
    }

    private static IEnumerable<Vec> Around(Ground ground, Vec middle, double far)
    {
        var flat = new Flat(middle, ground.Radius);
        var steps = (int)(far / Step);
        for (var i = -steps; i <= steps; i++)
        {
            for (var j = -steps; j <= steps; j++)
            {
                var at = ground.Snap(flat.At(i * Step, j * Step));
                if (at.To(middle) < far)
                {
                    yield return at;
                }
            }
        }
    }

    private static Node NodeOf(Spot spot)
    {
        return new Node { At = spot.At, Connects = spot.Kind.Connects, Powers = spot.Kind.Powers };
    }

    private sealed class Tower(Spot spot, int powers, double line)
    {
        public Spot Spot { get; } = spot;

        public int Powers { get; } = powers;

        public double Line { get; } = line;
    }
}
