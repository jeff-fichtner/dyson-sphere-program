using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>Dyson spheres and swarms: what flies round a star, and where launched sails go.</summary>
    public static class DysonTools
    {
        [LiveTool("dyson", "The Dyson sphere and swarm of a star: sails on each orbit, layers with their nodes, what it generates and what the ray receivers ask of it. With a layer, each of its nodes, frames and shells.")]
        public static object Dyson([Arg("The star's id; the one the player is at when left out")] int star = 0,
            [Arg("A layer, to see all that is on it")] int layer = 0)
        {
            var sphere = Sphere(star);
            if (layer != 0)
            {
                return SphereTools.Whole(sphere, layer);
            }
            return new
            {
                star = sphere.starData.displayName,
                generatesMW = sphere.energyGenCurrentTick * 60 / 1e6,
                askedMW = sphere.energyReqCurrentTick * 60 / 1e6,
                wattsPerSail = sphere.energyGenPerSail * 60,
                orbitRadius = new { least = sphere.minOrbitRadius, most = sphere.maxOrbitRadius, standard = sphere.defOrbitRadius },
                orbits = Enumerable
                    .Range(1, sphere.swarm.orbitCursor - 1)
                    .Where(sphere.swarm.OrbitExist)
                    .Select(i => SphereTools.SeenOrbit(sphere.swarm, i)),
                layers = sphere.layersSorted
                    .Where(l => l != null && l.id > 0)
                    .Select(SphereTools.Seen),
            };
        }

        [LiveTool("sail_orbit", "Makes a solar sail orbit round a planet's star and points the planet's launchers to it.")]
        public static object SailOrbit(
            [Arg("Its radius in metres; the standard one when left out")] float? radius = null,
            [Arg("How far it tilts, in degrees; 90 takes it over the star's poles, which launchers far from the equator reach all day")] float tilt = 0,
            [Arg("Which way it tilts, in degrees round the star's axis")] float turn = 0,
            [Arg("An orbit that exists already, to point launchers to instead of making one")] int orbit = 0,
            [Arg("True lets launchers pick another orbit while this one is out of their reach")] bool auto = false,
            [Arg("Ids of EM-Rail Ejectors; every one of the planet when left out")] int[]? ejectors = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var sphere = Sphere(factory.planet.star.id);
            var swarm = sphere.swarm;
            if (orbit == 0)
            {
                orbit = SphereTools.AddOrbit(sphere, radius, Quaternion.Euler(tilt, turn, 0));
            }
            else if (!swarm.OrbitExist(orbit))
            {
                throw new ToolException($"There is no sail orbit {orbit}");
            }
            var pool = factory.factorySystem.ejectorPool;
            var pointed = new List<int>();
            for (var i = 1; i < factory.factorySystem.ejectorCursor; i++)
            {
                if (pool[i].id == i && (ejectors == null || ejectors.Contains(pool[i].entityId)))
                {
                    pool[i].SetOrbit(orbit);
                    pool[i].autoOrbit = auto;
                    pointed.Add(pool[i].entityId);
                }
            }
            return new { orbit, swarm.orbits[orbit].radius, pointed };
        }

        [LiveTool("receiver_mode", "Sets ray receivers to make critical photons, or to give power. What they made goes to the player.")]
        public static object ReceiverMode(
            [Arg("True for critical photons, false for power")] bool photons,
            [Arg("Ids from buildings; every receiver of the planet when left out")] int[]? ids = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var power = factory.powerSystem;
            var set = new List<int>();
            for (var i = 1; i < power.genCursor; i++)
            {
                ref var receiver = ref power.genPool[i];
                if (receiver.id != i || !receiver.gamma || !(ids == null || ids.Contains(receiver.entityId)))
                {
                    continue;
                }
                var photon = LDB.items.Select(factory.entityPool[receiver.entityId].protoId).prefabDesc.powerProductId;
                if (photons && !Here.Data.history.ItemUnlocked(photon))
                {
                    throw new ToolException($"{Here.ItemName(photon)} isn't researched yet");
                }
                if (!photons && receiver.productCount >= 1)
                {
                    Here.Player.TryAddItemToPackage(receiver.productId, (int)receiver.productCount, 0, true);
                    receiver.productCount = 0;
                }
                receiver.productId = photons ? photon : 0;
                set.Add(receiver.entityId);
            }
            return new { makes = photons ? "critical photons" : "power", receivers = set.Count };
        }

        /// <summary>The sphere round a star, which the game makes at the first need.</summary>
        internal static DysonSphere Sphere(int star)
        {
            var data = Here.Data;
            var of = star == 0 ? data.localStar : data.galaxy.StarById(star);
            if (of == null)
            {
                throw new ToolException(star == 0 ? "The player isn't at a star; name one by its id" : $"There is no star {star}");
            }
            return data.dysonSpheres[of.index] ?? data.CreateDysonSphere(of.index);
        }
    }
}
