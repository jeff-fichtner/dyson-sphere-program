namespace Dsp.Extract;

/// <summary>
/// One planet's factory as a save holds it: the buildings standing on it (by the item each is
/// built from), the buildings still planned but not built, each production machine's recipe, and
/// the planet's own production statistics (items made and used, power generated and used), and
/// what its storage boxes and tanks (<see cref="Stored"/>), logistics stations and veins hold.
/// </summary>
public sealed record SavedFactory(
    int PlanetId,
    IReadOnlyDictionary<int, int> Buildings,
    IReadOnlyDictionary<int, int> Planned,
    IReadOnlyList<SavedMachine> Machines,
    IReadOnlyDictionary<int, ItemFlow> Production,
    ItemFlow Power,
    IReadOnlyDictionary<int, long> Stored,
    IReadOnlyDictionary<int, long> InStations,
    IReadOnlyList<VeinGroup> Veins);

/// <summary>
/// A production machine on a planet: the item it is built from and the recipe it is set to (0 for
/// none). A lab doing research has no recipe and <see cref="Researching"/> set.
/// </summary>
public sealed record SavedMachine(int EntityId, int BuildingItem, int RecipeId, bool Researching);

/// <summary>
/// The planet factories, laid out as the game's PlanetFactory reader and the readers of each of
/// its systems lay them out. Each factory is read whole, as the next one starts where it ends.
/// </summary>
public sealed partial class SaveProgressReader
{
    /// <summary>Component kinds an entity can name, in the order the game writes them, with the entity version that added each.</summary>
    internal static readonly int[] EntityComponentSince =
    [
        0, 0, 0, 0, 0, 0, 0, // belt, power consumer, inserter, assembler, lab, power node, power generator
        7, 9,                // combat stat, construction stat
        0, 0, 0, 0, 0, 0, 0, 0, // fractionator, storage, tank, splitter, ejector, miner, silo, station
        6,                   // dispenser
        7, 7, 7, 7, 7, 7,    // turret, beacon, field generator, battle base, construction module, combat module
        0, 0,                // accumulator, exchanger
        4, 2, 3, 5, 5, 7, 12, // warning, monitor, speaker, spray coater, piler, extra info, marker
    ];

    private List<SavedFactory> ReadFactories(BinaryReader r, Dsp.Core.Saves.SaveHeader header, List<FactoryFlows> statistics, SaveMap map)
    {
        if (_hashBuckets <= 0)
        {
            throw new InvalidOperationException("The game data has no hash bucket count; extract it again from the installed game");
        }
        var factories = new List<SavedFactory>(statistics.Count);
        foreach (var flows in statistics)
        {
            factories.Add(ReadFactory(r, header.Name, flows, map));
        }
        return factories;
    }

    private SavedFactory ReadFactory(BinaryReader r, string save, FactoryFlows flows, SaveMap map)
    {
        var stream = r.BaseStream;
        var version = r.ReadInt32();
        var planetId = r.ReadInt32();
        if (planetId / 100 is < 1 or > 1024 || planetId % 100 is < 1 or > 99)
        {
            throw new InvalidDataException($"{save}: a factory names planet {planetId}, which isn't a planet's id; the save's layout isn't what this reader expects");
        }
        var where = $"{save}, the factory on planet {planetId}";
        if (version >= 5)
        {
            Skip(r, 3 * 4);
        }
        var terrain = Count(r, where, "terrain bytes", 64 << 20);
        Skip(r, terrain);
        var longs = Count(r, where, "planet runtime values");
        Skip(r, longs * 8);
        var veinRecords = Count(r, where, "planet runtime veins");
        Skip(r, veinRecords * 28);
        if (version >= 3)
        {
            r.ReadBoolean();
        }
        if (version >= 8)
        {
            SkipHashSystem(r, where);
            var hash = stream.Position;
            SkipHashSystem(r, where);
            map.Add(SavePartKind.StaticHash, hash, stream.Position, planetId, _hashBuckets);
        }

        var entities = new Dictionary<int, int>();
        var buildings = new Dictionary<int, int>();
        var planned = new Dictionary<int, int>();
        var start = stream.Position;
        ReadEntitiesAndPlans(r, where, version, entities, buildings, planned);
        map.Add(SavePartKind.Entities, start, stream.Position, planetId, version);

        if (version >= 8)
        {
            SkipPool(r, where, "craft", SkipCraft, anim: true);
            SkipPool(r, where, "enemies", SkipEnemy, anim: true);
        }
        SkipPool(r, where, "plants", SkipVege, anim: false);
        start = stream.Position;
        var veins = ReadVeins(r, where);
        map.Add(SavePartKind.Veins, start, stream.Position, planetId, version);
        if (version >= 8)
        {
            SkipPool(r, where, "ruins", SkipRuin, anim: false);
        }
        SkipCargo(r, where, planetId, map);
        start = stream.Position;
        var stored = ReadStorages(r, where);
        map.Add(SavePartKind.Storages, start, stream.Position, planetId);
        SkipPower(r, where);
        var machines = ReadMachines(r, where, entities, planetId, map);
        if (version >= 8)
        {
            SkipCombat(r, where);
        }
        start = stream.Position;
        var inStations = ReadTransport(r, where);
        map.Add(SavePartKind.Stations, start, stream.Position, planetId);
        if (version < 4)
        {
            Skip(r, 4 * 4);
        }
        if (version >= 1)
        {
            SkipPlatform(r, where);
        }
        if (version >= 6)
        {
            SkipDigital(r, where);
        }
        return new SavedFactory(planetId, buildings, planned, machines, flows.Items, flows.Power, stored, inStations, veins);
    }

