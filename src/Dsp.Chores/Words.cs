using System.Globalization;

namespace Dsp.Chores;

/// <summary>What a plan says at the cursor: what it brings, what it costs, and what is missing.</summary>
public static class Words
{
    /// <summary>How many letters fit in a line beside the cursor: a bit less than a third of the screen.</summary>
    private const int Wide = 72;

    /// <summary>What is nearer to the player than this needs no direction, in metres.</summary>
    private const double RightHere = 40;

    /// <summary>Breaks a line that is too long to read beside the cursor into as few as fit, about equally long.</summary>
    public static List<string> Wrap(string line)
    {
        var fewest = Break(line, Wide);
        for (var wide = line.Length / fewest.Count; wide < Wide; wide++)
        {
            var even = Break(line, wide);
            if (even.Count == fewest.Count)
            {
                return even;
            }
        }
        return fewest;
    }

    private static List<string> Break(string line, int wide)
    {
        var lines = new List<string>();
        while (line.Length > wide && line.LastIndexOf(' ', wide) is > 0 and var end)
        {
            lines.Add(line.Substring(0, end));
            line = line.Substring(end + 1);
        }
        lines.Add(line);
        return lines;
    }

    public static string AllMined(string ore, int veins)
    {
        return $"{ore}: all {veins} veins have miners already";
    }

    public static List<string> Of(MinerPlan plan, string ore)
    {
        var free = plan.Veins - plan.MinedVeins;
        var lines = new List<string>();
        if (free == 0)
        {
            lines.Add(AllMined(ore, plan.Veins));
            return lines;
        }
        if (plan.Miners.Count == 0)
        {
            lines.Add(plan.FarVeins == free
                ? $"{ore}: too far away to build at. Walk closer"
                : $"{ore}: there is no room for a {plan.Drill.Kind.Name} here");
            return lines;
        }
        lines.Add($"{ore}: {plan.Miners.Count} {plan.Drill.Kind.Name} for {plan.NewVeins} of {free} {(plan.MinedVeins > 0 ? "free " : "")}veins ({Percent(plan.NewAmount / Math.Max(1, plan.Amount - plan.MinedAmount))} of the ore)");
        lines.Add(Cost(plan.Miners.Concat(plan.Wires.Towers)));
        lines.Add(Power(plan.Wires));
        if (plan.More)
        {
            lines.Add("+ adds a miner for some of the veins left over");
        }
        if (plan.FarVeins > 0)
        {
            lines.Add($"{Count(plan.FarVeins, "vein is", "veins are")} out of reach from here: walk closer for more");
        }
        return lines;
    }

    public static List<string> Of(TurretPlan plan, Threat threat)
    {
        var gun = plan.Gun;
        var lines = new List<string>();
        if (plan.Turrets.Count == 0)
        {
            lines.Add(plan.Guarded == plan.Houses && plan.Far == 0
                ? $"The ring is closed: {Count(plan.Standing, "turret guards", "turrets guard")} all {plan.Houses} buildings"
                : "No room for another turret within reach. Walk round and try from there");
            return lines;
        }
        lines.Add($"{plan.Turrets.Count} {gun.Kind.Name} round {Count(plan.Houses, "building", "buildings")}: {plan.Guarded} within range, {plan.GuardedTwice} of them twice, and {Percent(plan.Ground)} of the ground {Turrets.Apron:0} m round them"
            + (plan.Standing > 0 ? $", with the {plan.Standing} that stand" : ""));
        lines.Add(Danger(plan, threat));
        lines.Add(Cost(plan.Turrets.Concat(plan.Wires.Towers)));
        lines.Add(Ammunition(plan));
        lines.Add($"{Power(plan.Wires)}. Each uses {Watts(gun.Power)} while it fires, and does nothing without");
        if (plan.Alone > 0)
        {
            lines.Add($"{Count(plan.Alone, "turret stands", "turrets stand")} alone: no other covers it");
        }
        if (plan.Far > 0)
        {
            lines.Add("A part of the ring is out of reach from here: walk round and press again");
        }
        return lines;
    }

