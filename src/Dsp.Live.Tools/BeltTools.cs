using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>Conveyor belts and sorters, laid one at a time by the tools a player lays them with.</summary>
    public static class BeltTools
    {
        private static readonly string[] Routes = { "any", "east or west first", "north or south first", "straight" };

        [LiveTool("belt", "Lays a conveyor belt on the planet the player is on, as dragging one by hand does: from place to place along the grid, out of and into machines, stations, splitters and other belts, and up and down. The game checks every piece; construction drones build it from what the player carries, within the mecha's reach. A first or last place on top of a belt joins up with it.")]
        public static object Belt(
            [Arg("The belt's item name or id")] string item,
            [Arg("Where it goes, in the direction the items flow: two places or more. Each is {latitude, longitude} in degrees with an optional height above the ground, 0 to 60 steps of 1.33 metres; the first and the last can be {id} of a building or a belt instead, below zero for one that waits to be built. With an id, latitude and longitude say which end of a spray coater or the like is meant")] JArray path,
            [Arg("How it turns between two places on the grid: any takes the first way the game accepts; east or west first, north or south first, or straight across the grid")] string route = "any",
            [Arg("Degrees the belt leans over at its end, in steps of 15, from -180 to 180")] int tilt = 0,
            [Arg("For a belt out of a logistics station: the item it takes out")] string? takes = null,
            [Arg("Only check it, build nothing")] bool checkOnly = false,
            [Arg("Finish it at once, from any distance, without drones or the items it costs")] bool instant = false)
        {
            var factory = Here.LocalFactory();
            var belt = Here.Item(item);
            if (!Hands.Model(belt).isBelt)
            {
                throw new ToolException($"{belt.name} isn't a conveyor belt");
            }
            var way = Array.IndexOf(Routes, route);
            if (way < 0)
            {
                throw new ToolException($"route is one of: {string.Join(", ", Routes)}");
            }
            if (path.Count < 2)
            {
                throw new ToolException("path needs two places or more");
            }
            var places = path
                .Select((p, i) => BeltPlace.Read(factory, p, i == 0 || i == path.Count - 1))
                .ToList();
            var station = takes == null ? ((StationComponent Station, int Slot)?)null : StationOf(factory, places[0], Here.Item(takes));
            var before = BlueprintTools.Waiting(factory);
            using var hands = new Hands(factory, belt, instant ? BeltLayer.Most * path.Count : 0);
            using var layer = new BeltLayer(belt, tilt);
            var plan = layer.Plan(places, way);
            var carried = Hands.Carried(Here.Player, belt.ID);
            var enough = plan.Needed <= carried;
            var accepted = plan.Accepted && enough;
            string? stopped = null;
            List<int>? built = null;
            if (accepted && !checkOnly)
            {
                stopped = layer.Lay(places, plan.Ways);
                if (station != null && stopped == null)
                {
                    layer.TakeOut(station.Value.Station, station.Value.Slot);
                }
            }
            var ordered = BlueprintTools.Waiting(factory)
                .Except(before)
                .ToList();
            if (instant && ordered.Count > 0)
            {
                built = BlueprintTools.Finish(factory, ordered);
            }
            return new
            {
                accepted = accepted && stopped == null,
                objections = plan.Objections,
                stopped,
                pieces = plan.Pieces,
                needs = new { item = belt.name, needed = plan.Needed, carried = instant ? (int?)null : carried, enough },
                route = plan.Ways.Select(w => Routes[w]),
                ends = plan.Ends,
                orders = built == null ? ordered.Select(id => -id) : null,
                built,
            };
        }

        [LiveTool("sorter", "Puts a sorter between two buildings or belts of the planet the player is on, as dragging one by hand does. The game chooses the slots nearest to the place aimed at and checks reach and length; drones build it from what the player carries. Tries the places beside when the nearest is taken.")]
        public static object Sorter(
            [Arg("The sorter's item name or id")] string item,
            [Arg("The id of the building or belt it takes from")] int from,
            [Arg("The id of the building or belt it puts into")] int to,
            [Arg("The only item it moves; anything when left out")] string? filter = null,
            [Arg("Aim here: latitude in degrees; between the two when left out")] double? latitude = null,
            [Arg("Longitude in degrees")] double? longitude = null,
            [Arg("Only check it, build nothing")] bool checkOnly = false,
            [Arg("Finish it at once, from any distance, without drones or the item it costs")] bool instant = false)
        {
            var factory = Here.LocalFactory();
            var sorter = Here.Item(item);
            if (!Hands.Model(sorter).isInserter)
            {
                throw new ToolException($"{sorter.name} isn't a sorter");
            }
            if (Hands.Object(factory, from) < 0 || Hands.Object(factory, to) < 0)
            {
                throw new ToolException("A sorter goes between buildings that stand; one of these still waits to be built");
            }
            if (from == to)
            {
                throw new ToolException("A sorter needs two buildings");
            }
            if (latitude.HasValue != longitude.HasValue)
            {
                throw new ToolException("A place to aim at needs its latitude and its longitude");
            }
            var aim = latitude.HasValue ? Here.Ground(factory.planet, latitude.Value, longitude!.Value) : (Vector3?)null;
            using var hands = new Hands(factory, sorter, instant ? 1 : 0);
            using var hand = new SorterHand(sorter, from, to, filter == null ? 0 : Here.Item(filter).ID);
            return hand.Place(factory, aim, checkOnly, instant);
        }

        /// <summary>The station a belt starts at and which of its slots holds the item the belt takes out.</summary>
        private static (StationComponent Station, int Slot) StationOf(PlanetFactory factory, BeltPlace start, ItemProto item)
        {
            var id = start.Id > 0 ? factory.entityPool[start.Id].stationId : 0;
            var station = id > 0 ? factory.transport.stationPool[id] : null;
            if (station == null || station.isVeinCollector)
            {
                throw new ToolException("takes is for a belt that starts at a logistics station");
            }
            var slot = Array.FindIndex(station.storage, s => s.itemId == item.ID);
            const int Warper = 1210;
            if (slot < 0 && item.ID == Warper && station.isStellar && Here.Data.history.logisticShipWarpDrive)
            {
                slot = station.storage.Length;
            }
            return slot >= 0 ? (station, slot + 1) : throw new ToolException($"The station has no slot for {item.name}");
        }
    }

    /// <summary>One place a belt goes through: a point on the grid, or a building or belt.</summary>
    internal readonly struct BeltPlace
    {
        private const int Highest = 60;

        private BeltPlace(int id, Vector3? near, int height)
        {
            Id = id;
            Near = near;
            Height = height;
        }

        /// <summary>The building or belt; 0 for a point.</summary>
        public int Id { get; }

        /// <summary>The point on the ground; for a building, which side of it is meant.</summary>
        public Vector3? Near { get; }

        /// <summary>Steps above the ground.</summary>
        public int Height { get; }

        public static BeltPlace Read(PlanetFactory factory, JToken from, bool isEnd)
        {
            if (!(from is JObject place))
            {
                throw new ToolException("Each place of path is {latitude, longitude, height} or {id}");
            }
            var unknown = place
                .Properties()
                .Select(p => p.Name)
                .Except(new[] { "id", "latitude", "longitude", "height" })
                .ToList();
            if (unknown.Count > 0)
            {
                throw new ToolException($"A place has no {string.Join(", ", unknown)}; it has id, latitude, longitude and height");
            }
            var id = (int)Number(place, "id", 0);
            var hasPoint = place["latitude"] != null && place["longitude"] != null;
            if (id == 0 && !hasPoint)
            {
                throw new ToolException("A place needs its latitude and longitude, or the id of a building");
            }
            if (id != 0 && !isEnd)
            {
                throw new ToolException("Only the first and the last place can be a building");
            }
            var height = (int)Number(place, "height", 0);
            if (height < 0 || height > Highest)
            {
                throw new ToolException($"height goes from 0 to {Highest}");
            }
            var near = hasPoint ? Here.Ground(factory.planet, Number(place, "latitude", 0), Number(place, "longitude", 0)) : (Vector3?)null;
            return new BeltPlace(id == 0 ? 0 : Hands.Object(factory, id), near, height);
        }

        private static double Number(JObject place, string name, double otherwise)
        {
            var value = place[name];
            if (value == null)
            {
                return otherwise;
            }
            return value.Type is JTokenType.Integer or JTokenType.Float
                ? value.Value<double>()
                : throw new ToolException($"{name} of a place must be a number");
        }
    }
}
