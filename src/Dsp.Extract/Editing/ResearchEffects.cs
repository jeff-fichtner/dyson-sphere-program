using Dsp.Core.Game;

namespace Dsp.Extract;

/// <summary>
/// What a research does beside unlocking recipes. The game numbers its effects; each is applied here
/// to every place the save holds it, with the game's own arithmetic and rounding, so the result is
/// the number the game would have saved.
/// </summary>
internal sealed class ResearchEffects(SaveCopy copy, HistoryPart history, GameData data, List<SaveChange> changes)
{
    private MechaPart Mecha => copy.Part<MechaPart>(SavePartKind.Mecha);

    private Upgrades Upgrades => history.Upgrades;

    public void Apply(string research, TechEffect effect, int level)
    {
        var value = effect.Value;
        var whole = (int)(value > 0 ? value + 0.5 : value - 0.5);
        switch (effect.Function)
        {
            case 1:
                Mecha.Drones += whole;
                Mecha.DronesAlive += whole;
                Mecha.DronesIdle += whole;
                break;
            case 2:
                Mecha.ReactorPower += value;
                break;
            case 3:
                Mecha.WalkSpeed += (float)value;
                break;
            case 4:
                Mecha.ThrusterLevel = whole;
                break;
            case 5:
                AddInventoryRows(whole);
                break;
            case 6:
                Mecha.CoreEnergyCap += value;
                Mecha.CoreLevel = level;
                break;
            case 7:
                Mecha.ReplicateSpeed += (float)value;
                break;
            case 8:
                Set(research, "useIonLayer", 1);
                break;
            case 9:
                Add(research, "constructionDroneMovement", whole);
                break;
            case 10:
                AddFloat(research, "constructionDroneSpeed", value);
                break;
            case 11:
                Mecha.MaxSailSpeed += (float)value;
                break;
            case 12:
                AddFloat(research, "solarSailLife", value);
                break;
            case 13:
                Multiply(research, "solarEnergyLossRate", value);
                break;
            case 15:
                AddFloat(research, "logisticDroneSpeedScale", value);
                break;
            case 16:
                AddFloat(research, "logisticShipSpeedScale", value);
                break;
            case 17:
                Set(research, "logisticShipWarpDrive", 1);
                LetStationsHoldWarpers(50);
                break;
            case 18:
                Add(research, "logisticDroneCarries", whole);
                break;
            case 19:
                Add(research, "logisticShipCarries", whole);
                break;
            case 20:
                Multiply(research, "miningCostRate", value);
                if (Upgrades["miningCostRate"] < 3.4E-11)
                {
                    Upgrades["miningCostRate"] = 0;
                }
                break;
            case 21:
                var mining = (float)Upgrades["miningSpeedScale"] + (float)value;
                Set(research, "miningSpeedScale", MathF.Round(mining * 1000f) / 1000f);
                break;
            case 22:
                Add(research, "techSpeed", whole);
                break;
            case 23:
                Set(research, "universeObserveLevel", whole);
                break;
            case 24:
                Add(research, "storageLevel", whole);
                break;
            case 25:
                Add(research, "labLevel", whole);
                break;
            case 26:
                AddFloat(research, "dysonNodeLatitude", value);
                break;
            case 27:
                Mecha.MaxWarpSpeed += (float)(value * 40000.0);
                break;
            case 28:
                Set(research, "blueprintLimit", whole);
                break;
            case 29:
                Add(research, "stationPilerLevel", whole);
                break;
            case 30:
                Add(research, "localStationExtraStorage", whole);
                RaiseStationLimits("localStationExtraStorage", value, 50, s => !s.Interstellar || s.Collector || s.Miner);
                break;
            case 31:
                Add(research, "remoteStationExtraStorage", whole);
                RaiseStationLimits("remoteStationExtraStorage", value, 100, s => s.Interstellar && !s.Collector && !s.Miner);
                break;
            case 32:
                var package = copy.Part<LogisticsPackagePart>(SavePartKind.LogisticsPackage);
                package.Columns = Math.Min(package.Columns + whole, 5);
                break;
            case 33:
                copy.Part<LogisticsPackagePart>(SavePartKind.LogisticsPackage).StackMultiplier += whole;
                break;
            case 34:
                AddFloat(research, "logisticCourierSpeedScale", value);
                break;
            case 35:
                Add(research, "logisticCourierCarries", whole);
                break;
            case 36:
                AddFloat(research, "dispenserDeliveryMaxAngle", whole);
                break;
            case 37:
                if (!history.Features.Contains(1600000 + whole))
                {
                    history.Features = [.. history.Features, 1600000 + whole];
                }
                break;
            case 38:
                AddInventoryColumns(whole);
                break;
            case 39:
                Set(research, "inserterStackOutput", whole);
                SetSorters();
                break;
            case 40:
                Set(research, "inserterBidirectional", 1);
                SetSorters();
                break;
            case 41:
                Set(research, "inserterStackInput", whole);
                SetSorters();
                break;
            // The game works these three out from the research done when it loads a save from before it kept them.
            case 42:
                SetIfKept("beltVerticalConstruction", 1);
                break;
            case 44:
                SetIfKept("bpReformLimit", whole);
                break;
            case 45:
                SetIfKept("manualPlantVegetation", 1);
                break;
            case 43:
                Set(research, "dysonNodeAbsorbInterval", whole);
                break;
            case 61:
                AddToThousandths(research, "kineticDamageScale", value);
                break;
            case 62:
                AddToThousandths(research, "energyDamageScale", value);
                break;
            case 63:
                AddToThousandths(research, "blastDamageScale", value);
                break;
            case 64:
                AddToThousandths(research, "magneticDamageScale", value);
                break;
            case 65:
                Mecha.ShieldRadius += (float)value;
                break;
            case 66:
                Mecha.ShieldCapacity += whole;
                break;
            case 67:
                AddToThousandths(research, "combatDroneDamageRatio", value);
                break;
            case 68:
                AddFloat(research, "combatDroneROFRatio", value);
                break;
            case 69:
                AddFloat(research, "combatDroneDurabilityRatio", value);
                break;
            case 71:
                AddToThousandths(research, "combatShipDamageRatio", value);
                break;
            case 72:
                AddFloat(research, "combatShipROFRatio", value);
                break;
            case 73:
                AddFloat(research, "combatShipDurabilityRatio", value);
                break;
            case 74:
                // The effect counts from the rate a new game starts with.
                var newGame = data.NewGame!;
                var scale = Math.Round(((double)newGame.PlanetShieldEnergyRate / Kept(research, "planetaryATFieldEnergyRate")) + value, 2);
                Upgrades["planetaryATFieldEnergyRate"] = (long)((newGame.PlanetShieldEnergyRate / scale) + 0.5);
                break;
            case 75:
                Mecha.ShieldUnlocked = true;
                break;
            case 76:
                Set(research, "autoReconstructSpeed", (int)value);
                break;
            case 77:
                Mecha.Ground.Fleets += (int)value;
                break;
            case 78:
                Add(research, "groundFleetPortCount", (int)value);
                break;
            case 79:
                Mecha.Space.Fleets += (int)value;
                break;
            case 80:
                Add(research, "spaceFleetPortCount", (int)value);
                break;
            case 81:
                KeepHealth(() => Mecha.HitPointsUpgrade += whole);
                break;
            case 82:
                var further = 1f + (float)(value / Mecha.LaserLocalRange);
                Mecha.LaserLocalRange *= further;
                Mecha.LaserSpaceRange *= further;
                break;
            case 83:
                var stronger = 1f + ((float)whole / Mecha.LaserLocalDamage);
                Mecha.LaserLocalDamage = (int)((Mecha.LaserLocalDamage * stronger) + 0.5f);
                Mecha.LaserSpaceDamage = (int)((Mecha.LaserSpaceDamage * stronger) + 0.5f);
                Mecha.LaserEnergyCapacity = (int)((Mecha.LaserEnergyCapacity * stronger) + 0.5f);
                Mecha.LaserLocalCost = (int)((Mecha.LaserLocalCost * stronger) + 0.5f);
                Mecha.LaserSpaceCost = (int)((Mecha.LaserSpaceCost * stronger) + 0.5f);
                break;
            case 84:
                var tougher = (int)(((value + (float)Kept(research, "globalHpEnhancement")) * 1000.0) + 0.5) / 1000.0;
                KeepHealth(() => Upgrades["globalHpEnhancement"] = (float)tougher);
                break;
            case 85:
                AddFloat(research, "enemyDropScale", value);
                break;
            case 86:
                Mecha.ShieldBurstUnlocked = true;
                break;
            case 99:
                Set(research, "missionAccomplished", 1);
                break;
            default:
                throw new InvalidOperationException($"{research} changes something this tool doesn't know (the game's effect {effect.Function}), so it can't be done in the save");
        }
    }

