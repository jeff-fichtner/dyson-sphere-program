using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>Fighting: the mecha's weapons and fleets, turrets, and Battlefield Analysis Bases.</summary>
    public static class CombatTools
    {
        private const int TicksPerSecond = 60;

        private static readonly string[] FireModes = { "both", "auto", "manual" };

        private static readonly string[] Layers = { "ground", "air", "orbit", "space" };

        private static readonly string[] Priorities = { "off", "low", "normal", "high" };

        [LiveTool("fight", "Combat mode of the mecha and which weapons fire. Weapons on auto shoot at enemies in reach by themselves, which is the way to fight through tools. What is left out stays.")]
        public static object Fight(
            [Arg("True goes into combat mode, false leaves it; the mecha can't mine, build or warp in it")] bool? combat = null,
            [Arg("The ammunition slot that fires, from 1; 0 for none")] int? ammoSlot = null,
            [Arg("How it fires: auto, manual (only the player's mouse) or both")] string? ammoMode = null,
            [Arg("True turns the laser on")] bool? laser = null,
            [Arg("How the laser fires: auto, manual or both")] string? laserMode = null)
        {
            const int Auto = 1;
            var player = Here.Player;
            var mecha = player.mecha;
            if (ammoSlot is int slot)
            {
                Exchange.Within("ammoSlot", slot, 0, mecha.ammoStorage.size);
            }
            var ammo = ammoMode == null ? mecha.ammoSelectSlotState : MachineTools.Choice("ammoMode", ammoMode, FireModes);
            var beam = laserMode == null ? mecha.laserActiveState : MachineTools.Choice("laserMode", laserMode, FireModes);
            var slotThen = ammoSlot ?? mecha.ammoSelectSlot;
            var laserThen = laser ?? mecha.laserActive;

            // The game gives the mouse to one weapon at a time: the one set last keeps it.
            if (slotThen > 0 && ammo != Auto && laserThen && beam != Auto)
            {
                if (laserMode != null && ammoMode != null)
                {
                    throw new ToolException("Only one weapon at a time can be fired by hand; set the other one to auto");
                }
                if (laserMode != null || (laser == true && ammoMode == null))
                {
                    ammo = Auto;
                }
                else
                {
                    beam = Auto;
                }
            }
            if (combat == true && (!player.isAlive || player.warping))
            {
                throw new ToolException("The mecha can't fight while it is destroyed or warping");
            }
            mecha.ammoSelectSlot = slotThen;
            mecha.ammoSelectSlotState = ammo;
            mecha.laserActive = laserThen;
            mecha.laserActiveState = beam;
            if ((slotThen > 0 && ammo != Auto) || (laserThen && beam != Auto))
            {
                // The mouse fires one thing at a time, and a weapon on both fires by the mouse too.
                mecha.bombActive = false;
            }
            player.combatState = combat ?? player.combatState;
            return new
            {
                combat = player.combatState,
                ammo = new
                {
                    slot = mecha.ammoSelectSlot,
                    mode = FireModes[mecha.ammoSelectSlotState],
                    slots = mecha.ammoStorage.grids.Take(mecha.ammoStorage.size).Select((g, i) => new { slot = i + 1, item = g.itemId > 0 ? Here.ItemName(g.itemId) : null, g.count }),
                },
                laser = new { on = mecha.laserActive, mode = FireModes[mecha.laserActiveState] },
                bombs = Here.Contents(mecha.bombStorage),
                shieldBurst = mecha.energyShieldBurstUnlocked ? new { charged = Math.Round(mecha.energyShieldBurstProgress * 100) } : null,
            };
        }

        [LiveTool("shield_burst", "Charges the mecha's shield burst and sets it off, as holding its key does: it uses up the shield and hurts every enemy near. Needs combat mode and the technology.")]
        public static IEnumerator ShieldBurst([Arg("How far to charge it, in percent of a full one, 20 to 100")] int charge = 100)
        {
            const double Longest = 15;
            const double ReadyAt = 20;
            const double Percent = 100;
            var player = Here.Player;
            var mecha = player.mecha;
            var fight = player.controller.actionCombat;
            Exchange.Within("charge", charge, ReadyAt, Percent);
            if (!mecha.energyShieldBurstUnlocked)
            {
                throw new ToolException("The shield burst isn't researched yet");
            }
            if (!player.combatState)
            {
                throw new ToolException("The mecha isn't in combat mode; fight sets it");
            }
            if (mecha.energyShieldPercentage * Percent <= ReadyAt)
            {
                throw new ToolException($"The shield is at {mecha.energyShieldPercentage * Percent:0} percent, too little for a burst");
            }
            var end = Time.realtimeSinceStartup + Longest;
            var goal = Math.Min(charge / Percent, mecha.energyShieldPercentage - 0.005);
            var reached = 0.0;
            fight.chargeShieldBurstInputValid = true;
            fight.chargeShieldBurstUIInput = true;
            try
            {
                while (mecha.energyShieldBurstProgress < goal && Time.realtimeSinceStartup < end && player.combatState)
                {
                    yield return null;
                    reached = Math.Max(reached, mecha.energyShieldBurstProgress);
                }
            }
            finally
            {
                // Letting go sets it off in the game's next step.
                fight.chargeShieldBurstUIInput = false;
            }
            yield return new Answer(new { chargedPercent = Math.Round(reached * Percent), shieldPercent = Math.Round(mecha.energyShieldPercentage * Percent) });
        }

        [LiveTool("throw_bomb", "Throws one bomb from the mecha's bomb slot at a place on the planet it is on, charged as far as the way there needs. Needs combat mode.")]
        public static object ThrowBomb(
            [Arg("Latitude in degrees, north positive")] double latitude,
            [Arg("Longitude in degrees, east positive")] double longitude)
        {
            const double NearEnough = 5;
            var player = Here.Player;
            var mecha = player.mecha;
            var fight = player.controller.actionCombat;
            var planet = Here.LocalFactory().planet;
            if (!player.combatState)
            {
                throw new ToolException("The mecha isn't in combat mode; fight sets it");
            }
            if (mecha.bombStorage.isEmpty)
            {
                throw new ToolException("The mecha has no bomb; put_in_mecha loads some");
            }
            if (!mecha.bombCDReadied)
            {
                throw new ToolException("The next bomb isn't ready yet");
            }
            var target = Here.Ground(planet, latitude, longitude);
            var before = Here.Contents(mecha.bombStorage);
            var (speed, lands) = BombThrow(player, fight, target);
            var miss = Vector3.Distance(lands, target);
            if (miss > NearEnough)
            {
                throw new ToolException($"No throw gets there: the place is {Here.Distance(target, player.position):0} metres away, and the best one lands {miss:0} metres from it. Go nearer, and lower when the mecha flies");
            }
            var place = mecha.skillBombingUCenter;
            fight.Bombing(ref speed, ref place, GameMain.gameTick);
            return new
            {
                threw = before.Keys.First(),
                left = Here.Contents(mecha.bombStorage),
                metres = Here.Distance(target, player.position),
                lands = new { latitude = Here.Latitude(lands), longitude = Here.Longitude(lands), metresOff = Math.Round(miss, 1) },
            };
        }

        /// <summary>
        /// The throw that comes down nearest to a place, and where it does. The game aims by the mouse and by how long its
        /// button is held, and shows the bomb's path ahead; this goes through the charges and asks the game for each path.
        /// </summary>
        private static (VectorLF3 Speed, Vector3 Lands) BombThrow(Player player, PlayerAction_Combat fight, Vector3 target)
        {
            const int FullCharge = 75;
            var combat = typeof(PlayerAction_Combat);
            var controller = player.controller;
            // The game reads the player's state once a step, and none comes in a pause.
            Private.Call(fight, combat, "CollectStates", GameMain.gameTick);
            var place = player.mecha.skillBombingUCenter;
            var best = (Speed: VectorLF3.zero, Lands: Vector3.zero);
            var least = float.MaxValue;
            var (ray, direction, charge, average) = (controller.aimRay, controller.aimRayUDir, fight.bombChargeTick, fight.playerUVelAverage);
            var isActive = player.mecha.bombActive;
            var wasActive = fight.isBombActive;
            try
            {
                // From straight above, no hill and no horizon lies before the place.
                controller.aimRay = new Ray(target * 2, -target.normalized);
                // This one counts only high above the ground, and from the mecha.
                controller.aimRayUDir = Maths.QRotateLF(Here.Data.relativeRot, (target - (Vector3)player.mecha.skillBombingLCenter).normalized);
                // The game keeps the mecha's own speed, which a bomb starts with, only while bombs are the weapon in hand.
                fight.playerUVelAverage = player.uVelocity;
                player.mecha.bombActive = true;
                fight.isBombActive = true;
                for (var i = 0; i <= FullCharge; i++)
                {
                    fight.bombChargeTick = i;
                    var speed = (VectorLF3)Private.Call(fight, combat, "CalculateBombInitialVelocity")!;
                    Private.Call(fight, combat, "CalculateBombCurvePoints", speed, place, GameMain.gameTick);
                    Vector3 lands = fight.curvePoints[fight.curvePointsCursor - 1];
                    var miss = Vector3.Distance(lands, target);
                    if (miss < least)
                    {
                        (best, least) = ((speed, lands), miss);
                    }
                }
                // The throw puts its mark on the ground at the end of the path that was asked for last.
                Private.Call(fight, combat, "CalculateBombCurvePoints", best.Speed, place, GameMain.gameTick);
            }
            finally
            {
                (controller.aimRay, controller.aimRayUDir, fight.bombChargeTick, fight.playerUVelAverage) = (ray, direction, charge, average);
                player.mecha.bombActive = isActive;
                fight.isBombActive = wasActive;
            }
            return best;
        }

        [LiveTool("fleet", "The mecha's combat drone fleets on the ground and in space: which fighters they hold, launching them, sending them, and calling them back. Without a fleet it shows all. What is left out stays.")]
        public static object Fleet(
            [Arg("The fleet, from 0")] int? fleet = null,
            [Arg("True for the space fleets")] bool space = false,
            [Arg("Fills its places with this fighter, from the mecha's hangar and the inventory; by item name or id. Empty takes the fighters out")] string? fighters = null,
            [Arg("For a space fleet: its formation, 0 to 3")] int? formation = null,
            [Arg("True lets it fight by itself when enemies come near")] bool? enabled = null,
            [Arg("launch, or recall")] string? order = null,
            [Arg("Sends launched ground fleets to this latitude, with longitude; at most 100 metres from the mecha")] double? latitude = null,
            [Arg("Longitude of the place to go to")] double? longitude = null,
            [Arg("Sends launched fleets at this enemy: its number from dark_fog or find_members")] int? attack = null,
            [Arg("True lets these fleets go for buildings of the Dark Fog too")] bool? attackBuildings = null,
            [Arg("True refills lost fighters from the inventory")] bool? refill = null)
        {
            var player = Here.Player;
            var mecha = player.mecha;
            var module = space ? mecha.spaceCombatModule : mecha.groundCombatModule;
            var factory = space ? null : player.factory;
            if (module == null || module.moduleFleets == null)
            {
                throw new ToolException("The mecha has no fleets yet: the technology for them isn't researched");
            }
            if (fleet == null && (fighters != null || formation != null || enabled != null || order != null))
            {
                throw new ToolException("Name the fleet, from 0; without one this only shows them, sends them, or sets what all of them do");
            }
            module.attackBuilding = attackBuildings ?? module.attackBuilding;
            module.autoReplenishFleet = refill ?? module.autoReplenishFleet;
            if (fleet is int index)
            {
                Exchange.Within("fleet", index, 0, module.moduleFleets.Length - 1);
                ref var one = ref module.moduleFleets[index];
                if (one.fighters == null)
                {
                    throw new ToolException($"Fleet {index} isn't unlocked yet");
                }
                if (one.fleetId > 0 && (fighters != null || formation != null))
                {
                    throw new ToolException("The fleet is out; call it back first");
                }
                if (formation is int form)
                {
                    if (!space)
                    {
                        throw new ToolException("Only space fleets have formations");
                    }
                    Exchange.Within("formation", form, 0, FleetProto.kMechaFleetSpaceIds.Length - 1);
                    module.ChangeFleetConfig(index, FleetProto.kMechaFleetSpaceIds[form], mecha.fighterStorage, player);
                }
                if (fighters != null)
                {
                    Man(ref module.moduleFleets[index], fighters, Unlocked(module.moduleFleets[index], space));
                }
                if (enabled is bool on)
                {
                    module.moduleEnabled |= on;
                    module.moduleFleets[index].fleetEnabled = on;
                    if (!on)
                    {
                        module.RemoveFleetDirectly(index);
                    }
                }
                if (order != null)
                {
                    if (MachineTools.Choice("order", order, "launch", "recall") == 0)
                    {
                        Launch(module, index, factory, player);
                    }
                    else
                    {
                        module.RecycleFleet(index);
                    }
                }
            }
            if (latitude != null || longitude != null || attack != null)
            {
                Send(module, space, factory, player, latitude, longitude, attack);
            }
            return new
            {
                ground = Seen(mecha.groundCombatModule, false),
                inSpace = Seen(mecha.spaceCombatModule, true),
                hangar = Here.Contents(mecha.fighterStorage),
            };
        }

        [LiveTool("turret", "Sets turrets: their group, what they shoot at first, and a signal tower's or jammer's phase. What is left out stays. Ammunition is load.")]
        public static object Turret(
            [Arg("Ids of turrets, from buildings")] int[] ids,
            [Arg("Their group, 1 to 9; 0 for none")] int? group = null,
            [Arg("How much they go for enemies on the ground: off, low, normal or high")] string? ground = null,
            [Arg("The same for enemies in the air")] string? air = null,
            [Arg("The same for enemies in orbit")] string? orbit = null,
            [Arg("The same for enemies in space")] string? space = null,
            [Arg("For jammers: how far their pulse is shifted, 0 to 60 in steps of 6")] int? phase = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            const int Groups = 9;
            const int Whole = 60;
            const int Step = 6;
            var factory = Here.Factory(planet);
            var buffer = factory.defenseSystem.turrets.buffer;
            var wanted = new[] { ground, air, orbit, space }
                .Select((word, i) => word == null ? (int?)null : MachineTools.Choice(Layers[i], word, Priorities))
                .ToArray();
            if (group is int one)
            {
                Exchange.Within("group", one, 0, Groups);
            }
            if (phase is int shift)
            {
                Exchange.Within("phase", shift, 0, Whole);
            }
            var numbers = ids
                .Select(id => MachineTools.Part(factory, id, e => e.turretId, "a turret"))
                .ToList();
            foreach (var number in numbers)
            {
                var isJammer = buffer[number].type == ETurretType.Disturb;
                for (var layer = 0; layer < Layers.Length; layer++)
                {
                    if (wanted[layer] > 0 && ((int)buffer[number].vsCaps & Bits(layer, 3)) == 0)
                    {
                        throw new ToolException($"{Here.ItemName(factory.entityPool[buffer[number].entityId].protoId)} {buffer[number].entityId} can't shoot at {Layers[layer]} targets");
                    }
                    if (isJammer && wanted[layer] is 1 or 2)
                    {
                        throw new ToolException("A jammer is only off or high");
                    }
                }
                if (phase != null && !isJammer)
                {
                    throw new ToolException("Only jammers have a phase");
                }
            }
            foreach (var number in numbers)
            {
                ref var turret = ref buffer[number];
                if (group is int g)
                {
                    turret.SetGroup(g);
                }
                if (phase is int p)
                {
                    turret.phasePos = p / Step * Step;
                }
                var before = turret.vsSettings;
                for (var layer = 0; layer < Layers.Length; layer++)
                {
                    if (wanted[layer] is int priority)
                    {
                        turret.vsSettings = (VSLayerMask)(((int)turret.vsSettings & ~Bits(layer, 3)) | Bits(layer, priority));
                    }
                }
                if (turret.vsSettings != before)
                {
                    turret.Search(factory, PlanetFactory.PrefabDescByModelIndex[factory.entityPool[turret.entityId].modelIndex], GameMain.gameTick);
                }
            }
            return numbers
                .Select(number =>
                {
                    var turret = buffer[number];
                    return new
                    {
                        id = turret.entityId,
                        item = Here.ItemName(factory.entityPool[turret.entityId].protoId),
                        group = (int)turret.group,
                        targets = Layers
                            .Select((name, i) => (Name: name, Can: ((int)turret.vsCaps & Bits(i, 3)) != 0, Priority: ((int)turret.vsSettings >> (2 * i)) & 3))
                            .Where(l => l.Can)
                            .ToDictionary(l => l.Name, l => Priorities[l.Priority]),
                        ammo = turret.itemId > 0 ? new { item = Here.ItemName(turret.itemId), count = (int)turret.itemCount } : null,
                        supernova = Phase(turret),
                    };
                })
                .ToList();
        }

        [LiveTool("supernova", "Overloads turrets for a short time, or stops it: they shoot much harder after some seconds of charging and need much more power. For some turrets, a group, or all on the planet.")]
        public static object Supernova(
            [Arg("Ids of turrets, from buildings")] int[]? ids = null,
            [Arg("A group of turrets, 1 to 9")] int group = 0,
            [Arg("True for every turret on the planet")] bool all = false,
            [Arg("True stops it")] bool stop = false,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            const float LeastPower = 0.3f;
            var factory = Here.Factory(planet);
            var defence = factory.defenseSystem;
            var buffer = defence.turrets.buffer;
            if ((ids != null ? 1 : 0) + (group > 0 ? 1 : 0) + (all ? 1 : 0) != 1)
            {
                throw new ToolException("Say one of: ids, group, or all");
            }
            var numbers = ids?.Select(id => MachineTools.Part(factory, id, e => e.turretId, "a turret")).ToList()
                ?? Enumerable.Range(1, Math.Max(0, defence.turrets.cursor - 1)).Where(i => buffer[i].id == i && (all || buffer[i].group == group)).ToList();
            if (numbers.Count == 0)
            {
                throw new ToolException("There are no such turrets on the planet");
            }
            var ready = numbers
                .Where(n => Against(n) == null)
                .ToList();
            if (!stop && ready.Count == 0)
            {
                var reasons = numbers
                    .GroupBy(Against)
                    .Select(g => $"{g.Count()} {g.Key}");
                throw new ToolException($"None of these {numbers.Count} turrets can: {string.Join(", ", reasons)}");
            }
            foreach (var number in stop ? numbers : ready)
            {
                if (stop)
                {
                    buffer[number].CancelSupernova();
                }
                else
                {
                    buffer[number].SetSupernova();
                }
            }
            return new
            {
                turrets = numbers.Count,
                supernova = numbers
                    .GroupBy(n => Phase(buffer[n]))
                    .ToDictionary(g => g.Key, g => g.Count()),
            };

            // What keeps a turret from it. Without ammunition or power the game stops a supernova in its next step.
            string? Against(int number)
            {
                var turret = buffer[number];
                return turret.type == ETurretType.Disturb ? "without a supernova"
                    : turret.bulletCount == 0 && turret.itemCount == 0 ? "without ammunition"
                    : Power(number) < LeastPower ? "on a grid with less than 30 percent of its power"
                    : !turret.canStartSupernova ? "in one or resting after it"
                    : null;
            }

            float Power(int number)
            {
                return factory.powerSystem.networkServes[factory.powerSystem.consumerPool[buffer[number].pcId].networkId];
            }
        }

        /// <summary>How far a turret's supernova is: it charges for 4 seconds, shoots harder for 5, and can't start another for 10 after that.</summary>
        private static string Phase(TurretComponent turret)
        {
            return turret.supernovaCharging ? "charging" : turret.supernovaBursting ? "on" : turret.supernovaOnCD ? "resting" : "off";
        }

        [LiveTool("battle_base", "Sets a Battlefield Analysis Base: its charging power, its construction drones, its fighters, and what it picks up. What is left out stays; without any, only shows it. Its storage is box.")]
        public static object BattleBase(
            [Arg("The base's id, from buildings")] int id,
            [Arg("Most power for charging, in MW")] double? chargeMW = null,
            [Arg("True lets its drones work")] bool? drones = null,
            [Arg("What they do first: balanced, build or repair")] string? dronesFirst = null,
            [Arg("True rebuilds what the Dark Fog destroyed")] bool? rebuild = null,
            [Arg("True sends its fighters at enemies near it")] bool? fight = null,
            [Arg("The fighter it uses, by item name or id")] string? fighter = null,
            [Arg("True refills fighters from its storage")] bool? refill = null,
            [Arg("True picks up what enemies drop near it")] bool? pickUp = null,
            [Arg("The planet's id; the one the player is on when left out")] int planet = 0)
        {
            var factory = Here.Factory(planet);
            var number = MachineTools.Part(factory, id, e => e.battleBaseId, "a Battlefield Analysis Base");
            var station = factory.defenseSystem.battleBases.buffer[number];
            var building = station.constructionModule;
            var fighting = station.combatModule;
            var player = Here.Player;
            ref var consumer = ref factory.powerSystem.consumerPool[station.pcId];
            var first = dronesFirst == null ? building.dronePriority : MachineTools.Choice("dronesFirst", dronesFirst, "balanced", "build", "repair");
            var fighterId = fighter == null ? 0 : Here.Item(fighter).ID;
            if (fighter != null && !ItemProto.kFighterGroundIds.Contains(fighterId))
            {
                throw new ToolException($"{fighter} isn't a fighter for the ground; those are {string.Join(", ", ItemProto.kFighterGroundIds.Select(Here.ItemName))}");
            }
            if (fighter != null && fighting.moduleFleets[0].fleetId > 0)
            {
                throw new ToolException("Its fighters are out; fight false calls them back");
            }
            if (chargeMW is double megawatts)
            {
                var standard = LDB.items.Select(factory.entityPool[id].protoId).prefabDesc.workEnergyPerTick * TicksPerSecond / 1e6;
                Exchange.Within("chargeMW", megawatts, standard / 2, standard * 5);
                consumer.workEnergyPerTick = (long)((megawatts * 1e6 / TicksPerSecond) + 0.5);
            }
            if (drones is bool work && work != building.droneEnabled)
            {
                building.droneEnabled = work;
                if (work)
                {
                    building.SearchBuildTargets(factory, player, true);
                    building.SearchRepairTargets(factory, player, true);
                }
            }
            building.ChangeDronesPriority(factory, first);
            if (rebuild is bool again && again != building.autoReconstruct)
            {
                building.autoReconstruct = again;
                if (again && consumer.networkId > 0 && factory.powerSystem.netPool[consumer.networkId]?.consumerRatio > 0)
                {
                    building.SearchAutoReconstructTargets(factory, player, true);
                }
            }
            fighting.moduleEnabled = fight ?? fighting.moduleEnabled;
            fighting.autoReplenishFleet = refill ?? fighting.autoReplenishFleet;
            station.autoPickEnabled = pickUp ?? station.autoPickEnabled;
            if (fighterId > 0)
            {
                fighting.ChangeFleetConfig(0, fighterId, station.storage, player);
            }
            return new
            {
                id,
                chargeMW = consumer.workEnergyPerTick * TicksPerSecond / 1e6,
                energyPercent = station.energyMax > 0 ? Math.Round(100.0 * station.energy / station.energyMax) : 0,
                drones = new { working = building.droneEnabled, count = building.droneCount, waiting = building.droneIdleCount, first = new[] { "balanced", "build", "repair" }[building.dronePriority], rebuild = building.autoReconstruct },
                fighters = new { fight = fighting.moduleEnabled, @out = fighting.moduleFleets[0].fleetId > 0, count = fighting.moduleFleets[0].fighterCount, kinds = Kinds(fighting.moduleFleets[0]), refill = fighting.autoReplenishFleet },
                pickUp = station.autoPickEnabled,
                holds = Here.Contents(station.storage),
            };
        }

        private static int Bits(int layer, int priority)
        {
            return priority << (2 * layer);
        }

        private static void Launch(CombatModuleComponent module, int index, PlanetFactory? factory, Player player)
        {
            ref var fleet = ref module.moduleFleets[index];
            if (!module.moduleEnabled || !fleet.fleetEnabled)
            {
                throw new ToolException($"Fleet {index} is switched off; enabled true switches it on");
            }
            if (fleet.fleetId == 0)
            {
                if (!module.FleetHasFighter(index))
                {
                    throw new ToolException($"Fleet {index} has no fighters");
                }
                if (!player.mecha.CheckLaunchFleetCondition(module.isSpace))
                {
                    throw new ToolException("Ground fleets are launched on a planet, not in space flight");
                }
                if (player.mecha.EnergyNearEmpty())
                {
                    throw new ToolException("The mecha is nearly out of energy");
                }
                module.LaunchFleet(index, factory, player);
            }
            else if (module.isSpace)
            {
                module.sector.combatSpaceSystem.fleets.buffer[fleet.fleetId].dispatch = true;
            }
            else if (factory != null && fleet.fleetAstroId == factory.planet.astroId)
            {
                factory.combatGroundSystem.fleets.buffer[fleet.fleetId].dispatch = true;
            }
            fleet.inCommand = true;
        }

        private static void Send(CombatModuleComponent module, bool space, PlanetFactory? factory, Player player, double? latitude, double? longitude, int? attack)
        {
            if (!module.moduleFleets.Any(f => f.fleetId > 0 && f.inCommand))
            {
                throw new ToolException("No fleet is out and at command; order launch sends one out");
            }
            if (!space && factory == null)
            {
                throw new ToolException("Ground fleets are sent on the planet the mecha is on");
            }
            var pool = space ? module.sector.enemyPool : factory!.enemyPool;
            var fleets = space ? module.sector.combatSpaceSystem.fleets.buffer : factory!.combatGroundSystem.fleets.buffer;
            var place = default(VectorLF3);
            if (attack is int enemy)
            {
                if (enemy <= 0 || enemy >= pool.Length || pool[enemy].id != enemy)
                {
                    throw new ToolException($"There is no enemy {enemy} {(space ? "in space" : "on this planet")}");
                }
            }
            else
            {
                if (space)
                {
                    throw new ToolException("Space fleets are sent at an enemy: use attack");
                }
                if (latitude == null || longitude == null)
                {
                    throw new ToolException("A place needs latitude and longitude");
                }
                Vector3 there = Here.Direction(latitude.Value, longitude.Value) * factory!.planet.realRadius;
                Exchange.Within("metres from the mecha", Here.Distance(there, player.position), 0, Configs.freeMode.mechaCommandGroundFleetRange);
                place = there;
            }
            foreach (var fleet in module.moduleFleets.Where(f => f.fleetId > 0 && f.inCommand && (space || f.fleetAstroId == factory!.planet.astroId)))
            {
                if (attack is int target)
                {
                    var aim = new SkillTarget { type = ETargetType.Enemy, id = target, astroId = space ? pool[target].originAstroId : factory!.planetId };
                    fleets[fleet.fleetId].GiveAttackTargetOrder(ref aim);
                }
                else
                {
                    module.sector.InverseTransformToAstro_ref(factory!.planetId, ref player.uPosition, ref player.uRotation, out _, out var rotation);
                    VectorLF3 from = player.position;
                    fleets[fleet.fleetId].GiveAttackPosOrder(ref from, ref rotation, place, false);
                }
            }
        }

        /// <summary>Takes the fighters out of a fleet's places, and puts others in.</summary>
        private static void Man(ref ModuleFleet fleet, string fighter, int unlocked)
        {
            var player = Here.Player;
            var hangar = player.mecha.fighterStorage;
            var wanted = fighter.Length == 0 ? 0 : Here.Item(fighter).ID;
            if (wanted > 0 && !ItemProto.kFighterIds.Contains(wanted))
            {
                throw new ToolException($"{fighter} isn't a fighter");
            }
            for (var port = 0; port < unlocked; port++)
            {
                if (fleet.fighters[port].count > 0 && fleet.fighters[port].itemId == wanted)
                {
                    continue;
                }
                var isLarge = wanted > 0 && LDB.items.Select(wanted).isLargeSpaceFighter;
                if (wanted > 0 && LDB.items.Select(wanted).isSpaceFighter && isLarge != (fleet.fighters[port].size == ECraftSize.Large))
                {
                    continue;
                }
                if (wanted > 0)
                {
                    var (item, one) = (wanted, 1);
                    hangar.TakeTailItems(ref item, ref one, out _);
                    var fromHangar = item == wanted && one == 1;
                    if (!fromHangar && Exchange.Take(wanted, 1, out _) == 0)
                    {
                        break;
                    }
                }
                var there = 0;
                var count = 0;
                fleet.TakeFighterFromPort(port, ref there, ref count);
                if (wanted > 0 && !fleet.AddFighterToPort(port, wanted))
                {
                    player.TryAddItemToPackage(wanted, 1, 0, true);
                    if (count > 0)
                    {
                        fleet.AddFighterToPort(port, there);
                    }
                    throw new ToolException($"{fighter} doesn't fit into this fleet");
                }
                if (count > 0)
                {
                    var stored = hangar.AddItemStacked(there, count, 0, out _);
                    if (stored < count)
                    {
                        player.TryAddItemToPackage(there, count - stored, 0, true);
                    }
                }
            }
        }

        /// <summary>How many of a fleet's places are researched.</summary>
        private static int Unlocked(ModuleFleet fleet, bool space)
        {
            const int LargeCounts = 4;
            var history = Here.Data.history;
            if (!space)
            {
                return Math.Min(history.groundFleetPortCount, fleet.fighters.Length);
            }
            var weight = 0;
            return fleet.fighters
                .TakeWhile(f => (weight += f.size == ECraftSize.Large ? LargeCounts : 1) <= history.spaceFleetPortCount)
                .Count();
        }

        private static Dictionary<string, int> Kinds(ModuleFleet fleet)
        {
            return Here.Count(fleet.fighters.Where(f => f.count > 0).Select(f => (f.itemId, f.count)));
        }

        private static object? Seen(CombatModuleComponent? module, bool space)
        {
            return module?.moduleFleets == null
                ? null
                : new
                {
                    enabled = module.moduleEnabled,
                    attackBuildings = module.attackBuilding,
                    refill = module.autoReplenishFleet,
                    fleets = module.moduleFleets
                        .Select((f, i) => (Fleet: f, Index: i))
                        .Where(f => f.Fleet.fighters != null)
                        .Select(f => new
                        {
                            fleet = f.Index,
                            enabled = f.Fleet.fleetEnabled,
                            @out = f.Fleet.fleetId > 0,
                            atCommand = f.Fleet.inCommand,
                            places = Unlocked(f.Fleet, space),
                            fighters = Kinds(f.Fleet),
                        }),
                };
        }
    }
}
