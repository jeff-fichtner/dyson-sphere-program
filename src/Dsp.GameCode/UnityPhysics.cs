using System.Runtime.CompilerServices;
using Dsp.Extract;
using UnityEngine;

namespace Dsp.GameCode;

/// <summary>
/// What stands on the ground of the planet the player is on, as Unity's physics answers it: what a
/// shape touches, and what a ray meets. The shapes are the ones the game keeps of every building,
/// vein, plant and enemy; the ground and the sea are the planet's own numbers.
/// </summary>
public static class UnityPhysics
{
    private const int Water = 4;
    private const int Terrain = 9;

    /// <summary>Shapes that only just meet are apart, as they are for the engine.</summary>
    private const float Touch = 1e-4f;

    /// <summary>Which of the game's shapes a collider handed out stands for.</summary>
    private static readonly ConditionalWeakTable<Collider, object> Handed = [];

    /// <summary>The layer the game keeps the shapes of what is about to be built on.</summary>
    private const int Preview = 18;

    /// <summary>The shapes of what is about to be built, which can be in each other's way.</summary>
    private static readonly List<(Collider Collider, Solid Shape)> Previews = [];

    /// <summary>The planet's shapes by the cube their middle is in, and the furthest any of them reaches, while nothing on it changes.</summary>
    private static (Dictionary<(int X, int Y, int Z), List<(int Id, ColliderData Shape)>> Cubes, float Reach)? _still;

    private static PlanetData Planet => GameMain.data.localPlanet;

    /// <summary>Until this is disposed nothing is built or taken down, so what is near a place is found without looking at every shape.</summary>
    internal static IDisposable HoldStill()
    {
        var cubes = new Dictionary<(int X, int Y, int Z), List<(int Id, ColliderData Shape)>>();
        var reach = 0f;
        foreach (var (id, shape) in Shapes())
        {
            var cube = CubeOf(shape.pos);
            if (!cubes.TryGetValue(cube, out var inside))
            {
                inside = [];
                cubes[cube] = inside;
            }
            inside.Add((id, shape));
            reach = Math.Max(reach, shape.ext.magnitude + shape.radius);
        }
        _still = (cubes, reach);
        return new Release();
    }

    private sealed class Release : IDisposable
    {
        public void Dispose()
        {
            _still = null;
        }
    }

    [StandsInFor("UnityEngine.Physics", "get_defaultPhysicsScene")]
    public static PhysicsScene Scene()
    {
        return default;
    }

    [StandsInFor("NearColliderLogic", "FindColliderId")]
    public static int FindColliderId(NearColliderLogic self, Collider collider)
    {
        return collider is not null && Handed.TryGetValue(collider, out var id) ? (int)id : 0;
    }

    [StandsInFor("BuildModel", "AddPreviewModel")]
    public static void AddPreview(BuildModel self, BuildPreview building, bool needRenderer)
    {
        var owner = new GameObject("Preview");
        UnityObjects.Of(owner).Layer = Preview;
        var model = (BuildPreviewModel)UnityObjects.AddPart(owner, typeof(BuildPreviewModel));
        model.index = self.previewModelCursor;
        model.buildPreview = building;
        model.cols = [.. building.desc.buildColliders.Select(_ => (BoxCollider)UnityObjects.AddPart(owner, typeof(BoxCollider)))];
        model.SetCollider(building, Planet.factory);
        building.previewIndex = self.previewModelCursor;
        self.previewModelCursor++;
        var isSorter = building.desc.isInserter;
        var place = isSorter ? (building.lpos + building.lpos2) * 0.5f : building.lpos;
        var turn = isSorter
            ? Quaternion.LookRotation((building.lpos2 - building.lpos).normalized, ((building.lrot * Vector3.up) + (building.lrot2 * Vector3.up)).normalized)
            : building.lrot;
        // A sorter with a loose end is hooked onto what is planned beside it by where that stands.
        model.trans = owner.transform;
        model.trans.localPosition = place;
        model.trans.localRotation = turn;
        foreach (var part in model.cols)
        {
            var native = UnityObjects.Of(part);
            Previews.Add((part, Solid.Box(place + (turn * native.Center), native.Size * 0.5f, turn)));
        }
    }

