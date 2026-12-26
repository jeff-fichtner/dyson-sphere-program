using UnityEngine;

namespace Dsp.GameCode;

/// <summary>A planet's ground, worked out from its seed as the game does before it shows one, with the levelling the save holds.</summary>
internal static class Ground
{
    public static void Make(PlanetData planet)
    {
        if (planet.data is not null)
        {
            if (planet.modData is not null)
            {
                // A factory made since then brought a levelling of its own: the ground takes that one, which is what is saved.
                planet.data.InitModData(planet.modData);
            }
            return;
        }
        var levelled = planet.modData;
        planet.data = new PlanetRawData(planet.precision);
        planet.modData = planet.data.InitModData(levelled);
        planet.data.CalcVerts();
        planet.aux = new PlanetAuxData(planet);
        var algorithm = PlanetModelingManager.Algorithm(planet);
        algorithm.GenerateTerrain(planet.mod_x, planet.mod_y);
        if (levelled is null)
        {
            // A planet without a factory saves no levelling, and gets its own when its factory is made.
            planet.modData = null;
        }
    }

    /// <summary>
    /// Where the game sets a traveller down. A save holds it for the planets that were scanned, some
    /// as zero; it is worked out for the rest, and the planet keeps what it had.
    /// </summary>
    public static Vector3 BirthPoint(PlanetData planet)
    {
        var (own, first, second) = (planet.birthPoint, planet.birthResourcePoint0, planet.birthResourcePoint1);
        if (own != Vector3.zero)
        {
            return own;
        }
        planet.GenBirthPoints();
        var found = planet.birthPoint;
        (planet.birthPoint, planet.birthResourcePoint0, planet.birthResourcePoint1) = (own, first, second);
        return found;
    }
}
