namespace Dsp.Extract;

/// <summary>
/// One change to a save that the game's own code makes, with everything named by the game's ids.
/// Latitude and longitude are in degrees, north and east positive.
/// </summary>
public abstract record GameEdit(int Planet);

/// <summary>Stands the player on a planet: at a place, or where the game sets a traveller down.</summary>
public sealed record MovePlayer(int Planet, double? Latitude, double? Longitude) : GameEdit(Planet);

/// <summary>
/// Takes buildings down, with the sorters and belt ends the game takes down with them. They and what
/// they hold go to the player, or away for good with <paramref name="Discard"/>.
/// </summary>
public sealed record RemoveBuildings(int Planet, IReadOnlyList<int> Buildings, bool Discard) : GameEdit(Planet);

/// <summary>
/// Where a building or a blueprint goes: the point of the planet's grid nearest to a place, or with
/// <paramref name="Within"/> the nearest one that many metres around it that the game takes.
/// </summary>
public sealed record BuildPlace(double Latitude, double Longitude, double Within);

/// <summary>
/// Puts up what a blueprint holds, where the game would let the player.
/// With <paramref name="Planned"/> the buildings wait for drones and items; otherwise they stand, and cost nothing.
/// </summary>
public sealed record AddBlueprint(int Planet, BuildPlace Place, string Blueprint, int QuarterTurns, bool Planned) : GameEdit(Planet);

/// <summary>Puts up one building, where the game would let the player.</summary>
public sealed record AddBuilding(int Planet, BuildPlace Place, int Item, int Recipe, double Yaw, bool Planned) : GameEdit(Planet);
