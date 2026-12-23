using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Dsp.Core.Game;

namespace Dsp.Extract;

/// <summary>
/// Reads the game's own tables (items, recipes, research, models) out of an installed game's
/// asset files, with English names from its locale files, and each building's stats from the
/// components on its prefab.
/// </summary>
public sealed class GameDataExtractor
{
    private readonly string _dataFolder;
    private readonly AssetsManager _am = new();
    private readonly Dictionary<string, string> _english;
    private AssetsFileInstance _resources = null!;
    private Dictionary<string, long> _container = null!;

    public GameDataExtractor(string install)
    {
        _dataFolder = Path.Combine(install, "DSPGAME_Data");
        _english = LoadEnglish(Path.Combine(install, "Locale", "1033"));
    }

    public GameData Extract(string gameVersion)
    {
        var classData = Path.Combine(AppContext.BaseDirectory, "classdata.tpk");
        _am.LoadClassPackage(classData);
        var ggm = _am.LoadAssetsFile(Path.Combine(_dataFolder, "globalgamemanagers"), true);
        _am.LoadClassDatabaseFromPackage(ggm.file.Metadata.UnityVersion);
        _am.MonoTempGenerator = new MonoCecilTempGenerator(Path.Combine(_dataFolder, "Managed"));
        _resources = _am.LoadAssetsFile(Path.Combine(_dataFolder, "resources.assets"), true);
        _container = ReadContainer(ggm);

        try
        {
            var items = ReadTable("prototypes/itemprotoset").Select(ToItem).ToList();
            var recipes = ReadTable("prototypes/recipeprotoset").Select(ToRecipe).ToList();
            var techs = ReadTable("prototypes/techprotoset").Select(ToTech).ToList();
            var models = ReadTable("prototypes/modelprotoset").ToDictionary(m => m["ID"].AsInt);
            var veins = ReadTable("prototypes/veinprotoset")
                .Select(v => new Vein(v["ID"].AsInt, English(v["Name"].AsString), v["MiningItem"].AsInt, v["MiningTime"].AsInt))
                .ToList();
            var achievementData = ReadTable("prototypes/achievementprotoset")
                .Where(a => a["RuntimeDataName"].AsString.Length > 0)
                .ToDictionary(a => a["ID"].AsInt, a => a["RuntimeDataName"].AsString);
            var buildings = ReadBuildings(items, models);

            // The game's own rule: extra products need the recipe to allow them and every input to.
            var productive = items.ToDictionary(i => i.Id, i => i.Productive);
            foreach (var recipe in recipes)
            {
                recipe.ExtraProducts = !recipe.NonProductive && recipe.Inputs.All(i => productive.GetValueOrDefault(i.Item));
            }

            foreach (var tech in techs.Where(t => t.Published))
            {
                foreach (var recipeId in tech.UnlockRecipes)
                {
                    var recipe = recipes.FirstOrDefault(r => r.Id == recipeId);
                    if (recipe is not null && recipe.UnlockedBy is null)
                    {
                        recipe.UnlockedBy = tech.Id;
                    }
                }
            }

            return new GameData
            {
                GameVersion = gameVersion,
                Format = GameData.CurrentFormat,
                Items = items,
                Recipes = recipes,
                Techs = techs,
                Buildings = buildings,
                AchievementData = achievementData,
                Veins = veins,
                HashBuckets = ReadHashBuckets(),
                NewGame = ReadNewGame(),
            };
        }
        finally
        {
            _am.UnloadAll();
        }
    }

