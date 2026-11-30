using Dsp.Core.Analysis;
using Dsp.Core.Game;

namespace Dsp.Core.Planning;

/// <summary>
/// One step of an opening: research to do (with what to mine and craft for it) or buildings to
/// make and place. Minutes are the step's length in the plan's time model; the start is from the
/// beginning of the game.
/// </summary>
public sealed record OpeningStep
{
    /// <summary>"research" or "build".</summary>
    public required string Kind { get; init; }
    public required string Name { get; init; }
    public required double StartMinute { get; init; }
    public required double Minutes { get; init; }

    /// <summary>Ore to mine by hand, beyond what miners have already brought in.</summary>
    public List<ItemAmount> MineByHand { get; init; } = [];

    /// <summary>What to craft in the mecha, top level (the parts it needs are crafted on the way).</summary>
    public List<ItemAmount> Handcraft { get; init; } = [];

    /// <summary>Buildings to place.</summary>
    public List<ItemAmount> Place { get; init; } = [];

    /// <summary>What the research consumes.</summary>
    public List<ItemAmount> ResearchUses { get; init; } = [];
    public List<string> Notes { get; init; } = [];
}

/// <summary>An opening from a new game to a finish line: the steps in order, how long they take, and what the times assume.</summary>
public sealed record OpeningPlan
{
    public required List<Rate> Finish { get; init; }
    public required List<OpeningStep> Steps { get; init; }
    public required double Minutes { get; init; }
    public required List<string> Assumptions { get; init; }
}

/// <summary>
/// Plans a new game's opening up to a finish line: every finish item made by machines from ore.
/// Research is done in the order that unlocks the cheapest research first, its prerequisites before
/// it; each research is paid for by handcrafting unless a line makes what it uses. Each line is built
/// as soon as its research is done, its mining machines first (as soon as mining machines and
/// power are researched) so ore comes in while the rest is crafted. A finish item that later research
/// uses gets the line size that reaches the finish soonest (bigger lines cost more crafting but
/// research faster); the others get one machine's worth.
/// </summary>
public static class OpeningPlanner
{
    /// <summary>Veins one mining machine is taken to cover.</summary>
    public const int VeinsPerMiner = 3;

    /// <summary>Crude oil one extractor is taken to pump, per minute; a seep's real rate is only known from a save.</summary>
    public const double OilPerExtractor = 60;

    /// <summary>Machines one Tesla tower is taken to power.</summary>
    public const int MachinesPerTower = 4;

    /// <summary>Belt segments taken per machine, and per mining machine, to connect them.</summary>
    public const int BeltsPerMachine = 6;
    public const int BeltsPerMiner = 4;

    private const int CrudeOilVein = 7;
    private const int Belt = 2001, Sorter = 2011, WindTurbine = 2203, TeslaTower = 2201, MiningMachine = 2301, OilExtractor = 2307, WaterPump = 2306;

    public static OpeningPlan Plan(GameData data, IReadOnlyList<int> finish)
    {
        var start = data.NewGame ?? throw new PlanException("The game data has no new-game start; extract it again from the installed game");
        if (finish.Count == 0)
        {
            throw new PlanException("Name at least one item to finish with");
        }
        var planner = new ProductionPlanner(data);
        var machines = new PlanOptions { MachineFor = ResearchPath.FirstMachines.ToDictionary(p => p.Key, p => p.Value) };
        var model = new Model(data, start, planner, machines);

        // Everything the finish lines and their buildings need, down to ore, decides the research. A
        // part that can't be handcrafted (steel) gets a support line of one machine, whose buildings
        // may need more.
        var lines = finish.Select(item => model.Line(item, model.MachineRate(item))).ToList();
        var recipes = new HashSet<int>(lines.SelectMany(l => l.Recipes));
        var machineOnly = new HashSet<int>();
        foreach (var building in lines.SelectMany(l => l.Buildings.Keys.Concat(l.Miners.Keys)).Concat([Belt, Sorter, WindTurbine, TeslaTower, MiningMachine, ResearchPath.FirstMachines[RecipeType.Research]]).Distinct())
        {
            model.CraftRecipes(building, recipes, machineOnly);
        }
        var support = new List<int>();
        while (machineOnly.Except(support).FirstOrDefault() is var part && part != 0)
        {
            support.Add(part);
            var line = model.Line(part, model.MachineRate(part));
            recipes.UnionWith(line.Recipes);
            foreach (var building in line.Buildings.Keys.Concat(line.Miners.Keys))
            {
                model.CraftRecipes(building, recipes, machineOnly);
            }
        }
        var research = model.ResearchOrder(recipes);

        // The size of a finish line that later research uses is raced: crafting a bigger line against researching faster.
        var sized = new Dictionary<int, double>();
        foreach (var item in finish)
        {
            sized[item] = model.RaceRate(item, research);
        }
        foreach (var item in support)
        {
            sized[item] = model.MachineRate(item);
        }

        return model.Simulate(finish, support, sized, research);
    }

