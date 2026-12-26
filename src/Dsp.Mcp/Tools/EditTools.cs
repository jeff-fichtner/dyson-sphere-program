using System.ComponentModel;
using Dsp.Core.Blueprints;
using Dsp.Extract;
using ModelContextProtocol.Server;

namespace Dsp.Mcp.Tools;

[McpServerToolType]
public sealed class EditTools(GameContext context)
{
    private const int MostListed = 200;

    [McpServerTool(Name = "inspect_save", ReadOnly = true, Idempotent = true)]
    [Description("What edit_save can change in a save, as it is now, with the ids and numbers its edits take. Without a planet: " +
        "where the player is, soil, the inventory and logistics slots, the research queue and what is begun, and the planets " +
        "with a factory. With a planet: its vein groups and how many buildings of each kind it has. With a building's name too: " +
        "each of those with its id, place, settings and what it holds. The save is only read.")]
    public string InspectSave(
        [Description("A save's name as list_saves shows it, or \"newest\"; with edited, the name edit_save gave it.")] string save = "newest",
        [Description("The planet's id, star number × 100 + planet number.")] int? planet = null,
        [Description("List the planet's buildings of this kind, by English name or item id.")] string? building = null,
        [Description("Only the building with this id.")] int? buildingId = null,
        [Description("The save is a copy edit_save wrote, in the edited saves' folder.")] bool edited = false)
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var path = context.SavePath(save, edited);
            var inspector = new SaveInspector(context.SaveReader, data);
            var name = Path.GetFileNameWithoutExtension(path);
            if (planet is null)
            {
                if (building is not null || buildingId is not null)
                {
                    throw new ArgumentException("Name the planet the building is on");
                }
                return new { gameBuild = data.GameVersion, save = name, state = inspector.Save(path) };
            }
            var kind = building is null ? (int?)null : data.FindItem(building).Id;
            var found = inspector.Buildings(path, planet.Value, kind, buildingId);
            if (building is null && buildingId is null)
            {
                return new
                {
                    gameBuild = data.GameVersion,
                    save = name,
                    planet,
                    veinGroups = inspector.Veins(path, planet.Value),
                    buildings = found
                        .GroupBy(b => b.Building)
                        .OrderBy(g => g.Key, StringComparer.Ordinal)
                        .ToDictionary(g => g.Key, g => g.Count()),
                };
            }
            return new
            {
                gameBuild = data.GameVersion,
                save = name,
                planet,
                count = found.Count,
                notListed = found.Count > MostListed ? found.Count - MostListed : (int?)null,
                buildings = found.Take(MostListed).ToList(),
            };
        });
    }

    [McpServerTool(Name = "edit_save", ReadOnly = false, Destructive = false)]
    [Description("Writes a changed copy of a save as a new file in the edited saves' folder (DSP_EDITED_SAVE_DIR); the save itself " +
        "is only read, and nothing is ever written over. Edits are made in order, and either all of them are or no file is " +
        "written. They set: what the inventory, logistics slots, a storage box, tank or station holds, and soil (Items); research " +
        "done, with its recipes and everything it raises (Research); the research queue (Queue); what a vein group holds (Veins); " +
        "and a machine's or lab's recipe, a sorter's or splitter's filter, a box's blocked slots, a station's slots (Building). " +
        "They also move the player to any planet (Move), put up a building or a blueprint (Add) and " +
        "take buildings down (Remove); those three are made by the game's own code with its own checks, and refuse with the game's reason. " +
        "What a building gives back when its setting changes goes to the inventory. Before the new file gets its name it is " +
        "read back in full, compared with the save outside the parts changed, and checked for what the game counts twice. Answers with each value changed, old and new, and the checks made. To play the new save, copy it " +
        "into the game's save folder; the game may stop counting achievements for a save whose numbers it finds abnormal.")]
    public string EditSave(
        [Description("The save to start from: its name as list_saves shows it, or \"newest\"; with edited, the name edit_save gave it.")] string save,
        [Description("The new save's name, without .dsv. No file may have it already.")] string name,
        [Description("The changes, in order. inspect_save shows the ids, vein groups and current values they take.")] SaveEdit[] edits,
        [Description("The save to start from is itself a copy edit_save wrote.")] bool edited = false)
    {
        return GameContext.Answer(() =>
        {
            var newName = name.Trim();
            if (newName.Length == 0 || newName != Path.GetFileName(newName) || newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new ArgumentException($"\"{name}\" can't be a file's name");
            }
            var data = context.Data;
            var source = context.SavePath(save, edited);
            var target = Path.Combine(context.Settings.EditedSaves, newName + ".dsv");
            var result = new SaveEditor(context.SaveReader, data, () => GameCode.For(context.Settings.Install)).Apply(source, target, [.. edits.Select(WithBlueprintText)]);
            return new { gameBuild = data.GameVersion, from = Path.GetFileNameWithoutExtension(source), result };
        });
    }

    /// <summary>A blueprint named by its path is read here, where the blueprint folders are known.</summary>
    private SaveEdit WithBlueprintText(SaveEdit edit)
    {
        return edit.Blueprint is null || edit.Blueprint.TrimStart().StartsWith(BlueprintCodec.Prefix, StringComparison.Ordinal)
            ? edit
            : edit with { Blueprint = File.ReadAllText(context.FindCopy(edit.Blueprint, null).FullPath) };
    }
}
