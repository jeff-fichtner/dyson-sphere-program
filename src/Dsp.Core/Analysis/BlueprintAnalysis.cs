using Dsp.Core.Blueprints;
using Dsp.Core.Game;

namespace Dsp.Core.Analysis;

/// <summary>What a blueprint holds, what it makes and uses at full speed, and what it costs.</summary>
public sealed record BlueprintReport
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string GameVersion { get; init; }

    /// <summary>Size of the blueprint's main area in grid cells.</summary>
    public required int Width { get; init; }

    public required int Height { get; init; }
    public required List<BuildingCount> Buildings { get; init; }
    public required List<RecipeRun> Recipes { get; init; }

    /// <summary>Net output per minute at full speed with every input supplied.</summary>
    public required List<Rate> Outputs { get; init; }

    /// <summary>Net input per minute the blueprint needs fed to it to run at full speed.</summary>
    public required List<Rate> Inputs { get; init; }

    /// <summary>Items made and used up inside the blueprint.</summary>
    public required List<Rate> Internal { get; init; }

    /// <summary>Power drawn with every machine working, in megawatts.</summary>
    public required double PowerMW { get; init; }

    /// <summary>Power the blueprint's own generators make at their rated output, in megawatts.</summary>
    public required double GenerationMW { get; init; }

    public required List<ItemAmount> BuildCost { get; init; }
    public required int FoundationCells { get; init; }
    public required Scores Scores { get; init; }
    public required List<string> Notes { get; init; }
}

public sealed record BuildingCount(int ItemId, string Name, int Count);

/// <summary>A recipe run by some machines in the blueprint.</summary>
public sealed record RecipeRun(int RecipeId, string Recipe, string Machine, int Machines, double CyclesPerMinute);

public sealed record Rate(int ItemId, string Item, double PerMinute);

public sealed record ItemAmount(int ItemId, string Item, int Count);

/// <summary>
/// Simple scores for comparing blueprints that make the same thing. They describe the main
/// output (the one with the highest rate); all are null when the blueprint makes nothing.
/// </summary>
public sealed record Scores(
    string? MainOutput,
    double? MainOutputPerMinute,
    double? PerMinutePerHundredCells,
    double? KilowattsPerUnitPerMinute,
    double? BuildingsPerUnitPerMinute);

