namespace Dsp.Guide;

public sealed partial class Judge
{
    /// <summary>
    /// What to do so that enough of an item comes: from a first machine to what holds the machines up, followed down to
    /// what is really missing. Null when enough comes, or when nothing can be said.
    /// </summary>
    private Step? Supply(int item)
    {
        if (_trail.Contains(item) || _trail.Count > Deepest)
        {
            return null;
        }
        _trail.Add(item);
        try
        {
            if (item == _play.Sails.Photon)
            {
                return Photons();
            }
            return FindSource(item) is { } source ? Improve(item, source) : SetUp(item);
        }
        finally
        {
            _trail.RemoveAt(_trail.Count - 1);
        }
    }

    private Step? Improve(int item, Source source)
    {
        var count = source.Count;
        var running = source.In(Trouble.None);
        bool Mostly(Trouble trouble)
        {
            var with = source.In(trouble);
            return with > 0 && (with * 2 >= count || running == 0);
        }

        var enough = source.Capacity * running / Math.Max(1, count) >= Wanted(item);
        if (enough)
        {
            return null;
        }
        if (Mostly(Trouble.Unplugged))
        {
            var (planet, group, _) = source.Worst(Trouble.Unplugged);
            return Connect(group.Machine, group.In(Trouble.Unplugged), group.At[Trouble.Unplugged], planet);
        }
        if (Mostly(Trouble.NoPower))
        {
            var (planet, group, _) = source.Worst(Trouble.NoPower);
            return Energize(group.Machine, group.In(Trouble.NoPower), group.At[Trouble.NoPower], planet);
        }
        if (Mostly(Trouble.Dry))
        {
            return Dig(item, Wanted(item));
        }
        if (Mostly(Trouble.Starved))
        {
            var (planet, group, recipe) = source.Worst(Trouble.Starved);
            return Feed(item, planet, group, recipe);
        }
        if (Mostly(Trouble.Full))
        {
            var (planet, group, _) = source.Worst(Trouble.Full);
            var other = group.Blocked
                .Where(b => b.Key != item)
                .OrderByDescending(b => b.Value)
                .Select(b => b.Key)
                .FirstOrDefault();
            return other != 0 && !group.Blocked.ContainsKey(item) ? UseUp(item, other, group, planet) : null;
        }
        return source.Capacity < Wanted(item) * 0.75 ? More(item, source) : null;
    }

    /// <summary>What machines wait for: brought from where it lies, or seen to in turn.</summary>
    private Step? Feed(int item, PlanetFacts planet, MachineGroup group, int recipe)
    {
        if (group.Missing.Count == 0)
        {
            return null;
        }
        var missing = group.Missing.OrderByDescending(m => m.Value).First().Key;
        var maker = _book.Name(group.Machine);
        if (_play.Gathered.Contains(missing))
        {
            return SetUp(item);
        }
        var at = group.At[Trouble.Starved];
        var what = $"the {Words.Many(maker)} for {_book.Name(item)}";
        var need = _book.Recipes[recipe].In.Where(i => i.Item == missing).Sum(_book.Recipes[recipe].Uses) * group.Capacity * _play.StockLasts;
        if (InStock(missing, planet.Id) >= Math.Max(100, need))
        {
            return Bring(missing, planet, at, what);
        }
        return Supply(missing) ?? (FindSource(missing) != null || InStock(missing) > 0 ? Bring(missing, planet, at, what) : null);
    }

