namespace Dsp.Guide;

/// <summary>
/// One look at the game: plain numbers, with nothing of the game's own in them, so that a situation can be
/// made up, written down and judged without the game. It holds only what the player can see for themselves.
/// </summary>
public sealed class Facts
{
    public long Tick { get; set; }

    /// <summary>Whether the Dark Fog attacks in this game: it is on, and not set to passive.</summary>
    public bool DarkFog { get; set; }

    public bool MissionDone { get; set; }

    /// <summary>What a vein loses for one item dug, of 1; research brings it down.</summary>
    public double OrePerItem { get; set; } = 1;

    public PlayerFacts Player { get; set; } = new();

    public ResearchFacts Research { get; set; } = new();

    /// <summary>The planets the player has built on, and those whose ore the game shows them.</summary>
    public List<PlanetFacts> Planets { get; set; } = [];

    /// <summary>The Dark Fog's hives at stars where the player has built.</summary>
    public List<HiveFacts> Hives { get; set; } = [];

    /// <summary>What the Dyson swarms and spheres give, in megawatts.</summary>
    public double DysonPower { get; set; }

    public double Hours => Tick / 216000.0;
}

/// <summary>A spot on a planet, from the planet's centre in metres.</summary>
public sealed class Place
{
    public int Planet { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    public double Z { get; set; }
}

public sealed class PlayerFacts
{
    /// <summary>The planet the player is on; 0 in space.</summary>
    public int Planet { get; set; }

    /// <summary>The star the player is at; 0 between stars.</summary>
    public int Star { get; set; }

    public Place? At { get; set; }

    /// <summary>What the mecha's core holds, of 1.</summary>
    public double Energy { get; set; }

    /// <summary>Energy in the fuel chamber, burning or waiting, in core loads.</summary>
    public double Fuel { get; set; }

    public bool CanSail { get; set; }

    public bool CanWarp { get; set; }

    /// <summary>Warpers in the mecha and in the bag.</summary>
    public int Warpers { get; set; }

    /// <summary>The star the player has marked to fly to; 0 when none is.</summary>
    public int HeadedFor { get; set; }

    public string HeadedForName { get; set; } = "";

    /// <summary>Light years to that star.</summary>
    public double HeadedForAway { get; set; }

    /// <summary>The bag and the logistics slots, by item.</summary>
    public Dictionary<int, int> Bag { get; set; } = [];
}

public sealed class ResearchFacts
{
    /// <summary>The research that runs; 0 when none does.</summary>
    public int Current { get; set; }

    public long Needed { get; set; }

    public long Uploaded { get; set; }

    public List<int> Queue { get; set; } = [];

    public HashSet<int> Done { get; set; } = [];

    /// <summary>The recipes that are open.</summary>
    public HashSet<int> Recipes { get; set; } = [];
}

public sealed class PlanetFacts
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public int Star { get; set; }

    public string StarName { get; set; } = "";

    /// <summary>Light years from the player's star, or from where they are between stars.</summary>
    public double Away { get; set; }

    /// <summary>Whether the player has built here.</summary>
    public bool Built { get; set; }

    /// <summary>Whether it is a gas giant, with room for orbital collectors and nothing else.</summary>
    public bool Gas { get; set; }

    public double Wind { get; set; }

    public double Sun { get; set; }

    /// <summary>What the pumps of this planet can draw; 0 where there is no sea.</summary>
    public int Sea { get; set; }

    /// <summary>Machines by the recipe they are set to.</summary>
    public Dictionary<int, MachineGroup> Machines { get; set; } = [];

    /// <summary>Miners, oil extractors, pumps and collectors by what they bring.</summary>
    public Dictionary<int, MachineGroup> Miners { get; set; } = [];

    /// <summary>Machines that have no recipe yet.</summary>
    public int Unset { get; set; }

    public Place? UnsetAt { get; set; }

    public LabFacts Labs { get; set; } = new();

    public List<PatchFacts> Patches { get; set; } = [];

    public List<GridFacts> Grids { get; set; } = [];

    /// <summary>Boxes, tanks and stations, by item.</summary>
    public Dictionary<int, StockFacts> Stock { get; set; } = [];

    /// <summary>Made a minute, by item, over the last ten minutes of the game's own statistics.</summary>
    public Dictionary<int, double> Made { get; set; } = [];

    /// <summary>Used a minute, by item.</summary>
    public Dictionary<int, double> Used { get; set; } = [];

    public DefenceFacts Defence { get; set; } = new();

    public LaunchFacts Launchers { get; set; } = new();
}

/// <summary>Why a machine does not run at full speed, the first that holds.</summary>
public enum Trouble
{
    None,

    /// <summary>No power line reaches it.</summary>
    Unplugged,

    /// <summary>Its grid gives so little that it stands.</summary>
    NoPower,

    /// <summary>It waits for something it is made of.</summary>
    Starved,

    /// <summary>What it made is not taken away.</summary>
    Full,

    /// <summary>A miner whose veins are used up.</summary>
    Dry,
}

/// <summary>Machines of one planet that do the same work.</summary>
public sealed class MachineGroup
{
    public int Count { get; set; }

    /// <summary>The item of the kind of machine most of them are.</summary>
    public int Machine { get; set; }

    /// <summary>What they could make a minute, all running: crafts for a recipe, items for miners.</summary>
    public double Capacity { get; set; }

    /// <summary>How many of them have which trouble; those that run are under None.</summary>
    public Dictionary<Trouble, int> States { get; set; } = [];

    /// <summary>One of them for each trouble.</summary>
    public Dictionary<Trouble, Place> At { get; set; } = [];