    /// <summary>A number research raises, refused when the save is from before the game kept it.</summary>
    private double Kept(string research, string name)
    {
        return Upgrades.Has(name)
            ? Upgrades[name]
            : throw new InvalidOperationException($"{research} raises {name}, which this save is too old to hold; load the save in the game and save it again first");
    }

    private void Set(string research, string name, double value)
    {
        Kept(research, name);
        Upgrades[name] = value;
    }

    private void SetIfKept(string name, double value)
    {
        if (Upgrades.Has(name))
        {
            Upgrades[name] = value;
        }
    }

    private void Add(string research, string name, int value)
    {
        Upgrades[name] = Kept(research, name) + value;
    }

    private void AddFloat(string research, string name, double value)
    {
        Upgrades[name] = (float)Kept(research, name) + (float)value;
    }

    private void Multiply(string research, string name, double value)
    {
        Upgrades[name] = (float)Kept(research, name) * (float)value;
    }

    private void AddToThousandths(string research, string name, double value)
    {
        var sum = (float)Kept(research, name) + (float)value;
        Upgrades[name] = (int)((sum * 1000.0) + 0.5) / 1000f;
    }

    /// <summary>Raises the mecha's hit points at most and keeps the share of them it has.</summary>
    private void KeepHealth(Action raise)
    {
        var share = (float)Mecha.HitPoints / HitPointsAtMost();
        raise();
        Mecha.HitPoints = Math.Min((int)((HitPointsAtMost() * share) + 0.5f), HitPointsAtMost());
    }