    /// <summary>A line from where something is made or lies to where it is wanted.</summary>
    private Step Bring(int item, PlanetFacts to, Place? at, string where)
    {
        var name = _book.Name(item);
        var here = to.Stock.TryGetValue(item, out var stock) ? stock : null;
        var elsewhere = here == null || here.Count < 10
            ? _facts.Planets.Where(p => p.Id != to.Id && p.Stock.ContainsKey(item)).OrderByDescending(p => p.Stock[item].Count).FirstOrDefault()
            : null;
        var made = _facts.Planets.Any(p => p.Id == to.Id && FindSource(item) is { } s && s.Groups.Any(g => g.Planet == p));
        var send = Done(_play.ShipTech) ? "Send it with a logistics station." : "Carry some over.";
        var detail = here != null && here.Count >= (made ? 100 : 10)
            ? $"{Words.Rough(here.Count)} lie in boxes, tanks and stations on {to.Name}. Run a belt and a sorter to where they are missing."
            : made
                ? "It is made here, but doesn't get there. Look at the belts and sorters between the two."
                : elsewhere != null && (elsewhere.Stock[item].Count >= 100 || FindSource(item) == null)
                    ? $"{Words.Rough(elsewhere.Stock[item].Count)} lie on {elsewhere.Name}. {send}"
                    : $"It is made on {MadeOn(item)}. {send}";
        return new Step
        {
            Key = $"bring:{item}:{to.Id}",
            Title = $"Bring {name} to {where}",
            Detail = detail,
            At = at,
            AtName = "Where it is missing",
            Planet = to.Id,
        };
    }

    private string MadeOn(int item)
    {
        return FindSource(item)?.Groups.OrderByDescending(g => g.Group.Count).First().Planet.Name ?? "another planet";
    }

    private Step UseUp(int item, int other, MachineGroup group, PlanetFacts planet)
    {
        var name = _book.Name(other);
        return new Step
        {
            Key = $"useup:{other}",
            Title = $"Take the {name} away",
            Detail = $"{Words.Of(group.In(Trouble.Full), _book.Name(group.Machine))} for {_book.Name(item)} stand still: they are full of {name}. Store it, burn it or use it.",
            At = group.At[Trouble.Full],
            AtName = "One that is full",
            Planet = planet.Id,
        };
    }

    private Step? More(int item, Source source)
    {
        var (planet, group, recipeId) = source.Groups.OrderByDescending(g => g.Group.Count).First();
        if (group.Machine == _play.Collector)
        {
            if (Collect(item, source) is { } collectors)
            {
                return collectors;
            }
            // Every gas giant in use is full: machines have to make the rest.
            var others = source.Groups.Where(g => g.Recipe != 0).OrderByDescending(g => g.Group.Count).ToList();
            if (others.Count == 0)
            {
                return SetUp(item);
            }
            (planet, group, recipeId) = others[0];
        }
        if (recipeId == 0)
        {
            return Dig(item, Wanted(item) - source.Capacity);
        }
        var recipe = _book.Recipes[recipeId];
        var each = Math.Max(0.01, Each(group.Machine, recipe, item));
        var more = AtOnce((Wanted(item) - source.Capacity) / each);
        return new Step
        {
            Key = $"more:{item}",
            Title = $"Add {Words.Of(more, _book.Name(group.Machine))} for {_book.Name(item)}",
            Detail = $"What stands makes {Words.Whole(source.Capacity)} a minute; {Words.Whole(Wanted(item))} are wanted.",
            Needs = [new Need(group.Machine, more), new Need(_play.Sorter, more * (recipe.In.Count + 1))],
            At = source.Somewhere(),
            AtName = "Beside those you have",
            Planet = planet.Id,
        };
    }

    /// <summary>More collectors round a gas giant that has some and room for others; null when there is none.</summary>
    private Step? Collect(int item, Source source)
    {
        var (giant, some, _) = source.Groups
            .Where(g => g.Group.Machine == _play.Collector && g.Group.Count < _play.CollectorsRound)
            .OrderBy(g => g.Planet.Away)
            .FirstOrDefault();
        if (giant == null)
        {
            return null;
        }
        var each = Math.Max(0.01, some.Capacity / some.Count);
        var more = Math.Min(_play.CollectorsRound - some.Count, AtOnce((Wanted(item) - source.Capacity) / each));
        return new Step
        {
            Key = $"collect:{item}:{giant.Id}",
            Title = $"Add {Words.Of(more, _book.Name(_play.Collector))} for {_book.Name(item)}",
            Detail = $"They go round the middle of {giant.Name}. What stands brings {Words.Whole(source.Capacity)} a minute; {Words.Whole(Wanted(item))} are wanted.",
            Needs = [new Need(_play.Collector, more)],
            Planet = giant.Id,
        };
    }

