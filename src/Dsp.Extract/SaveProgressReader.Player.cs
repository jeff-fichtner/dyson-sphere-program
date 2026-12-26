namespace Dsp.Extract;

/// <summary>
/// The blocks between the statistics and the planet factories: the player (mecha, inventory,
/// logistics package, navigation), the interstellar routes, the to-do notes and the trash in space.
/// Nothing in them is kept; they are read past, laid out as the game's own readers lay them out,
/// so the factories after them can be reached.
/// </summary>
public sealed partial class SaveProgressReader
{
    /// <summary>The number the game writes at the end of the mecha's block, and checks on load.</summary>
    private const int MechaEndMark = 2119973658;

    /// <summary>
    /// The player, from the planet it stands on up to the factory count, as the game's Player reader
    /// lays it out. Returns what the player carries: the inventory and the logistics package.
    /// </summary>
    private static Dictionary<int, long> ReadPlayer(BinaryReader r, string save, SaveMap map)
    {
        var stream = r.BaseStream;
        var start = stream.Position;
        var carried = new Dictionary<int, long>();
        r.ReadInt32();
        var version = r.ReadInt32();
        r.ReadInt32();
        if (version >= 6)
        {
            r.ReadInt32();
        }
        if (version >= 4)
        {
            r.ReadBoolean();
            r.ReadInt32();
            if (version >= 5)
            {
                r.ReadInt32();
            }
        }
        Skip(r, (3 * 4) + (3 * 8) + (4 * 4));
        r.ReadInt32();
        r.ReadSingle();
        r.ReadBoolean();
        Skip(r, 3 * 8);
        r.ReadInt32();
        r.ReadInt32();
        if (version >= 2)
        {
            r.ReadInt32();
        }
        map.Add(SavePartKind.PlayerPlace, start, stream.Position);
        start = stream.Position;
        SkipMecha(r, save);
        map.Add(SavePartKind.Mecha, start, stream.Position);
        start = stream.Position;
        SkipStorage(r, save, carried);
        map.Add(SavePartKind.Inventory, start, stream.Position);
        if (version >= 3)
        {
            start = stream.Position;
            SkipDeliveryPackage(r, save, carried);
            map.Add(SavePartKind.LogisticsPackage, start, stream.Position);
        }
        if (version >= 1)
        {
            var navigation = r.ReadInt32();
            r.ReadBoolean();
            r.ReadInt32();
            Skip(r, 3 * 8);
            if (navigation >= 1)
            {
                r.ReadInt32();
            }
            if (navigation >= 2)
            {
                r.ReadInt32();
            }
            Skip(r, 3);
            r.ReadInt32();
            if (navigation >= 3)
            {
                r.ReadInt32();
            }
            Skip(r, 4 * 8);
        }
        if (version >= 7)
        {
            r.ReadInt32();
            var kinds = Count(r, save, "plants collected");
            Skip(r, kinds * 8);
            var owners = Count(r, save, "plant owners");
            for (var i = 0; i < owners; i++)
            {
                r.ReadInt64();
                var plants = Count(r, save, "plants of an owner");
                Skip(r, plants * 8);
            }
        }
        if (version >= 4)
        {
            start = stream.Position;
            r.ReadInt64();
            map.Add(SavePartKind.Soil, start, stream.Position);
        }
        else
        {
            r.ReadInt32();
        }
        if (version >= 8)
        {
            SkipItemChecklist(r, save);
        }
        return carried;
    }

