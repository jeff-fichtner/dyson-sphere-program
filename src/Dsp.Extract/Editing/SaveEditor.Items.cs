using Dsp.Core.Game;

namespace Dsp.Extract;

public sealed partial class SaveEditor
{
    /// <summary>Soil is an item the game counts on its own, outside the inventory.</summary>
    private const int Soil = 1099;

    private void SetItems(SaveCopy copy, SaveEdit edit, List<SaveChange> changes)
    {
        var item = data.FindItem(Need(edit.Item, "item", edit.Kind));
        var amount = Need(edit.Amount, "amount", edit.Kind);
        if (amount < 0)
        {
            throw new ArgumentException($"{item.Name} can't be set to {amount}");
        }
        if (edit.BuildingId is not null)
        {
            var planet = Need(edit.Planet, "planet, as it names a building", edit.Kind);
            SetItemsInBuilding(copy, planet, FindBuilding(copy, planet, edit.BuildingId.Value), item, amount, changes);
            return;
        }
        switch (Need(edit.Holder, "a building id or a holder", edit.Kind).Trim().ToLowerInvariant())
        {
            case "inventory" when item.Id == Soil:
                var soil = copy.Part<SoilPart>(SavePartKind.Soil);
                changes.Add(new SaveChange("player", item.Name, soil.Amount, amount));
                soil.Amount = amount;
                break;
            case "inventory":
                var inventory = copy.Part<StoragePart>(SavePartKind.Inventory);
                var had = CountIn(inventory, item.Id);
                SetCount(inventory, item, amount, "The inventory", blocked: 0);
                changes.Add(new SaveChange("inventory", item.Name, had, amount));
                break;
            case "logistics":
                SetLogisticsSlot(copy, item, amount, changes);
                break;
            default:
                throw new ArgumentException($"\"{edit.Holder}\" doesn't hold items; use inventory or logistics, or name a building");
        }
    }

    private void SetItemsInBuilding(SaveCopy copy, int planet, Entity building, Item item, long amount, List<SaveChange> changes)
    {
        var name = Name(planet, building);
        if (building.Component(EntityComponent.Storage) is > 0 and var boxId)
        {
            var box = copy.Part<StoragesPart>(SavePartKind.Storages, planet).Boxes[boxId - 1]!;
            if (box.Type != 0)
            {
                throw new InvalidOperationException($"{name} takes only some items, slot by slot, so what it holds can't be set");
            }
            var had = CountIn(box, item.Id);
            SetCount(box, item, amount, name, box.Blocked);
            changes.Add(new SaveChange(name, item.Name, had, amount));
        }
        else if (building.Component(EntityComponent.Tank) is > 0 and var tankId)
        {
            var tank = copy.Part<StoragesPart>(SavePartKind.Storages, planet).Tanks.Records[tankId - 1];
            SetTank(tank, item, amount, name, changes);
        }
        else if (building.Component(EntityComponent.Station) is > 0 and var stationId)
        {
            var station = copy.Part<StationsPart>(SavePartKind.Stations, planet).Stations[stationId - 1]!;
            var slot = station.Slots.FirstOrDefault(s => s.Item == item.Id)
                ?? throw new InvalidOperationException($"{name} has no slot for {item.Name}; a Building edit sets one");
            if (amount > slot.Limit)
            {
                throw new InvalidOperationException($"{name} may hold {slot.Limit} {item.Name}, not {amount}; a Building edit raises the limit");
            }
            changes.Add(new SaveChange(name, item.Name, slot.Count, amount));
            slot.Points = KeptPoints(slot.Count, slot.Points, (int)amount);
            slot.Count = (int)amount;
        }
        else
        {
            throw new InvalidOperationException($"{name} is no storage box, tank or station, so what it holds can't be set");
        }
    }

