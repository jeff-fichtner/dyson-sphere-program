using Dsp.Core.Game;

namespace Dsp.Extract;

/// <summary>Shows what <see cref="SaveEditor"/> can change in a save, with the ids and numbers its edits take.</summary>
public sealed class SaveInspector(SaveProgressReader reader, GameData data)
{
    private const int CrudeOil = 1007;

    /// <summary>What a unit of an oil seep's amount gives, in oil a second.</summary>
    private const double OilPerSecondPerAmount = 4e-5;

    /// <summary>The player, the inventory, the research going on, and the planets with a factory.</summary>
    public SaveView Save(string path)
    {
        return Save(SaveCopy.Open(reader, path));
    }

    internal SaveView Save(SaveCopy copy)
    {
        var place = copy.Part<PlayerPlacePart>(SavePartKind.PlayerPlace);
        var history = copy.Part<HistoryPart>(SavePartKind.History);
        var inventory = copy.Part<StoragePart>(SavePartKind.Inventory);
        var (latitude, longitude) = Place.Of(place.Position);
        return new SaveView(
            place.Planet == 0 ? null : new PlayerView(place.Planet, latitude, longitude),
            copy.Part<SoilPart>(SavePartKind.Soil).Amount,
            inventory.Slots.Count,
            inventory.Slots.Count(s => s.Item == 0),
            Held(inventory.Slots.Select(s => (s.Item, s.Count))),
            Held(copy.Part<LogisticsPackagePart>(SavePartKind.LogisticsPackage).Slots.Select(s => (s.Item, s.Count))),
            [.. history.Queue.Where(id => id != 0).Select(id => View(history, id))],
            [
                .. history.Research
                    .Where(r => !r.Unlocked && (r.HashDone > 0 || r.Level > (data.TechsById.GetValueOrDefault(r.Id)?.Level ?? r.Level)))
                    .Select(r => View(history, r.Id)),
            ],
            [
                .. copy.Map.Parts
                    .Where(p => p.Kind == SavePartKind.Entities)
                    .Select(p => new PlanetView(p.Planet, copy.Part<EntitiesPart>(SavePartKind.Entities, p.Planet).Entities.Count(e => e.Id != 0))),
            ]);
    }

    /// <summary>A planet's vein groups as they are now.</summary>
    public IReadOnlyList<VeinGroupView> Veins(string path, int planet)
    {
        return Veins(SaveCopy.Open(reader, path), planet);
    }

