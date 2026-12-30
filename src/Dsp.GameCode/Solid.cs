using UnityEngine;

namespace Dsp.GameCode;

/// <summary>A box, or a line with a thickness (a capsule; a sphere is one without a length), somewhere in space.</summary>
internal readonly struct Solid
{
    private readonly bool _isBox;
    private readonly Vector3 _half;
    private readonly Quaternion _turn;
    private readonly Vector3 _along;
    private readonly float _radius;

    private Solid(bool isBox, Vector3 center, Vector3 half, Quaternion turn, Vector3 along, float radius)
    {
        _isBox = isBox;
        Center = center;
        _half = half;
        _turn = turn;
        _along = along;
        _radius = radius;
    }

    public Vector3 Center { get; }

    /// <summary>No point of it is further from its middle than this.</summary>
    public float Reach => _isBox ? _half.magnitude : _along.magnitude + _radius;

    public static Solid Box(Vector3 center, Vector3 half, Quaternion turn)
    {
        return new Solid(true, center, half, turn, Vector3.zero, 0);
    }

    public static Solid Capsule(Vector3 from, Vector3 to, float radius)
    {
        return new Solid(false, (from + to) * 0.5f, Vector3.zero, Quaternion.identity, (to - from) * 0.5f, radius);
    }

    public static Solid Of(in ColliderData shape)
    {
        return shape.shape switch
        {
            EColliderShape.Box => Box(shape.pos, shape.ext, shape.q),
            EColliderShape.Capsule => Capsule(shape.pos - shape.ext, shape.pos + shape.ext, shape.radius),
            EColliderShape.Sphere => Capsule(shape.pos, shape.pos, shape.radius),
            _ => Capsule(shape.pos, shape.pos, 0),
        };
    }

    /// <summary>Whether the two share more than a skin of the given thickness.</summary>
    public bool Overlaps(in Solid other, float skin)
    {
        if (_isBox && other._isBox)
        {
            return BoxesOverlap(this, other, skin);
        }
        if (!_isBox && !other._isBox)
        {
            var radii = _radius + other._radius - skin;
            return radii > 0 && LinesApart(this, other) < radii;
        }
        return _isBox ? DistanceToLine(this, other) < other._radius - skin : DistanceToLine(other, this) < _radius - skin;
    }

    /// <summary>How far a ray goes before it meets this, or infinity.</summary>
    public float DistanceAlong(Vector3 origin, Vector3 direction, float most)
    {
        const float Step = 0.01f;
        for (var at = 0f; at <= most; at += Step)
        {
            var point = origin + (direction * at);
            if (DistanceTo(point) <= 0)
            {
                return at;
            }
        }
        return float.PositiveInfinity;
    }

    /// <summary>From a point to its outside; 0 or less within it.</summary>
    private float DistanceTo(Vector3 point)
    {
        if (!_isBox)
        {
            return (point - NearestOnLine(point)).magnitude - _radius;
        }
        var own = Quaternion.Inverse(_turn) * (point - Center);
        var past = new Vector3(Mathf.Max(Mathf.Abs(own.x) - _half.x, 0), Mathf.Max(Mathf.Abs(own.y) - _half.y, 0), Mathf.Max(Mathf.Abs(own.z) - _half.z, 0));
        return past.magnitude;
    }

    private Vector3 NearestOnLine(Vector3 point)
    {
        var length = _along.sqrMagnitude;
        return length == 0 ? Center : Center + (_along * Mathf.Clamp(Vector3.Dot(point - Center, _along) / length, -1, 1));
    }

    /// <summary>
    /// From a box to a capsule's middle line. The distance only falls and then rises along a straight
    /// line, as a box has no hollows, so halving in on the lowest point finds it.
    /// </summary>
    private static float DistanceToLine(in Solid box, in Solid line)
    {
        const int Steps = 40;
        var low = -1f;
        var high = 1f;
        if (line._along.sqrMagnitude > 0)
        {
            for (var i = 0; i < Steps; i++)
            {
                var third = (high - low) / 3;
                if (box.DistanceTo(line.Center + (line._along * (low + third))) <= box.DistanceTo(line.Center + (line._along * (high - third))))
                {
                    high -= third;
                }
                else
                {
                    low += third;
                }
            }
        }
        return box.DistanceTo(line.Center + (line._along * ((low + high) / 2)));
    }

    private static float LinesApart(in Solid a, in Solid b)
    {
        const int Steps = 40;
        var low = -1f;
        var high = 1f;
        var other = b;
        var own = a;
        float Apart(float at)
        {
            var point = own.Center + (own._along * at);
            return (point - other.NearestOnLine(point)).magnitude;
        }

        for (var i = 0; i < Steps; i++)
        {
            var third = (high - low) / 3;
            if (Apart(low + third) <= Apart(high - third))
            {
                high -= third;
            }
            else
            {
                low += third;
            }
        }
        return Apart((low + high) / 2);
    }

    /// <summary>Two boxes are apart when some direction, a face of one or across an edge of each, separates them.</summary>
    private static bool BoxesOverlap(in Solid a, in Solid b, float skin)
    {
        Vector3[] first = [a._turn * Vector3.right, a._turn * Vector3.up, a._turn * Vector3.forward];
        Vector3[] second = [b._turn * Vector3.right, b._turn * Vector3.up, b._turn * Vector3.forward];
        var between = b.Center - a.Center;
        var firstHalf = a._half;
        var secondHalf = b._half;
        bool Separates(Vector3 axis)
        {
            if (axis.sqrMagnitude < 1e-6f)
            {
                return false;
            }
            axis = axis.normalized;
            var reach = 0f;
            for (var i = 0; i < 3; i++)
            {
                reach += Mathf.Abs(Vector3.Dot(first[i], axis)) * firstHalf[i];
                reach += Mathf.Abs(Vector3.Dot(second[i], axis)) * secondHalf[i];
            }
            return Mathf.Abs(Vector3.Dot(between, axis)) >= reach - skin;
        }

        foreach (var axis in first.Concat(second))
        {
            if (Separates(axis))
            {
                return false;
            }
        }
        foreach (var one in first)
        {
            foreach (var other in second)
            {
                if (Separates(Vector3.Cross(one, other)))
                {
                    return false;
                }
            }
        }
        return true;
    }
}
