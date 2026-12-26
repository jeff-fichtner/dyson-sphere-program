using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;

namespace Dsp.Live.Tools
{
    /// <summary>The mecha itself: coming back after its destruction, its switches, its slots and what lies around it.</summary>
    public static class MechaTools
    {
        [LiveTool("respawn", "Brings the mecha back after it was destroyed, as the game's death screen does. It costs metadata, which belongs to the player's account and not to this save; sandbox games pay nothing. Without a way it shows what each one costs.")]
        public static object Respawn(
            [Arg("home, on the first planet, without what it carried; or here, put together again on the spot with all it carried, at twice the cost")] string? how = null,
            [Arg("Which of the prices shown to pay, from 0")] int price = 0,
            [Arg("Must be true to spend metadata")] bool spendMetadata = false)
        {
            const int Reassemble = 2;
            const int Redeploy = 3;
            var player = Here.Player;
            var death = player.controller.actionDeath;
            if (player.isAlive)
            {
                throw new ToolException("The mecha is whole");
            }
            var prices = death.GetCurrentOptions();
            if (how == null)
            {
                return new
                {
                    deaths = player.deathCount,
                    home = prices.Select(p => Metadata.Named(p, 1)),
                    here = prices.Select(p => Metadata.Named(p, 2)),
                    has = Metadata.Has(),
                };
            }
            if (death.respawning)
            {
                throw new ToolException("The mecha is on its way back already");
            }
            var isHere = MachineTools.Choice("how", how, "home", "here") == 1;
            Exchange.Within("price", price, 0, prices.Length - 1);
            var isFree = Here.Data.gameDesc.isSandboxMode;
            if (!isFree)
            {
                Metadata.Check(prices[price], isHere ? 2 : 1, spendMetadata, DSPGame.propertySystem.GetItemAvaliablePropertyForRespawn);
            }
            death.selectedRespawnOption = isFree ? -1 : price;
            death.Respawn(isHere ? Reassemble : Redeploy);
            return new { how, paid = isFree ? null : Metadata.Named(prices[price], isHere ? 2 : 1), note = "It takes some seconds; events tells when the mecha is whole again" };
        }

        [LiveTool("cancel_craft", "Takes things out of the mecha's crafting queue and gives the ingredients back.")]
        public static object CancelCraft([Arg("The place in the queue that craft shows, from 0; everything when left out")] int? place = null)
        {
            var forge = Here.Player.mecha.forge;
            if (place is int wanted)
            {
                var own = forge.tasks
                    .Select((task, i) => (Task: task, Index: i))
                    .Where(t => t.Task.parentTaskIndex < 0)
                    .ToList();
                if (wanted < 0 || wanted >= own.Count)
                {
                    throw new ToolException($"The queue has {own.Count} entries");
                }
                forge.CancelTask(own[wanted].Index);
                forge.CalculateExtra();
            }
            else
            {
                forge.CancelAllTasks();
            }
            return new { queue = forge.tasks.Where(t => t.parentTaskIndex < 0).Select(t => new { recipe = LDB.recipes.Select(t.recipeId).name, t.count }) };
        }

