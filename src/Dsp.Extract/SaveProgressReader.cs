using System.Reflection;
using System.Text;
using Dsp.Core.Saves;

namespace Dsp.Extract;

/// <summary>
/// A save read as far as its production statistics: its research (unlocked recipes, each research's
/// state, what is being researched), the upgrades research has raised, every scanned planet's veins
/// as the scan found them, and what all its factories made and used. <see cref="Power"/> holds
/// energy in joules over the same windows as the items: generated as made, consumed as used. Read
/// with factories, it also holds every planet's factory (<see cref="Built"/>) and what the player
/// carries (<see cref="Carried"/>: the inventory and the logistics package).
/// </summary>
public sealed record SaveProgress(
    SaveHeader Header,
    long GameTick,
    int HistoryVersion,
    IReadOnlySet<int> RecipesUnlocked,
    IReadOnlyDictionary<int, ResearchState> Research,
    int CurrentResearch,
    IReadOnlyList<int> ResearchQueue,
    SaveUpgrades Upgrades,
    IReadOnlyDictionary<int, IReadOnlyList<VeinGroup>> ScannedPlanets,
    IReadOnlyDictionary<int, ItemFlow> Production,
    int Factories,
    ItemFlow Power,
    IReadOnlyList<SavedFactory>? Built = null,
    IReadOnlyDictionary<int, long>? Carried = null)
{
    /// <summary>
    /// What each planet's veins hold now, by planet id. A scan keeps the amounts of the moment it was
    /// made, and only a factory's mining changes them, so a planet with a factory is counted from its
    /// factory when the save was read with factories.
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyList<VeinGroup>> VeinsNow()
    {
        var planets = ScannedPlanets.ToDictionary(p => p.Key, p => p.Value);
        foreach (var factory in Built ?? [])
        {
            planets[factory.PlanetId] = factory.Veins;
        }
        return planets;
    }
}

/// <summary>
/// One item's production statistics over all factories, as the game keeps them: how many were made
/// and used in each window (the last 10 seconds, minute, 10 minutes, hour, 10 hours and 100 hours)
/// and in all.
/// </summary>
public sealed record ItemFlow(long[] Made, long[] Used)
{
    /// <summary>The windows' lengths in minutes, in the order the game keeps them; the seventh total is all time.</summary>
    public static readonly double[] WindowMinutes = [1.0 / 6, 1, 10, 60, 600, 6000];
}

/// <summary>Numbers research has raised, as the save holds them.</summary>
public sealed record SaveUpgrades(
    int UniverseObserveLevel,
    float MiningCostRate,
    float MiningSpeedScale,
    int LabLevel,
    int TechSpeed,
    int LogisticDroneCarries,
    int LogisticShipCarries,
    bool WarpDrive,
    int StationPilerLevel,
    long UniverseMatrixPointsUploaded,
    bool MissionAccomplished);

/// <summary>A group of veins: the vein type, how many veins, and what they hold.</summary>
public sealed record VeinGroup(int Type, int Count, long Amount);

