namespace Dsp.Extract;

/// <summary>Places on a planet as latitude and longitude in degrees, the way blueprints lie on one.</summary>
internal static class Place
{
    public static (double Latitude, double Longitude) Of(Vector3f p)
    {
        var radius = Math.Sqrt((p.X * (double)p.X) + (p.Y * (double)p.Y) + (p.Z * (double)p.Z));
        return radius == 0
            ? (0, 0)
            : (Math.Round(double.RadiansToDegrees(Math.Asin(Math.Clamp(p.Y / radius, -1, 1))), 3), Math.Round(double.RadiansToDegrees(Math.Atan2(p.X, 0 - p.Z)), 3));
    }
}
