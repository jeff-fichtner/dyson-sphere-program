using Dsp.Core.Analysis;
using Dsp.Core.Game;

namespace Dsp.Core.Planning;

public sealed record PlanTarget(int ItemId, double PerMinute);

public sealed record PlanOptions
{
    /// <summary>The recipe to use for an item, by item id, in place of its usual one.</summary>
    public Dictionary<int, int> RecipeFor { get; init; } = [];

    /// <summary>Items to take as inputs rather than make (for example hydrogen from a gas giant).</summary>
    public HashSet<int> Raw { get; init; } = [];

    /// <summary>The building to use for a recipe type, by building item id, in place of the default.</summary>
    public Dictionary<RecipeType, int> MachineFor { get; init; } = [];
}

/// <summary>One recipe in a plan: how often it runs, on how many machines, and what it makes.</summary>
public sealed record PlanStep
{
    public required int ItemId { get; init; }
    public required string Item { get; init; }
    public required int RecipeId { get; init; }
    public required string Recipe { get; init; }
    public required string Machine { get; init; }

    /// <summary>Machines needed at full speed, exactly.</summary>
    public required double Machines { get; init; }

    /// <summary>Machines to build: the exact count rounded up.</summary>
    public required int MachinesToBuild { get; init; }

    public required double CyclesPerMinute { get; init; }
    public required List<Rate> Makes { get; init; }
    public required List<Rate> Uses { get; init; }
    public required double PowerMW { get; init; }
    public string? UnlockedBy { get; init; }
}

public sealed record Plan
{
    public required List<Rate> Targets { get; init; }
    public required List<PlanStep> Steps { get; init; }

    /// <summary>What the plan takes in per minute: ores, oil, water, and anything marked raw.</summary>
    public required List<Rate> RawInputs { get; init; }

    /// <summary>By-products made beyond what the plan uses, per minute.</summary>
    public required List<Rate> Surplus { get; init; }

    public required List<ItemAmount> Machines { get; init; }

    /// <summary>Power with every machine working at the exact count, in megawatts.</summary>
    public required double PowerMW { get; init; }

    /// <summary>Research the plan's recipes need, by name.</summary>
    public required List<string> Research { get; init; }

    public required List<string> Notes { get; init; }
}

/// <summary>
/// Works out production from the game's recipes: for target rates, which recipes to run, on how
/// many machines, what goes in raw, and what is left over. Several targets are planned together,
/// so they share intermediate products, and by-products count against what else is needed.
/// </summary>
public sealed class ProductionPlanner(GameData data)
{
    /// <summary>The machine used for each recipe type unless a plan names another.</summary>
    public static readonly IReadOnlyDictionary<RecipeType, int> DefaultMachines = new Dictionary<RecipeType, int>
    {
        [RecipeType.Smelt] = 2315,
        [RecipeType.Assemble] = 2305,
        [RecipeType.Chemical] = 2309,
        [RecipeType.Refine] = 2308,
        [RecipeType.Particle] = 2310,
        [RecipeType.Research] = 2901,
        [RecipeType.Fractionate] = 2314,
    };

    /// <summary>
    /// What one fractionator makes per minute fed by a full Mk.III belt, unstacked: 1,800 items a
    /// minute pass through and 1% of them convert.
    /// </summary>
    public const double FractionatorPerMinute = 18;