        [LiveTool("logistics_slot", "Sets the mecha's logistics slots, which bots fill and empty: the item, below how many bots bring it, and above how many they take it away. Without a slot it shows them.")]
        public static object LogisticsSlot(
            [Arg("The slot, from 0")] int? slot = null,
            [Arg("The item's name or id; empty clears the slot")] string? item = null,
            [Arg("Bots bring it up to this many")] int? keep = null,
            [Arg("Bots take away what is over this many; -1 never does")] int? remove = null,
            [Arg("Moves this many from the inventory into the slot; below zero takes them out")] int move = 0,
            [Arg("True lets bots serve the player, false stops them")] bool? enabled = null)
        {
            const int MostStacks = 30;
            var player = Here.Player;
            var package = player.deliveryPackage;
            if (!package.unlocked)
            {
                throw new ToolException("The mecha has no logistics slots yet: the technology for them isn't researched");
            }
            if (slot is int at)
            {
                Exchange.Within("slot", at, 0, package.gridLength - 1);
                if (!package.IsGridActive(at))
                {
                    throw new ToolException($"Slot {at} isn't unlocked yet");
                }
                var itemId = item == null ? package.grids[at].itemId : item.Length == 0 ? 0 : Here.Item(item).ID;
                if (itemId != package.grids[at].itemId)
                {
                    var other = Array.FindIndex(package.grids, g => itemId > 0 && g.itemId == itemId);
                    if (other >= 0)
                    {
                        throw new ToolException($"Slot {other} has {Here.ItemName(itemId)} already");
                    }
                    if (package.grids[at].count > 0 && Move(at, -package.grids[at].count) != 0)
                    {
                        throw new ToolException("The slot isn't empty and the inventory has no room for what is in it");
                    }
                    player.SetDeliveryItem(at, itemId);
                }
                if ((keep != null || remove != null || move != 0) && itemId == 0)
                {
                    throw new ToolException("The slot has no item");
                }
                var most = MostStacks * package.grids[at].stackSize;
                if (keep is int wanted)
                {
                    Exchange.Within("keep", wanted, 0, most);
                    package.grids[at].requireCount = wanted;
                    package.grids[at].recycleCount = Math.Max(package.grids[at].recycleCount, wanted);
                }
                if (remove is int over)
                {
                    package.grids[at].recycleCount = over < 0 ? int.MaxValue : over;
                    package.grids[at].requireCount = Math.Min(package.grids[at].requireCount, package.grids[at].recycleCount);
                }
                if (move != 0)
                {
                    Move(at, move);
                }
            }
            if (enabled is bool isOn && isOn != package.enable)
            {
                package.enable = isOn;
            }
            return new
            {
                enabled = package.enable,
                slots = package.grids
                    .Select((g, i) => (Grid: g, Index: i))
                    .Where(g => package.IsGridActive(g.Index))
                    .Select(g => new
                    {
                        slot = g.Index,
                        item = g.Grid.itemId > 0 ? Here.ItemName(g.Grid.itemId) : null,
                        g.Grid.count,
                        keep = g.Grid.requireCount,
                        remove = g.Grid.recycleCount == int.MaxValue ? (int?)null : g.Grid.recycleCount,
                        onTheWay = g.Grid.ordered,
                    }),
            };

            // Moves between the inventory and a slot, and says how many are in the slot then.
            int Move(int index, int count)
            {
                var itemId = package.grids[index].itemId;
                if (count > 0)
                {
                    var taken = Exchange.Take(itemId, count, out var inc);
                    var put = package.AddItem(index, itemId, taken, inc, out var back);
                    if (put < taken)
                    {
                        Exchange.Give(itemId, taken - put, back);
                    }
                }
                else if (count < 0)
                {
                    var wanted = -count;
                    package.TakeItemFromGrid(index, ref itemId, ref wanted, out var inc);
                    var given = Exchange.Give(itemId, wanted, inc, out var incLeft);
                    if (given < wanted)
                    {
                        package.AddItem(index, itemId, wanted - given, incLeft, out _);
                    }
                }
                return package.grids[index].count;
            }
        }

