using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dsp.Core.Game;

/// <summary>
/// The game's own tables, extracted from one installed game build: every item, recipe,
/// research and building, unlocked or not.
/// </summary>
public sealed class GameData
{
    /// <summary>
    /// The version of the extractor's output. A file written by another version is extracted
    /// again, so a change to what is extracted reaches the cache.
    /// </summary>
    public const int CurrentFormat = 9;

    /// <summary>The build the data came from, as the game names it (for example 0.10.35.29151).</summary>
    public required string GameVersion { get; init; }

    /// <summary>The extractor version that wrote this; 0 for a file written before the field existed.</summary>
    public int Format { get; init; }

    public required List<Item> Items { get; init; }
    public required List<Recipe> Recipes { get; init; }
    public required List<Tech> Techs { get; init; }
    public required List<Building> Buildings { get; init; }

    /// <summary>
    /// The game class holding each achievement's saved data, by achievement id, for the few that
    /// save any; a save's reader needs it to read past them.
    /// </summary>
    public required Dictionary<int, string> AchievementData { get; init; }

    /// <summary>Kinds of vein, by the vein type number saves use, with the item each is mined for.</summary>
    public required List<Vein> Veins { get; init; }

    /// <summary>
    /// How many buckets the game's planet hash tables have, from its built-in bucket map; a save's
    /// factories hold one row per bucket in each table. Zero in data that doesn't carry it, which
    /// a save's factory reader refuses.
    /// </summary>
    public int HashBuckets { get; init; }

    /// <summary>How a new game starts; null in data that doesn't carry it, which the opening planner refuses.</summary>
    public NewGameStart? NewGame { get; init; }

    private Dictionary<int, Item>? _items;
    private Dictionary<int, Recipe>? _recipes;
    private Dictionary<int, Tech>? _techs;
    private Dictionary<int, Building>? _buildingsByModel;
    private ILookup<int, Building>? _buildingsByItem;

    [JsonIgnore]
    public IReadOnlyDictionary<int, Item> ItemsById => _items ??= Items.ToDictionary(i => i.Id);

    [JsonIgnore]
    public IReadOnlyDictionary<int, Recipe> RecipesById => _recipes ??= Recipes.ToDictionary(r => r.Id);

    [JsonIgnore]
    public IReadOnlyDictionary<int, Tech> TechsById => _techs ??= Techs.ToDictionary(t => t.Id);

    [JsonIgnore]
    public IReadOnlyDictionary<int, Building> BuildingsByModel => _buildingsByModel ??= Buildings.ToDictionary(b => b.ModelIndex);

    [JsonIgnore]
    public ILookup<int, Building> BuildingsByItem => _buildingsByItem ??= Buildings.ToLookup(b => b.ItemId);

    /// <summary>An item's English name, or its internal name in brackets when the game has none.</summary>
    public string ItemName(int id)
    {
        return ItemsById.TryGetValue(id, out var item) ? item.Name : $"[item {id}]";
    }

    /// <summary>An item by its English name (any case) or its id.</summary>
    public Item FindItem(string nameOrId)
    {
        if (int.TryParse(nameOrId, System.Globalization.CultureInfo.InvariantCulture, out var id))
        {
            return ItemsById.TryGetValue(id, out var byId) ? byId : throw new KeyNotFoundException($"No item has id {id}");
        }
        return Items.FirstOrDefault(i => string.Equals(i.Name, nameOrId.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"No item is named \"{nameOrId}\"");
    }

    /// <summary>A recipe by its English name (any case) or its id.</summary>
    public Recipe FindRecipe(string nameOrId)
    {
        if (int.TryParse(nameOrId, System.Globalization.CultureInfo.InvariantCulture, out var id))
        {
            return RecipesById.TryGetValue(id, out var byId) ? byId : throw new KeyNotFoundException($"No recipe has id {id}");
        }
        return Recipes.FirstOrDefault(r => string.Equals(r.Name, nameOrId.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"No recipe is named \"{nameOrId}\"");
    }

    public string RecipeName(int id)
    {
        return RecipesById.TryGetValue(id, out var recipe) ? recipe.Name : $"[recipe {id}]";
    }

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
    };

    /// <summary>The format a file was written in, read alone: a file of another format may lack what this one needs.</summary>
    public static int FormatOf(string path)
    {
        using var stream = File.OpenRead(path);
        using var json = JsonDocument.Parse(stream);
        return json.RootElement.GetProperty("format").GetInt32();
    }

    public static GameData Load(string path)
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<GameData>(stream, Json)
            ?? throw new InvalidDataException($"{path} holds no game data");
    }

