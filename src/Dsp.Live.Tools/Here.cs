using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>The game as it is now: what the tools share to find planets, items, recipes and places.</summary>
    internal static class Here
    {
        public static GameData Data
        {
            get
            {
                if (GameMain.instance == null || GameMain.data == null || GameMain.mainPlayer == null || DSPGame.IsMenuDemo)
                {
                    throw new ToolException("No game is open; the player is at the main menu or it is still loading");
                }
                return GameMain.data;
            }
        }

        public static Player Player => Data.mainPlayer;

        /// <summary>The planet with an id, or the one the player is on for 0.</summary>
        public static PlanetData Planet(int id)
        {
            if (id == 0)
            {
                return Data.localPlanet ?? throw new ToolException("The player isn't on a planet; name one by its id");
            }
            return Data.galaxy.PlanetById(id) ?? throw new ToolException($"There is no planet {id} (star number x 100 + planet number)");
        }

        /// <summary>What is built on a planet. Only planets the player has landed on have any.</summary>
        public static PlanetFactory Factory(int planetId)
        {
            var planet = Planet(planetId);
            return planet.factory ?? throw new ToolException($"Nothing has been built on {planet.displayName} ({planet.id}) and the player hasn't landed there");
        }

        /// <summary>The factory of the planet the player stands on, the only one the game builds on.</summary>
        public static PlanetFactory LocalFactory()
        {
            var planet = Planet(0);
            if (!planet.factoryLoaded || planet.factory == null)
            {
                throw new ToolException($"{planet.displayName} is still loading");
            }
            return planet.factory;
        }

        public static ItemProto Item(string nameOrId)
        {
            return Find(LDB.items.dataArray, nameOrId, "item", i => i.name);
        }

        public static RecipeProto Recipe(string nameOrId)
        {
            return Find(LDB.recipes.dataArray, nameOrId, "recipe", r => r.name);
        }

        public static TechProto Tech(string nameOrId)
        {
            return Find(LDB.techs.dataArray, nameOrId, "research", t => t.name);
        }

        public static string ItemName(int id)
        {
            return LDB.items.Select(id)?.name ?? $"item {id}";
        }

        /// <summary>A place on a planet's ground as the direction from its centre.</summary>
        public static Vector3 Direction(double latitude, double longitude)
        {
            return BlueprintUtils.GetDir((float)(longitude * Math.PI / 180), (float)(latitude * Math.PI / 180)).normalized;
        }

        public static Vector3 Ground(PlanetData planet, double latitude, double longitude)
        {
            var direction = Direction(latitude, longitude);
            var height = planet.data == null ? planet.realRadius : Math.Max(planet.data.QueryModifiedHeight(direction), planet.realRadius + planet.waterHeight);
            return direction * height;
        }

        /// <summary>Where distances on a planet are measured from: a named place, else the player when they are there, else the equator at longitude 0.</summary>
        public static Vector3 From(PlanetData planet, double? latitude, double? longitude)
        {
            if (latitude != null && longitude != null)
            {
                return Direction(latitude.Value, longitude.Value) * planet.realRadius;
            }
            return planet == Data.localPlanet ? Player.position : Direction(0, 0) * planet.realRadius;
        }

        public static double Latitude(Vector3 position)
        {
            return Degrees(BlueprintUtils.GetLatitudeRad(position.normalized));
        }

        public static double Longitude(Vector3 position)
        {
            return Degrees(BlueprintUtils.GetLongitudeRad(position.normalized));
        }

        /// <summary>Metres along the ground between two places on a planet.</summary>
        public static double Distance(Vector3 a, Vector3 b)
        {
            return Vector3.Angle(a, b) * Math.PI / 180 * a.magnitude;
        }

        public static double EnergyPercent(Player player)
        {
            return player.mecha.coreEnergy / player.mecha.coreEnergyCap * 100;
        }

        public static Dictionary<string, int> Contents(StorageComponent storage)
        {
            return Count(storage.grids.Select(g => (g.itemId, g.count)));
        }

        public static Dictionary<string, int> Count(IEnumerable<(int Item, int Count)> items)
        {
            return items
                .Where(i => i.Item > 0 && i.Count > 0)
                .GroupBy(i => i.Item)
                .ToDictionary(g => ItemName(g.Key), g => g.Sum(i => i.Count));
        }

        private static double Degrees(double radians)
        {
            return Math.Round(radians * 180 / Math.PI, 3);
        }

        private static T Find<T>(T[] all, string nameOrId, string kind, Func<T, string> name)
            where T : Proto
        {
            if (int.TryParse(nameOrId, out var id))
            {
                return all.FirstOrDefault(p => p.ID == id) ?? throw new ToolException($"There is no {kind} {id}");
            }
            var exact = all.FirstOrDefault(p => string.Equals(name(p), nameOrId, StringComparison.OrdinalIgnoreCase));
            if (exact != null)
            {
                return exact;
            }
            var close = all
                .Where(p => name(p)?.IndexOf(nameOrId, StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(p => $"{name(p)} ({p.ID})")
                .Take(20)
                .ToList();
            throw new ToolException(close.Count == 0 ? $"There is no {kind} named {nameOrId}" : $"There is no {kind} named exactly {nameOrId}; close: {string.Join(", ", close)}");
        }
    }
}
