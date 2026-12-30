namespace Dsp.Guide;

public sealed partial class Judge
{
    /// <summary>The research everything is judged by: the one that runs, or the one to pick when none does.</summary>
    private sealed class Target
    {
        public BookTech Tech { get; set; } = null!;

        public bool Runs { get; set; }

        /// <summary>Sets of <see cref="BookTech.HashPerSet"/> still to go, and in all.</summary>
        public double Left { get; set; }

        public double Sets { get; set; }

        public string Goal { get; set; } = "";

        public string? Why { get; set; }
    }

    private Target? Aim()
    {
        var research = _facts.Research;
        if (research.Current != 0)
        {
            var tech = _book.Tech(research.Current);
            var milestone = _onPath.Contains(tech.Id) ? LeadsTo(tech.Id) : null;
            return new Target
            {
                Tech = tech,
                Runs = true,
                Left = Math.Max(0, research.Needed - research.Uploaded) / BookTech.HashPerSet,
                Sets = research.Needed / BookTech.HashPerSet,
                Goal = milestone?.Goal ?? "Your research",
            };
        }
        if (_facts.MissionDone)
        {
            return null;
        }
        var next = NextMilestone([]);
        if (next == null)
        {
            return null;
        }
        var open = _book.Tech(FirstOpen(next.Tech)!.Value);
        return new Target { Tech = open, Left = open.Sets, Sets = open.Sets, Goal = next.Goal, Why = next.Why };
    }

    /// <summary>The first milestone that isn't done, taking the research in this list as done.</summary>
    private Milestone? NextMilestone(ICollection<int> coming)
    {
        return _play.Path.FirstOrDefault(m => FirstOpen(m.Tech, [.. coming]) != null);
    }

    /// <summary>The first milestone a research is on the way to.</summary>
    private Milestone? LeadsTo(int tech)
    {
        foreach (var milestone in _play.Path.Where(m => !Done(m.Tech)))
        {
            var way = new HashSet<int>();
            WalkBack(milestone.Tech, way);
            if (way.Contains(tech))
            {
                return milestone;
            }
        }
        return null;
    }

    /// <summary>Of a research that isn't done and what it waits for, the cheapest that can be started now. Null when it is done.</summary>
    private int? FirstOpen(int tech, HashSet<int>? seen = null)
    {
        seen ??= [];
        if (Done(tech) || !seen.Add(tech))
        {
            return null;
        }
        foreach (var before in _book.Tech(tech).Before.OrderBy(b => _book.Tech(b).Hash).ThenBy(b => b))
        {
            if (FirstOpen(before, seen) is int open)
            {
                return open;
            }
        }
        return tech;
    }

    private PackRule? Pack(int item)
    {
        return _play.Packs.FirstOrDefault(p => p.Item == item);
    }

    /// <summary>The furthest of the matrices a research takes; the first of all when it takes none.</summary>
    private PackRule Furthest(BookTech tech)
    {
        return _play.Packs.LastOrDefault(p => tech.Set.Any(s => s.Item == p.Item)) ?? _play.Packs[0];
    }

    /// <summary>How much a minute of everything the science in use takes, and what the matrix after it will.</summary>
    private Dictionary<int, double> Demands(Target? aim)
    {
        var now = new Dictionary<int, double>();
        var ahead = new Dictionary<int, double>();
        var last = aim == null ? _play.Packs.Count - 1 : _play.Packs.IndexOf(Furthest(aim.Tech));
        for (var i = 0; i <= last; i++)
        {
            Spread(now, _play.Packs[i].Item, _play.Packs[i].Pace, 0);
        }
        if (last + 1 < _play.Packs.Count)
        {
            Spread(ahead, _play.Packs[last + 1].Item, _play.Packs[last + 1].Pace, 0);
        }
        foreach (var item in ahead)
        {
            now[item.Key] = Math.Max(item.Value, now.TryGetValue(item.Key, out var rate) ? rate : 0);
        }
        foreach (var item in now.Keys.ToList())
        {
            now[item] *= _play.Spare;
        }
        foreach (var basic in _play.Basics)
        {
            now[basic.Item] = Math.Max(basic.Rate, now.TryGetValue(basic.Item, out var rate) ? rate : 0);
        }
        return now;
    }

    private void Spread(Dictionary<int, double> into, int item, double rate, int depth)
    {
        into[item] = (into.TryGetValue(item, out var sum) ? sum : 0) + rate;
        if (depth > Deepest || _book.Items[item].Mined || _book.Recipe(item) is not { } recipe)
        {
            return;
        }
        foreach (var one in recipe.In)
        {
            Spread(into, one.Item, rate * recipe.Uses(one) / Math.Max(1, recipe.Yield(item)), depth + 1);
        }
    }