    private sealed class Model(GameData data, NewGameStart start, ProductionPlanner planner, PlanOptions machines)
    {
        private readonly Dictionary<int, double> _stock = [];
        private readonly Dictionary<int, double> _flowToStock = [];
        private readonly HashSet<int> _unlocked = [.. start.Recipes];
        private readonly HashSet<int> _done = [.. start.Techs];

        /// <summary>Parts the current step needs that only a machine makes, beyond what is in stock.</summary>
        private readonly Dictionary<int, double> _shortfall = [];

        /// <summary>Parts the current step took from storage that only a machine makes.</summary>
        private readonly Dictionary<int, double> _partsTaken = [];

        public double HashPerSecond => 60.0 * start.TechSpeed;

        /// <summary>One machine's output of an item, per minute, on its first machine.</summary>
        public double MachineRate(int item)
        {
            var recipe = planner.RecipeFor(item, new PlanOptions()) ?? throw new PlanException($"Nothing makes {data.ItemName(item)}");
            var building = data.BuildingsByItem[ResearchPath.FirstMachines[recipe.Type]].First();
            var speed = building.Assembler?.Speed ?? building.Lab?.AssembleSpeed ?? 1;
            return recipe.Outputs.First(o => o.Item == item).Count * speed * 3600.0 / recipe.TimeSpend;
        }

        public sealed record LineParts(int Item, double PerMinute, Dictionary<int, int> Buildings, Dictionary<int, int> Miners, HashSet<int> Recipes, List<string> Notes);

        /// <summary>Vein types a home planet is taken to have: iron, copper, silicon, titanium, stone, coal and crude oil.</summary>
        private const int LastHomeVein = 7;

        /// <summary>Whether a new game's home planet gives an item without making it: its common ores, crude oil and water.</summary>
        private bool AtHome(int item)
        {
            return data.Veins.Any(v => v.MiningItem == item && v.Type <= LastHomeVein) || data.ItemName(item) == "Water";
        }

        /// <summary>
        /// The production plan for a line, made from what a home planet gives: an input the planner
        /// would take raw that the home planet doesn't have (hydrogen) is made instead, by the recipe
        /// for it that needs the least research.
        /// </summary>
        public Plan LinePlan(int item, double perMinute)
        {
            var options = machines with { RecipeFor = new Dictionary<int, int>(machines.RecipeFor) };
            for (var round = 0; ; round++)
            {
                var plan = planner.Make([new PlanTarget(item, perMinute)], options);
                var foreign = plan.RawInputs.Where(r => !AtHome(r.ItemId) && !options.RecipeFor.ContainsKey(r.ItemId)).ToList();
                if (foreign.Count == 0)
                {
                    return plan;
                }
                if (round > 10)
                {
                    throw new PlanException($"A line for {data.ItemName(item)} needs {foreign[0].Item}, which a home planet doesn't give and nothing here makes");
                }
                foreach (var raw in foreign)
                {
                    var recipe = data.Recipes
                        .Where(r => r.Outputs.Any(o => o.Item == raw.ItemId) && r.Inputs.All(i => i.Item != raw.ItemId))
                        .OrderBy(ResearchHash)
                        .ThenBy(r => r.Id)
                        .FirstOrDefault() ?? throw new PlanException($"A line for {data.ItemName(item)} needs {raw.Item}, which a home planet doesn't give and no recipe makes");
                    options.RecipeFor[raw.ItemId] = recipe.Id;
                }
            }
        }

