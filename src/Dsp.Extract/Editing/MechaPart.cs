namespace Dsp.Extract;

/// <summary>The mecha: the fields research raises, and everything else kept as it is.</summary>
internal sealed class MechaPart : ISaveRecord
{
    public int Version;
    public double CoreEnergyCap;
    private byte[] _coreEnergy = [];
    public double ReactorPower;
    private byte[] _reactor = [];
    private StoragePart _fuel = new();
    private StoragePart _warpers = new();
    private byte[] _costs = [];
    public int CoreLevel;
    public int ThrusterLevel;
    public float MiningSpeed;
    public float ReplicateSpeed;
    public float WalkSpeed;
    public float JumpSpeed;
    public float MaxSailSpeed;
    public float MaxWarpSpeed;
    private float _buildArea;
    private int _forgeVersion;
    private List<ForgeTask> _forge = [];
    private int _labVersion;
    private List<IntPair> _labPoints = [];
    private int _dronesVersion;
    private byte[] _droneSwitches = [];
    public int Drones;
    public int DronesAlive;
    public int DronesIdle;
    private byte[] _droneSettings = [];
    private int[] _rebuildTargets = [];
    private int[] _buildTargets = [];
    private int[] _repairTargets = [];
    private byte[] _searches = [];
    public int HitPointsMax;
    public int HitPointsUpgrade;
    private int _hitPointsRecovery;
    public bool ShieldUnlocked;
    private bool _shieldRecharges;
    private float _shieldRechargeSpeed;
    public float ShieldRadius;
    public long ShieldCapacity;
    private long _shieldEnergyRate;
    public int HitPoints;
    private byte[] _recovery = [];
    public bool ShieldBurstUnlocked;
    private byte[] _ammo = [];
    public long LaserEnergyCapacity;
    private byte[] _bomb = [];
    private StoragePart _ammoStorage = new();
    private StoragePart _bombStorage = new();
    private byte[] _guns = [];
    public float LaserLocalRange;
    public float LaserSpaceRange;
    public int LaserLocalCost;
    public int LaserSpaceCost;
    public int LaserLocalDamage;
    public int LaserSpaceDamage;
    private byte[] _laserIntervals = [];
    private bool _replenishesHangar;
    private StoragePart _fighters = new();
    public CombatModule Ground = new();
    public CombatModule Space = new();
    private byte[] _rest = [];

    public void Layout(SaveFields f)
    {
        f.Int(ref Version);
        if (Version is not (10 or 11))
        {
            throw new InvalidDataException($"The mecha is written in version {Version} of its layout, which can't be edited; load the save in the game and save it again first");
        }
        f.Double(ref CoreEnergyCap);
        f.Raw(ref _coreEnergy, 2 * 8);
        f.Double(ref ReactorPower);
        f.Raw(ref _reactor, 8 + (2 * 4) + (Version >= 11 ? 2 : 1));
        _fuel.Layout(f);
        _warpers.Layout(f);
        f.Raw(ref _costs, 12 * 8);
        f.Int(ref CoreLevel);
        f.Int(ref ThrusterLevel);
        f.Float(ref MiningSpeed);
        f.Float(ref ReplicateSpeed);
        f.Float(ref WalkSpeed);
        f.Float(ref JumpSpeed);
        f.Float(ref MaxSailSpeed);
        f.Float(ref MaxWarpSpeed);
        f.Float(ref _buildArea);
        f.Int(ref _forgeVersion);
        f.Counted(ref _forge);
        f.Int(ref _labVersion);
        f.Counted(ref _labPoints);
        LayoutDrones(f);
        f.Raw(ref _searches, 3 * 4 * 4);
        f.Int(ref HitPointsMax);
        f.Int(ref HitPointsUpgrade);
        f.Int(ref _hitPointsRecovery);
        f.Bool(ref ShieldUnlocked);
        f.Bool(ref _shieldRecharges);
        f.Float(ref _shieldRechargeSpeed);
        f.Float(ref ShieldRadius);
        f.Long(ref ShieldCapacity);
        f.Long(ref _shieldEnergyRate);
        f.Int(ref HitPoints);
        f.Raw(ref _recovery, (2 * 4) + 8);
        f.Bool(ref ShieldBurstUnlocked);
        // The burst's strength, the ammunition loaded, the guns' firing state and the laser's charge.
        f.Raw(ref _ammo, 8 + (8 * 4) + 1 + 4 + 1 + 8);
        f.Long(ref LaserEnergyCapacity);
        f.Raw(ref _bomb, 4 + 1 + 4 + 1);
        _ammoStorage.Layout(f);
        _bombStorage.Layout(f);
        // Both hatred targets, then the bullet, cannon, plasma and missile numbers.
        f.Raw(ref _guns, (2 * (1 + (3 * 4))) + (4 * 8 * 4));
        f.Float(ref LaserLocalRange);
        f.Float(ref LaserSpaceRange);
        f.Int(ref LaserLocalCost);
        f.Int(ref LaserSpaceCost);
        f.Int(ref LaserLocalDamage);
        f.Int(ref LaserSpaceDamage);
        f.Raw(ref _laserIntervals, 2 * 4);
        f.Bool(ref _replenishesHangar);
        _fighters.Layout(f);
        Ground.Layout(f);
        Space.Layout(f);
        f.Rest(ref _rest);
    }

