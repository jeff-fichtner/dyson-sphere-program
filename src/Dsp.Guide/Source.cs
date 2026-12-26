namespace Dsp.Guide;

public sealed partial class Judge
{
    /// <summary>Everything that makes or digs one item, on every planet.</summary>
    private sealed class Source
    {
        public List<(PlanetFacts Planet, MachineGroup Group, int Recipe)> Groups { get; } = [];

        /// <summary>Items a minute, all of them running.</summary>
        public double Capacity { get; set; }

        public int Count => Groups.Sum(g => g.Group.Count);

        public int Machine => Groups.OrderByDescending(g => g.Group.Count).First().Group.Machine;

        public int In(Trouble trouble)
        {
            return Groups.Sum(g => g.Group.In(trouble));
        }

        /// <summary>The planet's machines with the most of a trouble.</summary>
        public (PlanetFacts Planet, MachineGroup Group, int Recipe) Worst(Trouble trouble)
        {
            return Groups.OrderByDescending(g => g.Group.In(trouble)).First();
        }

        /// <summary>One of them to show: one with a trouble first.</summary>
        public Place? Somewhere()
        {
            var most = Groups.OrderByDescending(g => g.Group.Count).First().Group;
            foreach (var trouble in new[] { Trouble.None, Trouble.Starved, Trouble.Full, Trouble.NoPower, Trouble.Unplugged, Trouble.Dry })
            {
                if (most.At.TryGetValue(trouble, out var place))
                {
                    return place;
                }
            }
            return null;
        }
    }

    private Source? FindSource(int item)
    {
        if (_sources.TryGetValue(item, out var known))
        {
            return known;
        }
        var source = new Source();
        foreach (var planet in _facts.Planets)
        {
            foreach (var machines in planet.Machines)
            {
                if (!_book.Recipes.TryGetValue(machines.Key, out var recipe))
                {
                    continue;
                }
                // What a recipe gives back of what it takes is not made by it.
                var yield = recipe.Yield(item) - recipe.In.Where(i => i.Item == item).Sum(i => i.Count);
                if (yield > 0)
                {
                    source.Groups.Add((planet, machines.Value, recipe.Id));
                    source.Capacity += machines.Value.Capacity * yield;
                }
            }
            if (planet.Miners.TryGetValue(item, out var miners))
            {
                source.Groups.Add((planet, miners, 0));
                source.Capacity += miners.Capacity;
            }
        }
        var found = source.Count > 0 ? source : null;
        _sources[item] = found;
        return found;
    }
}