    /// <summary>The first machines for an item that nothing makes: what it is made of comes first.</summary>
    private Step? SetUp(int item)
    {
        if (_book.Items[item].Mined)
        {
            return Dig(item, Wanted(item));
        }
        if (_book.Recipe(item) is not { } recipe)
        {
            return null;
        }
        if (!Open(recipe))
        {
            // While its research is on the way, what it will be made of can be seen to.
            return Unlock(recipe) ?? recipe.In.Select(part => Supply(part.Item)).FirstOrDefault(step => step != null);
        }
        if (MachineFor(recipe.Kind) is not int machine)
        {
            return _play.Machines.TryGetValue(recipe.Kind, out var kinds) && _book.Recipe(kinds[kinds.Length - 1]) is { } first ? Unlock(first) : null;
        }
        foreach (var part in recipe.In)
        {
            // What comes back out of a recipe only has to be there once.
            if (FindSource(part.Item) != null || recipe.Yield(part.Item) > 0)
            {
                continue;
            }
            if (Supply(part.Item) is { } before)
            {
                return before;
            }
            // Nothing to do for a part that isn't there: it waits for research. Photons come from receivers, not from machines.
            if (part.Item != _play.Sails.Photon && InStock(part.Item) + Carried(part.Item) == 0)
            {
                return null;
            }
        }
        var each = Math.Max(0.01, Each(machine, recipe, item));
        var count = AtOnce(Wanted(item) / each);
        var crafts = count * each / Math.Max(1, recipe.Yield(item));
        var takes = string.Join(", ", recipe.In.Select(i => $"{Words.Whole(i.Count * crafts)} {_book.Name(i.Item)}"));
        return new Step
        {
            Key = $"make:{item}",
            Title = $"Make {_book.Name(item)} with {Words.Of(count, _book.Name(machine))}",
            Detail = recipe.Kind == "Fractionate"
                ? $"Run a full belt of {_book.Name(recipe.In[0].Item)} through them, round and round."
                : $"Each minute they take {takes}, and make {Words.Whole(count * each)}.",
            Needs = [new Need(machine, count), new Need(_play.Sorter, count * (recipe.In.Count + 1))],
            Planet = _home,
        };
    }

