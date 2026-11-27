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
    private readonly Lazy<GameData> _data = new(() => GameDataStore.Load(settings));

    public Settings Settings => settings;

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
        catch (Exception ex) when (ex is Core.Planning.PlanException or KeyNotFoundException or BlueprintFormatException
            or ArgumentException or FileNotFoundException or InvalidOperationException)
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
