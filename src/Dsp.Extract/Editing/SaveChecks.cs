using Dsp.Core.Game;

namespace Dsp.Extract;

/// <summary>
/// What a save holds in more than one place, or that has to add up, read from its parts: each check
/// names every place where it doesn't. An edited save is held to this against the save it came from.
/// </summary>
internal sealed class SaveChecks(GameData data)
{
    private const int TicksPerSecond = 60;

    public static IReadOnlyList<string> Names(bool withPlanet)
    {
        List<string> names =
        [
            "the size the header records is the file's size",
            "the header's play time is the world's",
            "the planet around the player is the player's own",
            "no slot holds a count without an item, or an item without one",
            "the research under way is the first in the queue, and nothing in the queue is done",
            "research done has its last level, and its recipes are unlocked",
        ];
        if (withPlanet)
        {
            names.AddRange(
            [
                "every building and planned building is where its id says, and free ids are free",
                "every building and its machine, box, tank, station, sorter or splitter name each other",
                "every connection between buildings is held by both",
                "every building and planned building is in the planet's lookup of places where it says it is",
                "every vein holds something and belongs to a group",
                "every machine and lab holds what its recipe takes and makes, its building can run it, and its sign shows it",
                "labs standing on each other do the same",
                "every sorter's sign shows its filter",
            ]);
        }
        return names;
    }

    public IEnumerable<string> Disagreements(SaveCopy save, IEnumerable<int> planets)
    {
        return Header(save)
            .Concat(Player(save))
            .Concat(Research(save))
            .Concat(planets.SelectMany(p => Planet(save, p)));
    }

    private static IEnumerable<string> Header(SaveCopy save)
    {
        var header = save.Progress.Header;
        if (!header.Complete)
        {
            yield return "the header records another size than the file's";
        }
        if (Math.Abs(header.PlayTime.TotalSeconds - (save.Progress.GameTick / (double)TicksPerSecond)) > 0.01)
        {
            yield return "the header records another play time than the world's";
        }
    }

    private IEnumerable<string> Player(SaveCopy save)
    {
        var place = save.Part<PlayerPlacePart>(SavePartKind.PlayerPlace);
        if (place.LocalPlanet != place.Planet)
        {
            yield return $"the player is on planet {place.Planet} but the planet around them is {place.LocalPlanet}";
        }
        foreach (var problem in Slots(save.Part<StoragePart>(SavePartKind.Inventory), "the inventory"))
        {
            yield return problem;
        }
        foreach (var slot in save.Part<LogisticsPackagePart>(SavePartKind.LogisticsPackage).Slots.Where(s => s.Count < 0 || s.Points < 0))
        {
            yield return $"the logistics slot for {data.ItemName(slot.Item)} holds {slot.Count}";
        }
    }

    private static IEnumerable<string> Slots(StoragePart storage, string name)
    {
        if (storage.Blocked < 0 || storage.Blocked > storage.Slots.Count)
        {
            yield return $"{name} has {storage.Blocked} of {storage.Slots.Count} slots blocked";
        }
        for (var i = 0; i < storage.Slots.Count; i++)
        {
            var slot = storage.Slots[i];
            // A slot set to one item keeps its name when it is empty.
            if (slot.Count < 0 || slot.Points < 0 || (slot.Item == 0 && slot.Count != 0) || (slot.Item != 0 && slot.Count == 0 && slot.Item != slot.Filter))
            {
                yield return $"slot {i + 1} of {name} holds {slot.Count} of item {slot.Item}";
            }
        }
    }

    private IEnumerable<string> Research(SaveCopy save)
    {
        var history = save.Part<HistoryPart>(SavePartKind.History);
        var states = history.Research.ToDictionary(r => r.Id);
        if (history.CurrentResearch != 0 && history.Queue.Length > 0 && history.CurrentResearch != history.Queue[0])
        {
            yield return $"research {history.CurrentResearch} is under way but the queue starts with {history.Queue[0]}";
        }
        if (history.Queue.SkipWhile(id => id != 0).Any(id => id != 0))
        {
            yield return "the research queue has a gap in it";
        }
        foreach (var id in history.Queue.Where(id => id != 0 && states.TryGetValue(id, out var state) && state.Unlocked).Distinct())
        {
            yield return $"research {id} is in the queue and done";
        }
        var recipes = history.Recipes.ToHashSet();
        foreach (var state in history.Research.Where(r => r.Unlocked))
        {
            if (state.Level != state.MaxLevel)
            {
                yield return $"research {state.Id} is done at level {state.Level} of {state.MaxLevel}";
            }
            if (data.TechsById.TryGetValue(state.Id, out var tech))
            {
                foreach (var recipe in tech.UnlockRecipes.Where(r => !recipes.Contains(r)))
                {
                    yield return $"{tech.Name} is done but {data.RecipeName(recipe)} isn't unlocked";
                }
            }
        }
    }

