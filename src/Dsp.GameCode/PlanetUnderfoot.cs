using UnityEngine;

namespace Dsp.GameCode;

/// <summary>
/// A planet as the game has it while the player stands on it: its ground, the shapes of everything
/// on it, and the player's hands to build with. The player is back where they were at the end.
/// </summary>
internal sealed class PlanetUnderfoot : IDisposable
{
    private readonly StarData? _star;
    private readonly PlanetData? _planet;
    private readonly int _playerPlanet;
    private readonly Vector3 _position;
    private readonly Vector3 _birthPoint;

    /// <param name="toBuild">The ground is levelled under what the drones finished while the player was away, as when they come back.</param>
    public PlanetUnderfoot(GameData game, PlanetData planet, bool toBuild = true)
    {
        Game = game;
        Planet = planet;
        // A planet nobody has built on has its factory made now, as when the player first lands there.
        Factory = game.GetOrCreateFactory(planet);
        _star = game.localStar;
        _planet = game.localPlanet;
        _playerPlanet = Player.planetId;
        _position = Player.transform.localPosition;
        Ground.Make(planet);
        _birthPoint = planet.birthPoint;
        planet.birthPoint = Ground.BirthPoint(planet);
        SetLocal(planet.star, planet);
        Player.planetId = planet.id;
        planet.loaded = true;
        planet.audio = new PlanetAudio(planet);
        var pictures = new GPUInstancingManager();
        Hidden.Field(typeof(GameMain), "_gpuiManager").SetValue(GameMain.instance, pictures);
        planet.factoryModel = UnityObjects.Create<FactoryModel>();
        planet.factoryModel.gpuiManager = pictures;
        planet.factoryModel.bpgpuiManager = new BPGPUInstancingManager();
        planet.physics = new PlanetPhysics(planet);
        planet.physics.Init();
        // Drawing a belt turns it along its path anew; what stands keeps how the save has it.
        var turned = Factory.entityPool.Select(e => e.rot).ToArray();
        AddShapes();
        Factory.cargoTraffic.CreateRenderingBatches();
        for (var i = 1; i < Factory.entityCursor; i++)
        {
            Factory.entityPool[i].rot = turned[i];
        }
        planet.factoryLoaded = true;
        if (toBuild)
        {
            Factory.LocalizeEntities();
        }
        GiveHands();
    }

    public GameData Game { get; }

    public PlanetData Planet { get; }

    public PlanetFactory Factory { get; }

    public Player Player => Game.mainPlayer;

    public PlayerAction_Build Hands => Player.controller.actionBuild;

    public void Dispose()
    {
        Factory.cargoTraffic.DestroyRenderingBatches();
        Planet.factoryLoaded = false;
        Planet.loaded = false;
        Planet.physics.Free();
        Planet.physics = null;
        Planet.audio = null;
        Planet.factoryModel = null;
        Planet.birthPoint = _birthPoint;
        SetLocal(_star, _planet);
        Player.planetId = _playerPlanet;
        Player.transform.localPosition = _position;
    }

    /// <summary>The shape of everything on the planet, in the game's own order (<c>PlanetModelingManager.LoadingPlanetFactoryMain</c>).</summary>
    private void AddShapes()
    {
        for (var i = 1; i < Factory.vegeCursor; i++)
        {
            ref var plant = ref Factory.vegePool[i];
            if (plant.id == i && PlanetModelingManager.vegeProtos[plant.protoId] is { } kind)
            {
                plant.colliderId = 0;
                foreach (var shape in kind.prefabDesc.colliders ?? [])
                {
                    plant.colliderId = Planet.physics.AddColliderData(shape.BindToObject(i, plant.colliderId, EObjectType.Vegetable, plant.pos, plant.rot, plant.scl));
                }
            }
        }
        for (var i = 1; i < Factory.veinCursor; i++)
        {
            ref var vein = ref Factory.veinPool[i];
            if (vein.id == i && PlanetModelingManager.veinProtos[(int)vein.type] is { } kind)
            {
                vein.colliderId = 0;
                foreach (var shape in kind.prefabDesc.colliders ?? [])
                {
                    vein.colliderId = Planet.physics.AddColliderData(shape.BindToObject(i, vein.colliderId, EObjectType.Vein, vein.pos, Quaternion.FromToRotation(Vector3.up, vein.pos.normalized)));
                }
            }
        }
        for (var i = 1; i < Factory.prebuildCursor; i++)
        {
            ref var plan = ref Factory.prebuildPool[i];
            if (plan.id == i && LDB.items.Select(plan.protoId) is { } kind)
            {
                plan.colliderId = 0;
                foreach (var shape in kind.prefabDesc.colliders ?? [])
                {
                    plan.colliderId = Planet.physics.AddColliderData(shape.BindToObject(i, plan.colliderId, EObjectType.Prebuild, plan.pos, plan.rot));
                }
                Factory.PostRefreshPrebuildDisplay(i, setInserterCollider: true);
            }
        }
        for (var i = 1; i < Factory.entityCursor; i++)
        {
            if (Factory.entityPool[i].id == i)
            {
                Factory.entityPool[i].colliderId = 0;
                Factory.CreateEntityDisplayComponents(i);
            }
        }
        for (var i = 1; i < Factory.enemyCursor; i++)
        {
            if (Factory.enemyPool[i].id == i)
            {
                Factory.enemyPool[i].colliderId = 0;
                Factory.CreateEnemyDisplayComponents(i);
            }
        }
        for (var i = 1; i < Factory.ruinCursor; i++)
        {
            if (Factory.ruinPool[i].id == i)
            {
                Factory.ruinPool[i].colliderId = 0;
                Factory.CreateRuinDisplayComponent(i);
            }
        }
    }

    /// <summary>What the game's tools ask the player's body for: who builds, and on which planet.</summary>
    private void GiveHands()
    {
        if (DSPGame.propertySystem is null)
        {
            DSPGame.propertySystem = new PropertySystem();
            DSPGame.propertySystem.Init();
        }
        var controller = UnityObjects.Create<PlayerController>();
        controller.gameData = Game;
        controller.player = Player;
        controller.mecha = Player.mecha;
        Hidden.Set(typeof(Player), Player, nameof(Player.controller), controller);
        controller.actionInspect = new PlayerAction_Inspect { player = Player, controller = controller };
        controller.actionPick = new PlayerAction_Pick { player = Player, controller = controller };
        controller.actionPick.Init(Player);
        var hands = new PlayerAction_Build { player = Player, controller = controller };
        controller.actionBuild = hands;
        hands.gameData = Game;
        hands.history = Game.history;
        hands.model = new BuildModel();
        hands.templatePreviews = [];
        if (GameCamera.main is null)
        {
            Hidden.Set(typeof(GameCamera), null, nameof(GameCamera.main), UnityObjects.AddPart(new GameObject("Camera"), typeof(Camera)));
        }
        var none = new BuildTool_None();
        hands.noneTool = none;
        hands.reformTool ??= new BuildTool_Reform();
        hands.blueprintCopyTool = new BuildTool_BlueprintCopy();
        Hidden.Set(typeof(BuildTool), hands.blueprintCopyTool, "actionBuild", hands);
        hands.tools = [none];
        none._Init(Game);
        hands.SetFactoryReferences();
        none.SetFactoryReferences();
    }

    private void SetLocal(StarData? star, PlanetData? planet)
    {
        Hidden.Set(typeof(GameData), Game, nameof(GameData.localStar), star);
        Hidden.Set(typeof(GameData), Game, nameof(GameData.localPlanet), planet);
    }
}
