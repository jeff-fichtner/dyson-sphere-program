namespace Dsp.Chores;

/// <summary>A building that can be placed, with the numbers the game has for it.</summary>
public sealed class Kind
{
    public int Item { get; set; }

    public string Name { get; set; } = "";

    /// <summary>What nothing else may stand in, from the building's own middle.</summary>
    public List<Room> Rooms { get; set; } = [];

    /// <summary>Where it needs dry land under it.</summary>
    public List<Vec> Feet { get; set; } = [];

    /// <summary>How far a power line reaches from it, in metres; 0 when it carries none.</summary>
    public double Connects { get; set; }

    /// <summary>How far around it buildings get power, in metres.</summary>
    public double Powers { get; set; }

    /// <summary>How many the player carries.</summary>
    public int Carried { get; set; }

    /// <summary>Whether the player has researched it.</summary>
    public bool Known { get; set; }

    /// <summary>Places the game keeps this building away from, each with its distance.</summary>
    public List<Clearance> Clearances { get; set; } = [];

    /// <summary>Whether it shoots sails.</summary>
    public bool Launches { get; set; }

    /// <summary>How far the game keeps it from launchers, in metres; 0 when they shoot over it.</summary>
    public double FromLaunchers { get; set; }

    public double Reach => Rooms.Count == 0 ? 0 : Rooms.Max(r => r.Centre.Length + r.Reach);
}

public sealed class Clearance
{
    public Vec At { get; set; }

    public double Distance { get; set; }

    /// <summary>How far behind the building's middle the distance is measured from, in metres.</summary>
    public double Behind { get; set; }
}

/// <summary>A power line's end that stands and has power.</summary>
public sealed class Node
{
    public Vec At { get; set; }

    public double Connects { get; set; }

    public double Powers { get; set; }
}

/// <summary>One building as it would be placed.</summary>
public sealed class Spot(Kind kind, Vec at, Turn turn)
{
    public Kind Kind { get; } = kind;

    public Vec At { get; } = at;

    public Turn Turn { get; } = turn;
}

/// <summary>The land around the player: how far they build from where they stand, what is in the way, and where there is power.</summary>
public sealed class Ground
{
    /// <summary>From the middle of the planet to what stands on it, in metres.</summary>
    public double Radius { get; set; }

    public Vec Player { get; set; }

    public double Reach { get; set; }

    /// <summary>What stands, is planned or lies in the way: the game keeps every building off the veins, belts too.</summary>
    public List<Room> Standing { get; set; } = [];

    public List<Node> Grid { get; set; } = [];

    /// <summary>Whether a building's foot can stand there.</summary>
    public Func<Vec, bool> Dry { get; set; } = _ => true;

    /// <summary>The nearest place on the game's building grid.</summary>
    public Func<Vec, Vec> Snap { get; set; } = at => at;

    /// <summary>Places the game has refused, with the building that was to stand there.</summary>
    public List<Spot> Refused { get; } = [];

    public bool InReach(Vec at)
    {
        return at.To(Player) < Reach - 0.5;
    }
}

/// <summary>The land with what is planned on it so far: says where a building still fits.</summary>
internal sealed class Site
{
    /// <summary>How near to a refused place the same building isn't tried again, in metres.</summary>
    private const double Shunned = 1.2;

    private const double Cell = 12;

    private readonly Ground _ground;
    private readonly Dictionary<(int, int, int), List<Room>> _cells = [];
    private readonly List<Room> _large = [];

    /// <summary>The launchers planned here; those that stand are among the clearances.</summary>
    private readonly List<Vec> _launchers = [];

    public Site(Ground ground)
    {
        _ground = ground;
        foreach (var room in ground.Standing)
        {
            Add(room);
        }
    }

    public void Add(Spot spot)
    {
        foreach (var room in spot.Kind.Rooms)
        {
            Add(room.At(spot.At, spot.Turn));
        }
        if (spot.Kind.Launches)
        {
            _launchers.Add(spot.At);
        }
    }

    public void Add(Room room)
    {
        if (room.Reach > Cell)
        {
            _large.Add(room);
            return;
        }
        var key = Key(room.Centre);
        if (!_cells.TryGetValue(key, out var there))
        {
            _cells[key] = there = [];
        }
        there.Add(room);
    }

    /// <summary>Whether a building can stand there: in reach, on dry land, clear of everything and of what the game keeps it away from.</summary>
    public bool Takes(Spot spot)
    {
        return _ground.InReach(spot.At)
            && !spot.Kind.Clearances.Any(c => c.At.To(spot.At + (spot.Turn * new Vec(0, 0, -c.Behind))) < c.Distance)
            && !_launchers.Any(l => l.To(spot.At) < spot.Kind.FromLaunchers)
            && !_ground.Refused.Any(r => r.Kind.Item == spot.Kind.Item && r.At.To(spot.At) < Shunned)
            && spot.Kind.Feet.All(f => _ground.Dry(spot.At + (spot.Turn * f)))
            && Free(spot);
    }

    public bool Free(Spot spot)
    {
        return spot.Kind.Rooms.All(r => Free(r.At(spot.At, spot.Turn)));
    }

    public bool Free(Room room)
    {
        if (_large.Any(l => l.Touches(room)))
        {
            return false;
        }
        var (x, y, z) = Key(room.Centre);
        // Two rooms that touch are at most a cell and this room's reach apart.
        var around = (int)Math.Ceiling((Cell + room.Reach) / Cell);
        for (var i = x - around; i <= x + around; i++)
        {
            for (var j = y - around; j <= y + around; j++)
            {
                for (var k = z - around; k <= z + around; k++)
                {
                    if (_cells.TryGetValue((i, j, k), out var there) && there.Any(t => t.Touches(room)))
                    {
                        return false;
                    }
                }
            }
        }
        return true;
    }

    private static (int X, int Y, int Z) Key(Vec at)
    {
        return ((int)Math.Floor(at.X / Cell), (int)Math.Floor(at.Y / Cell), (int)Math.Floor(at.Z / Cell));
    }
}

/// <summary>Flat ground around a place, to lay things out on: east and north of it, in metres along the ground.</summary>
internal sealed class Flat(Vec middle, double radius)
{
    private readonly Turn _turn = Turn.Standing(middle, 0);

    public Vec At(double east, double north)
    {
        var far = Math.Sqrt((east * east) + (north * north));
        if (far == 0)
        {
            return middle.Unit * radius;
        }
        var angle = far / radius;
        var along = _turn * new Vec(east / far, 0, north / far);
        return ((middle.Unit * Math.Cos(angle)) + (along * Math.Sin(angle))) * radius;
    }

    public (double East, double North) Of(Vec at)
    {
        var local = _turn.Back * at.Unit;
        var away = Math.Sqrt((local.X * local.X) + (local.Z * local.Z));
        if (away < 1e-12)
        {
            return (0, 0);
        }
        var far = Math.Atan2(away, local.Y) * radius;
        return (local.X / away * far, local.Z / away * far);
    }
}
