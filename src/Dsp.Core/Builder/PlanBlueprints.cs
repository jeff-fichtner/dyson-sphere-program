using Dsp.Core.Analysis;
using Dsp.Core.Blueprints;
using Dsp.Core.Game;
using Dsp.Core.Planning;

namespace Dsp.Core.Builder;

/// <summary>A blueprint that may serve as a template, with where it came from.</summary>
public sealed record BlueprintTemplate(string Path, Blueprint Blueprint);

/// <summary>The blueprint made for one step of a plan, or why none could be.</summary>
public sealed record StepBlueprint
{
    public required string Item { get; init; }
    public required string Recipe { get; init; }
    public required string Machine { get; init; }

    /// <summary>Machines the plan needs for the step.</summary>
    public required int MachinesNeeded { get; init; }

    /// <summary>The template used; null when no template fits.</summary>
    public string? From { get; init; }

    public Blueprint? Blueprint { get; init; }

    /// <summary>Machines in the blueprint made: rows × machines per row, at least what the plan needs.</summary>
    public int? Machines { get; init; }

    public BlueprintReport? Report { get; init; }
    public required List<string> Changes { get; init; }
    public required List<string> Warnings { get; init; }

    /// <summary>Other templates that fit, best first.</summary>
    public required List<string> Alternatives { get; init; }

    public string? Problem { get; init; }
}

/// <summary>
/// For each step of a plan, finds the templates whose machines all run that kind of recipe,
/// stretches each to the machines the step needs, sets the step's recipe and machine, and keeps the
/// best: fewest warnings, then one already on the recipe, then least stretching, then no change of
/// machine tier.
/// </summary>
public static class PlanBlueprints
{
    public static List<StepBlueprint> ForPlan(Plan plan, GameData data, IReadOnlyList<BlueprintTemplate> templates, DateTime now)
    {
        var shapes = templates
            .Select(t => (Template: t, Shape: Shape(t.Blueprint, data)))
            .Where(x => x.Shape is not null)
            .ToList();
        var results = new List<StepBlueprint>();
        foreach (var step in plan.Steps)
        {
            var recipe = data.RecipesById[step.RecipeId];
            var basics = new StepBlueprint
            {
                Item = step.Item,
                Recipe = step.Recipe,
                Machine = step.Machine,
                MachinesNeeded = step.MachinesToBuild,
                Changes = [],
                Warnings = [],
                Alternatives = [],
            };
            if (recipe.Type == RecipeType.Fractionate)
            {
                results.Add(basics with { Problem = "Fractionators aren't built from templates yet" });
                continue;
            }
            var fits = new List<(StepBlueprint Result, int Warnings, int OtherRecipe, int Stretching, int OtherTier)>();
            foreach (var (template, shape) in shapes.Where(s => s.Shape!.Kind == recipe.Type))
            {
                var perRow = (int)Math.Ceiling(step.MachinesToBuild / (double)shape!.Rows);
                var stretched = BlueprintStretch.Stretch(template.Blueprint, data, perRow, null, now);
                if (stretched.Blueprint is null)
                {
                    continue;
                }
                var name = $"{step.Item} {shape.Rows * perRow} ({template.Blueprint.Header.ShortDescription})";
                var retargeted = BlueprintRetarget.Retarget(stretched.Blueprint, data, new RetargetRequest
                {
                    RecipeId = recipe.Id,
                    MachineItemId = step.MachineItemId,
                    Name = name,
                }, now);
                if (retargeted.Blueprint is null)
                {
                    continue;
                }
                var result = basics with
                {
                    From = template.Path,
                    Blueprint = retargeted.Blueprint,
                    Machines = shape.Rows * perRow,
                    Report = retargeted.Report,
                    Changes = [.. stretched.Changes, .. retargeted.Changes],
                    Warnings = [.. stretched.Warnings, .. retargeted.Warnings],
                };
                fits.Add((result, result.Warnings.Count, shape.RecipeIds.Contains(recipe.Id) ? 0 : 1, Math.Abs(shape.PerRow - perRow), shape.MachineItemId == step.MachineItemId ? 0 : 1));
            }
            if (fits.Count == 0)
            {
                results.Add(basics with { Problem = $"No stretchable blueprint has only {RecipeTypes.MachineKind(recipe.Type)}s in rows" });
                continue;
            }
            var ranked = fits
                .OrderBy(f => f.Warnings)
                .ThenBy(f => f.OtherRecipe)
                .ThenBy(f => f.Stretching)
                .ThenBy(f => f.OtherTier)
                .ThenBy(f => f.Result.From, StringComparer.Ordinal)
                .Select(f => f.Result)
                .ToList();
            var best = ranked[0];
            var noteSpray = plan.Proliferator is not null
                ? ["The plan sprays proliferator; the blueprint's rates are shown without it"]
                : new List<string>();
            results.Add(best with
            {
                Warnings = [.. best.Warnings, .. noteSpray],
                Alternatives = ranked.Skip(1).Select(r => r.From!).Distinct().ToList(),
            });
        }
        return results;
    }

    private sealed record TemplateShape(RecipeType Kind, int Rows, int PerRow, int MachineItemId, HashSet<int> RecipeIds);

    /// <summary>The kind of recipe a template's machines all run, and its rows; null when it has none or several kinds.</summary>
    private static TemplateShape? Shape(Blueprint bp, GameData data)
    {
        var machines = bp.Buildings
            .Select(b => (Building: b, Info: BlueprintAnalysis.FindBuilding(data, b.ModelIndex, b.ItemId)))
            .Where(x => x.Info is { } i && (i.Assembler is not null || i.Lab is not null))
            .ToList();
        if (machines.Count == 0)
        {
            return null;
        }
        var kinds = machines.Select(m => m.Info!.Assembler?.RecipeType ?? RecipeType.Research).Distinct().ToList();
        if (kinds.Count != 1)
        {
            return null;
        }
        var rows = machines.Select(m => MathF.Round(m.Building.Y, 2)).Distinct().Count();
        return new TemplateShape(kinds[0], rows, machines.Count / rows, machines[0].Building.ItemId, machines.Select(m => m.Building.RecipeId).Where(r => r > 0).ToHashSet());
    }
}