        [LiveTool("mecha", "How the mecha is, and its switches: refilling its slots from the inventory, its shield, and what its construction drones do. What is left out stays.")]
        public static object State(
            [Arg("True refills fuel from the inventory")] bool? refillFuel = null,
            [Arg("True refills ammunition and bombs")] bool? refillAmmo = null,
            [Arg("True refills the fighters' hangar")] bool? refillFighters = null,
            [Arg("True refills warpers")] bool? refillWarpers = null,
            [Arg("True charges the shield")] bool? chargeShield = null,
            [Arg("How fast it charges, 1 to 3; more takes more energy")] int? shieldSpeed = null,
            [Arg("True lets construction drones work")] bool? drones = null,
            [Arg("What drones do first: balanced, build or repair")] string? dronesFirst = null,
            [Arg("True lets drones build")] bool? dronesBuild = null,
            [Arg("True lets drones repair")] bool? dronesRepair = null,
            [Arg("True rebuilds what the Dark Fog destroyed")] bool? rebuild = null,
            [Arg("True lets the mecha's lab take matrices from the inventory by itself")] bool? labFromInventory = null,
            [Arg("True throws away the fuel that is burning, so that the next one in the chamber starts")] bool dropBurningFuel = false)
        {
            const int FirstSpeed = 1;
            const int LastSpeed = 3;
            const int FullRod = 2207;
            const int EmptyRod = 2206;
            var player = Here.Player;
            var mecha = player.mecha;
            var module = mecha.constructionModule;
            var history = Here.Data.history;
            var factory = player.factory;
            if ((chargeShield != null || shieldSpeed != null) && !mecha.energyShieldUnlocked)
            {
                throw new ToolException("The mecha has no shield yet: the technology for it isn't researched");
            }
            if (shieldSpeed is int wantedSpeed)
            {
                Exchange.Within("shieldSpeed", wantedSpeed, FirstSpeed, LastSpeed);
            }
            var first = dronesFirst == null ? module.dronePriority : MachineTools.Choice("dronesFirst", dronesFirst, "balanced", "build", "repair");
            if (first != module.dronePriority && factory == null)
            {
                throw new ToolException("What drones do first can be set only on a planet with buildings");
            }
            if (rebuild == true && history.autoReconstructSpeed <= 0)
            {
                throw new ToolException("Rebuilding by itself isn't researched yet");
            }
            if (dropBurningFuel && mecha.reactorItemId != 0)
            {
                var next = mecha.reactorStorage.grids.LastOrDefault(g => g.count > 0);
                if (next.count == 0 || (next.itemId == mecha.reactorItemId && next.inc / next.count == mecha.reactorItemInc))
                {
                    throw new ToolException("There is no other fuel in the chamber, so nothing would be gained");
                }
            }
            mecha.autoReplenishFuel = refillFuel ?? mecha.autoReplenishFuel;
            mecha.autoReplenishAmmo = refillAmmo ?? mecha.autoReplenishAmmo;
            mecha.autoReplenishHangar = refillFighters ?? mecha.autoReplenishHangar;
            mecha.autoReplenishWarper = refillWarpers ?? mecha.autoReplenishWarper;
            mecha.energyShieldRechargeEnabled = chargeShield ?? mecha.energyShieldRechargeEnabled;
            mecha.energyShieldRechargeSpeed = shieldSpeed ?? mecha.energyShieldRechargeSpeed;
            history.autoManageLabItems = labFromInventory ?? history.autoManageLabItems;
            module.droneConstructEnabled = dronesBuild ?? module.droneConstructEnabled;
            module.droneRepairEnabled = dronesRepair ?? module.droneRepairEnabled;
            if (first != module.dronePriority)
            {
                module.ChangeDronesPriority(factory, first);
            }
            if (drones is bool work && work != module.droneEnabled)
            {
                module.ToggleConstructionDrones(factory, player);
            }
            if (rebuild is bool again && again != module.autoReconstruct)
            {
                module.ToggleAutoReconstruct(history, factory, player);
            }
            if (dropBurningFuel && mecha.reactorItemId != 0)
            {
                if (mecha.reactorItemId == FullRod)
                {
                    player.TryAddItemToPackage(EmptyRod, 1, mecha.reactorItemInc, true);
                }
                mecha.reactorItemId = 0;
                mecha.reactorEnergy = 0;
                mecha.reactorItemInc = 0;
            }
            return new
            {
                whole = player.isAlive,
                deaths = player.deathCount,
                health = new { now = mecha.hp, most = mecha.hpMaxApplied },
                energyPercent = Here.EnergyPercent(player),
                burning = mecha.reactorItemId > 0 ? Here.ItemName(mecha.reactorItemId) : null,
                shield = mecha.energyShieldUnlocked ? new { percent = Math.Round(mecha.energyShieldPercentage * 100, 1), charging = mecha.energyShieldRechargeEnabled, speed = mecha.energyShieldRechargeSpeed } : null,
                refill = new { fuel = mecha.autoReplenishFuel, ammo = mecha.autoReplenishAmmo, fighters = mecha.autoReplenishHangar, warpers = mecha.autoReplenishWarper },
                drones = new { working = module.droneEnabled, count = module.droneCount, waiting = module.droneIdleCount, first = new[] { "balanced", "build", "repair" }[module.dronePriority], build = module.droneConstructEnabled, repair = module.droneRepairEnabled, rebuild = module.autoReconstruct },
                slots = new { fuel = Here.Contents(mecha.reactorStorage), warpers = Here.Contents(mecha.warpStorage), ammo = Here.Contents(mecha.ammoStorage), bombs = Here.Contents(mecha.bombStorage), fighters = Here.Contents(mecha.fighterStorage) },
                labFromInventory = history.autoManageLabItems,
            };
        }

