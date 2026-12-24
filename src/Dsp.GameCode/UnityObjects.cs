using System.Reflection;
using System.Runtime.CompilerServices;
using Dsp.Extract;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Dsp.GameCode;

/// <summary>What Unity's engine keeps natively about one object: its name, and for a game object or a part of one, where it belongs.</summary>
internal sealed class Native
{
    public string Name = "";
    public GameObject? Owner;
    public readonly List<Component> Parts = [];
    public Transform? Parent;
    public readonly List<Transform> Children = [];
    public Vector3 Position;
    public Quaternion Rotation = Quaternion.identity;
    public Vector3 Scale = Vector3.one;

    /// <summary>A collider's shape.</summary>
    public Vector3 Center;
    public Vector3 Size;
    public float Radius;
    public float Height;
    public int Direction;
    public bool Trigger;

    /// <summary>A game object's layer.</summary>
    public int Layer;

    /// <summary>A text asset's bytes.</summary>
    public byte[] Bytes = [];
}

/// <summary>Unity's game objects, their parts and their places, as far as the game's logic reads them.</summary>
public static class UnityObjects
{
    private static readonly ConditionalWeakTable<Object, Native> Natives = [];

    private static readonly FieldInfo NativePointer = typeof(Object).GetField("m_CachedPtr", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new MissingFieldException("Unity's Object has no m_CachedPtr");

    /// <summary>What stands for the engine's part of an object. An object that has one counts as there, as it does in Unity.</summary>
    internal static Native Of(Object thing)
    {
        return Natives.GetValue(thing, t =>
        {
            NativePointer.SetValue(t, (nint)1);
            return new Native();
        });
    }

    public static T Create<T>() where T : Object
    {
        return (T)Create(typeof(T));
    }

    public static Object Create(Type type)
    {
        var thing = (Object)Activator.CreateInstance(type, nonPublic: true)!;
        Of(thing);
        return thing;
    }

    public static Component AddPart(GameObject owner, Type type)
    {
        var part = (Component)Create(type);
        Of(part).Owner = owner;
        Of(owner).Parts.Add(part);
        return part;
    }

    public static void SetParent(Transform child, Transform? parent)
    {
        var own = Of(child);
        if (own.Parent is not null)
        {
            Of(own.Parent).Children.Remove(child);
        }
        own.Parent = parent;
        if (parent is not null)
        {
            Of(parent).Children.Add(child);
        }
    }

    [StandsInFor("UnityEngine.GameObject", "Internal_CreateGameObject")]
    public static void CreateGameObject(GameObject self, string name)
    {
        Of(self).Name = name;
        AddPart(self, typeof(Transform));
    }

    [StandsInFor("UnityEngine.ScriptableObject", "CreateScriptableObject")]
    public static void CreateScriptableObject(ScriptableObject self)
    {
        Of(self);
    }

    /// <summary>Only what is drawn with is ever copied, and one blank is as good as another.</summary>
    [StandsInFor("UnityEngine.Object", "Internal_CloneSingle")]
    public static Object Clone(Object thing)
    {
        return thing is Material or Mesh or ComputeShader
            ? thing
            : throw new NotSupportedException($"The game asked Unity for a copy of a {thing.GetType().Name}, which has no answer outside the game");
    }

    [StandsInFor("UnityEngine.Object", "Destroy")]
    public static void Destroy(Object thing, float after)
    {
    }

    [StandsInFor("UnityEngine.Object", "GetName")]
    public static string GetName(Object thing)
    {
        return Of(thing).Name;
    }

    [StandsInFor("UnityEngine.Object", "SetName")]
    public static void SetName(Object thing, string name)
    {
        Of(thing).Name = name;
    }

    [StandsInFor("UnityEngine.Object", "ToString")]
    public static string Describe(Object thing)
    {
        return $"{Of(thing).Name} ({thing.GetType().Name})";
    }

    [StandsInFor("UnityEngine.GameObject", "get_transform")]
    public static Transform TransformOf(GameObject owner)
    {
        return (Transform)Of(owner).Parts[0];
    }

    /// <summary>Set for the previews of buildings, which is all the game asks a layer for.</summary>
    [StandsInFor("UnityEngine.GameObject", "get_layer")]
    public static int Layer(GameObject owner)
    {
        return Of(owner).Layer;
    }

    [StandsInFor("UnityEngine.Component", "get_transform")]
    public static Transform TransformOf(Component part)
    {
        return TransformOf(OwnerOf(part));
    }

    [StandsInFor("UnityEngine.Component", "get_gameObject")]
    public static GameObject OwnerOf(Component part)
    {
        return Of(part).Owner ?? throw new InvalidOperationException($"A {part.GetType().Name} belongs to no game object");
    }

    [StandsInFor("UnityEngine.GameObject", "GetComponent")]
    public static Component? Part(GameObject owner, Type type)
    {
        return Of(owner).Parts.Find(type.IsInstanceOfType);
    }

    [StandsInFor("UnityEngine.GameObject", "GetComponentInChildren")]
    public static Component? PartInChildren(GameObject owner, Type type, bool includeInactive)
    {
        return PartsInChildren(owner, type).FirstOrDefault();
    }

    /// <summary>The engine writes what it finds just before a place in the caller's own frame.</summary>
    [StandsInFor("UnityEngine.GameObject", "GetComponentFastPath")]
    public static unsafe void PartInto(GameObject owner, Type type, nint oneFurtherThanResultValue)
    {
        Unsafe.AsRef<object?>((void*)(oneFurtherThanResultValue - sizeof(nint))) = Part(owner, type);
    }

    [StandsInFor("UnityEngine.Component", "GetComponentFastPath")]
    public static void PartInto(Component part, Type type, nint oneFurtherThanResultValue)
    {
        PartInto(OwnerOf(part), type, oneFurtherThanResultValue);
    }

    [StandsInFor("UnityEngine.GameObject", "GetComponentsInternal")]
    public static Array Parts(GameObject owner, Type type, bool useSearchTypeAsArrayReturnType, bool recursive, bool includeInactive, bool reverse, object resultList)
    {
        if (reverse || resultList is not null)
        {
            throw new NotSupportedException("Unity's search for parts upwards, or into a list, has no answer outside the game");
        }
        var found = recursive ? PartsInChildren(owner, type).ToList() : Of(owner).Parts.FindAll(type.IsInstanceOfType);
        var answer = Array.CreateInstance(useSearchTypeAsArrayReturnType ? type : typeof(Component), found.Count);
        for (var i = 0; i < found.Count; i++)
        {
            answer.SetValue(found[i], i);
        }
        return answer;
    }

    internal static IEnumerable<GameObject> WithChildren(GameObject owner)
    {
        return Of(TransformOf(owner)).Children.SelectMany(child => WithChildren(OwnerOf(child))).Prepend(owner);
    }

    private static IEnumerable<Component> PartsInChildren(GameObject owner, Type type)
    {
        foreach (var part in Of(owner).Parts.Where(type.IsInstanceOfType))
        {
            yield return part;
        }
        foreach (var child in Of(TransformOf(owner)).Children)
        {
            foreach (var part in PartsInChildren(OwnerOf(child), type))
            {
                yield return part;
            }
        }
    }

    [StandsInFor("UnityEngine.Transform", "SetParent")]
    public static void SetParent(Transform child, Transform? parent, bool worldPositionStays)
    {
        SetParent(child, parent);
    }

    [StandsInFor("UnityEngine.Transform", "get_localPosition_Injected")]
    public static void LocalPosition(Transform self, out Vector3 ret)
    {
        ret = Of(self).Position;
    }

    [StandsInFor("UnityEngine.Transform", "set_localPosition_Injected")]
    public static void SetLocalPosition(Transform self, ref Vector3 value)
    {
        Of(self).Position = value;
    }

    [StandsInFor("UnityEngine.Transform", "get_localRotation_Injected")]
    public static void LocalRotation(Transform self, out Quaternion ret)
    {
        ret = Of(self).Rotation;
    }

    [StandsInFor("UnityEngine.Transform", "set_localRotation_Injected")]
    public static void SetLocalRotation(Transform self, ref Quaternion value)
    {
        Of(self).Rotation = value;
    }

    [StandsInFor("UnityEngine.Transform", "get_localScale_Injected")]
    public static void LocalScale(Transform self, out Vector3 ret)
    {
        ret = Of(self).Scale;
    }

    [StandsInFor("UnityEngine.Transform", "set_localScale_Injected")]
    public static void SetLocalScale(Transform self, ref Vector3 value)
    {
        Of(self).Scale = value;
    }

    [StandsInFor("UnityEngine.Transform", "get_position_Injected")]
    public static void Position(Transform self, out Vector3 ret)
    {
        ret = Of(self).Parent is { } parent ? ToWorld(parent, Of(self).Position) : Of(self).Position;
    }

    [StandsInFor("UnityEngine.Transform", "get_rotation_Injected")]
    public static void Rotation(Transform self, out Quaternion ret)
    {
        ret = Of(self).Rotation;
        if (Of(self).Parent is { } parent)
        {
            Rotation(parent, out var above);
            ret = above * ret;
        }
    }

    [StandsInFor("UnityEngine.Transform", "TransformPoint_Injected")]
    public static void TransformPoint(Transform self, ref Vector3 position, out Vector3 ret)
    {
        ret = ToWorld(self, position);
    }

    [StandsInFor("UnityEngine.Transform", "TransformVector_Injected")]
    public static void TransformVector(Transform self, ref Vector3 vector, out Vector3 ret)
    {
        ret = ToWorld(self, vector) - ToWorld(self, Vector3.zero);
    }

    private static Vector3 ToWorld(Transform self, Vector3 point)
    {
        for (var at = self; at is not null; at = Of(at).Parent!)
        {
            var own = Of(at);
            point = own.Position + (own.Rotation * Vector3.Scale(point, own.Scale));
        }
        return point;
    }

    [StandsInFor("UnityEngine.Collider", "get_isTrigger")]
    public static bool IsTrigger(Collider self)
    {
        return Of(self).Trigger;
    }

    [StandsInFor("UnityEngine.BoxCollider", "get_center_Injected")]
    public static void Center(BoxCollider self, out Vector3 ret)
    {
        ret = Of(self).Center;
    }

    [StandsInFor("UnityEngine.BoxCollider", "set_size_Injected")]
    public static void SetSize(BoxCollider self, ref Vector3 value)
    {
        Of(self).Size = value;
    }

    [StandsInFor("UnityEngine.BoxCollider", "set_center_Injected")]
    public static void SetCenter(BoxCollider self, ref Vector3 value)
    {
        Of(self).Center = value;
    }

    [StandsInFor("UnityEngine.BoxCollider", "get_size_Injected")]
    public static void Size(BoxCollider self, out Vector3 ret)
    {
        ret = Of(self).Size;
    }

    [StandsInFor("UnityEngine.SphereCollider", "get_center_Injected")]
    public static void Center(SphereCollider self, out Vector3 ret)
    {
        ret = Of(self).Center;
    }

    [StandsInFor("UnityEngine.SphereCollider", "get_radius")]
    public static float Radius(SphereCollider self)
    {
        return Of(self).Radius;
    }

    [StandsInFor("UnityEngine.CapsuleCollider", "get_center_Injected")]
    public static void Center(CapsuleCollider self, out Vector3 ret)
    {
        ret = Of(self).Center;
    }

    [StandsInFor("UnityEngine.CapsuleCollider", "get_radius")]
    public static float Radius(CapsuleCollider self)
    {
        return Of(self).Radius;
    }

    [StandsInFor("UnityEngine.CapsuleCollider", "get_height")]
    public static float Height(CapsuleCollider self)
    {
        return Of(self).Height;
    }

    [StandsInFor("UnityEngine.CapsuleCollider", "get_direction")]
    public static int Direction(CapsuleCollider self)
    {
        return Of(self).Direction;
    }

    [StandsInFor("UnityEngine.TextAsset", "get_bytes")]
    public static byte[] Bytes(TextAsset self)
    {
        return Of(self).Bytes;
    }

    /// <summary>The meshes and materials are only drawn, so none are read.</summary>
    [StandsInFor("UnityEngine.MeshFilter", "get_sharedMesh")]
    public static Mesh? SharedMesh(MeshFilter self)
    {
        return null;
    }

    [StandsInFor("UnityEngine.Renderer", "GetSharedMaterialArray")]
    public static Material[] SharedMaterials(Renderer self)
    {
        return [];
    }
}
