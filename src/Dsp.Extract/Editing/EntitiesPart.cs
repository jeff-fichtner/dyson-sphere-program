namespace Dsp.Extract;

/// <summary>A planet's buildings standing (entities) and planned (plans), with every connection between them.</summary>
internal sealed class EntitiesPart : ISaveRecord
{
    /// <summary>The factory layout every readable save uses for this block.</summary>
    private const int FactoryVersion = 9;

    /// <summary>How many connections each building has room for.</summary>
    public const int Slots = 16;

    /// <summary>The connection to the building this one stands on.</summary>
    public const int BelowSlot = 14;

    /// <summary>The connection to the building standing on this one.</summary>
    public const int AboveSlot = 15;

    public int Capacity;

    /// <summary>By id; index 0 is unused, as in the game, and an id no longer in use has <see cref="Entity.Id"/> 0.</summary>
    public List<Entity> Entities = [];
    private byte[] _animations = [];
    public int[] FreeIds = [];
    public int PlanCapacity;

    /// <summary>By id, as <see cref="Entities"/> are.</summary>
    public List<Plan> Plans = [];
    public int[] FreePlanIds = [];

    public void Layout(SaveFields f)
    {
        if (f.Detail < FactoryVersion)
        {
            throw new InvalidDataException($"A factory is written in version {f.Detail} of its layout, which can't be edited; load the save in the game and save it again first");
        }
        f.Int(ref Capacity);
        var cursor = f.Count(Entities.Count);
        var free = f.Count(FreeIds.Length);
        LayoutPool(ref Entities, cursor, entity => entity.Layout(f));
        f.Raw(ref _animations, cursor * 20L);
        foreach (var entity in Entities)
        {
            if (entity.Id != 0)
            {
                entity.Sign.Layout(f);
            }
        }
        foreach (var entity in Entities)
        {
            if (entity.Id != 0)
            {
                LayoutConnections(f, entity.Connections);
            }
        }
        f.Ints(ref FreeIds, free);
        f.Int(ref PlanCapacity);
        var planCursor = f.Count(Plans.Count);
        var freePlans = f.Count(FreePlanIds.Length);
        LayoutPool(ref Plans, planCursor, plan =>
        {
            plan.Layout(f);
            if (plan.Id != 0)
            {
                LayoutConnections(f, plan.Connections);
            }
        });
        f.Ints(ref FreePlanIds, freePlans);
    }

    /// <summary>Records from id 1 up to the cursor, with an unused one at index 0.</summary>
    private static void LayoutPool<T>(ref List<T> pool, int cursor, Action<T> layout) where T : new()
    {
        while (pool.Count < cursor)
        {
            pool.Add(new T());
        }
        for (var i = 1; i < cursor; i++)
        {
            layout(pool[i]);
        }
    }

    private static void LayoutConnections(SaveFields f, int[] connections)
    {
        for (var i = 0; i < Slots; i++)
        {
            var used = connections[i] != 0;
            f.Bool(ref used);
            if (used)
            {
                f.Int(ref connections[i]);
            }
        }
    }

    public Entity? EntityAt(int id)
    {
        return id > 0 && id < Entities.Count && Entities[id].Id == id ? Entities[id] : null;
    }

    public Plan? PlanAt(int id)
    {
        return id > 0 && id < Plans.Count && Plans[id].Id == id ? Plans[id] : null;
    }
}

/// <summary>The components an entity can have, in the order the save lists their ids.</summary>
internal enum EntityComponent
{
    Belt = 0,
    PowerConsumer = 1,
    Sorter = 2,
    Assembler = 3,
    Lab = 4,
    Fractionator = 9,
    Storage = 10,
    Tank = 11,
    Splitter = 12,
    Station = 16,
    Distributor = 17,
}

/// <summary>A building standing on a planet.</summary>
internal sealed class Entity
{
    private byte _version;
    public int Id;
    public short Item;
    public short Model;
    public Vector3f Position;
    public Rotation Rotation;
    private float _tilt;

    /// <summary>Flags, of which the highest says that the ground under the building is levelled.</summary>
    public byte State;
    public uint PlaceBits;
    public int HashAddress;
    private readonly int[] _components = new int[SaveProgressReader.EntityComponentSince.Length];
    public EntitySign Sign = new();
    public int[] Connections = new int[EntitiesPart.Slots];

    /// <summary>The id of one of its components in that component's own list; 0 when it has none.</summary>
    public int Component(EntityComponent component)
    {
        return _components[(int)component];
    }