    private void SkipHashSystem(BinaryReader r, string where)
    {
        var size = Count(r, where, "hash slots", 64 << 20);
        Skip(r, (size * 8L) + ((_hashBuckets + 1) * 4L) + (_hashBuckets * 8L));
    }

    /// <summary>The entity pool (every building standing) and the prebuild pool (every building planned), with their connections.</summary>
    private static void ReadEntitiesAndPlans(BinaryReader r, string where, int version, Dictionary<int, int> entities, Dictionary<int, int> buildings, Dictionary<int, int> planned)
    {
        Count(r, where, "entity slots", 16 << 20);
        var cursor = Count(r, where, "entities", 16 << 20);
        var recycled = Count(r, where, "recycled entities", 16 << 20);
        if (version >= 4)
        {
            for (var i = 1; i < cursor; i++)
            {
                var (id, proto) = ReadEntity(r, where);
                if (id != 0)
                {
                    entities[i] = proto;
                    buildings[proto] = buildings.GetValueOrDefault(proto) + 1;
                }
                if (version <= 8 && id != 0)
                {
                    Skip(r, 20);
                    r.ReadByte();
                    var iconType = r.ReadByte();
                    r.ReadUInt16();
                    if (iconType >= 128)
                    {
                        r.ReadSingle();
                    }
                    Skip(r, 4 * 4);
                    SkipConnections(r, 16);
                }
            }
            if (version > 8)
            {
                Skip(r, cursor * 20L);
                for (var i = 1; i < cursor; i++)
                {
                    if (!entities.ContainsKey(i))
                    {
                        continue;
                    }
                    r.ReadByte();
                    var iconType = r.ReadByte();
                    r.ReadUInt16();
                    if (iconType >= 128)
                    {
                        r.ReadSingle();
                    }
                    Skip(r, 16);
                }
                for (var i = 1; i < cursor; i++)
                {
                    if (entities.ContainsKey(i))
                    {
                        SkipConnections(r, 16);
                    }
                }
            }
            Skip(r, recycled * 4L);
            Count(r, where, "prebuild slots", 16 << 20);
            var plans = Count(r, where, "planned buildings", 16 << 20);
            var plansRecycled = Count(r, where, "recycled planned buildings", 16 << 20);
            for (var i = 1; i < plans; i++)
            {
                var (id, proto) = ReadPrebuild(r, where);
                if (id == 0)
                {
                    continue;
                }
                planned[proto] = planned.GetValueOrDefault(proto) + 1;
                SkipConnections(r, 16);
            }
            Skip(r, plansRecycled * 4L);
            return;
        }
        for (var i = 1; i < cursor; i++)
        {
            var (id, proto) = ReadEntity(r, where);
            if (id != 0)
            {
                entities[i] = proto;
                buildings[proto] = buildings.GetValueOrDefault(proto) + 1;
            }
        }
        var rest = Math.Max(cursor - 1, 0);
        Skip(r, rest * 20L);
        Skip(r, rest * (version >= 2 ? 20L : 56L));
        Skip(r, ((cursor * 16L) - 16) * 4);
        Skip(r, recycled * 4L);
        Count(r, where, "prebuild slots", 16 << 20);
        var oldPlans = Count(r, where, "planned buildings", 16 << 20);
        var oldPlansRecycled = Count(r, where, "recycled planned buildings", 16 << 20);
        for (var i = 1; i < oldPlans; i++)
        {
            var (id, proto) = ReadPrebuild(r, where);
            if (id != 0)
            {
                planned[proto] = planned.GetValueOrDefault(proto) + 1;
            }
        }
        Skip(r, ((oldPlans * 16L) - 16) * 4);
        Skip(r, oldPlansRecycled * 4L);
    }

    private static void SkipConnections(BinaryReader r, int count)
    {
        for (var j = 0; j < count; j++)
        {
            if (r.ReadByte() != 0)
            {
                r.ReadInt32();
            }
        }
    }

