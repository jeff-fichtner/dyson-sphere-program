namespace Dsp.Extract;

/// <summary>A planet's storage boxes and fluid tanks.</summary>
internal sealed class StoragesPart : ISaveRecord
{
    private int _version;

    /// <summary>The boxes from id 1 on: the one with id n is at index n - 1, null when the id is free.</summary>
    public List<StoragePart?> Boxes = [];
    private int _capacity;
    private int[] _freeIds = [];
    public TanksPart Tanks = new();

    public void Layout(SaveFields f)
    {
        f.Int(ref _version);
        var cursor = f.Count(Boxes.Count + 1);
        f.Int(ref _capacity);
        var free = f.Count(_freeIds.Length);
        Pools.Sparse(f, Boxes, cursor, (box, _) =>
        {
            // The box's size, which its own record holds again.
            var size = box.Slots.Count;
            f.Int(ref size);
            box.Layout(f);
        });
        f.Ints(ref _freeIds, free);
        Tanks.Layout(f);
    }
}

internal sealed class TanksPart : PoolPart<TankRecord>
{
    protected override void LayoutRecord(SaveFields f, TankRecord record)
    {
        record.Layout(f);
    }
}

internal sealed class TankRecord
{
    private int _version;
    public int Id;
    public int Entity;
    private byte[] _links = [];
    public int Capacity;
    public int Count;
    public int Points;
    public int Fluid;
    private byte[] _switches = [];

    public void Layout(SaveFields f)
    {
        f.Int(ref _version);
        f.Int(ref Id);
        f.Int(ref Entity);
        f.Raw(ref _links, (6 * 4) + 4);
        f.Int(ref Capacity);
        f.Int(ref Count);
        if (_version >= 1)
        {
            f.Int(ref Points);
        }
        f.Int(ref Fluid);
        f.Raw(ref _switches, 3);
    }
}

/// <summary>A planet's logistics stations and orbital collectors, then its distributors, kept as they are.</summary>
internal sealed class StationsPart : ISaveRecord
{
    private int _version;

    /// <summary>The stations from id 1 on: the one with id n is at index n - 1, null when the id is free.</summary>
    public List<StationRecord?> Stations = [];
    private int _capacity;
    private int[] _freeIds = [];
    private byte[] _distributors = [];

    public void Layout(SaveFields f)
    {
        f.Int(ref _version);
        var cursor = f.Count(Stations.Count + 1);
        f.Int(ref _capacity);
        var free = f.Count(_freeIds.Length);
        Pools.Sparse(f, Stations, cursor, (station, _) => station.Layout(f));
        f.Ints(ref _freeIds, free);
        f.Rest(ref _distributors);
    }
}

internal sealed class StationRecord
{
    private int _version;
    public int Id;

    /// <summary>Its number among the galaxy's interstellar stations; 0 for one that serves its planet alone.</summary>
    public int GalaxyId;
    public int Entity;
    private byte[] _place = [];
    public bool Interstellar;
    private byte[] _energy = [];
    public int Warpers;
    public int WarpersMax;
    public int DronesIdle;
    private int _dronesWorking;
    private int _droneSlots;
    private List<VersionedBytes> _drones = [];
    private byte[] _droneOrders = [];
    public int ShipsIdle;
    private int _shipsWorking;
    private byte[] _shipIndices = [];
    private int _shipSlots;
    private List<VersionedBytes> _ships = [];
    private byte[] _shipOrders = [];
    public List<StationSlot> Slots = [];
    private byte[] _locks = [];
    public List<StationPort> Ports = [];
    private int _localProcess;
    private int[] _remoteProcesses = [];
    private int _nextShip;
    public bool Collector;
    public bool Miner;
    private int[] _collectionIds = [];
    private int[] _collectionPerTick = [];
    private int[] _collected = [];
    private int _collectSpeed;
    private byte _dispatchCount;
    private byte[] _dispatch = [];
    private byte[] _settings = [];