    private static void SkipMecha(BinaryReader r, string save)
    {
        var version = r.ReadInt32();
        Skip(r, 5 * 8);
        r.ReadInt32();
        if (version >= 4)
        {
            r.ReadInt32();
        }
        if (version >= 7)
        {
            r.ReadBoolean();
        }
        if (version >= 11)
        {
            r.ReadBoolean();
        }
        SkipStorage(r, save);
        SkipStorage(r, save);
        if (version >= 8)
        {
            r.ReadDouble();
        }
        Skip(r, 10 * 8);
        if (version >= 7)
        {
            r.ReadDouble();
        }
        Skip(r, (2 * 4) + (7 * 4));
        r.ReadInt32();
        var tasks = Count(r, save, "replicator tasks");
        for (var i = 0; i < tasks; i++)
        {
            Skip(r, 5 * 4);
            var items = Count(r, save, "replicator task inputs");
            var products = Count(r, save, "replicator task products");
            Skip(r, ((items + products) * 3 * 4) + 4);
        }
        r.ReadInt32();
        var points = Count(r, save, "mecha research points");
        Skip(r, points * 8);
        if (version >= 7)
        {
            SkipConstructionModule(r, save);
            if (version >= 10)
            {
                Skip(r, 3 * 4 * 4);
            }
            r.ReadInt32();
            if (version >= 8)
            {
                r.ReadInt32();
            }
            r.ReadInt32();
            Skip(r, 2);
            Skip(r, 2 * 4);
            Skip(r, 2 * 8);
            Skip(r, 3 * 4);
            r.ReadInt64();
            if (version >= 10)
            {
                r.ReadBoolean();
                r.ReadInt64();
            }
            Skip(r, 4 * 4);
            if (version >= 9)
            {
                r.ReadInt32();
            }
            Skip(r, 3 * 4);
            r.ReadBoolean();
            if (version >= 9)
            {
                r.ReadInt32();
            }
            r.ReadBoolean();
            Skip(r, 2 * 8);
            r.ReadInt32();
            if (version >= 9)
            {
                r.ReadBoolean();
            }
            r.ReadInt32();
            r.ReadBoolean();
            SkipStorage(r, save);
            SkipStorage(r, save);
            Skip(r, 2 * (1 + (3 * 4)));
            Skip(r, 5 * 8 * 4);
            r.ReadBoolean();
            SkipStorage(r, save);
            SkipCombatModule(r, save);
            SkipCombatModule(r, save);
            var resists = Count(r, save, "shield history samples");
            Skip(r, resists * 8);
        }
        else
        {
            var drones = Count(r, save, "construction drones");
            r.ReadSingle();
            r.ReadInt32();
            Skip(r, drones * 18 * 4);
        }
        if (version < 5)
        {
            if (version >= 1)
            {
                var colors = Count(r, save, "mecha colours");
                Skip(r, colors * 4);
                if (version >= 3)
                {
                    Skip(r, 64 * colors * 4);
                }
            }
            if (version >= 2)
            {
                r.ReadUInt64();
                if (version >= 3)
                {
                    r.ReadUInt64();
                }
                SkipArmor(r, save);
                ExpectMechaEnd(r, save);
            }
            return;
        }
        SkipAppearance(r, save);
        SkipAppearance(r, save);
        if (version >= 6)
        {
            var items = Count(r, save, "armour items");
            Skip(r, items * 8);
        }
        ExpectMechaEnd(r, save);
    }

    private static void ExpectMechaEnd(BinaryReader r, string save)
    {
        if (r.ReadInt32() != MechaEndMark)
        {
            throw new InvalidDataException($"{save}: the mecha's block doesn't end where the game marks its end; the save's layout isn't what this reader expects");
        }
    }

    /// <summary>A storage (inventory, box, mecha slot); with <paramref name="into"/>, its items are added up there by item.</summary>
    private static void SkipStorage(BinaryReader r, string save, Dictionary<int, long>? into = null)
    {
        var version = r.ReadInt32();
        Skip(r, 2 * 4);
        if (version >= 1)
        {
            Skip(r, 4 * 4);
        }
        r.ReadInt32();
        var size = Count(r, save, "storage slots");
        if (version >= 1)
        {
            r.ReadInt32();
        }
        var slot = (version >= 2 ? 5 : 4) * 4;
        if (into is null)
        {
            Skip(r, size * (long)slot);
            return;
        }
        for (var i = 0; i < size; i++)
        {
            var item = r.ReadInt32();
            r.ReadInt32();
            var count = r.ReadInt32();
            Skip(r, slot - 12);
            AddItem(into, item, count);
        }
    }

    private static void AddItem(Dictionary<int, long> into, int item, long count)
    {
        if (item > 0 && count > 0)
        {
            into[item] = into.GetValueOrDefault(item) + count;
        }
    }

