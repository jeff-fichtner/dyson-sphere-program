namespace Dsp.Core.Saves;

/// <summary>
/// What a save says about itself before its world: the game build that wrote it, play time, when it
/// was saved, its screenshot, and how the galaxy was created (seed, stars, resources, combat).
/// </summary>
public sealed record SaveHeader
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public required long SizeBytes { get; init; }

    /// <summary>False when the file is shorter or longer than the size it records (still being written, or cut off).</summary>
    public required bool Complete { get; init; }

    public required int HeaderVersion { get; init; }
    public required string GameVersion { get; init; }

    /// <summary>Game time played, from the save's tick count (60 ticks a second).</summary>
    public required TimeSpan PlayTime { get; init; }

    public required DateTime SavedAt { get; init; }
    public required bool Sandbox { get; init; }

    /// <summary>True for a game without Dark Fog combat.</summary>
    public required bool Peaceful { get; init; }

    public required int ScreenshotBytes { get; init; }
    public GalaxyDescription? Galaxy { get; init; }
}

/// <summary>How the galaxy was created.</summary>
public sealed record GalaxyDescription
{
    public required DateTime CreatedAt { get; init; }
    public required string CreatedWithVersion { get; init; }
    public required int Seed { get; init; }
    public required int StarCount { get; init; }

    /// <summary>Resource multiplier as the game stores it: 1 is normal; the game shows 100 as infinite.</summary>
    public required double ResourceMultiplier { get; init; }

    public CombatDescription? Combat { get; init; }

    /// <summary>The goal set at creation, as the game's goal level number; null for saves from before goals.</summary>
    public int? GoalLevel { get; init; }

    /// <summary>The save data's patch number, written beside the galaxy description; old patches get fix-ups on load.</summary>
    public int DataPatch { get; init; }

    /// <summary>The save data's format number: which blocks follow (the galaxy's runtime block from 13 on).</summary>
    public int DataVersion { get; init; }
}

/// <summary>Dark Fog settings chosen at creation, as the game stores them.</summary>
public sealed record CombatDescription(
    double Aggressiveness,
    double InitialLevel,
    double InitialGrowth,
    double InitialColonize,
    double MaxDensity,
    double GrowthSpeed,
    double PowerThreat,
    double BattleThreat,
    double BattleExperience);

/// <summary>One research as a save holds it: done or not, its level, and its hashes.</summary>
public sealed record ResearchState(bool Unlocked, int Level, int MaxLevel, long HashUploaded, long HashNeeded);