    public Plan Make(IReadOnlyList<PlanTarget> targets, PlanOptions? options = null)
    {
        options ??= new PlanOptions();
        var notes = new List<string>();
        foreach (var target in targets)
        {
            if (!data.ItemsById.ContainsKey(target.ItemId))
            {
                throw new PlanException($"Item {target.ItemId} is not in the game's data");
            }
            if (target.PerMinute <= 0)
            {
                throw new PlanException($"{data.ItemName(target.ItemId)}: a target rate must be above zero");
            }
        }
        foreach (var (item, recipeId) in options.RecipeFor)
        {
            if (!data.RecipesById.TryGetValue(recipeId, out var recipe))
            {
                throw new PlanException($"Recipe {recipeId} is not in the game's data");
            }
            if (!recipe.Outputs.Any(o => o.Item == item))
            {
                throw new PlanException($"{recipe.Name} does not make {data.ItemName(item)}");
            }
        }

        var chosen = new Dictionary<int, Recipe?>();
        var order = Order(targets.Select(t => t.ItemId), options, chosen, notes);

        var demand = new Dictionary<int, double>();
        foreach (var target in targets)
        {
            demand[target.ItemId] = demand.GetValueOrDefault(target.ItemId) + target.PerMinute;
        }
        var supply = new Dictionary<int, double>();
        var raw = new Dictionary<int, double>();
        var steps = new List<PlanStep>();
        var machines = new Dictionary<int, int>();
        var research = new SortedSet<string>(StringComparer.Ordinal);
        var fractionating = false;

        foreach (var item in order)
        {
            var net = demand.GetValueOrDefault(item) - supply.GetValueOrDefault(item);
            if (net <= 1e-9)
            {
                continue;
            }
            var recipe = chosen[item];
            if (recipe is null)
            {
                raw[item] = raw.GetValueOrDefault(item) + net;
                supply[item] = supply.GetValueOrDefault(item) + net;
                continue;
            }
            var building = Machine(recipe.Type, options);
            var made = recipe.Outputs.First(o => o.Item == item).Count;
            double cycles;
            double machineCount;
            List<Rate> makes;
            List<Rate> uses;
            if (recipe.Type == RecipeType.Fractionate)
            {
                fractionating = true;
                cycles = net / made;
                machineCount = net / FractionatorPerMinute;
                makes = [new Rate(item, data.ItemName(item), Round(net))];
                var feed = recipe.Inputs[0];
                uses = [new Rate(feed.Item, data.ItemName(feed.Item), Round(net))];
                supply[item] = supply.GetValueOrDefault(item) + net;
                demand[feed.Item] = demand.GetValueOrDefault(feed.Item) + net;
            }
            else
            {
                cycles = net / made;
                var speed = building.Assembler?.Speed ?? building.Lab?.AssembleSpeed
                    ?? throw new PlanException($"{building.Name} doesn't run recipes");
                machineCount = cycles / (speed * 3600.0 / recipe.TimeSpend);
                makes = recipe.Outputs.Select(o => new Rate(o.Item, data.ItemName(o.Item), Round(o.Count * cycles))).ToList();
                uses = recipe.Inputs.Select(i => new Rate(i.Item, data.ItemName(i.Item), Round(i.Count * cycles))).ToList();
                foreach (var output in recipe.Outputs)
                {
                    supply[output.Item] = supply.GetValueOrDefault(output.Item) + (output.Count * cycles);
                }
                foreach (var input in recipe.Inputs)
                {
                    demand[input.Item] = demand.GetValueOrDefault(input.Item) + (input.Count * cycles);
                }
            }
            var toBuild = (int)Math.Ceiling(machineCount - 1e-9);
            machines[building.ItemId] = machines.GetValueOrDefault(building.ItemId) + toBuild;
            string? unlockedBy = null;
            if (recipe.UnlockedBy is { } techId && data.TechsById.TryGetValue(techId, out var tech))
            {
                unlockedBy = tech.Name;
                research.Add(tech.Name);
            }
            steps.Add(new PlanStep
            {
                ItemId = item,
                Item = data.ItemName(item),
                RecipeId = recipe.Id,
                Recipe = recipe.Name,
                Machine = building.Name,
                Machines = Round(machineCount),
                MachinesToBuild = toBuild,
                CyclesPerMinute = Round(cycles),
                Makes = makes,
                Uses = uses,
                PowerMW = Round((building.Power?.WorkWatts ?? 0) * machineCount / 1e6),
                UnlockedBy = unlockedBy,
            });
        }

        var surplus = supply
            .Select(s => (Item: s.Key, Extra: s.Value - demand.GetValueOrDefault(s.Key)))
            .Where(s => s.Extra > 1e-6)
            .Select(s => new Rate(s.Item, data.ItemName(s.Item), Round(s.Extra)))
            .OrderByDescending(r => r.PerMinute)
            .ToList();
        if (fractionating)
        {
            notes.Add($"Fractionators are counted at {FractionatorPerMinute}/min each: a full Mk.III belt through each, unstacked. Stacked belts carry up to four times as much.");
        }

        return new Plan
        {
            Targets = targets.Select(t => new Rate(t.ItemId, data.ItemName(t.ItemId), t.PerMinute)).ToList(),
            Steps = steps,
            RawInputs = raw.Select(r => new Rate(r.Key, data.ItemName(r.Key), Round(r.Value))).OrderByDescending(r => r.PerMinute).ToList(),
            Surplus = surplus,
            Machines = machines.Select(m => new ItemAmount(m.Key, data.ItemName(m.Key), m.Value)).OrderByDescending(m => m.Count).ToList(),
            PowerMW = Round(steps.Sum(s => s.PowerMW)),
            Research = [.. research],
            Notes = notes,
        };
    }

