using System.Globalization;
using Dsp.Extract;
using UnityEngine;

namespace Dsp.GameCode;

/// <summary>Buildings put up and taken down by the game's own tools and checks.</summary>
internal static class BuildingEdits
{
    public static void Remove(PlanetUnderfoot ground, RemoveBuildings edit, List<SaveChange> changes)
    {
        var factory = ground.Factory;
        foreach (var id in edit.Buildings)
        {
            if (id <= 0 || id >= factory.entityCursor || factory.entityPool[id].id != id)
            {
                throw new KeyNotFoundException($"No building on planet {edit.Planet} has id {id}; inspect_save lists them");
            }
        }
        using var tool = new BuildingDismantler();
        var all = tool.WithWhatComesDown(edit.Buildings);
        var kinds = all.ToDictionary(id => id, id => ItemOf(factory, id));
        var litter = ground.Game.trashSystem.trashCount;
        var powered = OnAGrid(factory);
        foreach (var id in all)
        {
            if (edit.Discard)
            {
                Discard(ground, id);
            }
            else if (!ground.Hands.DoDismantleObject(id))
            {
                throw new InvalidOperationException($"The game wouldn't take down {Name(kinds[id])} {id}");
            }
        }
        var left = ground.Game.trashSystem.trashCount - litter;
        if (left > 0)
        {
            throw new InvalidOperationException($"What comes back doesn't fit the inventory: {left} stacks would lie on the ground. Make room first, remove fewer, or discard it");
        }
        changes.AddRange(Grouped(edit.Planet, all.Select(id => (kinds[id], id)), "removed", (count, ids) => (new { count, ids }, null)));
        var cutOff = powered.Except(all).Except(OnAGrid(factory)).Select(id => (ItemOf(factory, id), id));
        changes.AddRange(Grouped(edit.Planet, cutOff, "left without power", (count, ids) => (null, new { count, ids })));
    }

    /// <summary>The buildings that use power and are on a grid with something that gives it.</summary>
    private static List<int> OnAGrid(PlanetFactory factory)
    {
        var power = factory.powerSystem;
        return [.. Buildings(factory).Where(id =>
        {
            var consumer = factory.entityPool[id].powerConId;
            var grid = consumer > 0 ? power.netPool[power.consumerPool[consumer].networkId] : null;
            return grid is not null && grid.generators.Count + grid.accumulators.Count + grid.exchangers.Count > 0;
        })];
    }

    public static void Add(PlanetUnderfoot ground, AddBlueprint edit, List<SaveChange> changes)
    {
        var blueprint = Read(edit.Blueprint);
        if (blueprint.buildings.Length == 0)
        {
            throw new ArgumentException("This blueprint holds no building");
        }
        if (ground.Planet.type == EPlanetType.Gas)
        {
            throw new InvalidOperationException("The game takes no blueprint on a gas giant; add its buildings one by one");
        }
        using var placer = new BlueprintPlacer(blueprint, edit.QuarterTurns);
        Add(ground, placer, edit.Place, edit.Planned, changes);
    }

    public static void Add(PlanetUnderfoot ground, AddBuilding edit, List<SaveChange> changes)
    {
        var item = LDB.items.Select(edit.Item);
        if (item is not { CanBuild: true })
        {
            throw new ArgumentException($"{item?.name ?? $"Item {edit.Item}"} isn't a building");
        }
        if (item.prefabDesc.isInserter)
        {
            throw new ArgumentException($"{item.name} goes between two buildings, so it is put up in a blueprint with them");
        }
        if (item.prefabDesc.isCollectStation && ground.Planet.type != EPlanetType.Gas)
        {
            throw new InvalidOperationException($"{item.name} is built over a gas giant, which planet {edit.Planet} isn't");
        }
        using IPlacer placer = ground.Planet.type == EPlanetType.Gas
            ? new GasPlacer(item, (float)edit.Yaw, edit.Planned)
            : new BlueprintPlacer(Single(item, edit), 0);
        Add(ground, placer, edit.Place, edit.Planned, changes);
    }

