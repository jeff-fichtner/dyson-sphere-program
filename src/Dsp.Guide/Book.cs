namespace Dsp.Guide;

/// <summary>What the game itself says of its items, recipes, machines and research.</summary>
public sealed class Book
{
    private readonly Dictionary<int, BookRecipe?> _main = [];
    private readonly Dictionary<int, BookTech[]> _openers = [];

    public Dictionary<int, BookItem> Items { get; set; } = [];

    public Dictionary<int, BookRecipe> Recipes { get; set; } = [];

    public Dictionary<int, BookTech> Techs { get; set; } = [];

    /// <summary>The recipe meant for an item where the plain rule picks another.</summary>
    public Dictionary<int, int> Chosen { get; set; } = [];

    public string Name(int item)
    {
        return Items.TryGetValue(item, out var found) ? found.Name : $"item {item}";
    }

    public BookTech Tech(int id)
    {
        return Techs.TryGetValue(id, out var tech) ? tech : throw new KeyNotFoundException($"The game has no research {id}");
    }

    /// <summary>The recipe an item is normally made by: the one chosen for it, else the first the game shows for it. Null for what is only dug up.</summary>
    public BookRecipe? Recipe(int item)
    {
        if (!_main.TryGetValue(item, out var recipe))
        {
            recipe = Chosen.TryGetValue(item, out var chosen)
                ? Recipes[chosen]
                : Recipes.Values
                    .Where(r => !r.Alternative && r.Out[0].Item == item)
                    .OrderBy(r => r.Id)
                    .FirstOrDefault();
            _main[item] = recipe;
        }
        return recipe;
    }

    /// <summary>The research that opens a recipe.</summary>
    public BookTech[] Openers(int recipe)
    {
        if (!_openers.TryGetValue(recipe, out var found))
        {
            found = Techs.Values
                .Where(t => t.Opens.Contains(recipe))
                .OrderBy(t => t.Id)
                .ToArray();
            _openers[recipe] = found;
        }
        return found;
    }
}

public sealed class BookItem
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    /// <summary>Whether it is dug up, pumped or collected.</summary>
    public bool Mined { get; set; }

    /// <summary>The energy it burns with, in megajoules; 0 when it doesn't burn.</summary>
    public double Heat { get; set; }

    public BookMachine? Machine { get; set; }
}

/// <summary>A building that makes, digs or gives power.</summary>
public sealed class BookMachine
{
    /// <summary>How fast it works, 1 being the time a recipe names.</summary>
    public double Speed { get; set; }

    /// <summary>What it takes at work and what it gives, in megawatts.</summary>
    public double Takes { get; set; }

    public double Gives { get; set; }

    /// <summary>What it burns for that, in megawatts.</summary>
    public double Burns { get; set; }

    /// <summary>How far a turret reaches, in metres.</summary>
    public double Range { get; set; }

    /// <summary>Whether what it gives comes from the wind, or from the sun above it.</summary>
    public bool Wind { get; set; }

    public bool Solar { get; set; }
}

public sealed class BookRecipe
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    /// <summary>The kind of machine it runs in, as the game names it: Smelt, Assemble, Chemical, Refine, Particle, Fractionate or Research.</summary>
    public string Kind { get; set; } = "";

    public double Seconds { get; set; }

    /// <summary>Whether the game keeps it as another way to make its product.</summary>
    public bool Alternative { get; set; }

    public bool ByHand { get; set; }

    public List<Amount> In { get; set; } = [];

    public List<Amount> Out { get; set; } = [];

    /// <summary>What one round uses up of one of its parts. A fractionator passes on all it takes but what it turns.</summary>
    public int Uses(Amount part)
    {
        return Kind == "Fractionate" ? Out[0].Count : part.Count;
    }

    public int Yield(int item)
    {
        return Out.Where(o => o.Item == item).Sum(o => o.Count);
    }
}

public sealed class Amount
{
    public int Item { get; set; }

    public int Count { get; set; }
}

public sealed class BookTech
{
    /// <summary>What a lab uploads for one set of matrices.</summary>
    public const double HashPerSet = 3600;

    public int Id { get; set; }

    public string Name { get; set; } = "";

    /// <summary>What must be done first, whether or not the game draws a line to it.</summary>
    public List<int> Before { get; set; } = [];

    /// <summary>What each set of <see cref="HashPerSet"/> takes.</summary>
    public List<Amount> Set { get; set; } = [];

    public long Hash { get; set; }

    /// <summary>Whether labs research it; the mecha does the others itself, from the bag.</summary>
    public bool InLabs { get; set; }

    public List<int> Opens { get; set; } = [];

    public double Sets => Hash / HashPerSet;
}
