using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>Reads the game: the session, planets and stars, ore, power, production and research.</summary>
    public static class StateTools
    {
        [LiveTool("game_state", "Where the game stands: the save, seed, time, whether it is paused, where the player is, the mecha's energy, what is being researched and crafted.")]
        public static object GameState()
        {
            if (GameMain.instance == null || GameMain.data == null || DSPGame.IsMenuDemo)
            {
                return new
                {
                    open = false,
                    starting = !VFPreload.done,
                    loading = GameMain.isLoading && !DSPGame.IsMenuDemo,
                    version = GameConfig.gameVersion.ToFullString(),
                    saves = GameConfig.gameSaveFolder,
                };
            }
            var data = Here.Data;
            var player = data.mainPlayer;
            var history = data.history;
            var planet = data.localPlanet;
            return new
            {
                open = true,
                name = GameMain.gameName,
                version = GameConfig.gameVersion.ToFullString(),
                saves = GameConfig.gameSaveFolder,
                running = GameMain.isRunning,
                paused = GameMain.isPaused || GameMain.isFullscreenPaused,
                loading = GameMain.isLoading,
                hoursPlayed = GameMain.gameTick / 216000.0,
                tick = GameMain.gameTick,
                ticksPerSecond = FPSController.currentUPS,
                galaxy = new
                {
                    seed = data.gameDesc.galaxySeed,
                    stars = data.gameDesc.starCount,
                    resources = data.gameDesc.resourceMultiplier,
                    darkFog = data.gameDesc.isCombatMode,
                    sandbox = data.gameDesc.isSandboxMode,
                    home = data.galaxy.birthPlanetId,
                },
                player = new
                {
                    planet = planet == null ? null : new { planet.id, name = planet.displayName, loaded = planet.factoryLoaded },
                    star = data.localStar == null ? null : new { data.localStar.id, name = data.localStar.displayName },
                    movement = player.movementState.ToString(),
                    latitude = planet == null ? (double?)null : Here.Latitude(player.position),
                    longitude = planet == null ? (double?)null : Here.Longitude(player.position),
                    alive = player.isAlive,
                    energyPercent = Here.EnergyPercent(player),
                    buildRange = player.mecha.buildArea,
                    soil = player.sandCount,
                },
                research = history.currentTech > 0 ? ResearchTools.Progress(history, history.currentTech) : null,
                crafting = player.mecha.forge.tasks.Select(t => new { recipe = LDB.recipes.Select(t.recipeId).name, t.count }),
                factories = data.factories
                    .Where(f => f != null)
                    .Select(f => new { planet = f.planetId, name = f.planet.displayName, buildings = f.entityCount, waiting = f.prebuildCount }),
            };
        }

        [LiveTool("stars", "The galaxy's stars nearest first: their type, light, distance and planets.")]
        public static object Stars(
            [Arg("At most this many")] int limit = 10,
            [Arg("Measured from this star's id; the home star when left out")] int from = 0)
        {
            var galaxy = Here.Data.galaxy;
            var origin = galaxy.StarById(from == 0 ? galaxy.birthStarId : from) ?? throw new ToolException($"There is no star {from}");
            return galaxy.stars
                .OrderBy(s => (s.position - origin.position).magnitude)
                .Take(limit)
                .Select(s => new
                {
                    s.id,
                    name = s.displayName,
                    type = s.typeString,
                    luminosity = s.dysonLumino,
                    lightYears = (s.position - origin.position).magnitude,
                    planets = s.planets.Select(p => new { p.id, name = p.displayName, type = p.typeString, moonOf = p.orbitAroundPlanet?.id }),
                })
                .ToList();
        }

        [LiveTool("dark_fog", "The Dark Fog: its rules in this game, its hives in space with their level and threat, and its bases on planets with their place, level and what they are up to.")]
        public static object DarkFog([Arg("Only around this star, by id")] int star = 0)
        {
            const double TicksPerMinute = 3600;
            var data = Here.Data;
            if (!data.gameDesc.isCombatMode)
            {
                return new { inThisGame = false };
            }
            var settings = data.history.combatSettings;
            return new
            {
                inThisGame = true,
                aggressiveness = settings.aggressiveLevel.ToString(),
                difficulty = settings.difficulty,
                truceMinutesLeft = Math.Round(data.history.dfTruceTimer / TicksPerMinute, 1),
                hives = Hives()
                    .Where(h => h.isAlive && (star == 0 || h.starData.id == star))
                    .Select(h => new
                    {
                        id = h.hiveAstroId,
                        name = h.displayName.Trim(),
                        star = h.starData.id,
                        starName = h.starData.displayName,
                        h.evolve.level,
                        threatPercent = Threat(h.evolve),
                        attacksSoFar = h.evolve.waves,
                        relays = h.relayCount,
                        seeds = h.tinderCount,
                        attacking = h.hasAssaultingUnit,
                    }),
                bases = data.factories
                    .Take(data.factoryCount)
                    .Where(f => star == 0 || f.planet.star.id == star)
                    .SelectMany(f => f.enemySystem.bases.buffer
                        .Take(f.enemySystem.bases.cursor)
                        .Where(b => b != null && b.id > 0 && f.enemyPool[b.enemyId].id == b.enemyId)
                        .Select(b => new
                        {
                            planet = f.planetId,
                            enemy = b.enemyId,
                            latitude = Here.Latitude((Vector3)f.enemyPool[b.enemyId].pos),
                            longitude = Here.Longitude((Vector3)f.enemyPool[b.enemyId].pos),
                            b.evolve.level,
                            threatPercent = Threat(b.evolve),
                            attacksSoFar = b.evolve.waves,
                            hive = b.hiveAstroId,
                            attacking = b.hasAssaultingUnit,
                        })),
            };
        }

        [LiveTool("alarms", "What the game warns about now, on every planet, as in its warning list: how many buildings have which problem, and where.")]
        public static object Alarms([Arg("At most this many places of each kind")] int limit = 5)
        {
            var data = Here.Data;
            var warnings = data.warningSystem;
            return warnings.warningPool
                .Take(warnings.warningCursor)
                .Where(w => w.id > 0 && w.state > 0 && w.signalId > 0)
                .GroupBy(w => w.signalId)
                .OrderByDescending(g => g.Count())
                .Select(g => new
                {
                    warning = LDB.signals.Select(g.Key)?.name ?? LDB.items.Select(g.Key)?.name ?? $"sign {g.Key}",
                    count = g.Count(),
                    places = g.Take(limit).Select(w =>
                    {
                        var factory = w.factoryId >= 0 && w.factoryId < data.factoryCount ? data.factories[w.factoryId] : null;
                        return new
                        {
                            planet = factory?.planetId ?? w.astroId,
                            building = factory != null && w.objectId > 0 ? w.objectId : (int?)null,
                            item = factory != null && w.objectId > 0 && w.objectId < factory.entityCursor ? Here.ItemName(factory.entityPool[w.objectId].protoId) : null,
                            about = w.detailId1 > 0 && LDB.items.Select(w.detailId1) != null ? Here.ItemName(w.detailId1) : null,
                            latitude = Here.Latitude(w.localPos),
                            longitude = Here.Longitude(w.localPos),
                        };
                    }),
                })
                .ToList();
        }

        /// <summary>A hive that is alive, by its id.</summary>
        internal static EnemyDFHiveSystem Hive(int id)
        {
            return Hives().FirstOrDefault(h => h.hiveAstroId == id && h.isAlive)
                ?? throw new ToolException($"There is no hive {id}; dark_fog lists them");
        }

        private static IEnumerable<EnemyDFHiveSystem> Hives()
        {
            foreach (var first in Here.Data.spaceSector.dfHives)
            {
                for (var hive = first; hive != null; hive = hive.nextSibling)
                {
                    yield return hive;
                }
            }
        }

        private static int Threat(EvolveData evolve)
        {
            return evolve.maxThreat > 0 ? (int)(100L * evolve.threat / evolve.maxThreat) : 0;
        }

        [LiveTool("planet", "One planet: its type, size, wind and sun, day length, and its ore by kind where the game has it scanned.")]
        public static object Planet([Arg("Its id (star number x 100 + planet number); the one the player is on when left out")] int planet = 0)
        {
            var p = Here.Planet(planet);
            var groups = p.runtimeVeinGroups;
            return new
            {
                p.id,
                name = p.displayName,
                type = p.typeString,
                singularity = p.singularityString,
                radius = p.realRadius,
                wind = p.windStrength,
                sun = p.luminosity,
                daySeconds = p.rotationPeriod,
                moonOf = p.orbitAroundPlanet?.id,
                landPercent = p.landPercent * 100,
                ocean = p.waterItemId > 0 ? Here.ItemName(p.waterItemId) : null,
                gases = p.gasItems?.Select((g, i) => new { item = Here.ItemName(g), perSecond = p.gasSpeeds[i] }),
                landed = p.factory != null,
                scanned = p.scanned || p.data != null,
                ore = groups?
                    .Where(g => g.amount > 0)
                    .GroupBy(g => g.type)
                    .Select(g => new { kind = g.Key.ToString(), patches = g.Count(), veins = g.Sum(v => v.count), amount = g.Sum(v => v.amount) }),
            };
        }

        [LiveTool("ore_patches", "A planet's ore patches: kind, place, veins and ore left, nearest to the player (or to a place) first. With veins, every vein of the patches shown, to set mining machines by.")]
        public static object OrePatches(
            [Arg("Only this kind: Iron, Copper, Silicium, Titanium, Stone, Coal, Oil, Fireice, Diamond, Fractal, Crysrub, Grat, Bamboo or Mag")] string? kind = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0,
            [Arg("Nearest to this latitude instead of the player")] double? latitude = null,
            [Arg("Nearest to this longitude instead of the player")] double? longitude = null,
            [Arg("At most this many patches")] int limit = 10,
            [Arg("Also list each vein")] bool veins = false)
        {
            var p = Here.Planet(planet);
            var groups = p.runtimeVeinGroups ?? throw new ToolException($"{p.displayName} hasn't been scanned");
            var wanted = kind == null ? EVeinType.None : (EVeinType)ParseKind(kind);
            var here = Here.From(p, latitude, longitude);
            var pool = p.runtimeVeinPool;
            var found = groups
                .Select((g, index) => (Group: g, Index: index))
                .Where(g => g.Index > 0 && g.Group.amount > 0 && (kind == null || g.Group.type == wanted))
                .OrderBy(g => Here.Distance(g.Group.pos * p.realRadius, here))
                .Take(limit)
                .Select(g => new
                {
                    patch = g.Index,
                    kind = g.Group.type.ToString(),
                    latitude = Here.Latitude(g.Group.pos),
                    longitude = Here.Longitude(g.Group.pos),
                    metresAway = Here.Distance(g.Group.pos * p.realRadius, here),
                    veins = g.Group.count,
                    amount = g.Group.type == EVeinType.Oil ? g.Group.amount * VeinData.oilSpeedMultiplier : g.Group.amount,
                    each = !veins || pool == null ? null : pool
                        .Take(p.runtimeVeinCursor)
                        .Where(v => v.id > 0 && v.groupIndex == g.Index)
                        .Select(v => new { v.id, latitude = Here.Latitude(v.pos), longitude = Here.Longitude(v.pos), v.amount, miners = v.minerCount }),
                });
            return found;
        }

        [LiveTool("power", "Each power grid on a planet: what it makes, what it needs, how much of the need it meets, and its generators and consumers by building.")]
        public static object Power([Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var power = factory.powerSystem;
            var grids = new List<object>();
            for (var i = 1; i < power.netCursor; i++)
            {
                var net = power.netPool[i];
                if (net == null || net.id != i)
                {
                    continue;
                }
                grids.Add(new
                {
                    grid = i,
                    capacityMW = Megawatts(net.energyCapacity),
                    neededMW = Megawatts(net.energyRequired),
                    metPercent = net.energyRequired == 0 ? 100 : net.consumerRatio * 100,
                    storedMJ = net.energyStored / 1e6,
                    generators = ByBuilding(factory, net.generators.Select(g => power.genPool[g].entityId)),
                    consumers = ByBuilding(factory, net.consumers.Select(c => power.consumerPool[c].entityId)),
                    poles = net.nodes.Count,
                });
            }
            return new { planet = factory.planetId, grids };
        }

        [LiveTool("production", "What is made and used, item by item, a minute: measured by the game's own statistics over the last minute, 10 minutes, hour, 10 hours or 100 hours.")]
        public static object Production(
            [Arg("1m, 10m, 1h, 10h or 100h")] string over = "1m",
            [Arg("Only this planet, by its id; every planet when left out")] int planet = 0,
            [Arg("Only this item, by name or id")] string? item = null)
        {
            var level = Array.IndexOf(new[] { "1m", "10m", "1h", "10h", "100h" }, over);
            if (level < 0)
            {
                throw new ToolException("over is 1m, 10m, 1h, 10h or 100h");
            }
            var minutes = new[] { 1.0, 10, 60, 600, 6000 }[level];
            // The game keeps a window of 10 seconds before the one of a minute, and what is used 7 places after what is made.
            var made = level + 1;
            var used = made + 7;
            var data = Here.Data;
            var only = item == null ? 0 : Here.Item(item).ID;
            var totals = new SortedDictionary<int, (long Made, long Used)>();
            foreach (var factory in planet == 0 ? data.factories.Where(f => f != null) : new[] { Here.Factory(planet) })
            {
                var stat = data.statistics.production.factoryStatPool[factory.index];
                for (var i = 1; i < stat.productCursor; i++)
                {
                    var product = stat.productPool[i];
                    if (only != 0 && product.itemId != only)
                    {
                        continue;
                    }
                    totals.TryGetValue(product.itemId, out var sum);
                    totals[product.itemId] = (sum.Made + product.total[made], sum.Used + product.total[used]);
                }
            }
            return totals
                .Where(t => t.Value.Made > 0 || t.Value.Used > 0)
                .Select(t => new { item = Here.ItemName(t.Key), madePerMinute = t.Value.Made / minutes, usedPerMinute = t.Value.Used / minutes })
                .ToList();
        }

        private static int ParseKind(string kind)
        {
            return Enum.TryParse<EVeinType>(kind, true, out var type)
                ? (int)type
                : throw new ToolException($"{kind} isn't a kind of ore; they are {string.Join(", ", Enum.GetNames(typeof(EVeinType)))}");
        }

        private static double Megawatts(long energyPerTick)
        {
            return energyPerTick * 60 / 1e6;
        }

        private static Dictionary<string, int> ByBuilding(PlanetFactory factory, IEnumerable<int> entities)
        {
            return Here.Count(entities.Select(e => ((int)factory.entityPool[e].protoId, 1)));
        }
    }
}
