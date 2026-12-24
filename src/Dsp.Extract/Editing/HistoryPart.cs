namespace Dsp.Extract;

/// <summary>The save's research history: recipes known, each research's state, the queue, and the numbers research has raised.</summary>
internal sealed class HistoryPart : ISaveRecord
{
    public int Version;
    public int[] Recipes = [];
    public int[] DroppedItems = [];
    public int[] Tutorials = [];
    public int[] Features = [];
    public List<IntPair> FeatureValues = [];
    public int JournalVersion;
    public List<JournalEntry> Journal = [];
    public List<ResearchRecord> Research = [];
    public bool ManageLabItems;
    public int CurrentResearch;
    public int[] Queue = [];

    /// <summary>The numbers research has raised, by the name the game's history gives each, in the save's order.</summary>
    public readonly Upgrades Upgrades = new();

    public byte[] CombatSettings = [];
    public List<IntPair> MetadataMade = [];
    public List<IntPair> MetadataUsed = [];
    public bool UsedMetadata;
    public bool Sandbox;
    public List<DoodadRecord> Doodads = [];

    public void Layout(SaveFields f)
    {
        f.Int(ref Version);
        f.CountedInts(ref Recipes);
        if (Version >= 11)
        {
            f.CountedInts(ref DroppedItems);
        }
        if (Version >= 2)
        {
            f.CountedInts(ref Tutorials);
        }
        f.CountedInts(ref Features);
        if (Version >= 5)
        {
            f.Counted(ref FeatureValues);
        }
        if (Version >= 6)
        {
            f.Int(ref JournalVersion);
            f.Counted(ref Journal);
        }
        var research = f.Count(Research.Count);
        f.Records(ref Research, research, record => record.Layout(f, withTick: Version >= 17));
        f.Bool(ref ManageLabItems);
        f.Int(ref CurrentResearch);
        if (Version >= 1)
        {
            f.CountedInts(ref Queue);
        }
        Upgrades.Layout(f, Version);
        if (Version >= 11)
        {
            f.Raw(ref CombatSettings, 4 + (9 * 4));
        }
        if (Version >= 8)
        {
            f.Counted(ref MetadataMade);
            f.Counted(ref MetadataUsed);
        }
        if (Version >= 11)
        {
            f.Bool(ref UsedMetadata);
        }
        if (Version >= 9)
        {
            f.Bool(ref Sandbox);
        }
        if (Version >= 21)
        {
            f.Counted(ref Doodads);
        }
    }
}

internal sealed class IntPair : ISaveRecord
{
    public int Key;
    public int Value;

    public void Layout(SaveFields f)
    {
        f.Int(ref Key);
        f.Int(ref Value);
    }
}

internal sealed class JournalEntry : ISaveRecord
{
    public int Version;
    public int Pattern;
    public byte[] Parameters = [];

    public void Layout(SaveFields f)
    {
        f.Int(ref Version);
        f.Int(ref Pattern);
        f.Raw(ref Parameters, f.Count(Parameters.Length / 8) * 8L);
    }
}

internal sealed class ResearchRecord
{
    public int Id;
    public bool Unlocked;
    public int Level;
    public int MaxLevel;
    public long HashDone;
    public long HashNeeded;
    public long UnlockedAt;

    public void Layout(SaveFields f, bool withTick)
    {
        f.Int(ref Id);
        f.Bool(ref Unlocked);
        f.Int(ref Level);
        f.Int(ref MaxLevel);
        f.Long(ref HashDone);
        f.Long(ref HashNeeded);
        if (withTick)
        {
            f.Long(ref UnlockedAt);
        }
    }
}

internal sealed class DoodadRecord : ISaveRecord
{
    public byte[] Bytes = [];

    public void Layout(SaveFields f)
    {
        f.Raw(ref Bytes, (3 * 4) + 8);
    }
}

/// <summary>
/// The numbers research has raised, by the name the game's history gives each. They follow the queue
/// in one run; each came in with a version of the history, and a save from before it doesn't hold it.
/// </summary>
internal sealed class Upgrades
{
    private enum Kind
    {
        Flag,
        Int,
        Long,
        Float,
    }