    internal IReadOnlyList<VeinGroupView> Veins(SaveCopy copy, int planet)
    {
        return copy.Part<VeinsPart>(SavePartKind.Veins, planet).Records
            .Where(v => v.Id != 0)
            .GroupBy(v => v.Group)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var amount = g.Sum(v => (long)v.Amount);
                var (latitude, longitude) = Place.Of(g.First().Position);
                return new VeinGroupView(
                    g.Key,
                    data.ItemName(g.First().Product),
                    g.Count(),
                    amount,
                    g.First().Product == CrudeOil ? Math.Round(amount * OilPerSecondPerAmount, 2) : null,
                    latitude,
                    longitude);
            })
            .ToList();
    }

    /// <summary>A planet's buildings of one kind, or one building by its id, with their settings and what they hold.</summary>
    public IReadOnlyList<BuildingView> Buildings(string path, int planet, int? kind, int? id)
    {
        return Buildings(SaveCopy.Open(reader, path), planet, kind, id);
    }

    internal IReadOnlyList<BuildingView> Buildings(SaveCopy copy, int planet, int? kind, int? id)
    {
        return copy.Part<EntitiesPart>(SavePartKind.Entities, planet).Entities
            .Where(e => e.Id != 0 && (kind is null || e.Item == kind) && (id is null || e.Id == id))
            .Select(e => View(copy, planet, e))
            .ToList();
    }

    private BuildingView View(SaveCopy copy, int planet, Entity building)
    {
        var (latitude, longitude) = Place.Of(building.Position);
        var view = new BuildingView(building.Id, data.ItemName(building.Item), latitude, longitude);
        if (building.Component(EntityComponent.Assembler) is > 0 and var machineId)
        {
            var machine = copy.Part<AssemblersPart>(SavePartKind.Assemblers, planet).Records[machineId - 1];
            return view with
            {
                Recipe = machine.Recipe == 0 ? "none" : data.RecipeName(machine.Recipe),
                SpeedUp = machine.SpeedUp,
                Holds = machine.Recipe == 0 ? null : Held(machine.Inputs.Zip(machine.Served).Concat(machine.Outputs.Zip(machine.Produced))),
            };
        }
        if (building.Component(EntityComponent.Lab) is > 0 and var labId)
        {
            var lab = copy.Part<LabsPart>(SavePartKind.Labs, planet).Records[labId - 1];
            return view with
            {
                Researching = lab.Researching,
                Recipe = lab.Researching ? null : lab.Recipe == 0 ? "none" : data.RecipeName(lab.Recipe),
                SpeedUp = lab.SpeedUp,
                Holds = lab.Researching
                    ? Held(LabRecord.Matrices.Zip(lab.Matrix.Select(points => points / LabRecord.PointsPerMatrix)))
                    : lab.Makes ? Held(lab.Inputs.Zip(lab.Served).Concat(lab.Outputs.Zip(lab.Produced))) : null,
            };
        }
        if (building.Component(EntityComponent.Sorter) is > 0 and var sorterId)
        {
            return view with { Filter = Filter(copy.Part<SortersPart>(SavePartKind.Sorters, planet).Records[sorterId - 1].Filter) };
        }
        if (building.Component(EntityComponent.Splitter) is > 0 and var splitterId)
        {
            return view with { Filter = Filter(copy.Part<SplittersPart>(SavePartKind.Splitters, planet).Records[splitterId - 1].Filter) };
        }
        if (building.Component(EntityComponent.Storage) is > 0 and var boxId)
        {
            var box = copy.Part<StoragesPart>(SavePartKind.Storages, planet).Boxes[boxId - 1]!;
            return view with { Slots = box.Slots.Count, BlockedSlots = box.Blocked, Holds = Held(box.Slots.Select(s => (s.Item, s.Count))) };
        }
        if (building.Component(EntityComponent.Tank) is > 0 and var tankId)
        {
            var tank = copy.Part<StoragesPart>(SavePartKind.Storages, planet).Tanks.Records[tankId - 1];
            return view with { Holds = Held([(tank.Fluid, tank.Count)]) };
        }
        if (building.Component(EntityComponent.Station) is > 0 and var stationId)
        {
            var station = copy.Part<StationsPart>(SavePartKind.Stations, planet).Stations[stationId - 1]!;
            return view with
            {
                StationSlots = [.. station.Slots.Select((s, i) => new StationSlotView(i + 1, s.Item == 0 ? "none" : data.ItemName(s.Item), s.Count, s.Limit, SaveEditor.SlotRoles[s.Local], SaveEditor.SlotRoles[s.Remote]))],
            };
        }
        return view;
    }

    private string Filter(int item)
    {
        return item == 0 ? "none" : data.ItemName(item);
    }

    private ResearchView View(HistoryPart history, int id)
    {
        var name = data.TechsById.TryGetValue(id, out var tech) ? tech.Name : $"[research {id}]";
        var state = history.Research.FirstOrDefault(r => r.Id == id) ?? new ResearchRecord { Id = id };
        return new ResearchView(id, name, state.Level, state.MaxLevel, state.HashDone, state.HashNeeded);
    }

    private Dictionary<string, long> Held(IEnumerable<(int Item, int Count)> slots)
    {
        return slots
            .Where(s => s.Count > 0)
            .GroupBy(s => s.Item)
            .ToDictionary(g => data.ItemName(g.Key), g => g.Sum(s => (long)s.Count));
    }
}

/// <summary>What of a save's player, inventory and research can be edited; the player is null out in space.</summary>
public sealed record SaveView(
    PlayerView? Player,
    long Soil,
    int InventorySlots,
    int InventorySlotsFree,
    IReadOnlyDictionary<string, long> Inventory,
    IReadOnlyDictionary<string, long> Logistics,
    IReadOnlyList<ResearchView> Queue,
    IReadOnlyList<ResearchView> ResearchStarted,
    IReadOnlyList<PlanetView> Planets);

public sealed record PlayerView(int Planet, double Latitude, double Longitude);

/// <summary>Research not done: the level next, and how far it is.</summary>
public sealed record ResearchView(int Id, string Research, int Level, int LastLevel, long HashDone, long HashNeeded);

public sealed record PlanetView(int Planet, int Buildings);

public sealed record VeinGroupView(int VeinGroup, string Item, int Veins, long Amount, double? OilPerSecond, double Latitude, double Longitude);

/// <summary>A building, with those of its settings and contents it has.</summary>
public sealed record BuildingView(int Id, string Building, double Latitude, double Longitude)
{
    public string? Recipe { get; init; }
    public bool? Researching { get; init; }
    public bool? SpeedUp { get; init; }
    public string? Filter { get; init; }
    public int? Slots { get; init; }
    public int? BlockedSlots { get; init; }
    public IReadOnlyDictionary<string, long>? Holds { get; init; }
    public IReadOnlyList<StationSlotView>? StationSlots { get; init; }
}

public sealed record StationSlotView(int Slot, string Item, int Count, int Limit, string Local, string Remote);