        [LiveTool("take_from_mecha", "Moves items out of the mecha's own slots (fuel, warpers, ammunition, bombs, fighters) into the inventory.")]
        public static object TakeFromMecha([Arg("The item's name or id")] string item, [Arg("How many; all when left out")] int count = int.MaxValue)
        {
            var proto = Here.Item(item);
            var player = Here.Player;
            var slots = ItemTools.MechaSlots(player.mecha, proto);
            var taken = slots.TakeItem(proto.ID, Math.Min(count, slots.GetItemCount(proto.ID)), out var inc);
            var given = Exchange.Give(proto.ID, taken, inc, out var incLeft);
            if (given < taken)
            {
                slots.AddItem(proto.ID, taken - given, incLeft, out _);
            }
            return new { item = proto.name, moved = given, carried = player.package.GetItemCount(proto.ID), inMecha = Here.Contents(slots) };
        }

        [LiveTool("arrange_inventory", "Puts the inventory in order, or keeps slots of it for an item.")]
        public static object ArrangeInventory(
            [Arg("True sorts it")] bool sort = false,
            [Arg("Slots to keep for the item, from 0")] int[]? slots = null,
            [Arg("The item's name or id; empty frees the slots")] string item = "")
        {
            var package = Here.Player.package;
            var filter = item.Length == 0 ? 0 : Here.Item(item).ID;
            foreach (var slot in slots ?? Array.Empty<int>())
            {
                Exchange.Within("a slot", slot, 0, package.size - 1);
                var grid = package.grids[slot];
                if (filter > 0 && grid.count > 0 && grid.itemId != filter)
                {
                    throw new ToolException($"Slot {slot} holds {Here.ItemName(grid.itemId)}");
                }
            }
            if (sort)
            {
                package.Sort();
            }
            if (filter > 0 && slots?.Length > 0)
            {
                package.type = EStorageType.Filtered;
            }
            foreach (var slot in slots ?? Array.Empty<int>())
            {
                package.SetFilter(slot, filter);
            }
            package.NotifyStorageChange();
            return new
            {
                slots = package.grids
                    .Take(package.size)
                    .Select((g, i) => new { slot = i, item = g.count > 0 ? Here.ItemName(g.itemId) : null, g.count, keptFor = g.filter > 0 ? Here.ItemName(g.filter) : null })
                    .Where(g => g.item != null || g.keptFor != null),
            };
        }

