using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace Dsp.Extract;

/// <summary>An asset's fields, with the file it lies in, which its pointers to other assets start from.</summary>
internal sealed record GameAsset(AssetsFileInstance File, long PathId, AssetClassID Class, AssetTypeValueField Fields);

/// <summary>The installed game's asset files, opened for reading its resources by path.</summary>
internal sealed class GameAssets : IDisposable
{
    private readonly AssetsManager _manager = new();
    private readonly AssetsFileInstance _resources;
    private readonly Dictionary<string, List<(int File, long PathId)>> _container = new(StringComparer.Ordinal);
    private readonly AssetsFileInstance _globals;

    public GameAssets(string install)
    {
        var data = Path.Combine(install, "DSPGAME_Data");
        _manager.LoadClassPackage(Path.Combine(AppContext.BaseDirectory, "classdata.tpk"));
        _globals = _manager.LoadAssetsFile(Path.Combine(data, "globalgamemanagers"), true);
        _manager.LoadClassDatabaseFromPackage(_globals.file.Metadata.UnityVersion);
        _manager.MonoTempGenerator = new MonoCecilTempGenerator(Path.Combine(data, "Managed"));
        _resources = _manager.LoadAssetsFile(Path.Combine(data, "resources.assets"), true);
        var manager = _manager.GetBaseField(_globals, _globals.file.GetAssetsOfType(AssetClassID.ResourceManager)[0]);
        foreach (var pair in manager["m_Container.Array"].Children)
        {
            var path = pair["first"].AsString;
            if (!_container.TryGetValue(path, out var assets))
            {
                assets = [];
                _container[path] = assets;
            }
            assets.Add((pair["second.m_FileID"].AsInt, pair["second.m_PathID"].AsLong));
        }
    }

    /// <summary>The resource at a path as the game names it, of one of the classes asked for; null when there is none.</summary>
    public GameAsset? Resource(string path, Func<AssetClassID, bool> wanted)
    {
        if (!_container.TryGetValue(path.ToLowerInvariant(), out var assets))
        {
            return null;
        }
        foreach (var (file, id) in assets)
        {
            var asset = Follow(_globals, file, id, wanted);
            if (asset is not null)
            {
                return asset;
            }
        }
        return null;
    }

    /// <summary>The asset a pointer field leads to when it is of one of the classes asked for; null otherwise.</summary>
    public GameAsset? Follow(AssetsFileInstance from, AssetTypeValueField pointer, Func<AssetClassID, bool> wanted)
    {
        return Follow(from, pointer["m_FileID"].AsInt, pointer["m_PathID"].AsLong, wanted);
    }

    /// <summary>A script component's class, by its namespace and name.</summary>
    public string ScriptName(GameAsset component)
    {
        var script = Follow(component.File, component.Fields["m_Script"], _ => true)
            ?? throw new InvalidDataException("A script component in the game's assets names no script");
        var space = script.Fields["m_Namespace"].AsString;
        var name = script.Fields["m_ClassName"].AsString;
        return space.Length == 0 ? name : $"{space}.{name}";
    }

    public void Dispose()
    {
        _manager.UnloadAll();
    }

    private GameAsset? Follow(AssetsFileInstance from, int file, long id, Func<AssetClassID, bool> wanted)
    {
        if (id == 0)
        {
            return null;
        }
        var info = _manager.GetExtAsset(from, file, id, onlyGetInfo: true);
        if (info.info is null || !wanted((AssetClassID)info.info.TypeId))
        {
            return null;
        }
        return new GameAsset(info.file, id, (AssetClassID)info.info.TypeId, _manager.GetBaseField(info.file, info.info));
    }
}
