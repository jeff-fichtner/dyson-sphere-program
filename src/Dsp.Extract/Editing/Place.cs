using System.Globalization;

namespace Dsp.Extract;

/// <summary>Places on a planet as latitude and longitude in degrees, the way blueprints lie on one.</summary>
internal static class Place
{
    public static double Radius(Vector3f p)
    {
        return Math.Sqrt((p.X * (double)p.X) + (p.Y * (double)p.Y) + (p.Z * (double)p.Z));
    }

    public static (double Latitude, double Longitude) Of(Vector3f p)
    {
        var radius = Radius(p);
        return radius == 0
            ? (0, 0)
            : (Math.Round(double.RadiansToDegrees(Math.Asin(Math.Clamp(p.Y / radius, -1, 1))), 3), Math.Round(double.RadiansToDegrees(Math.Atan2(p.X, -p.Z)), 3));
    }

    public static Vector3f At(double latitude, double longitude, double radius)
    {
        var (north, east) = (double.DegreesToRadians(latitude), double.DegreesToRadians(longitude));
        return new Vector3f
        {
            X = (float)(radius * Math.Cos(north) * Math.Sin(east)),
            Y = (float)(radius * Math.Sin(north)),
            Z = (float)(-radius * Math.Cos(north) * Math.Cos(east)),
        };
    }

    public static string Describe(Vector3f p)
    {
        var (latitude, longitude) = Of(p);
        return string.Create(CultureInfo.InvariantCulture, $"latitude {latitude}, longitude {longitude}");
    }
}
