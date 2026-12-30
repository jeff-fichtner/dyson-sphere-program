namespace Dsp.Extract;

/// <summary>The parts of a save that can be edited; everything between them is carried over untouched.</summary>
internal enum SavePartKind
{
    History,

    /// <summary>The planet the player is on, where the player stands and what is held in the hand.</summary>
    PlayerPlace,
    Mecha,
    Inventory,
    LogisticsPackage,

    /// <summary>The player's soil, one number.</summary>
    Soil,

    /// <summary>The planet's lookup of standing things by place, which holds planned buildings too.</summary>
    StaticHash,

    /// <summary>The buildings standing and the buildings planned, with their connections.</summary>
    Entities,
    Veins,
    Splitters,
    Storages,
    Sorters,
    Assemblers,
    Labs,
    Stations,
}

/// <summary>
/// Where a part lies in the file: from <see cref="Start"/> up to <see cref="End"/>.
/// <see cref="Planet"/> is 0 for a part that belongs to no planet. <see cref="Detail"/> is the number
/// the part's layout depends on and doesn't hold itself: the version of the block around it, or a count.
/// </summary>
internal sealed record SavePartLocation(SavePartKind Kind, int Planet, long Start, long End, int Detail)
{
    public string Name => Planet == 0 ? Kind.ToString() : $"{Kind} of planet {Planet}";
}

/// <summary>Where the editable parts of one save lie, in the order the file holds them.</summary>
internal sealed class SaveMap
{
    private readonly List<SavePartLocation> _parts = [];
    private readonly List<long> _planetEnds = [];

    public IReadOnlyList<SavePartLocation> Parts => _parts;

    /// <summary>Where each planet's factory ends, in the order the file holds them.</summary>
    public IReadOnlyList<long> PlanetEnds => _planetEnds;

    public void EndPlanet(long end)
    {
        _planetEnds.Add(end);
    }

    public void Add(SavePartKind kind, long start, long end, int planet = 0, int detail = 0)
    {
        _parts.Add(new SavePartLocation(kind, planet, start, end, detail));
    }

    public SavePartLocation Find(SavePartKind kind, int planet = 0)
    {
        return _parts.FirstOrDefault(p => p.Kind == kind && p.Planet == planet)
            ?? throw new KeyNotFoundException(planet == 0
                ? $"The save has no {kind} part"
                : $"The save has no factory on planet {planet}");
    }
}
