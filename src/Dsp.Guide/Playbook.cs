using Newtonsoft.Json;

namespace Dsp.Guide;

/// <summary>
/// The judgment that is not in the code: <c>playbook.json</c>. A value that is missing, or one that is not known here,
/// stops with its name.
/// </summary>
[JsonObject(ItemRequired = Required.Always)]
public sealed class Playbook
{
    public List<string> Order { get; set; } = [];

    public List<PackRule> Packs { get; set; } = [];

    public List<BasicRule> Basics { get; set; } = [];

    public string BasicsGoal { get; set; } = "";

    public List<Milestone> Path { get; set; } = [];

    public List<RecipeRule> Recipes { get; set; } = [];

    public Dictionary<string, int[]> Machines { get; set; } = [];

    public int ResearchLab { get; set; }

    public int Miner { get; set; }

    public int Extractor { get; set; }

    /// <summary>The oil that extractors bring up.</summary>
    public int Oil { get; set; }

    public int Pump { get; set; }

    public int Collector { get; set; }

    /// <summary>How many collectors fit round one gas giant.</summary>
    public int CollectorsRound { get; set; }

    public int Sorter { get; set; }

    /// <summary>What grows, and no machine brings in.</summary>
    public int[] Gathered { get; set; } = [];

    public int Tower { get; set; }

    public int VeinsPerMiner { get; set; }

    public int AtOnce { get; set; }

    public double Spare { get; set; }

    public double FractionatorMakes { get; set; }

    public double StockLasts { get; set; }

    public List<BuildingRule> Buildings { get; set; } = [];

    /// <summary>The matrix whose making by machine says that buildings can be made by machine too.</summary>
    public int BuildingsAfter { get; set; }

    public string BuildingsGoal { get; set; } = "";

    public SailRules Sails { get; set; } = new();

    public PowerRules Power { get; set; } = new();

    public MechaRules Mecha { get; set; } = new();

    public SafetyRules Safety { get; set; } = new();

    public SupplyRules Supply { get; set; } = new();

    public int SailTech { get; set; }

    public int SeeTech { get; set; }

    public int WarpTech { get; set; }

    public int ShipTech { get; set; }

    public LookRules Look { get; set; } = new();

    /// <summary>
    /// Newtonsoft works out which values are required the first time it reads this type, and until that is done a second
    /// thread is told that none are. So one reads at a time.
    /// </summary>
    private static readonly object OneAtATime = new();

    public static Playbook Load(string file)
    {
        return Parse(File.ReadAllText(file), file);
    }

    public static Playbook Parse(string text, string name)
    {
        var strict = new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error, ObjectCreationHandling = ObjectCreationHandling.Replace };
        Playbook play;
        try
        {
            lock (OneAtATime)
            {
                play = JsonConvert.DeserializeObject<Playbook>(text, strict) ?? throw new InvalidDataException($"{name} is empty");
            }
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{name} can't be read: {e.Message}", e);
        }
        var kinds = Judge.Kinds;
        return play.Order.Count == kinds.Count && kinds.All(play.Order.Contains)
            ? play
            : throw new InvalidDataException($"{name}: \"order\" has to name each of these once: {string.Join(", ", kinds)}");
    }
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class PackRule
{
    public int Item { get; set; }

    public string Name { get; set; } = "";

    public int Labs { get; set; }

    public double Pace { get; set; }

    public string Goal { get; set; } = "";
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class BasicRule
{
    public int Item { get; set; }

    public string Name { get; set; } = "";

    public double Rate { get; set; }

    public string Why { get; set; } = "";
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class Milestone
{
    public int Tech { get; set; }

    public string Name { get; set; } = "";

    public string Goal { get; set; } = "";

    [JsonProperty(Required = Required.Default)]
    public string? Why { get; set; }
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class RecipeRule
{
    public int Item { get; set; }

    public string Name { get; set; } = "";

    public int Recipe { get; set; }

    public string RecipeName { get; set; } = "";
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class BuildingRule
{
    public int Item { get; set; }

    public string Name { get; set; } = "";

    public double Rate { get; set; }

    public string Why { get; set; } = "";
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class SailRules
{
    public int Photon { get; set; }

    public int Sail { get; set; }

    public int Ejector { get; set; }

    public int Receiver { get; set; }

    public int PhotonTech { get; set; }

    public int ReceiverTech { get; set; }

    public int Ejectors { get; set; }

    public int Receivers { get; set; }

    public double PowerEach { get; set; }

    public string Goal { get; set; } = "";
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class PowerRules
{
    public string Goal { get; set; } = "";

    public double Full { get; set; }

    public double Down { get; set; }

    public double Spare { get; set; }

    public double Least { get; set; }

    public List<GeneratorRule> Generators { get; set; } = [];

    /// <summary>Minutes that fuel in boxes has to last for the plants it is meant for.</summary>
    public double FuelLasts { get; set; }

    public double Weak { get; set; }

    public int AtOnce { get; set; }

    public int Accumulator { get; set; }
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class GeneratorRule
{
    public int Item { get; set; }

    public string Name { get; set; } = "";

    [JsonProperty(Required = Required.Default)]
    public int[] Fuel { get; set; } = [];
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class MechaRules
{
    public string Goal { get; set; } = "";

    public double Empty { get; set; }

    public double Low { get; set; }

    public double Flight { get; set; }

    public int[] Fuel { get; set; } = [];

    public int FuelCount { get; set; }

    public double FlightFuel { get; set; }

    public int Warper { get; set; }

    public int Warpers { get; set; }
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class SafetyRules
{
    public string Goal { get; set; } = "";

    public double Threat { get; set; }

    public double Near { get; set; }

    /// <summary>The turret that signal towers guide, and the tower.</summary>
    public int Guided { get; set; }

    public int SignalTower { get; set; }

    public List<LevelRule> Turrets { get; set; } = [];

    public List<TurretRule> Kinds { get; set; } = [];

    public int Load { get; set; }

    public List<DefenceResearch> Research { get; set; } = [];

    public int Shield { get; set; }

    public int HiveLevel { get; set; }

    public double HiveThreat { get; set; }

    /// <summary>How many turrets hold a side against a base of this level.</summary>
    public int TurretsAt(int level)
    {
        return Turrets.Last(t => level >= t.From).Count;
    }
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class LevelRule
{
    public int From { get; set; }

    public int Count { get; set; }
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class TurretRule
{
    public int Item { get; set; }

    public string Name { get; set; } = "";

    public int[] Takes { get; set; } = [];
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class DefenceResearch
{
    public int Level { get; set; }

    public int Tech { get; set; }

    public string Name { get; set; } = "";

    public string Why { get; set; } = "";
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class SupplyRules
{
    public string Goal { get; set; } = "";

    public double Hours { get; set; }

    public double Worth { get; set; }

    public int[] Ores { get; set; } = [];
}

[JsonObject(ItemRequired = Required.Always)]
public sealed class LookRules
{
    public double Every { get; set; }

    public double Slice { get; set; }
}