public static class BlueprintAnalysis
{
    public static BlueprintReport Analyze(Blueprint bp, GameData data)
    {
        var notes = new List<string>();
        var unknown = new SortedSet<string>(StringComparer.Ordinal);

        var buildingCounts = bp.Buildings
            .GroupBy(b => b.ItemId)
            .Select(g => new BuildingCount(g.Key, data.ItemName(g.Key), g.Count()))
            .OrderByDescending(c => c.Count)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .ToList();

        var runs = new List<RecipeRun>();
        var flows = new Dictionary<int, (double Made, double Used)>();
        double powerWatts = 0;
        double generationWatts = 0;
        var fractionators = 0;
        var miners = 0;

        foreach (var group in bp.Buildings.GroupBy(b => (b.ModelIndex, b.ItemId, b.RecipeId)))
        {
            var (modelIndex, itemId, recipeId) = group.Key;
            var count = group.Count();
            var building = FindBuilding(data, modelIndex, itemId);
            if (building is null)
            {
                unknown.Add(data.ItemName(itemId));
                continue;
            }
            if (building.Power is { } power)
            {
                powerWatts += power.WorkWatts * count;
                generationWatts += power.GenWatts * count;
            }
            if (building.Fractionator is not null)
            {
                fractionators += count;
                continue;
            }
            if (building.Miner is not null)
            {
                miners += count;
                continue;
            }
            if (recipeId <= 0)
            {
                continue;
            }
            if (!data.RecipesById.TryGetValue(recipeId, out var recipe))
            {
                unknown.Add(data.RecipeName(recipeId));
                continue;
            }
            var speed = building.Assembler?.Speed ?? building.Lab?.AssembleSpeed;
            if (speed is null)
            {
                notes.Add($"{count} × {building.Name} carry recipe {recipe.Name} but don't run recipes");
                continue;
            }
            var expectedType = building.Assembler?.RecipeType ?? RecipeType.Research;
            if (recipe.Type != expectedType)
            {
                notes.Add($"{count} × {building.Name} are set to {recipe.Name}, which they can't run (it needs {RecipeTypes.AMachineKind(recipe.Type)})");
                continue;
            }
            var cyclesPerMinute = speed.Value * 3600.0 / recipe.TimeSpend * count;
            runs.Add(new RecipeRun(recipe.Id, recipe.Name, building.Name, count, Round(cyclesPerMinute)));
            foreach (var output in recipe.Outputs)
            {
                var f = flows.GetValueOrDefault(output.Item);
                flows[output.Item] = (f.Made + (output.Count * cyclesPerMinute), f.Used);
            }
            foreach (var input in recipe.Inputs)
            {
                var f = flows.GetValueOrDefault(input.Item);
                flows[input.Item] = (f.Made, f.Used + (input.Count * cyclesPerMinute));
            }
        }

        var outputs = new List<Rate>();
        var inputs = new List<Rate>();
        var internalFlows = new List<Rate>();
        foreach (var (item, (made, used)) in flows.OrderBy(f => f.Key))
        {
            var net = made - used;
            if (net > 1e-6)
            {
                outputs.Add(new Rate(item, data.ItemName(item), Round(net)));
            }
            else if (net < -1e-6)
            {
                inputs.Add(new Rate(item, data.ItemName(item), Round(-net)));
            }
            if (made > 1e-6 && used > 1e-6)
            {
                internalFlows.Add(new Rate(item, data.ItemName(item), Round(Math.Min(made, used))));
            }
        }
        outputs = [.. outputs.OrderByDescending(r => r.PerMinute)];
        inputs = [.. inputs.OrderByDescending(r => r.PerMinute)];

        if (fractionators > 0)
        {
            notes.Add($"{fractionators} fractionator(s): their output depends on how fast the belt through them runs, so it isn't counted");
        }
        if (miners > 0)
        {
            notes.Add($"{miners} miner(s): their output depends on the veins under them, so it isn't counted");
        }
        var coaters = bp.Buildings.Count(b => data.ItemName(b.ItemId) == "Spray Coater");
        if (coaters > 0)
        {
            notes.Add($"{coaters} spray coater(s): which proliferator they get isn't in the blueprint, so the rates are without spraying");
        }
        foreach (var name in unknown)
        {
            notes.Add($"Not in the game's data, so not counted: {name}");
        }
        var beltCapacity = BeltCapacityPerMinute(bp, data);
        if (beltCapacity is { } capacity)
        {
            foreach (var rate in outputs.Concat(inputs).Where(r => r.PerMinute > capacity))
            {
                notes.Add($"{rate.Item} at {rate.PerMinute:0.#}/min is more than one of its fastest belts carries unstacked ({capacity:0}/min)");
            }
        }

        var area = bp.Areas.Count > 0 ? bp.Areas[Math.Clamp(bp.PrimaryAreaIndex, 0, bp.Areas.Count - 1)] : null;
        var width = area?.Width ?? bp.DragBoxSizeX;
        var height = area?.Height ?? bp.DragBoxSizeY;
        var buildCost = buildingCounts.Select(c => new ItemAmount(c.ItemId, c.Name, c.Count)).ToList();

        var main = outputs.FirstOrDefault();
        var scores = main is null
            ? new Scores(null, null, null, null, null)
            : new Scores(
                main.Item,
                main.PerMinute,
                width * height > 0 ? Round(main.PerMinute * 100.0 / (width * height)) : null,
                Round(powerWatts / 1000.0 / main.PerMinute),
                Round(bp.Buildings.Count / main.PerMinute));

        return new BlueprintReport
        {
            Name = bp.Header.ShortDescription,
            Description = bp.Header.Description,
            GameVersion = bp.Header.GameVersion,
            Width = width,
            Height = height,
            Buildings = buildingCounts,
            Recipes = [.. runs.OrderBy(r => r.Recipe, StringComparer.Ordinal).ThenBy(r => r.Machine, StringComparer.Ordinal)],
            Outputs = outputs,
            Inputs = inputs,
            Internal = internalFlows,
            PowerMW = Round(powerWatts / 1e6),
            GenerationMW = Round(generationWatts / 1e6),
            BuildCost = buildCost,
            FoundationCells = bp.Reform.Rects.Sum(r => r.Width * r.Height),
            Scores = scores,
            Notes = notes,
        };
    }

    /// <summary>The model's building, or the item's when a blueprint's model index is not one the game lists.</summary>
    public static Building? FindBuilding(GameData data, int modelIndex, int itemId)
    {
        if (data.BuildingsByModel.TryGetValue(modelIndex, out var byModel))
        {
            return byModel;
        }
        return data.BuildingsByItem[itemId].FirstOrDefault();
    }

    /// <summary>Items per minute one unstacked belt of the blueprint's fastest kind carries; null without belts.</summary>
    private static double? BeltCapacityPerMinute(Blueprint bp, GameData data)
    {
        var speeds = bp.Buildings
            .Select(b => FindBuilding(data, b.ModelIndex, b.ItemId)?.Belt?.Speed)
            .Where(s => s is not null)
            .ToList();
        return speeds.Count == 0 ? null : speeds.Max()!.Value * 6 * 60;
    }

    private static double Round(double value)
    {
        return Math.Round(value, 3);
    }
}
