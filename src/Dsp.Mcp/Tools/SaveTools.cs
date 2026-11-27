using System.ComponentModel;
using Dsp.Core.Saves;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Dsp.Mcp.Tools;

[McpServerToolType]
public sealed class SaveTools(GameContext context)
{
    [McpServerTool(Name = "list_saves", ReadOnly = true, Idempotent = true)]
    [Description("Lists the saves in the game's save folder, newest first, from what each says about itself before its world: " +
        "the game build that saved it, play time, when it was saved, sandbox, peaceful or with Dark Fog (and the Dark Fog " +
        "settings), the galaxy's seed, star count and resource multiplier, and whether the file is complete. Reads no world " +
        "data and changes nothing.")]
    public string ListSaves(
        [Description("Only saves whose name contains this text (any case).")] string? search = null)
    {
        return GameContext.Answer(() =>
        {
            var saves = new List<object>();
            var unreadable = new List<object>();
            foreach (var path in Directory.EnumerateFiles(context.Settings.Saves, "*.dsv").OrderByDescending(File.GetLastWriteTimeUtc))
            {
                if (search is not null && !Path.GetFileNameWithoutExtension(path).Contains(search, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                try
                {
                    var h = SaveHeaderReader.Read(path);
                    saves.Add(new
                    {
                        name = h.Name,
                        savedAt = h.SavedAt.ToLocalTime(),
                        playTimeHours = Math.Round(h.PlayTime.TotalHours, 1),
                        gameVersion = h.GameVersion,
                        darkFog = !h.Peaceful,
                        sandbox = h.Sandbox,
                        seed = h.Galaxy?.Seed,
                        stars = h.Galaxy?.StarCount,
                        resourceMultiplier = h.Galaxy?.ResourceMultiplier,
                        combat = h.Peaceful ? null : h.Galaxy?.Combat,
                        sizeMB = Math.Round(h.SizeBytes / 1048576.0, 1),
                        complete = h.Complete,
                    });
                }
                catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException or IOException)
                {
                    unreadable.Add(new { name = Path.GetFileNameWithoutExtension(path), problem = ex.Message });
                }
            }
            return new { folder = context.Settings.Saves, count = saves.Count, saves, unreadable = unreadable.Count > 0 ? unreadable : null };
        });
    }

    [McpServerTool(Name = "save_screenshot", ReadOnly = true, Idempotent = true)]
    [Description("The screenshot a save carries, the picture the game's load menu shows for it.")]
    public IEnumerable<ContentBlock> SaveScreenshot(
        [Description("The save's name as list_saves shows it (the file name without .dsv).")] string name)
    {
        var path = Path.Combine(context.Settings.Saves, name + ".dsv");
        if (!File.Exists(path))
        {
            throw new McpException($"No save named \"{name}\" in {context.Settings.Saves}; list_saves shows the names");
        }
        SaveHeader header;
        byte[]? png;
        try
        {
            header = SaveHeaderReader.ReadWithScreenshot(path, out png);
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException or IOException)
        {
            throw new McpException(ex.Message);
        }
        if (png is null)
        {
            throw new McpException($"\"{name}\" has no screenshot");
        }
        return
        [
            new TextContentBlock { Text = $"{header.Name}, saved {header.SavedAt.ToLocalTime():yyyy-MM-dd HH:mm}, {header.PlayTime.TotalHours:0.0} hours played" },
            ImageContentBlock.FromBytes(png, "image/png"),
        ];
    }
}