    private Dictionary<string, long> ReadContainer(AssetsFileInstance ggm)
    {
        var rm = _am.GetBaseField(ggm, ggm.file.GetAssetsOfType(AssetClassID.ResourceManager)[0]);
        var resourcesIndex = ggm.file.Metadata.Externals.FindIndex(e => e.PathName == "resources.assets") + 1;
        var map = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var pair in rm["m_Container.Array"].Children)
        {
            if (pair["second.m_FileID"].AsInt == resourcesIndex)
            {
                map.TryAdd(pair["first"].AsString, pair["second.m_PathID"].AsLong);
            }
        }
        return map;
    }

    /// <summary>
    /// The bucket count at the head of the bucket map the built-in config points to. The map is
    /// large, so only its head is read, straight from the asset's bytes (name, then the data's
    /// length, then the data).
    /// </summary>
    /// <summary>A new game's start, from the game's free-mode config: what the player starts with and how fast the mecha works.</summary>
    private NewGameStart ReadNewGame()
    {
        const string ConfigPath = "configs/free mode config";
        if (!_container.TryGetValue(ConfigPath, out var configId))
        {
            throw new InvalidDataException($"The game's resources have no \"{ConfigPath}\"");
        }
        var config = _am.GetBaseField(_resources, _resources.file.GetAssetInfo(configId));
        AssetTypeValueField Field(string name)
        {
            var field = config[name];
            return field.IsDummy ? throw new InvalidDataException($"The game's free-mode config has no {name}") : field;
        }
        return new NewGameStart
        {
            Items = Field("items.Array").Children.Select(i => new ItemCount(i["id"].AsInt, i["count"].AsInt)).ToList(),
            Recipes = Ints(Field("recipes")),
            Techs = Ints(Field("techs")),
            TechSpeed = Field("techSpeed").AsInt,
            InventorySize = Field("playerPackageSize").AsInt,
            MiningSpeed = Round(Field("mechaMiningSpeed").AsFloat),
            ReplicateSpeed = Round(Field("mechaReplicateSpeed").AsFloat),
            WalkSpeed = Round(Field("mechaWalkSpeed").AsFloat),
            DroneCount = Field("mechaDroneCount").AsInt,
            SorterStack = Field("inserterStackCount").AsInt,
            MiningSpeedScale = Round(Field("miningSpeedScale").AsFloat),
            PlanetShieldEnergyRate = Field("planetaryATFieldEnergyRate").AsLong,
        };
    }

    private int ReadHashBuckets()
    {
        const string ConfigPath = "configs/builtin config";
        if (!_container.TryGetValue(ConfigPath, out var configId))
        {
            throw new InvalidDataException($"The game's resources have no \"{ConfigPath}\"");
        }
        var config = _am.GetBaseField(_resources, _resources.file.GetAssetInfo(configId));
        var pointer = config["bucketMap"];
        if (pointer.IsDummy || pointer["m_FileID"].AsInt != 0)
        {
            throw new InvalidDataException("The game's built-in config has no bucket map in resources.assets");
        }
        var info = _resources.file.GetAssetInfo(pointer["m_PathID"].AsLong)
            ?? throw new InvalidDataException("The game's built-in config points to a bucket map that isn't there");
        var reader = _resources.file.Reader;
        reader.Position = info.GetAbsoluteByteOffset(_resources.file);
        var nameLength = reader.ReadInt32();
        reader.Position += nameLength;
        reader.Align();
        var length = reader.ReadInt32();
        var buckets = length >= 4 ? reader.ReadInt32() : 0;
        if (buckets is <= 0 or > 1_000_000)
        {
            throw new InvalidDataException($"The game's bucket map starts with {buckets} buckets, which isn't a bucket count");
        }
        return buckets;
    }

    private List<AssetTypeValueField> ReadTable(string path)
    {
        var info = _resources.file.GetAssetInfo(_container[path]);
        return _am.GetBaseField(_resources, info)["dataArray.Array"].Children;
    }

    private string English(string key)
    {
        return _english.TryGetValue(key, out var value) ? value : key;
    }

    private Item ToItem(AssetTypeValueField f)
    {
        var name = f["Name"].AsString;
        var description = f["Description"].AsString;
        return new Item
        {
            Id = f["ID"].AsInt,
            Name = English(name),
            InternalName = name,
            Type = ItemTypeName(f["Type"].AsInt),
            GridIndex = f["GridIndex"].AsInt,
            StackSize = f["StackSize"].AsInt,
            IsFluid = f["IsFluid"].AsBool,
            CanBuild = f["CanBuild"].AsBool,
            ModelIndex = f["ModelIndex"].AsInt,
            HeatValue = f["HeatValue"].AsLong,
            FuelType = f["FuelType"].AsInt,
            Productive = f["Productive"].AsBool,
            Ability = f["Ability"].AsInt,
            HpMax = f["HpMax"].AsInt,
            MiningFrom = NullIfEmpty(English(f["MiningFrom"].AsString)),
            ProduceFrom = NullIfEmpty(English(f["ProduceFrom"].AsString)),
            Description = NullIfEmpty(English(description)),
        };
    }

    private Recipe ToRecipe(AssetTypeValueField f)
    {
        var name = f["Name"].AsString;
        return new Recipe
        {
            Id = f["ID"].AsInt,
            Name = English(name),
            InternalName = name,
            Type = (RecipeType)f["Type"].AsInt,
            Handcraft = f["Handcraft"].AsBool,
            Explicit = f["Explicit"].AsBool,
            TimeSpend = f["TimeSpend"].AsInt,
            Inputs = Pairs(Ints(f["Items"]), Ints(f["ItemCounts"])),
            Outputs = Pairs(Ints(f["Results"]), Ints(f["ResultCounts"])),
            GridIndex = f["GridIndex"].AsInt,
            NonProductive = f["NonProductive"].AsBool,
        };
    }

    private Tech ToTech(AssetTypeValueField f)
    {
        var name = f["Name"].AsString;
        return new Tech
        {
            Id = f["ID"].AsInt,
            Name = English(name),
            InternalName = name,
            Published = f["Published"].AsBool,
            Hidden = f["IsHiddenTech"].AsBool,
            Obsolete = f["IsObsolete"].AsBool,
            Level = f["Level"].AsInt,
            MaxLevel = f["MaxLevel"].AsInt,
            PreTechs = Ints(f["PreTechs"]),
            PreTechsImplicit = Ints(f["PreTechsImplicit"]),
            Cost = Pairs(Ints(f["Items"]), Ints(f["ItemPoints"])),
            HashNeeded = f["HashNeeded"].AsLong,
            UnlockRecipes = Ints(f["UnlockRecipes"]),
            Effects = [.. Ints(f["UnlockFunctions"]).Zip(f["UnlockValues"]["Array"].Children, (function, value) => new TechEffect(function, value.AsDouble))],
            Awards = Pairs(Ints(f["AddItems"]), Ints(f["AddItemCounts"])),
            PreTechsMax = f["PreTechsMax"].AsBool,
            InLabs = f["IsLabTech"].AsBool,
            HashPerLevel = f["LevelCoef1"].AsInt,
            HashPerLevelSquared = f["LevelCoef2"].AsInt,
        };
    }

    private List<Building> ReadBuildings(List<Item> items, Dictionary<int, AssetTypeValueField> models)
    {
        var buildings = new List<Building>();
        var seenModels = new HashSet<int>();
        foreach (var item in items.Where(i => i.CanBuild && i.ModelIndex > 0))
        {
            // A model placed by two items (the accumulator, empty and full) is listed under the first.
            if (!models.TryGetValue(item.ModelIndex, out var model) || !seenModels.Add(item.ModelIndex))
            {
                continue;
            }
            var prefabPath = model["PrefabPath"].AsString;
            var components = PrefabComponents(prefabPath);
            buildings.Add(new Building
            {
                ModelIndex = item.ModelIndex,
                ItemId = item.Id,
                Name = item.Name,
                PrefabPath = prefabPath,
                Assembler = components.TryGetValue("AssemblerDesc", out var asm)
                    ? new AssemblerStats((RecipeType)asm["recipeType"].AsInt, Round(asm["speedf"].AsFloat))
                    : null,
                Lab = components.TryGetValue("LabDesc", out var lab)
                    ? new LabStats(Round(lab["assembleSpeed"].AsFloat), Round(lab["researchSpeed"].AsFloat))
                    : null,
                Miner = components.TryGetValue("MinerDesc", out var miner)
                    ? new MinerStats(MinerTypeName(miner["minerType"].AsInt), Round(miner["periodf"].AsFloat))
                    : null,
                Belt = components.TryGetValue("BeltDesc", out var belt) ? new BeltStats(belt["speed"].AsInt) : null,
                Fractionator = components.TryGetValue("FractionatorDesc", out var frac)
                    ? new FractionatorStats(
                        (RecipeType)frac["recipeType"].AsInt,
                        frac["fluidInputMax"].AsInt,
                        frac["productOutputMax"].AsInt,
                        frac["fluidOutputMax"].AsInt)
                    : null,
                Station = components.TryGetValue("StationDesc", out var station) ? new StationStats(station["maxItemCount"].AsInt) : null,
                Power = components.TryGetValue("PowerDesc", out var power)
                    ? new PowerStats
                    {
                        WorkEnergyPerTick = power["workEnergyPerTick"].AsLong,
                        IdleEnergyPerTick = power["idleEnergyPerTick"].AsLong,
                        GenEnergyPerTick = power["genEnergyPerTick"].AsLong,
                        Generator = power["generator"].AsBool,
                        Photovoltaic = power["photovoltaic"].AsBool,
                        Wind = power["wind"].AsBool,
                        Gamma = power["gamma"].AsBool,
                        Geothermal = power["geothermal"].AsBool,
                        UseFuelPerTick = power["useFuelPerTick"].AsLong,
                        FuelMask = power["fuelMask"].AsInt,
                        Node = power["node"].AsBool,
                        ConnectDistance = Round(power["connectDistance"].AsFloat),
                        CoverRadius = Round(power["coverRadius"].AsFloat),
                    }
                    : null,
            });
        }
        return buildings;
    }

    /// <summary>The script components anywhere in a prefab's hierarchy, by class name (the first of each).</summary>
    private Dictionary<string, AssetTypeValueField> PrefabComponents(string prefabPath)
    {
        var found = new Dictionary<string, AssetTypeValueField>(StringComparer.Ordinal);
        if (!_container.TryGetValue(prefabPath.ToLowerInvariant(), out var pathId))
        {
            return found;
        }
        var pending = new Stack<AssetTypeValueField>();
        pending.Push(_am.GetBaseField(_resources, _resources.file.GetAssetInfo(pathId)));
        while (pending.Count > 0)
        {
            var gameObject = pending.Pop();
            foreach (var slot in gameObject["m_Component.Array"].Children)
            {
                var pptr = slot["component"];
                var info = _am.GetExtAsset(_resources, pptr, onlyGetInfo: true);
                if (info.info is null)
                {
                    continue;
                }
                if (info.info.TypeId == (int)AssetClassID.MonoBehaviour)
                {
                    var mono = _am.GetExtAsset(_resources, pptr).baseField;
                    var script = _am.GetExtAsset(info.file, mono["m_Script"]).baseField;
                    found.TryAdd(script["m_ClassName"].AsString, mono);
                }
                else if (info.info.TypeId == (int)AssetClassID.Transform)
                {
                    var transform = _am.GetExtAsset(_resources, pptr).baseField;
                    foreach (var child in transform["m_Children.Array"].Children)
                    {
                        var childTransform = _am.GetExtAsset(_resources, child).baseField;
                        var childObject = _am.GetExtAsset(_resources, childTransform["m_GameObject"]).baseField;
                        if (childObject is not null)
                        {
                            pending.Push(childObject);
                        }
                    }
                }
            }
        }
        return found;
    }

    private static Dictionary<string, string> LoadEnglish(string folder)
    {
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"The game's English locale folder is missing: {folder}");
        }
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(folder, "*.txt").Order(StringComparer.Ordinal))
        {
            foreach (var line in File.ReadLines(file, Encoding.Unicode))
            {
                var parts = line.Split('\t');
                if (parts.Length >= 4 && parts[0].Length > 0)
                {
                    map.TryAdd(parts[0], parts[3]);
                }
            }
        }
        return map;
    }

    private static List<int> Ints(AssetTypeValueField array)
    {
        return array["Array"].Children.Select(c => c.AsInt).ToList();
    }

    private static List<ItemCount> Pairs(List<int> ids, List<int> counts)
    {
        return ids.Select((id, i) => new ItemCount(id, i < counts.Count ? counts[i] : 0)).ToList();
    }

    private static double Round(float value)
    {
        return Math.Round(value, 4);
    }

    private static string? NullIfEmpty(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static string ItemTypeName(int type)
    {
        string[] names = ["Unknown", "Resource", "Material", "Component", "Product", "Logistics", "Production",
            "Decoration", "Turret", "Defense", "DarkFog", "Matrix"];
        return type >= 0 && type < names.Length ? names[type] : $"[type {type}]";
    }

    private static string MinerTypeName(int type)
    {
        string[] names = ["None", "Water", "Vein", "Oil"];
        return type >= 0 && type < names.Length ? names[type] : $"[miner type {type}]";
    }
}
