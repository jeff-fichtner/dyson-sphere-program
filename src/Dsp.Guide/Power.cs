namespace Dsp.Guide;

public sealed partial class Judge
{
    /// <summary>Grids that give too little now, or that will before the sun is back; and generators that have nothing to burn.</summary>
    private void Power()
    {
        var rules = _play.Power;
        var steps = _facts.Planets
            .Where(p => p.Built)
            .SelectMany(p => p.Grids.Where(g => g.Required >= rules.Least).Select(g => (Planet: p, Grid: g)))
            .OrderBy(g => g.Planet.Id == _facts.Player.Planet ? 0 : 1)
            .ThenByDescending(g => g.Grid.Required)
            .Select(g => (Down: g.Grid.Served < rules.Down && g.Grid == Largest(g.Planet), Step: ForGrid(g.Planet, g.Grid)));
        foreach (var (down, step) in steps)
        {
            Add(down ? "now" : "power", step, rules.Goal);
        }
    }

    private static GridFacts Largest(PlanetFacts planet)
    {
        return planet.Grids.OrderByDescending(g => g.Required).First();
    }

    private Step? ForGrid(PlanetFacts planet, GridFacts grid)
    {
        var rules = _play.Power;
        var sun = grid.Solar.Length == 0 ? 0 : grid.Solar[0];
        var gives = grid.Steady + sun;
        var cold = grid.Cold.Sum(c => c.Value);
        var shortNow = grid.Served < 0.98;
        var main = Largest(planet);
        if (shortNow && grid != main && main.Served >= 0.98 && Lowest(main) - main.Required > grid.Required)
        {
            return Join(planet, grid);
        }
        // Accumulators carry the day's light over the night: with them, what counts is what comes in on average.
        var lasting = grid.StoredMost > 0 ? grid.Steady + grid.Solar.DefaultIfEmpty(0).Average() : gives;
        string? why = null;
        double lacks;
        if (shortNow)
        {
            lacks = Math.Max(grid.Required + grid.Charging - gives, (grid.Required + grid.Charging) * (1 - grid.Served));
            why = $"The machines on {planet.Name} get {Words.Percent(grid.Served)} of the power they ask for, and {(grid.Served < rules.Down ? "nearly stand still" : "slow down")}.";
        }
        else if (gives < grid.Required && grid.StoredMost <= 0)
        {
            // What it serves is the game's own word; what it gives is worked out, and says nothing where the two disagree.
            return null;
        }
        else if (Night(grid) is { } night)
        {
            lacks = night.Lacks;
            var left = Words.Of(Math.Max(1, Up(night.Seconds / 60)), "minute");
            why = gives < grid.Required
                ? $"{planet.Name} lives on its accumulators: it takes {Words.Megawatts(grid.Required)} and makes {Words.Megawatts(gives)}. They last about {left} more."
                : $"In about {left} the sun is off the panels of {planet.Name}, and {Words.Megawatts(night.Lacks)} will be missing.";
        }
        else if (grid.Required > lasting * rules.Full && grid == Largest(planet))
        {
            lacks = grid.Required - (lasting * rules.Full);
            why = $"{Words.Percent(grid.Required / lasting)} of what {planet.Name} can give is in use, and every machine you add takes more.";
        }
        else
        {
            return null;
        }

        if (cold > 0)
        {
            var kind = grid.Cold.OrderByDescending(c => c.Value).First().Key;
            var burns = rules.Generators.FirstOrDefault(g => g.Item == kind)?.Fuel ?? [];
            var fuel = burns.FirstOrDefault(f => InStock(f, planet.Id) + Carried(f) >= 20);
            return new Step
            {
                Key = $"refuel:{kind}:{planet.Id}",
                Title = $"Bring fuel to {Words.Of(cold, _book.Name(kind))}",
                Detail = fuel != 0 ? $"They have nothing to burn. There is {_book.Name(fuel)} on {planet.Name}." : "They have nothing to burn.",
                Needs = fuel != 0 ? [new Need(fuel, cold * 5)] : [],
                At = grid.ColdAt,
                AtName = "One without",
                Planet = planet.Id,
                Why = why,
            };
        }
        return Plants(planet, grid, Math.Max(lacks, grid.Required * 0.1) * rules.Spare, why);
    }

    /// <summary>What a grid gives in its darkest hour.</summary>
    private static double Lowest(GridFacts grid)
    {
        return grid.Steady + grid.Solar.DefaultIfEmpty(0).Min();
    }

    /// <summary>A small grid that falls short beside a large one with power to spare.</summary>
    private Step Join(PlanetFacts planet, GridFacts grid)
    {
        return new Step
        {
            Key = $"join:{planet.Id}",
            Title = "Join a weak power grid to the main one",
            Detail = $"It asks for {Words.Megawatts(grid.Required)} on its own; the main grid of {planet.Name} has that to spare. A row of towers between them does it.",
            Needs = [new Need(_play.Tower, 5)],
            At = grid.At,
            AtName = "The weak grid",
            Planet = planet.Id,
            Why = $"Its machines get {Words.Percent(grid.Served)} of the power they ask for.",
        };
    }