/// <summary>
/// Reads a save as far as its research history, past the achievements and preferences that come
/// before it. Achievement data and preferences are read by the installed game's own code, loaded
/// from its assembly; the history's opening list (the unlocked recipes) is read here.
/// </summary>
public sealed partial class SaveProgressReader
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, SaveProgressReader> Loaded = new(StringComparer.OrdinalIgnoreCase);

    private readonly Assembly _game;
    private readonly Type _prefs;
    private readonly IReadOnlyDictionary<int, string> _achievementData;
    private readonly int _hashBuckets;

    private SaveProgressReader(string managed, IReadOnlyDictionary<int, string> achievementData, int hashBuckets)
    {
        _hashBuckets = hashBuckets;
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            var path = Path.Combine(managed, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        _game = Assembly.LoadFrom(Path.Combine(managed, "Assembly-CSharp.dll"));
        _prefs = _game.GetType("GamePrefsData") ?? throw new InvalidOperationException("The game's code has no GamePrefsData");
        _achievementData = achievementData;
        GiveTheGameAnEmptyItemTable();
    }

    /// <summary>
    /// The game's preferences reader checks the items in the control panel's filter against its item
    /// table, which outside the game it would load through the engine and fail. An empty table, made
    /// without running the engine's constructors and marked alive, lets that check pass; the filter's
    /// contents are not used here.
    /// </summary>
    private void GiveTheGameAnEmptyItemTable()
    {
        var tableType = _game.GetType("ItemProtoSet") ?? throw new InvalidOperationException("The game's code has no ItemProtoSet");
        var protoType = _game.GetType("ItemProto") ?? throw new InvalidOperationException("The game's code has no ItemProto");
        var table = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(tableType);
        Field(tableType, "dataArray").SetValue(table, Array.CreateInstance(protoType, 0));
        Field(tableType, "dataIndices").SetValue(table, new Dictionary<int, int>());
        Field(tableType, "m_CachedPtr").SetValue(table, (IntPtr)1);
        var items = _game.GetType("LDB")?.GetField("_items", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The game's code has no LDB._items");
        items.SetValue(null, table);
    }

    private static FieldInfo Field(Type type, string name)
    {
        for (var t = type; t is not null; t = t.BaseType)
        {
            if (t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is { } field)
            {
                return field;
            }
        }
        throw new InvalidOperationException($"The game's {type.Name} has no field {name}");
    }

    /// <summary>
    /// The reader for an installed game, with that game's own tables: the game class that holds each
    /// achievement's saved data, and the size of its planet hash tables.
    /// </summary>
    public static SaveProgressReader For(string install, Dsp.Core.Game.GameData data)
    {
        var managed = Path.Combine(install, "DSPGAME_Data", "Managed");
        lock (Gate)
        {
            if (!Loaded.TryGetValue(managed, out var reader))
            {
                reader = new SaveProgressReader(managed, data.AchievementData, data.HashBuckets);
                Loaded[managed] = reader;
            }
            return reader;
        }
    }

    /// <summary>
    /// Reads a save as far as its production statistics, and with <paramref name="withFactories"/>
    /// on through every planet's factory (slower: a large save's factories are most of the file).
    /// </summary>
    public SaveProgress Read(string path, bool withFactories = false)
    {
        return Read(path, withFactories, new SaveMap());
    }

    /// <summary>
    /// Reads a complete save through its factories and says where in the file each part that can be
    /// edited lies.
    /// </summary>
    internal (SaveProgress Progress, SaveMap Map) ReadWithMap(string path)
    {
        var map = new SaveMap();
        return (Read(path, withFactories: true, map), map);
    }

    private SaveProgress Read(string path, bool withFactories, SaveMap map)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var r = new BinaryReader(stream, Encoding.UTF8);
        var header = SaveHeaderReader.Read(r, path, out _, withScreenshot: false);
        if (header.Galaxy is null)
        {
            throw new InvalidDataException($"{header.Name} is too old to hold its research where this reader looks (header version {header.HeaderVersion})");
        }
        var gameTick = r.ReadInt64();
        var dataVersion = header.Galaxy.DataVersion;
        lock (Gate)
        {
            if (dataVersion >= 7)
            {
                SkipAchievements(r, header.Name);
            }
            if (dataVersion >= 1)
            {
                var prefs = Activator.CreateInstance(_prefs)!;
                try
                {
                    _prefs.GetMethod("Import", [typeof(BinaryReader)])!.Invoke(prefs, [r]);
                }
                catch (TargetInvocationException ex) when (ex.InnerException is not null)
                {
                    throw new InvalidDataException($"{header.Name}: the game's own code couldn't read its preferences ({ex.InnerException.GetType().Name}: {ex.InnerException.Message})", ex.InnerException);
                }
            }
        }
        var historyStart = stream.Position;
        var historyVersion = r.ReadInt32();
        var count = r.ReadInt32();
        if (count is < 0 or > 10000)
        {
            throw new InvalidDataException($"{header.Name}: its research history lists {count} recipes, which isn't plausible; the save's layout isn't what this reader expects");
        }
        var recipes = new HashSet<int>();
        for (var i = 0; i < count; i++)
        {
            recipes.Add(r.ReadInt32());
        }
        var (research, current, queue) = ReadResearch(r, historyVersion, header.Name);
        var upgrades = ReadUpgrades(r, historyVersion, header.Galaxy.DataPatch, research, recipes);
        map.Add(SavePartKind.History, historyStart, stream.Position);
        // Saves before data version 13 don't keep scanned planets; the game scans them again on load.
        var planets = dataVersion >= 13 ? ReadScannedPlanets(r, header.Name) : [];
        if (dataVersion >= 2)
        {
            r.ReadBoolean();
            r.ReadBoolean();
        }
        var perFactory = ReadProduction(r, header.Name, out var statisticsVersion);
        var factories = perFactory.Count;
        var (production, power) = AddUp(perFactory);
        IReadOnlyList<SavedFactory>? built = null;
        Dictionary<int, long>? carried = null;
        if (withFactories)
        {
            if (!header.Complete)
            {
                throw new InvalidDataException($"{header.Name} is incomplete: the game didn't finish writing it (its recorded size isn't the file's size), so its factories can't be read");
            }
            SkipStatisticsTail(r, header.Name, statisticsVersion);
            carried = ReadPlayer(r, header.Name, map);
            var factoryCount = r.ReadInt32();
            if (factoryCount != factories)
            {
                throw new InvalidDataException($"{header.Name}: it holds {factoryCount} factories after the player but statistics for {factories}; the save's layout isn't what this reader expects");
            }
            SkipLogisticsAndTrash(r, header.Name, dataVersion);
            built = ReadFactories(r, header, perFactory, map);
            // The Dyson sphere block follows, with one entry per star: the check that every factory was read whole.
            var spheres = r.ReadInt32();
            if (spheres != header.Galaxy.StarCount)
            {
                throw new InvalidDataException($"{header.Name}: after its factories it lists {spheres} Dyson spheres for {header.Galaxy.StarCount} stars; the factories weren't read as the game wrote them");
            }
        }
        return new SaveProgress(header, gameTick, historyVersion, recipes, research, current, queue, upgrades, planets, production, factories, power, built, carried);
    }

    /// <summary>
    /// The statistics block's production statistics, laid out as the game's FactoryProductionStat,
    /// ProductStat and PowerStat write them: one set per planet factory, in the factories' order, with
    /// each item made and used and the power generated and used.
    /// </summary>
    private static List<FactoryFlows> ReadProduction(BinaryReader r, string save, out int statisticsVersion)
    {
        statisticsVersion = r.ReadInt32();
        SkipInts(r, save, "research hash samples");
        r.ReadInt32();
        var factories = Count(r, save, "factory statistics");
        var result = new List<FactoryFlows>(factories);
        for (var f = 0; f < factories; f++)
        {
            var version = r.ReadInt32();
            r.ReadInt32();
            var items = new Dictionary<int, ItemFlow>();
            var products = Count(r, save, "products in a factory's statistics");
            for (var i = 1; i < products; i++)
            {
                var productVersion = r.ReadInt32();
                SkipInts(r, save, "production samples");
                SkipInts(r, save, "production cursors");
                var totalCount = Count(r, save, "production totals");
                var totals = new long[totalCount];
                for (var k = 0; k < totalCount; k++)
                {
                    totals[k] = productVersion >= 1 ? Math.Abs(r.ReadInt64()) : r.ReadInt32();
                }
                var itemId = r.ReadInt32();
                if (!items.TryGetValue(itemId, out var flow))
                {
                    flow = new ItemFlow(new long[7], new long[7]);
                    items[itemId] = flow;
                }
                for (var level = 0; level < 7 && level + 7 < totals.Length; level++)
                {
                    flow.Made[level] += totals[level];
                    flow.Used[level] += totals[level + 7];
                }
            }
            var power = new ItemFlow(new long[7], new long[7]);
            var pools = Count(r, save, "power statistics");
            for (var j = 0; j < pools; j++)
            {
                r.ReadInt32();
                var samples = Count(r, save, "power samples");
                Skip(r, samples * 8L);
                SkipInts(r, save, "power cursors");
                var totalCount = Count(r, save, "power totals");
                for (var k = 0; k < totalCount; k++)
                {
                    var value = Math.Abs(r.ReadInt64());
                    if (k < 7 && j == 0)
                    {
                        power.Made[k] += value;
                    }
                    else if (k < 7 && j == 1)
                    {
                        power.Used[k] += value;
                    }
                }
            }
            SkipInts(r, save, "product indices");
            if (version >= 1)
            {
                r.ReadInt64();
            }
            result.Add(new FactoryFlows(items, power));
        }
        return result;
    }

    /// <summary>One factory's statistics: each item made and used, and power generated and used.</summary>
    private sealed record FactoryFlows(Dictionary<int, ItemFlow> Items, ItemFlow Power);

    /// <summary>Statistics added up over factories, window by window.</summary>
    private static (Dictionary<int, ItemFlow> Items, ItemFlow Power) AddUp(IEnumerable<FactoryFlows> factories)
    {
        var items = new Dictionary<int, ItemFlow>();
        var power = new ItemFlow(new long[7], new long[7]);
        foreach (var factory in factories)
        {
            foreach (var (id, flow) in factory.Items)
            {
                if (!items.TryGetValue(id, out var sum))
                {
                    sum = new ItemFlow(new long[7], new long[7]);
                    items[id] = sum;
                }
                Add(sum, flow);
            }
            Add(power, factory.Power);
        }
        return (items, power);
    }

    private static void Add(ItemFlow sum, ItemFlow flow)
    {
        for (var level = 0; level < 7; level++)
        {
            sum.Made[level] += flow.Made[level];
            sum.Used[level] += flow.Used[level];
        }
    }

    /// <summary>
    /// The history after the research queue. Old saves get the recipes the game unlocks for them on
    /// load, from research they had done.
    /// </summary>
    private static SaveUpgrades ReadUpgrades(BinaryReader r, int version, int patch, Dictionary<int, ResearchState> research, HashSet<int> recipes)
    {
        bool Done(int tech)
        {
            return research.TryGetValue(tech, out var s) && s.Unlocked;
        }

        var observe = r.ReadInt32();
        if (version >= 4)
        {
            r.ReadInt32();
        }
        if (version >= 19)
        {
            r.ReadInt32();
        }
        r.ReadSingle();
        r.ReadSingle();
        r.ReadBoolean();
        r.ReadInt32();
        if (version >= 14)
        {
            r.ReadInt32();
            r.ReadInt32();
            r.ReadBoolean();
        }
        else if (Done(1607))
        {
            recipes.Add(160);
        }
        if (version >= 15)
        {
            r.ReadBoolean();
        }
        if (version >= 11)
        {
            r.ReadSingle();
            r.ReadInt32();
            r.ReadInt32();
        }
        if (version >= 20)
        {
            r.ReadBoolean();
        }
        r.ReadSingle();
        r.ReadSingle();
        var droneCarries = r.ReadInt32();
        r.ReadSingle();
        r.ReadSingle();
        r.ReadSingle();
        var warpDrive = r.ReadBoolean();
        var shipCarries = r.ReadInt32();
        if (version >= 10)
        {
            r.ReadSingle();
            r.ReadSingle();
            r.ReadInt32();
            r.ReadSingle();
        }
        var miningCost = r.ReadSingle();
        var miningSpeed = r.ReadSingle();
        r.ReadInt32();
        var labLevel = r.ReadInt32();
        var techSpeed = r.ReadInt32();
        r.ReadSingle();
        if (version >= 16)
        {
            r.ReadInt32();
        }
        var universePoints = r.ReadInt64();
        var accomplished = r.ReadBoolean();
        if (patch < 3 && Done(1602))
        {
            recipes.Add(117);
        }
        if (patch < 16 && Done(1811))
        {
            recipes.Add(157);
        }
        var piler = 1;
        if (version >= 7)
        {
            piler = r.ReadInt32();
            r.ReadInt32();
            r.ReadInt32();
        }
        if (version >= 11)
        {
            for (var i = 0; i < 4; i++)
            {
                r.ReadSingle();
            }
            r.ReadInt64();
            if (version >= 12)
            {
                r.ReadSingle();
            }
            if (version >= 13)
            {
                r.ReadSingle();
            }
            r.ReadInt32();
            r.ReadInt32();
            for (var i = 0; i < 11; i++)
            {
                r.ReadSingle();
            }
            r.ReadInt64();
            r.ReadInt32();
            for (var i = 0; i < 9; i++)
            {
                r.ReadSingle();
            }
        }
        if (version >= 8)
        {
            for (var list = 0; list < 2; list++)
            {
                var pairs = Count(r, "the save", "lifetime totals");
                for (var i = 0; i < pairs; i++)
                {
                    r.ReadInt32();
                    r.ReadInt32();
                }
            }
            if (version >= 11)
            {
                r.ReadBoolean();
            }
        }
        if (version >= 9)
        {
            r.ReadBoolean();
        }
        if (version >= 21)
        {
            var doodads = Count(r, "the save", "changed doodads");
            for (var i = 0; i < doodads; i++)
            {
                // Its id, then its record: a version, what it was made into and when it can be changed again.
                Skip(r, (3 * 4) + 8);
            }
        }
        return new SaveUpgrades(observe, miningCost, miningSpeed, labLevel, techSpeed, droneCarries, shipCarries, warpDrive, piler, universePoints, accomplished);
    }

    /// <summary>The galaxy's runtime block: each scanned planet's vein groups, then each planet's vegetation flag.</summary>
    private static Dictionary<int, IReadOnlyList<VeinGroup>> ReadScannedPlanets(BinaryReader r, string save)
    {
        var version = r.ReadInt32();
        var planets = new Dictionary<int, IReadOnlyList<VeinGroup>>();
        for (var guard = 0; ; guard++)
        {
            var astroId = r.ReadInt32();
            if (astroId < 0)
            {
                break;
            }
            if (guard > 25600)
            {
                throw new InvalidDataException($"{save}: its galaxy block lists more scanned planets than a galaxy holds");
            }
            r.ReadInt32();
            for (var i = 0; i < 13; i++)
            {
                r.ReadSingle();
            }
            var groupCount = Count(r, save, "vein groups");
            var groups = new List<VeinGroup>();
            for (var i = 1; i < groupCount; i++)
            {
                r.ReadInt32();
                var type = r.ReadInt32();
                Skip(r, 3 * 4);
                var count = r.ReadInt32();
                var amount = r.ReadInt64();
                groups.Add(new VeinGroup(type, count, amount));
            }
            planets[astroId] = groups;
        }
        if (version >= 1)
        {
            for (var guard = 0; ; guard++)
            {
                var astroId = r.ReadInt32();
                if (astroId < 0)
                {
                    break;
                }
                if (guard > 25600)
                {
                    throw new InvalidDataException($"{save}: its galaxy block lists more planets than a galaxy holds");
                }
                var flag = r.ReadInt32();
                if (flag is not (0 or 1))
                {
                    throw new InvalidDataException($"{save}: planet {astroId} has vegetation flag {flag}; the save's layout isn't what this reader expects");
                }
            }
        }
        return planets;
    }

    /// <summary>The rest of the history up to the research queue, as the game's own history reader lays it out.</summary>
    private static (Dictionary<int, ResearchState> Research, int Current, List<int> Queue) ReadResearch(BinaryReader r, int version, string save)
    {
        if (version >= 11)
        {
            SkipInts(r, save, "dropped items unlocked");
        }
        if (version >= 2)
        {
            SkipInts(r, save, "tutorials unlocked");
        }
        SkipInts(r, save, "features unlocked");
        if (version >= 5)
        {
            var values = Count(r, save, "feature values");
            for (var i = 0; i < values; i++)
            {
                r.ReadInt32();
                r.ReadInt32();
            }
        }
        if (version >= 6)
        {
            r.ReadInt32();
            var journals = Count(r, save, "journal entries");
            for (var i = 0; i < journals; i++)
            {
                r.ReadInt32();
                r.ReadInt32();
                var parameters = Count(r, save, "journal parameters");
                for (var j = 0; j < parameters; j++)
                {
                    r.ReadInt64();
                }
            }
        }
        var research = new Dictionary<int, ResearchState>();
        var techs = Count(r, save, "research states");
        for (var i = 0; i < techs; i++)
        {
            var id = r.ReadInt32();
            var state = new ResearchState(r.ReadBoolean(), r.ReadInt32(), r.ReadInt32(), r.ReadInt64(), r.ReadInt64());
            if (version >= 17)
            {
                r.ReadInt64();
            }
            research[id] = state;
        }
        r.ReadBoolean();
        var current = r.ReadInt32();
        var queue = new List<int>();
        if (version >= 1)
        {
            var queued = Count(r, save, "queued research");
            for (var i = 0; i < queued; i++)
            {
                var id = r.ReadInt32();
                if (id > 0)
                {
                    queue.Add(id);
                }
            }
        }
        return (research, current, queue);
    }

    private static void SkipInts(BinaryReader r, string save, string what)
    {
        var count = Count(r, save, what);
        for (var i = 0; i < count; i++)
        {
            r.ReadInt32();
        }
    }

    /// <summary>A list's length, refused when it can't be one, so a misread stops here by name.</summary>
    private static int Count(BinaryReader r, string save, string what, int max = 100000)
    {
        var count = r.ReadInt32();
        if (count < 0 || count > max)
        {
            throw new InvalidDataException($"{save}: it lists {count} {what}, which isn't plausible; the save's layout isn't what this reader expects");
        }
        return count;
    }

    private void SkipAchievements(BinaryReader r, string save)
    {
        r.ReadInt32();
        var count = r.ReadInt32();
        for (var i = 0; i < count; i++)
        {
            var id = r.ReadInt32();
            if (!_achievementData.TryGetValue(id, out var className))
            {
                throw new InvalidDataException($"{save}: achievement {id} has saved data of a kind the game's tables don't name");
            }
            var type = _game.GetType(className) ?? throw new InvalidDataException($"{save}: the game's code has no {className}");
            var data = Activator.CreateInstance(type)!;
            type.GetMethod("Import", [typeof(BinaryReader)])!.Invoke(data, [r]);
        }
    }
}
