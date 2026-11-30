using System.ComponentModel;
using Dsp.Core.Game;
using Dsp.Extract;
using Dsp.Core.Planning;
using ModelContextProtocol.Server;

namespace Dsp.Mcp.Tools;

/// <summary>A target for plan_goal.</summary>
public sealed record GoalTarget(
    [property: Description("The item's English name (any case) or its id.")] string Item,
    [property: Description("How many a minute.")] double PerMinute);

[McpServerToolType]
public sealed class GameTools(GameContext context)
{
    [McpServerTool(Name = "lookup", ReadOnly = true, Idempotent = true)]
    [Description("Looks up the game's items, recipes, buildings and research by name (any case, part of a name matches; " +
        "an exact name or an id comes first). The whole game is known, unlocked or not. Items list the recipes that make " +
        "and use them; recipes their inputs, outputs, time, machine and the research that unlocks them; buildings their " +
        "speed and power; research its cost, prerequisites and what it unlocks.")]
    public string Lookup(
        [Description("A name, part of a name, or an id.")] string query,
        [Description("Only this kind: item, recipe, building or research.")] string? kind = null,
        [Description("At most this many of each kind (default 10).")] int limit = 10)
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var q = query.Trim();
            if (q.Length == 0)
            {
                throw new ArgumentException("The query is empty");
            }
            var kinds = new[] { "item", "recipe", "building", "research" };
            if (kind is not null && !kinds.Contains(kind, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"\"{kind}\" is not a kind; use item, recipe, building or research");
            }
            bool Wanted(string k)
            {
                return kind is null || string.Equals(kind, k, StringComparison.OrdinalIgnoreCase);
            }

