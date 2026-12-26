using System.Text.Json;
using Dsp.Core;
using Dsp.Core.Blueprints;
using Dsp.Core.Game;
using Dsp.Extract;
using ModelContextProtocol;

namespace Dsp.Mcp;

/// <summary>This machine's settings and the installed game's data, shared by every tool.</summary>
public sealed class GameContext(Settings settings)
{
    /// <summary>A load that fails is tried again the next time the data is needed, which the other modes of Lazy don't do.</summary>
    private readonly Lazy<GameData> _data = new(() => GameDataStore.Load(settings), LazyThreadSafetyMode.PublicationOnly);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Blueprint> _previews = new(StringComparer.Ordinal);
    private int _previewCount;

    public Settings Settings => settings;

    /// <summary>
    /// A save's progress, by its name, or the newest save for "newest"; with
    /// <paramref name="withFactories"/> on, every planet's factory too.
    /// </summary>
    public SaveProgress Progress(string save, bool withFactories = false)
    {
        return SaveReader.Read(SavePath(save), withFactories);
    }

    public SaveProgressReader SaveReader => SaveProgressReader.For(settings.Install, Data);

    /// <summary>
    /// A save's file by its name, or the newest one for "newest": in the game's save folder, or with
    /// <paramref name="edited"/> on among the edited copies.
    /// </summary>
    public string SavePath(string save, bool edited = false)
    {
        var folder = edited ? settings.EditedSaves : settings.Saves;
        var path = save.Trim().Equals("newest", StringComparison.OrdinalIgnoreCase)
            ? Directory.EnumerateFiles(folder, "*.dsv").MaxBy(File.GetLastWriteTimeUtc)
                ?? throw new FileNotFoundException($"No saves in {folder}")
            : Path.Combine(folder, save.Trim() + ".dsv");
        return File.Exists(path)
            ? path
            : throw new FileNotFoundException($"No save named \"{save}\" in {folder}{(edited ? "" : "; list_saves shows the names")}");
    }

    /// <summary>Where the builder writes: the AI folder inside the game's blueprint folder.</summary>
    public string BuilderFolder => Path.Combine(settings.GameBlueprints, "AI");

    /// <summary>Keeps a previewed blueprint until it is written, and returns its id.</summary>
    public string KeepPreview(Blueprint blueprint)
    {
        var id = $"p{Interlocked.Increment(ref _previewCount)}";
        _previews[id] = blueprint;
        return id;
    }

    /// <summary>
    /// The blueprint a builder tool starts from: a file by its path, or an earlier preview by its id.
    /// Exactly one of the two is given.
    /// </summary>
    public (Blueprint Blueprint, object Source) StartFrom(string? path, string? previewId, string? where)
    {
        if ((path is null) == (previewId is null))
        {
            throw new ArgumentException("Give either a blueprint path or a preview id to start from");
        }
        if (previewId is not null)
        {
            return (Preview(previewId), new { previewId });
        }
        var copy = FindCopy(path!, where);
        return (BlueprintCodec.Parse(File.ReadAllText(copy.FullPath)), new { path = path!.Replace('\\', '/'), readFrom = copy.Root.ToString().ToLowerInvariant() });
    }

    public Blueprint Preview(string id)
    {
        return _previews.TryGetValue(id.Trim(), out var blueprint)
            ? blueprint
            : throw new KeyNotFoundException($"No preview \"{id}\" in this session; previews last until the server stops, so preview again");
    }

    /// <summary>The installed game's data, extracted the first time it is needed for this build.</summary>
    public GameData Data => _data.Value;

    public static string ToJson(object value)
    {
        return JsonSerializer.Serialize(value, GameData.Json);
    }

    /// <summary>
    /// Runs a tool's work, turning the errors a caller can act on into tool errors that carry
    /// their message.
    /// </summary>
    public static string Answer(Func<object> work)
    {
        try
        {
            return ToJson(work());
        }
        catch (Exception ex) when (ex is Core.Planning.PlanException or KeyNotFoundException or BlueprintFormatException or IOException
            or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            throw new McpException(ex.Message);
        }
    }

    /// <summary>A blueprint copy by its path as list_blueprints shows it, from the place named or the first place it is.</summary>
    public BlueprintCopy FindCopy(string path, string? where)
    {
        var entries = BlueprintLocations.Scan(settings.GameBlueprints, settings.RepoBlueprints);
        var normalized = path.Replace('\\', '/').Trim();
        var entry = entries.FirstOrDefault(e => string.Equals(e.RelativePath, normalized, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"No blueprint at \"{path}\" in the game's folder or the repo; list_blueprints shows the paths");
        if (where is null)
        {
            return entry.Copies[0];
        }
        if (!Enum.TryParse<BlueprintRoot>(where, ignoreCase: true, out var root))
        {
            throw new ArgumentException($"\"{where}\" is not a place; use game, library, wip or imported");
        }
        return entry.Copies.FirstOrDefault(c => c.Root == root)
            ?? throw new KeyNotFoundException($"\"{path}\" has no copy in {root.ToString().ToLowerInvariant()}; it is in {string.Join(", ", entry.Copies.Select(c => c.Root.ToString().ToLowerInvariant()))}");
    }
}