        /// <summary>The hash a recipe's research needs, prerequisites included; 0 for a recipe known from the start.</summary>
        private double ResearchHash(Recipe recipe)
        {
            if (_unlocked.Contains(recipe.Id))
            {
                return 0;
            }
            var tech = data.Techs.FirstOrDefault(t => t.Published && t.UnlockRecipes.Contains(recipe.Id));
            if (tech is null)
            {
                return double.MaxValue;
            }
            var seen = new HashSet<int>();
            double Total(int id)
            {
                if (_done.Contains(id) || !seen.Add(id))
                {
                    return 0;
                }
                var t = data.TechsById[id];
                return t.HashNeeded + t.PreTechs.Concat(t.PreTechsImplicit).Sum(Total);
            }
            return Total(tech.Id);
        }

        /// <summary>The buildings a line making an item at a rate needs: machines, mining machines, pumps, power, sorters, belts.</summary>
        public LineParts Line(int item, double perMinute)
        {
            var plan = LinePlan(item, perMinute);
            var buildings = new Dictionary<int, int>();
            var miners = new Dictionary<int, int>();
            void Add(Dictionary<int, int> into, int id, int count)
            {
                if (count > 0)
                {
                    into[id] = into.GetValueOrDefault(id) + count;
                }
            }
            var sorters = 0;
            foreach (var step in plan.Steps)
            {
                Add(buildings, step.MachineItemId, step.MachinesToBuild);
                sorters += step.MachinesToBuild * (step.Uses.Count + step.Makes.Count);
            }
            var minerCount = 0;
            foreach (var raw in plan.RawInputs)
            {
                var vein = data.Veins.FirstOrDefault(v => v.MiningItem == raw.ItemId);
                if (vein is { Type: CrudeOilVein })
                {
                    Add(miners, OilExtractor, (int)Math.Ceiling(raw.PerMinute / OilPerExtractor));
                }
                else if (vein is not null)
                {
                    var minerBuilding = data.BuildingsByItem[MiningMachine].First();
                    var perVein = 60.0 / minerBuilding.Miner!.Period * start.MiningSpeedScale;
                    var count = (int)Math.Ceiling(raw.PerMinute / perVein / VeinsPerMiner);
                    Add(miners, MiningMachine, count);
                    minerCount += count;
                }
                else
                {
                    var pump = data.BuildingsByItem[WaterPump].First();
                    Add(miners, WaterPump, (int)Math.Ceiling(raw.PerMinute / (60.0 / pump.Miner!.Period)));
                }
            }
            var machineCount = buildings.Values.Sum();
            Add(buildings, Sorter, sorters);
            Add(buildings, Belt, (machineCount * BeltsPerMachine) + (minerCount * BeltsPerMiner));
            var notes = new List<string>(plan.Notes);
            if (plan.Surplus.Count > 0)
            {
                notes.Add("Left over: " + string.Join(", ", plan.Surplus.Select(s => $"{Math.Round(s.PerMinute, 1)} {s.Item} a minute")) + "; store it or burn it, or the line backs up");
            }
            return new LineParts(item, perMinute, buildings, miners, [.. plan.Steps.Select(s => s.RecipeId)], notes);
        }