    /// <summary>
    /// The recipe the planner uses for an item, or null when the item is taken raw:
    /// <list type="bullet">
    /// <item>the recipe the options name, or raw when they mark it raw;</item>
    /// <item>raw for mined resources (ores, stone, water, crude oil and the rare veins);</item>
    /// <item>otherwise the game's own rule (the recipe listing the item earliest among its products,
    /// first in the game's table), among recipes that aren't alternatives picked by name and don't
    /// use the item they make (reformed refinement uses refined oil to make more);</item>
    /// <item>for an item with only such alternatives: raw when it can be mined (hydrogen from a gas
    /// giant), else the game's rule among them (refined oil from plasma refining).</item>
    /// </list>
    /// </summary>
    public Recipe? RecipeFor(int item, PlanOptions options)
    {
        if (options.Raw.Contains(item))
        {
            return null;
        }
        if (options.RecipeFor.TryGetValue(item, out var id))
        {
            return data.RecipesById[id];
        }
        var info = data.ItemsById[item];
        if (info.Type == "Resource")
        {
            return null;
        }
        var candidates = data.Recipes
            .Where(r => r.Type is not (RecipeType.Exchange or RecipeType.PhotonStore or RecipeType.None))
            .Where(r => !r.Inputs.Any(i => i.Item == item))
            .Select(r => (Recipe: r, Index: r.Outputs.FindIndex(o => o.Item == item)))
            .Where(x => x.Index >= 0)
            .ToList();
        var usual = candidates.Where(x => !x.Recipe.Explicit).ToList();
        if (usual.Count == 0 && info.MiningFrom is not null)
        {
            return null;
        }
        return (usual.Count > 0 ? usual : candidates)
            .OrderBy(x => x.Index)
            .Select(x => x.Recipe)
            .FirstOrDefault();
    }

    private Building Machine(RecipeType type, PlanOptions options)
    {
        if (!options.MachineFor.TryGetValue(type, out var itemId) && !DefaultMachines.TryGetValue(type, out itemId))
        {
            throw new PlanException($"No machine is set for {type} recipes");
        }
        var building = data.BuildingsByItem[itemId].FirstOrDefault()
            ?? throw new PlanException($"{data.ItemName(itemId)} is not a building");
        var runs = building.Assembler?.RecipeType ?? building.Fractionator?.RecipeType ?? (building.Lab is not null ? RecipeType.Research : RecipeType.None);
        if (runs != type)
        {
            throw new PlanException($"{building.Name} can't run {type} recipes (it needs {RecipeTypes.AMachineKind(type)})");
        }
        return building;
    }

    /// <summary>
    /// Items in an order where each comes before what it is made from, and before the by-products
    /// of its recipe, so by-products are counted before their own recipes are sized.
    /// </summary>
    private List<int> Order(IEnumerable<int> targets, PlanOptions options, Dictionary<int, Recipe?> chosen, List<string> notes)
    {
        var postOrder = new List<int>();
        var done = new HashSet<int>();

        // The items being visited, each with whether it was reached as a by-product.
        var path = new List<(int Item, bool ByProduct)>();

        void Visit(int item, bool asByProduct)
        {
            if (done.Contains(item))
            {
                return;
            }
            var onPath = path.FindIndex(p => p.Item == item);
            if (onPath >= 0)
            {
                // A loop made only of inputs means the item is made from itself: take it as an input.
                // A loop through a by-product only orders the work, so it is left out.
                var throughInputsOnly = !asByProduct && path.Skip(onPath + 1).All(p => !p.ByProduct);
                if (throughInputsOnly && chosen.GetValueOrDefault(item) is not null)
                {
                    chosen[item] = null;
                    notes.Add($"{data.ItemName(item)} is made from itself through its own inputs, so it is taken as an input here");
                }
                return;
            }
            path.Add((item, asByProduct));
            if (!chosen.ContainsKey(item))
            {
                chosen[item] = RecipeFor(item, options);
            }
            if (chosen[item] is { } recipe)
            {
                foreach (var input in recipe.Inputs)
                {
                    Visit(input.Item, asByProduct: false);
                }
                foreach (var output in recipe.Outputs.Where(o => o.Item != item))
                {
                    Visit(output.Item, asByProduct: true);
                }
            }
            path.RemoveAt(path.Count - 1);
            done.Add(item);
            postOrder.Add(item);
        }

        foreach (var target in targets)
        {
            Visit(target, asByProduct: false);
        }
        postOrder.Reverse();
        return postOrder;
    }

    private static double Round(double value)
    {
        return Math.Round(value, 3);
    }
}

public sealed class PlanException(string message) : Exception(message);
