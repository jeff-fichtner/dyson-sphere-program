using Dsp.Core.Game;
using Dsp.Guide;
using Newtonsoft.Json;
using Amount = Dsp.Guide.Amount;

namespace Dsp.Core.Tests.Guide;

/// <summary>Made-up looks at a game, and the ones read from saves of the AI's own game (tests/Dsp.Guide.Saves writes them).</summary>
internal static class Situation
{
    public const int Home = 101;
    public const int Star = 1;

    /// <summary>The reach of the turrets, which the extracted game data leaves out.</summary>
    private static readonly Dictionary<int, double> Ranges = new() { [3001] = 45, [3002] = 60, [3005] = 110 };

    private static readonly Lazy<Playbook> LazyPlay = new(() => Playbook.Load(Path.Combine(AppContext.BaseDirectory, "playbook.json")));

    public static Playbook Play => LazyPlay.Value;

    public static Book Book { get; } = ReadBook(Fixtures.Data);

    public static Advice Choose(Facts facts)
    {
        return new Judge(Play, Book).Choose(facts);
    }

    /// <summary>A look at a save, kept as the mod read it.</summary>
    public static Facts Saved(string name)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "fixtures", "guide", name + ".json");
        return JsonConvert.DeserializeObject<Facts>(File.ReadAllText(file))!;
    }

    /// <summary>A planet with ore, and a player on it with a full core who has researched these and what they wait for.</summary>
    public static Facts Begin(params int[] techs)
    {
        var facts = new Facts
        {
            Tick = 216000,
            Player = new PlayerFacts { Planet = Home, Star = Star, At = Spot(0, 0), Energy = 1, Fuel = 3 },
            Planets = [new PlanetFacts { Id = Home, Name = "Home", Star = Star, StarName = "Sol", Built = true, Wind = 1, Sun = 1, Sea = 1000 }],
        };
        foreach (var item in new[] { 1001, 1002, 1005, 1006, 1007 })
        {
            Planet(facts).Patches.Add(new PatchFacts { Item = item, Amount = 1000000, Counted = true, Veins = 12, At = Spot(10, item % 10) });
        }
        foreach (var recipe in Fixtures.Data.NewGame!.Recipes)
        {
            facts.Research.Recipes.Add(recipe);
        }
        foreach (var tech in Fixtures.Data.NewGame.Techs.Concat(techs))
        {
            Research(facts, tech);
        }
        return facts;
    }

    public static PlanetFacts Planet(Facts facts)
    {
        return facts.Planets.Single(p => p.Id == Home);
    }

    /// <summary>A place on the home planet, in degrees.</summary>
    public static Place Spot(double latitude, double longitude)
    {
        var lat = latitude * Math.PI / 180;
        var lon = longitude * Math.PI / 180;
        return new Place { Planet = Home, X = 200 * Math.Cos(lat) * Math.Sin(lon), Y = 200 * Math.Sin(lat), Z = -200 * Math.Cos(lat) * Math.Cos(lon) };
    }

    /// <summary>Machines that make an item, all in one state.</summary>
    public static MachineGroup Make(Facts facts, int item, double perMinute, Trouble state = Trouble.None, int count = 4)
    {
        var recipe = Book.Recipe(item);
        var group = new MachineGroup { Count = count, Machine = recipe == null || Book.Items[item].Mined ? Play.Miner : Play.Machines[recipe.Kind][^1] };
        group.States[state] = count;
        group.At[state] = Spot(5, 5);
        if (Book.Items[item].Mined)
        {
            group.Capacity = perMinute;
            Planet(facts).Miners[item] = group;
        }
        else
        {
            group.Capacity = perMinute / recipe!.Yield(item);
            Planet(facts).Machines[recipe.Id] = group;
        }
        return group;
    }

    /// <summary>Labs at research that hold these matrices.</summary>
    public static void Labs(Facts facts, int count, params int[] matrices)
    {
        var labs = Planet(facts).Labs;
        labs.Count = count;
        labs.At = Spot(1, 1);
        foreach (var pack in Play.Packs)
        {
            if (matrices.Contains(pack.Item))
            {
                labs.With[pack.Item] = count;
            }
            else
            {
                labs.Without[pack.Item] = Spot(1, 1);
            }
        }
    }

    public static void Running(Facts facts, int tech, double share)
    {
        facts.Research.Current = tech;
        facts.Research.Queue = [tech];
        facts.Research.Needed = Book.Tech(tech).Hash;
        facts.Research.Uploaded = (long)(facts.Research.Needed * share);
    }

    private static void Research(Facts facts, int tech)
    {
        if (!facts.Research.Done.Add(tech))
        {
            return;
        }
        foreach (var recipe in Book.Tech(tech).Opens)
        {
            facts.Research.Recipes.Add(recipe);
        }
        foreach (var before in Book.Tech(tech).Before)
        {
            Research(facts, before);
        }
    }

    private static Book ReadBook(GameData game)
    {
        var book = new Book();
        foreach (var item in game.Items)
        {
            var building = game.BuildingsByItem[item.Id].FirstOrDefault();
            book.Items[item.Id] = new BookItem
            {
                Id = item.Id,
                Name = item.Name,
                Mined = item.Type == "Resource",
                Heat = item.FuelType == 0 ? 0 : item.HeatValue / 1e6,
                Machine = new BookMachine
                {
                    Speed = building?.Assembler?.Speed ?? building?.Lab?.AssembleSpeed ?? 0,
                    Takes = (building?.Power?.WorkWatts ?? 0) / 1e6,
                    Gives = (building?.Power?.GenWatts ?? 0) / 1e6,
                    Burns = (building?.Power?.UseFuelPerTick ?? 0) * 60 / 1e6,
                    Range = Ranges.GetValueOrDefault(item.Id),
                    Wind = building?.Power?.Wind ?? false,
                    Solar = building?.Power?.Photovoltaic ?? false,
                },
            };
        }
        foreach (var recipe in game.Recipes)
        {
            book.Recipes[recipe.Id] = new BookRecipe
            {
                Id = recipe.Id,
                Name = recipe.Name,
                Kind = recipe.Type.ToString(),
                Seconds = recipe.Seconds,
                Alternative = recipe.Explicit,
                ByHand = recipe.Handcraft,
                In = Amounts(recipe.Inputs),
                Out = Amounts(recipe.Outputs),
            };
        }
        foreach (var tech in game.Techs)
        {
            book.Techs[tech.Id] = new BookTech
            {
                Id = tech.Id,
                Name = tech.Name,
                Before = tech.PreTechs.Concat(tech.PreTechsImplicit).Where(game.TechsById.ContainsKey).ToList(),
                Set = Amounts(tech.Cost),
                Hash = tech.HashNeeded,
                InLabs = tech.InLabs,
                Opens = tech.UnlockRecipes,
            };
        }
        return book;
    }

    private static List<Amount> Amounts(IEnumerable<ItemCount> items)
    {
        return items.Select(i => new Amount { Item = i.Item, Count = i.Count }).ToList();
    }
}