        /// <summary>Power and towers for a set of buildings: wind turbines for their working power, towers to reach them.</summary>
        public Dictionary<int, int> Power(IReadOnlyDictionary<int, int> buildings)
        {
            var watts = buildings.Sum(b => (data.BuildingsByItem[b.Key].FirstOrDefault()?.Power?.WorkWatts ?? 0) * b.Value);
            var powered = buildings.Where(b => data.BuildingsByItem[b.Key].FirstOrDefault()?.Power is { WorkEnergyPerTick: > 0 }).Sum(b => b.Value);
            var turbine = data.BuildingsByItem[WindTurbine].First().Power!.GenWatts;
            var power = new Dictionary<int, int>();
            if (watts > 0)
            {
                power[WindTurbine] = (int)Math.Ceiling(watts / turbine);
                power[TeslaTower] = (int)Math.Ceiling(powered / (double)MachinesPerTower);
            }
            return power;
        }

        /// <summary>The handcraft recipe for an item that the given recipes allow (all of them when null).</summary>
        private Recipe? HandRecipe(int item, IReadOnlySet<int>? unlocked)
        {
            var usual = planner.RecipeFor(item, new PlanOptions { Unlocked = unlocked });
            return usual is { Handcraft: true }
                ? usual
                : data.Recipes.FirstOrDefault(r => r.Handcraft && (unlocked is null || unlocked.Contains(r.Id)) && r.Outputs.Any(o => o.Item == item));
        }

        private Vein? HandVein(int item)
        {
            return data.Veins.FirstOrDefault(v => v.MiningItem == item && v.Type != CrudeOilVein);
        }

        /// <summary>
        /// The recipes handcrafting an item uses, down to ore, added to <paramref name="into"/>; a part
        /// that can't be handcrafted is added to <paramref name="machineOnly"/> instead.
        /// </summary>
        public void CraftRecipes(int item, HashSet<int> into, HashSet<int> machineOnly)
        {
            if (HandVein(item) is not null)
            {
                return;
            }
            var recipe = HandRecipe(item, null);
            if (recipe is null)
            {
                machineOnly.Add(item);
                return;
            }
            if (!into.Add(recipe.Id))
            {
                return;
            }
            foreach (var input in recipe.Inputs)
            {
                CraftRecipes(input.Item, into, machineOnly);
            }
        }

        /// <summary>The research that unlocks the recipes, prerequisites first, cheapest first among what is ready.</summary>
        public List<Tech> ResearchOrder(HashSet<int> recipes)
        {
            var needed = new HashSet<int>();
            void Need(int tech)
            {
                if (_done.Contains(tech) || !needed.Add(tech))
                {
                    return;
                }
                foreach (var pre in data.TechsById[tech].PreTechs.Concat(data.TechsById[tech].PreTechsImplicit))
                {
                    Need(pre);
                }
            }
            foreach (var recipe in recipes.Where(r => !_unlocked.Contains(r)))
            {
                var tech = data.Techs.FirstOrDefault(t => t.Published && t.UnlockRecipes.Contains(recipe))
                    ?? throw new PlanException($"No research unlocks {data.RecipeName(recipe)}");
                Need(tech.Id);
            }
            var order = new List<Tech>();
            var done = new HashSet<int>(_done);
            while (needed.Count > 0)
            {
                var next = needed
                    .Select(id => data.TechsById[id])
                    .Where(t => t.PreTechs.Concat(t.PreTechsImplicit).All(done.Contains))
                    .OrderBy(t => t.HashNeeded)
                    .ThenBy(t => t.Id)
                    .FirstOrDefault() ?? throw new PlanException("The research needed can't be ordered: a prerequisite is never reached");
                order.Add(next);
                done.Add(next.Id);
                needed.Remove(next.Id);
            }
            return order;
        }

        /// <summary>Items a research consumes in all.</summary>
        public List<(int Item, int Count)> Cost(Tech tech)
        {
            return tech.Cost.Select(c => (c.Item, (int)Math.Ceiling(c.Count * (double)tech.HashNeeded / 3600))).ToList();
        }

