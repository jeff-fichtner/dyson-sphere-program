namespace Dsp.Chores;

/// <summary>A place or a direction, in metres from the middle of the planet unless it says otherwise.</summary>
public readonly struct Vec(double x, double y, double z)
{
    public double X { get; } = x;

    public double Y { get; } = y;

    public double Z { get; } = z;

    public static Vec Up => new(0, 1, 0);

    public double Length => Math.Sqrt(Dot(this));

    public Vec Unit
    {
        get
        {
            var length = Length;
            return length == 0 ? this : this * (1 / length);
        }
    }

    public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Vec operator *(Vec a, double by) => new(a.X * by, a.Y * by, a.Z * by);

    public static Vec operator -(Vec a) => new(-a.X, -a.Y, -a.Z);

    public double Dot(Vec b)
    {
        return (X * b.X) + (Y * b.Y) + (Z * b.Z);
    }

    public Vec Cross(Vec b)
    {
        return new Vec((Y * b.Z) - (Z * b.Y), (Z * b.X) - (X * b.Z), (X * b.Y) - (Y * b.X));
    }

    public double To(Vec b)
    {
        return (this - b).Length;
    }

    public override string ToString()
    {
        return $"({X:0.0}, {Y:0.0}, {Z:0.0})";
    }
}

/// <summary>How a thing is turned, as the game writes it (a quaternion).</summary>
public readonly struct Turn(double x, double y, double z, double w)
{
    public double X { get; } = x;

    public double Y { get; } = y;

    public double Z { get; } = z;

    public double W { get; } = w;

    public static Turn None => new(0, 0, 0, 1);

    public Turn Back => new(-X, -Y, -Z, W);

    public static Turn operator *(Turn a, Turn b)
    {
        return new Turn(
            (a.W * b.X) + (a.X * b.W) + (a.Y * b.Z) - (a.Z * b.Y),
            (a.W * b.Y) + (a.Y * b.W) + (a.Z * b.X) - (a.X * b.Z),
            (a.W * b.Z) + (a.Z * b.W) + (a.X * b.Y) - (a.Y * b.X),
            (a.W * b.W) - (a.X * b.X) - (a.Y * b.Y) - (a.Z * b.Z));
    }

    public static Vec operator *(Turn q, Vec v)
    {
        var axis = new Vec(q.X, q.Y, q.Z);
        var twice = axis.Cross(v) * 2;
        return v + (twice * q.W) + axis.Cross(twice);
    }

    public static Turn About(Vec axis, double degrees)
    {
        var half = degrees * Math.PI / 360;
        var along = axis.Unit * Math.Sin(half);
        return new Turn(along.X, along.Y, along.Z, Math.Cos(half));
    }

    /// <summary>Upright at a place on the planet, and turned from north by <paramref name="yaw"/> degrees, as the game's own tool stands a building (<c>Maths.SphericalRotation</c>).</summary>
    public static Turn Standing(Vec at, double yaw)
    {
        var up = at.Unit;
        var side = up.Cross(Vec.Up);
        var forward = side.Length < 1e-5 ? new Vec(0, 0, Math.Sign(up.Y)) : side.Cross(up).Unit;
        return From(up.Cross(forward), up, forward) * About(Vec.Up, yaw);
    }

    private static Turn From(Vec right, Vec up, Vec forward)
    {
        var trace = right.X + up.Y + forward.Z;
        if (trace > 0)
        {
            var s = Math.Sqrt(trace + 1) * 2;
            return new Turn((up.Z - forward.Y) / s, (forward.X - right.Z) / s, (right.Y - up.X) / s, s / 4);
        }
        if (right.X > up.Y && right.X > forward.Z)
        {
            var s = Math.Sqrt(1 + right.X - up.Y - forward.Z) * 2;
            return new Turn(s / 4, (up.X + right.Y) / s, (forward.X + right.Z) / s, (up.Z - forward.Y) / s);
        }
        if (up.Y > forward.Z)
        {
            var s = Math.Sqrt(1 + up.Y - right.X - forward.Z) * 2;
            return new Turn((up.X + right.Y) / s, s / 4, (forward.Y + up.Z) / s, (forward.X - right.Z) / s);
        }
        else
        {
            var s = Math.Sqrt(1 + forward.Z - right.X - up.Y) * 2;
            return new Turn((forward.X + right.Z) / s, (forward.Y + up.Z) / s, s / 4, (right.Y - up.X) / s);
        }
    }
}

