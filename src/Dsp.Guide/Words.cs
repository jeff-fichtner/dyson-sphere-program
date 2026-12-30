using System.Globalization;

namespace Dsp.Guide;

/// <summary>Numbers and directions as the panel says them.</summary>
public static class Words
{
    private static readonly string[] Compass = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];

    public static string Whole(double number)
    {
        return Math.Round(number).ToString("#,##0", CultureInfo.InvariantCulture);
    }

    /// <summary>361,204 as "361k", 8,512,000 as "8.5M".</summary>
    public static string Rough(double number)
    {
        if (number >= 1e9)
        {
            return (number / 1e9).ToString("0.#", CultureInfo.InvariantCulture) + "G";
        }
        if (number >= 1e6)
        {
            return (number / 1e6).ToString("0.#", CultureInfo.InvariantCulture) + "M";
        }
        return number >= 1e4 ? Whole(number / 1e3) + "k" : Whole(number);
    }

    public static string Megawatts(double megawatts)
    {
        return megawatts >= 1000
            ? (megawatts / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " GW"
            : megawatts.ToString(megawatts < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " MW";
    }

    public static string Percent(double share)
    {
        return Whole(share * 100) + "%";
    }

    /// <summary>"1 minute", "12 minutes".</summary>
    public static string Of(int count, string one)
    {
        return Whole(count) + " " + (count == 1 ? one : Many(one));
    }

    /// <summary>More than one of something: "Matrix Labs", "Oil Refineries", "Assembling Machines Mk.II".</summary>
    public static string Many(string one)
    {
        var mark = one.IndexOf(" Mk.", StringComparison.Ordinal);
        var name = mark < 0 ? one : one.Substring(0, mark);
        var rest = mark < 0 ? "" : one.Substring(mark);
        var many = name.EndsWith("ry", StringComparison.Ordinal) ? name.Substring(0, name.Length - 1) + "ies" : name + "s";
        return many + rest;
    }

    /// <summary>Metres along the ground between two places on one planet.</summary>
    public static double Metres(Place a, Place b)
    {
        var (ax, ay, az, radius) = Direction(a);
        var (bx, by, bz, _) = Direction(b);
        var cosine = Math.Max(-1, Math.Min(1, (ax * bx) + (ay * by) + (az * bz)));
        return Math.Acos(cosine) * radius;
    }

    /// <summary>The side of a place another lies on, as the compass of the game has it: 0 for north, then clockwise.</summary>
    public static int Side(Place from, Place to)
    {
        var (x, y, z, _) = Direction(from);
        var (tx, ty, tz, _) = Direction(to);
        var flat = Math.Sqrt((x * x) + (z * z));
        if (flat < 1e-6)
        {
            // At a pole every way leads to the equator.
            return y > 0 ? 4 : 0;
        }
        var east = ((-z * tx) + (x * tz)) / flat;
        var north = (ty - (y * ((x * tx) + (y * ty) + (z * tz)))) / flat;
        var turn = Math.Atan2(east, north) / (2 * Math.PI);
        return (int)Math.Floor((turn * 8) + 8.5) % 8;
    }

    public static string SideName(int side)
    {
        return Compass[side];
    }

    /// <summary>"120 m north-east"; null when it is right here.</summary>
    public static string? Way(Place from, Place to)
    {
        var metres = Metres(from, to);
        return metres < 15 ? null : Whole(Math.Round(metres / 10) * 10) + " m " + SideName(Side(from, to));
    }

    private static (double X, double Y, double Z, double Length) Direction(Place place)
    {
        var length = Math.Sqrt((place.X * place.X) + (place.Y * place.Y) + (place.Z * place.Z));
        return length < 1e-6 ? (0, 1, 0, 0) : (place.X / length, place.Y / length, place.Z / length, length);
    }
}