    public void Layout(SaveFields f)
    {
        f.Int(ref _version);
        if (_version < 6)
        {
            throw new InvalidDataException($"A station is written in version {_version} of its layout, which can't be edited; load the save in the game and save it again first");
        }
        f.Int(ref Id);
        f.Int(ref GalaxyId);
        f.Int(ref Entity);
        // Its planet, power consumer, miner and generation, then where its drones and ships dock.
        f.Raw(ref _place, (4 * 4) + (10 * 4));
        f.Bool(ref Interstellar);
        f.Raw(ref _energy, 3 * 8);
        f.Int(ref Warpers);
        f.Int(ref WarpersMax);
        f.Int(ref DronesIdle);
        _dronesWorking = f.Count(_dronesWorking);
        f.Int(ref _droneSlots);
        f.Records(ref _drones, _dronesWorking, drone => drone.Layout(f, version => (12 * 4) + (version >= 1 ? 4 : 0) + 4));
        f.Raw(ref _droneOrders, _dronesWorking * 7L * 4);
        f.Int(ref ShipsIdle);
        _shipsWorking = f.Count(_shipsWorking);
        f.Raw(ref _shipIndices, 2 * 8);
        f.Int(ref _shipSlots);
        f.Records(ref _ships, _shipsWorking, ship => ship.Layout(f, version => ((3 + 5 + 4 + 4 + 4 + 2 + 1 + 2) * 4) + (6 * 8) + (version >= 1 ? 4 : 0) + (3 * 4)));
        f.Raw(ref _shipOrders, _shipsWorking * 7L * 4);
        f.Counted(ref Slots);
        if (_version >= 7)
        {
            f.Raw(ref _locks, f.Count(_locks.Length / 6) * 6L);
        }
        f.Counted(ref Ports);
        f.Int(ref _localProcess);
        if (_version >= 7)
        {
            f.CountedInts(ref _remoteProcesses);
        }
        else
        {
            f.Ints(ref _remoteProcesses, 1);
        }
        f.Int(ref _nextShip);
        f.Bool(ref Collector);
        f.Bool(ref Miner);
        f.CountedInts(ref _collectionIds);
        f.CountedInts(ref _collectionPerTick);
        f.CountedInts(ref _collected);
        f.Int(ref _collectSpeed);
        if (_version >= 8)
        {
            f.Byte(ref _dispatchCount);
            f.Raw(ref _dispatch, _dispatchCount + 2);
        }
        f.Raw(ref _settings, (2 * 8) + 1 + 8 + 1 + (3 * 4) + 2 + (_version >= 7 ? 8 + 4 : 0));
    }
}

/// <summary>One of a station's item slots.</summary>
internal sealed class StationSlot : ISaveRecord
{
    /// <summary>The limit is written with the slot's keep mode on top, in hundreds of millions.</summary>
    private const int KeepModeUnit = 100_000_000;

    private int _version;
    public int Item;
    public int Count;
    public int Points;
    public int LocalOrder;
    public int RemoteOrder;
    private int _limit;
    private float _keepRatio;
    public int Local;
    public int Remote;

    public int Limit
    {
        get => _limit % KeepModeUnit;
        set => _limit = (_limit / KeepModeUnit * KeepModeUnit) + value;
    }

    public void Layout(SaveFields f)
    {
        f.Int(ref _version);
        f.Int(ref Item);
        f.Int(ref Count);
        if (_version >= 1)
        {
            f.Int(ref Points);
        }
        f.Int(ref LocalOrder);
        f.Int(ref RemoteOrder);
        f.Int(ref _limit);
        if (_version >= 2)
        {
            f.Float(ref _keepRatio);
        }
        f.Int(ref Local);
        f.Int(ref Remote);
    }

    /// <summary>Empties the slot of its item and everything set for it.</summary>
    public void Clear()
    {
        Item = 0;
        Count = 0;
        Points = 0;
        LocalOrder = 0;
        RemoteOrder = 0;
        _limit = 0;
        _keepRatio = 0;
        Local = 0;
        Remote = 0;
    }
}

/// <summary>A belt port of a station: which way it goes and which item slot it serves (1 for the first; 0 for none).</summary>
internal sealed class StationPort : ISaveRecord
{
    public int Direction;
    public int Belt;
    public int Slot;
    private int _counter;

    public void Layout(SaveFields f)
    {
        f.Int(ref Direction);
        f.Int(ref Belt);
        f.Int(ref Slot);
        f.Int(ref _counter);
    }

    public void LetNothingOut()
    {
        Slot = 0;
        _counter = 0;
    }
}

/// <summary>A record no edit looks into, whose length depends on the version it starts with.</summary>
internal sealed class VersionedBytes
{
    private int _version;
    private byte[] _bytes = [];

    public void Layout(SaveFields f, Func<int, int> length)
    {
        f.Int(ref _version);
        f.Raw(ref _bytes, length(_version));
    }
}

internal static class Pools
{
    /// <summary>Records from id 1 up to the cursor, each after its own id, with id 0 alone for a free one.</summary>
    public static void Sparse<T>(SaveFields f, List<T?> pool, int cursor, Action<T, int> layout) where T : class, new()
    {
        for (var i = 1; i < cursor; i++)
        {
            if (pool.Count < i)
            {
                pool.Add(new T());
            }
            var id = pool[i - 1] is null ? 0 : i;
            f.Int(ref id);
            if (id == 0)
            {
                pool[i - 1] = null;
                continue;
            }
            layout(pool[i - 1]!, i);
        }
    }
}