    /// <summary>Miners, extractors or pumps on the best spot the player knows of.</summary>
    private Step? Dig(int item, double rate)
    {
        var name = _book.Name(item);
        if (_facts.Planets.Where(p => p.Sea == item).OrderBy(p => p.Id == _home ? 0 : 1).ThenBy(p => p.Away).FirstOrDefault() is { } wet)
        {
            var pumps = AtOnce(rate / 50);
            return Unopened(_play.Pump, out var before) || Barred(wet, out before) ? before : new Step
            {
                Key = $"dig:{item}",
                Title = $"Put {Words.Of(pumps, _book.Name(_play.Pump))} on the shore for {name}",
                Needs = [new Need(_play.Pump, pumps)],
                Planet = wet.Id,
            };
        }
        var patches = _facts.Planets
            .SelectMany(p => p.Patches.Where(patch => patch.Item == item && patch.Worked < patch.Veins).Select(patch => (Planet: p, Patch: patch)))
            .ToList();
        if (patches.Count == 0)
        {
            return Look(item);
        }
        var oil = item == _play.Oil;
        var best = patches
            .OrderBy(p => p.Planet.Id == _home || p.Planet.Id == _facts.Player.Planet ? 0 : 1)
            .ThenBy(p => p.Planet.Away)
            .ThenBy(p => oil || p.Patch.Endless || !p.Patch.Counted || p.Patch.Amount >= _play.Supply.Worth ? 0 : 1)
            .ThenBy(p => p.Patch.At == null ? 1 : 0)
            .ThenBy(p => p.Patch.Worked > 0 ? 0 : 1)
            .ThenBy(p => oil ? -p.Patch.Amount : Near(p.Patch.At))
            .First();
        var tool = oil ? _play.Extractor : _play.Miner;
        var free = best.Patch.Veins - best.Patch.Worked;
        var fits = oil ? free : Up(free / (double)_play.VeinsPerMiner);
        var perMiner = _play.VeinsPerMiner * 30.0;
        var count = Math.Min(fits, AtOnce(oil ? fits : rate / perMiner));
        var holds = best.Patch.At == null ? $"There is some on {best.Planet.Name}. Look round for it." : null;
        if (best.Patch.Counted)
        {
            holds = oil ? $"It gives {Words.Whole(best.Patch.Amount)} a minute." : best.Patch.Endless ? "It never runs out." : $"{Words.Rough(best.Patch.Amount)} left in it.";
        }
        return Unopened(tool, out var first) || Barred(best.Planet, out first) ? first : new Step
        {
            Key = $"dig:{item}",
            Title = $"Put {Words.Of(count, _book.Name(tool))} on {name}",
            Detail = holds,
            Needs = [new Need(tool, count)],
            At = best.Patch.At,
            AtName = oil ? "Seep" : "Vein",
            Planet = best.Planet.Id,
        };
    }

    private double Near(Place? place)
    {
        if (place == null)
        {
            return double.MaxValue;
        }
        var at = _facts.Player.At;
        return at != null && at.Planet == place.Planet ? Words.Metres(at, place) : 0;
    }

    /// <summary>Whether a building can't be made yet, and the research to pick for it: none when that is on its way.</summary>
    private bool Unopened(int building, out Step? first)
    {
        first = null;
        if (_book.Recipe(building) is not { } recipe || Open(recipe))
        {
            return false;
        }
        first = Unlock(recipe);
        return true;
    }

    /// <summary>Whether the player can't get to a planet yet, and the research to pick for it: none when that is on its way.</summary>
    private bool Barred(PlanetFacts planet, out Step? first)
    {
        first = null;
        var player = _facts.Player;
        if (planet.Id == player.Planet || planet.Built)
        {
            return false;
        }
        if (planet.Star != player.Star && !player.CanWarp)
        {
            first = Research(_play.WarpTech);
            return true;
        }
        if (player.CanSail)
        {
            return false;
        }
        first = Research(_play.SailTech);
        return true;
    }

    /// <summary>Where to look for an ore that no known planet has.</summary>
    private Step? Look(int item)
    {
        if (!Done(_play.SeeTech))
        {
            return Research(_play.SeeTech);
        }
        return new Step
        {
            Key = $"look:{item}",
            Title = $"Find a planet with {_book.Name(item)}",
            Detail = "None that you can see has any free. Press V for the star map; more Cosmic Exploration shows further.",
        };
    }

    /// <summary>Power for machines that stand still for want of it: more for the planet when its main grid falls short, else a line to that.</summary>
    private Step Energize(int machine, int count, Place? at, PlanetFacts planet)
    {
        var main = planet.Grids.OrderByDescending(g => g.Required).FirstOrDefault();
        var step = main is { Served: < 0.98 } ? ForGrid(planet, main) : null;
        return step ?? Connect(machine, count, at, planet);
    }

    private Step Connect(int machine, int count, Place? at, PlanetFacts planet)
    {
        return new Step
        {
            Key = $"connect:{machine}:{planet.Id}",
            Title = $"Connect {Words.Of(count, _book.Name(machine))} to power",
            Detail = $"They get nothing: no line reaches them, or theirs has no generator. The main grid of {planet.Name} is a row of towers away.",
            Needs = [new Need(_play.Tower, Math.Max(1, count / 4))],
            At = at,
            AtName = "One without",
            Planet = planet.Id,
        };
    }