        [LiveTool("litter", "Items lying about: counts them, picks up what is within 50 metres, throws items out of the inventory, or removes all litter in the cluster.")]
        public static object Litter(
            [Arg("True picks up what lies within 50 metres; only this item with item")] bool pickUp = false,
            [Arg("The item's name or id, for pickUp and drop")] string? item = null,
            [Arg("Throws this many out of the inventory")] int drop = 0,
            [Arg("True destroys all litter in the whole cluster, for good")] bool removeAll = false)
        {
            const float Reach = 50;
            const int BeingPicked = 35;
            var player = Here.Player;
            var system = Here.Data.trashSystem;
            var proto = item == null ? null : Here.Item(item);
            var picked = 0;
            var dropped = 0;
            if (drop > 0)
            {
                if (proto == null)
                {
                    throw new ToolException("Say which item to drop");
                }
                dropped = Exchange.Take(proto.ID, drop, out var inc);
                if (dropped > 0)
                {
                    player.ThrowTrash(proto.ID, dropped, inc, 0);
                }
            }
            var container = system.container;
            if (pickUp)
            {
                var planet = Here.Data.localPlanet?.astroId ?? throw new ToolException("Litter is picked up only on a planet");
                for (var i = 0; i < container.trashCursor; i++)
                {
                    ref var trash = ref container.trashObjPool[i];
                    if (trash.item > 0 && trash.expire < 0 && container.trashDataPool[i].landPlanetId == planet
                        && (proto == null || trash.item == proto.ID)
                        && (trash.rPos - player.position).sqrMagnitude < Reach * Reach)
                    {
                        picked += trash.count;
                        trash.expire = BeingPicked;
                    }
                }
            }
            if (removeAll)
            {
                system.ClearAllTrash();
            }
            return new
            {
                picked,
                dropped,
                lying = Here.Count(container.trashObjPool
                    .Take(container.trashCursor)
                    .Where(t => t.item > 0 && t.expire < 0)
                    .Select(t => (t.item, t.count))),
            };
        }

        [LiveTool("loot", "Which of the items that destroyed enemies drop are dropped at all, and which are picked up. Without an item it shows the rules.")]
        public static object Loot(
            [Arg("The item's name or id")] string? item = null,
            [Arg("False keeps enemies from dropping it")] bool? drops = null,
            [Arg("Only on this planet, by id; everywhere when left out")] int planet = 0,
            [Arg("leave it lying, take it on contact, or collect it from 50 metres by itself")] string? pickUp = null)
        {
            const int Leave = 0;
            const int Collect = 1;
            var trash = Here.Data.trashSystem;
            var filters = Here.Player.controller.actionPick.pickFilters;
            if (item != null)
            {
                var id = Here.Item(item).ID;
                var pick = pickUp == null ? -1 : MachineTools.Choice("pickUp", pickUp, "leave", "take", "collect");
                if (planet != 0)
                {
                    Here.Planet(planet);
                }
                if (drops is bool isDropped)
                {
                    if (planet != 0)
                    {
                        trash.customEnemyDropSettings[Key(planet, id)] = isDropped ? 1 : 0;
                    }
                    else if (trash.globalEnemyDropBans.Contains(id) == isDropped)
                    {
                        // Planets with rules of their own keep what they had.
                        foreach (var own in trash.customEnemyDropSettings.Keys.Select(k => (int)(k >> 32)).Distinct().ToList())
                        {
                            if (!trash.customEnemyDropSettings.ContainsKey(Key(own, id)))
                            {
                                trash.customEnemyDropSettings.Add(Key(own, id), isDropped ? 0 : 1);
                            }
                        }
                        if (isDropped)
                        {
                            trash.globalEnemyDropBans.Remove(id);
                        }
                        else
                        {
                            trash.globalEnemyDropBans.Add(id);
                        }
                    }
                }
                if (pick == 1)
                {
                    filters.Remove(id);
                }
                else if (pick >= 0)
                {
                    filters[id] = pick == 0 ? Leave : Collect;
                }
            }
            return new
            {
                notDropped = trash.globalEnemyDropBans.Select(Here.ItemName),
                byPlanet = trash.customEnemyDropSettings.Select(s => new { planet = (int)(s.Key >> 32), item = Here.ItemName((int)(uint)s.Key), drops = s.Value == 1 }),
                leftLying = filters.Where(f => f.Value == Leave).Select(f => Here.ItemName(f.Key)),
                collected = filters.Where(f => f.Value == Collect).Select(f => Here.ItemName(f.Key)),
            };

            static long Key(int planetId, int itemId)
            {
                return ((long)planetId << 32) | (uint)itemId;
            }
        }
    }
}
