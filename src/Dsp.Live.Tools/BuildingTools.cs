using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>What stands on a planet: listing it, its settings, taking it down.</summary>
    public static class BuildingTools
    {
        /// <summary>What each of the game's warning signs means, by its number (SignData).</summary>
        private static readonly Dictionary<uint, string> Signs = new Dictionary<uint, string>
        {
            [SignData.NO_POWER_CONN] = "not connected to power",
            [SignData.NO_POWER] = "no power",
            [SignData.LOW_POWER] = "low power",
            [SignData.NO_RECIPE] = "no recipe",
            [SignData.NEED_SETTING] = "needs a setting",
            [SignData.NOT_WORKING] = "not working",
            [SignData.CUT_PRODUCTION_SOON] = "ore nearly gone",
            [SignData.NO_FUEL] = "no fuel",
            [SignData.NO_DEMAND] = "no demand",
            [SignData.NO_CONNECTION] = "not connected",
            [SignData.NO_AMMO] = "no ammo",
            [SignData.SHIELD_GEN_CHARGE] = "shield charging",
            [SignData.SHIELD_PROPPING] = "shield going up",
            [SignData.SHIELD_BREAK] = "shield broken",
        };

        [LiveTool("buildings", "Buildings on a planet, nearest first, with their recipe and the problem the game shows over them. With no filter at all: a count of each kind and of each problem.")]
        public static object Buildings(
            [Arg("Only this building, by item name or id")] string? item = null,
            [Arg("Nearest to this latitude instead of the player")] double? latitude = null,
            [Arg("Nearest to this longitude instead of the player")] double? longitude = null,
            [Arg("Only within this many metres")] double? within = null,
            [Arg("Only those with a problem")] bool problems = false,
            [Arg("At most this many")] int limit = 50,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var wanted = item == null ? 0 : Here.Item(item).ID;
            var here = Here.From(factory.planet, latitude, longitude);
            var found = Enumerable
                .Range(1, factory.entityCursor - 1)
                .Where(id => factory.entityPool[id].id == id)
                .Where(id => wanted == 0 || factory.entityPool[id].protoId == wanted)
                .Where(id => !problems || Problem(factory, id) != null)
                .Where(id => within == null || Here.Distance(factory.entityPool[id].pos, here) <= within)
                .ToList();
            if (item == null && within == null && !problems && latitude == null)
            {
                return new
                {
                    planet = factory.planetId,
                    count = found.Count,
                    waiting = factory.prebuildCount,
                    kinds = Here.Count(found.Select(id => ((int)factory.entityPool[id].protoId, 1))),
                    problems = found
                        .Where(id => Problem(factory, id) != null)
                        .GroupBy(id => $"{Here.ItemName(factory.entityPool[id].protoId)}: {Problem(factory, id)}")
                        .ToDictionary(g => g.Key, g => g.Count()),
                };
            }
            return new
            {
                planet = factory.planetId,
                count = found.Count,
                shown = found
                    .OrderBy(id => Here.Distance(factory.entityPool[id].pos, here))
                    .Take(limit)
                    .Select(id => Brief(factory, id, here)),
            };
        }

        [LiveTool("building", "Everything about one building: what it makes, holds and is connected to, its power, and the path of each part of it for set_value.")]
        public static object Building(
            [Arg("Its id, from buildings")] int id,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            CheckEntity(factory, id);
            var connections = new List<object>();
            for (var slot = 0; slot < PlanetFactory.kMaxBuildingConn; slot++)
            {
                factory.ReadObjectConn(id, slot, out var isOutput, out var other, out var otherSlot);
                if (other != 0)
                {
                    connections.Add(new
                    {
                        slot,
                        direction = isOutput ? "out to" : "in from",
                        other,
                        otherSlot,
                        item = Here.ItemName(other > 0 ? factory.entityPool[other].protoId : factory.prebuildPool[-other].protoId),
                    });
                }
            }
            return new
            {
                building = Brief(factory, id, Here.From(factory.planet, null, null)),
                connections,
                parts = BuildingParts
                    .Of(factory, id)
                    .ToDictionary(p => p.Path, p => ObjectView.Of(p.Value, 2, 40)),
            };
        }

        [LiveTool("dismantle", "Takes buildings down at once, like the dismantle tool: the building and what it held go to the player. Negative ids are ones still waiting to be built.")]
        public static object Dismantle([Arg("Ids from buildings, on the planet the player is on")] int[] ids)
        {
            var factory = Here.LocalFactory();
            var build = Builder(factory);
            var results = ids
                .Select(id => new { id, dismantled = build.DoDismantleObject(id) })
                .ToList();
            return new { results, left = factory.entityCount };
        }

        [LiveTool("upgrade", "Upgrades or downgrades buildings to another grade in place, keeping their settings and connections. Takes the new ones from the player and gives the old ones back.")]
        public static object Upgrade(
            [Arg("Ids from buildings, on the planet the player is on")] int[] ids,
            [Arg("What they become, by item name or id")] string to)
        {
            var factory = Here.LocalFactory();
            var build = Builder(factory);
            var grade = Here.Item(to).Grade;
            var results = new List<object>();
            foreach (var id in ids)
            {
                CheckEntity(factory, id);
                var done = build.DoUpgradeObject(id, grade, 0, out var error);
                results.Add(new { id, done, error, now = Here.ItemName(factory.entityPool[id].protoId) });
            }
            return results;
        }

        [LiveTool("set_recipe", "Sets what assemblers, smelters, refineries, chemical plants, colliders and labs make; \"research\" sets labs to research, an empty name clears the recipe. What they hold goes back to the player.")]
        public static object SetRecipe(
            [Arg("Ids from buildings")] int[] ids,
            [Arg("The recipe's name or id, \"research\", or empty for none")] string recipe,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var system = factory.factorySystem;
            var research = string.Equals(recipe, "research", StringComparison.OrdinalIgnoreCase);
            var proto = research || recipe.Length == 0 ? null : Here.Recipe(recipe);
            var recipeId = proto?.ID ?? 0;
            if (proto != null && !Here.Data.history.RecipeUnlocked(recipeId))
            {
                throw new ToolException($"{proto.name} isn't researched yet");
            }
            foreach (var id in ids)
            {
                CheckEntity(factory, id);
                var made = LDB.items.Select(factory.entityPool[id].protoId).prefabDesc;
                if (proto != null && proto.Type != (made.isLab ? ERecipeType.Research : made.assemblerRecipeType))
                {
                    throw new ToolException($"{Here.ItemName(factory.entityPool[id].protoId)} {id} doesn't make {proto.name}");
                }
            }
            foreach (var id in ids)
            {
                var entity = factory.entityPool[id];
                if (entity.labId > 0)
                {
                    system.TakeBackItems_Lab(Here.Player, entity.labId);
                    system.labPool[entity.labId].SetFunction(research, recipeId, research ? Here.Data.history.currentTech : 0, factory.entitySignPool);
                    system.SyncLabFunctions(Here.Player, entity.labId);
                }
                else if (entity.assemblerId > 0 && !research)
                {
                    system.TakeBackItems_Assembler(Here.Player, entity.assemblerId);
                    system.assemblerPool[entity.assemblerId].SetRecipe(recipeId, factory.entitySignPool);
                }
                else
                {
                    throw new ToolException($"A {Here.ItemName(entity.protoId)} ({id}) can't be set to {recipe}");
                }
            }
            var here = Here.From(factory.planet, null, null);
            return ids
                .Select(id => Brief(factory, id, here))
                .ToList();
        }

        [LiveTool("set_station_item", "Sets one slot of a logistics station: the item, how much it keeps, and whether it supplies, demands or only stores it on the planet and between planets.")]
        public static object? SetStationItem(
            [Arg("The station's id, from buildings")] int id,
            [Arg("The slot, from 0")] int slot,
            [Arg("The item's name or id; empty clears the slot")] string item,
            [Arg("At most this many of it")] int max,
            [Arg("Supply, Demand or None, on the planet")] string onPlanet,
            [Arg("Supply, Demand or None, between planets")] string betweenPlanets = "None",
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var of = LogisticsTools.Of(factory, id);
            var station = of.id;
            var itemId = item.Length == 0 ? 0 : Here.Item(item).ID;
            Exchange.Within("slot", slot, 0, of.storage.Length - 1);
            var other = Array.FindIndex(of.storage, s => itemId > 0 && s.itemId == itemId);
            if (other >= 0 && other != slot)
            {
                throw new ToolException($"Slot {other} has {Here.ItemName(itemId)} already; a station keeps an item in one slot");
            }
            factory.transport.SetStationStorage(station, slot, itemId, max, Logic(onPlanet), Logic(betweenPlanets), Here.Player);
            return ObjectView.Of(factory.transport.stationPool[station].storage, 2, 10);
        }

        /// <summary>The player's own build tool, set to the planet they are on.</summary>
        internal static PlayerAction_Build Builder(PlanetFactory factory)
        {
            var build = Here.Player.controller.actionBuild;
            if (build.factory != factory)
            {
                build.SetFactoryReferences();
            }
            return build;
        }

        internal static object Brief(PlanetFactory factory, int id, Vector3 here)
        {
            var entity = factory.entityPool[id];
            var system = factory.factorySystem;
            var lab = entity.labId > 0 ? system.labPool[entity.labId] : default;
            var recipe = entity.assemblerId > 0 ? system.assemblerPool[entity.assemblerId].recipeId : lab.recipeId;
            var filter = entity.inserterId > 0 ? system.inserterPool[entity.inserterId].filter : 0;
            return new
            {
                id,
                item = Here.ItemName(entity.protoId),
                latitude = Here.Latitude(entity.pos),
                longitude = Here.Longitude(entity.pos),
                metresAway = Here.Distance(entity.pos, here),
                recipe = recipe > 0 ? LDB.recipes.Select(recipe).name : null,
                researching = lab.researchMode ? true : (bool?)null,
                filter = filter > 0 ? Here.ItemName(filter) : null,
                powerGrid = entity.powerConId > 0 ? factory.powerSystem.consumerPool[entity.powerConId].networkId
                    : entity.powerGenId > 0 ? factory.powerSystem.genPool[entity.powerGenId].networkId
                    : (int?)null,
                problem = Problem(factory, id),
            };
        }

        internal static void CheckEntity(PlanetFactory factory, int id)
        {
            if (id <= 0 || id >= factory.entityCursor || factory.entityPool[id].id != id)
            {
                throw new ToolException($"There is no building {id} on {factory.planet.displayName}");
            }
        }

        /// <summary>Refuses what is neither a building nor, below zero, one that waits to be built.</summary>
        internal static void CheckObject(PlanetFactory factory, int id)
        {
            if (id >= 0)
            {
                CheckEntity(factory, id);
            }
            else if (-id >= factory.prebuildCursor || factory.prebuildPool[-id].id != -id)
            {
                throw new ToolException($"Nothing waits to be built as {id} on {factory.planet.displayName}");
            }
        }

        private static string? Problem(PlanetFactory factory, int id)
        {
            var sign = factory.entitySignPool[id].signType;
            return sign == SignData.NONE ? null : Signs.TryGetValue(sign, out var meaning) ? meaning : $"sign {sign}";
        }

        private static ELogisticStorage Logic(string name)
        {
            return Enum.TryParse<ELogisticStorage>(name, true, out var logic)
                ? logic
                : throw new ToolException($"{name} isn't one of {string.Join(", ", Enum.GetNames(typeof(ELogisticStorage)))}");
        }
    }
}
