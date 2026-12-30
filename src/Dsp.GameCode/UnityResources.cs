using System.Collections;
using System.Reflection;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Dsp.Extract;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Dsp.GameCode;

/// <summary>
/// The game's resources, made into its own objects from its asset files: its tables, its settings and its
/// prefabs with their parts. Pictures, sounds, meshes and materials are left out, as only the screen needs them.
/// </summary>
public static class UnityResources
{
    /// <summary>A part that only says how a building is drawn, at length.</summary>
    private const string DrawingPart = "LODModelDesc";

    private static readonly Dictionary<(string Path, Type Type), Object?> Loaded = [];
    private static readonly Dictionary<Type, Dictionary<string, FieldInfo>> Fields = [];

    /// <summary>What has been made of an asset. A prefab's parts may point to each other and into other prefabs.</summary>
    private static readonly Dictionary<(string File, long Id), Object> Made = [];

    /// <summary>The game objects whose drawing part was left out.</summary>
    private static readonly HashSet<GameObject> Drawn = [];
    private static GameAssets? _assets;

    internal static void Use(GameAssets assets)
    {
        _assets = assets;
    }

    /// <summary>Whether the game has a model to draw something with, which here is never loaded.</summary>
    internal static bool HasModel(GameObject? prefab)
    {
        return prefab is not null && UnityObjects.WithChildren(prefab).Any(Drawn.Contains);
    }

    [StandsInFor("UnityEngine.ResourcesAPIInternal", "Load")]
    public static Object? Load(string path, Type type)
    {
        if (!Loaded.TryGetValue((path, type), out var thing))
        {
            thing = Read(path, type);
            Loaded[(path, type)] = thing;
        }
        return thing;
    }

    private static Object? Read(string path, Type type)
    {
        var assets = _assets ?? throw new InvalidOperationException("The game's assets aren't open");
        if (type == typeof(TextAsset))
        {
            return assets.Resource(path, c => c == AssetClassID.TextAsset) is { } text ? Text(text) : null;
        }
        if (typeof(ScriptableObject).IsAssignableFrom(type) || type == typeof(Object))
        {
            var asset = assets.Resource(path, c => c is AssetClassID.MonoBehaviour);
            if (asset is not null)
            {
                return Scripted(asset);
            }
        }
        if (type == typeof(GameObject) || type == typeof(Object))
        {
            return assets.Resource(path, c => c == AssetClassID.GameObject) is { } prefab ? (GameObject)PartOfPrefab(prefab)! : null;
        }
        return null;
    }

    /// <summary>An object kept as an asset of its own, such as a table or a group of settings.</summary>
    private static Object Scripted(GameAsset asset)
    {
        if (Made.TryGetValue((asset.File.path, asset.PathId), out var earlier))
        {
            return earlier;
        }
        var type = GameType(_assets!.ScriptName(asset)) ?? throw new InvalidDataException($"The game's code has no {_assets.ScriptName(asset)}, which its assets name");
        var made = UnityObjects.Create(type);
        Made[(asset.File.path, asset.PathId)] = made;
        UnityObjects.Of(made).Name = asset.Fields["m_Name"].AsString;
        Fill(made, asset.Fields, (pointer, type) => Pointed(asset, pointer, type));
        if (made is ISerializationCallbackReceiver receiver)
        {
            receiver.OnAfterDeserialize();
        }
        return made;
    }

    /// <summary>
    /// What a setting points to, when it is something the game's logic reads: bytes, or how a shot is drawn,
    /// without which the game keeps no list of such shots. The rest is for the screen.
    /// </summary>
    private static Object? Pointed(GameAsset from, AssetTypeValueField pointer, Type type)
    {
        if (type == typeof(TextAsset))
        {
            return _assets!.Follow(from.File, pointer, c => c == AssetClassID.TextAsset) is { } text ? Text(text) : null;
        }
        if (type == typeof(RenderableObjectDesc))
        {
            return _assets!.Follow(from.File, pointer, c => c == AssetClassID.MonoBehaviour) is { } script ? PartOfPrefab(script) : null;
        }
        return null;
    }

    /// <summary>Whether a script's asset is one by itself, not a part of a game object.</summary>
    private static bool IsOnItsOwn(GameAsset script)
    {
        return script.Fields["m_GameObject.m_PathID"].AsLong == 0;
    }