    /// <summary>One entity: its id and the item it is built from, as the game's EntityData reader lays it out.</summary>
    private static (int Id, int Proto) ReadEntity(BinaryReader r, string where)
    {
        var version = r.ReadByte();
        if (version == 0)
        {
            var oldId = r.ReadInt32();
            var oldProto = r.ReadInt16();
            Skip(r, 2 + (7 * 4) + (18 * 4));
            return (oldId, oldProto);
        }
        var id = r.ReadInt32();
        if (id <= 0)
        {
            return (0, 0);
        }
        var proto = r.ReadInt16();
        if (proto <= 0)
        {
            throw new InvalidDataException($"{where}: entity {id} is built from item {proto}; the save's layout isn't what this reader expects");
        }
        Skip(r, 2 + (7 * 4));
        if (version >= 10)
        {
            r.ReadSingle();
        }
        if (version >= 8)
        {
            r.ReadByte();
        }
        if (version >= 7)
        {
            Skip(r, 8);
        }
        var sum = r.ReadInt32();
        if (sum <= 0)
        {
            return (id, proto);
        }
        foreach (var since in EntityComponentSince)
        {
            if (version < since)
            {
                continue;
            }
            if (!ReadComponentId(r, ref sum))
            {
                return (id, proto);
            }
        }
        return (id, proto);
    }

    /// <summary>A component id written in four bytes or one, counted off the entity's sum; the list ends when the sum is used up.</summary>
    private static bool ReadComponentId(BinaryReader r, ref int sum)
    {
        if (r.ReadByte() == 0)
        {
            return true;
        }
        int id = r.ReadByte();
        id |= r.ReadByte() << 8;
        id |= r.ReadByte() << 16;
        sum -= id;
        return sum > 0;
    }

    private static (int Id, int Proto) ReadPrebuild(BinaryReader r, string where)
    {
        var version = r.ReadByte();
        var id = r.ReadInt32();
        if (version >= 1 && id == 0)
        {
            return (0, 0);
        }
        var proto = r.ReadInt16();
        r.ReadInt16();
        if (version >= 4)
        {
            r.ReadInt32();
        }
        Skip(r, 14 * 4);
        if (version >= 6)
        {
            r.ReadSingle();
        }
        if (version >= 4)
        {
            Skip(r, 8);
        }
        if (version >= 3)
        {
            r.ReadBoolean();
        }
        r.ReadInt32();
        if (version >= 5)
        {
            Skip(r, 4 + 4 + 1);
        }
        Skip(r, 2 + 2 + 4 + 4);
        if (version >= 2)
        {
            r.ReadInt32();
        }
        if (version >= 4)
        {
            r.ReadInt32();
            r.ReadBoolean();
        }
        var parameters = r.ReadInt32();
        if (parameters > 0)
        {
            if (parameters > 1 << 20)
            {
                throw new InvalidDataException($"{where}: a planned building has {parameters} parameters; the save's layout isn't what this reader expects");
            }
            Skip(r, parameters * 4L);
        }
        if (version >= 7 && r.ReadInt32() > 0)
        {
            r.ReadString();
        }
        return (id, proto);
    }

    /// <summary>A pool of records the game writes as capacity, cursor, recycled count, the records, the recycled ids, then (for some) each record's animation; returns how many records are in use.</summary>
    private static int SkipPool(BinaryReader r, string where, string what, Action<BinaryReader> record, bool anim)
    {
        Count(r, where, $"{what} slots", 16 << 20);
        var cursor = Count(r, where, what, 16 << 20);
        var recycled = Count(r, where, $"recycled {what}", 16 << 20);
        for (var i = 1; i < cursor; i++)
        {
            record(r);
        }
        Skip(r, recycled * 4L);
        if (anim)
        {
            Skip(r, Math.Max(cursor - 1, 0) * 20L);
        }
        return cursor - recycled - 1;
    }

    private static int ReadFlexibleInt(BinaryReader r)
    {
        var b = r.ReadByte();
        return b switch
        {
            0 or > 4 => b,
            1 => r.ReadByte(),
            2 => r.ReadUInt16(),
            3 => r.ReadByte() | (r.ReadByte() << 8) | (r.ReadByte() << 16),
            _ => r.ReadInt32(),
        };
    }

    private static void SkipCraft(BinaryReader r)
    {
        var version = r.ReadByte();
        if (r.ReadInt32() <= 0)
        {
            return;
        }
        Skip(r, 2 + 2 + 4);
        Skip(r, version >= 1 ? 4 : 2);
        Skip(r, 2 + 1);
        var dynamic = r.ReadBoolean();
        var space = r.ReadBoolean();
        r.ReadByte();
        Skip(r, space ? 3 * 8 : 3 * 4);
        Skip(r, 4 * 4);
        if (dynamic)
        {
            Skip(r, 3 * 4);
        }
        Skip(r, 5 * 4);
        var flexible = 1 + (version >= 2 ? 22 : 0) + (version >= 3 ? 2 : 0);
        for (var i = 0; i < flexible; i++)
        {
            ReadFlexibleInt(r);
        }
    }

