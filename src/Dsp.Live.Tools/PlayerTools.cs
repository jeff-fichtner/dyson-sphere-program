using System.Collections;
using System.Linq;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>Moves the player, and mines by hand.</summary>
    public static class PlayerTools
    {
        [LiveTool("walk_to", "Walks the mecha to a place on the planet it is on and waits until it is there, or until the time is up.")]
        public static IEnumerator WalkTo(
            [Arg("Latitude in degrees, north positive")] double latitude,
            [Arg("Longitude in degrees, east positive")] double longitude,
            [Arg("Stop waiting after this many seconds")] double seconds = 60)
        {
            var target = Here.Ground(Here.Planet(0), latitude, longitude);
            var player = Here.Player;
            player.Order(OrderNode.MoveTo(target), false);
            var end = Time.realtimeSinceStartup + seconds;
            while (player.currentOrder != null && Time.realtimeSinceStartup < end)
            {
                yield return null;
            }
            yield return Place(player, target);
        }

        [LiveTool("teleport", "Puts the player somewhere at once: another place on the same planet, or another planet, where it lands by the game's own fast travel.")]
        public static IEnumerator Teleport(
            [Arg("Latitude in degrees, north positive; needed on the same planet")] double? latitude = null,
            [Arg("Longitude in degrees, east positive; needed on the same planet")] double? longitude = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var player = Here.Player;
            var destination = Here.Planet(planet);
            var ui = UIRoot.instance.uiGame;
            if (destination != Here.Data.localPlanet)
            {
                ui.starmap.StartFastTravelToPlanet(destination);
                var end = Time.realtimeSinceStartup + 120;
                while (player.fastTravelling || Here.Data.localPlanet != destination || !destination.factoryLoaded)
                {
                    if (Time.realtimeSinceStartup > end)
                    {
                        throw new ToolException($"The player hasn't landed on {destination.displayName} after 2 minutes");
                    }
                    yield return null;
                }
            }
            if (latitude == null || longitude == null)
            {
                yield return Place(player, player.position);
                yield break;
            }
            var target = Here.Ground(destination, latitude.Value, longitude.Value);
            ui.globemap.LocalPlanetTeleport(target);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Place(player, target);
        }

        [LiveTool("mine_by_hand", "Walks to the nearest vein, tree or rock that gives an item and mines by hand until the player has gained that many, or the time is up.")]
        public static IEnumerator MineByHand(
            [Arg("What to gain, by item name or id: Iron Ore, Copper Ore, Stone, Coal, Log…")] string item,
            [Arg("How many more of it")] int count,
            [Arg("Stop after this many seconds")] double seconds = 300)
        {
            var wanted = Here.Item(item);
            var player = Here.Player;
            var factory = Here.LocalFactory();
            var before = player.package.GetItemCount(wanted.ID);
            var end = Time.realtimeSinceStartup + seconds;
            while (player.package.GetItemCount(wanted.ID) - before < count && Time.realtimeSinceStartup < end)
            {
                if (player.currentOrder == null)
                {
                    player.Order(Nearest(factory, wanted, player.position), false);
                }
                yield return null;
            }
            player.ClearOrders();
            var carried = player.package.GetItemCount(wanted.ID);
            yield return new Answer(new { item = wanted.name, gained = carried - before, carried });
        }

        private static OrderNode Nearest(PlanetFactory factory, ItemProto wanted, Vector3 from)
        {
            var veins = factory.veinPool
                .Take(factory.veinCursor)
                .Where(v => v.id > 0 && v.productId == wanted.ID && v.type != EVeinType.Oil)
                .Select(v => (Type: EObjectType.Vein, Id: v.id, Position: v.pos));
            var plants = factory.vegePool
                .Take(factory.vegeCursor)
                .Where(v => v.id > 0 && LDB.veges.Select(v.protoId)?.MiningItem?.Contains(wanted.ID) == true)
                .Select(v => (Type: EObjectType.Vegetable, Id: v.id, Position: v.pos));
            var nearest = veins
                .Concat(plants)
                .OrderBy(t => (t.Position - from).sqrMagnitude)
                .FirstOrDefault();
            return nearest.Id == 0
                ? throw new ToolException($"Nothing on {factory.planet.displayName} gives {wanted.name} by hand")
                : OrderNode.MineTarget(nearest.Position, nearest.Type, nearest.Id, nearest.Position);
        }

        private static Answer Place(Player player, Vector3 target)
        {
            return new Answer(new
            {
                planet = player.planetId,
                latitude = Here.Latitude(player.position),
                longitude = Here.Longitude(player.position),
                metresFromTarget = Here.Distance(player.position, target),
                movement = player.movementState,
            });
        }
    }
}
