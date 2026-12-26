using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;

namespace Dsp.Live.Tools
{
    /// <summary>Logistics stations and distributors: their carriers, ranges, loads, routes and stock.</summary>
    public static class LogisticsTools
    {
        private const int Drone = 5001;
        private const int Vessel = 5002;
        private const int Bot = 5003;
        private const int Warper = 1210;
        private const int TicksPerSecond = 60;
        private const double MetresPerAu = 40000;
        private const double MetresPerLightYear = 60 * MetresPerAu;

        // What the window writes for a range without an end.
        private const double EveryStar = 10000;

        [LiveTool("station", "Changes what a logistics station's window changes: its name, drones, vessels and warpers, charging power, ranges, loads and routes. What is left out stays; without any, only shows them. Works on any planet. Carriers come from the player's inventory and go back to it. Items and amounts are set_station_item.")]
        public static object Station(
            [Arg("The station's id, from buildings")] int id,
            [Arg("Its name; empty takes the name away")] string? name = null,
            [Arg("How many logistics drones it has, those on the way included")] int? drones = null,
            [Arg("How many logistics vessels it has, those on the way included")] int? vessels = null,
            [Arg("How many space warpers it holds")] int? warpers = null,
            [Arg("True fills up drones from the inventory now and whenever the settings are pasted")] bool? refillDrones = null,
            [Arg("True does the same for vessels")] bool? refillVessels = null,
            [Arg("Most power for charging, in MW")] double? chargeMW = null,
            [Arg("How far drones fly, in degrees round the planet, 20 to 180")] double? droneRange = null,
            [Arg("How far vessels fly, in light years, 1 to 60; 0 for no end")] double? vesselRange = null,
            [Arg("From how far on vessels warp, in AU, 0.5 to 60")] double? warpFrom = null,
            [Arg("True sends vessels on warp trips only when they have warpers")] bool? warpersNeeded = null,
            [Arg("True also takes from orbital collectors")] bool? fromCollectors = null,
            [Arg("The least load of a drone, in percent, 1 to 100")] int? droneLoad = null,
            [Arg("The least load of a vessel, in percent, 1 to 100")] int? vesselLoad = null,
            [Arg("How many items lie on each other on belts out of it; 0 for as many as is researched")] int? stack = null,
            [Arg("How vessels go by the routes set: Ignore, Prioritize, Only or Designated")] string? routes = null,
            [Arg("The vessel groups it belongs to, numbers from 1 to 64; stations of one group serve each other")] int[]? groups = null,
            [Arg("For an advanced mining machine: its speed in percent, 100 to 300")] int? miningSpeed = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var station = Of(factory, id);
            var history = Here.Data.history;
            var prefab = LDB.items.Select(factory.entityPool[id].protoId).prefabDesc;
            var hasCarriers = !station.isCollector && !station.isVeinCollector;
            void Only(bool holds, string what)
            {
                if (!holds)
                {
                    throw new ToolException($"{Here.ItemName(factory.entityPool[id].protoId)} {id} has no {what}");
                }
            }

            // Every value is checked before the first one is written.
            var changes = new List<Action>();
            if (name != null)
            {
                changes.Add(() => factory.WriteExtraInfoOnEntity(id, name.Trim()));
            }
            if (drones is int wantedDrones)
            {
                Only(hasCarriers, "drones");
                Exchange.Within("drones", wantedDrones, 0, prefab.stationMaxDroneCount);
                changes.Add(() => station.idleDroneCount = Carriers(Drone, station.idleDroneCount, station.workDroneCount, wantedDrones, prefab.stationMaxDroneCount, "drones"));
            }
            if (vessels is int wantedVessels)
            {
                Only(hasCarriers && station.isStellar, "vessels");
                Exchange.Within("vessels", wantedVessels, 0, prefab.stationMaxShipCount);
                changes.Add(() => station.idleShipCount = Carriers(Vessel, station.idleShipCount, station.workShipCount, wantedVessels, prefab.stationMaxShipCount, "vessels"));
            }
            if (warpers is int wantedWarpers)
            {
                Only(hasCarriers && station.isStellar, "warpers");
                if (!history.logisticShipWarpDrive)
                {
                    throw new ToolException("Vessels don't use warpers yet: the technology for it isn't researched");
                }
                Exchange.Within("warpers", wantedWarpers, 0, station.warperMaxCount);
                changes.Add(() => station.warperCount = Exchange.Level(Warper, station.warperCount, wantedWarpers, station.warperMaxCount, "warpers"));
            }
            if (refillDrones is bool isRefilled)
            {
                Only(hasCarriers, "drones");
                changes.Add(() => station.droneAutoReplenish = isRefilled);
                changes.Add(() => factory.StationAutoReplenishIfNeeded(id, default, true));
            }
            if (refillVessels is bool areRefilled)
            {
                Only(hasCarriers && station.isStellar, "vessels");
                changes.Add(() => station.shipAutoReplenish = areRefilled);
                changes.Add(() => factory.StationAutoReplenishIfNeeded(id, default, false));
            }
            if (chargeMW is double megawatts)
            {
                Only(station.pcId > 0 && !station.isVeinCollector, "charging power to set");
                var standard = prefab.workEnergyPerTick;
                var perTick = megawatts * 1e6 / TicksPerSecond;
                Exchange.Within("chargeMW", megawatts, standard / 2 * TicksPerSecond / 1e6, standard * 5 * TicksPerSecond / 1e6);
                changes.Add(() => factory.powerSystem.consumerPool[station.pcId].workEnergyPerTick = (long)(perTick + 0.5));
            }
            if (droneRange is double degrees)
            {
                Only(hasCarriers, "drones");
                Exchange.Within("droneRange", degrees, 20, 180);
                changes.Add(() => station.tripRangeDrones = Math.Cos(degrees / 180 * Math.PI));
            }
            if (vesselRange is double lightYears)
            {
                Only(hasCarriers && station.isStellar, "vessels");
                Exchange.Within("vesselRange", lightYears, 0, 60);
                changes.Add(() => station.tripRangeShips = MetresPerLightYear * (lightYears == 0 ? EveryStar : Math.Max(lightYears, 1)));
            }
            if (warpFrom is double au)
            {
                Only(hasCarriers && station.isStellar, "vessels");
                Exchange.Within("warpFrom", au, 0.5, 60);
                changes.Add(() => station.warpEnableDist = MetresPerAu * au);
            }
            if (warpersNeeded is bool isNeeded)
            {
                Only(hasCarriers && station.isStellar, "vessels");
                changes.Add(() => station.warperNecessary = isNeeded);
            }
            if (fromCollectors is bool takes)
            {
                Only(hasCarriers && station.isStellar, "vessels");
                changes.Add(() => station.includeOrbitCollector = takes);
            }
            if (droneLoad is int leastDrone)
            {
                Only(hasCarriers, "drones");
                Exchange.Within("droneLoad", leastDrone, 1, 100);
                changes.Add(() => station.deliveryDrones = leastDrone);
            }
            if (vesselLoad is int leastVessel)
            {
                Only(hasCarriers && station.isStellar, "vessels");
                Exchange.Within("vesselLoad", leastVessel, 1, 100);
                changes.Add(() => station.deliveryShips = leastVessel);
            }
            if (stack is int pile)
            {
                Only(!station.isCollector, "belts out");
                Exchange.Within("stack", pile, 0, history.stationPilerLevel);
                changes.Add(() => station.pilerCount = pile);
            }
            if (routes != null)
            {
                Only(hasCarriers && station.isStellar, "vessels");
                var priority = Exchange.Named<ERemoteRoutePriority>("routes", routes);
                changes.Add(() => station.routePriority = priority);
                changes.Add(() => Here.Data.galacticTransport.RefreshTraffic());
            }
            if (groups != null)
            {
                const int Groups = 64;
                Only(station.isStellar, "vessels");
                var mask = groups.Aggregate(0L, (all, g) =>
                {
                    Exchange.Within("a group", g, 1, Groups);
                    return all | (1L << (g - 1));
                });
                changes.Add(() => station.remoteGroupMask = mask);
                changes.Add(() => Here.Data.galacticTransport.RefreshTraffic());
            }
            if (miningSpeed is int percent)
            {
                const int Percent = 100;
                Only(station.isVeinCollector, "mining speed");
                Exchange.Within("miningSpeed", percent, 100, 300);
                changes.Add(() => factory.factorySystem.minerPool[station.minerId].speed = percent * Percent);
            }
            changes.ForEach(change => change());
            return Seen(factory, station);
        }