    private static void SkipEnemy(BinaryReader r)
    {
        r.ReadByte();
        if (r.ReadInt32() <= 0)
        {
            return;
        }
        Skip(r, 2 + 2 + 4 + 4 + 2 + 2);
        var dynamic = r.ReadBoolean();
        var space = r.ReadBoolean();
        r.ReadBoolean();
        r.ReadByte();
        Skip(r, space ? 3 * 8 : 3 * 4);
        Skip(r, 4 * 4);
        if (dynamic)
        {
            Skip(r, 3 * 4);
        }
        Skip(r, 3 * 4);
        r.ReadUInt16();
        if (!space)
        {
            if (!dynamic)
            {
                Skip(r, 5 * 2);
            }
        }
        else
        {
            Skip(r, (dynamic ? 2 : 6) * 2);
        }
        ReadFlexibleInt(r);
    }

    private static void SkipVege(BinaryReader r)
    {
        var version = r.ReadByte();
        Skip(r, 4 + 2 + 2);
        Skip(r, version >= 1 ? 3 * 4 : 2);
        Skip(r, 10 * 4);
        if (version >= 2)
        {
            r.ReadByte();
        }
    }

    /// <summary>The vein pool, added up by vein group. A vein mined empty is gone: its slot has id 0.</summary>
    internal static IReadOnlyList<VeinGroup> ReadVeins(BinaryReader r, string where)
    {
        var groups = new SortedDictionary<int, VeinGroup>();
        SkipPool(r, where, "veins", x =>
        {
            var version = x.ReadByte();
            var id = x.ReadInt32();
            var type = x.ReadInt16();
            x.ReadInt16();
            var group = x.ReadInt16();
            var amount = x.ReadInt32();
            Skip(x, 4 + (3 * 4) + ((version >= 1 ? 7 : 5) * 4));
            if (id != 0)
            {
                var sum = groups.GetValueOrDefault(group) ?? new VeinGroup(type, 0, 0);
                groups[group] = sum with { Count = sum.Count + 1, Amount = sum.Amount + amount };
            }
        }, anim: true);
        return [.. groups.Values];
    }

    private static void SkipRuin(BinaryReader r)
    {
        var version = r.ReadByte();
        if (r.ReadInt32() <= 0)
        {
            return;
        }
        Skip(r, 2 + 4 + (7 * 4));
        if (version >= 1)
        {
            r.ReadInt32();
        }
    }