    private double Wanted(int item)
    {
        return _demand.TryGetValue(item, out var rate) ? rate : 10;
    }

    /// <summary>What the current research waits for, followed down to what is really missing.</summary>
    private void Science(Target? aim)
    {
        if (aim == null)
        {
            return;
        }
        var tech = aim.Tech;
        void Put(Step? step, string? why)
        {
            Add("science", step, aim.Goal, why);
        }

        if (!aim.Runs)
        {
            Put(Research(tech.Id), aim.Why ?? "Nothing is being researched.");
        }
        var waits = $"{tech.Name} waits for it, {Words.Percent(aim.Sets <= 0 ? 0 : 1 - (aim.Left / aim.Sets))} done.";
        if (!tech.InLabs)
        {
            foreach (var one in tech.Set)
            {
                Put(ForTheBag(one.Item, Up(one.Count * aim.Left)), waits);
            }
            Basics(Put);
            return;
        }

        var labs = _facts.Planets.Where(p => p.Labs.Count > 0).ToList();
        var count = labs.Sum(p => p.Labs.Count);
        var stage = Furthest(tech);
        if (count == 0)
        {
            Basics(Put);
            Put(Labs(stage, 0), waits);
        }
        var dark = labs.Sum(p => p.Labs.NoPower);
        if (dark * 2 > count)
        {
            var worst = labs.OrderByDescending(p => p.Labs.NoPower).First();
            Put(Energize(_play.ResearchLab, worst.Labs.NoPower, worst.Labs.NoPowerAt, worst), waits);
        }

        var flows = count > 0;
        foreach (var one in tech.Set.OrderBy(s => _play.Packs.FindIndex(p => p.Item == s.Item)))
        {
            var with = labs.Sum(p => p.Labs.With.TryGetValue(one.Item, out var n) ? n : 0);
            if (count > 0 && (count - with) * 4 <= count)
            {
                continue;
            }
            flows = false;
            Put(ToLabs(one.Item, one.Count * aim.Left, labs), waits);
        }
        if (flows && count * 4 < stage.Labs * 3)
        {
            Put(Labs(stage, count), waits);
        }
        if (count > 0)
        {
            Basics(Put);
        }
    }

    private Step Labs(PackRule stage, int have)
    {
        var more = Math.Min(_play.AtOnce, stage.Labs - have);
        var labs = _facts.Planets.FirstOrDefault(p => p.Labs.Count > 0)?.Labs;
        return new Step
        {
            Key = "labs",
            Title = have == 0 ? $"Build {Words.Of(more, _book.Name(_play.ResearchLab))} for research" : $"Build {more} more {Words.Many(_book.Name(_play.ResearchLab))}",
            Detail = have == 0
                ? "Set them to research. A sorter brings the matrices in; labs stack on top of each other."
                : $"You have {have}. {stage.Labs} keep up with {Words.Whole(stage.Pace)} matrices a minute.",
            Needs = [new Need(_play.ResearchLab, more)],
            At = labs?.At,
            AtName = "Your labs",
        };
    }

    /// <summary>What to do for a matrix the labs go without.</summary>
    private Step? ToLabs(int pack, double left, List<PlanetFacts> labs)
    {
        var empty = labs.FirstOrDefault(p => p.Labs.Without.ContainsKey(pack));
        var at = empty?.Labs.Without[pack];
        var name = _book.Name(pack);
        if (at != null && Carried(pack) >= Math.Min(left, 20))
        {
            return new Step
            {
                Key = $"put:{pack}",
                Title = $"Put {name} in the labs",
                Detail = $"You carry {Words.Whole(Carried(pack))}. Labs of a stack hand them up.",
                At = at,
                AtName = "A lab without",
            };
        }
        var enough = Math.Min(left, _play.StockLasts * (Pack(pack)?.Pace ?? 60));
        var stock = InStock(pack);
        if (empty != null && stock >= Math.Max(1, enough))
        {
            return Bring(pack, empty, at, "the labs");
        }
        return Supply(pack) ?? (empty != null && FindSource(pack) != null ? Bring(pack, empty, at, "the labs") : null);
    }

