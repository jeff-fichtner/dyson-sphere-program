using Dsp.Core.Analysis;
using Dsp.Core.Game;
using Dsp.Core.Saves;

namespace Dsp.Core.Planning;

/// <summary>One research still to do, with what it costs from where the save stands.</summary>
public sealed record ResearchStep
{
    public required int Id { get; init; }
    public required string Name { get; init; }

    /// <summary>Matrices (or items, for early research) still to feed it.</summary>
    public required List<ItemAmount> Cost { get; init; }

    public required long HashRemaining { get; init; }

    /// <summary>Started in the save: some of its hashes are done.</summary>
    public required bool Started { get; init; }

    /// <summary>The recipes it unlocks that the target needs.</summary>
    public required List<string> UnlocksNeeded { get; init; }
}

public sealed record ResearchPlan
{
    /// <summary>Research to do, each after everything it requires.</summary>
    public required List<ResearchStep> Steps { get; init; }

    /// <summary>Everything the steps still cost, added up.</summary>
    public required List<ItemAmount> TotalCost { get; init; }

    public required List<string> Notes { get; init; }
}

/// <summary>
/// The research a save still needs to make something from raw materials: every recipe a plan for it
/// uses (with the first machine of each kind) and the recipes that make those machines, the research
/// that unlocks each, and everything that research requires, less what the save has done.
/// </summary>
public static class ResearchPath
{
    /// <summary>The first machine of each kind: what a run unlocks first.</summary>
    public static readonly IReadOnlyDictionary<RecipeType, int> FirstMachines = new Dictionary<RecipeType, int>
    {
        [RecipeType.Smelt] = 2302,
        [RecipeType.Assemble] = 2303,
        [RecipeType.Chemical] = 2309,
        [RecipeType.Refine] = 2308,
        [RecipeType.Particle] = 2310,
        [RecipeType.Research] = 2901,
        [RecipeType.Fractionate] = 2314,
    };

    /// <summary>The research needed to make an item from raw materials.</summary>
    public static ResearchPlan ToMake(GameData data, int itemId, IReadOnlyDictionary<int, ResearchState>? save)
    {
        var planner = new ProductionPlanner(data);
        var plan = planner.Make([new PlanTarget(itemId, 60)], new PlanOptions { MachineFor = FirstMachines.ToDictionary(p => p.Key, p => p.Value) });
        var recipes = new HashSet<int>(plan.Steps.Select(s => s.RecipeId));
        foreach (var machine in plan.Steps.Select(s => s.MachineItemId).Distinct())
        {
            if (planner.RecipeFor(machine, new PlanOptions()) is { } recipe)
            {
                recipes.Add(recipe.Id);
            }
        }
        var targets = recipes
            .Select(r => data.RecipesById[r])
            .Where(r => r.UnlockedBy is not null)
            .GroupBy(r => r.UnlockedBy!.Value)
            .ToDictionary(g => g.Key, g => g.Select(r => r.Name).Order(StringComparer.Ordinal).ToList());
        return Order(data, targets, save, plan.Notes);
    }

    /// <summary>The research needed to finish one research.</summary>
    public static ResearchPlan ToFinish(GameData data, int techId, IReadOnlyDictionary<int, ResearchState>? save)
    {
        return Order(data, new Dictionary<int, List<string>> { [techId] = [] }, save, []);
    }

    private static ResearchPlan Order(GameData data, Dictionary<int, List<string>> targets, IReadOnlyDictionary<int, ResearchState>? save, List<string> planNotes)
    {
        var notes = new List<string>(planNotes);
        var ordered = new List<int>();
        var seen = new HashSet<int>();

        bool Done(int id)
        {
            return save is not null && save.TryGetValue(id, out var s) && s.Unlocked;
        }

        void Visit(int id)
        {
            if (!seen.Add(id) || Done(id))
            {
                return;
            }
            if (!data.TechsById.TryGetValue(id, out var tech))
            {
                notes.Add($"Research {id} is not in the game's data");
                return;
            }
            foreach (var pre in tech.PreTechs.Concat(tech.PreTechsImplicit))
            {
                Visit(pre);
            }
            ordered.Add(id);
        }

        foreach (var target in targets.Keys.Order())
        {
            Visit(target);
        }

        var steps = ordered.Select(id =>
        {
            var tech = data.TechsById[id];
            var state = save?.GetValueOrDefault(id);
            var needed = state?.HashNeeded ?? tech.HashNeeded;
            var remaining = Math.Max(0, needed - (state?.HashUploaded ?? 0));
            return new ResearchStep
            {
                Id = id,
                Name = tech.Name,
                Cost = tech.Cost.Select(c => new ItemAmount(c.Item, data.ItemName(c.Item), (int)(c.Count * remaining / 3600))).ToList(),
                HashRemaining = remaining,
                Started = state is { HashUploaded: > 0 },
                UnlocksNeeded = targets.GetValueOrDefault(id) ?? [],
            };
        }).ToList();
        var total = steps
            .SelectMany(s => s.Cost)
            .GroupBy(c => (c.ItemId, c.Item))
            .Select(g => new ItemAmount(g.Key.ItemId, g.Key.Item, g.Sum(c => c.Count)))
            .OrderBy(c => c.ItemId)
            .ToList();
        return new ResearchPlan { Steps = steps, TotalCost = total, Notes = notes };
    }
}
