namespace Dsp.Chores;

/// <summary>The power towers a plan needs, and what comes of them.</summary>
public sealed class Wires
{
    public List<Spot> Towers { get; internal set; } = [];

    /// <summary>How many of the towers, from the first, serve the buildings the player carries; the rest only serve the others.</summary>
    public int ForCarried { get; internal set; }

    /// <summary>How many buildings are to be on a grid.</summary>
    public int Needy { get; internal set; }

    /// <summary>How many of them end up on no grid that has power.</summary>
    public int Dark { get; internal set; }

    /// <summary>Whether everything in the plan ends up on a grid that has power.</summary>
    public bool Connected => Needy > 0 && Dark == 0;

    /// <summary>How far the nearest power is from the plan, in metres; none on this planet when it has no value.</summary>
    public double? Away { get; internal set; }

    /// <summary>Whether that power stands where the player can't build, but near enough that they could from between the two.</summary>
    public bool PlayerTooFar { get; internal set; }
}

/// <summary>Brings power to what is planned, with towers from the nearest grid.</summary>
internal sealed class Wiring
{
    /// <summary>How many towers the lines to the grid may take together before they are left to the player.</summary>
    private const int LongestLine = 12;

    /// <summary>How far apart the places looked at for a tower are, in metres.</summary>
    private const double Step = 2;

    /// <summary>The same for a second look, where the first finds none: between launchers the places are less than a metre wide.</summary>
    private const double FineStep = 0.5;

    /// <summary>A little less than the game allows, for the rounding on its side.</summary>
    private const double Margin = 0.3;

    /// <summary>How many times the player's reach a line may span: from its middle both ends are in reach, with room to spare.</summary>
    private const double NearEnough = 1.5;

    /// <summary>How many buildings without power are looked round at once for a tower's place.</summary>
    private const int Together = 6;

    private readonly Ground _ground;
    private readonly Site _site;
    private readonly Kind _tower;
    private readonly bool _fed;

    /// <summary>What is on the grid, planned towers included.</summary>
    private readonly List<Node> _live;

    /// <summary>What is planned and carries power, but isn't joined to the grid.</summary>
    private readonly List<Node> _loose = [];

    private readonly List<Spot> _towers = [];
    private int _inLines;

    private Wiring(Ground ground, Site site, Kind tower)
    {
        _ground = ground;
        _site = site;
        _tower = tower;
        // Towers stand within the player's reach, so what is farther than a line past that can't be joined.
        _live = ground.Grid
            .Where(n => n.At.To(ground.Player) < ground.Reach + Math.Max(n.Connects, tower.Connects))
            .ToList();
        _fed = _live.Count > 0;
    }

    /// <param name="site">The land with the plan on it; the towers are added to it.</param>
    /// <param name="needy">What is to get power, all of one kind, the best first.</param>
    /// <param name="carriers">What is planned and carries power itself, likewise.</param>
    public static Wires Lay(Ground ground, Site site, Kind tower, IReadOnlyList<Spot> needy, IReadOnlyList<Spot> carriers)
    {
        var all = needy.Concat(carriers).ToList();
        var wires = new Wires { Needy = all.Count };
        if (all.Count == 0)
        {
            return wires;
        }
        if (ground.Grid.OrderBy(n => all.Min(s => n.At.To(s.At))).FirstOrDefault() is { } nearest)
        {
            wires.Away = all.Min(s => nearest.At.To(s.At));
            wires.PlayerTooFar = wires.Away < NearEnough * ground.Reach && nearest.At.To(ground.Player) > ground.Reach;
        }

        var wiring = new Wiring(ground, site, tower);
        var nodes = carriers.Select(NodeOf).ToList();
        // What the player carries gets its towers first, so that they do without those of what stays out.
        var carried = all[0].Kind.Carried;
        if (carried > 0)
        {
            wiring.Bring(needy.Take(carried).ToList(), nodes.Take(carried));
            wires.ForCarried = wiring._towers.Count;
        }
        if (carried < all.Count)
        {
            wiring.Bring(needy, nodes.Skip(carried));
        }
        wires.Towers = wiring._towers;
        wires.Dark = wiring._fed
            ? needy.Count(n => !Powered(n.At, wiring._live)) + nodes.Count(n => !wiring._live.Contains(n))
            : all.Count;
        return wires;
    }

    private void Bring(IReadOnlyList<Spot> needy, IEnumerable<Node> carriers)
    {
        _loose.AddRange(carriers);
        var hopeless = new HashSet<Spot>();
        while (true)
        {
            var open = needy
                .Where(n => !hopeless.Contains(n) && !Powered(n.At, _live.Concat(_loose)))
                .ToList();
            if (open.Count == 0)
            {
                break;
            }
            var places = open.Select(n => n.At).ToList();
            if ((Best(places, Step) ?? Best(places, FineStep)) is { } next)
            {
                Put(next);
                _loose.Add(NodeOf(next));
            }
            else
            {
                // No tower fits beside these; the others still get theirs.
                hopeless.UnionWith(open.Take(Together));
            }
        }
        Join();
    }