    /// <summary>The first ingots, until machines can make machines.</summary>
    private void Basics(Action<Step?, string?> put)
    {
        if (MachineFor("Assemble") != null && FindSource(_play.Packs[0].Item) != null)
        {
            return;
        }
        foreach (var basic in _play.Basics)
        {
            var source = FindSource(basic.Item);
            if (source == null || source.Capacity < basic.Rate / 2)
            {
                var step = Supply(basic.Item);
                if (step != null)
                {
                    step.Goal = _play.BasicsGoal;
                    step.Why = basic.Why;
                }
                put(step, basic.Why);
            }
        }
    }

    /// <summary>The step to a research that isn't done: the first that can be started on the way to it. Null when it is under way.</summary>
    /// <param name="coming">Research to take as done, for a step that waits its turn after it.</param>
    private Step? Research(int tech, ICollection<int>? coming = null)
    {
        if (FirstOpen(tech, [.. coming ?? []]) is not int id || id == _facts.Research.Current || _facts.Research.Queue.Contains(id))
        {
            return null;
        }
        var open = _book.Tech(id);
        var cost = string.Join(", ", open.Set.Select(s => $"{Words.Whole(Up(s.Count * open.Sets))} {_book.Name(s.Item)}"));
        return new Step
        {
            Key = $"research:{id}",
            Title = $"Research {open.Name}",
            Detail = $"{cost}. {(open.InLabs ? "" : "The mecha does this one itself. ")}Press T for the research screen.",
            Needs = open.InLabs ? [] : open.Set.Select(s => new Need(s.Item, Up(s.Count * open.Sets))).ToList(),
        };
    }

    /// <summary>The research that opens a recipe: one on the way to the end, else the cheapest.</summary>
    private Step? Unlock(BookRecipe recipe)
    {
        var opener = _book.Openers(recipe.Id)
            .OrderBy(t => _onPath.Contains(t.Id) ? 0 : 1)
            .ThenBy(t => t.Hash)
            .FirstOrDefault();
        return opener == null ? null : Research(opener.Id);
    }

    /// <summary>What the mecha researches from the bag: craft it, or take it from a box.</summary>
    private Step? ForTheBag(int item, int count)
    {
        if (count <= 0 || Carried(item) >= count)
        {
            return null;
        }
        var stocked = _facts.Planets.FirstOrDefault(p => p.Stock.TryGetValue(item, out var s) && s.Count + Carried(item) >= count);
        if (stocked != null)
        {
            return new Step
            {
                Key = $"take:{item}",
                Title = $"Take {Words.Whole(count)} {_book.Name(item)} with you",
                Detail = "The mecha researches this itself, from what you carry.",
                Needs = [new Need(item, count)],
                At = stocked.Stock[item].At,
                AtName = "Where they lie",
            };
        }
        return ByHand(item, count - Carried(item)) ?? Supply(item);
    }

    /// <summary>Crafting something in the mecha, with the ore and the like it takes; null when it can't be made by hand.</summary>
    private Step? ByHand(int item, int count)
    {
        var raw = new Dictionary<int, int>();
        var bag = _facts.Player.Bag.ToDictionary(b => b.Key, b => b.Value);
        if (!Break(item, count, raw, bag, 0))
        {
            return null;
        }
        return new Step
        {
            Key = $"craft:{item}",
            Title = $"Craft {Words.Whole(count)} {_book.Name(item)} by hand",
            Detail = raw.Keys.Any(r => _book.Items[r].Mined) ? "The mecha makes the parts too. Mine what is missing with a right click on a vein." : "The mecha makes the parts too.",
            Needs = raw.OrderByDescending(r => r.Value).Take(4).Select(r => new Need(r.Key, r.Value + Carried(r.Key))).ToList(),
        };
    }

    /// <summary>Breaks something down into what has to be mined or taken from a machine, after what the bag holds.</summary>
    private bool Break(int item, int count, Dictionary<int, int> raw, Dictionary<int, int> bag, int depth)
    {
        bag.TryGetValue(item, out var held);
        var use = depth == 0 ? 0 : Math.Min(held, count);
        bag[item] = held - use;
        count -= use;
        if (count == 0)
        {
            return true;
        }
        var recipe = _book.Recipe(item);
        if (_book.Items[item].Mined || recipe is not { ByHand: true } || !Open(recipe))
        {
            raw[item] = (raw.TryGetValue(item, out var sum) ? sum : 0) + count;
            return depth > 0 && (_book.Items[item].Mined || FindSource(item) != null);
        }
        var crafts = Up(count / (double)recipe.Yield(item));
        return depth < Deepest && recipe.In.All(one => Break(one.Item, one.Count * crafts, raw, bag, depth + 1));
    }
}