        /// <summary>
        /// The rate for a finish item's line: one machine's worth when no later research uses it, else
        /// the multiple of one machine that makes crafting the line plus researching with it shortest.
        /// </summary>
        public double RaceRate(int item, List<Tech> research)
        {
            var one = MachineRate(item);
            var after = research.SkipWhile(t => !t.UnlockRecipes.Any(r => planner.RecipeFor(item, new PlanOptions()) is { } rec && rec.Id == r)).Skip(1).ToList();
            var hash = after.Where(t => Cost(t).Any(c => c.Item == item)).Sum(t => (double)t.HashNeeded);
            var used = after.Sum(t => Cost(t).Where(c => c.Item == item).Sum(c => c.Count));
            if (used == 0)
            {
                return one;
            }
            var hashPerItem = hash / used;
            var best = (Rate: one, Minutes: double.MaxValue);
            for (var k = 1; k <= 30; k++)
            {
                var rate = one * k;
                var parts = Line(item, rate);
                var labs = (int)Math.Ceiling(rate * hashPerItem / 60 / HashPerSecond);
                var all = Merge(parts.Buildings, parts.Miners, new Dictionary<int, int> { [ResearchPath.FirstMachines[RecipeType.Research]] = labs });
                all = Merge(all, Power(all));
                var craftMinutes = EstimateCraft(all) / 60;
                var researchMinutes = used / rate;
                var minutes = craftMinutes + Math.Max(researchMinutes, hash / (labs * HashPerSecond) / 60);
                if (minutes < best.Minutes)
                {
                    best = (rate, minutes);
                }
            }
            return best.Rate;
        }

        /// <summary>Seconds to handcraft buildings from ore mined by hand, mining while the mecha crafts.</summary>
        private double EstimateCraft(IReadOnlyDictionary<int, int> items)
        {
            var ore = new Dictionary<int, double>();
            var craft = 0.0;
            _shortfall.Clear();
            foreach (var (item, count) in items)
            {
                Expand(item, count, null, ore, ref craft, null, useStock: false);
            }
            var wait = _shortfall.Sum(s => s.Value / MachineRate(s.Key) * 60);
            _shortfall.Clear();
            return Math.Max(Math.Max(craft, MineSeconds(ore)), wait);
        }

        /// <summary>Minutes to wait for the step's machine-only parts from the lines making them.</summary>
        private double WaitForParts()
        {
            var wait = 0.0;
            foreach (var (item, count) in _shortfall)
            {
                var rate = _flowToStock.GetValueOrDefault(item);
                if (rate <= 0)
                {
                    throw new PlanException($"{data.ItemName(item)} is needed before a line makes it");
                }
                wait = Math.Max(wait, count / rate);
            }
            return wait;
        }

        /// <summary>Takes the parts the step waited for out of stock, once the step's time has brought them in.</summary>
        private void TakeParts()
        {
            foreach (var (item, count) in _shortfall)
            {
                _stock[item] = Math.Max(0, _stock.GetValueOrDefault(item) - count);
            }
            _shortfall.Clear();
        }

        private double MineSeconds(IReadOnlyDictionary<int, double> ore)
        {
            return ore.Sum(o => o.Value * (HandVein(o.Key)!.MiningTime / 60.0) / start.MiningSpeed);
        }