    /// <summary>The place for a tower that powers the most of what has none.</summary>
    private Spot? Best(List<Vec> open, double step)
    {
        Spot? best = null;
        var most = 0;
        var shortest = 0.0;
        foreach (var at in open.Take(Together).SelectMany(o => Around(o, _tower.Powers - Margin, step)).Distinct())
        {
            var powers = open.Count(o => o.To(at) < _tower.Powers - Margin);
            if (powers < most)
            {
                continue;
            }
            // Among equals the one nearest to power makes the shortest line.
            var line = _live.Concat(_loose).Select(n => n.At.To(at)).DefaultIfEmpty(0).Min();
            var spot = new Spot(_tower, at, Turn.Standing(at, 0));
            if ((best == null || powers > most || line < shortest) && Fits(spot, []))
            {
                best = spot;
                most = powers;
                shortest = line;
            }
        }
        return best;
    }

    /// <summary>Joins what is loose to the grid and to each other, the shortest gap first. A line that can't be finished isn't begun.</summary>
    private void Join()
    {
        if (_live.Count == 0 && _loose.Count > 0)
        {
            // Without a grid the towers still become one, for the player to feed.
            _live.Add(_loose[0]);
            _loose.RemoveAt(0);
        }
        var given = new HashSet<Node>();
        while (_loose.Any(n => !given.Contains(n)))
        {
            var (from, to) = Nearest(_loose.Where(n => !given.Contains(n)));
            if (Line(from, to) is not { } line)
            {
                given.Add(to);
                continue;
            }
            foreach (var spot in line)
            {
                Put(spot);
                _live.Add(NodeOf(spot));
            }
            _inLines += line.Count;
            _loose.Remove(to);
            _live.Add(to);
            // What was out of reach may be near to this.
            given.Clear();
        }
    }

    private (Node From, Node To) Nearest(IEnumerable<Node> loose)
    {
        var best = default((Node From, Node To));
        var least = double.MaxValue;
        foreach (var to in loose)
        {
            foreach (var from in _live)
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

    /// <summary>The towers between two nodes, none when they reach each other; no value when there is no way.</summary>
    private List<Spot>? Line(Node from, Node to)
    {
        var line = new List<Spot>();
        var end = from;
        while (end.At.To(to.At) >= Math.Max(end.Connects, to.Connects) - Margin)
        {
            if (_inLines + line.Count == LongestLine || (Toward(end, to, line, Step) ?? Toward(end, to, line, FineStep)) is not { } next)
            {
                return null;
            }
            line.Add(next);
            end = NodeOf(next);
        }
        return line;
    }

    /// <summary>The next tower of a line: as far on as a line reaches, and beside the straight way where that is taken.</summary>
    private Spot? Toward(Node from, Node to, List<Spot> line, double step)
    {
        var reach = Math.Max(from.Connects, _tower.Connects) - Margin;
        return Around(from.At, reach, step)
            .Where(at => at.To(to.At) < from.At.To(to.At) - Step)
            .OrderBy(at => at.To(to.At))
            .Select(at => new Spot(_tower, at, Turn.Standing(at, 0)))
            .FirstOrDefault(s => Fits(s, line));
    }

    /// <param name="line">Towers of a line that isn't on the land yet.</param>
    private bool Fits(Spot spot, List<Spot> line)
    {
        // The game keeps power lines' ends 3.5 m apart; two of the widest towers need twice their own reach.
        return !_live.Concat(_loose).Any(n => n.At.To(spot.At) < 3.6)
            && !line.Any(l => l.At.To(spot.At) < Math.Max(3.6, 2 * _tower.Reach))
            && _site.Takes(spot);
    }

    private void Put(Spot spot)
    {
        _towers.Add(spot);
        _site.Add(spot);
    }

    private IEnumerable<Vec> Around(Vec middle, double far, double step)
    {
        var flat = new Flat(middle, _ground.Radius);
        var steps = (int)(far / step);
        for (var i = -steps; i <= steps; i++)
        {
            for (var j = -steps; j <= steps; j++)
            {
                var at = _ground.Snap(flat.At(i * step, j * step));
                if (at.To(middle) < far)
                {
                    yield return at;
                }
            }
        }
    }

    private static bool Powered(Vec at, IEnumerable<Node> nodes)
    {
        return nodes.Any(n => n.At.To(at) < n.Powers - Margin);
    }

    private static Node NodeOf(Spot spot)
    {
        return new Node { At = spot.At, Connects = spot.Kind.Connects, Powers = spot.Kind.Powers };
    }
}