    private static readonly (string Name, Kind Kind, int Since)[] Table =
    [
        ("universeObserveLevel", Kind.Int, 0),
        ("blueprintLimit", Kind.Int, 4),
        ("bpReformLimit", Kind.Int, 19),
        ("solarSailLife", Kind.Float, 0),
        ("solarEnergyLossRate", Kind.Float, 0),
        ("useIonLayer", Kind.Flag, 0),
        ("inserterStackCountObsolete", Kind.Int, 0),
        ("inserterStackInput", Kind.Int, 14),
        ("inserterStackOutput", Kind.Int, 14),
        ("inserterBidirectional", Kind.Flag, 14),
        ("beltVerticalConstruction", Kind.Flag, 15),
        ("constructionDroneSpeed", Kind.Float, 11),
        ("constructionDroneMovement", Kind.Int, 11),
        ("autoReconstructSpeed", Kind.Int, 11),
        ("manualPlantVegetation", Kind.Flag, 20),
        ("logisticDroneSpeed", Kind.Float, 0),
        ("logisticDroneSpeedScale", Kind.Float, 0),
        ("logisticDroneCarries", Kind.Int, 0),
        ("logisticShipSailSpeed", Kind.Float, 0),
        ("logisticShipWarpSpeed", Kind.Float, 0),
        ("logisticShipSpeedScale", Kind.Float, 0),
        ("logisticShipWarpDrive", Kind.Flag, 0),
        ("logisticShipCarries", Kind.Int, 0),
        ("logisticCourierSpeed", Kind.Float, 10),
        ("logisticCourierSpeedScale", Kind.Float, 10),
        ("logisticCourierCarries", Kind.Int, 10),
        ("dispenserDeliveryMaxAngle", Kind.Float, 10),
        ("miningCostRate", Kind.Float, 0),
        ("miningSpeedScale", Kind.Float, 0),
        ("storageLevel", Kind.Int, 0),
        ("labLevel", Kind.Int, 0),
        ("techSpeed", Kind.Int, 0),
        ("dysonNodeLatitude", Kind.Float, 0),
        ("dysonNodeAbsorbInterval", Kind.Int, 16),
        ("universeMatrixPointUploaded", Kind.Long, 0),
        ("missionAccomplished", Kind.Flag, 0),
        ("stationPilerLevel", Kind.Int, 7),
        ("remoteStationExtraStorage", Kind.Int, 7),
        ("localStationExtraStorage", Kind.Int, 7),
        ("kineticDamageScale", Kind.Float, 11),
        ("energyDamageScale", Kind.Float, 11),
        ("blastDamageScale", Kind.Float, 11),
        ("magneticDamageScale", Kind.Float, 11),
        ("planetaryATFieldEnergyRate", Kind.Long, 11),
        ("globalHpEnhancement", Kind.Float, 12),
        ("enemyDropScale", Kind.Float, 13),
        ("groundFleetPortCount", Kind.Int, 11),
        ("spaceFleetPortCount", Kind.Int, 11),
        ("combatDroneDamageRatio", Kind.Float, 11),
        ("combatDroneROFRatio", Kind.Float, 11),
        ("combatDroneDurabilityRatio", Kind.Float, 11),
        ("combatDroneSpeedRatio", Kind.Float, 11),
        ("combatShipDamageRatio", Kind.Float, 11),
        ("combatShipROFRatio", Kind.Float, 11),
        ("combatShipDurabilityRatio", Kind.Float, 11),
        ("combatShipSpeedRatio", Kind.Float, 11),
        ("fighterInitializeSpeedScale", Kind.Float, 11),
        ("minimalPropertyMultiplier", Kind.Float, 11),
        ("minimalDifficulty", Kind.Float, 11),
        ("dfTruceTimer", Kind.Long, 11),
    ];

    private readonly Dictionary<string, double> _values = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, double> Values => _values;

    public bool Has(string name)
    {
        return _values.ContainsKey(name);
    }

    public double this[string name]
    {
        get => _values[name];
        set => _values[name] = Has(name) ? value : throw new KeyNotFoundException($"The save holds no {name}");
    }

    public void Layout(SaveFields f, int version)
    {
        foreach (var (name, kind, since) in Table)
        {
            if (version < since)
            {
                continue;
            }
            var value = _values.GetValueOrDefault(name);
            switch (kind)
            {
                case Kind.Flag:
                    var flag = value != 0;
                    f.Bool(ref flag);
                    value = flag ? 1 : 0;
                    break;
                case Kind.Int:
                    var whole = (int)value;
                    f.Int(ref whole);
                    value = whole;
                    break;
                case Kind.Long:
                    var large = (long)value;
                    f.Long(ref large);
                    value = large;
                    break;
                default:
                    var fraction = (float)value;
                    f.Float(ref fraction);
                    value = fraction;
                    break;
            }
            _values[name] = value;
        }
    }
}
