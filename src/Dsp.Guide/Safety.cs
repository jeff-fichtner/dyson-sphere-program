namespace Dsp.Guide;

public sealed partial class Judge
{
    /// <summary>What the Dark Fog is up to, and what stands in its way.</summary>
    private void Safety()
    {
        if (!_facts.DarkFog)
        {
            return;
        }
        var rules = _play.Safety;
        var built = _facts.Planets.Where(p => p.Built).ToList();
        foreach (var planet in built.OrderBy(p => p.Id == _facts.Player.Planet ? 0 : 1).ThenByDescending(p => p.Defence.Bases.Select(b => b.Threat).DefaultIfEmpty(0).Max()))
        {
            var defence = planet.Defence;
            var bases = defence.Bases.OrderByDescending(b => b.Attacking).ThenByDescending(b => b.Threat).ToList();
            foreach (var one in bases.Where(b => b.Attacking || b.Threat >= rules.Near))
            {
                Add(one.Attacking ? "now" : "safety", Hold(planet, one), rules.Goal);
            }
            if (defence.Destroyed > 0)
            {
                Add("safety", Rebuild(planet), rules.Goal);
            }
            foreach (var one in bases.Where(b => !b.Attacking && b.Threat >= rules.Threat && b.Threat < rules.Near))
            {
                Add("safety", Hold(planet, one), rules.Goal);
            }
        }
        foreach (var hive in _facts.Hives.Where(h => h.Attacking || (h.Level >= rules.HiveLevel && h.Threat >= rules.HiveThreat)).OrderByDescending(h => h.Attacking))
        {
            var bare = built.FirstOrDefault(p => p.Star == hive.Star && !p.Gas && p.Defence.Shields == 0);
            if (bare != null)
            {
                Add(hive.Attacking ? "now" : "safety", Shield(bare, hive), rules.Goal);
            }
        }
        var level = built.SelectMany(p => p.Defence.Bases).Select(b => b.Level).DefaultIfEmpty(-1).Max();
        foreach (var research in rules.Research.Where(r => r.Level <= level && !Done(r.Tech)))
        {
            Add("safety", Research(research.Tech), rules.Goal, research.Why);
        }
        foreach (var planet in built.Where(p => p.Defence.Landing > 0 && p.Defence.Turrets.Sum(t => t.Count) == 0))
        {
            Add("safety", Stand(planet, null, rules.TurretsAt(0), $"A relay of the Dark Fog is on its way to {planet.Name}, to start a base."), rules.Goal);
        }
    }

    /// <summary>What a side of the factory needs to stand against a base; null when it has it.</summary>
    private Step? Hold(PlanetFacts planet, BaseFacts foe)
    {
        var rules = _play.Safety;
        var side = foe.Nearest ?? foe.At;
        var why = foe.Attacking
            ? $"The level {foe.Level} base on {planet.Name} is attacking."
            : $"The level {foe.Level} base on {planet.Name} is at {Words.Percent(foe.Threat)} of its next attack.";
        var guided = planet.Defence.SignalTowers > 0;
        var near = planet.Defence.Turrets
            .Where(t => (guided && t.Item == rules.Guided) || Words.Metres(t.At, side) <= _book.Items[t.Item].Machine!.Range)
            .ToList();
        var dark = near.FirstOrDefault(t => t.NoPower > 0);
        if (dark != null)
        {
            var step = Energize(dark.Item, dark.NoPower, dark.At, planet);
            step.Why = why + " Turrets there have no power.";
            return step;
        }
        var empty = near.OrderByDescending(t => t.Empty).FirstOrDefault(t => t.Empty > 0);
        if (empty != null)
        {
            var takes = rules.Kinds.FirstOrDefault(k => k.Item == empty.Item)?.Takes ?? empty.Ammo;
            var ammo = Best(takes) ?? 0;
            return new Step
            {
                Key = $"load:{planet.Id}",
                Title = $"Load {Words.Of(empty.Empty, _book.Name(empty.Item))}",
                Detail = "They have nothing to fire. A belt of it past them keeps them loaded.",
                Needs = ammo == 0 ? [] : [new Need(ammo, empty.Empty * rules.Load)],
                At = empty.EmptyAt ?? empty.At,
                AtName = "One without",
                Planet = planet.Id,
                Why = why,
            };
        }
        var lacks = rules.TurretsAt(foe.Level) - near.Sum(t => t.Count);
        if (lacks <= 0)
        {
            return null;
        }
        var far = planet.Defence.Turrets.Where(t => t.Item == rules.Guided).Sum(t => t.Count);
        return !guided && far >= lacks ? Guide(planet, foe, far, why) : Stand(planet, foe, lacks, why);
    }

