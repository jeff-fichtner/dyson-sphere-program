using Dsp.Core.Analysis;
using Dsp.Core.Blueprints;
using Dsp.Core.Game;

namespace Dsp.Core.Builder;

public sealed record RetargetRequest
{
    /// <summary>The recipe the machines are to run.</summary>
    public required int RecipeId { get; init; }

    /// <summary>
    /// The recipe to replace. Null replaces every machine of the new recipe's kind when they run at
    /// most one recipe between them (machines with no recipe set count too).
    /// </summary>
    public int? FromRecipeId { get; init; }

    /// <summary>A building of the same kind to put in their place (for example Mk.III for Mk.II); null keeps them.</summary>
    public int? MachineItemId { get; init; }

    /// <summary>The new blueprint's name; null names it after the recipe and the source.</summary>
    public string? Name { get; init; }
}

public sealed record RetargetResult
{
    /// <summary>The new blueprint; null when the change was refused.</summary>
    public Blueprint? Blueprint { get; init; }

    public BlueprintReport? Report { get; init; }

    /// <summary>What was changed, in plain words.</summary>
    public required List<string> Changes { get; init; }

    /// <summary>Things the new blueprint may need done by hand in the game.</summary>
    public required List<string> Warnings { get; init; }

    /// <summary>Why the change can't be made; a refused change has no blueprint.</summary>
    public required List<string> Refusals { get; init; }
}

/// <summary>
/// Makes a new blueprint from an existing one with its machines set to another recipe: the
/// recipe on each machine, sorter filters moved from the old recipe's items to the new one's, the
/// icons, the name and description, and optionally a machine of another tier in each place.
/// </summary>
public static class BlueprintRetarget
{
    public static RetargetResult Retarget(Blueprint source, GameData data, RetargetRequest request, DateTime now)
    {
        var changes = new List<string>();
        var warnings = new List<string>();
        var refusals = new List<string>();

        if (!data.RecipesById.TryGetValue(request.RecipeId, out var recipe))
        {
            return Refused($"Recipe {request.RecipeId} is not in the game's data");
        }
        Recipe? from = null;
        if (request.FromRecipeId is { } fromId && !data.RecipesById.TryGetValue(fromId, out from))
        {
            return Refused($"Recipe {fromId} is not in the game's data");
        }

        var bp = BlueprintCodec.Parse(BlueprintCodec.Write(source));
        var kind = RecipeTypes.MachineKind(recipe.Type);
        var machines = bp.Buildings
            .Select(b => (Building: b, Info: BlueprintAnalysis.FindBuilding(data, b.ModelIndex, b.ItemId)))
            .Where(x => x.Info is not null && Runs(x.Info) == recipe.Type)
            .ToList();
        if (machines.Count == 0)
        {
            return Refused($"\"{source.Header.ShortDescription}\" has no {kind} to run {recipe.Name}");
        }
        if (from is null)
        {
            var running = machines.Select(m => m.Building.RecipeId).Where(r => r > 0).Distinct().ToList();
            if (running.Count > 1)
            {
                return Refused($"Its {kind}s run {string.Join(" and ", running.Select(data.RecipeName))}; say which recipe to replace");
            }
            if (running.Count == 1)
            {
                from = data.RecipesById.GetValueOrDefault(running[0]);
            }
        }
        else
        {
            machines = machines.Where(m => m.Building.RecipeId == from.Id).ToList();
            if (machines.Count == 0)
            {
                return Refused($"No {kind} in \"{source.Header.ShortDescription}\" runs {from.Name}");
            }
        }

        Building? replacement = null;
        if (request.MachineItemId is { } machineItem)
        {
            replacement = data.BuildingsByItem[machineItem].FirstOrDefault();
            if (replacement is null)
            {
                return Refused($"{data.ItemName(machineItem)} is not a building");
            }
            if (Runs(replacement) != recipe.Type)
            {
                return Refused($"{replacement.Name} can't run {recipe.Name} (it needs {RecipeTypes.AMachineKind(recipe.Type)})");
            }
        }

        foreach (var (building, _) in machines)
        {
            building.RecipeId = recipe.Id;
            if (replacement is not null)
            {
                building.ItemId = (short)replacement.ItemId;
                building.ModelIndex = (short)replacement.ModelIndex;
            }
        }
        var machineNames = machines.GroupBy(m => m.Info!.Name).Select(g => $"{g.Count()} × {g.Key}");
        changes.Add(from is null
            ? $"Set {string.Join(", ", machineNames)} to {recipe.Name}"
            : $"Changed {string.Join(", ", machineNames)} from {from.Name} to {recipe.Name}");
        if (replacement is not null)
        {
            changes.Add($"Put {replacement.Name} in each of their places");
        }

        MapFilters(bp, data, from, recipe, changes, warnings);

        if (from is not null && recipe.Inputs.Count > from.Inputs.Count)
        {
            warnings.Add($"{recipe.Name} takes {recipe.Inputs.Count} inputs and the layout was fed {from.Inputs.Count} for {from.Name}; the extra ones need a way in");
        }
        if (from is not null && recipe.Outputs.Count > from.Outputs.Count)
        {
            warnings.Add($"{recipe.Name} makes {recipe.Outputs.Count} products and the layout took {from.Outputs.Count} out; the extra ones need a way out or the machines stop");
        }
        if (from is null)
        {
            warnings.Add("The machines had no recipe set, so which belts carry which inputs and outputs is not known; check the feed in the game");
        }
        var stations = bp.Buildings
            .Select(b => BlueprintAnalysis.FindBuilding(data, b.ModelIndex, b.ItemId))
            .Where(b => b is not null && b.Name.Contains("Logistics", StringComparison.Ordinal))
            .Select(b => b!.Name)
            .Distinct()
            .ToList();
        if (stations.Count > 0)
        {
            warnings.Add($"{string.Join(" and ", stations)} keep the item settings they had; set their slots for {recipe.Name} in the game");
        }

        var oldMain = from?.Outputs.FirstOrDefault()?.Item;
        var newMain = recipe.Outputs[0].Item;
        var icons = bp.Header.Icons.ToArray();
        if (oldMain is not null && icons.Contains(oldMain.Value))
        {
            icons = icons.Select(i => i == oldMain.Value ? newMain : i).ToArray();
        }
        else
        {
            icons = [newMain, 0, 0, 0, 0];
            bp.Header.Layout = 10;
        }
        bp.Header.Icons = icons;
        bp.Header.ShortDescription = request.Name ?? $"{recipe.Name} ({source.Header.ShortDescription})";
        bp.Header.Description = $"{recipe.Name} on the layout of \"{source.Header.ShortDescription}\".";
        bp.Header.Time = now;
        bp.Header.GameVersion = data.GameVersion;

        return new RetargetResult
        {
            Blueprint = bp,
            Report = BlueprintAnalysis.Analyze(bp, data),
            Changes = changes,
            Warnings = warnings,
            Refusals = refusals,
        };

        RetargetResult Refused(string reason)
        {
            return new RetargetResult { Changes = [], Warnings = [], Refusals = [reason] };
        }
    }