            return new
            {
                gameBuild = data.GameVersion,
                items = Wanted("item") ? Matches(data.Items, i => i.Name, i => i.Id, q, limit).Select(ItemDetail).ToList() : null,
                recipes = Wanted("recipe") ? Matches(data.Recipes, r => r.Name, r => r.Id, q, limit).Select(RecipeDetail).ToList() : null,
                buildings = Wanted("building") ? Matches(data.Buildings, b => b.Name, b => b.ItemId, q, limit).ToList() : null,
                research = Wanted("research") ? Matches(data.Techs.Where(t => t.Published), t => t.Name, t => t.Id, q, limit).Select(TechDetail).ToList() : null,
            };
        });
    }

    [McpServerTool(Name = "plan_goal", ReadOnly = true, Idempotent = true)]
    [Description("Plans production from the game's own recipes: for one or more items per minute, which recipe makes each " +
        "item, how many machines (exact and rounded up), what goes in raw per minute, what by-products are left over, power, " +
        "and the research the recipes need. Several targets are planned together, sharing intermediate products. Defaults: " +
        "mined resources are raw; each item uses the game's usual recipe; machines are Plane Smelter, Assembling Machine Mk.III, " +
        "Chemical Plant, Oil Refinery, Miniature Particle Collider, Matrix Lab and Fractionator. With a proliferator, every " +
        "recipe's inputs are sprayed: extra products where the recipe allows them (else speed), or speed everywhere; the " +
        "plan counts the proliferator it uses and plans making it, unless it is listed as raw.")]
    public string PlanGoal(
        [Description("What to make, each with an item and a rate per minute.")] GoalTarget[] targets,
        [Description("Items to take as inputs instead of making them (for example \"Hydrogen\" from a gas giant), by name or id.")] string[]? raw = null,
        [Description("Recipes to use instead of the usual one, as item → recipe, by name or id (for example \"Graphene\": \"Graphene (advanced)\").")] Dictionary<string, string>? recipes = null,
        [Description("Machines to use instead of the defaults, as recipe type → building, by name or id. Recipe types: Smelt, Assemble, Chemical, Refine, Particle, Research, Fractionate.")] Dictionary<string, string>? machines = null,
        [Description("A proliferator to spray on every recipe's inputs, by name or id (Proliferator Mk.I, Mk.II or Mk.III).")] string? proliferator = null,
        [Description("How the proliferator is used: \"extra\" for extra products where allowed (the default), or \"speed\".")] string? spray = null,
        [Description("Plan with only what this save has unlocked, and its best machines: a save's name, or \"newest\". Without it the whole game is used.")] string? save = null)
    {
        return GameContext.Answer(() =>
        {
            var progress = save is null ? null : context.Progress(save);
            var plan = MakePlan(context.Data, targets, raw, recipes, machines, proliferator, spray, progress?.RecipesUnlocked);
            return new { gameBuild = context.Data.GameVersion, save = SaveLabel(progress), plan };
        });
    }

    /// <summary>The save an answer came from, or null when it used the whole game.</summary>
    internal static object? SaveLabel(SaveProgress? progress)
    {
        return progress is null
            ? null
            : new { name = progress.Header.Name, savedAt = progress.Header.SavedAt.ToLocalTime(), recipesUnlocked = progress.RecipesUnlocked.Count };
    }

    [McpServerTool(Name = "plan_opening", ReadOnly = true, Idempotent = true)]
    [Description("A new game's opening, step by step, up to a finish line (by default blue and red science fully automated): " +
        "what to research in order, what to mine by hand and craft in the mecha for each research, and when to build each " +
        "line with the buildings to place. Mining machines go down early so ore comes in while you craft; parts that can't be " +
        "handcrafted (steel) get a small line of their own; a science line that later research uses is sized to reach the " +
        "finish soonest, with labs set to research. Each step has its start and length in minutes, and the plan lists what " +
        "the times assume.")]
    public string PlanOpening(
        [Description("The items to finish with, each made by machines from ore, by name or id; by default Electromagnetic Matrix and Energy Matrix.")] string[]? finish = null)
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var items = (finish is { Length: > 0 } ? finish : ["Electromagnetic Matrix", "Energy Matrix"]).Select(f => data.FindItem(f).Id).ToList();
            var plan = OpeningPlanner.Plan(data, items);
            return new { gameBuild = data.GameVersion, plan };
        });
    }

    [McpServerTool(Name = "plan_power", ReadOnly = true, Idempotent = true)]
    [Description("The ways to make an amount of power: each kind of generator with how many make it at full output, and for " +
        "fuelled ones (thermal plants, mini fusion, artificial stars) each fuel they take with how much burns per minute. " +
        "Wind, solar, geothermal and ray receivers say what their output depends on. With a save: only the generators it " +
        "can build, its power generated and used over the last hour, and how much of each fuel it makes per minute.")]
    public string PlanPower(
        [Description("The power to make, in megawatts.")] double megawatts,
        [Description("A save's name as list_saves shows it, or \"newest\"; leave out to use the whole game.")] string? save = null,
        [Description("Only this fuel, by name or id.")] string? fuel = null)
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var progress = save is null ? null : context.Progress(save);
            var planner = new ProductionPlanner(data);
            Func<int, bool>? canBuild = progress is null ? null : id => planner.CanBuild(id, progress.RecipesUnlocked);
            int? onlyFuel = fuel is null ? null : data.FindItem(fuel).Id;
            const int Hour = 3;
            var minutes = ItemFlow.WindowMinutes[Hour];
            var options = PowerPlanner.Plan(data, megawatts * 1e6, canBuild)
                .Where(o => onlyFuel is null || o.FuelItemId == onlyFuel)
                .Select(o => new
                {
                    generator = o.Generator,
                    megawattsEach = o.MegawattsEach,
                    count = o.Count,
                    fuel = o.Fuel,
                    fuelPerMinute = o.FuelPerMinute,
                    saveMakesPerMinute = progress is null || o.FuelItemId is null
                        ? (double?)null
                        : Math.Round(progress.Production.TryGetValue(o.FuelItemId.Value, out var flow) ? flow.Made[Hour] / minutes : 0, 1),
                    note = o.Note,
                })
                .ToList();
            if (onlyFuel is not null && options.Count == 0)
            {
                throw new PlanException($"No generator{(progress is null ? "" : " the save can build")} burns {data.ItemName(onlyFuel.Value)}");
            }
            return new
            {
                gameBuild = data.GameVersion,
                save = SaveLabel(progress),
                megawatts,
                powerMW = progress is null ? null : new
                {
                    window = "hour",
                    generated = Math.Round(progress.Power.Made[Hour] / (minutes * 60) / 1e6, 1),
                    consumed = Math.Round(progress.Power.Used[Hour] / (minutes * 60) / 1e6, 1),
                },
                options,
            };
        });
    }

    [McpServerTool(Name = "research_path", ReadOnly = true, Idempotent = true)]
    [Description("The research still needed to make an item from raw materials (every recipe a plan for it uses, with the " +
        "first machine of each kind, and the recipes for those machines) or to finish a given research: each step after " +
        "everything it requires, with the matrices it still costs and the recipes it unlocks that are needed, and the total. " +
        "With a save, research it has done is left out and research it has started costs only what is left.")]
    public string ResearchPathTool(
        [Description("The item to be able to make, by name or id (or give research).")] string? item = null,
        [Description("A research to finish, by its name (or give item).")] string? research = null,
        [Description("Leave out what this save has researched: a save's name, or \"newest\". Without it the path starts from a new game.")] string? save = null)
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            if ((item is null) == (research is null))
            {
                throw new ArgumentException("Give either an item or a research");
            }
            var progress = save is null ? null : context.Progress(save);
            ResearchPlan plan;
            if (item is not null)
            {
                plan = ResearchPath.ToMake(data, data.FindItem(item).Id, progress?.Research);
            }
            else
            {
                var tech = data.Techs.FirstOrDefault(t => t.Published && string.Equals(t.Name, research!.Trim(), StringComparison.OrdinalIgnoreCase))
                    ?? throw new KeyNotFoundException($"No research is named \"{research}\"; lookup with kind research finds names");
                plan = ResearchPath.ToFinish(data, tech.Id, progress?.Research);
            }
            return new
            {
                gameBuild = data.GameVersion,
                save = SaveLabel(progress),
                researching = progress is not null && data.TechsById.TryGetValue(progress.CurrentResearch, out var current) ? current.Name : null,
                plan.Steps,
                plan.TotalCost,
                plan.Notes,
            };
        });
    }

    [McpServerTool(Name = "save_progress", ReadOnly = true, Idempotent = true)]
    [Description("What a save has researched: the recipes it has unlocked, the best machine of each kind it can build, and " +
        "the recipes still locked with the research that unlocks each. Reads the save as far as its research and changes nothing.")]
    public string SaveProgressTool(
        [Description("A save's name as list_saves shows it, or \"newest\".")] string save = "newest")
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var progress = context.Progress(save);
            var unlocked = progress.RecipesUnlocked;
            var planner = new ProductionPlanner(data);
            var kinds = new[] { RecipeType.Smelt, RecipeType.Assemble, RecipeType.Chemical, RecipeType.Refine, RecipeType.Particle, RecipeType.Research, RecipeType.Fractionate };
            return new
            {
                gameBuild = data.GameVersion,
                save = SaveLabel(progress),
                playTimeHours = Math.Round(progress.Header.PlayTime.TotalHours, 1),
                researchDone = progress.Research.Count(r => r.Value.Unlocked),
                researching = data.TechsById.TryGetValue(progress.CurrentResearch, out var current) ? current.Name : null,
                queue = progress.ResearchQueue.Select(q => data.TechsById.TryGetValue(q, out var t) ? t.Name : $"[research {q}]"),
                bestMachines = kinds.ToDictionary(k => RecipeTypes.MachineKind(k), k => planner.BestUnlockedMachine(k, unlocked)?.Name),
                unlocked = data.Recipes.Where(r => unlocked.Contains(r.Id)).Select(r => r.Name),
                locked = data.Recipes
                    .Where(r => !unlocked.Contains(r.Id))
                    .Select(r => new { recipe = r.Name, research = r.UnlockedBy is { } t && data.TechsById.TryGetValue(t, out var tech) ? tech.Name : null }),
                unknownRecipes = unlocked.Where(id => !data.RecipesById.ContainsKey(id)).Select(id => $"[recipe {id}]").ToList() is { Count: > 0 } u ? u : null,
            };
        });
    }

    /// <summary>A plan from the inputs plan_goal and build_plan share, by names or ids.</summary>
    internal static Plan MakePlan(
        GameData data,
        GoalTarget[] targets,
        string[]? raw,
        Dictionary<string, string>? recipes,
        Dictionary<string, string>? machines,
        string? proliferator,
        string? spray,
        IReadOnlySet<int>? unlocked = null)
    {
        if (targets.Length == 0)
        {
            throw new ArgumentException("Give at least one target");
        }
        if (spray is not null && proliferator is null)
        {
            throw new ArgumentException("A spray mode needs a proliferator to spray");
        }
        var options = new PlanOptions
        {
            Raw = (raw ?? []).Select(r => data.FindItem(r).Id).ToHashSet(),
            RecipeFor = (recipes ?? []).ToDictionary(p => data.FindItem(p.Key).Id, p => data.FindRecipe(p.Value).Id),
            MachineFor = (machines ?? []).ToDictionary(
                p => Enum.TryParse<RecipeType>(p.Key, ignoreCase: true, out var type)
                    ? type
                    : throw new ArgumentException($"\"{p.Key}\" is not a recipe type; use Smelt, Assemble, Chemical, Refine, Particle, Research or Fractionate"),
                p => data.FindItem(p.Value).Id),
            Proliferator = proliferator is null
                ? null
                : new ProliferatorUse(data.FindItem(proliferator).Id, spray?.Trim().ToLowerInvariant() switch
                {
                    null or "extra" => ProliferatorMode.ExtraProducts,
                    "speed" => ProliferatorMode.Speedup,
                    _ => throw new ArgumentException($"\"{spray}\" is not a way to spray; use extra or speed"),
                }),
            Unlocked = unlocked,
        };
        return new ProductionPlanner(data).Make(
            targets.Select(t => new PlanTarget(data.FindItem(t.Item).Id, t.PerMinute)).ToList(),
            options);
    }

    private static IEnumerable<T> Matches<T>(IEnumerable<T> all, Func<T, string> name, Func<T, int> id, string query, int limit)
    {
        var isId = int.TryParse(query, System.Globalization.CultureInfo.InvariantCulture, out var queryId);
        return all
            .Select(x => (Item: x, Rank:
                isId && id(x) == queryId ? 0
                : string.Equals(name(x), query, StringComparison.OrdinalIgnoreCase) ? 1
                : name(x).StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 2
                : name(x).Contains(query, StringComparison.OrdinalIgnoreCase) ? 3
                : int.MaxValue))
            .Where(x => x.Rank != int.MaxValue)
            .OrderBy(x => x.Rank)
            .ThenBy(x => name(x.Item), StringComparer.Ordinal)
            .Take(Math.Max(1, limit))
            .Select(x => x.Item);
    }

    private object ItemDetail(Item item)
    {
        var data = context.Data;
        return new
        {
            item.Id,
            item.Name,
            item.Type,
            item.StackSize,
            item.IsFluid,
            item.MiningFrom,
            item.Description,
            madeBy = data.Recipes.Where(r => r.Outputs.Any(o => o.Item == item.Id)).Select(r => r.Name),
            usedBy = data.Recipes.Where(r => r.Inputs.Any(i => i.Item == item.Id)).Select(r => r.Name),
            building = data.BuildingsByItem[item.Id].FirstOrDefault(),
        };
    }

    private object RecipeDetail(Recipe recipe)
    {
        var data = context.Data;
        return new
        {
            recipe.Id,
            recipe.Name,
            machine = RecipeTypes.MachineKind(recipe.Type),
            recipe.Seconds,
            inputs = recipe.Inputs.Select(i => new { item = data.ItemName(i.Item), i.Count }),
            outputs = recipe.Outputs.Select(o => new { item = data.ItemName(o.Item), o.Count }),
            alternative = recipe.Explicit,
            recipe.Handcraft,
            unlockedBy = recipe.UnlockedBy is { } t && data.TechsById.TryGetValue(t, out var tech) ? tech.Name : null,
        };
    }

    private object TechDetail(Tech tech)
    {
        var data = context.Data;
        return new
        {
            tech.Id,
            tech.Name,
            tech.Level,
            tech.MaxLevel,
            requires = tech.PreTechs.Concat(tech.PreTechsImplicit).Where(data.TechsById.ContainsKey).Select(t => data.TechsById[t].Name),
            cost = tech.Cost.Select(c => new { item = data.ItemName(c.Item), points = c.Count }),
            tech.HashNeeded,
            unlocksRecipes = tech.UnlockRecipes.Select(data.RecipeName),
        };
    }
}