    private void LayoutDrones(SaveFields f)
    {
        f.Int(ref _dronesVersion);
        f.Raw(ref _droneSwitches, (3 * 4) + 3);
        f.Int(ref Drones);
        f.Int(ref DronesAlive);
        f.Int(ref DronesIdle);
        f.Raw(ref _droneSettings, (2 * 4) + 1 + (2 * 4) + (3 * 4));
        if (_dronesVersion < 1)
        {
            return;
        }
        LayoutTargets(f, ref _rebuildTargets, 2);
        LayoutTargets(f, ref _buildTargets, 2);
        LayoutTargets(f, ref _repairTargets, 3);
    }

    /// <summary>A count of targets of some numbers each, then, when there are any, how many are in use.</summary>
    private static void LayoutTargets(SaveFields f, ref int[] targets, int numbers)
    {
        var count = f.Count((targets.Length - 1) / numbers);
        f.Ints(ref targets, count > 0 ? (count * numbers) + 1 : 0);
    }

    private sealed class ForgeTask : ISaveRecord
    {
        private byte[] _head = [];
        private int[] _body = [];
        private int _inputs;
        private int _products;

        public void Layout(SaveFields f)
        {
            f.Raw(ref _head, 5 * 4);
            _inputs = f.Count(_inputs);
            _products = f.Count(_products);
            f.Ints(ref _body, ((_inputs + _products) * 3) + 1);
        }
    }

    /// <summary>One of the mecha's two sets of fleets; research raises how many it may field.</summary>
    internal sealed class CombatModule
    {
        private int _version;
        private byte[] _head = [];
        public int Fleets;
        private bool _space;
        private List<Fleet> _fleets = [];
        private byte[] _poses = [];

        public void Layout(SaveFields f)
        {
            f.Int(ref _version);
            var switches = (_version < 1 ? 4 : 2) + (_version >= 2 ? 1 : 0) + (_version >= 3 ? 1 : 0);
            f.Raw(ref _head, (3 * 4) + switches + (2 * 4));
            f.Int(ref Fleets);
            f.Bool(ref _space);
            f.Counted(ref _fleets);
            f.Raw(ref _poses, f.Count(_poses.Length / 28) * 28L);
        }

        private sealed class Fleet : ISaveRecord
        {
            private const int FighterBytes = (4 * 4) + (2 * 2) + 4 + (8 * 4);

            private int _version;
            private byte[] _head = [];
            private byte[] _fighters = [];

            public void Layout(SaveFields f)
            {
                f.Int(ref _version);
                f.Raw(ref _head, (3 * 4) + (_version >= 1 ? 2 : 1));
                f.Raw(ref _fighters, f.Count(_fighters.Length / FighterBytes) * (long)FighterBytes);
            }
        }
    }
}