        /// <summary>
        /// Handcrafts <paramref name="count"/> of an item: takes what is in stock first, mines ore by
        /// hand for the rest, and adds the mecha's crafting time.
        /// </summary>
        private void Expand(int item, double count, IReadOnlySet<int>? unlocked, Dictionary<int, double> ore, ref double seconds, Dictionary<int, double>? crafted, bool useStock)
        {
            if (useStock && _stock.TryGetValue(item, out var have) && have > 0)
            {
                var take = Math.Min(have, count);
                _stock[item] = have - take;
                count -= take;
                if (HandVein(item) is null && HandRecipe(item, null) is null)
                {
                    _partsTaken[item] = _partsTaken.GetValueOrDefault(item) + take;
                }
            }
            if (count <= 1e-9)
            {
                return;
            }
            if (HandVein(item) is not null)
            {
                ore[item] = ore.GetValueOrDefault(item) + count;
                return;
            }
            if (HandRecipe(item, null) is null)
            {
                _shortfall[item] = _shortfall.GetValueOrDefault(item) + count;
                return;
            }
            var recipe = HandRecipe(item, unlocked) ?? throw new PlanException($"{data.ItemName(item)} can't be handcrafted yet");
            var makes = recipe.Outputs.First(o => o.Item == item).Count;
            var cycles = Math.Ceiling(count / makes);
            seconds += cycles * recipe.Seconds / start.ReplicateSpeed;
            if (crafted is not null)
            {
                crafted[item] = crafted.GetValueOrDefault(item) + count;
            }
            foreach (var input in recipe.Inputs)
            {
                Expand(input.Item, cycles * input.Count, unlocked, ore, ref seconds, null, useStock);
            }
        }

        private static Dictionary<int, int> Merge(params IReadOnlyDictionary<int, int>[] parts)
        {
            var all = new Dictionary<int, int>();
            foreach (var part in parts)
            {
                foreach (var (id, count) in part)
                {
                    all[id] = all.GetValueOrDefault(id) + count;
                }
            }
            return all;
        }

        private List<ItemAmount> Amounts(IReadOnlyDictionary<int, double> counts)
        {
            return counts
                .Where(c => c.Value > 1e-9)
                .OrderBy(c => data.ItemsById.TryGetValue(c.Key, out var i) ? i.GridIndex : int.MaxValue)
                .Select(c => new ItemAmount(c.Key, data.ItemName(c.Key), (int)Math.Ceiling(c.Value - 1e-9)))
                .ToList();
        }

        private List<ItemAmount> Amounts(IReadOnlyDictionary<int, int> counts)
        {
            return Amounts(counts.ToDictionary(c => c.Key, c => (double)c.Value));
        }

        private void Advance(double minutes)
        {
            foreach (var (item, perMinute) in _flowToStock)
            {
                _stock[item] = _stock.GetValueOrDefault(item) + (perMinute * minutes);
            }
        }

