using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>Builds: whole blueprints, or one building, by the game's own paste tool and checks.</summary>
    public static class BlueprintTools
    {
        [LiveTool("paste_blueprint", "Builds a blueprint on the planet the player is on, as pasting it does: the game checks every building, then construction drones build them from what the player carries. Over existing belts and buildings of the same kind it joins up with them. Says what the game objects to, building by building.")]
        public static object PasteBlueprint(
            [Arg("Where its centre goes: latitude in degrees, north positive")] double latitude,
            [Arg("Longitude in degrees, east positive")] double longitude,
            [Arg("The blueprint's file: a full path, or one inside the game's blueprint folder")] string? file = null,
            [Arg("Or the blueprint's own text")] string? text = null,
            [Arg("Quarter turns clockwise, 0 to 3")] int turns = 0,
            [Arg("Only check it, build nothing")] bool checkOnly = false,
            [Arg("Finish every building at once, without drones or the items it costs")] bool instant = false)
        {
            return Build(Read(file, text), latitude, longitude, turns, checkOnly, instant);
        }

        [LiveTool("build", "Builds one building on the planet the player is on, at the grid point nearest to a place: a mining machine on ore, a wind turbine, a storage box, a machine with its recipe.")]
        public static object BuildOne(
            [Arg("The building's item name or id")] string item,
            [Arg("Latitude in degrees, north positive")] double latitude,
            [Arg("Longitude in degrees, east positive")] double longitude,
            [Arg("Degrees turned clockwise")] float yaw = 0,
            [Arg("What it makes, by recipe name or id")] string? recipe = null,
            [Arg("Only check it, build nothing")] bool checkOnly = false,
            [Arg("Finish it at once, without drones or the item")] bool instant = false)
        {
            var proto = Here.Item(item);
            if (!proto.CanBuild)
            {
                throw new ToolException($"{proto.name} isn't a building");
            }
            var blueprint = Single(proto, recipe == null ? 0 : Here.Recipe(recipe).ID, yaw);
            return Build(blueprint, latitude, longitude, 0, checkOnly, instant);
        }

        [LiveTool("construction", "What still waits to be built on the planet the player is on: how many of each building, and which items are missing for it. Can finish it all at once.")]
        public static object Construction([Arg("Finish everything that waits, without drones or the items it costs")] bool finishNow = false)
        {
            var factory = Here.LocalFactory();
            var waiting = Waiting(factory);
            var built = finishNow ? Finish(factory, waiting) : null;
            var left = Waiting(factory);
            return new
            {
                built,
                waiting = Here.Count(left.Select(id => ((int)factory.prebuildPool[id].protoId, 1))),
                missingItems = Here.Count(left
                    .Where(id => factory.prebuildPool[id].itemRequired > 0)
                    .Select(id => ((int)factory.prebuildPool[id].protoId, factory.prebuildPool[id].itemRequired))),
            };
        }

        private static object Build(BlueprintData blueprint, double latitude, double longitude, int turns, bool checkOnly, bool instant)
        {
            var factory = Here.LocalFactory();
            BuildingTools.Builder(factory);
            using var paster = new BlueprintPaster();
            paster.PutAt(blueprint, Here.Ground(factory.planet, latitude, longitude), turns);
            var accepted = paster.Check();
            var previews = paster.Placed;
            var objections = previews
                .Where(p => p.condition != EBuildCondition.Ok)
                .GroupBy(p => $"{p.item.name}: {p.condition} ({p.conditionText})")
                .Select(g => new
                {
                    problem = g.Key,
                    count = g.Count(),
                    // Read now: the paster takes its previews back before the answer is written.
                    first = g
                        .Take(3)
                        .Select(p => new { latitude = Here.Latitude(p.lpos), longitude = Here.Longitude(p.lpos) })
                        .ToList(),
                })
                .ToList();
            var needs = previews
                .Where(p => p.coverObjId == 0 || p.willRemoveCover)
                .GroupBy(p => p.item.ID)
                .Select(g => new { item = Here.ItemName(g.Key), needed = g.Count(), carried = Here.Player.package.GetItemCount(g.Key) })
                .ToList();
            var centre = previews.Aggregate(Vector3.zero, (sum, p) => sum + p.lpos) / Math.Max(previews.Count, 1);
            int? ordered = null;
            List<int>? built = null;
            if (accepted && !checkOnly)
            {
                var ids = Order(factory, paster, instant);
                ordered = ids.Count;
                built = instant ? ids : null;
            }
            var allowed = Here.Data.history.blueprintLimit;
            return new
            {
                accepted,
                tooBig = previews.Count > 1 && previews.Count > allowed ? $"research allows blueprints of {allowed} buildings" : null,
                objections,
                buildings = previews.Count,
                needs,
                latitude = Here.Latitude(centre),
                longitude = Here.Longitude(centre),
                ordered,
                built,
            };
        }

        /// <summary>A blueprint of one building.</summary>
        internal static BlueprintData Single(ItemProto item, int recipe, float yaw)
        {
            var blueprint = BlueprintData.CreateNew();
            blueprint.areas = new[] { new BlueprintArea { parentIndex = -1, areaSegments = 200, width = 1, height = 1 } };
            blueprint.dragBoxSize_x = 1;
            blueprint.dragBoxSize_y = 1;
            blueprint.buildings = new[]
            {
                new BlueprintBuilding
                {
                    itemId = (short)item.ID,
                    modelIndex = (short)item.ModelIndex,
                    yaw = yaw,
                    yaw2 = yaw,
                    recipeId = recipe,
                    parameters = Array.Empty<int>(),
                },
            };
            return blueprint;
        }

        /// <summary>Orders what the paster holds and returns the orders' ids, or the new buildings' when they are finished at once.</summary>
        internal static List<int> Order(PlanetFactory factory, BlueprintPaster paster, bool instant)
        {
            var before = Waiting(factory);
            paster.CreatePrebuilds();
            var orders = Waiting(factory)
                .Except(before)
                .ToList();
            return instant ? Finish(factory, orders) : orders;
        }

        /// <summary>Completes construction orders and returns the new buildings' ids.</summary>
        private static List<int> Finish(PlanetFactory factory, List<int> orders)
        {
            var before = new HashSet<int>(Entities(factory));
            foreach (var id in orders)
            {
                factory.BuildFinally(Here.Player, id, true, true);
            }
            return Entities(factory)
                .Where(id => !before.Contains(id))
                .ToList();
        }

        private static IEnumerable<int> Entities(PlanetFactory factory)
        {
            return Enumerable
                .Range(1, factory.entityCursor - 1)
                .Where(id => factory.entityPool[id].id == id)
                .ToList();
        }

        private static List<int> Waiting(PlanetFactory factory)
        {
            return Enumerable
                .Range(1, factory.prebuildCursor - 1)
                .Where(id => factory.prebuildPool[id].id == id)
                .ToList();
        }

        private static BlueprintData Read(string? file, string? text)
        {
            if ((file == null) == (text == null))
            {
                throw new ToolException("Give the blueprint's file or its text, one of them");
            }
            if (file != null)
            {
                var path = Path.IsPathRooted(file) ? file : Path.Combine(GameConfig.blueprintFolder, file);
                if (!File.Exists(path))
                {
                    throw new ToolException($"There is no file {path}");
                }
                text = File.ReadAllText(path);
            }
            var blueprint = BlueprintData.CreateNew(text!.Trim());
            return blueprint != null && blueprint.isValid
                ? blueprint
                : throw new ToolException("The game can't read this as a blueprint");
        }
    }
}
