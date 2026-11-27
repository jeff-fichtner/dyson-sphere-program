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

    /// <summary>A proliferator sprayed on every recipe's inputs; null sprays nothing.</summary>
    public ProliferatorUse? Proliferator { get; init; }

    /// <summary>
    /// The recipes a save has unlocked: the plan uses only these, and the best machine of each kind
    /// they can build. Null plans with the whole game.
    /// </summary>
    public IReadOnlySet<int>? Unlocked { get; init; }
}

/// <summary>The proliferator a plan sprays and how much of it the plan uses.</summary>
public sealed record ProliferatorSummary(string Item, string Mode, double PerMinute, double SprayedPerMinute);

/// <summary>One recipe in a plan: how often it runs, on how many machines, and what it makes.</summary>
public sealed record PlanStep
{
    public required int ItemId { get; init; }
    public required string Item { get; init; }
    public required int RecipeId { get; init; }
    public required string Recipe { get; init; }
    public required string Machine { get; init; }

    /// <summary>The item that places the machine.</summary>
    public required int MachineItemId { get; init; }

    /// <summary>Machines needed at full speed, exactly.</summary>
    public required double Machines { get; init; }

    /// <summary>Machines to build: the exact count rounded up.</summary>
    public required int MachinesToBuild { get; init; }

    public required double CyclesPerMinute { get; init; }
    public required List<Rate> Makes { get; init; }
    public required List<Rate> Uses { get; init; }
    public required double PowerMW { get; init; }
    public string? UnlockedBy { get; init; }

    /// <summary>What spraying the inputs does here ("extra products +25%", "speed +100%"); null when nothing is sprayed.</summary>
    public string? Proliferated { get; init; }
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

    /// <summary>The proliferator sprayed and how much the plan uses, its own production included; null when none.</summary>
    public ProliferatorSummary? Proliferator { get; init; }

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
        if (options.Proliferator is { } spray
            && (!data.ItemsById.TryGetValue(spray.ItemId, out var sprayItem) || !Proliferation.IsProliferator(sprayItem)))
        {
            throw new PlanException($"{data.ItemName(spray.ItemId)} is not a proliferator");
        }
        if (options.Unlocked is { } unlocked)
        {
            foreach (var recipeId in options.RecipeFor.Values.Where(r => !unlocked.Contains(r)))
            {
                throw new PlanException($"{data.RecipeName(recipeId)} isn't unlocked in this save");
            }
            foreach (var machine in options.MachineFor.Values.Where(m => !CanBuild(m, unlocked)))
            {
                throw new PlanException($"{data.ItemName(machine)} isn't unlocked in this save");
            }
        }
        if (options.Proliferator is null)
        {
            return PlanOnce(targets, options, 0).Plan;
        }

