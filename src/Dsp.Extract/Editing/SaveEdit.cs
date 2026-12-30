using System.ComponentModel;

namespace Dsp.Extract;

/// <summary>What an edit changes.</summary>
public enum SaveEditKind
{
    Items,
    Research,
    Queue,
    Veins,
    Building,
    Move,
    Add,
    Remove,
}

/// <summary>
/// One change to a save. <see cref="Kind"/> says what is changed; the other fields say which one and
/// to what, and an edit that lacks one its kind needs is refused.
/// </summary>
public sealed record SaveEdit
{
    [Description("Items: how many of an item something holds. Research: research done, up to a level. Queue: the research queue. Veins: what a vein group holds. Building: a building's settings. Move: the player to another place or planet. Add: a building or a blueprint put up, where the game would let the player. Remove: buildings taken down.")]
    public required SaveEditKind Kind { get; init; }

    [Description("Items (when a building holds them), Veins, Building, Move, Add, Remove: the planet's id, star number × 100 + planet number.")]
    public int? Planet { get; init; }

    [Description("Items, Building: the building's id on its planet, as inspect_save gives it.")]
    public int? BuildingId { get; init; }

    [Description("Items without a building: \"inventory\" (also for soil), or \"logistics\" for the logistics slots beside it.")]
    public string? Holder { get; init; }

    [Description("Items: the item, by English name or id. Building: the item a station slot is for, or \"none\" to empty the slot. Add: the building to put up.")]
    public string? Item { get; init; }

    [Description("Items: how many of the item it holds after the edit, in all. Veins: how much the group holds after the edit, in all, as inspect_save shows it.")]
    public long? Amount { get; init; }

    [Description("Research: the research, by English name or id. Upgrades with several levels share one name: the level picks which.")]
    public string? Research { get; init; }

    [Description("Research: the last level done after the edit; the next one when left out. Research without levels has 1.")]
    public int? Level { get; init; }

    [Description("Queue: the whole queue after the edit, in order, by English names or ids (a name means its next level); empty for none.")]
    public IReadOnlyList<string>? Queue { get; init; }

    [Description("Veins: the vein group's number, as inspect_save gives it.")]
    public int? VeinGroup { get; init; }

    [Description("Building: the recipe a machine or lab makes, by English name or id, or \"none\". Add: what the building makes.")]
    public string? Recipe { get; init; }

    [Description("Building: true sets a lab to research; false stops one that does.")]
    public bool? Researching { get; init; }

    [Description("Building: what sprayed inputs do in a machine or lab: true for speed, false for extra products.")]
    public bool? SpeedUp { get; init; }

    [Description("Building: the item a sorter moves, or a splitter lets out of its priority output, by English name or id, or \"none\".")]
    public string? Filter { get; init; }

    [Description("Building: how many of a storage box's slots are blocked, from the last one back.")]
    public int? BlockedSlots { get; init; }

    [Description("Building: which of a station's item slots the item, limit, local and remote settings are for, from 1.")]
    public int? Slot { get; init; }

    [Description("Building: how many of the item a station slot may hold.")]
    public int? Limit { get; init; }

    [Description("Building: what a station slot does on its planet: \"supply\", \"demand\" or \"storage\".")]
    public string? Local { get; init; }

    [Description("Building: what an interstellar station's slot does between planets: \"supply\", \"demand\" or \"storage\".")]
    public string? Remote { get; init; }

    [Description("Move, Add: degrees north. Move without a place sets the player down where the game's own fast travel would.")]
    public double? Latitude { get; init; }

    [Description("Move, Add: degrees east.")]
    public double? Longitude { get; init; }

    [Description("Add: how many metres around the place to look for the nearest spot the game takes; left out, only the grid point at the place itself.")]
    public double? Within { get; init; }

    [Description("Add: a blueprint instead of a building, by its path as list_blueprints shows it, or its own text.")]
    public string? Blueprint { get; init; }

    [Description("Add, a blueprint: quarter turns clockwise, 0 to 3.")]
    public int? Turns { get; init; }

    [Description("Add, a building: degrees turned clockwise.")]
    public double? Yaw { get; init; }

    [Description("Add: true leaves the buildings planned, for drones to build from what the player carries; otherwise they stand at once and cost nothing.")]
    public bool? Planned { get; init; }

    [Description("Remove: the buildings' ids on their planet, as inspect_save gives them. Sorters and belt ends attached to them come down too, as in the game.")]
    public IReadOnlyList<int>? BuildingIds { get; init; }

    [Description("Remove: true throws the buildings and what they hold away; otherwise it all goes to the inventory, and what doesn't fit refuses the edit.")]
    public bool? Discard { get; init; }
}

/// <summary>One value an edit changed, as it was and as it is in the new save.</summary>
public sealed record SaveChange(string Where, string What, object? Old, object? New);

/// <summary>A changed copy of a save: what changed in it, what was compared, and what it was checked for.</summary>
public sealed record EditedSave(
    string Path,
    long SizeBytes,
    IReadOnlyList<SaveChange> Changes,
    IReadOnlyList<string> PartsChanged,
    long BytesComparedUnchanged,
    IReadOnlyList<string> Checks);