        [LiveTool("carriers", "The drones, vessels and bots that are under way from a station or distributor now: what each carries, how much, and where to.")]
        public static object Carriers(
            [Arg("The station's or distributor's id, from buildings")] int id,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            BuildingTools.CheckEntity(factory, id);
            var entity = factory.entityPool[id];
            if (entity.dispenserId > 0)
            {
                var distributor = factory.transport.dispenserPool[entity.dispenserId];
                return new
                {
                    bots = distributor.workCourierDatas
                        .Take(distributor.workCourierCount)
                        .Select(c => new { item = Load(c.itemId), count = c.itemCount, going = c.direction > 0, to = c.endId < 0 ? "the player" : $"distributor {factory.transport.dispenserPool[c.endId]?.entityId}" }),
                };
            }
            var station = Of(factory, id);
            var stations = Here.Data.galacticTransport.stationPool;
            return new
            {
                drones = station.workDroneDatas?
                    .Take(station.workDroneCount)
                    .Select(d => new { item = Load(d.itemId), count = d.itemCount, going = d.direction > 0, station = factory.transport.stationPool[d.endId]?.entityId }),
                vessels = station.workShipDatas?
                    .Take(station.workShipCount)
                    .Select(v => new
                    {
                        item = Load(v.itemId),
                        count = v.itemCount,
                        going = v.direction > 0,
                        toPlanet = v.planetB,
                        station = v.otherGId > 0 && v.otherGId < stations.Length ? stations[v.otherGId]?.entityId : null,
                        warping = v.warpState > 0,
                        warpers = v.warperCnt,
                    }),
            };

            static string? Load(int item)
            {
                return item > 0 ? Here.ItemName(item) : null;
            }
        }

