using Dsp.Extract;
using UnityEngine;

namespace Dsp.GameCode;

/// <summary>Gets the game's tables and settings ready, in the order the game does while it starts.</summary>
internal static class GameTables
{
    public static void Load(GameAssets assets)
    {
        UnityResources.Use(assets);
        LoadSettings();
        RandomTable.Init();
        HashSystem.LoadBucketMap();
        Configs.builtin.BuildWarningLineMeshes();
        var themes = LDB.themes.dataArray;
        ThemeProto.themeIds = [.. themes.Select(t => t.ID)];
        foreach (var model in LDB.models.dataArray)
        {
            model.Preload();
        }
        foreach (var vege in LDB.veges.dataArray)
        {
            vege.Preload();
        }
        foreach (var vein in LDB.veins.dataArray)
        {
            vein.Preload();
        }
        var items = LDB.items.dataArray;
        ItemProto.itemProtoById = new ItemProto[12000];
        for (var i = 0; i < items.Length; i++)
        {
            items[i].Preload(i);
        }
        foreach (var enemy in LDB.enemies.dataArray)
        {
            enemy.Preload();
        }
        foreach (var fleet in LDB.fleets.dataArray)
        {
            fleet.Preload();
        }
        var recipes = LDB.recipes.dataArray;
        for (var i = 0; i < recipes.Length; i++)
        {
            recipes[i].Preload(i);
        }
        foreach (var tech in LDB.techs.dataArray)
        {
            tech.Preload();
        }
        ItemProto.InitFuelNeeds();
        ItemProto.InitCatalystNeeds();
        ItemProto.InitCatalystAbilityById();
        ItemProto.InitTurretNeeds();
        ItemProto.InitFluids();
        ItemProto.InitTurrets();
        ItemProto.InitEnemyDropTables();
        ItemProto.InitConstructableItems();
        ItemProto.InitItemIds();
        ItemProto.InitItemIndices();
        ItemProto.InitMechaMaterials();
        ItemProto.InitFighterIndices();
        ItemProto.InitPowerFacilityIndices();
        ItemProto.InitProductionMask();
        ModelProto.InitMaxModelIndex();
        ModelProto.InitModelIndices();
        ModelProto.InitModelOrders();
        RecipeProto.InitRecipeItems();
        RecipeProto.InitFractionatorNeeds();
        SignalProtoSet.InitSignalKeyIdPairs();
        SpaceSector.InitPrefabDescArray();
        PlanetFactory.InitPrefabDescArray();
        foreach (var tech in LDB.techs.dataArray)
        {
            tech.Preload2();
        }
        Hidden.Call(typeof(PlanetModelingManager), "PrepareWorks");
    }

    private static void LoadSettings()
    {
        var configs = new GameObject("Configs").AddPart<Configs>();
        configs.m_global = Setting<GlobalConfig>("global");
        configs.m_factory = Setting<FactoryConfig>("factory");
        configs.m_builtin = Setting<BuiltinConfig>("builtin");
        configs.m_freeMode = Setting<ModeConfig>("free mode");
        configs.m_combat = Setting<CombatConfig>("combat");
        configs.m_gpgpu = Setting<GPGPUConfig>("gpgpu");
        configs.m_environment = Setting<EnvironmentConfig>("environment");
        Hidden.Field(typeof(Configs), "instance").SetValue(null, configs);
    }

    private static T Setting<T>(string name) where T : ScriptableObject
    {
        return Resources.Load<T>($"configs/{name} config") ?? throw new InvalidDataException($"The game's resources have no \"configs/{name} config\"");
    }

    private static T AddPart<T>(this GameObject owner) where T : Component
    {
        return (T)UnityObjects.AddPart(owner, typeof(T));
    }
}
