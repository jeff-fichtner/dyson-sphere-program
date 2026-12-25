namespace Dsp.Chores;

/// <summary>A planet's way round its star, or round the planet it is a moon of. Lengths are in metres of the universe, times in seconds.</summary>
public sealed class Globe
{
    /// <summary>The game's number for it, which counts up from the star's.</summary>
    public int Id { get; set; }

    public double Radius { get; set; }

    public double OrbitRadius { get; set; }

    public double OrbitPeriod { get; set; }

    /// <summary>Where on its orbit it was at the start of time, in degrees.</summary>
    public double OrbitPhase { get; set; }

    public Turn Orbit { get; set; } = Turn.None;

    public double DayPeriod { get; set; }

    public double DayPhase { get; set; }

    /// <summary>How its axis stands.</summary>
    public Turn Axis { get; set; } = Turn.None;

    /// <summary>The planet it goes round, by its number; 0 for the star.</summary>
    public int Around { get; set; }
}

/// <summary>An orbit of a swarm of solar sails.</summary>
public sealed class SailOrbit
{
    public int Id { get; set; }

    public double Radius { get; set; }

    /// <summary>The direction it is seen from as a circle.</summary>
    public Vec Up { get; set; }
}

/// <summary>The star the player is at, and its planets: where everything stands at any time.</summary>
public sealed class Sky
{
    public List<Globe> Globes { get; set; } = [];

    /// <summary>The planet that is built on.</summary>
    public int Here { get; set; }

    /// <summary>The time in the game, in seconds.</summary>
    public double Now { get; set; }

    /// <summary>The swarm's orbits that take sails.</summary>
    public List<SailOrbit> Orbits { get; set; } = [];

    /// <summary>How far past the horizon a ray receiver still gets light, from the size of the Dyson sphere.</summary>
    public double Glow { get; set; }

    public Globe Ground => Globe(Here);

    public Globe Globe(int id)
    {
        return Globes.Single(g => g.Id == id);
    }

    /// <summary>Where a planet's middle is, from the star.</summary>
    public Vec Middle(Globe globe, double time)
    {
        var angle = ((time / globe.OrbitPeriod) + (globe.OrbitPhase / 360)) * 2 * Math.PI;
        var at = globe.Orbit * new Vec(Math.Cos(angle) * globe.OrbitRadius, 0, Math.Sin(angle) * globe.OrbitRadius);
        return globe.Around == 0 ? at : at + Middle(Globe(globe.Around), time);
    }

    public Turn Facing(Globe globe, double time)
    {
        var day = (time / globe.DayPeriod) + (globe.DayPhase / 360);
        return globe.Axis * Turn.About(-Vec.Up, (day - Math.Floor(day)) * 360);
    }

    /// <summary>Times that together stand for the long run: one in each part of many of the longest rounds, by chance within it, for even steps fall in with the days.</summary>
    public double[] Times(int count)
    {
        var longest = Globes.Max(g => Math.Max(Math.Abs(g.OrbitPeriod), Math.Abs(g.DayPeriod)));
        var step = longest * 200 / count;
        // Always the same ones, so that the same place gets the same share.
        var chance = new Random(1);
        return Enumerable.Range(0, count)
            .Select(i => Now + ((i + chance.NextDouble()) * step))
            .ToArray();
    }
}

/// <summary>What looks at the sky from a place on the ground, and how much of the time it has something to look at.</summary>
internal abstract class Watcher
{
    /// <summary>The part of what it can do that it does at that moment, from 0 to 1.</summary>
    public abstract double At(Vec up, int moment);

    public abstract int Moments { get; }

    public double Share(Vec at)
    {
        var up = at.Unit;
        var sum = 0.0;
        for (var i = 0; i < Moments; i++)
        {
            sum += At(up, i);
        }
        return sum / Moments;
    }
}

/// <summary>An EM-rail ejector that shoots at one orbit of the swarm (<c>EjectorComponent.InternalUpdate</c>).</summary>
internal sealed class LauncherSky : Watcher
{
    /// <summary>The lowest and the highest it aims, as the sine of the angle above the horizon.</summary>
    private const double Lowest = 0.08715574;

    private const double Highest = 0.8660254;

    /// <summary>How far round a planet the way of a sail is blocked, in metres.</summary>
    private const double Clearance = 120;

    private readonly Moment[] _moments;
    private readonly double _orbit;
    private readonly double _pivot;
    private readonly double _arm;

    /// <param name="ground">From the middle of the planet to the ground, in metres.</param>
    /// <param name="pivot">How high over the ground it turns.</param>
    /// <param name="muzzle">How high over the ground its muzzle is when it points at the horizon.</param>
    public LauncherSky(Sky sky, SailOrbit orbit, double ground, double pivot, double muzzle, double[] times)
    {
        _orbit = orbit.Radius;
        _pivot = ground + pivot;
        _arm = muzzle - pivot;
        var here = sky.Ground;
        var star = here.Id / 100 * 100;
        // The game looks no farther than two planets past its own.
        var others = sky.Globes
            .Where(g => g.Id != here.Id && g.Id > star && g.Id <= here.Id + 2)
            .ToList();
        _moments = times
            .Select(time =>
            {
                var middle = sky.Middle(here, time);
                var back = sky.Facing(here, time).Back;
                return new Moment(
                    back * -middle,
                    back * orbit.Up,
                    others.Select(o => (back * (sky.Middle(o, time) - middle), Square(o.Radius + Clearance))).ToArray());
            })
            .ToArray();
    }

    public override int Moments => _moments.Length;

    public override double At(Vec up, int moment)
    {
        var now = _moments[moment];
        // Raising the muzzle lifts it a few metres of the thousands to the orbit: the height at the horizon will do to find the angle.
        var from = up * (_pivot + _arm);
        var target = now.Star + (now.Pole.Cross(now.Star - from).Unit * _orbit);
        var way = (target - from).Unit;
        var height = way.Dot(up);
        if (height < Lowest || height > Highest)
        {
            return 0;
        }
        from = up * (_pivot + (_arm / Math.Sqrt(1 - (height * height))));
        foreach (var (at, wide) in now.Others)
        {
            var to = at - from;
            var along = to.Dot(way);
            if (along > 0 && to.Dot(to) - (along * along) < wide)
            {
                return 0;
            }
        }
        return 1;
    }

    private static double Square(double x)
    {
        return x * x;
    }

    /// <summary>The sky as the ground sees it.</summary>
    private readonly struct Moment(Vec star, Vec pole, (Vec At, double Wide)[] others)
    {
        public Vec Star { get; } = star;

        public Vec Pole { get; } = pole;

        public (Vec At, double Wide)[] Others { get; } = others;
    }
}

/// <summary>A ray receiver without a lens, whose power follows the sun's height (<c>PowerGeneratorComponent.EnergyCap_Gamma_Req</c>).</summary>
internal sealed class ReceiverSky(Sky sky, double[] times) : Watcher
{
    private readonly Vec[] _suns = times
        .Select(time => (sky.Facing(sky.Ground, time).Back * -sky.Middle(sky.Ground, time)).Unit)
        .ToArray();

    public override int Moments => _suns.Length;

    public override double At(Vec up, int moment)
    {
        var strength = ((_suns[moment].Dot(up) + (sky.Glow * 0.8)) * 6) + 0.5;
        return Math.Max(0, Math.Min(1, strength));
    }
}
