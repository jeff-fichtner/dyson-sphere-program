using System;
using System.Linq;
using Dsp.Live.Protocol;

namespace Dsp.Live.Tools
{
    /// <summary>Items: what the player carries and buildings hold, and moving, making and giving them.</summary>
    public static class ItemTools
    {
        /// <summary>The game hands items to machines in a byte, so they go in portions.</summary>
        private const int MachinePortion = 20;

        /// <summary>The crafting the mecha does in a second at speed 1, in the units its tasks count in.</summary>
        private const double CraftPerSecond = 600000;

        [LiveTool("inventory", "What the player carries: the inventory with its free slots, the logistics slots, what is in hand, and the mecha's fuel.")]
        public static object Inventory()
        {
            var player = Here.Player;
            return new
            {
                items = Here.Contents(player.package),
                freeSlots = player.package.grids.Count(g => g.count == 0),
                slots = player.package.size,
                logistics = player.deliveryPackage.unlocked ? Here.Count(player.deliveryPackage.grids.Select(g => (g.itemId, g.count))) : null,
                inHand = player.inhandItemId > 0 ? new { item = Here.ItemName(player.inhandItemId), count = player.inhandItemCount } : null,
                fuel = Here.Contents(player.mecha.reactorStorage),
            };
        }

        [LiveTool("give_items", "Gives the player items out of nothing.")]
        public static object GiveItems([Arg("The item's name or id")] string item, [Arg("How many")] int count)
        {
            var proto = Here.Item(item);
            var player = Here.Player;
            var given = player.TryAddItemToPackage(proto.ID, count, 0, false);
            return new { item = proto.name, given, carried = player.package.GetItemCount(proto.ID) };
        }

        [LiveTool("remove_items", "Takes items from the player's inventory and destroys them.")]
        public static object RemoveItems([Arg("The item's name or id")] string item, [Arg("How many")] int count)
        {
            var proto = Here.Item(item);
            var package = Here.Player.package;
            var removed = package.TakeItem(proto.ID, count, out _);
            return new { item = proto.name, removed, carried = package.GetItemCount(proto.ID) };
        }

        [LiveTool("put_in_mecha", "Moves items from the player's inventory into the mecha's own slots: fuel into its core, warpers, ammunition, bombs or fighters. Without fuel the mecha slows to a crawl and can't mine or craft.")]
        public static object PutInMecha([Arg("The item's name or id")] string item, [Arg("How many")] int count)
        {
            var proto = Here.Item(item);
            var player = Here.Player;
            var slots = MechaSlots(player.mecha, proto);
            var taken = player.package.TakeItem(proto.ID, count, out var inc);
            var accepted = slots.AddItem(proto.ID, taken, inc, out var incBack);
            if (accepted < taken)
            {
                player.package.AddItemStacked(proto.ID, taken - accepted, incBack, out _);
            }
            return new { item = proto.name, moved = accepted, carried = player.package.GetItemCount(proto.ID), inMecha = Here.Contents(slots) };
        }

        internal static StorageComponent MechaSlots(Mecha mecha, ItemProto proto)
        {
            if (proto.ID == Mecha.WARPER_ITEMID)
            {
                return mecha.warpStorage;
            }
            if (proto.isAmmo)
            {
                return mecha.ammoStorage;
            }
            if (proto.isBomb)
            {
                return mecha.bombStorage;
            }
            if (proto.isFighter)
            {
                return mecha.fighterStorage;
            }
            return proto.FuelType > 0
                ? mecha.reactorStorage
                : throw new ToolException($"{proto.name} isn't fuel, a warper, ammunition, a bomb or a fighter, so the mecha has no slot for it");
        }

        [LiveTool("take_from_building", "Moves what a building holds into the player's inventory: everything, like the game's quick take-out, or some of one item from a storage box.")]
        public static object TakeFromBuilding(
            [Arg("Its id, from buildings")] int id,
            [Arg("Only this item, by name or id (storage boxes)")] string? item = null,
            [Arg("How many of it; all when left out")] int count = int.MaxValue)
        {
            var factory = Here.LocalFactory();
            BuildingTools.CheckEntity(factory, id);
            if (item == null)
            {
                factory.EntityFastTakeOut(id, true, out var bundle, out var inventoryFull);
                return new { taken = Here.Count(bundle.items.Select(i => (i.Key, i.Value))), inventoryFull };
            }
            var box = factory.entityPool[id].storageId;
            if (box == 0)
            {
                throw new ToolException($"{id} isn't a storage box; leave the item out to take everything it holds");
            }
            var proto = Here.Item(item);
            var storage = factory.factoryStorage.storagePool[box];
            var wanted = Math.Min(count, storage.GetItemCount(proto.ID));
            var lifted = factory.PickFromStorage(id, proto.ID, wanted, out var inc);
            var taken = Here.Player.TryAddItemToPackage(proto.ID, lifted, inc, false);
            if (taken < lifted)
            {
                factory.InsertIntoStorage(id, proto.ID, lifted - taken, 0, out _, false);
            }
            return new { item = proto.name, taken, leftInside = storage.GetItemCount(proto.ID) };
        }

        [LiveTool("put_in_building", "Moves items from the player's inventory into a building that takes them: a storage box, a machine, a lab, a generator.")]
        public static object PutInBuilding(
            [Arg("Its id, from buildings")] int id,
            [Arg("The item's name or id")] string item,
            [Arg("How many")] int count)
        {
            var factory = Here.LocalFactory();
            BuildingTools.CheckEntity(factory, id);
            var proto = Here.Item(item);
            var package = Here.Player.package;
            var isBox = factory.entityPool[id].storageId > 0;
            var moved = 0;
            while (moved < count)
            {
                var portion = package.TakeItem(proto.ID, isBox ? count - moved : Math.Min(count - moved, MachinePortion), out var inc);
                if (portion == 0)
                {
                    break;
                }
                var incBack = 0;
                int accepted;
                if (isBox)
                {
                    accepted = factory.InsertIntoStorage(id, proto.ID, portion, inc, out incBack, false);
                }
                else
                {
                    accepted = factory.InsertInto(id, 0, proto.ID, (byte)portion, (byte)inc, out var remain);
                    incBack = remain;
                }
                moved += accepted;
                if (accepted < portion)
                {
                    package.AddItemStacked(proto.ID, portion - accepted, incBack, out _);
                    break;
                }
            }
            return new { item = proto.name, moved, stillCarried = package.GetItemCount(proto.ID) };
        }

        [LiveTool("craft", "Queues a recipe in the mecha; parts it needs that are missing are made first.")]
        public static object Craft([Arg("The recipe's name or id")] string recipe, [Arg("How many times")] int count = 1)
        {
            var proto = Here.Recipe(recipe);
            var forge = Here.Player.mecha.forge;
            if (!forge.TryAddTask(proto.ID, count, false))
            {
                var possible = forge.PredictTaskCount(proto.ID, count, false);
                throw new ToolException($"The mecha can't make {count} of {proto.name}: it can make {possible} with what the player carries, as far as it is researched and made by hand");
            }
            forge.AddTask(proto.ID, count);
            return new
            {
                queue = forge.tasks
                    .Where(t => t.parentTaskIndex < 0)
                    .Select(t => new { recipe = LDB.recipes.Select(t.recipeId).name, t.count, secondsEach = t.tickSpend / (CraftPerSecond * Here.Player.mecha.replicateSpeed) }),
            };
        }
    }
}