    /// <summary>The cargo on belts, then the belts, splitters, belt paths, monitors, spray coaters and pilers.</summary>
    private static void SkipCargo(BinaryReader r, string where, int planetId, SaveMap map)
    {
        var version = r.ReadInt32();
        var capacity = Count(r, where, "cargo slots", 64 << 20);
        var cursor = Count(r, where, "cargo", 64 << 20);
        r.ReadInt32();
        r.ReadInt32();
        if (version == 0)
        {
            Skip(r, cursor * 8L * 4);
        }
        else
        {
            Skip(r, cursor * (version >= 2 ? 4L : 2L));
        }
        Skip(r, capacity * 4L);

        var traffic = r.ReadInt32();
        var belts = Count(r, where, "belts", 16 << 20);
        r.ReadInt32();
        var beltsRecycled = Count(r, where, "recycled belts", 16 << 20);
        var splitters = Count(r, where, "splitters", 16 << 20);
        r.ReadInt32();
        var splittersRecycled = Count(r, where, "recycled splitters", 16 << 20);
        var paths = Count(r, where, "belt paths", 16 << 20);
        r.ReadInt32();
        var pathsRecycled = Count(r, where, "recycled belt paths", 16 << 20);
        if (traffic >= 4)
        {
            Skip(r, Math.Max(belts - 1, 0) * 44L);
        }
        else
        {
            for (var i = 1; i < belts; i++)
            {
                if (r.ReadByte() >= 1)
                {
                    if (ReadFlexibleInt(r) != 0)
                    {
                        ReadFlexibleInt(r);
                        r.ReadByte();
                        for (var k = 0; k < 8; k++)
                        {
                            ReadFlexibleInt(r);
                        }
                    }
                }
                else
                {
                    Skip(r, 1 + 2 + (11 * 4));
                }
            }
        }
        Skip(r, beltsRecycled * 4L);
        var start = r.BaseStream.Position;
        for (var i = 1; i < splitters; i++)
        {
            var v = r.ReadInt32();
            Skip(r, 14 * 4);
            Skip(r, 2);
            r.ReadInt32();
            if (v >= 1)
            {
                Skip(r, 1 + 2);
            }
            if (v >= 2)
            {
                Skip(r, 2 * 4);
            }
        }
        map.Add(SavePartKind.Splitters, start, r.BaseStream.Position, planetId, splitters);
        Skip(r, splittersRecycled * 4L);
        for (var i = 1; i < paths; i++)
        {
            var id = r.ReadInt32();
            if (id == 0)
            {
                continue;
            }
            if (id != i)
            {
                throw new InvalidDataException($"{where}: belt path {i} is stored as {id}; the save's layout isn't what this reader expects");
            }
            Skip(r, 3 * 4);
            var bufferLength = Count(r, where, "belt path cells", 64 << 20);
            r.ReadInt32();
            var chunks = Count(r, where, "belt path chunks", 64 << 20);
            r.ReadInt32();
            r.ReadBoolean();
            Skip(r, 2 * 4);
            var pathBelts = Count(r, where, "belts on a path", 16 << 20);
            var inputs = Count(r, where, "inputs to a path", 16 << 20);
            Skip(r, bufferLength);
            Skip(r, chunks * 12L);
            Skip(r, bufferLength * 28L);
            Skip(r, (pathBelts + inputs) * 4L);
        }
        Skip(r, pathsRecycled * 4L);
        if (traffic >= 1)
        {
            var monitors = Count(r, where, "monitors", 16 << 20);
            r.ReadInt32();
            var monitorsRecycled = Count(r, where, "recycled monitors", 16 << 20);
            for (var i = 1; i < monitors; i++)
            {
                var v = r.ReadInt32();
                Skip(r, 5 * 4);
                r.ReadSByte();
                Skip(r, v >= 1 ? 4 : 2);
                var period = r.ReadUInt16();
                r.ReadUInt16();
                for (var k = 0; k < 3; k++)
                {
                    ReadFlexibleInt(r);
                }
                if (v >= 1)
                {
                    r.ReadByte();
                }
                Skip(r, period);
                for (var k = 0; k < period; k++)
                {
                    ReadFlexibleInt(r);
                }
                ReadFlexibleInt(r);
                Skip(r, 3);
                r.ReadInt32();
                r.ReadByte();
                ReadFlexibleInt(r);
                ReadFlexibleInt(r);
                if (v >= 2)
                {
                    Skip(r, 1 + 4);
                }
                if (v >= 3)
                {
                    r.ReadInt32();
                }
            }
            Skip(r, monitorsRecycled * 4L);
        }
        if (traffic >= 2)
        {
            var coaters = Count(r, where, "spray coaters", 16 << 20);
            r.ReadInt32();
            var coatersRecycled = Count(r, where, "recycled spray coaters", 16 << 20);
            for (var i = 1; i < coaters; i++)
            {
                var v = r.ReadInt32();
                Skip(r, 3 * 4);
                for (var k = 0; k < 6; k++)
                {
                    ReadFlexibleInt(r);
                }
                if (v >= 1)
                {
                    ReadFlexibleInt(r);
                }
                ReadFlexibleInt(r);
                if (v >= 2)
                {
                    r.ReadBoolean();
                }
                ReadFlexibleInt(r);
            }
            Skip(r, coatersRecycled * 4L);
        }
        if (traffic >= 3)
        {
            var pilers = Count(r, where, "pilers", 16 << 20);
            r.ReadInt32();
            var pilersRecycled = Count(r, where, "recycled pilers", 16 << 20);
            for (var i = 1; i < pilers; i++)
            {
                var v = r.ReadInt32();
                Skip(r, 3 * 4);
                r.ReadByte();
                ReadFlexibleInt(r);
                ReadFlexibleInt(r);
                Skip(r, 2 + 1 + 1);
                if (v >= 1)
                {
                    Skip(r, 2 + 1 + 1);
                }
                r.ReadByte();
                r.ReadInt32();
            }
            Skip(r, pilersRecycled * 4L);
        }
    }

    /// <summary>Storage boxes (each with its own slots) and fluid tanks; returns what they hold, by item.</summary>
    private static Dictionary<int, long> ReadStorages(BinaryReader r, string where)
    {
        var stored = new Dictionary<int, long>();
        r.ReadInt32();
        var storages = Count(r, where, "storages", 16 << 20);
        r.ReadInt32();
        var recycled = Count(r, where, "recycled storages", 16 << 20);
        for (var i = 1; i < storages; i++)
        {
            var id = r.ReadInt32();
            if (id == 0)
            {
                continue;
            }
            if (id != i)
            {
                throw new InvalidDataException($"{where}: storage {i} is stored as {id}; the save's layout isn't what this reader expects");
            }
            r.ReadInt32();
            SkipStorage(r, where, stored);
        }
        Skip(r, recycled * 4L);
        Count(r, where, "tank slots", 16 << 20);
        var tanks = Count(r, where, "tanks", 16 << 20);
        var tanksRecycled = Count(r, where, "recycled tanks", 16 << 20);
        for (var i = 1; i < tanks; i++)
        {
            var v = r.ReadInt32();
            Skip(r, 8 * 4);
            Skip(r, 4);
            r.ReadInt32();
            var fluid = r.ReadInt32();
            if (v >= 1)
            {
                r.ReadInt32();
            }
            AddItem(stored, r.ReadInt32(), fluid);
            Skip(r, 3);
        }
        Skip(r, tanksRecycled * 4L);
        return stored;
    }