        [LiveTool("station_stock", "Moves items by hand between the player's inventory and a slot of a logistics station, as in its window.")]
        public static object StationStock(
            [Arg("The station's id, from buildings")] int id,
            [Arg("The item's name or id; one of the station's slots has it")] string item,
            [Arg("How many to put in; below zero takes out")] int count,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var station = Of(factory, id);
            var proto = Here.Item(item);
            var slot = Array.FindIndex(station.storage, s => s.itemId == proto.ID);
            if (slot < 0)
            {
                throw new ToolException($"The station has no slot for {proto.name}; set_station_item gives it one");
            }
            var prefab = LDB.items.Select(factory.entityPool[id].protoId).prefabDesc;
            var history = Here.Data.history;
            var most = prefab.stationMaxItemCount + (station.isStellar && !station.isCollector && !station.isVeinCollector ? history.remoteStationExtraStorage : history.localStationExtraStorage);
            ref var store = ref station.storage[slot];
            int moved;
            if (count >= 0)
            {
                moved = Exchange.Take(proto.ID, Math.Min(count, Math.Max(0, most - store.count)), out var inc);
                store.count += moved;
                store.inc += inc;
            }
            else
            {
                var wanted = Math.Min(-count, store.count);
                var share = store.count == 0 ? 0 : (int)((long)store.inc * wanted / store.count);
                moved = Exchange.Give(proto.ID, wanted, share);
                store.inc -= wanted == 0 ? 0 : (int)((long)share * moved / wanted);
                store.count -= moved;
                moved = -moved;
            }
            return new { item = proto.name, putIn = moved, stock = store.count, most, carried = Here.Player.package.GetItemCount(proto.ID) };
        }

        [LiveTool("logistics_route", "Adds or removes a route that vessels go by, between two interstellar stations, or for an item between two planets or stars. Which stations heed routes is station's routes.")]
        public static object Route(
            [Arg("Station, or planet or star")] string between,
            [Arg("The first one: a station's interstellar number from station, a planet's id, or a star's id")] int from,
            [Arg("The other one")] int to,
            [Arg("For planets and stars: the item's name or id; every item when left out")] string item = "",
            [Arg("True takes the route away")] bool remove = false)
        {
            const int AstrosPerStar = 100;
            const int MostItems = 16;
            var transport = Here.Data.galacticTransport;
            if (from == to)
            {
                throw new ToolException("A route joins two different places");
            }
            if (string.Equals(between, "station", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var gid in new[] { from, to })
                {
                    if (gid <= 0 || gid >= transport.stationCursor || transport.stationPool[gid]?.gid != gid)
                    {
                        throw new ToolException($"There is no interstellar station number {gid}");
                    }
                }
                if (remove)
                {
                    transport.RemoveStation2StationRoute(from, to);
                }
                else
                {
                    transport.AddStation2StationRoute(from, to);
                }
                return new { between = "stations", from, to, exists = transport.IsStation2StationRouteExist(from, to) };
            }
            var isStars = string.Equals(between, "star", StringComparison.OrdinalIgnoreCase);
            if (!isStars && !string.Equals(between, "planet", StringComparison.OrdinalIgnoreCase))
            {
                throw new ToolException($"between is station, planet or star, not {between}");
            }
            int Astro(int id)
            {
                var isThere = isStars ? Here.Data.galaxy.StarById(id) != null : Here.Data.galaxy.PlanetById(id) != null;
                return !isThere ? throw new ToolException($"There is no {between} {id}") : isStars ? id * AstrosPerStar : id;
            }
            var (a, b) = (Astro(from), Astro(to));
            var itemId = item.Length == 0 ? 0 : Here.Item(item).ID;
            if (remove)
            {
                transport.RemoveAstro2AstroRoute(a, b, itemId);
            }
            else
            {
                var items = ItemProto.itemIds.Count(i => transport.IsAstro2AstroRouteExist(a, b, i));
                if (itemId != 0 && items >= MostItems && !transport.IsAstro2AstroRouteExist(a, b, itemId))
                {
                    throw new ToolException($"The game keeps routes for at most {MostItems} items between two places");
                }
                transport.AddAstro2AstroRoute(a, b, itemId);
            }
            return new
            {
                between = isStars ? "stars" : "planets",
                from,
                to,
                items = ItemProto.itemIds
                    .Where(i => transport.IsAstro2AstroRouteExist(a, b, i))
                    .Select(Here.ItemName),
            };
        }