    private IEnumerable<string> Planet(SaveCopy save, int planet)
    {
        var entities = save.Part<EntitiesPart>(SavePartKind.Entities, planet);
        return Ids(entities)
            .Concat(Places(entities, save.Part<StaticHashPart>(SavePartKind.StaticHash, planet)))
            .Concat(Connections(entities))
            .Concat(Veins(save.Part<VeinsPart>(SavePartKind.Veins, planet)))
            .Concat(Machines(entities, save.Part<AssemblersPart>(SavePartKind.Assemblers, planet)))
            .Concat(Labs(entities, save.Part<LabsPart>(SavePartKind.Labs, planet)))
            .Concat(Sorters(entities, save.Part<SortersPart>(SavePartKind.Sorters, planet)))
            .Concat(Stores(entities, save, planet))
            .Select(problem => $"planet {planet}: {problem}");
    }

    private static IEnumerable<string> Ids(EntitiesPart entities)
    {
        return Pool("building", entities.Entities.Select(e => e.Id).ToList(), entities.FreeIds, entities.Capacity)
            .Concat(Pool("planned building", entities.Plans.Select(p => p.Id).ToList(), entities.FreePlanIds, entities.PlanCapacity));
    }

    private static IEnumerable<string> Pool(string what, List<int> ids, int[] free, int capacity)
    {
        for (var i = 1; i < ids.Count; i++)
        {
            if (ids[i] != 0 && ids[i] != i)
            {
                yield return $"{what} {i} has id {ids[i]}";
            }
        }
        if (ids.Count > capacity)
        {
            yield return $"{ids.Count} {what} ids don't fit the {capacity} there is room for";
        }
        if (free.Any(f => f <= 0 || f >= ids.Count || ids[f] != 0) || free.Distinct().Count() != free.Length || free.Length != ids.Skip(1).Count(id => id == 0))
        {
            yield return $"the free {what} ids aren't the ones no {what} has";
        }
    }

    private static IEnumerable<string> Places(EntitiesPart entities, StaticHashPart hash)
    {
        foreach (var entity in entities.Entities.Where(e => e.Id != 0 && hash.At(e.HashAddress) != e.Id))
        {
            yield return $"building {entity.Id} isn't where it says it is in the lookup of places";
        }
        foreach (var plan in entities.Plans.Where(p => p.Id != 0 && hash.At(p.HashAddress) != StaticHashPart.PlanMark(p.Id)))
        {
            yield return $"planned building {plan.Id} isn't where it says it is in the lookup of places";
        }
    }

    private static IEnumerable<string> Connections(EntitiesPart entities)
    {
        return entities.Entities
            .Where(e => e.Id != 0)
            .SelectMany(e => Connections(entities, $"building {e.Id}", e.Id, isPlan: false, e.Connections))
            .Concat(entities.Plans
                .Where(p => p.Id != 0)
                .SelectMany(p => Connections(entities, $"planned building {p.Id}", p.Id, isPlan: true, p.Connections)));
    }

    private static IEnumerable<string> Connections(EntitiesPart entities, string name, int id, bool isPlan, int[] connections)
    {
        for (var slot = 0; slot < connections.Length; slot++)
        {
            if (connections[slot] == 0)
            {
                continue;
            }
            var there = Connection.Read(connections[slot]);
            var others = there.OtherIsPlan ? entities.PlanAt(there.Other)?.Connections : entities.EntityAt(there.Other)?.Connections;
            var expected = new Connection(id, isPlan, slot, !there.Incoming).Pack();
            if (others is null || there.OtherSlot >= others.Length || others[there.OtherSlot] != expected)
            {
                yield return $"{name} is connected on slot {slot} to {(there.OtherIsPlan ? "planned building" : "building")} {there.Other}, which isn't connected back";
            }
        }
    }

    private static IEnumerable<string> Veins(VeinsPart veins)
    {
        return veins.Records
            .Where(v => v.Id != 0 && (v.Amount <= 0 || v.Group <= 0))
            .Select(v => $"vein {v.Id} of group {v.Group} holds {v.Amount}");
    }

    private IEnumerable<string> Machines(EntitiesPart entities, AssemblersPart machines)
    {
        foreach (var machine in machines.Records.Where(m => m.Id != 0))
        {
            var building = entities.EntityAt(machine.Entity);
            if (building?.Component(EntityComponent.Assembler) != machine.Id)
            {
                yield return $"machine {machine.Id} and building {machine.Entity} don't name each other";
                continue;
            }
            if (!Shows(building, EntitySign.RecipeIcon, machine.Recipe))
            {
                yield return $"building {building.Id} runs recipe {machine.Recipe} but its sign shows {building.Sign.Icon}";
            }
            if (machine.Recipe == 0 || !data.RecipesById.TryGetValue(machine.Recipe, out var recipe))
            {
                continue;
            }
            if (!Fits(recipe, machine.Inputs, machine.Served, machine.ServedPoints, machine.Outputs, machine.Produced))
            {
                yield return $"building {building.Id} doesn't hold what its recipe takes and makes";
            }
            if (data.BuildingsByModel.TryGetValue(building.Model, out var model) && model.Assembler is not null && model.Assembler.RecipeType != recipe.Type)
            {
                yield return $"building {building.Id} can't run its recipe";
            }
        }
    }