    public void Layout(SaveFields f)
    {
        f.Byte(ref _version);
        if (_version < 10)
        {
            throw new InvalidDataException($"A building is written in version {_version} of its layout, which can't be edited; load the save in the game and save it again first");
        }
        f.Int(ref Id);
        if (Id <= 0)
        {
            return;
        }
        f.Short(ref Item);
        f.Short(ref Model);
        f.Vector(ref Position);
        f.Rotation(ref Rotation);
        f.Float(ref _tilt);
        f.Byte(ref State);
        f.UInt(ref PlaceBits);
        f.Int(ref HashAddress);
        var left = _components.Sum();
        f.Int(ref left);
        for (var i = 0; i < _components.Length && left > 0; i++)
        {
            if (_version < SaveProgressReader.EntityComponentSince[i])
            {
                continue;
            }
            var used = _components[i] > 0;
            f.Bool(ref used);
            if (!used)
            {
                continue;
            }
            var (low, middle, high) = ((byte)_components[i], (byte)(_components[i] >> 8), (byte)(_components[i] >> 16));
            f.Byte(ref low);
            f.Byte(ref middle);
            f.Byte(ref high);
            _components[i] = low | (middle << 8) | (high << 16);
            left -= _components[i];
        }
    }
}

/// <summary>The sign over a building: a warning, and the icon of what it makes, filters or researches.</summary>
internal sealed class EntitySign
{
    public const byte NoIcon = 0;
    public const byte ItemIcon = 1;
    public const byte RecipeIcon = 2;
    public const byte ResearchIcon = 3;

    /// <summary>Set on the icon's kind when a number is written after it.</summary>
    private const byte HasNumber = 128;

    private byte _warning;
    private byte _iconKind;
    public ushort Icon;
    private float _number;
    private byte[] _place = [];

    public float Number => _number;

    public byte IconKind
    {
        get => (byte)(_iconKind & ~HasNumber);
        set => _iconKind = (byte)((_iconKind & HasNumber) | value);
    }

    public void Layout(SaveFields f)
    {
        f.Byte(ref _warning);
        f.Byte(ref _iconKind);
        f.UShort(ref Icon);
        if (_iconKind >= HasNumber)
        {
            f.Float(ref _number);
        }
        f.Raw(ref _place, 4 * 4);
    }

    /// <summary>Shows an icon, or none for id 0, as the game does when a building's setting changes.</summary>
    public void Show(byte kind, int id)
    {
        Icon = checked((ushort)id);
        IconKind = id == 0 ? NoIcon : kind;
    }
}

/// <summary>A building planned and not built yet: construction drones build it once its item is there.</summary>
internal sealed class Plan
{
    /// <summary>The layout of the plans the installed game writes.</summary>
    public const byte CurrentVersion = 7;

    public byte Version = CurrentVersion;
    public int Id;
    public short Item;
    public short Model;
    private int _ruin;
    public Vector3f Position;
    public Rotation Rotation;
    public Vector3f Position2;
    public Rotation Rotation2;
    public float Tilt;
    public uint PlaceBits;
    public int HashAddress;
    private bool _destroyed;

    /// <summary>How many of its item are still to be put in: 0 once the player or a drone's base has paid for it.</summary>
    public int ItemsMissing;
    private int _drone;
    private float _droneValue;
    public bool DroneLaunched;
    public short PickOffset;
    public short InsertOffset;
    public int Recipe;
    public int Filter;
    public int Warning;
    public int ExtraInfo;
    private bool _warned;
    public int[] Parameters = [];
    public string Content = "";
    public int[] Connections = new int[EntitiesPart.Slots];

    public void Layout(SaveFields f)
    {
        f.Byte(ref Version);
        if (Version is < 5 or > CurrentVersion)
        {
            throw new InvalidDataException($"A planned building is written in version {Version} of its layout, which can't be edited; load the save in the game and save it again first");
        }
        f.Int(ref Id);
        if (Id == 0)
        {
            return;
        }
        f.Short(ref Item);
        f.Short(ref Model);
        f.Int(ref _ruin);
        f.Vector(ref Position);
        f.Rotation(ref Rotation);
        f.Vector(ref Position2);
        f.Rotation(ref Rotation2);
        if (Version >= 6)
        {
            f.Float(ref Tilt);
        }
        f.UInt(ref PlaceBits);
        f.Int(ref HashAddress);
        f.Bool(ref _destroyed);
        f.Int(ref ItemsMissing);
        f.Int(ref _drone);
        f.Float(ref _droneValue);
        f.Bool(ref DroneLaunched);
        f.Short(ref PickOffset);
        f.Short(ref InsertOffset);
        f.Int(ref Recipe);
        f.Int(ref Filter);
        f.Int(ref Warning);
        f.Int(ref ExtraInfo);
        f.Bool(ref _warned);
        f.CountedInts(ref Parameters);
        if (Version >= 7)
        {
            var length = Content.Length;
            f.Int(ref length);
            if (length > 0)
            {
                f.Text(ref Content);
            }
        }
    }

    /// <summary>Whether it replaces something destroyed (a ruin, or a building the Dark Fog took down).</summary>
    public bool Rebuilds => _destroyed || _ruin != 0;
}