        [LiveTool("distributor", "Changes what a logistics distributor's window changes: the item, whether it serves the player and other boxes, its bots and charging power. What is left out stays; without any, only shows them. Works on any planet.")]
        public static object Distributor(
            [Arg("The distributor's id, from buildings")] int id,
            [Arg("The item's name or id; empty for none; guess for what its box holds; everything takes all that the player wants to be rid of")] string? item = null,
            [Arg("With the player: None, Recycle (from the player), Supply (to the player) or Both")] string? player = null,
            [Arg("With other distributors: None, Supply or Demand")] string? boxes = null,
            [Arg("How many logistics bots it has, those on the way included")] int? bots = null,
            [Arg("True fills up bots from the inventory now and whenever the settings are pasted")] bool? refillBots = null,
            [Arg("Most power for charging, in MW")] double? chargeMW = null,
            [Arg("True takes what its bots brought and couldn't put away")] bool takeHeld = false,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            const int Everything = -1;
            var factory = Here.Factory(planet);
            BuildingTools.CheckEntity(factory, id);
            var transport = factory.transport;
            var number = factory.entityPool[id].dispenserId;
            if (number == 0)
            {
                throw new ToolException($"{id} isn't a logistics distributor");
            }
            var distributor = transport.dispenserPool[number];
            var playerMode = player == null ? distributor.playerMode : Exchange.Named<EPlayerDeliveryMode>("player", player);
            var boxMode = boxes == null ? distributor.storageMode : Exchange.Named<EStorageDeliveryMode>("boxes", boxes);
            var isEverything = string.Equals(item, "everything", StringComparison.OrdinalIgnoreCase);
            var isGuess = string.Equals(item, "guess", StringComparison.OrdinalIgnoreCase);
            var itemId = isEverything || isGuess || string.IsNullOrEmpty(item) ? 0 : Here.Item(item!).ID;
            if (chargeMW is double asked)
            {
                var standard = LDB.items.Select(factory.entityPool[id].protoId).prefabDesc.workEnergyPerTick * TicksPerSecond / 1e6;
                Exchange.Within("chargeMW", asked, standard / 2, standard * 5);
            }
            if (isEverything)
            {
                if ((player != null && playerMode != EPlayerDeliveryMode.Recycle) || (boxes != null && boxMode != EStorageDeliveryMode.None))
                {
                    throw new ToolException("To take everything it recycles from the player only");
                }
                playerMode = EPlayerDeliveryMode.Recycle;
                boxMode = EStorageDeliveryMode.None;
            }
            if (bots is int wanted)
            {
                distributor.idleCourierCount = Carriers(Bot, distributor.idleCourierCount, distributor.workCourierCount, wanted, distributor.workCourierDatas.Length, "bots");
            }
            if (isGuess)
            {
                transport.SetDispenserFilter(number, 0);
                distributor.GuessFilter(factory);
                transport.RefreshDispenserTraffic(number);
            }
            else if (item != null)
            {
                transport.SetDispenserFilter(number, isEverything ? Everything : itemId);
            }
            transport.SetDispenserPlayerDeliveryMode(number, playerMode);
            transport.SetDispenserStorageDeliveryMode(number, boxMode);
            if (refillBots is bool isRefilled)
            {
                distributor.courierAutoReplenish = isRefilled;
                factory.EntityAutoReplenishIfNeeded(id, default);
            }
            if (chargeMW is double megawatts)
            {
                factory.powerSystem.consumerPool[distributor.pcId].workEnergyPerTick = (long)((megawatts * 1e6 / TicksPerSecond) + 0.5);
            }
            if (takeHeld)
            {
                TakeHeld(distributor);
            }
            return new
            {
                id,
                item = distributor.filter == 0 ? null : distributor.filter < 0 ? "everything" : Here.ItemName(distributor.filter),
                player = distributor.playerMode.ToString(),
                boxes = distributor.storageMode.ToString(),
                bots = new { idle = distributor.idleCourierCount, onTheWay = distributor.workCourierCount, most = distributor.workCourierDatas.Length, refilled = distributor.courierAutoReplenish },
                chargeMW = factory.powerSystem.consumerPool[distributor.pcId].workEnergyPerTick * TicksPerSecond / 1e6,
                held = distributor.holdupPackage
                    .Take(distributor.holdupItemCount)
                    .Where(h => h.itemId > 0)
                    .Select(h => new { item = Here.ItemName(h.itemId), h.count }),
            };
        }

