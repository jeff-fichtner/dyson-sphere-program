using System;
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
            yield return Walk.To(player, target, Time.realtimeSinceStartup + (float)seconds);
            yield return Place(player, target);
        }

        [LiveTool("teleport", "Puts the player at another place on the same planet at once.")]
        public static IEnumerator Teleport(
            [Arg("Latitude in degrees, north positive")] double latitude,
            [Arg("Longitude in degrees, east positive")] double longitude)
        {
            var player = Here.Player;
            var target = Here.Ground(Here.Planet(0), latitude, longitude);
            UIRoot.instance.uiGame.globemap.LocalPlanetTeleport(target);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Place(player, target);
        }

        [LiveTool("fast_travel", "Puts the player on another planet at once, as a right click in the star map does. Only in a sandbox game with its tools on.")]
        public static IEnumerator FastTravel([Arg("The planet's id")] int planet)
        {
            const double Longest = 60;
            var player = Here.Player;
            var destination = Here.Planet(planet);
            if (!GameMain.sandboxToolsEnabled)
            {
                throw new ToolException("This isn't a sandbox game with its tools on; fly_to flies there");
            }
            if (player.warping || !player.isAlive)
            {
                throw new ToolException("The mecha can't travel while it is warping or destroyed");
            }
            Flight.Stop();
            player.controller.actionSail.StartFastTravelToPlanet(destination);
            var end = Time.realtimeSinceStartup + Longest;
            while (player.controller.actionSail.fastTravelling && Time.realtimeSinceStartup < end)
            {
                yield return null;
            }
            yield return new Answer(new { planet = player.planetId, arrived = player.planetId == planet, movement = player.movementState });
        }

        [LiveTool("fly_to", "Flies the mecha on its own engines and energy, and answers at once: to another planet, where it lands on the near side (above a gas giant it stays in the air), or to the Dark Fog's communicator, where it stays in space beside it until the next flight or stop. Call it again without either to see how the flight goes.")]
        public static object FlyTo(
            [Arg("The planet's id; left out, only tells how the flight is going")] int planet = 0,
            [Arg("Highest speed, in metres per second; more costs more energy")] double speed = 250,
            [Arg("True warps when the planet is far enough, for one Space Warper a time and much energy; the Drive Engine must be researched far enough")] bool warp = false,
            [Arg("Give up the flight and land on the planet below; in space the mecha is left drifting")] bool stop = false,
            [Arg("True flies to the communicator, where truces are bought, instead of to a planet")] bool communicator = false)
        {
            var player = Here.Player;
            if (stop)
            {
                Flight.Land();
            }
            else if (planet != 0 || communicator)
            {
                if (planet != 0 && communicator)
                {
                    throw new ToolException("Say one of: planet or communicator");
                }
                if (player.mecha.thrusterLevel < 2)
                {
                    throw new ToolException("The mecha can't leave a planet before Drive Engine level 2 is researched");
                }
                if (warp && player.mecha.thrusterLevel < 3)
                {
                    throw new ToolException("The mecha can't warp before its Drive Engine is researched far enough for it");
                }
                if (warp && !player.mecha.HasWarper() && !(player.mecha.autoReplenishWarper && player.package.GetItemCount(ItemProto.kWarperId) > 0))
                {
                    throw new ToolException("The mecha has no Space Warper; put_in_mecha loads some");
                }
                var most = Math.Min(speed, player.controller.actionSail.maxSailSpeed);
                if (communicator)
                {
                    Flight.Depart(MapTools.Communicator(), most, warp);
                }
                else
                {
                    Flight.Depart(Here.Planet(planet), most, warp);
                }
            }
            var flight = Flight.Current;
            return new
            {
                flyingTo = flight?.Destination,
                landing = flight?.Landing,
                beside = flight?.Beside,
                metresLeft = flight?.MetresLeft,
                warping = player.warping,
                warpersLeft = player.mecha.warpStorage?.GetItemCount(ItemProto.kWarperId),
                noWarpBecause = flight?.NoWarp,
                metresFromGround = player.planetData == null ? null : (double?)((player.uPosition - player.planetData.uPosition).magnitude - player.planetData.realRadius),
                planet = player.planetId,
                movement = player.movementState,
                energyPercent = Here.EnergyPercent(player),
                alive = player.isAlive,
            };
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
            var walk = new Walk(player);
            while (player.package.GetItemCount(wanted.ID) - before < count && Time.realtimeSinceStartup < end)
            {
                if (player.currentOrder == null)
                {
                    player.Order(Nearest(factory, wanted, player), false);
                }
                yield return null;
                if (walk.IsStuck())
                {
                    yield return walk.StepAside(player.currentOrder!.objPos);
                    player.ClearOrders();
                }
            }
            player.ClearOrders();
            var carried = player.package.GetItemCount(wanted.ID);
            yield return new Answer(new { item = wanted.name, gained = carried - before, carried, energyPercent = Here.EnergyPercent(player) });
        }

        private static OrderNode Nearest(PlanetFactory factory, ItemProto wanted, Player player)
        {
            var from = player.position;
            var veins = factory.veinPool
                .Take(factory.veinCursor)
                .Where(v => v.id > 0 && v.productId == wanted.ID && v.type != EVeinType.Oil)
                .Select(v => (Type: EObjectType.Vein, Id: v.id, Position: v.pos, Radius: 0f));
            var plants = factory.vegePool
                .Take(factory.vegeCursor)
                .Where(v => v.id > 0 && LDB.veges.Select(v.protoId)?.MiningItem?.Contains(wanted.ID) == true)
                .Select(v => (Type: EObjectType.Vegetable, Id: v.id, Position: v.pos, Radius: LDB.veges.Select(v.protoId).CircleRadius * v.scl.x));
            var nearest = veins
                .Concat(plants)
                .OrderBy(t => (t.Position - from).sqrMagnitude)
                .FirstOrDefault();
            if (nearest.Id == 0)
            {
                throw new ToolException($"Nothing on {factory.planet.displayName} gives {wanted.name} by hand");
            }
            // A trunk or a rock keeps the player from its middle, so the place to walk to is beside it.
            var reach = nearest.Radius > 0 ? nearest.Radius + player.controller.actionRts.bodyRadius : 0;
            var beside = nearest.Position + ((from - nearest.Position).normalized * reach);
            return OrderNode.MineTarget(beside, nearest.Type, nearest.Id, nearest.Position);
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
                energyPercent = Here.EnergyPercent(player),
            });
        }
    }
}