    /// <summary>
    /// When the grid falls short before the sun is back, and by how much at the darkest: the turn of the planet hour by
    /// hour, with the accumulators giving and taking.
    /// </summary>
    private static (double Seconds, double Lacks)? Night(GridFacts grid)
    {
        var stored = grid.Stored;
        double? when = null;
        var lacks = 0.0;
        for (var hour = 0; hour < grid.Solar.Length; hour++)
        {
            var over = grid.Steady + grid.Solar[hour] - grid.Required;
            stored = Math.Min(grid.StoredMost, stored + (over * grid.HourSeconds));
            if (stored < 0)
            {
                stored = 0;
                when ??= hour * grid.HourSeconds;
                lacks = Math.Max(lacks, -over);
            }
        }
        return when == null || lacks < grid.Required * 0.02 ? null : (when.Value, lacks);
    }

    private Step? Plants(PlanetFacts planet, GridFacts grid, double megawatts, string why)
    {
        var rules = _play.Power;
        Step? few = null;
        var most = 0.0;
        var unfed = 0;
        Step? poor = null;
        int Asked(double each)
        {
            return Math.Max(1, Math.Min(rules.AtOnce, Up(megawatts / each)));
        }
        foreach (var plant in rules.Generators.Where(g => CanMake(g.Item)))
        {
            var machine = _book.Items[plant.Item].Machine!;
            var gives = machine.Gives;
            var fits = int.MaxValue;
            var weak = false;
            string how;
            if (plant.Fuel.Length > 0)
            {
                double Burn(int fuel)
                {
                    return machine.Burns * 60 / _book.Items[fuel].Heat;
                }
                var fuel = plant.Fuel.OrderByDescending(f => Math.Min(Asked(gives), Feeds(planet, f, Burn(f)))).First();
                fits = Feeds(planet, fuel, Burn(fuel));
                if (fits == 0)
                {
                    // The simplest kind comes last, and its fuel is the easiest to get.
                    unfed = plant.Fuel.FirstOrDefault(CanGet) is var easy and not 0 ? easy : unfed;
                    continue;
                }
                var burn = Burn(fuel);
                how = $"Each burns {(burn < 1.5 ? "about one" : Words.Whole(burn))} {_book.Name(fuel)} a minute.";
            }
            else if (machine.Wind)
            {
                weak = planet.Wind < rules.Weak;
                gives *= planet.Wind;
                how = "They need room between them, and nothing to burn.";
            }
            else if (machine.Solar)
            {
                // Panels see the sun half the time.
                gives *= planet.Sun / 2;
                weak = planet.Sun < rules.Weak || Night(grid) != null;
                how = "Set them round the whole planet, or in a ring near a pole, so that some always see the sun.";
            }
            else
            {
                continue;
            }
            if (gives <= 0)
            {
                continue;
            }
            var asked = Asked(gives);
            var count = Math.Min(asked, fits);
            var step = new Step
            {
                Key = $"power:{planet.Id}",
                Title = $"Build {Words.Of(count, _book.Name(plant.Item))}",
                Detail = $"{how} Together they give {Words.Megawatts(count * gives)}.",
                Needs = [new Need(plant.Item, count)],
                At = grid.At,
                AtName = "The grid",
                Planet = planet.Id,
                Why = why,
            };
            if (weak)
            {
                // Little for each of them, or nothing at night: better than none at all.
                poor = step;
                continue;
            }
            if (count * 2 >= asked)
            {
                return step;
            }
            // Fuel for a few of them only: another kind may do better.
            if (count * gives > most)
            {
                (few, most) = (step, count * gives);
            }
        }
        if (few != null || unfed == 0)
        {
            return few ?? poor;
        }
        var first = Supply(unfed) ?? poor;
        if (first != null)
        {
            first.Why = why;
        }
        return first;
    }

    private bool CanGet(int item)
    {
        return _book.Items[item].Mined || CanMake(item);
    }

    /// <summary>How many plants a planet can feed, each burning so much a minute: from what it makes and doesn't use, or from its boxes.</summary>
    private int Feeds(PlanetFacts planet, int fuel, double burn)
    {
        var makes = 0.0;
        foreach (var (at, group, recipe) in FindSource(fuel)?.Groups ?? [])
        {
            if (at == planet)
            {
                // Those that are full would run again for a plant.
                var able = (group.In(Trouble.None) + group.In(Trouble.Full)) / (double)Math.Max(1, group.Count);
                makes += group.Capacity * able * (recipe == 0 ? 1 : _book.Recipes[recipe].Yield(fuel));
            }
        }
        var spare = makes - (planet.Used.TryGetValue(fuel, out var used) ? used : 0);
        var stored = InStock(fuel, planet.Id) / _play.Power.FuelLasts;
        return (int)Math.Min(10000, Math.Max(0, Math.Max(spare, stored)) / burn);
    }
}