    private static void Add(PlanetUnderfoot ground, IPlacer placer, BuildPlace place, bool planned, List<SaveChange> changes)
    {
        var factory = ground.Factory;
        Find(ground, placer, place);
        var player = ground.Player;
        var package = player.package;
        var (held, count, inc) = (player.inhandItemId, player.inhandItemCount, player.inhandItemInc);
        var joined = placer.Placed.Where(p => p.coverObjId != 0).Select(p => (p.item.ID, p.coverObjId)).ToList();
        var plansBefore = Plans(factory);
        var before = Buildings(factory);
        if (!planned)
        {
            Hidden.Set(typeof(Player), ground.Player, nameof(Player.package), Enough(placer.Placed));
        }
        // The game's tools take a building from the hand first; what is held stays there.
        Hold(player, 0, 0, 0);
        // The game tells its scenario of every building; here none is running.
        GameMain.gameScenario = new GameScenarioLogic(ground.Game);
        try
        {
            var labels = joined.ConvertAll(j => LabelOf(factory, j.coverObjId));
            placer.CreatePrebuilds();
            labels.ForEach(putBack => putBack());
            var plans = Plans(factory).Except(plansBefore).ToList();
            // The game leaves out what it finds no connection for, such as a sorter with nothing at one end.
            var leftOut = placer.Placed.Where(p => p.coverObjId == 0 && p.objId == 0).ToList();
            if (plans.Count == 0 || leftOut.Any(p => p.condition != EBuildCondition.NeedConn))
            {
                var reasons = leftOut.GroupBy(p => p.condition).Select(g => Objection(factory, g.Key, [.. g]));
                throw new InvalidOperationException($"The game planned only {plans.Count} of {plans.Count + leftOut.Count} buildings: {string.Join("; ", reasons)}");
            }
            changes.AddRange(leftOut
                .GroupBy(p => p.item.ID)
                .Select(g => new SaveChange($"{Name(g.Key)} on planet {ground.Planet.id}", "left out", null, Objection(factory, EBuildCondition.NeedConn, [.. g]))));
            if (planned)
            {
                changes.AddRange(Grouped(ground.Planet.id, plans.Select(id => ((int)factory.prebuildPool[id].protoId, id)), "planned", (count, ids) => (null, new { count, near = Near(placer) })));
                changes.AddRange(Joined());
                return;
            }
            foreach (var plan in plans)
            {
                factory.BuildFinally(ground.Player, plan);
            }
        }
        finally
        {
            GameMain.gameScenario = null;
            Hidden.Set(typeof(Player), ground.Player, nameof(Player.package), package);
            Hold(player, held, count, inc);
        }
        var built = Buildings(factory).Except(before);
        changes.AddRange(Grouped(ground.Planet.id, built.Select(id => (ItemOf(factory, id), id)), "built", (count, ids) => (null, new { count, ids, near = Near(placer) })));
        changes.AddRange(Joined());

        IEnumerable<SaveChange> Joined()
        {
            return Grouped(ground.Planet.id, joined, "joined", (count, ids) => (null, new { count, ids }));
        }
    }

    /// <summary>
    /// What puts a belt's icon and number back: the game gives a belt that is joined those of the
    /// blueprint's belt, or none.
    /// </summary>
    private static Action LabelOf(PlanetFactory factory, int belt)
    {
        if (belt > 0)
        {
            var sign = factory.entitySignPool[belt];
            return () => factory.entitySignPool[belt] = sign;
        }
        var (parameters, count) = (factory.prebuildPool[-belt].parameters?.ToArray(), factory.prebuildPool[-belt].paramCount);
        return () => (factory.prebuildPool[-belt].parameters, factory.prebuildPool[-belt].paramCount) = (parameters, count);
    }

    private static void Hold(Player player, int item, int count, int inc)
    {
        Hidden.Set(typeof(Player), player, nameof(Player.inhandItemId), item);
        Hidden.Set(typeof(Player), player, nameof(Player.inhandItemCount), count);
        Hidden.Set(typeof(Player), player, nameof(Player.inhandItemInc), inc);
    }