    [StandsInFor("BuildModel", "ClearAllPreviewsModels")]
    public static void ClearPreviews(BuildModel self)
    {
        Previews.Clear();
    }

    [StandsInFor("UnityEngine.PhysicsScene", "OverlapBox")]
    public static int OverlapBox(ref PhysicsScene self, Vector3 center, Vector3 halfExtents, Collider[] results, Quaternion orientation, int layerMask, QueryTriggerInteraction triggers)
    {
        return Overlap(Solid.Box(center, halfExtents, orientation), results, layerMask);
    }

    [StandsInFor("UnityEngine.PhysicsScene", "OverlapSphere")]
    public static int OverlapSphere(ref PhysicsScene self, Vector3 position, float radius, Collider[] results, int layerMask, QueryTriggerInteraction triggers)
    {
        return Overlap(Solid.Capsule(position, position, radius), results, layerMask);
    }

    [StandsInFor("UnityEngine.PhysicsScene", "OverlapCapsule")]
    public static int OverlapCapsule(ref PhysicsScene self, Vector3 point0, Vector3 point1, float radius, Collider[] results, int layerMask, QueryTriggerInteraction triggers)
    {
        return Overlap(Solid.Capsule(point0, point1, radius), results, layerMask);
    }

    [StandsInFor("UnityEngine.Physics", "CheckBox_Internal")]
    public static bool CheckBox(PhysicsScene scene, Vector3 center, Vector3 halfExtents, Quaternion orientation, int layerMask, QueryTriggerInteraction triggers)
    {
        return Overlap(Solid.Box(center, halfExtents, orientation), new Collider[1], layerMask) > 0;
    }

    /// <summary>The game looks down at the ground and the sea from above a place; a ray that goes elsewhere has no answer here.</summary>
    [StandsInFor("UnityEngine.PhysicsScene", "Raycast")]
    public static bool Raycast(ref PhysicsScene self, Vector3 origin, Vector3 direction, out RaycastHit hit, float maxDistance, int layerMask, QueryTriggerInteraction triggers)
    {
        hit = default;
        if (Vector3.Dot(direction.normalized, origin.normalized) > -0.9999f)
        {
            throw new NotSupportedException("The game asked Unity what a slanted ray meets, which has no answer outside the game");
        }
        var nearest = float.PositiveInfinity;
        void Meet(float height)
        {
            var distance = origin.magnitude - height;
            if (distance >= 0 && distance <= maxDistance)
            {
                nearest = Math.Min(nearest, distance);
            }
        }

        if (Asks(layerMask, Terrain) && Planet.type != EPlanetType.Gas)
        {
            Meet(Planet.data.QueryModifiedHeight(origin));
        }
        if (Asks(layerMask, Water) && Planet.type == EPlanetType.Gas)
        {
            // A gas giant is one ball without ground, on the layer of the seas.
            Meet(Planet.realRadius);
        }
        else if (Asks(layerMask, Water) && Planet.waterItemId != 0)
        {
            Meet(Planet.realRadius + Planet.waterHeight);
        }
        foreach (var (_, shape) in Near(origin, maxDistance, layerMask))
        {
            nearest = Math.Min(nearest, Solid.Of(shape).DistanceAlong(origin, direction.normalized, maxDistance));
        }
        if (float.IsPositiveInfinity(nearest))
        {
            return false;
        }
        hit.distance = nearest;
        hit.point = origin + (direction.normalized * nearest);
        return true;
    }

    /// <summary>The things a building's own shapes would touch.</summary>
    internal static IEnumerable<ColliderData> InTheWayOf(BuildPreview building)
    {
        const int Building = 1 << 17;
        const int Vein = 1 << 11;
        return building.desc.buildColliders
            .Select(c => Solid.Box(building.lpos + (building.lrot * c.pos), c.ext, building.lrot * c.q))
            .SelectMany(asked => Near(asked.Center, asked.Reach, Building | Vein).Where(n => asked.Overlaps(Solid.Of(n.Shape), Touch)))
            .Select(n => n.Shape);
    }

    /// <summary>What a body at a place would stand in, by the shapes that stop a player.</summary>
    internal static IEnumerable<ColliderData> Standing(Vector3 place, float radius)
    {
        const int Entity = 1 << 12;
        var body = Solid.Capsule(place, place, radius);
        return Near(place, radius, Entity)
            .Where(n => body.Overlaps(Solid.Of(n.Shape), Touch))
            .Select(n => n.Shape);
    }

