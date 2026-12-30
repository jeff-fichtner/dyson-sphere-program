namespace Dsp.Guide;

public sealed partial class Judge
{
    /// <summary>The mecha's energy, and what a long flight takes along.</summary>
    private void Mecha()
    {
        var rules = _play.Mecha;
        var player = _facts.Player;
        // Between the stars the flight is under way, and there is nothing left to pack.
        var leaves = player.Star != 0 && player.HeadedFor != 0 && player.HeadedFor != player.Star;
        if (player.Energy < rules.Empty && player.Fuel < 0.1)
        {
            Add("now", Refuel(), rules.Goal, $"The core is at {Words.Percent(player.Energy)} and nothing burns. Without energy the mecha crawls and builds nothing.");
        }
        else if (player.Energy + player.Fuel < rules.Low)
        {
            Add("power", Refuel(), rules.Goal, $"The core is at {Words.Percent(player.Energy)}, with little left to burn.");
        }
        if (!leaves)
        {
            return;
        }
        if (!player.CanWarp)
        {
            Add("now", Research(_play.WarpTech), rules.Goal, $"{player.HeadedForName} is {player.HeadedForAway:0.0} light years away: hours of flight without warp.");
            return;
        }
        // Away from the factory, the flight home takes one.
        var fromHome = _facts.Planets.Any(p => p.Built && p.Star == player.Star);
        var wanted = fromHome ? rules.Warpers : 1;
        if (player.Warpers < wanted)
        {
            Add("now", Warpers(wanted), rules.Goal, $"You are headed for {player.HeadedForName}, {player.HeadedForAway:0.0} light years away. {(fromHome ? "One warper takes you there, one brings you back." : "One warper takes you there.")}");
        }
        if (player.Energy + player.Fuel < rules.FlightFuel && player.Energy < 1)
        {
            Add("now", Refuel(), rules.Goal, $"You are headed for {player.HeadedForName}, and a warp drains the core.");
        }
    }

    private Step Warpers(int wanted)
    {
        var warper = _play.Mecha.Warper;
        var more = wanted - _facts.Player.Warpers;
        var where = _facts.Planets.Where(p => p.Stock.TryGetValue(warper, out var s) && s.Count >= more).OrderBy(p => p.Away).FirstOrDefault();
        return new Step
        {
            Key = "warpers",
            Title = $"Take {Words.Of(wanted, _book.Name(warper))} before you leave",
            Detail = where != null ? $"{Words.Rough(where.Stock[warper].Count)} lie on {where.Name}." : "Craft them by hand, from Graviton Lenses.",
            Needs = [new Need(warper, wanted)],
            At = where?.Stock[warper].At,
            AtName = "Where they lie",
            Planet = where?.Id ?? 0,
        };
    }

    private Step Refuel()
    {
        var rules = _play.Mecha;
        var held = rules.Fuel.FirstOrDefault(f => Carried(f) > 0);
        if (held != 0)
        {
            return new Step
            {
                Key = "mechafuel",
                Title = $"Put {_book.Name(held)} in the mecha's fuel chamber",
                Detail = "Press C for the mecha, and drop it in.",
                Needs = [new Need(held, Math.Min(rules.FuelCount, Carried(held)))],
            };
        }
        var here = Planet(_facts.Player.Planet);
        var lies = here == null ? 0 : rules.Fuel.FirstOrDefault(f => InStock(f, here.Id) >= rules.FuelCount);
        if (lies != 0)
        {
            return new Step
            {
                Key = "mechafuel",
                Title = $"Take {Words.Whole(rules.FuelCount)} {_book.Name(lies)} for the mecha",
                Detail = "Then press C and drop it in the fuel chamber.",
                Needs = [new Need(lies, rules.FuelCount)],
                At = here!.Stock[lies].At,
                AtName = "Where it lies",
            };
        }
        var vein = here?.Patches.Where(p => p.At != null && rules.Fuel.Contains(p.Item)).OrderBy(p => Near(p.At)).FirstOrDefault();
        return new Step
        {
            Key = "mechafuel",
            Title = vein != null ? $"Mine {_book.Name(vein.Item)} for the mecha" : "Gather plants and trees for the mecha",
            Detail = "By hand, with a right click. Then press C and drop it in the fuel chamber.",
            Needs = vein != null ? [new Need(vein.Item, rules.FuelCount)] : [],
            At = vein?.At,
            AtName = "Vein",
        };
    }
}