    /// <summary>How many wait for each item.</summary>
    public Dictionary<int, int> Missing { get; set; } = [];

    /// <summary>How many are full of each product.</summary>
    public Dictionary<int, int> Blocked { get; set; } = [];

    public int In(Trouble trouble)
    {
        return States.TryGetValue(trouble, out var count) ? count : 0;
    }
}

/// <summary>The labs of one planet that do research.</summary>
public sealed class LabFacts
{
    public int Count { get; set; }

    public int NoPower { get; set; }

    /// <summary>How many labs hold each matrix.</summary>
    public Dictionary<int, int> With { get; set; } = [];

    public Place? At { get; set; }

    public Place? NoPowerAt { get; set; }

    /// <summary>For each matrix, a lab that has none.</summary>
    public Dictionary<int, Place> Without { get; set; } = [];
}

/// <summary>Veins of one kind that lie together, or a gas giant's gas.</summary>
public sealed class PatchFacts
{
    public int Item { get; set; }

    /// <summary>Whether the game shows how much is in it. A patch in sight is known without that.</summary>
    public bool Counted { get; set; }

    /// <summary>Ore left, when it is counted. For oil, what it gives a minute.</summary>
    public double Amount { get; set; }

    /// <summary>Whether the game's settings make ore endless.</summary>
    public bool Endless { get; set; }

    public int Veins { get; set; }

    /// <summary>How many of its veins have a miner on them.</summary>
    public int Worked { get; set; }

    /// <summary>Where it is; null when the player can't know yet.</summary>
    public Place? At { get; set; }
}

public sealed class StockFacts
{
    public long Count { get; set; }

    /// <summary>The fullest of the places it lies in.</summary>
    public Place? At { get; set; }

    public long Most { get; set; }
}

/// <summary>One power grid. Energy is in megawatts, and stored energy in megajoules.</summary>
public sealed class GridFacts
{
    /// <summary>How much of what its machines ask for they get, of 1.</summary>
    public double Served { get; set; }

    public double Required { get; set; }

    /// <summary>What towers that charge the mecha ask for on top of that. It comes and goes with the player.</summary>
    public double Charging { get; set; }

    /// <summary>What its generators give whatever the hour: wind, fuel, heat and rays.</summary>
    public double Steady { get; set; }

    /// <summary>What its solar panels give at each of so many hours of one turn of the planet, the first being now.</summary>
    public double[] Solar { get; set; } = [];

    /// <summary>Seconds from one of those hours to the next.</summary>
    public double HourSeconds { get; set; }

    public double Stored { get; set; }

    /// <summary>What its accumulators can hold.</summary>
    public double StoredMost { get; set; }

    /// <summary>Generators by their item.</summary>
    public Dictionary<int, int> Generators { get; set; } = [];

    /// <summary>Generators that burn fuel and have none, by their item.</summary>
    public Dictionary<int, int> Cold { get; set; } = [];

    public Place? ColdAt { get; set; }

    public Place? At { get; set; }
}

/// <summary>What the Dark Fog has on a planet, and what stands against it.</summary>
public sealed class DefenceFacts
{
    public List<BaseFacts> Bases { get; set; } = [];

    public List<TurretFacts> Turrets { get; set; } = [];

    /// <summary>The Dark Fog's relay stations on their way down to this planet.</summary>
    public int Landing { get; set; }

    public int Shields { get; set; }

    /// <summary>Signal towers, which let missile turrets reach what comes near them.</summary>
    public int SignalTowers { get; set; }

    /// <summary>Buildings the Dark Fog destroyed that are still marked to be built again.</summary>
    public int Destroyed { get; set; }

    public Place? DestroyedAt { get; set; }

    /// <summary>What a building that was destroyed is built again with, by item.</summary>
    public Dictionary<int, int> DestroyedItems { get; set; } = [];
}

public sealed class BaseFacts
{
    public int Id { get; set; }

    public int Level { get; set; }

    /// <summary>How near its next attack is, of 1, as the game's monitor shows it.</summary>
    public double Threat { get; set; }

    /// <summary>Whether its units are on their way to the factory now.</summary>
    public bool Attacking { get; set; }

    public Place At { get; set; } = new();

    /// <summary>The player's building nearest to it.</summary>
    public Place? Nearest { get; set; }
}

/// <summary>Turrets of one kind that stand together.</summary>
public sealed class TurretFacts
{
    public int Item { get; set; }

    public int Count { get; set; }

    /// <summary>How many of them have nothing to fire.</summary>
    public int Empty { get; set; }

    public int NoPower { get; set; }

    /// <summary>What they fire: any of these.</summary>
    public int[] Ammo { get; set; } = [];

    public Place At { get; set; } = new();

    public Place? EmptyAt { get; set; }
}

public sealed class HiveFacts
{
    public int Star { get; set; }

    public string StarName { get; set; } = "";

    public string Name { get; set; } = "";

    public int Level { get; set; }

    public double Threat { get; set; }

    public bool Attacking { get; set; }
}

/// <summary>What sends sails and rockets up from a planet, and what brings their power down.</summary>
public sealed class LaunchFacts
{
    public int Ejectors { get; set; }

    public int EjectorsEmpty { get; set; }

    /// <summary>Ejectors that have no orbit to fire at.</summary>
    public int EjectorsUnset { get; set; }

    public Place? EjectorAt { get; set; }

    /// <summary>Ray receivers that make power, and those that make photons.</summary>
    public int ReceiversForPower { get; set; }

    public int ReceiversForPhotons { get; set; }

    public Place? ReceiverAt { get; set; }
}
