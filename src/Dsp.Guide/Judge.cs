namespace Dsp.Guide;

/// <summary>What there is to do now, and everything it was chosen from.</summary>
public sealed class Advice
{
    public List<Step> Top { get; set; } = [];

    /// <summary>All the steps found, by kind, the first of each kind first.</summary>
    public Dictionary<string, List<Step>> Found { get; set; } = [];
}

/// <summary>
/// Chooses what to do now. Plain facts in, a few steps out, the one to do first at the front. Nothing here touches the
/// running game, so it can work beside it and be tried on any situation.
/// </summary>
public sealed partial class Judge
{
    /// <summary>The kinds of step: what can't wait, the research that runs, power and the mecha, the Dark Fog, ore, and the way to the end.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["now", "science", "power", "safety", "supply", "mission"];

    /// <summary>How deep a chain of ingredients is followed.</summary>
    private const int Deepest = 14;

    private readonly Playbook _play;
    private readonly Book _book;
    private readonly HashSet<int> _onPath = [];

    // One look at the game, and what was worked out from it.
    private Facts _facts = new();
    private readonly Dictionary<int, Source?> _sources = [];
    private readonly Dictionary<string, List<Step>> _found = [];
    private Dictionary<int, double> _demand = [];
    private readonly List<int> _trail = [];
    private int _home;

    public Judge(Playbook play, Book book)
    {
        _play = play;
        _book = book;
        foreach (var rule in play.Recipes)
        {
            book.Chosen[rule.Item] = rule.Recipe;
        }
        foreach (var milestone in play.Path)
        {
            WalkBack(milestone.Tech, _onPath);
        }
    }

    public Advice Choose(Facts facts, int few = 3)
    {
        _facts = facts;
        _sources.Clear();
        _found.Clear();
        _trail.Clear();
        foreach (var kind in Kinds)
        {
            _found[kind] = [];
        }
        _home = Home();

        var aim = Aim();
        _demand = Demands(aim);
        Mecha();
        Science(aim);
        Power();
        Safety();
        Reserves();
        Mission(aim);
        return new Advice { Top = Pick(few), Found = _found.ToDictionary(f => f.Key, f => f.Value) };
    }

    /// <summary>The first of each kind, in the playbook's order, before a second of any.</summary>
    private List<Step> Pick(int few)
    {
        var top = new List<Step>();
        var longest = _found.Values.Max(l => l.Count);
        for (var row = 0; row < longest; row++)
        {
            foreach (var list in _play.Order.Select(kind => _found[kind]))
            {
                if (top.Count < few && row < list.Count && top.All(s => s.Key != list[row].Key))
                {
                    top.Add(list[row]);
                }
            }
        }
        return top;
    }

    /// <summary>Puts a step on a list, once, with the goal and the reason where it has none of its own.</summary>
    private void Add(string kind, Step? step, string goal, string? why = null)
    {
        if (step == null || _found[kind].Any(s => s.Key == step.Key))
        {
            return;
        }
        step.Kind = kind;
        step.Goal = step.Goal.Length == 0 ? goal : step.Goal;
        step.Why ??= why;
        _found[kind].Add(step);
    }

    /// <summary>The planet the factory is judged from: the one with the most machines, or where the player is.</summary>
    private int Home()
    {
        var most = _facts.Planets
            .Where(p => p.Built)
            .OrderByDescending(p => p.Machines.Values.Sum(m => m.Count) + p.Miners.Values.Sum(m => m.Count) + p.Labs.Count)
            .FirstOrDefault();
        return most?.Id ?? _facts.Player.Planet;
    }

    private PlanetFacts? Planet(int id)
    {
        return _facts.Planets.FirstOrDefault(p => p.Id == id);
    }

    private string PlanetName(int id)
    {
        return Planet(id)?.Name ?? "another planet";
    }

    private int Carried(int item)
    {
        return _facts.Player.Bag.TryGetValue(item, out var count) ? count : 0;
    }

    /// <summary>What lies in boxes, tanks and stations, on one planet or on all.</summary>
    private long InStock(int item, int planet = 0)
    {
        return _facts.Planets
            .Where(p => planet == 0 || p.Id == planet)
            .Sum(p => p.Stock.TryGetValue(item, out var stock) ? stock.Count : 0);
    }

    private double Made(int item)
    {
        return _facts.Planets.Sum(p => p.Made.TryGetValue(item, out var rate) ? rate : 0);
    }

    private double Used(int item)
    {
        return _facts.Planets.Sum(p => p.Used.TryGetValue(item, out var rate) ? rate : 0);
    }

    private bool Done(int tech)
    {
        return _facts.Research.Done.Contains(tech);
    }

    private bool Open(BookRecipe recipe)
    {
        return _facts.Research.Recipes.Contains(recipe.Id);
    }

    /// <summary>Whether an item can be made at all with the research there is.</summary>
    private bool CanMake(int item)
    {
        var recipe = _book.Recipe(item);
        return recipe != null && Open(recipe);
    }

    /// <summary>
    /// The machine to suggest of some that do the same, the best first: the best one that is made by machine or lies
    /// ready, else the simplest that can be made.
    /// </summary>
    private int? Best(IEnumerable<int> machines)
    {
        var open = machines.Where(CanMake).ToList();
        foreach (var machine in open)
        {
            if (FindSource(machine) != null || InStock(machine) + Carried(machine) >= 10)
            {
                return machine;
            }
        }
        return open.Count == 0 ? null : open[open.Count - 1];
    }

    private int? MachineFor(string kind)
    {
        return _play.Machines.TryGetValue(kind, out var machines) ? Best(machines) : null;
    }

    /// <summary>What one machine makes a minute of a recipe's product.</summary>
    private double Each(int machine, BookRecipe recipe, int item)
    {
        if (recipe.Kind == "Fractionate")
        {
            return _play.FractionatorMakes;
        }
        return Crafts(machine, recipe) * recipe.Yield(item);
    }

    private double Crafts(int machine, BookRecipe recipe)
    {
        var speed = _book.Items[machine].Machine?.Speed ?? 1;
        return 60 / recipe.Seconds * speed;
    }

    private static int Up(double number)
    {
        return (int)Math.Ceiling(number - 1e-6);
    }

    private int AtOnce(double count)
    {
        return Math.Max(1, Math.Min(_play.AtOnce, Up(count)));
    }

    private void WalkBack(int tech, HashSet<int> seen)
    {
        if (seen.Add(tech))
        {
            foreach (var before in _book.Tech(tech).Before)
            {
                WalkBack(before, seen);
            }
        }
    }
}