    public static List<string> Of(SkyPlan plan, Vec player, double radius)
    {
        var lines = new List<string>();
        var works = plan.Dish.Launches ? "of the time it can shoot" : "of its full strength over time";
        if (plan.Dishes.Count == 0)
        {
            lines.Add(plan.Best <= 0
                ? $"{plan.Dish.Kind.Name}: no place on this planet works"
                : $"{plan.Dish.Kind.Name}: no room within reach where it works");
        }
        else
        {
            var least = Percent(plan.Shares.Min());
            var most = Percent(plan.Shares.Max());
            lines.Add($"{plan.Dishes.Count} {plan.Dish.Kind.Name}: {(least == most ? most : $"{least} to {most}")} {works}, in the long run{(plan.Orbit != null ? $", at swarm orbit {plan.Orbit.Id}" : "")}");
            var nearest = plan.Dishes.OrderBy(d => d.At.To(player)).First().At;
            if (nearest.To(player) >= RightHere)
            {
                lines.Add($"The nearest stands {Way(player, nearest, radius)}");
            }
            lines.Add($"At this moment {(plan.WorkNow == plan.Dishes.Count ? "all work" : plan.WorkNow == 0 ? "none works: the sky turns" : $"{plan.WorkNow} work")}");
        }
        if (plan.Best > 0)
        {
            lines.Add($"Best on this planet: {Percent(plan.Best)}, {Way(player, plan.BestAt, radius)}, at {Latitude(plan.BestAt)}");
        }
        if (plan.Dishes.Count > 0)
        {
            lines.Add(Cost(plan.Dishes.Concat(plan.Wires.Towers)));
            lines.Add(plan.Dish.Launches || plan.Wires.Dark < plan.Wires.Needy ? Power(plan.Wires) : $"They reach no grid: {Nearest(plan.Wires)}");
        }
        return lines;
    }

    /// <summary>What is short, item by item: what to bring before all of it can be placed.</summary>
    public static List<(string Name, int Short)> Missing(IEnumerable<Spot> spots)
    {
        return spots
            .GroupBy(s => s.Kind.Item)
            .Select(g => (g.First().Kind.Name, Short: g.Count() - g.First().Kind.Carried))
            .Where(g => g.Short > 0)
            .ToList();
    }

    private static string Cost(IEnumerable<Spot> spots)
    {
        var items = spots
            .GroupBy(s => s.Kind.Item)
            .Select(g =>
            {
                var kind = g.First().Kind;
                var needs = g.Count();
                var lacks = needs - kind.Carried;
                return $"{needs} {kind.Name} ({(lacks > 0 ? $"you carry {kind.Carried}: {lacks} short" : $"you carry {kind.Carried}")})";
            });
        return $"Costs {string.Join(", ", items)}";
    }

    private static string Power(Wires wires)
    {
        if (wires.Connected)
        {
            return wires.Towers.Count == 0 ? "Power: the grid reaches there" : "Power: the towers join it to the grid";
        }
        return wires.Dark == wires.Needy
            ? $"No power: {Nearest(wires)}"
            : $"Power for {wires.Needy - wires.Dark} of {wires.Needy}: no tower can be set for the rest";
    }

    private static string Nearest(Wires wires)
    {
        return wires.Away is { } away
            ? $"the nearest grid is {away:0} m away{(wires.PlayerTooFar ? ", out of reach from here: walk closer" : "")}"
            : "this planet has no grid yet";
    }

    private static string Danger(TurretPlan plan, Threat threat)
    {
        if (!threat.DarkFog)
        {
            return "The Dark Fog doesn't attack in this game";
        }
        var near = plan.Nearest is { } nest
            ? $"The nearest Dark Fog base is level {nest.Level}, {plan.NearestAway:0} m away"
            : "No Dark Fog base on this planet";
        return near + (threat.FromSpace
            ? $"; attacks from space too, which this turret {(plan.Gun.HitsSpace ? "hits" : "can't hit")}"
            : "");
    }

    private static string Ammunition(TurretPlan plan)
    {
        var fires = plan.Gun.Ammunition;
        if (fires.Count == 0)
        {
            return "It needs no ammunition";
        }
        var carried = fires.Where(a => a.Carried > 0).Select(a => $"{a.Carried} {a.Name}").ToList();
        return carried.Count > 0
            ? $"Ammunition: you carry {string.Join(", ", carried)}. Put it in each turret by hand, or run a belt under them"
            : $"Ammunition: you carry none. It fires {string.Join(", ", fires.Select(a => a.Name))}, by hand or from a belt under it";
    }

    private static string Way(Vec from, Vec to, double radius)
    {
        var (east, north) = new Flat(from, radius).Of(to);
        var far = Math.Sqrt((east * east) + (north * north));
        if (far < RightHere)
        {
            return "right here";
        }
        string[] names = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];
        var eighth = (int)Math.Round(Math.Atan2(east, north) / (Math.PI / 4));
        return $"{far:0} m {names[(eighth + 8) % 8]} of you";
    }

    private static string Latitude(Vec at)
    {
        var degrees = Math.Asin(at.Unit.Y) * 180 / Math.PI;
        return Math.Abs(degrees) < 0.5 ? "the equator" : $"{Math.Abs(degrees):0}° {(degrees > 0 ? "north" : "south")}";
    }

    private static string Percent(double part)
    {
        return part.ToString("0%", CultureInfo.InvariantCulture);
    }

    private static string Watts(double watts)
    {
        return watts >= 1e6
            ? (watts / 1e6).ToString("0.#", CultureInfo.InvariantCulture) + " MW"
            : (watts / 1e3).ToString("0", CultureInfo.InvariantCulture) + " kW";
    }

    private static string Count(int count, string one, string many)
    {
        return $"{count} {(count == 1 ? one : many)}";
    }
}
