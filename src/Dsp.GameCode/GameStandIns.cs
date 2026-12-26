using Dsp.Extract;
using UnityEngine;

[assembly: DoesNothing("UnityEngine.Debug", "DrawLine")]
[assembly: DoesNothing("UnityEngine.Collider", "set_enabled")]
[assembly: DoesNothing("GameScenarioLogic", "NotifyOnVegetableRemoved")]
[assembly: DoesNothing("GameScenarioLogic", "NotifyBlueprintUsed")]
[assembly: DoesNothing("GameScenarioLogic", "NotifyOnVeinReformed")]
[assembly: DoesNothing("GameScenarioLogic", "NotifyOnRemovePit")]
[assembly: DoesNothing("GameScenarioLogic", "NotifyOnDoReformOpt")]
[assembly: DoesNothing("PropertySystem", "SaveToFile")]
[assembly: DoesNothing("GameScenarioLogic", "NotifyOnAddTrash")]
[assembly: DoesNothing("GameScenarioLogic", "NotifyOnPlanetNameChange")]
[assembly: DoesNothing("GameScenarioLogic", "NotifyOnPlanDysonShell")]
[assembly: DoesNothing("GameScenarioLogic", "NotifyOnUnlockRecipe")]
[assembly: DoesNothing("GameScenarioLogic", "NotifyOnUnlockTech")]
[assembly: DoesNothing("UICursor", "SetCursor")]
[assembly: DoesNothing("VFInput", "*")]
[assembly: DoesNothing("NearColliderLogic", "UpdateCursorNear")]
[assembly: DoesNothing("UIBeltBuildTip", "*")]
[assembly: DoesNothing("UIInserterBuildTip", "*")]
[assembly: DoesNothing("DysonShell", "SetMaterialStaticVars")]
[assembly: DoesNothing("PlanetATField", "RecalculatePhysicsShape")]
[assembly: DoesNothing("PlanetFactory", "RenderLocalPlanetHeightmap")]
[assembly: DoesNothing("FactoryModel", "*")]
[assembly: DoesNothing("GameScenarioLogic", "NotifyOnBuild")]
[assembly: DoesNothing("UIItemup", "Up")]
[assembly: DoesNothing("UIRealtimeTip", "Popup")]
[assembly: DoesNothing("VFAudio", "Create")]
[assembly: DoesNothing("PlanetAudio", "*")]
[assembly: DoesNothing("GPUInstancingManager", "*")]
[assembly: DoesNothing("RaycastLogic", "Init")]
[assembly: DoesNothing("GamePrefsData", "CollectComplete")]
[assembly: DoesNothing("UnityEngine.Rendering.CommandBuffer", "*")]
[assembly: DoesNothing("UnityEngine.RenderTexture", "*")]
[assembly: DoesNothing("UnityEngine.Texture2D", "*")]
[assembly: DoesNothing("UnityEngine.Texture", "*")]
[assembly: DoesNothing("UnityEngine.Material", "*")]
[assembly: DoesNothing("UnityEngine.MaterialPropertyBlock", "*")]
[assembly: DoesNothing("UnityEngine.Mesh", "*")]
[assembly: DoesNothing("UnityEngine.Shader", "*")]
[assembly: DoesNothing("UnityEngine.ComputeShader", "*")]
[assembly: DoesNothing("DataPoolRendererMultiMat`1", "InitRenderer")]
[assembly: DoesNothing("*Renderer", "*")]
[assembly: DoesNothing("GenericRenderer`1", "*")]
[assembly: DoesNothing("DataPoolRenderer`1", "InitRenderer")]
[assembly: DoesNothing("SectorAudio", "Init")]
[assembly: DoesNothing("SpaceColliderLogic", "Init")]
[assembly: DoesNothing("StarData", "Load")]
[assembly: DoesNothing("PlanetData", "Load")]

namespace Dsp.GameCode;

/// <summary>The game's own methods that a save needs and that reach the screen: here they do only what the save needs.</summary>
public static class GameStandIns
{
    /// <summary>The player without a body: what the save holds of them, and nothing to show or to steer.</summary>
    [StandsInFor("Player", "Create")]
    public static Player CreatePlayer(GameData gameData, int protoId)
    {
        var body = new GameObject("Player");
        var player = new Player
        {
            packageColCount = 10,
            isAlive = true,
            uRotation = Quaternion.identity,
        };
        void Set(string property, object value)
        {
            Hidden.Set(typeof(Player), player, property, value);
        }

        Set(nameof(Player.protoId), protoId);
        Set(nameof(Player.gameObject), body);
        Set(nameof(Player.transform), body.transform);
        Set(nameof(Player.mechaArmorModel), UnityObjects.AddPart(body, typeof(MechaArmorModel)));
        Set(nameof(Player.mecha), new Mecha());
        player.mecha.Init(gameData, player);
        Set(nameof(Player.deliveryPackage), new DeliveryPackage());
        player.deliveryPackage.Init();
        Set(nameof(Player.orders), new PlayerOrder(player));
        Set(nameof(Player.navigation), new PlayerNavigation(gameData, player));
        player.navigation.Init();
        Set(nameof(Player.vegetableCollection), new VegetableCollection());
        Set(nameof(Player.itemChecklist), new ItemChecklist());
        player.itemChecklist.Init();
        return player;
    }

    /// <summary>The way on to somewhere else, without the camera it is drawn for.</summary>
    [StandsInFor("PlayerNavigation", ".ctor")]
    public static void CreateNavigation(PlayerNavigation self, GameData gameData, Player player)
    {
        void Set(string property, object value)
        {
            Hidden.Set(typeof(PlayerNavigation), self, property, value);
        }

        Set("gameData", gameData);
        Set("player", player);
        Set("galaxy", gameData.galaxy);
        Set("sector", gameData.spaceSector);
        Set("history", gameData.history);
        Set("mecha", player.mecha);
    }

    /// <summary>How long a missile's trail is, which a save's trails are read by.</summary>
    [StandsInFor("VFTrailRenderer", "InitRenderer")]
    public static void StartTrails(VFTrailRenderer self, RenderableObjectDesc desc, int trailStride)
    {
        self.trailStride = trailStride;
    }

    /// <summary>Where shots at the player go to: the mecha's chest in the game, which has no bones here. No save holds it.</summary>
    [StandsInFor("Mecha", "get_skillTargetUCenter")]
    public static VectorLF3 TargetOnPlayer(Mecha self)
    {
        return self.player.uPosition;
    }

    /// <summary>A shell's pictures, without which it only counts the sails that each of its nodes has drawn.</summary>
    [StandsInFor("DysonShell", "GenerateModelObjects")]
    public static void CountSails(DysonShell self)
    {
        self.nodecps ??= new int[self.nodes.Count + 1];
    }

    [StandsInFor("DysonShell", "SetProtoId")]
    public static void SetStyle(DysonShell self, int _protoId)
    {
        self.protoId = _protoId;
    }

    [StandsInFor("Player", "SetAfterGameDataReady")]
    public static void ReadyPlayer(Player self)
    {
        self.deliveryPackage.NotifySizeChange();
    }
}
