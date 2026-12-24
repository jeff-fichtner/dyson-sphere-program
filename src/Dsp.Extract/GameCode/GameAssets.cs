using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace Dsp.Extract;

/// <summary>An asset's fields, with the file it lies in, which its pointers to other assets start from.</summary>
internal sealed record GameAsset(AssetsFileInstance File, long PathId, AssetClassID Class, AssetTypeValueField Fields);

/// <summary>
/// The installed game's asset files, for reading its resources by path. They are opened by the first
/// read and again by the first after <see cref="Close"/>, so that a program that stays running
/// doesn't keep the game from being updated.
/// </summary>
internal sealed class GameAssets(string install) : IDisposable
{
    private readonly string _data = Path.Combine(install, "DSPGAME_Data");
    private readonly Dictionary<string, List<(int File, long PathId)>> _container = new(StringComparer.Ordinal);
    private (AssetsManager Manager, AssetsFileInstance Globals)? _open;

    private (AssetsManager Manager, AssetsFileInstance Globals) Opened => _open ??= Open();

    /// <summary>Lets go of the files. Assets handed out before then can't be followed any further.</summary>
    public void Close()
    {
        _open?.Manager.UnloadAll();
        _open = null;
    }

    private (AssetsManager Manager, AssetsFileInstance Globals) Open()
    {
        var files = new AssetsManager();
        files.LoadClassPackage(Path.Combine(AppContext.BaseDirectory, "classdata.tpk"));
        var globals = files.LoadAssetsFile(Path.Combine(_data, "globalgamemanagers"), true);
        files.LoadClassDatabaseFromPackage(globals.file.Metadata.UnityVersion);
        files.MonoTempGenerator = new MonoCecilTempGenerator(Path.Combine(_data, "Managed"));
        if (_container.Count == 0)
        {
            ReadContainer(files, globals);
        }
        return (files, globals);
    }

    private void ReadContainer(AssetsManager files, AssetsFileInstance globals)
    {
        var manager = files.GetBaseField(globals, globals.file.GetAssetsOfType(AssetClassID.ResourceManager)[0]);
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
        var globals = Opened.Globals;
        if (!_container.TryGetValue(path.ToLowerInvariant(), out var assets))
        {
            return null;
        }
        foreach (var (file, id) in assets)
        {
            var asset = Follow(globals, file, id, wanted);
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
        Close();
    }

    private GameAsset? Follow(AssetsFileInstance from, int file, long id, Func<AssetClassID, bool> wanted)
    {
        if (id == 0)
        {
            return null;
        }
        var manager = Opened.Manager;
        var info = manager.GetExtAsset(from, file, id, onlyGetInfo: true);
        if (info.info is null || !wanted((AssetClassID)info.info.TypeId))
        {
            return null;
        }
        return new GameAsset(info.file, id, (AssetClassID)info.info.TypeId, manager.GetBaseField(info.file, info.info));
    }
}