    /// <summary>
    /// Whether the game would go over a building that stands instead of putting up a new one: it gives
    /// that one the new one's settings, or replaces it. A belt that only goes on from the free end of
    /// another changes nothing of it.
    /// </summary>
    private static bool GoesOver(PlanetFactory factory, BuildPreview building, IReadOnlyList<BuildPreview> placed)
    {
        if (building.coverObjId == 0)
        {
            return false;
        }
        if (!building.desc.isBelt || building.willRemoveCover || building.willReconstructCover)
        {
            return true;
        }
        var into = placed.Where(p => p.output == building && !p.desc.isInserter).ToList();
        if (building.output is null && into.Count == 0)
        {
            return true;
        }
        var goesOn = building.output is null || (building.output.coverObjId == 0 && IsFree(building.outputFromSlot));
        return !goesOn || !into.All(p => p.coverObjId == 0 && IsFree(p.outputToSlot));

        bool IsFree(int slot)
        {
            factory.ReadObjectConn(building.coverObjId, slot, out _, out var other, out _);
            return other == 0;
        }
    }

    /// <summary>Puts what is to be built at the place, or the nearest one around it, where the game's own check takes it.</summary>
    private static void Find(PlanetUnderfoot ground, IPlacer placer, BuildPlace place)
    {
        const double MostMetres = 200;
        // Every place is checked for every building, so a large blueprint is tried at fewer places.
        const int MostChecks = 2_000_000;
        if (place.Within is not (>= 0 and <= MostMetres))
        {
            throw new ArgumentException($"A place is looked for within 0 to {MostMetres} metres, not {place.Within}");
        }
        var wanted = Places.Direction(place.Latitude, place.Longitude);
        using var still = UnityPhysics.HoldStill();
        string? objections = null;
        var tried = 0;
        foreach (var direction in Places.Around(wanted, place.Within / ground.Planet.realRadius))
        {
            placer.PutAt(direction * Places.Surface(ground.Planet, direction));
            if (placer.Check() && !placer.Placed.Any(p => GoesOver(ground.Factory, p, placer.Placed)))
            {
                return;
            }
            objections ??= Objections(ground, placer);
            tried++;
            if (IsTooLarge(ground, placer))
            {
                throw new InvalidOperationException($"The game wouldn't build this: {objections}");
            }
            if ((long)tried * placer.Placed.Count >= MostChecks)
            {
                throw new InvalidOperationException($"The game wouldn't build this at any of the {tried} places nearest to the one named, and no more are tried for a blueprint this large. At the place itself: {objections}");
            }
        }
        throw new InvalidOperationException(place.Within == 0
            ? $"The game wouldn't build this there: {objections}"
            : $"The game wouldn't build this anywhere within {place.Within} metres. At the place itself: {objections}");
    }

    private static BlueprintData Read(string text)
    {
        var blueprint = BlueprintData.CreateNew(text.Trim());
        return blueprint is { isValid: true }
            ? blueprint
            : throw new ArgumentException("The game can't read this as a blueprint");
    }

    /// <summary>A blueprint of one building.</summary>
    private static BlueprintData Single(ItemProto item, AddBuilding edit)
    {
        var blueprint = BlueprintData.CreateNew();
        blueprint.areas = [new BlueprintArea { parentIndex = -1, areaSegments = 200, width = 1, height = 1 }];
        blueprint.dragBoxSize_x = 1;
        blueprint.dragBoxSize_y = 1;
        blueprint.buildings =
        [
            new BlueprintBuilding
            {
                itemId = (short)item.ID,
                modelIndex = (short)item.ModelIndex,
                yaw = (float)edit.Yaw,
                yaw2 = (float)edit.Yaw,
                recipeId = edit.Recipe,
                parameters = [],
            },
        ];
        return blueprint;
    }

    /// <summary>Takes a building away with what it holds, as the game does when dismantling is set to be instant.</summary>
    private static void Discard(PlanetUnderfoot ground, int id)
    {
        var preferences = ground.Game.preferences;
        var instant = preferences.instantDismantle;
        var sandbox = GameMain.sandboxToolsEnabled;
        preferences.instantDismantle = true;
        GameMain.sandboxToolsEnabled = true;
        try
        {
            var item = 0;
            ground.Factory.DismantleFinally(ground.Player, id, ref item);
        }
        finally
        {
            preferences.instantDismantle = instant;
            GameMain.sandboxToolsEnabled = sandbox;
        }
    }

    /// <summary>A bag with every item the buildings cost, which is thrown away afterwards with what is left in it.</summary>
    private static StorageComponent Enough(IReadOnlyList<BuildPreview> placed)
    {
        var bag = new StorageComponent(placed.Count + 100);
        foreach (var item in placed.GroupBy(p => p.item.ID))
        {
            bag.AddItemStacked(item.Key, item.Count(), 0, out _);
        }
        return bag;
    }