    /// <summary>Generators, power nodes, consumers, accumulators, exchangers and the power networks.</summary>
    private static void SkipPower(BinaryReader r, string where)
    {
        r.ReadInt32();
        Count(r, where, "generator slots", 16 << 20);
        var generators = Count(r, where, "generators", 16 << 20);
        var generatorsRecycled = Count(r, where, "recycled generators", 16 << 20);
        for (var i = 1; i < generators; i++)
        {
            var v = r.ReadInt32();
            Skip(r, 2 * 4);
            if (v >= 1)
            {
                r.ReadByte();
            }
            r.ReadInt32();
            if (v >= 6)
            {
                r.ReadInt32();
            }
            Skip(r, 3);
            if (v >= 3)
            {
                r.ReadBoolean();
            }
            Skip(r, 2 * 8);
            r.ReadInt16();
            if (v >= 8)
            {
                r.ReadInt16();
            }
            r.ReadInt64();
            Skip(r, 3 * 2);
            if (v >= 2)
            {
                r.ReadInt16();
                r.ReadBoolean();
                if (v >= 7)
                {
                    r.ReadBoolean();
                }
                r.ReadByte();
            }
            if (v >= 8)
            {
                r.ReadByte();
            }
            r.ReadInt64();
            r.ReadInt32();
            if (v >= 8)
            {
                Skip(r, 4 + 2 + 2);
            }
            r.ReadInt32();
            if (v >= 2)
            {
                r.ReadInt32();
            }
            r.ReadInt32();
            r.ReadSingle();
            r.ReadInt64();
            Skip(r, 2 * 4);
            if (v >= 3)
            {
                r.ReadSingle();
            }
            if (v >= 5)
            {
                r.ReadSingle();
            }
            Skip(r, 3 * 4);
            if (v >= 4)
            {
                r.ReadBoolean();
            }
        }
        Skip(r, generatorsRecycled * 4L);
        Count(r, where, "power node slots", 16 << 20);
        var nodes = Count(r, where, "power nodes", 16 << 20);
        var nodesRecycled = Count(r, where, "recycled power nodes", 16 << 20);
        Skip(r, Math.Max(nodes - 1, 0) * ((4 * 4) + 1 + (3 * 4) + (5 * 4L)));
        Skip(r, nodesRecycled * 4L);
        Count(r, where, "consumer slots", 16 << 20);
        var consumers = Count(r, where, "power consumers", 16 << 20);
        var consumersRecycled = Count(r, where, "recycled power consumers", 16 << 20);
        for (var i = 1; i < consumers; i++)
        {
            var v = r.ReadInt32();
            Skip(r, (3 * 4) + (3 * 4));
            if (v >= 1)
            {
                r.ReadSingle();
            }
            Skip(r, 4 * 8);
        }
        Skip(r, consumersRecycled * 4L);
        Count(r, where, "accumulator slots", 16 << 20);
        var accumulators = Count(r, where, "accumulators", 16 << 20);
        var accumulatorsRecycled = Count(r, where, "recycled accumulators", 16 << 20);
        for (var i = 1; i < accumulators; i++)
        {
            var v = r.ReadInt32();
            Skip(r, 2 * 4);
            if (v >= 1)
            {
                r.ReadByte();
            }
            r.ReadInt32();
            Skip(r, 4 * 8);
        }
        Skip(r, accumulatorsRecycled * 4L);
        Count(r, where, "exchanger slots", 16 << 20);
        var exchangers = Count(r, where, "exchangers", 16 << 20);
        var exchangersRecycled = Count(r, where, "recycled exchangers", 16 << 20);
        for (var i = 1; i < exchangers; i++)
        {
            var v = r.ReadInt32();
            Skip(r, 2 * 4);
            if (v >= 2)
            {
                r.ReadByte();
            }
            r.ReadInt32();
            Skip(r, 2 * 2);
            if (v >= 3)
            {
                Skip(r, 2 * 2);
            }
            Skip(r, (2 * 4) + (3 * 8));
            if (v >= 4)
            {
                r.ReadByte();
            }
            Skip(r, 2 * 4);
            if (v >= 1)
            {
                Skip(r, (4 * 4) + 4 + (4 * 4));
            }
        }
        Skip(r, exchangersRecycled * 4L);
        Count(r, where, "power network slots", 16 << 20);
        var networks = Count(r, where, "power networks", 16 << 20);
        var networksRecycled = Count(r, where, "recycled power networks", 16 << 20);
        for (var i = 0; i < networks; i++)
        {
            if (r.ReadInt32() != 1)
            {
                continue;
            }
            var v = r.ReadInt32();
            r.ReadInt32();
            if (v >= 1)
            {
                Skip(r, 2 * 8);
            }
            var networkNodes = Count(r, where, "nodes in a power network", 16 << 20);
            var lists = 0L;
            for (var k = 0; k < 4; k++)
            {
                lists += Count(r, where, "members of a power network", 16 << 20);
            }
            for (var k = 0; k < networkNodes; k++)
            {
                Skip(r, (2 * 4) + (5 * 4) + (3 * 4));
                var conns = Count(r, where, "power node connections", 16 << 20);
                var lines = Count(r, where, "power node lines", 16 << 20);
                var nodeConsumers = Count(r, where, "power node consumers", 16 << 20);
                Skip(r, (conns + lines + (long)nodeConsumers) * 4);
            }
            Skip(r, lists * 4);
        }
        Skip(r, networksRecycled * 4L);
    }