        public OpeningPlan Simulate(IReadOnlyList<int> finish, IReadOnlyList<int> support, Dictionary<int, double> rates, List<Tech> research)
        {
            var steps = new List<OpeningStep>();
            var now = 0.0;
            var supportLines = support.Select(item => Line(item, rates[item])).ToList();
            var finishLines = finish.Select(item => Line(item, rates[item])).ToList();
            var lines = supportLines.Concat(finishLines).ToList();
            var built = new HashSet<int>();
            // Lines whose mining machines went down early, feeding storage until the line is built.
            var minersEarly = new HashSet<int>();
            var minersDone = false;
            // A finish item a built line makes, at what rate, and the research labs set to research with it.
            var making = new Dictionary<int, (double Rate, int Labs)>();

            void Run(double minutes)
            {
                Advance(minutes);
                TakeParts();
                now += minutes;
            }

            OpeningStep Build(string name, IReadOnlyDictionary<int, int> buildings, List<string> notes)
            {
                var ore = new Dictionary<int, double>();
                var seconds = 0.0;
                var crafted = new Dictionary<int, double>();
                _shortfall.Clear();
                _partsTaken.Clear();
                foreach (var (item, count) in buildings)
                {
                    Expand(item, count, _unlocked, ore, ref seconds, crafted, useStock: true);
                }
                var waited = _shortfall.ToDictionary(p => p.Key, p => p.Value);
                foreach (var (item, count) in _partsTaken)
                {
                    waited[item] = waited.GetValueOrDefault(item) + count;
                }
                var minutes = Math.Max(Math.Max(seconds, MineSeconds(ore)) / 60, WaitForParts());
                if (waited.Count > 0)
                {
                    notes = [.. notes, "Uses " + string.Join(", ", Amounts(waited).Select(a => $"{a.Count} {a.Item}")) + " from the lines making them"];
                }
                var step = new OpeningStep
                {
                    Kind = "build",
                    Name = name,
                    StartMinute = Math.Round(now, 1),
                    Minutes = Math.Round(minutes, 1),
                    MineByHand = Amounts(ore),
                    Handcraft = Amounts(crafted),
                    Place = Amounts(buildings),
                    Notes = notes,
                };
                Run(minutes);
                return step;
            }

            // Buildings can be made once every recipe crafting them is known and every part only a machine makes has a line.
            bool Ready(IEnumerable<int> buildingItems, IEnumerable<int> lineRecipes)
            {
                var craft = new HashSet<int>();
                var parts = new HashSet<int>();
                foreach (var b in buildingItems)
                {
                    CraftRecipes(b, craft, parts);
                }
                return craft.Concat(lineRecipes).All(_unlocked.Contains) && parts.All(p => _flowToStock.GetValueOrDefault(p) > 0);
            }

            void BuildWhatIsReady(Tech lastResearch)
            {
                // Mining machines go down as soon as they and their power can be crafted, so ore comes in while the rest is made.
                if (!minersDone && Ready([MiningMachine, WindTurbine, TeslaTower], []))
                {
                    minersDone = true;
                    var miners = Merge(finishLines.Select(l => (IReadOnlyDictionary<int, int>)l.Miners.Where(m => m.Key == MiningMachine).ToDictionary()).ToArray());
                    if (miners.Count > 0)
                    {
                        steps.Add(Build("Mining machines on the ore the lines use", Merge(miners, Power(miners)),
                            ["Their ore goes into storage for handcrafting until the lines are built, then into the lines"]));
                        foreach (var line in finishLines)
                        {
                            minersEarly.Add(line.Item);
                            foreach (var raw in LinePlan(line.Item, line.PerMinute).RawInputs.Where(r => HandVein(r.ItemId) is not null))
                            {
                                _flowToStock[raw.ItemId] = _flowToStock.GetValueOrDefault(raw.ItemId) + raw.PerMinute;
                            }
                        }
                    }
                }
                // Build in rounds: a support line built now can make another line ready.
                for (var progress = true; progress;)
                {
                    progress = false;
                    foreach (var line in lines.Where(l => !built.Contains(l.Item)).ToList())
                    {
                        var isSupport = supportLines.Contains(line);
                        var rest = line.Buildings
                            .Concat(line.Miners.Where(m => !minersEarly.Contains(line.Item) || m.Key != MiningMachine))
                            .GroupBy(p => p.Key)
                            .ToDictionary(g => g.Key, g => g.Sum(p => p.Value));
                        if (!Ready(rest.Keys, line.Recipes))
                        {
                            continue;
                        }
                        var after = research.SkipWhile(t => t.Id != lastResearch.Id).Skip(1).ToList();
                        var used = isSupport ? 0 : after.Sum(t => Cost(t).Where(c => c.Item == line.Item).Sum(c => c.Count));
                        var hash = after.Where(t => Cost(t).Any(c => c.Item == line.Item)).Sum(t => (double)t.HashNeeded);
                        var researchLabs = used == 0 ? 0 : (int)Math.Ceiling(line.PerMinute * (hash / used) / 60 / HashPerSecond);
                        var all = researchLabs > 0 ? Merge(rest, new Dictionary<int, int> { [ResearchPath.FirstMachines[RecipeType.Research]] = researchLabs }) : rest;
                        all = Merge(all, Power(all));
                        var notes = new List<string>(line.Notes);
                        if (researchLabs > 0)
                        {
                            notes.Add($"{researchLabs} of the matrix labs are set to research and take the line's output");
                        }
                        if (isSupport)
                        {
                            notes.Add($"Makes {data.ItemName(line.Item)} for buildings that need it (it can't be handcrafted); its output goes into storage");
                        }
                        var name = $"{data.ItemName(line.Item)} line, {Math.Round(line.PerMinute, 1)} a minute";
                        steps.Add(Build(name, all, notes));
                        built.Add(line.Item);
                        progress = true;
                        if (isSupport)
                        {
                            _flowToStock[line.Item] = _flowToStock.GetValueOrDefault(line.Item) + line.PerMinute;
                        }
                        else
                        {
                            making[line.Item] = (line.PerMinute, researchLabs);
                        }
                        if (minersEarly.Contains(line.Item))
                        {
                            // The line's ore now feeds the line, not storage.
                            foreach (var raw in LinePlan(line.Item, line.PerMinute).RawInputs.Where(r => _flowToStock.ContainsKey(r.ItemId)))
                            {
                                _flowToStock[raw.ItemId] = Math.Max(0, _flowToStock[raw.ItemId] - raw.PerMinute);
                            }
                        }
                    }
                }
            }

            foreach (var tech in research)
            {
                var ore = new Dictionary<int, double>();
                var seconds = 0.0;
                var crafted = new Dictionary<int, double>();
                var uses = new List<ItemAmount>();
                var waitMinutes = 0.0;
                var labs = 0;
                _shortfall.Clear();
                foreach (var (item, count) in Cost(tech))
                {
                    uses.Add(new ItemAmount(item, data.ItemName(item), count));
                    if (making.TryGetValue(item, out var line))
                    {
                        waitMinutes = Math.Max(waitMinutes, count / line.Rate);
                        labs = Math.Max(labs, line.Labs);
                    }
                    else
                    {
                        Expand(item, count, _unlocked, ore, ref seconds, crafted, useStock: true);
                    }
                }
                var hashRate = HashPerSecond * Math.Max(1, labs);
                var minutes = Math.Max(Math.Max(Math.Max(seconds, MineSeconds(ore)) / 60, WaitForParts()), Math.Max(waitMinutes, tech.HashNeeded / hashRate / 60));
                var notes = new List<string>();
                if (labs > 0)
                {
                    notes.Add($"Researched by {labs} matrix labs set to research, fed by the line");
                }
                steps.Add(new OpeningStep
                {
                    Kind = "research",
                    Name = tech.Name,
                    StartMinute = Math.Round(now, 1),
                    Minutes = Math.Round(minutes, 1),
                    MineByHand = Amounts(ore),
                    Handcraft = Amounts(crafted),
                    ResearchUses = uses,
                    Notes = notes,
                });
                Run(minutes);
                _done.Add(tech.Id);
                _unlocked.UnionWith(tech.UnlockRecipes);
                BuildWhatIsReady(tech);
            }

            var missing = lines.Where(l => !built.Contains(l.Item)).Select(l => data.ItemName(l.Item)).ToList();
            if (missing.Count > 0)
            {
                throw new PlanException($"The research reached doesn't let these lines be built: {string.Join(", ", missing)}");
            }
            return new OpeningPlan
            {
                Finish = finishLines.Select(l => new Rate(l.Item, data.ItemName(l.Item), Math.Round(l.PerMinute, 1))).ToList(),
                Steps = steps,
                Minutes = Math.Round(now, 1),
                Assumptions =
                [
                    "Times count mining by hand, crafting in the mecha and research; walking and placing buildings aren't counted",
                    "You mine while the mecha crafts, and research runs while you do both",
                    "The home planet has the common ores (iron, copper, silicon, titanium, stone, coal), crude oil and water; anything else is made",
                    $"A mining machine covers {VeinsPerMiner} veins; an oil extractor pumps {OilPerExtractor} crude oil a minute; a Tesla tower powers {MachinesPerTower} machines; wind turbines run at full wind",
                    $"Belts are estimated at {BeltsPerMachine} segments a machine and {BeltsPerMiner} a mining machine; sorters at one for each input and output of each machine",
                    "A line that later research uses is sized to reach the finish soonest; other finish lines, and support lines for parts that can't be handcrafted, make one machine's worth",
                ],
            };
        }
    }
}