/// <summary>The room a thing takes: a box, or a ball when it has a radius.</summary>
public readonly struct Room(Vec centre, Vec half, Turn turn, double radius = 0)
{
    public Vec Centre { get; } = centre;

    /// <summary>Half its width, height and depth.</summary>
    public Vec Half { get; } = half;

    public Turn Turn { get; } = turn;

    public double Radius { get; } = radius;

    /// <summary>How far it reaches from its centre.</summary>
    public double Reach => Half.Length + Radius;

    public static Room Ball(Vec centre, double radius)
    {
        return new Room(centre, default, Turn.None, radius);
    }

    /// <summary>The room of a part of a building that stands at a place.</summary>
    public Room At(Vec at, Turn standing)
    {
        return new Room(at + (standing * Centre), Half, standing * Turn, Radius);
    }

    public bool Touches(Room other)
    {
        var apart = other.Centre - Centre;
        var reach = Reach + other.Reach;
        if (apart.Dot(apart) >= reach * reach)
        {
            return false;
        }
        if (other.Radius > 0)
        {
            return Within(other.Centre, other.Radius);
        }
        if (Radius > 0)
        {
            return other.Within(Centre, Radius);
        }
        return !Parted(other, apart);
    }

    private bool Within(Vec point, double radius)
    {
        var local = Turn.Back * (point - Centre);
        var x = Math.Max(0, Math.Abs(local.X) - Half.X);
        var y = Math.Max(0, Math.Abs(local.Y) - Half.Y);
        var z = Math.Max(0, Math.Abs(local.Z) - Half.Z);
        var limit = radius + Radius;
        return (x * x) + (y * y) + (z * z) < limit * limit;
    }

    /// <summary>Whether some plane keeps two boxes apart: one along a face of either, or along an edge of each.</summary>
    private bool Parted(Room other, Vec apart)
    {
        var mine = (X: Turn * new Vec(1, 0, 0), Y: Turn * new Vec(0, 1, 0), Z: Turn * new Vec(0, 0, 1));
        var theirs = (X: other.Turn * new Vec(1, 0, 0), Y: other.Turn * new Vec(0, 1, 0), Z: other.Turn * new Vec(0, 0, 1));
        var a = Half;
        var b = other.Half;
        bool Clear(Vec axis)
        {
            if (axis.Dot(axis) < 1e-9)
            {
                return false;
            }
            var sum = (a.X * Math.Abs(axis.Dot(mine.X))) + (a.Y * Math.Abs(axis.Dot(mine.Y))) + (a.Z * Math.Abs(axis.Dot(mine.Z)))
                + (b.X * Math.Abs(axis.Dot(theirs.X))) + (b.Y * Math.Abs(axis.Dot(theirs.Y))) + (b.Z * Math.Abs(axis.Dot(theirs.Z)));
            return Math.Abs(axis.Dot(apart)) >= sum;
        }
        return Clear(mine.X) || Clear(mine.Y) || Clear(mine.Z) || Clear(theirs.X) || Clear(theirs.Y) || Clear(theirs.Z)
            || Clear(mine.X.Cross(theirs.X)) || Clear(mine.X.Cross(theirs.Y)) || Clear(mine.X.Cross(theirs.Z))
            || Clear(mine.Y.Cross(theirs.X)) || Clear(mine.Y.Cross(theirs.Y)) || Clear(mine.Y.Cross(theirs.Z))
            || Clear(mine.Z.Cross(theirs.X)) || Clear(mine.Z.Cross(theirs.Y)) || Clear(mine.Z.Cross(theirs.Z));
    }
}