    /// <summary>Miners, sorters, assemblers (every recipe machine), fractionators, ejectors, silos and labs; the machines' recipes are kept.</summary>
    private static List<SavedMachine> ReadMachines(BinaryReader r, string where, Dictionary<int, int> entities, int planetId, SaveMap map)
    {
        var stream = r.BaseStream;
        var machines = new List<SavedMachine>();
        var version = r.ReadInt32();
        Count(r, where, "miner slots", 16 << 20);
        var miners = Count(r, where, "miners", 16 << 20);
        var minersRecycled = Count(r, where, "recycled miners", 16 << 20);
        for (var i = 1; i < miners; i++)
        {
            var v = r.ReadInt32();
            Skip(r, 5 * 4);
            if (v >= 1)
            {
                r.ReadSingle();
            }
            Skip(r, 4 * 4);
            var veins = r.ReadInt32();
            if (veins > 0)
            {
                Skip(r, veins * 4L);
            }
            Skip(r, 4 * 4);
            Skip(r, v >= 2 ? 8 : 4);
        }
        Skip(r, minersRecycled * 4L);

        var start = stream.Position;
        Count(r, where, "sorter slots", 16 << 20);
        var sorters = Count(r, where, "sorters", 16 << 20);
        var sortersRecycled = Count(r, where, "recycled sorters", 16 << 20);
        for (var i = 1; i < sorters; i++)
        {
            var v = r.ReadInt32();
            var compact = v >= 1;
            Skip(r, 3 * 4);
            if (compact)
            {
                r.ReadByte();
                if (v < 4)
                {
                    r.ReadByte();
                }
            }
            else
            {
                Skip(r, 2 * 4);
            }
            Skip(r, 5 * 4);
            Skip(r, 2);
            if (v >= 3)
            {
                Skip(r, 3 + 1);
            }
            Skip(r, 2 * 2);
            if (compact)
            {
                Skip(r, 2 + 2 + 1);
                if (v < 3)
                {
                    r.ReadByte();
                }
            }
            else
            {
                Skip(r, 4 * 4);
            }
            if (v < 4)
            {
                Skip(r, 7 * 4);
                Skip(r, compact ? 2 : 4);
            }
            if (v >= 2)
            {
                Skip(r, 2 * 2);
            }
            if (version >= 1)
            {
                Skip(r, 1 + (7 * 4) + 2);
            }
        }
        Skip(r, sortersRecycled * 4L);
        map.Add(SavePartKind.Sorters, start, stream.Position, planetId, version);

        start = stream.Position;
        Count(r, where, "assembler slots", 16 << 20);
        var assemblers = Count(r, where, "assemblers", 16 << 20);
        var assemblersRecycled = Count(r, where, "recycled assemblers", 16 << 20);
        for (var i = 1; i < assemblers; i++)
        {
            var (entity, recipe) = ReadAssembler(r, where);
            if (entity > 0 && entities.TryGetValue(entity, out var proto))
            {
                machines.Add(new SavedMachine(entity, proto, recipe, false));
            }
        }
        Skip(r, assemblersRecycled * 4L);
        map.Add(SavePartKind.Assemblers, start, stream.Position, planetId);

        Count(r, where, "fractionator slots", 16 << 20);
        var fractionators = Count(r, where, "fractionators", 16 << 20);
        var fractionatorsRecycled = Count(r, where, "recycled fractionators", 16 << 20);
        for (var i = 1; i < fractionators; i++)
        {
            var v = r.ReadInt32();
            Skip(r, 6 * 4);
            Skip(r, 4);
            Skip(r, 4 * 4);
            if (v >= 2)
            {
                Skip(r, 2 * 4);
            }
            Skip(r, 2 * 4);
            if (v >= 2)
            {
                Skip(r, 2 * 4);
            }
            r.ReadInt32();
            Skip(r, 2);
            if (v >= 4)
            {
                r.ReadBoolean();
            }
            Skip(r, 3 * 4);
            if (v >= 1)
            {
                Skip(r, 2 * 4);
            }
            r.ReadUInt32();
        }
        Skip(r, fractionatorsRecycled * 4L);

        Count(r, where, "ejector slots", 16 << 20);
        var ejectors = Count(r, where, "ejectors", 16 << 20);
        var ejectorsRecycled = Count(r, where, "recycled ejectors", 16 << 20);
        for (var i = 1; i < ejectors; i++)
        {
            var v = r.ReadInt32();
            Skip(r, 6 * 4);
            r.ReadBoolean();
            Skip(r, 4 * 4);
            if (v >= 1)
            {
                r.ReadInt32();
            }
            r.ReadInt32();
            if (v >= 4)
            {
                Skip(r, 2 * 4);
            }
            Skip(r, 2 * 4);
            if (v >= 2)
            {
                r.ReadBoolean();
            }
            if (v >= 3)
            {
                r.ReadBoolean();
            }
            if (v >= 4)
            {
                r.ReadBoolean();
            }
            Skip(r, 11 * 4);
        }
        Skip(r, ejectorsRecycled * 4L);

        Count(r, where, "silo slots", 16 << 20);
        var silos = Count(r, where, "silos", 16 << 20);
        var silosRecycled = Count(r, where, "recycled silos", 16 << 20);
        for (var i = 1; i < silos; i++)
        {
            var v = r.ReadInt32();
            Skip(r, 6 * 4);
            r.ReadBoolean();
            Skip(r, 4 * 4);
            if (v >= 1)
            {
                r.ReadInt32();
            }
            r.ReadInt32();
            r.ReadBoolean();
            if (v >= 2)
            {
                r.ReadBoolean();
            }
            if (v >= 3)
            {
                r.ReadBoolean();
            }
            Skip(r, 7 * 4);
        }
        Skip(r, silosRecycled * 4L);

        start = stream.Position;
        Count(r, where, "lab slots", 16 << 20);
        var labs = Count(r, where, "labs", 16 << 20);
        var labsRecycled = Count(r, where, "recycled labs", 16 << 20);
        for (var i = 1; i < labs; i++)
        {
            var (entity, recipe, researching) = ReadLab(r, where);
            if (entity > 0 && entities.TryGetValue(entity, out var proto))
            {
                machines.Add(new SavedMachine(entity, proto, recipe, researching));
            }
        }
        Skip(r, labsRecycled * 4L);
        map.Add(SavePartKind.Labs, start, stream.Position, planetId);
        return machines;
    }

