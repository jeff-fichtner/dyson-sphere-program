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
        string? why = null;
        double lacks;
        if (shortNow || gives < grid.Required)
        {
            // What it serves is the game's own word; what it gives is worked out, and says nothing where the two disagree.
            if (!shortNow && grid.StoredMost <= 0)
            {
                return null;
            }
            lacks = Math.Max(grid.Required - gives, grid.Required * (1 - grid.Served));
            why = shortNow
                ? $"The machines on {planet.Name} get {Words.Percent(grid.Served)} of the power they ask for, and {(grid.Served < rules.Down ? "nearly stand still" : "slow down")}."
                : $"{planet.Name} lives on its accumulators: it takes {Words.Megawatts(grid.Required)} and makes {Words.Megawatts(gives)}.";
        }
        else if (Night(grid) is { } night)
        {
            lacks = night.Lacks;
            why = $"In about {Words.Of(Math.Max(1, Up(night.Seconds / 60)), "minute")} the sun is off the panels of {planet.Name}, and {Words.Megawatts(night.Lacks)} will be missing.";
        }
        else if (grid.Required > gives * rules.Full && grid == Largest(planet))
        {
            lacks = grid.Required - (gives * rules.Full);
            why = $"{Words.Percent(grid.Required / gives)} of what {planet.Name} can give is in use, and every machine you add takes more.";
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
        foreach (var plant in rules.Generators.Where(g => CanMake(g.Item)))
        {
            var machine = _book.Items[plant.Item].Machine!;
            var gives = machine.Gives;
            string how;
            if (plant.Fuel.Length > 0)
            {
                var fuel = plant.Fuel.FirstOrDefault(f => Fed(planet, f));
                if (fuel == 0)
                {
                    continue;
                }
                var burn = machine.Burns * 60 / _book.Items[fuel].Heat;
                how = $"Each burns {(burn < 1.5 ? "about one" : Words.Whole(burn))} {_book.Name(fuel)} a minute.";
            }
            else if (machine.Wind)
            {
                if (planet.Wind < rules.Weak)
                {
                    continue;
                }
                gives *= planet.Wind;
                how = "They need room between them, and nothing to burn.";
            }
            else if (machine.Solar)
            {
                // Panels see the sun half the time.
                gives *= planet.Sun / 2;
                if (planet.Sun < rules.Weak || Night(grid) != null)
                {
                    continue;
                }
                how = "Set them round the whole planet, or in a ring near a pole, so that some always see the sun.";
            }
            else
            {
                continue;
            }
            var count = Math.Max(1, Math.Min(rules.AtOnce, Up(megawatts / gives)));
            return new Step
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
        }
        return null;
    }

    /// <summary>Whether a planet has a fuel to spare: a source on it, or a good store.</summary>
    private bool Fed(PlanetFacts planet, int fuel)
    {
        var makes = FindSource(fuel) is { } source && source.Groups.Any(g => g.Planet == planet);
        return makes || InStock(fuel, planet.Id) >= _play.Power.FuelStock;
    }
}
