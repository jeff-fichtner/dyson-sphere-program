using UnityEngine;

namespace Dsp.GameCode;

/// <summary>Places on a planet, as latitude and longitude in degrees and as the game's own points.</summary>
internal static class Places
{
    public static Vector3 Direction(double latitude, double longitude)
    {
        if (latitude is not (>= -90 and <= 90) || longitude is not (>= -180 and <= 360))
        {
            throw new ArgumentException($"{latitude}, {longitude} is no place on a planet: latitude goes from -90 to 90, longitude from -180 to 360");
        }
        return BlueprintUtils.GetDir((float)(longitude * Math.PI / 180), (float)(latitude * Math.PI / 180)).normalized;
    }

    /// <summary>A direction and then others around it, in growing rings about a grid square apart, up to an angle in radians.</summary>
    public static IEnumerable<Vector3> Around(Vector3 direction, double angle)
    {
        const double Square = Math.PI / 500;
        yield return direction;
        var side = Vector3.Cross(direction, Math.Abs(direction.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
        var other = Vector3.Cross(direction, side);
        for (var ring = 1; ring * Square <= angle; ring++)
        {
            var away = ring * Square;
            var steps = 6 * ring;
            for (var step = 0; step < steps; step++)
            {
                var turn = 2 * Math.PI * step / steps;
                var across = (side * (float)Math.Cos(turn)) + (other * (float)Math.Sin(turn));
                yield return (direction * (float)Math.Cos(away)) + (across * (float)Math.Sin(away));
            }
        }
    }

    public static string Name(Vector3 place)
    {
        var latitude = BlueprintUtils.GetLatitudeRad(place.normalized) * 180 / Math.PI;
        var longitude = BlueprintUtils.GetLongitudeRad(place.normalized) * 180 / Math.PI;
        return FormattableString.Invariant($"{latitude:0.###}, {longitude:0.###}");
    }

    /// <summary>The top of the ground, or of the sea over it.</summary>
    public static float Surface(PlanetData planet, Vector3 direction)
    {
        return Math.Max(planet.data.QueryModifiedHeight(direction), planet.waterItemId == 0 ? 0 : planet.realRadius + planet.waterHeight);
    }
}
