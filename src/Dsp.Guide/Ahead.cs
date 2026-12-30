namespace Dsp.Guide;

public sealed partial class Judge
{
    /// <summary>Veins that run out soon, while there is time to open the next.</summary>
    private void Reserves()
    {
        var rules = _play.Supply;
        foreach (var ore in rules.Ores)
        {
            var name = _book.Name(ore);
            foreach (var planet in _facts.Planets.Where(p => p.Built && p.Miners.ContainsKey(ore)).OrderByDescending(p => p.Miners[ore].Count))
            {
                var miners = planet.Miners[ore];
                var dry = miners.In(Trouble.Dry);
                var worked = planet.Patches.Where(p => p.Item == ore && p.Worked > 0).ToList();
                var counted = worked.Count > 0 && worked.All(p => p.Counted && !p.Endless);
                var rate = planet.Made.TryGetValue(ore, out var made) ? made * _facts.OrePerItem : 0;
                string? why = null;
                if (counted && rate > 0)
                {
                    var hours = worked.Sum(p => p.Amount) / rate / 60;
                    if (hours < rules.Hours)
                    {
                        why = $"The {name} you mine on {planet.Name} lasts about {Words.Of(Math.Max(1, Up(hours * 60)), "minute")} more.";
                    }
                }
                if (why == null && dry * 4 >= miners.Count && dry > 0)
                {
                    why = $"{dry} of {miners.Count} miners on {planet.Name} stand on veins that are used up.";
                }
                if (why != null)
                {
                    Add("supply", Dig(ore, Math.Max(rate, Wanted(ore) / 2)), rules.Goal, why);
                }
            }
        }
    }

    /// <summary>One machine or a few that make a building, and first what makes its parts.</summary>
    private Step? MakeBuilding(BuildingRule building)
    {
        _demand[building.Item] = building.Rate;
        return SetUp(building.Item);
    }

    /// <summary>The way to the end: the research after this one, the matrix after these, and buildings made by machine.</summary>
    private void Mission(Target? aim)
    {
        if (_facts.MissionDone || aim == null)
        {
            return;
        }
        var research = _facts.Research;
        if (aim.Runs && research.Queue.All(q => q == research.Current))
        {
            if (NextMilestone([research.Current]) is { } next && FirstOpen(next.Tech, [research.Current]) is int open)
            {
                var step = Research(open, [research.Current]);
                if (step != null)
                {
                    step.Title = $"Queue {_book.Tech(open).Name}";
                }
                Add("mission", step, next.Goal, next.Why ?? "Nothing waits after the research that runs.");
            }
        }

        // The matrices the science in use takes, each with enough of it, then the one after.
        var stage = _play.Packs.IndexOf(Furthest(aim.Tech));
        foreach (var pack in _play.Packs.Take(stage + 2))
        {
            var step = Supply(pack.Item);
            Add("mission", step, pack.Goal, $"For {_book.Name(pack.Item)}, {Words.Whole(pack.Pace)} a minute.");
            if (step == null && FindSource(pack.Item) == null)
            {
                // It waits for research: the matrix after it is further off still.
                break;
            }
        }

        if (FindSource(_play.BuildingsAfter) == null || MachineFor("Assemble") == null)
        {
            return;
        }
        foreach (var building in _play.Buildings.Where(b => CanMake(b.Item) && FindSource(b.Item) == null))
        {
            Add("mission", MakeBuilding(building), _play.BuildingsGoal, building.Why);
        }
    }
}