    private int HitPointsAtMost()
    {
        var upgrade = (int)((double)(Mecha.HitPointsUpgrade * Math.Clamp(Mecha.HitPointsMax / 150000f, 0f, 1f)) + 0.5);
        var scale = (int)(((1.0 + (Upgrades.Has("globalHpEnhancement") ? Upgrades["globalHpEnhancement"] : 0)) * 1000.0) + 0.5) / 1000.0;
        return (int)Math.Min(((Mecha.HitPointsMax + upgrade) * scale) + 0.5, 2100000000.0);
    }

    private void AddInventoryRows(int rows)
    {
        var place = copy.Part<PlayerPlacePart>(SavePartKind.PlayerPlace);
        if (place.Version >= 6)
        {
            place.InventoryColumns = Math.Max(place.InventoryColumns, 10);
        }
        var inventory = copy.Part<StoragePart>(SavePartKind.Inventory);
        inventory.Slots.AddRange(Enumerable.Range(0, rows * Columns(place)).Select(_ => new StorageSlot()));
    }

    /// <summary>Widens the inventory: each row keeps its items and gets empty slots at its end.</summary>
    private void AddInventoryColumns(int columns)
    {
        var place = copy.Part<PlayerPlacePart>(SavePartKind.PlayerPlace);
        if (place.Version < 6)
        {
            throw new InvalidOperationException("The save is from before the inventory could be widened; load it in the game and save it again first");
        }
        var inventory = copy.Part<StoragePart>(SavePartKind.Inventory);
        var before = Columns(place);
        place.InventoryColumns = before + columns;
        inventory.Slots = inventory.Slots
            .Chunk(before)
            .SelectMany(row => row.Concat(Enumerable.Range(0, before + columns - row.Length).Select(_ => new StorageSlot())))
            .ToList();
    }