        // The plan's own proliferator use depends on the plan, which depends on how much
        // proliferator it makes: plan with a guess, take what the steps spray, and repeat until it
        // settles (each round changes it by the small share one spray covers).
        var proliferator = 0.0;
        for (var round = 0; round < 50; round++)
        {
            var (plan, used) = PlanOnce(targets, options, proliferator);
            if (Math.Abs(used - proliferator) < 1e-6)
            {
                return plan;
            }
            proliferator = used;
        }
        throw new PlanException("The plan's proliferator use did not settle; plan it without proliferator, or with it taken raw");
    }

    private (Plan Plan, double ProliferatorUsed) PlanOnce(IReadOnlyList<PlanTarget> targets, PlanOptions options, double proliferatorDemand)
    {
        var notes = new List<string>();
        var spray = options.Proliferator;
        var sprayItem = spray is null ? null : data.ItemsById[spray.ItemId];
        var roots = targets.Select(t => t.ItemId).ToList();
        if (spray is not null)
        {
            roots.Add(spray.ItemId);
        }
        var chosen = new Dictionary<int, Recipe?>();
        var order = Order(roots, options, chosen, notes);

        var demand = new Dictionary<int, double>();
        foreach (var target in targets)
        {
            demand[target.ItemId] = demand.GetValueOrDefault(target.ItemId) + target.PerMinute;
        }
        if (spray is not null)
        {
            demand[spray.ItemId] = demand.GetValueOrDefault(spray.ItemId) + proliferatorDemand;
        }
        var sprayed = 0.0;
        var spedUpInstead = new SortedSet<string>(StringComparer.Ordinal);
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
            string? proliferated = null;
            var powerRatio = 1.0;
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
                var extra = 0.0;
                var speedup = 0.0;
                if (sprayItem is not null)
                {
                    if (spray!.Mode == ProliferatorMode.ExtraProducts && recipe.ExtraProducts)
                    {
                        extra = Proliferation.ExtraProducts(sprayItem.Ability);
                        proliferated = $"extra products +{extra * 100:0.#}%";
                    }
                    else
                    {
                        speedup = Proliferation.Speedup(sprayItem.Ability);
                        proliferated = $"speed +{speedup * 100:0.#}%";
                        if (spray.Mode == ProliferatorMode.ExtraProducts)
                        {
                            spedUpInstead.Add(recipe.Name);
                        }
                    }
                    powerRatio = Proliferation.PowerRatio(sprayItem.Ability);
                }
                cycles = net / (made * (1 + extra));
                var speed = building.Assembler?.Speed ?? building.Lab?.AssembleSpeed
                    ?? throw new PlanException($"{building.Name} doesn't run recipes");
                machineCount = cycles / (speed * (1 + speedup) * 3600.0 / recipe.TimeSpend);
                makes = recipe.Outputs.Select(o => new Rate(o.Item, data.ItemName(o.Item), Round(o.Count * cycles * (1 + extra)))).ToList();
                uses = recipe.Inputs.Select(i => new Rate(i.Item, data.ItemName(i.Item), Round(i.Count * cycles))).ToList();
                foreach (var output in recipe.Outputs)
                {
                    supply[output.Item] = supply.GetValueOrDefault(output.Item) + (output.Count * cycles * (1 + extra));
                }
                foreach (var input in recipe.Inputs)
                {
                    demand[input.Item] = demand.GetValueOrDefault(input.Item) + (input.Count * cycles);
                    if (sprayItem is not null)
                    {
                        sprayed += input.Count * cycles;
                    }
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
                MachineItemId = building.ItemId,
                Machines = Round(machineCount),
                MachinesToBuild = toBuild,
                CyclesPerMinute = Round(cycles),
                Makes = makes,
                Uses = uses,
                PowerMW = Round((building.Power?.WorkWatts ?? 0) * machineCount * powerRatio / 1e6),
                UnlockedBy = unlockedBy,
                Proliferated = proliferated,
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
            if (spray is not null)
            {
                notes.Add("Spraying the fractionators' feed is not counted");
            }
        }
        if (spedUpInstead.Count > 0)
        {
            notes.Add($"These recipes can't yield extra products, so spraying speeds them up instead: {string.Join(", ", spedUpInstead)}");
        }
        var used = sprayItem is null ? 0 : sprayed / sprayItem.HpMax;

        var plan = new Plan
        {
            Targets = targets.Select(t => new Rate(t.ItemId, data.ItemName(t.ItemId), t.PerMinute)).ToList(),
            Steps = steps,
            RawInputs = raw.Select(r => new Rate(r.Key, data.ItemName(r.Key), Round(r.Value))).OrderByDescending(r => r.PerMinute).ToList(),
            Surplus = surplus,
            Machines = machines.Select(m => new ItemAmount(m.Key, data.ItemName(m.Key), m.Value)).OrderByDescending(m => m.Count).ToList(),
            PowerMW = Round(steps.Sum(s => s.PowerMW)),
            Research = [.. research],
            Proliferator = sprayItem is null
                ? null
                : new ProliferatorSummary(sprayItem.Name, spray!.Mode == ProliferatorMode.ExtraProducts ? "extra products" : "speed", Round(used), Round(sprayed)),
            Notes = notes,
        };
        return (plan, used);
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
            .Where(r => options.Unlocked is null || options.Unlocked.Contains(r.Id))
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

    /// <summary>The recipe the planner would use for an item with the whole game unlocked.</summary>
    private Recipe? LockedRecipeFor(int item, PlanOptions options)
    {
        return RecipeFor(item, options with { Unlocked = null });
    }

    /// <summary>Whether a save with these recipes unlocked can make an item.</summary>
    public bool CanBuild(int itemId, IReadOnlySet<int> unlocked)
    {
        return data.Recipes.Any(r => unlocked.Contains(r.Id) && r.Outputs.Any(o => o.Item == itemId));
    }

    /// <summary>The fastest building of a kind a save can make; null when it can make none.</summary>
    public Building? BestUnlockedMachine(RecipeType type, IReadOnlySet<int> unlocked)
    {
        return data.Buildings
            .Where(b => Runs(b) == type && CanBuild(b.ItemId, unlocked))
            .OrderByDescending(b => b.Assembler?.Speed ?? b.Lab?.AssembleSpeed ?? 1)
            .FirstOrDefault();
    }

    private static RecipeType Runs(Building building)
    {
        return building.Assembler?.RecipeType ?? building.Fractionator?.RecipeType ?? (building.Lab is not null ? RecipeType.Research : RecipeType.None);
    }

    private Building Machine(RecipeType type, PlanOptions options)
    {
        if (!options.MachineFor.TryGetValue(type, out var itemId))
        {
            if (options.Unlocked is { } unlocked)
            {
                return BestUnlockedMachine(type, unlocked)
                    ?? throw new PlanException($"No {RecipeTypes.MachineKind(type)} is unlocked in this save");
            }
            if (!DefaultMachines.TryGetValue(type, out itemId))
            {
                throw new PlanException($"No machine is set for {type} recipes");
            }
        }
        var building = data.BuildingsByItem[itemId].FirstOrDefault()
            ?? throw new PlanException($"{data.ItemName(itemId)} is not a building");
        var runs = Runs(building);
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
                if (chosen[item] is null && options.Unlocked is not null && !asByProduct && LockedRecipeFor(item, options) is { } locked)
                {
                    var research = locked.UnlockedBy is { } t && data.TechsById.TryGetValue(t, out var tech) ? $" ({tech.Name} unlocks {locked.Name})" : "";
                    notes.Add($"No recipe for {data.ItemName(item)} is unlocked in this save, so it is taken as an input{research}");
                }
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
