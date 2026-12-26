using Dsp.Extract;
using UnityEngine;

namespace Dsp.GameCode;

/// <summary>Unity's rotations, which its engine works out natively.</summary>
public static class UnityMath
{
    private const float Tiny = 1e-6f;

    [StandsInFor("UnityEngine.Quaternion", "AngleAxis_Injected")]
    public static void AngleAxis(float angle, ref Vector3 axis, out Quaternion ret)
    {
        var length = axis.magnitude;
        if (length <= Tiny)
        {
            ret = Quaternion.identity;
            return;
        }
        var half = angle * Mathf.Deg2Rad * 0.5f;
        var sine = MathF.Sin(half) / length;
        ret = new Quaternion(axis.x * sine, axis.y * sine, axis.z * sine, MathF.Cos(half));
    }

    [StandsInFor("UnityEngine.Quaternion", "Inverse_Injected")]
    public static void Inverse(ref Quaternion rotation, out Quaternion ret)
    {
        ret = new Quaternion(-rotation.x, -rotation.y, -rotation.z, rotation.w);
    }

    [StandsInFor("UnityEngine.Quaternion", "FromToRotation_Injected")]
    public static void FromToRotation(ref Vector3 fromDirection, ref Vector3 toDirection, out Quaternion ret)
    {
        var from = fromDirection.normalized;
        var to = toDirection.normalized;
        var dot = Vector3.Dot(from, to);
        if (dot > 1 - Tiny)
        {
            ret = Quaternion.identity;
            return;
        }
        if (dot < Tiny - 1)
        {
            var side = Vector3.Cross(Vector3.right, from);
            if (side.sqrMagnitude < Tiny)
            {
                side = Vector3.Cross(Vector3.up, from);
            }
            side.Normalize();
            ret = new Quaternion(side.x, side.y, side.z, 0);
            return;
        }
        var axis = Vector3.Cross(from, to);
        ret = Quaternion.Normalize(new Quaternion(axis.x, axis.y, axis.z, 1 + dot));
    }

    [StandsInFor("UnityEngine.Quaternion", "LookRotation_Injected")]
    public static void LookRotation(ref Vector3 forward, ref Vector3 upwards, out Quaternion ret)
    {
        if (forward.magnitude < Tiny)
        {
            ret = Quaternion.identity;
            return;
        }
        var z = forward.normalized;
        var x = Vector3.Cross(upwards, z);
        if (x.magnitude < Tiny)
        {
            var straight = Vector3.forward;
            FromToRotation(ref straight, ref z, out ret);
            return;
        }
        x.Normalize();
        ret = FromAxes(x, Vector3.Cross(z, x), z);
    }

    [StandsInFor("UnityEngine.Quaternion", "Slerp_Injected")]
    public static void Slerp(ref Quaternion a, ref Quaternion b, float t, out Quaternion ret)
    {
        SlerpUnclamped(ref a, ref b, Mathf.Clamp01(t), out ret);
    }

    [StandsInFor("UnityEngine.Quaternion", "SlerpUnclamped_Injected")]
    public static void SlerpUnclamped(ref Quaternion a, ref Quaternion b, float t, out Quaternion ret)
    {
        var dot = Quaternion.Dot(a, b);
        var end = dot < 0 ? new Quaternion(-b.x, -b.y, -b.z, -b.w) : b;
        dot = Math.Abs(dot);
        if (dot >= 0.95f)
        {
            ret = Mix(a, 1 - t, end, t);
            return;
        }
        var angle = MathF.Acos(dot);
        var sine = MathF.Sin(angle);
        ret = Mix(a, MathF.Sin(angle * (1 - t)) / sine, end, MathF.Sin(angle * t) / sine);
    }

    /// <summary>The turns about z, x and y, in that order, that make a rotation. Straight up or down the turn about z counts as none.</summary>
    [StandsInFor("UnityEngine.Quaternion", "Internal_ToEulerRad_Injected")]
    public static void ToEuler(ref Quaternion rotation, out Vector3 ret)
    {
        const double Pole = 0.999999;
        var (x, y, z, w) = ((double)rotation.x, (double)rotation.y, (double)rotation.z, (double)rotation.w);
        var up = Math.Clamp(2 * ((w * x) - (y * z)), -1, 1);
        var isPole = Math.Abs(up) > Pole;
        var about = isPole
            ? (Y: Math.Atan2(2 * ((w * y) - (x * z)), 1 - (2 * ((y * y) + (z * z)))), Z: 0.0)
            : (Y: Math.Atan2(2 * ((x * z) + (w * y)), 1 - (2 * ((x * x) + (y * y)))), Z: Math.Atan2(2 * ((x * y) + (w * z)), 1 - (2 * ((x * x) + (z * z)))));
        ret = new Vector3((float)Math.Asin(up), (float)about.Y, (float)about.Z);
    }