    /// <summary>Photons for antimatter: the swarm, and the receivers that turn its light into photons.</summary>
    private Step? Photons()
    {
        var sails = _play.Sails;
        if (!Done(sails.ReceiverTech))
        {
            return Research(sails.ReceiverTech);
        }
        var launch = _facts.Planets.Where(p => p.Built).Select(p => p.Launchers).ToList();
        var ejectors = launch.Sum(l => l.Ejectors);
        var photons = launch.Sum(l => l.ReceiversForPhotons);
        var light = Math.Max(photons, sails.Receivers / 2) * sails.PowerEach;
        if (_facts.DysonPower >= light)
        {
            return Receivers(launch, photons);
        }
        if (FindSource(sails.Sail) == null && Supply(sails.Sail) is { } first)
        {
            return first;
        }
        if (ejectors < sails.Ejectors / 2)
        {
            var more = sails.Ejectors - ejectors;
            return new Step
            {
                Key = "ejectors",
                Title = $"Build {Words.Of(more, _book.Name(sails.Ejector))}",
                Detail = $"They fire {Words.Many(_book.Name(sails.Sail))} up to the swarm. Open the Dyson editor (Y), make an orbit, and set them to it.",
                Needs = [new Need(sails.Ejector, more)],
                At = launch.Select(l => l.EjectorAt).FirstOrDefault(a => a != null),
                AtName = "Beside those you have",
                Planet = _home,
            };
        }
        if (launch.Sum(l => l.EjectorsUnset) * 2 >= ejectors)
        {
            return new Step
            {
                Key = "orbit",
                Title = $"Give the {Words.Many(_book.Name(sails.Ejector))} an orbit",
                Detail = "Open the Dyson editor (Y), make a swarm orbit, then pick it in each of them.",
                At = launch.Select(l => l.EjectorAt).FirstOrDefault(a => a != null),
                AtName = "One without",
            };
        }
        if (launch.Sum(l => l.EjectorsEmpty) * 2 >= ejectors && Supply(sails.Sail) is { } feed)
        {
            return feed;
        }
        return new Step
        {
            Key = "swarm",
            Title = $"Keep firing {Words.Many(_book.Name(sails.Sail))}",
            Detail = $"The swarm gives {Words.Megawatts(_facts.DysonPower)}; {Words.Megawatts(light)} are wanted for the receivers.",
            At = launch.Select(l => l.EjectorAt).FirstOrDefault(a => a != null),
            AtName = "The ejectors",
        };
    }

    /// <summary>Receivers that make photons, once there is light for them; null when enough stand.</summary>
    private Step? Receivers(List<LaunchFacts> launch, int photons)
    {
        var sails = _play.Sails;
        if (photons >= sails.Receivers / 2)
        {
            return null;
        }
        if (!Done(sails.PhotonTech))
        {
            return Research(sails.PhotonTech);
        }
        var receiver = _book.Name(sails.Receiver);
        var toSwitch = Math.Min(launch.Sum(l => l.ReceiversForPower), sails.Receivers - photons);
        if (toSwitch > 0)
        {
            return new Step
            {
                Key = "photonmode",
                Title = $"Set {Words.Of(toSwitch, receiver)} to photons",
                Detail = "Open one and switch it from power to photon generation. They give no power then.",
                At = launch.Select(l => l.ReceiverAt).FirstOrDefault(a => a != null),
                AtName = "One that makes power",
            };
        }
        return new Step
        {
            Key = "receivers",
            Title = $"Build {Words.Of(sails.Receivers - photons, receiver)} for photons",
            Detail = "They work where the sun stands high for long: near the poles, or on a planet close to the star.",
            Needs = [new Need(sails.Receiver, sails.Receivers - photons)],
            Planet = _home,
        };
    }
}