    /// <summary>A game object or a part of one, once the whole prefab it is in has been made.</summary>
    private static Object? PartOfPrefab(GameAsset asset)
    {
        if (!Made.TryGetValue((asset.File.path, asset.PathId), out var made))
        {
            var root = asset.Class == AssetClassID.GameObject ? asset : Owner(asset);
            while (_assets!.Follow(root.File, root.Fields["m_Component.Array"][0]["component"], _ => true) is { } place
                && _assets.Follow(place.File, place.Fields["m_Father"], _ => true) is { } above)
            {
                root = Owner(above);
            }
            new Prefab(_assets).Build(root);
            made = Made.GetValueOrDefault((asset.File.path, asset.PathId));
        }
        return made;
    }

    private static GameAsset Owner(GameAsset part)
    {
        return _assets!.Follow(part.File, part.Fields["m_GameObject"], _ => true)
            ?? throw new InvalidDataException("A part in the game's assets belongs to no game object");
    }

    private static TextAsset Text(GameAsset asset)
    {
        var made = (TextAsset)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(TextAsset));
        UnityObjects.Of(made).Bytes = asset.Fields["m_Script"].AsByteArray;
        return made;
    }

    /// <summary>Something only drawn with: it is there, and holds nothing.</summary>
    private static Object Blank(Type type)
    {
        if (!Loaded.TryGetValue(("", type), out var blank))
        {
            blank = (Object)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
            UnityObjects.Of(blank);
            Loaded[("", type)] = blank;
        }
        return blank!;
    }

    private static Type? GameType(string name)
    {
        return typeof(LDB).Assembly.GetType(name);
    }

    /// <summary>Sets the fields the asset holds. What an asset points to comes from <paramref name="pointed"/>.</summary>
    private static void Fill(object made, AssetTypeValueField from, Func<AssetTypeValueField, Type, Object?> pointed)
    {
        var fields = FieldsOf(made.GetType());
        foreach (var child in from.Children)
        {
            if (!fields.TryGetValue(child.FieldName, out var field))
            {
                continue;
            }
            var value = Value(field.FieldType, child, pointed);
            if (value is not null)
            {
                field.SetValue(made, value);
            }
        }
    }

    private static object? Value(Type type, AssetTypeValueField from, Func<AssetTypeValueField, Type, Object?> pointed)
    {
        if (type == typeof(Material) || type == typeof(Mesh) || type == typeof(ComputeShader))
        {
            return from["m_PathID"].AsLong == 0 ? null : Blank(type);
        }
        if (typeof(Object).IsAssignableFrom(type))
        {
            var found = pointed(from, type);
            return type.IsInstanceOfType(found) ? found : null;
        }
        if (type.IsEnum)
        {
            return Enum.ToObject(type, from.AsLong);
        }
        if (type == typeof(string))
        {
            return from.AsString;
        }
        if (type.IsPrimitive)
        {
            return Type.GetTypeCode(type) switch
            {
                TypeCode.Boolean => from.AsBool,
                TypeCode.SByte => from.AsSByte,
                TypeCode.Byte => from.AsByte,
                TypeCode.Int16 => from.AsShort,
                TypeCode.UInt16 => from.AsUShort,
                TypeCode.Int32 => unchecked((int)from.AsLong),
                TypeCode.UInt32 => from.AsUInt,
                TypeCode.Int64 => from.AsLong,
                TypeCode.UInt64 => from.AsULong,
                TypeCode.Single => from.AsFloat,
                TypeCode.Double => from.AsDouble,
                _ => throw new InvalidDataException($"The field {from.FieldName} is a {type.Name}, which Unity's assets don't hold"),
            };
        }
        if (type.IsArray || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)))
        {
            var inner = type.IsArray ? type.GetElementType()! : type.GetGenericArguments()[0];
            var list = from["Array"];
            if (list.IsDummy)
            {
                return null;
            }
            if (inner == typeof(byte) && list.TemplateField.ValueType == AssetValueType.ByteArray)
            {
                return list.AsByteArray;
            }
            var items = Array.CreateInstance(inner, list.Children.Count);
            for (var i = 0; i < items.Length; i++)
            {
                items.SetValue(Value(inner, list.Children[i], pointed), i);
            }
            return type.IsArray ? items : (IList)Activator.CreateInstance(type, items)!;
        }
        if (type == typeof(AnimationCurve) || type == typeof(Gradient))
        {
            return Activator.CreateInstance(type);
        }
        var made = type.IsValueType || type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, []) is not null
            ? Activator.CreateInstance(type, nonPublic: true)!
            : System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        Fill(made, from, pointed);
        return made;
    }

    private static Dictionary<string, FieldInfo> FieldsOf(Type type)
    {
        if (!Fields.TryGetValue(type, out var fields))
        {
            fields = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
            for (var at = type; at is not null && at != typeof(Object) && at != typeof(object); at = at.BaseType)
            {
                foreach (var field in at.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    fields.TryAdd(field.Name, field);
                }
            }
            Fields[type] = fields;
        }
        return fields;
    }

    /// <summary>One prefab being made: its parts may point to each other, so all are there before their fields are set.</summary>
    private sealed class Prefab(GameAssets assets)
    {
        private readonly List<(Component Part, GameAsset Asset)> _scripts = [];

        public void Build(GameAsset root)
        {
            Make(root, null);
            foreach (var (part, asset) in _scripts)
            {
                Fill(part, asset.Fields, (pointer, _) => Pointed(asset, pointer));
            }
        }

        private Object? Pointed(GameAsset from, AssetTypeValueField pointer)
        {
            var to = assets.Follow(from.File, pointer, IsPart);
            if (to is null)
            {
                return null;
            }
            return to.Class == AssetClassID.MonoBehaviour && IsOnItsOwn(to) ? Scripted(to) : PartOfPrefab(to);
        }

        private static bool IsPart(AssetClassID kind)
        {
            return kind is AssetClassID.GameObject or AssetClassID.Transform or AssetClassID.MonoBehaviour;
        }

        private GameObject Make(GameAsset asset, Transform? parent)
        {
            var made = new GameObject(asset.Fields["m_Name"].AsString);
            Made[(asset.File.path, asset.PathId)] = made;
            var place = made.transform;
            UnityObjects.SetParent(place, parent);
            var children = new List<GameAsset>();
            foreach (var slot in asset.Fields["m_Component.Array"].Children)
            {
                var part = assets.Follow(asset.File, slot["component"], _ => true);
                if (part is null)
                {
                    continue;
                }
                switch (part.Class)
                {
                    case AssetClassID.Transform:
                        Made[(part.File.path, part.PathId)] = place;
                        var native = UnityObjects.Of(place);
                        native.Position = Vector(part.Fields["m_LocalPosition"]);
                        var turn = part.Fields["m_LocalRotation"];
                        native.Rotation = new Quaternion(turn["x"].AsFloat, turn["y"].AsFloat, turn["z"].AsFloat, turn["w"].AsFloat);
                        native.Scale = Vector(part.Fields["m_LocalScale"]);
                        foreach (var child in part.Fields["m_Children.Array"].Children)
                        {
                            var childPlace = assets.Follow(part.File, child, c => c == AssetClassID.Transform);
                            if (childPlace is not null && assets.Follow(childPlace.File, childPlace.Fields["m_GameObject"], _ => true) is { } childObject)
                            {
                                children.Add(childObject);
                            }
                        }
                        break;
                    case AssetClassID.BoxCollider:
                        AddCollider(made, typeof(BoxCollider), part);
                        break;
                    case AssetClassID.SphereCollider:
                        AddCollider(made, typeof(SphereCollider), part);
                        break;
                    case AssetClassID.CapsuleCollider:
                        AddCollider(made, typeof(CapsuleCollider), part);
                        break;
                    case AssetClassID.MonoBehaviour:
                        if (GameType(assets.ScriptName(part)) is not { } type)
                        {
                            break;
                        }
                        if (type.Name == DrawingPart)
                        {
                            Drawn.Add(made);
                        }
                        else
                        {
                            var script = UnityObjects.AddPart(made, type);
                            Made[(part.File.path, part.PathId)] = script;
                            _scripts.Add((script, part));
                        }
                        break;
                    default:
                        break;
                }
            }
            foreach (var child in children)
            {
                Make(child, place);
            }
            return made;
        }

        private static void AddCollider(GameObject owner, Type type, GameAsset asset)
        {
            var native = UnityObjects.Of(UnityObjects.AddPart(owner, type));
            native.Trigger = asset.Fields["m_IsTrigger"].AsBool;
            native.Center = Vector(asset.Fields["m_Center"]);
            if (type == typeof(BoxCollider))
            {
                native.Size = Vector(asset.Fields["m_Size"]);
                return;
            }
            native.Radius = asset.Fields["m_Radius"].AsFloat;
            if (type == typeof(CapsuleCollider))
            {
                native.Height = asset.Fields["m_Height"].AsFloat;
                native.Direction = asset.Fields["m_Direction"].AsInt;
            }
        }

        private static Vector3 Vector(AssetTypeValueField from)
        {
            return new Vector3(from["x"].AsFloat, from["y"].AsFloat, from["z"].AsFloat);
        }
    }
}