    /// <summary>Angles in radians, turned about z, then x, then y.</summary>
    [StandsInFor("UnityEngine.Quaternion", "Internal_FromEulerRad_Injected")]
    public static void FromEuler(ref Vector3 euler, out Quaternion ret)
    {
        AngleAxis(euler.x * Mathf.Rad2Deg, ref RightAxis, out var x);
        AngleAxis(euler.y * Mathf.Rad2Deg, ref UpAxis, out var y);
        AngleAxis(euler.z * Mathf.Rad2Deg, ref ForwardAxis, out var z);
        ret = y * x * z;
    }

    [StandsInFor("UnityEngine.Matrix4x4", "TRS_Injected")]
    public static void PlaceTurnScale(ref Vector3 pos, ref Quaternion q, ref Vector3 s, out Matrix4x4 ret)
    {
        var (x, y, z) = (q * Vector3.right * s.x, q * Vector3.up * s.y, q * Vector3.forward * s.z);
        ret = new Matrix4x4(x, y, z, new Vector4(pos.x, pos.y, pos.z, 1));
    }

    private static Vector3 RightAxis = Vector3.right;
    private static Vector3 UpAxis = Vector3.up;
    private static Vector3 ForwardAxis = Vector3.forward;

    private static Quaternion Mix(Quaternion a, float partOfA, Quaternion b, float partOfB)
    {
        return Quaternion.Normalize(new Quaternion(
            (a.x * partOfA) + (b.x * partOfB),
            (a.y * partOfA) + (b.y * partOfB),
            (a.z * partOfA) + (b.z * partOfB),
            (a.w * partOfA) + (b.w * partOfB)));
    }

    /// <summary>The rotation whose right, up and forward are these three.</summary>
    private static Quaternion FromAxes(Vector3 x, Vector3 y, Vector3 z)
    {
        var trace = x.x + y.y + z.z;
        if (trace > 0)
        {
            var root = MathF.Sqrt(trace + 1);
            var part = 0.5f / root;
            return new Quaternion((y.z - z.y) * part, (z.x - x.z) * part, (x.y - y.x) * part, root * 0.5f);
        }
        if (x.x >= y.y && x.x >= z.z)
        {
            var root = MathF.Sqrt(1 + x.x - y.y - z.z);
            var part = 0.5f / root;
            return new Quaternion(root * 0.5f, (x.y + y.x) * part, (x.z + z.x) * part, (y.z - z.y) * part);
        }
        if (y.y > z.z)
        {
            var root = MathF.Sqrt(1 + y.y - x.x - z.z);
            var part = 0.5f / root;
            return new Quaternion((x.y + y.x) * part, root * 0.5f, (y.z + z.y) * part, (z.x - x.z) * part);
        }
        else
        {
            var root = MathF.Sqrt(1 + z.z - x.x - y.y);
            var part = 0.5f / root;
            return new Quaternion((x.z + z.x) * part, (y.z + z.y) * part, root * 0.5f, (x.y - y.x) * part);
        }
    }

    /// <summary>Turns one direction towards another at an even pace, with the length going evenly too.</summary>
    [StandsInFor("UnityEngine.Vector3", "Slerp_Injected")]
    public static void Slerp(ref Vector3 a, ref Vector3 b, float t, out Vector3 ret)
    {
        const float Close = 1e-5f;
        t = Mathf.Clamp01(t);
        var from = a.magnitude;
        var to = b.magnitude;
        var cosine = from < Close || to < Close ? 1 : Vector3.Dot(a, b) / (from * to);
        if (cosine > 1 - Close)
        {
            ret = Vector3.Lerp(a, b, t);
            return;
        }
        if (cosine < -1 + Close)
        {
            throw new NotSupportedException("The game asked Unity to turn a direction into its opposite, which has no answer outside the game");
        }
        var angle = MathF.Acos(cosine) * t;
        var first = a / from;
        var across = ((b / to) - (first * cosine)).normalized;
        ret = ((first * MathF.Cos(angle)) + (across * MathF.Sin(angle))) * Mathf.Lerp(from, to, t);
    }

    [StandsInFor("UnityEngine.Bounds", "Contains_Injected")]
    public static bool Contains(ref Bounds self, ref Vector3 point)
    {
        var from = point - self.center;
        var half = self.extents;
        return Math.Abs(from.x) <= half.x && Math.Abs(from.y) <= half.y && Math.Abs(from.z) <= half.z;
    }

    [StandsInFor("UnityEngine.Bounds", "ClosestPoint_Injected")]
    public static void ClosestPoint(ref Bounds self, ref Vector3 point, out Vector3 ret)
    {
        ret = Vector3.Min(Vector3.Max(point, self.min), self.max);
    }

    /// <summary>The game turns what it draws by chance with this, such as a vein; no save holds it, and an edit made twice gives the same file.</summary>
    [StandsInFor("UnityEngine.Random", "get_value")]
    public static float Chance()
    {
        return 0.5f;
    }
}