    private static RecipeType Runs(Building building)
    {
        return building.Assembler?.RecipeType ?? (building.Lab is not null ? RecipeType.Research : RecipeType.None);
    }

    /// <summary>
    /// Sorter filters set to the old recipe's items move to the new recipe's, input to input and
    /// output to output in order; one with no counterpart stays and is warned about.
    /// </summary>
    private static void MapFilters(Blueprint bp, GameData data, Recipe? from, Recipe to, List<string> changes, List<string> warnings)
    {
        if (from is null)
        {
            var filtered = bp.Buildings.Count(b => b.FilterId > 0 && BlueprintBuilding.HasTwoEnds(b.ItemId));
            if (filtered > 0)
            {
                warnings.Add($"{filtered} sorter(s) have filters, and with no recipe before there is no telling which to move; check them in the game");
            }
            return;
        }
        var map = new Dictionary<int, int>();
        for (var i = 0; i < from.Inputs.Count && i < to.Inputs.Count; i++)
        {
            map.TryAdd(from.Inputs[i].Item, to.Inputs[i].Item);
        }
        for (var i = 0; i < from.Outputs.Count && i < to.Outputs.Count; i++)
        {
            map.TryAdd(from.Outputs[i].Item, to.Outputs[i].Item);
        }
        var moved = new Dictionary<(int From, int To), int>();
        var stranded = new Dictionary<int, int>();
        foreach (var sorter in bp.Buildings.Where(b => b.FilterId > 0 && BlueprintBuilding.HasTwoEnds(b.ItemId)))
        {
            if (map.TryGetValue(sorter.FilterId, out var target))
            {
                moved[(sorter.FilterId, target)] = moved.GetValueOrDefault((sorter.FilterId, target)) + 1;
                sorter.FilterId = target;
            }
            else if (from.Inputs.Concat(from.Outputs).Any(c => c.Item == sorter.FilterId))
            {
                stranded[sorter.FilterId] = stranded.GetValueOrDefault(sorter.FilterId) + 1;
            }
        }
        foreach (var ((oldItem, newItem), count) in moved.Where(m => m.Key.From != m.Key.To))
        {
            changes.Add($"Moved {count} sorter filter(s) from {data.ItemName(oldItem)} to {data.ItemName(newItem)}");
        }
        foreach (var (item, count) in stranded)
        {
            warnings.Add($"{count} sorter(s) still filter {data.ItemName(item)}, which {to.Name} doesn't use");
        }
    }
}