    public void Save(string path)
    {
        var temp = path + ".writing";
        using (var stream = File.Create(temp))
        {
            JsonSerializer.Serialize(stream, this, Json);
        }
        File.Move(temp, path, overwrite: true);
    }
}

public sealed record ItemCount(int Item, int Count);

public sealed record Item
{
    public required int Id { get; init; }
    public required string Name { get; init; }

    /// <summary>The name the game's tables use, before translation.</summary>
    public required string InternalName { get; init; }

    public required string Type { get; init; }

    /// <summary>Where the item sits in the replicator's grid: page, row and column as a four-digit number.</summary>
    public required int GridIndex { get; init; }

    public required int StackSize { get; init; }
    public required bool IsFluid { get; init; }
    public required bool CanBuild { get; init; }
    public required int ModelIndex { get; init; }
    /// <summary>The energy one of it gives as fuel, in joules; 0 for an item that isn't fuel.</summary>
    public required long HeatValue { get; init; }

    /// <summary>
    /// The kinds of generator it fuels, as bits the generators' fuel masks match: 1 chemical (thermal
    /// power plants), 2 nuclear (mini fusion), 4 antimatter (artificial stars); 0 for none.
    /// </summary>
    public int FuelType { get; init; }

    /// <summary>Whether a recipe using this item as an input can yield extra products when it is sprayed.</summary>
    public required bool Productive { get; init; }

    /// <summary>For a proliferator, its level (1, 2 or 4); for a catalyst, its strength; 0 otherwise.</summary>
    public required int Ability { get; init; }

    /// <summary>For a proliferator, how many items one of it sprays; for a building, its hit points.</summary>
    public required int HpMax { get; init; }
    public string? MiningFrom { get; init; }
    public string? ProduceFrom { get; init; }
    public string? Description { get; init; }
}

public enum RecipeType
{
    None = 0,
    Smelt = 1,
    Chemical = 2,
    Refine = 3,
    Assemble = 4,
    Particle = 5,
    Exchange = 6,
    PhotonStore = 7,
    Fractionate = 8,
    Research = 15,
}

public sealed record Recipe
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string InternalName { get; init; }

    /// <summary>The kind of building that makes it.</summary>
    public required RecipeType Type { get; init; }

    public required bool Handcraft { get; init; }

    /// <summary>
    /// True when the recipe is an alternative the player picks by name rather than the item's
    /// usual recipe (for example graphene from fire ice).
    /// </summary>
    public required bool Explicit { get; init; }

    /// <summary>Time for one cycle in game ticks (60 per second) at speed 1.</summary>
    public required int TimeSpend { get; init; }

    public required List<ItemCount> Inputs { get; init; }
    public required List<ItemCount> Outputs { get; init; }
    public required int GridIndex { get; init; }

    /// <summary>Proliferated inputs can speed this recipe up but never add extra output.</summary>
    public required bool NonProductive { get; init; }

    /// <summary>
    /// Sprayed inputs can yield extra products: the recipe allows it and every input item does. Any
    /// recipe can be sped up instead.
    /// </summary>
    public bool ExtraProducts { get; set; }

    /// <summary>The research that unlocks it; null when it is known from the start.</summary>
    public int? UnlockedBy { get; set; }

    public double Seconds => TimeSpend / 60.0;
}

public sealed record Tech
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string InternalName { get; init; }
    public required bool Published { get; init; }
    public required bool Hidden { get; init; }

    /// <summary>Kept for saves that have it done; the game offers it no more.</summary>
    public required bool Obsolete { get; init; }
    public required int Level { get; init; }
    public required int MaxLevel { get; init; }
    public required List<int> PreTechs { get; init; }
    public required List<int> PreTechsImplicit { get; init; }

    /// <summary>The items the research uses, each with the points the game lists for it (its ItemPoints).</summary>
    public required List<ItemCount> Cost { get; init; }

    public required long HashNeeded { get; init; }
    public required List<int> UnlockRecipes { get; init; }

    /// <summary>What it changes beside recipes: the game's number for each effect, with its size.</summary>
    public required List<TechEffect> Effects { get; init; }

    /// <summary>Items the player is given for it.</summary>
    public required List<ItemCount> Awards { get; init; }

    /// <summary>The research before it must be at its last level, not just started.</summary>
    public required bool PreTechsMax { get; init; }

    /// <summary>Labs can research it; the rest is researched by the mecha alone.</summary>
    public required bool InLabs { get; init; }

    /// <summary>What each level adds to the hash needed, times the level.</summary>
    public required long HashPerLevel { get; init; }

    /// <summary>What each level adds to the hash needed, times the level squared.</summary>
    public required long HashPerLevelSquared { get; init; }

    /// <summary>The hash the game asks for at a level, which it holds between the first and the last.</summary>
    public long HashAt(int level)
    {
        long at = Math.Clamp(level, Level, MaxLevel);
        return HashNeeded + (at * HashPerLevel) + (at * at * HashPerLevelSquared);
    }
}