        /// <summary>The station behind a building, or a refusal.</summary>
        internal static StationComponent Of(PlanetFactory factory, int id)
        {
            BuildingTools.CheckEntity(factory, id);
            var number = factory.entityPool[id].stationId;
            return number > 0 ? factory.transport.stationPool[number] : throw new ToolException($"{id} isn't a logistics station");
        }

        private static void TakeHeld(DispenserComponent distributor)
        {
            for (var i = distributor.holdupItemCount - 1; i >= 0; i--)
            {
                var held = distributor.holdupPackage[i];
                if (held.itemId > 0 && Exchange.Give(held.itemId, held.count, held.inc, out var incLeft) is var given && given > 0)
                {
                    if (given >= held.count)
                    {
                        distributor.RemoveHoldupItem(i);
                    }
                    else
                    {
                        distributor.holdupPackage[i].count -= given;
                        distributor.holdupPackage[i].inc = incLeft;
                    }
                }
            }
        }

        /// <summary>Only those that wait in the station can be taken.</summary>
        private static int Carriers(int item, int idle, int away, int wanted, int most, string what)
        {
            Exchange.Within(what, wanted, 0, most);
            return Exchange.Level(item, idle, Math.Max(0, wanted - away), most, what);
        }

        private static object Seen(PlanetFactory factory, StationComponent station)
        {
            const int Percent = 100;
            var name = factory.ReadExtraInfoOnEntity(station.entityId);
            var range = station.tripRangeShips / MetresPerLightYear;
            return new
            {
                id = station.entityId,
                item = Here.ItemName(factory.entityPool[station.entityId].protoId),
                name = string.IsNullOrEmpty(name) ? null : name,
                interstellarNumber = station.gid > 0 ? station.gid : (int?)null,
                drones = new { idle = station.idleDroneCount, onTheWay = station.workDroneCount, refilled = station.droneAutoReplenish, range = Math.Round(Math.Acos(Math.Max(-1, Math.Min(1, station.tripRangeDrones))) * 180 / Math.PI), leastLoad = station.deliveryDrones },
                vessels = station.isStellar
                    ? new { idle = station.idleShipCount, onTheWay = station.workShipCount, refilled = station.shipAutoReplenish, rangeLightYears = range >= EveryStar ? (double?)null : range, leastLoad = station.deliveryShips, warpFromAu = station.warpEnableDist / MetresPerAu, warpersNeeded = station.warperNecessary, fromCollectors = station.includeOrbitCollector }
                    : null,
                warpers = station.isStellar ? station.warperCount : (int?)null,
                chargeMW = station.pcId > 0 ? factory.powerSystem.consumerPool[station.pcId].workEnergyPerTick * TicksPerSecond / 1e6 : (double?)null,
                energyMJ = new { now = station.energy / 1e6, most = station.energyMax / 1e6 },
                stack = station.pilerCount,
                routes = station.isStellar ? station.routePriority.ToString() : null,
                groups = Enumerable.Range(0, 64).Where(g => (station.remoteGroupMask & (1L << g)) != 0).Select(g => g + 1),
                miningSpeed = station.isVeinCollector ? factory.factorySystem.minerPool[station.minerId].speed / Percent : (int?)null,
                items = station.storage
                    .Select((s, i) => new { slot = i, item = s.itemId > 0 ? Here.ItemName(s.itemId) : null, s.count, s.max, onPlanet = s.localLogic.ToString(), betweenPlanets = s.remoteLogic.ToString(), onTheWay = s.localOrder + s.remoteOrder })
                    .Where(s => s.item != null),
            };
        }
    }
}