    private static (int Entity, int Recipe) ReadAssembler(BinaryReader r, string where)
    {
        var v = r.ReadInt32();
        var compact = v >= 1;
        r.ReadInt32();
        var entity = r.ReadInt32();
        r.ReadInt32();
        r.ReadBoolean();
        if (v < 6)
        {
            r.ReadBoolean();
        }
        Skip(r, 2 * 4);
        if (v >= 2)
        {
            Skip(r, 4 * 4);
            if (v < 6)
            {
                r.ReadBoolean();
            }
            if (v >= 3)
            {
                r.ReadBoolean();
            }
            if (v >= 4)
            {
                r.ReadBoolean();
            }
        }
        if (v >= 5)
        {
            Skip(r, 2 * 4);
        }
        int recipe = compact ? r.ReadInt16() : r.ReadInt32();
        if (recipe <= 0)
        {
            return (entity, 0);
        }
        if (compact)
        {
            r.ReadByte();
            if (v < 6)
            {
                r.ReadInt32();
                if (v >= 2)
                {
                    r.ReadInt32();
                }
                SkipByteCounted(r, 2);
                SkipByteCounted(r, 2);
            }
            else
            {
                SkipByteCounted(r, 2);
            }
            SkipByteCounted(r, 4);
            if (v >= 2)
            {
                SkipByteCounted(r, 4);
            }
            SkipByteCounted(r, 2);
            SkipByteCounted(r, 2);
            if (v < 6)
            {
                SkipByteCounted(r, 2);
            }
            SkipByteCounted(r, 4);
            return (entity, recipe);
        }
        Skip(r, 2 * 4);
        for (var k = 0; k < 7; k++)
        {
            var n = Count(r, where, "assembler slots of a recipe");
            Skip(r, n * 4L);
        }
        return (entity, recipe);
    }

    private static void SkipByteCounted(BinaryReader r, int size)
    {
        var n = r.ReadByte();
        Skip(r, n * size);
    }

    private static (int Entity, int Recipe, bool Researching) ReadLab(BinaryReader r, string where)
    {
        var v = r.ReadInt32();
        r.ReadInt32();
        var entity = r.ReadInt32();
        Skip(r, 2 * 4);
        r.ReadBoolean();
        if (v < 5)
        {
            r.ReadBoolean();
        }
        Skip(r, 2 * 4);
        if (v >= 1)
        {
            Skip(r, 4 * 4);
            if (v < 5)
            {
                r.ReadBoolean();
            }
            if (v >= 2)
            {
                r.ReadBoolean();
                if (v >= 3)
                {
                    r.ReadBoolean();
                }
                Skip(r, 2 * 4);
            }
        }
        var research = r.ReadBoolean();
        var recipe = r.ReadInt32();
        r.ReadInt32();
        void Ints()
        {
            var n = Count(r, where, "lab slots of a recipe");
            Skip(r, n * 4L);
        }
        if (!research && recipe > 0)
        {
            if (v < 5)
            {
                r.ReadInt32();
                if (v >= 1)
                {
                    r.ReadInt32();
                }
            }
            if (v >= 4)
            {
                Skip(r, 2 * 4);
            }
            Ints();
            if (v < 5)
            {
                Ints();
            }
            Ints();
            if (v >= 1)
            {
                Ints();
            }
            Ints();
            Ints();
            if (v < 5)
            {
                Ints();
            }
            Ints();
        }
        if (research)
        {
            if (v < 5)
            {
                Ints();
            }
            Ints();
            Ints();
            if (v >= 1)
            {
                Ints();
            }
        }
        return (entity, research ? 0 : recipe, research);
    }
}
