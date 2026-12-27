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
            [Arg("True first levels the ground and lays the blueprint's own foundation, for the foundations and soil it costs")] bool foundation = false,
            [Arg("Only check it, build nothing")] bool checkOnly = false,
            [Arg("Finish every building at once, without drones or the items it costs")] bool instant = false)
        {
            return Build(Read(file, text), latitude, longitude, turns, checkOnly, instant, foundation);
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

        [LiveTool("save_blueprint", "Copies buildings on the planet the player is on into a new blueprint, as the game's copy tool does: all in an area, or those named. Returns its text; with a file it is saved for the game too.")]
        public static object SaveBlueprint(
            [Arg("The buildings by id, from buildings; or leave it out and give an area")] int[]? ids = null,
            [Arg("The area's southern edge, in degrees")] double? latitude = null,
            [Arg("Its western edge")] double? longitude = null,
            [Arg("Its northern edge")] double? toLatitude = null,
            [Arg("Its eastern edge; the area goes east from the western one")] double? toLongitude = null,
            [Arg("True copies the area's foundation too")] bool foundation = false,
            [Arg("The blueprint's title")] string title = "",
            [Arg("What it is for")] string description = "",
            [Arg("Where to save it inside the game's blueprint folder, such as Smelting/Iron.txt; never over an existing one")] string? file = null)
        {
            const double FullTurn = 360;
            const double HalfTurn = 180;
            const double LongitudeSteps = 1000;
            var factory = Here.LocalFactory();
            int[] chosen;
            uint[]? ground = null;
            if (foundation && ids != null)
            {
                throw new ToolException("Foundation is copied by area, not by ids");
            }
            if (ids != null)
            {
                foreach (var id in ids)
                {
                    BuildingTools.CheckObject(factory, id);
                }
                chosen = ids
                    .Distinct()
                    .ToArray();
            }
            else
            {
                if (latitude == null || longitude == null || toLatitude == null || toLongitude == null)
                {
                    throw new ToolException("Give ids, or all four edges of an area");
                }
                const double Circle = 360;
                var width = Turn(toLongitude.Value - longitude.Value);
                if (width == 0 && toLongitude != longitude)
                {
                    width = Circle;
                }
                chosen = Enumerable
                    .Range(1, Math.Max(0, factory.entityCursor - 1))
                    .Where(i => factory.entityPool[i].id == i && Inside(factory.entityPool[i].pos))
                    .ToArray();
                ground = foundation ? Foundation(factory, (north, east) => north >= latitude && north <= toLatitude && Turn(east - longitude.Value) <= width) : null;

                bool Inside(Vector3 at)
                {
                    var north = Here.Latitude(at);
                    return north >= latitude && north <= toLatitude && Turn(Here.Longitude(at) - longitude.Value) <= width;
                }
            }
            var hasFoundation = ground?.Any(cells => cells != 0) == true;
            if (chosen.Length == 0 && !hasFoundation)
            {
                throw new ToolException(foundation ? "There is no building and no foundation there" : "There is no building there");
            }
            var build = BuildingTools.Builder(factory);
            build.blueprintCopyTool.SetFactoryReferences();
            var broken = chosen
                .Where(id => !build.blueprintCopyTool.CheckInserterDataLegal(id))
                .ToList();
            if (broken.Count > 0)
            {
                throw new ToolException($"The game can't copy these sorters, because what they reach has moved: {string.Join(", ", broken)}");
            }

            // The blueprint is cut open at a meridian, which must run through the widest gap in what is copied.
            var edges = hasFoundation
                ? new[] { Mathf.Repeat((float)longitude!.Value, (float)FullTurn), Mathf.Repeat((float)toLongitude!.Value, (float)FullTurn) }
                : new float[0];
            var turns = chosen
                .Select(id => Mathf.Repeat(BlueprintUtils.GetLongitudeRad((id > 0 ? factory.entityPool[id].pos : factory.prebuildPool[-id].pos).normalized) * Mathf.Rad2Deg, (float)FullTurn))
                .OrderBy(t => t)
                .ToList();
            var gap = hasFoundation
                ? (From: (double)edges[1], Width: Turn(edges[0] - edges[1]))
                : turns
                    .Select((from, i) => (From: (double)from, Width: i + 1 < turns.Count ? turns[i + 1] - from : turns[0] + FullTurn - from))
                    .OrderByDescending(g => g.Width)
                    .First();
            var step = FullTurn / LongitudeSteps;
            var cut = Math.Round((gap.From + (gap.Width / 2)) / step) * step;
            cut = Turn(cut + HalfTurn) - HalfTurn;
            var blueprint = BlueprintData.CreateNew();
            BlueprintUtils.GenerateBlueprintData(blueprint, factory.planet, build.planetAux, chosen, chosen.Length, (float)(cut * Math.PI / HalfTurn), ground, hasFoundation);
            blueprint.CheckBuildingData();
            if (BlueprintData.IsNullOrEmpty(blueprint))
            {
                throw new ToolException("The game made no blueprint of these buildings");
            }
            blueprint.shortDesc = title.Length > 0 ? title : "Blueprint";
            blueprint.desc = description;
            blueprint.layout = EIconLayout.OneIcon;
            blueprint.icon0 = blueprint.buildings
                .GroupBy(b => (int)b.itemId)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault()?.Key ?? PlatformSystem.REFORM_ID;
            string? saved = null;
            if (file != null)
            {
                saved = NewFile(file);
                Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                if (!blueprint.SaveBlueprintData(saved, out var problem))
                {
                    throw new ToolException($"The game couldn't save the blueprint: {problem?.Message}");
                }
            }
            return new
            {
                buildings = Here.Count(blueprint.buildings.Select(b => ((int)b.itemId, 1))),
                foundation = hasFoundation,
                file = saved,
                text = blueprint.ToBase64String(),
            };

            static double Turn(double degrees)
            {
                return ((degrees % FullTurn) + FullTurn) % FullTurn;
            }
        }

        /// <summary>The cells of a planet's grid that carry foundation and lie inside an area, one bit each, as the game's copy tool marks them.</summary>
        private static uint[] Foundation(PlanetFactory factory, Func<double, double, bool> inside)
        {
            const int CellsPerSegment = 5;
            const int Bits = 32;
            const double FullTurn = 360;
            var platform = factory.platformSystem;
            var segments = platform.segment;
            var width = PlanetGrid.DetermineLongitudeSegmentCount(0, segments) * CellsPerSegment;
            var rows = segments * CellsPerSegment / 2;
            var cells = new uint[(width * rows / Bits) + 1];
            if (platform.reformData == null)
            {
                return cells;
            }

            // Rows go north from the equator first, then south from it; the cells of a row go the same way, east first.
            for (var row = 0; row < rows; row++)
            {
                var away = row % (rows / 2);
                var latitude = (away + 0.5) * FullTurn / (segments * CellsPerSegment) * (row < rows / 2 ? 1 : -1);
                var count = PlanetGrid.DetermineLongitudeSegmentCount(away / CellsPerSegment, segments) * CellsPerSegment;
                for (var cell = 0; cell < count; cell++)
                {
                    var longitude = ((cell % (count / 2)) + 0.5) * FullTurn / count * (cell < count / 2 ? 1 : -1);
                    if (inside(latitude, longitude) && platform.IsTerrainReformed(platform.GetReformType(platform.GetReformIndex(cell, row))))
                    {
                        var bit = (row * width) + cell;
                        cells[bit / Bits] |= 1u << (bit % Bits);
                    }
                }
            }
            return cells;
        }

        /// <summary>A path inside the game's blueprint folder where nothing is yet.</summary>
        private static string NewFile(string file)
        {
            var folder = Path.GetFullPath(GameConfig.blueprintFolder);
            var path = Path.GetFullPath(Path.Combine(folder, file.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? file : file + ".txt"));
            if (!path.StartsWith(folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new ToolException("The file must be inside the game's blueprint folder");
            }
            return File.Exists(path) ? throw new ToolException($"There is a blueprint {file} already") : path;
        }

        [LiveTool("build_by_hand", "Finishes waiting buildings with the mecha's own hands instead of its drones, as holding the mouse on one does: each costs its item and energy. Within the mecha's reach.")]
        public static object BuildByHand([Arg("Ids of waiting buildings, below zero as the building tools give them; the nearest ones when left out")] int[]? ids = null)
        {
            const double Seconds = 0.65;
            const int BuildEnergy = 15;
            var factory = Here.LocalFactory();
            var player = Here.Player;
            var mecha = player.mecha;
            var waiting = Waiting(factory);
            var unknown = ids?
                .Where(id => !waiting.Contains(-id))
                .ToList();
            if (unknown?.Count > 0)
            {
                throw new ToolException($"No building waits under the id {string.Join(", ", unknown)}");
            }
            var built = new List<int>();
            var refused = new List<string>();
            foreach (var waits in (ids?.Distinct().Select(id => -id) ?? waiting.Where(InReach).OrderBy(id => Here.Distance(factory.prebuildPool[id].pos, player.position))).ToList())
            {
                var plan = factory.prebuildPool[waits];
                var energy = mecha.instantBuildEnergy * mecha.reactorPowerConsRatio * Seconds;
                var no = !InReach(waits) ? "is out of the mecha's reach"
                    : factory.HasDestroyedPrebuildUnder(-waits) ? "stands on something that isn't built"
                    : plan.itemRequired > player.package.GetItemCount(plan.protoId) ? $"needs {plan.itemRequired} {Here.ItemName(plan.protoId)}, which the player doesn't carry"
                    : factory.HasEnemyBuildingNear(-waits) ? "is too near to a building of the Dark Fog"
                    : mecha.coreEnergy < energy ? "needs more energy than the mecha has"
                    : null;
                if (no != null)
                {
                    refused.Add($"{-waits} {no}");
                    continue;
                }
                var (item, count) = ((int)plan.protoId, plan.itemRequired);
                player.package.TakeTailItems(ref item, ref count, out _);
                mecha.coreEnergy -= energy;
                mecha.MarkEnergyChange(BuildEnergy, -energy);
                factory.BuildFinally(player, waits);
                built.Add(plan.protoId);
            }
            return new { built = Here.Count(built.Select(item => (item, 1))), refused, waiting = Waiting(factory).Count(), energyPercent = Here.EnergyPercent(player) };

            bool InReach(int id)
            {
                var reach = LDB.items.Select(factory.prebuildPool[id].protoId).prefabDesc.selectDistance;
                return Here.Distance(factory.prebuildPool[id].pos, player.position) <= reach;
            }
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

        private static object Build(BlueprintData blueprint, double latitude, double longitude, int turns, bool checkOnly, bool instant, bool foundation = false)
        {
            var cells = blueprint.reformData?.reformCount ?? 0;
            if (foundation && cells == 0)
            {
                throw new ToolException("The blueprint has no foundation");
            }
            var factory = Here.LocalFactory();
            CheckGround(factory.planet, blueprint);
            BuildingTools.Builder(factory);
            using var paster = new BlueprintPaster();
            paster.PutAt(blueprint, Here.Ground(factory.planet, latitude, longitude), turns);
            if (foundation && !checkOnly && !paster.LayFoundation(instant))
            {
                throw new ToolException($"The foundation can't be laid: there are too few foundations or too little soil for its {cells} cells, it is more than research allows, or the place isn't on the blueprint's grid");
            }
            var accepted = blueprint.buildings.Length == 0 || paster.Check();
            var previews = paster.Placed;
            var objections = Previews.Objections(previews);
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
                // An order takes what it can from the player at once; building at once costs nothing.
                using var unpaid = instant ? new Unpaid() : null;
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
                foundationCells = cells > 0 ? cells : (int?)null,
                foundationLaid = foundation && !checkOnly ? true : (bool?)null,
                needs,
                latitude = Here.Latitude(centre),
                longitude = Here.Longitude(centre),
                ordered,
                built,
            };
        }

        /// <summary>The game lets the player hold a building only over the kind of planet it is made for, and no blueprint over a gas giant.</summary>
        internal static void CheckGround(PlanetData planet, BlueprintData blueprint)
        {
            var overGas = planet.type == EPlanetType.Gas;
            if (overGas && blueprint.buildings.Length > 1)
            {
                throw new ToolException("The game puts no blueprints on a gas giant; build builds one building there");
            }
            var wrong = blueprint.buildings
                .Select(b => LDB.items.Select(b.itemId))
                .FirstOrDefault(i => i.BuildInGas != overGas);
            if (wrong != null)
            {
                throw new ToolException(overGas ? $"{wrong.name} can't be built on a gas giant" : $"{wrong.name} is built only on gas giants");
            }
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
        internal static List<int> Finish(PlanetFactory factory, List<int> orders)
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

        internal static List<int> Waiting(PlanetFactory factory)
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
