namespace Dsp.Extract;

/// <summary>Where the player is and what is held in the hand: the head of the save's player block.</summary>
internal sealed class PlayerPlacePart : ISaveRecord
{
    /// <summary>The planet the game loads around the player; the save holds it beside the player's own.</summary>
    public int LocalPlanet;
    public int Version;
    public int Planet;
    public int InventoryColumns;
    public bool Alive;
    public int Deaths;
    public int InvincibleTicks;
    public Vector3f Position;
    public byte[] PlaceInSpace = [];
    public int Movement;
    public float WarpState;
    public bool WarpCommand;
    public byte[] SpeedInSpace = [];
    public int HandItem;
    public int HandCount;
    public int HandPoints;

    public void Layout(SaveFields f)
    {
        f.Int(ref LocalPlanet);
        f.Int(ref Version);
        f.Int(ref Planet);
        if (Version >= 6)
        {
            f.Int(ref InventoryColumns);
        }
        if (Version >= 4)
        {
            f.Bool(ref Alive);
            f.Int(ref Deaths);
        }
        if (Version >= 5)
        {
            f.Int(ref InvincibleTicks);
        }
        f.Vector(ref Position);
        f.Raw(ref PlaceInSpace, (3 * 8) + (4 * 4));
        f.Int(ref Movement);
        f.Float(ref WarpState);
        f.Bool(ref WarpCommand);
        f.Raw(ref SpeedInSpace, 3 * 8);
        f.Int(ref HandItem);
        f.Int(ref HandCount);
        if (Version >= 2)
        {
            f.Int(ref HandPoints);
        }
    }
}

/// <summary>Slots that hold items: the inventory, a storage box, one of the mecha's own stores.</summary>
internal sealed class StoragePart : ISaveRecord
{
    public int Version;
    public int Id;
    public int Entity;
    public int[] Links = [];

    /// <summary>What may go in: 0 anything, 9 only what each slot is set to; the numbers between, a kind of item.</summary>
    public int Type;
    public int Blocked;
    public List<StorageSlot> Slots = [];

    public void Layout(SaveFields f)
    {
        f.Int(ref Version);
        f.Int(ref Id);
        f.Int(ref Entity);
        if (Version >= 1)
        {
            f.Ints(ref Links, 4);
        }
        f.Int(ref Type);
        var size = f.Count(Slots.Count);
        if (Version >= 1)
        {
            f.Int(ref Blocked);
        }
        f.Records(ref Slots, size);
        if (Version < 2)
        {
            throw new InvalidDataException($"A storage is written in version {Version} of its layout, from before proliferator points; load the save in the game and save it again first");
        }
    }
}

internal sealed class StorageSlot : ISaveRecord
{
    public int Item;
    public int Filter;
    public int Count;
    public int StackSize;
    public int Points;

    public void Layout(SaveFields f)
    {
        f.Int(ref Item);
        f.Int(ref Filter);
        f.Int(ref Count);
        f.Int(ref StackSize);
        f.Int(ref Points);
    }
}

/// <summary>The logistics slots beside the inventory, which distributors fill and empty.</summary>
internal sealed class LogisticsPackagePart : ISaveRecord
{
    public int Version;
    public int StackMultiplier;
    public List<LogisticsSlot> Slots = [];
    public bool Enabled;
    public bool Unlocked;
    public int Rows;
    public int Columns;

    public void Layout(SaveFields f)
    {
        f.Int(ref Version);
        var count = f.Count(Slots.Count);
        f.Int(ref StackMultiplier);
        f.Records(ref Slots, count);
        f.Bool(ref Enabled);
        f.Bool(ref Unlocked);
        f.Int(ref Rows);
        f.Int(ref Columns);
    }
}

internal sealed class LogisticsSlot : ISaveRecord
{
    public int Item;
    public int Count;
    public int Points;
    public int Ordered;
    public int StackSize;
    public int Wanted;
    public int Recycled;

    public void Layout(SaveFields f)
    {
        f.Int(ref Item);
        if (Item > 0)
        {
            f.Int(ref Count);
            f.Int(ref Points);
            f.Int(ref Ordered);
            f.Int(ref StackSize);
            f.Int(ref Wanted);
            f.Int(ref Recycled);
        }
    }
}

/// <summary>The player's soil, which the game keeps as a number and not in the inventory.</summary>
internal sealed class SoilPart : ISaveRecord
{
    public long Amount;

    public void Layout(SaveFields f)
    {
        f.Long(ref Amount);
    }
}