/// <summary>One effect of a research: the game's number for what it changes, and by how much.</summary>
public sealed record TechEffect(int Function, double Value);

/// <summary>A placeable model with the stats the game reads from its prefab.</summary>
public sealed record Building
{
    public required int ModelIndex { get; init; }
    public required int ItemId { get; init; }
    public required string Name { get; init; }
    public required string PrefabPath { get; init; }
    public AssemblerStats? Assembler { get; init; }
    public LabStats? Lab { get; init; }
    public MinerStats? Miner { get; init; }
    public BeltStats? Belt { get; init; }
    public FractionatorStats? Fractionator { get; init; }
    public PowerStats? Power { get; init; }
    public StationStats? Station { get; init; }
}

/// <summary>A building that runs recipes of one type (smelters, assemblers, chemical plants and so on).</summary>
public sealed record AssemblerStats(RecipeType RecipeType, double Speed);

public sealed record LabStats(double AssembleSpeed, double ResearchSpeed);

/// <summary>A logistics station: how many of an item each slot holds before research adds to it.</summary>
public sealed record StationStats(int SlotLimit);

public sealed record MinerStats(string MinerType, double Period);

/// <summary>Belt speed as the game stores it; items per second is speed × 6 for the base belts.</summary>
public sealed record BeltStats(int Speed);

public sealed record FractionatorStats(RecipeType RecipeType, int FluidInputMax, int ProductOutputMax, int FluidOutputMax);

/// <summary>Energy in joules per game tick (60 ticks per second).</summary>
public sealed record PowerStats
{
    public long WorkEnergyPerTick { get; init; }
    public long IdleEnergyPerTick { get; init; }
    public long GenEnergyPerTick { get; init; }
    public bool Generator { get; init; }

    /// <summary>A solar panel: its output scales with the star's light, and stops at night.</summary>
    public bool Photovoltaic { get; init; }

    /// <summary>A wind turbine: its output scales with the planet's wind.</summary>
    public bool Wind { get; init; }

    /// <summary>A ray receiver: its output comes from a Dyson sphere.</summary>
    public bool Gamma { get; init; }

    /// <summary>A geothermal station: its output scales with the planet's heat where it stands.</summary>
    public bool Geothermal { get; init; }

    /// <summary>The fuel energy a fuelled generator burns each tick at full output.</summary>
    public long UseFuelPerTick { get; init; }

    /// <summary>The fuel kinds a fuelled generator takes, matched against items' <see cref="Item.FuelType"/>; 0 for none.</summary>
    public int FuelMask { get; init; }
    public bool Node { get; init; }
    public double ConnectDistance { get; init; }
    public double CoverRadius { get; init; }

    public double WorkWatts => WorkEnergyPerTick * 60.0;
    public double IdleWatts => IdleEnergyPerTick * 60.0;
    public double GenWatts => GenEnergyPerTick * 60.0;
}

/// <summary>A kind of vein: the type number saves use, its name, and the item mining it gives.</summary>
public sealed record Vein(int Type, string Name, int MiningItem, int MiningTime);

/// <summary>
/// A new game's start, from the game's free-mode config: the items the player starts with, the
/// recipes and research known from the start, and how fast the mecha mines, crafts and researches.
/// </summary>
public sealed record NewGameStart
{
    public required List<ItemCount> Items { get; init; }
    public required List<int> Recipes { get; init; }
    public required List<int> Techs { get; init; }

    /// <summary>Research speed: hash the mecha adds each tick (60 a second at 1).</summary>
    public required int TechSpeed { get; init; }

    public required int InventorySize { get; init; }
    public required double MiningSpeed { get; init; }
    public required double ReplicateSpeed { get; init; }
    public required double WalkSpeed { get; init; }
    public required int DroneCount { get; init; }

    /// <summary>How many items a sorter moves at once.</summary>
    public required int SorterStack { get; init; }

    /// <summary>The game's mining speed multiplier for machines.</summary>
    public required double MiningSpeedScale { get; init; }

    /// <summary>The energy a planet's shield takes for each unit of strength.</summary>
    public required long PlanetShieldEnergyRate { get; init; }
}