    private static void SkipDeliveryPackage(BinaryReader r, string save, Dictionary<int, long> into)
    {
        r.ReadInt32();
        var grids = Count(r, save, "logistics package slots");
        r.ReadInt32();
        for (var i = 0; i < grids; i++)
        {
            var item = r.ReadInt32();
            if (item > 0)
            {
                AddItem(into, item, r.ReadInt32());
                Skip(r, 5 * 4);
            }
        }
        Skip(r, 2);
        Skip(r, 2 * 4);
    }

    /// <summary>The player's item checklist: named pages of items, each with a wanted count, then how they are laid out.</summary>
    private static void SkipItemChecklist(BinaryReader r, string save)
    {
        r.ReadInt32();
        var pages = Count(r, save, "item checklist pages");
        for (var i = 0; i < pages; i++)
        {
            r.ReadInt32();
            if (r.ReadInt32() > 0)
            {
                r.ReadString();
            }
            if (r.ReadInt32() > 0)
            {
                r.ReadString();
            }
            Skip(r, 3 * 4);
            var items = Count(r, save, "items on a checklist page");
            Skip(r, items * 8);
        }
        r.ReadInt32();
    }

    private static void SkipConstructionModule(BinaryReader r, string save)
    {
        var version = r.ReadInt32();
        Skip(r, 3 * 4);
        Skip(r, 3);
        Skip(r, 3 * 4);
        r.ReadInt32();
        r.ReadInt32();
        r.ReadBoolean();
        Skip(r, 2 * 4);
        Skip(r, 3 * 4);
        if (version >= 1)
        {
            var targets = Count(r, save, "rebuild targets");
            if (targets > 0)
            {
                Skip(r, (targets * 8) + 4);
            }
            targets = Count(r, save, "build targets");
            if (targets > 0)
            {
                Skip(r, (targets * 8) + 4);
            }
            targets = Count(r, save, "repair targets");
            if (targets > 0)
            {
                Skip(r, (targets * 12) + 4);
            }
        }
    }

    private static void SkipCombatModule(BinaryReader r, string save)
    {
        var version = r.ReadInt32();
        Skip(r, 3 * 4);
        r.ReadBoolean();
        if (version < 1)
        {
            Skip(r, 2);
        }
        r.ReadBoolean();
        if (version >= 2)
        {
            r.ReadBoolean();
        }
        if (version >= 3)
        {
            r.ReadBoolean();
        }
        Skip(r, 3 * 4);
        r.ReadBoolean();
        var fleets = Count(r, save, "fleets");
        for (var i = 0; i < fleets; i++)
        {
            var fleetVersion = r.ReadInt32();
            Skip(r, 3 * 4);
            r.ReadBoolean();
            if (fleetVersion >= 1)
            {
                r.ReadBoolean();
            }
            var fighters = Count(r, save, "fighters in a fleet");
            Skip(r, fighters * ((4 * 4) + (2 * 2) + 4 + (8 * 4)));
        }
        var poses = Count(r, save, "fleet poses");
        Skip(r, poses * 7 * 4);
    }

    private static void SkipAppearance(BinaryReader r, string save)
    {
        if (r.ReadInt32() >= 1)
        {
            r.ReadString();
            r.ReadString();
            var thumbnail = Count(r, save, "thumbnail bytes", 16 << 20);
            Skip(r, thumbnail);
        }
        var colors = Count(r, save, "mecha colours");
        Skip(r, (colors * 4) + (64 * colors * 4));
        r.ReadUInt64();
        r.ReadUInt64();
        SkipArmor(r, save);
    }

    private static void SkipArmor(BinaryReader r, string save)
    {
        var version = r.ReadInt32();
        var bones = Count(r, save, "armour bones");
        for (var i = 1; i < bones; i++)
        {
            if (r.ReadInt32() != 0)
            {
                SkipBoneArmor(r, save, i);
            }
        }
        if (version < 1)
        {
            return;
        }
        var materials = Count(r, save, "armour materials");
        for (var i = 0; i < materials; i++)
        {
            Skip(r, 2 * 4);
            var colors = Count(r, save, "material colours");
            Skip(r, colors * 4);
        }
    }