    private static int Columns(PlayerPlacePart place)
    {
        return Math.Clamp(place.InventoryColumns, 10, 30);
    }

    /// <summary>Every sorter holds how much it stacks, which research sets for the faster two kinds.</summary>
    private void SetSorters()
    {
        var stack = (byte)Upgrades["inserterStackCountObsolete"];
        foreach (var location in copy.Map.Parts.Where(p => p.Kind == SavePartKind.Sorters).ToList())
        {
            var stacks = new List<(int, int)>();
            foreach (var sorter in copy.Part<SortersPart>(SavePartKind.Sorters, location.Planet).Records.Where(s => s.Id != 0))
            {
                var (input, output) = ((int)sorter.StackInput, (int)sorter.StackOutput);
                var pile = sorter.Grade == 4;
                sorter.StackInput = sorter.Grade switch
                {
                    3 => stack,
                    4 => (byte)Kept("Sorter research", "inserterStackInput"),
                    _ => 1,
                };
                sorter.Delay = sorter.StackInput > 1 ? (pile ? 40000 : 110000) : 0;
                sorter.StackOutput = pile ? (byte)Upgrades["inserterStackOutput"] : (byte)1;
                sorter.Bidirectional = pile && Upgrades["inserterBidirectional"] != 0;
                stacks.Add((Math.Max(input, output), Math.Max(sorter.StackInput, sorter.StackOutput)));
            }
            Tell(location.Planet, "sorters' stack", stacks);
        }
    }

    /// <summary>
    /// Raises what each slot of these stations may hold by the share their most went up, rounded to
    /// a step, as the game does to every station when the research is done.
    /// </summary>
    private void RaiseStationLimits(string extra, double raise, int step, Func<StationRecord, bool> which)
    {
        foreach (var location in copy.Map.Parts.Where(p => p.Kind == SavePartKind.Stations).ToList())
        {
            var entities = copy.Part<EntitiesPart>(SavePartKind.Entities, location.Planet);
            var limits = new List<(int, int)>();
            foreach (var station in copy.Part<StationsPart>(SavePartKind.Stations, location.Planet).Stations.OfType<StationRecord>().Where(which))
            {
                var most = data.BuildingsByModel[entities.EntityAt(station.Entity)!.Model].Station!.SlotLimit + Upgrades[extra];
                var share = most / (most - raise);
                foreach (var slot in station.Slots)
                {
                    var old = slot.Limit;
                    slot.Limit = (int)Math.Round((float)(old * share / step)) * step;
                    limits.Add((old, slot.Limit));
                }
            }
            Tell(location.Planet, "station slots' limit", limits);
        }
    }

    private void LetStationsHoldWarpers(int count)
    {
        foreach (var location in copy.Map.Parts.Where(p => p.Kind == SavePartKind.Stations).ToList())
        {
            var warpers = new List<(int, int)>();
            foreach (var station in copy.Part<StationsPart>(SavePartKind.Stations, location.Planet).Stations)
            {
                if (station is { GalaxyId: > 0 })
                {
                    warpers.Add((station.WarpersMax, count));
                    station.WarpersMax = count;
                }
            }
            Tell(location.Planet, "stations' most warpers", warpers);
        }
    }

    /// <summary>Tells what changed on a planet's buildings, those that went from one number to the same other together.</summary>
    private void Tell(int planet, string what, List<(int Old, int New)> values)
    {
        changes.AddRange(values
            .Where(v => v.Old != v.New)
            .GroupBy(v => v)
            .Select(g => new SaveChange($"planet {planet}", $"{g.Count()} {what}", g.Key.Old, g.Key.New)));
    }
}