    private static void SetTank(TankRecord tank, Item item, long amount, string name, List<SaveChange> changes)
    {
        if (!item.IsFluid)
        {
            throw new InvalidOperationException($"{name} holds fluids, and {item.Name} isn't one");
        }
        if (tank.Fluid != item.Id && tank.Count > 0)
        {
            throw new InvalidOperationException($"{name} holds another fluid; set that to 0 first");
        }
        if (amount > tank.Capacity)
        {
            throw new InvalidOperationException($"{name} holds {tank.Capacity} at most, not {amount}");
        }
        changes.Add(new SaveChange(name, item.Name, tank.Count, amount));
        tank.Points = KeptPoints(tank.Count, tank.Points, (int)amount);
        tank.Count = (int)amount;
        tank.Fluid = amount == 0 ? 0 : item.Id;
    }

    private static void SetLogisticsSlot(SaveCopy copy, Item item, long amount, List<SaveChange> changes)
    {
        var package = copy.Part<LogisticsPackagePart>(SavePartKind.LogisticsPackage);
        var slot = package.Slots.FirstOrDefault(s => s.Item == item.Id)
            ?? throw new InvalidOperationException($"No logistics slot is set to {item.Name}; the game's inventory window sets one");
        var limit = (long)slot.StackSize * package.StackMultiplier;
        if (amount > limit)
        {
            throw new InvalidOperationException($"The logistics slot for {item.Name} holds {limit} at most, not {amount}");
        }
        changes.Add(new SaveChange("logistics slots", item.Name, slot.Count, amount));
        slot.Points = KeptPoints(slot.Count, slot.Points, (int)amount);
        slot.Count = (int)amount;
    }

    private static long CountIn(StoragePart storage, int item)
    {
        return storage.Slots.Where(s => s.Item == item).Sum(s => (long)s.Count);
    }

    /// <summary>Makes a storage hold a number of an item in all, taking from its first slots or filling them as the game does.</summary>
    private static void SetCount(StoragePart storage, Item item, long amount, string name, int blocked)
    {
        var difference = amount - CountIn(storage, item.Id);
        if (difference >= 0)
        {
            Put(storage, item, difference, points: 0, name, blocked);
            return;
        }
        var left = -difference;
        foreach (var slot in storage.Slots.Where(s => s.Item == item.Id && s.Count > 0))
        {
            if (left == 0)
            {
                break;
            }
            var taken = (int)Math.Min(left, slot.Count);
            slot.Points = KeptPoints(slot.Count, slot.Points, slot.Count - taken);
            slot.Count -= taken;
            left -= taken;
            if (slot.Count == 0)
            {
                // A slot set to one item stays its own when it is empty.
                slot.Item = slot.Filter;
                slot.StackSize = slot.Filter == 0 ? 0 : slot.StackSize;
            }
        }
    }

    /// <summary>Puts items in, in the first slots that take them; refused when they don't all fit.</summary>
    private static void Put(StoragePart storage, Item item, long count, long points, string name, int blocked)
    {
        var left = count;
        foreach (var slot in storage.Slots.Take(storage.Slots.Count - blocked))
        {
            if (left == 0)
            {
                break;
            }
            if (slot.Item == 0)
            {
                slot.Item = item.Id;
                slot.StackSize = slot.Filter == 0 ? item.StackSize : slot.StackSize;
            }
            if (slot.Item != item.Id || slot.Count >= slot.StackSize)
            {
                continue;
            }
            var put = Math.Min(left, slot.StackSize - slot.Count);
            // The last items take the points that don't divide evenly with them.
            var pointsPut = put == left ? points : points * put / left;
            slot.Count += (int)put;
            slot.Points += (int)pointsPut;
            left -= put;
            points -= pointsPut;
        }
        if (left > 0)
        {
            throw new InvalidOperationException($"{name} has no room for {left} of the {count} {item.Name} to put in");
        }
    }

    /// <summary>The proliferator points that stay when a stack goes from one count to a smaller one; items added have none.</summary>
    private static int KeptPoints(int had, int points, int kept)
    {
        return kept >= had ? points : (int)((long)points * kept / had);
    }
}