    private static void SkipBoneArmor(BinaryReader r, string save, int bone)
    {
        var version = r.ReadByte();
        Skip(r, 5);
        Skip(r, 10 * 4);
        var voxels = Count(r, save, "armour voxels", 16 << 20);
        Skip(r, voxels);
        var filters = r.ReadInt32();
        if (filters is < 0 or > 16)
        {
            throw new InvalidDataException($"{save}: an armour bone lists {filters} filters, more than the game allows");
        }
        for (var i = 0; i < filters; i++)
        {
            var kind = r.ReadInt32();
            r.ReadByte();
            r.ReadByte();
            var size = r.ReadByte();
            switch (kind)
            {
                case 1:
                    Skip(r, (size + 1) * 3 * 4);
                    break;
                case 2:
                    r.ReadByte();
                    r.ReadInt32();
                    break;
                case 3:
                    r.ReadByte();
                    Skip(r, (size + 1) * 3 * 4);
                    break;
                default:
                    throw new InvalidDataException($"{save}: an armour bone has a filter of kind {kind}, which the game doesn't have");
            }
        }
        if (version >= 1)
        {
            Skip(r, 8 * 4);
        }
        if (Math.Abs(r.ReadInt32() - 1048231936 - bone) > 256)
        {
            throw new InvalidDataException($"{save}: armour bone {bone} doesn't end where the game marks its end");
        }
    }

    /// <summary>The interstellar routes, the to-do notes and the trash in space, which come after the factory count.</summary>
    private static void SkipLogisticsAndTrash(BinaryReader r, string save, int dataVersion)
    {
        if (r.ReadInt32() >= 1)
        {
            var routes = Count(r, save, "station routes");
            Skip(r, routes * 8);
            var shipRoutes = Count(r, save, "ship routes");
            for (var i = 0; i < shipRoutes; i++)
            {
                r.ReadInt64();
                r.ReadInt32();
                r.ReadBoolean();
                r.ReadString();
            }
            var bans = Count(r, save, "route bans");
            Skip(r, bans * 8);
        }
        if (dataVersion >= 12 && r.ReadInt32() >= 1)
        {
            r.ReadInt32();
            var cursor = Count(r, save, "to-do notes");
            var recycled = Count(r, save, "recycled to-do notes");
            for (var i = 1; i < cursor; i++)
            {
                var id = r.ReadInt32();
                if (id == 0)
                {
                    continue;
                }
                if (id != i)
                {
                    throw new InvalidDataException($"{save}: to-do note {i} is stored as {id}; the save's layout isn't what this reader expects");
                }
                Skip(r, 4 * 4);
                r.ReadBoolean();
                if (r.ReadInt32() > 0)
                {
                    r.ReadString();
                }
                if (r.ReadInt32() > 0)
                {
                    r.ReadString();
                }
                var colors = r.ReadInt32();
                if (colors > 0)
                {
                    Skip(r, colors * 2);
                }
            }
            Skip(r, recycled * 4);
        }
        if (dataVersion >= 5)
        {
            r.ReadInt32();
            r.ReadInt32();
            r.ReadInt32();
            var cursor = Count(r, save, "trash pieces", 10_000_000);
            var recycled = Count(r, save, "recycled trash pieces", 10_000_000);
            for (var i = 0; i < cursor; i++)
            {
                var version = r.ReadByte();
                Skip(r, 3);
                if (version >= 1)
                {
                    Skip(r, 2);
                }
                Skip(r, (3 * 4) + (4 * 4) + 4);
            }
            for (var i = 0; i < cursor; i++)
            {
                var version = r.ReadInt32();
                if (version >= 1)
                {
                    r.ReadInt32();
                }
                Skip(r, (3 * 4) + 8);
                if (version >= 2)
                {
                    r.ReadInt32();
                }
                Skip(r, (7 * 4) + (3 * 8) + (4 * 4) + (3 * 8) + (3 * 4));
            }
            Skip(r, recycled * 4);
        }
    }

    private static void Skip(BinaryReader r, long bytes)
    {
        if (bytes < 0)
        {
            throw new InvalidDataException($"A block's length came out as {bytes} bytes; the save's layout isn't what this reader expects");
        }
        r.BaseStream.Seek(bytes, SeekOrigin.Current);
    }
}