    private static int Overlap(Solid asked, Collider[] results, int layerMask)
    {
        var found = 0;
        foreach (var (id, shape) in Near(asked.Center, asked.Reach, layerMask))
        {
            if (found < results.Length && asked.Overlaps(Solid.Of(shape), Touch))
            {
                var collider = UnityObjects.AddPart(new GameObject("Shape"), typeof(BoxCollider));
                Handed.Add((Collider)collider, id);
                results[found] = (Collider)collider;
                found++;
            }
        }
        if (Asks(layerMask, Preview))
        {
            foreach (var (collider, shape) in Previews)
            {
                if (found < results.Length && (shape.Center - asked.Center).magnitude <= shape.Reach + asked.Reach && asked.Overlaps(shape, Touch))
                {
                    results[found] = collider;
                    found++;
                }
            }
        }
        return found;
    }

    private static IEnumerable<(int Id, ColliderData Shape)> Near(Vector3 place, float reach, int layerMask)
    {
        foreach (var (id, shape) in _still is null ? Shapes() : Around(place, reach))
        {
            var far = reach + shape.ext.magnitude + shape.radius;
            if ((shape.pos - place).sqrMagnitude <= far * far && Asks(layerMask, LayerOf(shape)))
            {
                yield return (id, shape);
            }
        }
    }

    private static IEnumerable<(int Id, ColliderData Shape)> Shapes()
    {
        var chunks = Planet.physics.colChunks;
        for (var chunk = 0; chunk < chunks.Length; chunk++)
        {
            for (var i = 1; i < chunks[chunk].cursor; i++)
            {
                var shape = chunks[chunk].colliderPool[i];
                if (shape.idType != 0)
                {
                    yield return ((chunk << 20) | i, shape);
                }
            }
        }
    }

    /// <summary>The shapes in the cubes that could hold one within reach of a place.</summary>
    private static IEnumerable<(int Id, ColliderData Shape)> Around(Vector3 place, float reach)
    {
        var (cubes, furthest) = _still!.Value;
        var far = Vector3.one * (reach + furthest);
        var (from, to) = (CubeOf(place - far), CubeOf(place + far));
        for (var x = from.X; x <= to.X; x++)
        {
            for (var y = from.Y; y <= to.Y; y++)
            {
                for (var z = from.Z; z <= to.Z; z++)
                {
                    foreach (var shape in cubes.GetValueOrDefault((x, y, z)) ?? [])
                    {
                        yield return shape;
                    }
                }
            }
        }
    }

    private static (int X, int Y, int Z) CubeOf(Vector3 place)
    {
        const float Side = 8;
        return ((int)Math.Floor(place.x / Side), (int)Math.Floor(place.y / Side), (int)Math.Floor(place.z / Side));
    }

    private static bool Asks(int layerMask, int layer)
    {
        return (layerMask & (1 << layer)) != 0;
    }

    /// <summary>The layer the game puts a shape on when it hands it to Unity (<c>ColliderPool.TakeCollider</c>).</summary>
    private static int LayerOf(in ColliderData shape)
    {
        if (shape.shape == EColliderShape.Capsule && IsPit(shape))
        {
            return Water;
        }
        if (shape.usage == EColliderUsage.Build)
        {
            return 17;
        }
        return shape.objType switch
        {
            EObjectType.None or EObjectType.Craft or EObjectType.Enemy => 12,
            EObjectType.Vegetable => 10,
            EObjectType.Vein => 11,
            EObjectType.Prebuild => 1,
            _ => 0,
        };
    }

    /// <summary>The hole a Dark Fog base stands on or left behind, which geothermal power stations are built over.</summary>
    private static bool IsPit(in ColliderData shape)
    {
        const int LeftBehind = 406;
        var factory = Planet.factory;
        if (shape.objType == EObjectType.Enemy)
        {
            var enemy = factory.enemyPool[shape.objId];
            return enemy.dfGBaseId != 0 && factory.enemySystem.builders.buffer[enemy.builderId].sp == 0;
        }
        return shape.objType == EObjectType.Ruin && factory.ruinPool[shape.objId] is { id: not 0, modelIndex: LeftBehind };
    }
}