    private IEnumerable<string> Labs(EntitiesPart entities, LabsPart labs)
    {
        foreach (var lab in labs.Records.Where(l => l.Id != 0))
        {
            var building = entities.EntityAt(lab.Entity);
            if (building?.Component(EntityComponent.Lab) != lab.Id)
            {
                yield return $"lab {lab.Id} and building {lab.Entity} don't name each other";
                continue;
            }
            if (!(lab.Researching ? Shows(building, EntitySign.ResearchIcon, lab.Research) : Shows(building, EntitySign.RecipeIcon, lab.Recipe)))
            {
                yield return $"lab {building.Id} does {(lab.Researching ? lab.Research : lab.Recipe)} but its sign shows {building.Sign.Icon}";
            }
            if (lab.Makes && data.RecipesById.TryGetValue(lab.Recipe, out var recipe) && !Fits(recipe, lab.Inputs, lab.Served, lab.ServedPoints, lab.Outputs, lab.Produced))
            {
                yield return $"lab {building.Id} doesn't hold what its recipe takes and makes";
            }
            if (building.Connections[EntitiesPart.AboveSlot] <= 0)
            {
                continue;
            }
            var above = entities.EntityAt(Connection.Read(building.Connections[EntitiesPart.AboveSlot]).Other);
            if (above?.Component(EntityComponent.Lab) is > 0 and var aboveId)
            {
                var other = labs.Records[aboveId - 1];
                if (other.Researching != lab.Researching || other.Recipe != lab.Recipe)
                {
                    yield return $"lab {building.Id} and the lab on it do different things";
                }
            }
        }
    }

    private static bool Fits(Recipe recipe, int[] inputs, int[] served, int[] points, int[] outputs, int[] produced)
    {
        return inputs.SequenceEqual(recipe.Inputs.Select(i => i.Item))
            && outputs.SequenceEqual(recipe.Outputs.Select(o => o.Item))
            && served.Length == inputs.Length
            && points.Length == inputs.Length
            && produced.Length == outputs.Length;
    }

    private static bool Shows(Entity building, byte kind, int id)
    {
        return building.Sign.Icon == id && building.Sign.IconKind == (id == 0 ? EntitySign.NoIcon : kind);
    }

    private static IEnumerable<string> Sorters(EntitiesPart entities, SortersPart sorters)
    {
        foreach (var sorter in sorters.Records.Where(s => s.Id != 0))
        {
            var building = entities.EntityAt(sorter.Entity);
            if (building?.Component(EntityComponent.Sorter) != sorter.Id)
            {
                yield return $"sorter {sorter.Id} and building {sorter.Entity} don't name each other";
            }
            else if (!Shows(building, EntitySign.ItemIcon, sorter.Filter))
            {
                yield return $"sorter {building.Id} filters {sorter.Filter} but its sign shows {building.Sign.Icon}";
            }
        }
    }

    private static IEnumerable<string> Stores(EntitiesPart entities, SaveCopy save, int planet)
    {
        bool Named(int entity, EntityComponent component, int id)
        {
            return entities.EntityAt(entity)?.Component(component) == id;
        }

        var storages = save.Part<StoragesPart>(SavePartKind.Storages, planet);
        foreach (var box in storages.Boxes.OfType<StoragePart>())
        {
            // A box without a building belongs to another part of the factory, such as a battle base.
            if (box.Entity != 0 && entities.EntityAt(box.Entity) is { } building && building.Component(EntityComponent.Storage) != box.Id)
            {
                yield return $"box {box.Id} and building {box.Entity} don't name each other";
            }
            foreach (var problem in Slots(box, $"box {box.Id}"))
            {
                yield return problem;
            }
        }
        foreach (var tank in storages.Tanks.Records.Where(t => t.Id != 0))
        {
            if (!Named(tank.Entity, EntityComponent.Tank, tank.Id))
            {
                yield return $"tank {tank.Id} and building {tank.Entity} don't name each other";
            }
            if (tank.Count < 0 || tank.Count > tank.Capacity || (tank.Count > 0 && tank.Fluid == 0))
            {
                yield return $"tank {tank.Id} holds {tank.Count} of {tank.Capacity}, of fluid {tank.Fluid}";
            }
        }
        foreach (var station in save.Part<StationsPart>(SavePartKind.Stations, planet).Stations.OfType<StationRecord>())
        {
            if (!Named(station.Entity, EntityComponent.Station, station.Id))
            {
                yield return $"station {station.Id} and building {station.Entity} don't name each other";
            }
            foreach (var slot in station.Slots.Where(s => s.Count < 0 || (s.Item == 0 && s.Count != 0)))
            {
                yield return $"station {station.Id} holds {slot.Count} of item {slot.Item}";
            }
        }
        foreach (var splitter in save.Part<SplittersPart>(SavePartKind.Splitters, planet).Records.Where(s => s.Id != 0))
        {
            if (!Named(splitter.Entity, EntityComponent.Splitter, splitter.Id))
            {
                yield return $"splitter {splitter.Id} and building {splitter.Entity} don't name each other";
            }
        }
    }
}