    private static bool IsTooLarge(PlanetUnderfoot ground, IPlacer placer)
    {
        return placer.Placed.Count > 1 && placer.Placed.Count > ground.Game.history.blueprintLimit;
    }

    private static string Objections(PlanetUnderfoot ground, IPlacer placer)
    {
        var placed = placer.Placed;
        if (IsTooLarge(ground, placer))
        {
            return $"it is {placed.Count} buildings, and the research done allows blueprints of {ground.Game.history.blueprintLimit}";
        }
        if (placed.FirstOrDefault(p => GoesOver(ground.Factory, p, placed)) is { } over)
        {
            return $"{Name(ItemOf(ground.Factory, over.coverObjId))} {over.coverObjId} already stands at {Places.Name(over.lpos)}";
        }
        var objections = placed
            .Where(p => p.condition != EBuildCondition.Ok)
            .GroupBy(p => p.condition)
            .Select(g => Objection(ground.Factory, g.Key, [.. g]))
            .ToList();
        return objections.Count > 0
            ? string.Join("; ", objections)
            : "the area it takes doesn't fit the planet's grid at that latitude";
    }

    /// <summary>One reason of the game's, with the buildings it holds for and where the first ones would stand.</summary>
    private static string Objection(PlanetFactory factory, EBuildCondition reason, List<BuildPreview> buildings)
    {
        const int Shown = 3;
        var kinds = buildings
            .GroupBy(b => b.item.name)
            .Select(g => g.Count() == 1 ? g.Key : $"{g.Count()} × {g.Key}");
        var first = buildings.Take(Shown).Select(b => $"at {Places.Name(b.lpos)}{InTheWay(factory, b)}");
        return $"{buildings[0].conditionText} ({reason}): {string.Join(", ", kinds)}, {(buildings.Count > Shown ? "the first " : "")}{string.Join("; ", first)}";
    }

    private static string InTheWay(PlanetFactory factory, BuildPreview building)
    {
        if (building.condition != EBuildCondition.Collide)
        {
            return "";
        }
        var names = UnityPhysics.InTheWayOf(building)
            .Select(shape => shape.objType switch
            {
                EObjectType.None => $"{Name(factory.entityPool[shape.objId].protoId)} {shape.objId}",
                EObjectType.Prebuild => $"a planned {Name(factory.prebuildPool[shape.objId].protoId)}",
                EObjectType.Vein => $"a vein of group {factory.veinPool[shape.objId].groupIndex}",
                EObjectType.Enemy => "a Dark Fog building",
                _ => "something",
            })
            .Distinct()
            .Take(3)
            .ToList();
        return names.Count == 0 ? "" : $", where there is {string.Join(", ", names)}";
    }

    private static string Near(IPlacer placer)
    {
        var placed = placer.Placed;
        return Places.Name(placed.Aggregate(Vector3.zero, (sum, p) => sum + p.lpos) / placed.Count);
    }

    private static IEnumerable<SaveChange> Grouped(int planet, IEnumerable<(int Item, int Id)> buildings, string what, Func<int, int[], (object? Old, object? New)> values)
    {
        foreach (var kind in buildings.GroupBy(b => b.Item))
        {
            var ids = kind.Select(b => b.Id).ToArray();
            var (old, now) = values(ids.Length, ids);
            yield return new SaveChange(string.Create(CultureInfo.InvariantCulture, $"{Name(kind.Key)} on planet {planet}"), what, old, now);
        }
    }

    private static List<int> Buildings(PlanetFactory factory)
    {
        return [.. Enumerable.Range(1, factory.entityCursor - 1).Where(id => factory.entityPool[id].id == id)];
    }

    private static List<int> Plans(PlanetFactory factory)
    {
        return [.. Enumerable.Range(1, factory.prebuildCursor - 1).Where(id => factory.prebuildPool[id].id == id)];
    }

    private static int ItemOf(PlanetFactory factory, int id)
    {
        return id > 0 ? factory.entityPool[id].protoId : factory.prebuildPool[-id].protoId;
    }

    private static string Name(int item)
    {
        return LDB.items.Select(item).name;
    }
}