    /// <summary>A signal tower, where missile turrets stand on the planet but out of reach.</summary>
    private Step? Guide(PlanetFacts planet, BaseFacts foe, int turrets, string why)
    {
        var tower = _play.Safety.SignalTower;
        if (Unopened(tower, out var first))
        {
            return first;
        }
        return new Step
        {
            Key = $"signal:{planet.Id}",
            Title = $"Build a {_book.Name(tower)} facing the Dark Fog base",
            Detail = $"Your {Words.Of(turrets, _book.Name(_play.Safety.Guided))} on {planet.Name} are too far off to reach that side. A tower there guides their missiles to it.",
            Needs = [new Need(tower, 1)],
            At = foe.Nearest,
            AtName = "The side they reach first",
            Planet = planet.Id,
            Why = why,
        };
    }

    private Step? Stand(PlanetFacts planet, BaseFacts? foe, int count, string why)
    {
        var rules = _play.Safety;
        var kind = Best(rules.Kinds.Select(k => k.Item));
        if (kind is not int turret)
        {
            var step = Research(rules.Research[0].Tech);
            if (step != null)
            {
                step.Why = why + " Turrets come with this.";
            }
            return step;
        }
        var ammo = Best(rules.Kinds.First(k => k.Item == turret).Takes) ?? 0;
        var needs = new List<Need> { new(turret, count) };
        if (ammo != 0)
        {
            needs.Add(new Need(ammo, count * rules.Load));
        }
        return new Step
        {
            Key = $"turrets:{planet.Id}",
            Title = $"Stand {Words.Of(count, _book.Name(turret))} {(foe == null ? "by your factory" : "facing the Dark Fog base")}",
            Detail = ammo != 0 ? "Between the base and what makes your power. Load each by hand, or with a belt." : "Between the base and what makes your power. They take power, and no ammunition.",
            Needs = needs,
            At = foe?.Nearest,
            AtName = "The side they reach first",
            Planet = planet.Id,
            Why = why,
        };
    }

    private Step Rebuild(PlanetFacts planet)
    {
        var defence = planet.Defence;
        return new Step
        {
            Key = $"rebuild:{planet.Id}",
            Title = $"Build {Words.Of(defence.Destroyed, "destroyed building")} again",
            Detail = "They are marked where they stood. Go near with what they are made of, and the drones do the rest.",
            Needs = defence.DestroyedItems.OrderByDescending(d => d.Value).Take(4).Select(d => new Need(d.Key, d.Value)).ToList(),
            At = defence.DestroyedAt,
            AtName = "One of them",
            Planet = planet.Id,
            Why = $"The Dark Fog broke them on {planet.Name}.",
        };
    }

    private Step? Shield(PlanetFacts planet, HiveFacts hive)
    {
        var shield = _play.Safety.Shield;
        var why = hive.Attacking
            ? $"{hive.Name} at {hive.StarName} is attacking from space, and {planet.Name} has no shield."
            : $"{hive.Name} at {hive.StarName}, level {hive.Level}, is at {Words.Percent(hive.Threat)} of its next attack from space.";
        if (Unopened(shield, out var first))
        {
            if (first != null)
            {
                first.Why = why;
            }
            return first;
        }
        return new Step
        {
            Key = $"shield:{planet.Id}",
            Title = $"Build a {_book.Name(shield)} on {planet.Name}",
            Detail = "It covers a part of the planet and fills with power. Give it a good supply.",
            Needs = [new Need(shield, 1)],
            Planet = planet.Id,
            Why = why,
        };
    }
}
