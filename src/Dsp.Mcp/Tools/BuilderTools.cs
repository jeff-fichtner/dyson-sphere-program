using System.ComponentModel;
using Dsp.Core.Blueprints;
using Dsp.Core.Builder;
using Dsp.Extract;
using ModelContextProtocol.Server;

namespace Dsp.Mcp.Tools;

[McpServerToolType]
public sealed class BuilderTools(GameContext context)
{
    [McpServerTool(Name = "retarget_blueprint", ReadOnly = true)]
    [Description("Previews a new blueprint made from an existing one with its machines set to another recipe: the recipe on " +
        "each machine, sorter filters moved from the old recipe's items to the new one's, icons, name and description, and " +
        "optionally a machine of another tier in each place (Mk.II to Mk.III assemblers, for example). Writes nothing: it " +
        "returns what changed, warnings for what may need doing by hand, what the new blueprint makes per minute, and a " +
        "preview id for write_blueprint. A refused change has reasons and no preview id. Starts from a blueprint file or " +
        "from an earlier preview.")]
    public string RetargetBlueprint(
        [Description("The recipe the machines are to run, by name or id.")] string recipe,
        [Description("The source blueprint's path as list_blueprints shows it (or give preview).")] string? path = null,
        [Description("An earlier preview's id to start from instead of a file.")] string? preview = null,
        [Description("The recipe to replace, by name or id, when the machines run more than one.")] string? from = null,
        [Description("A building of the same kind to put in each machine's place, by name or id.")] string? machine = null,
        [Description("The new blueprint's name; by default the recipe's name with the source's in brackets.")] string? name = null,
        [Description("Which copy of the source file to read: game, library, wip or imported.")] string? where = null)
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var (source, origin) = context.StartFrom(path, preview, where);
            var result = BlueprintRetarget.Retarget(source, data, new RetargetRequest
            {
                RecipeId = data.FindRecipe(recipe).Id,
                FromRecipeId = from is null ? null : data.FindRecipe(from).Id,
                MachineItemId = machine is null ? null : data.FindItem(machine).Id,
                Name = name,
            }, DateTime.Now);
            return Previewed(origin, result.Blueprint, result.Refusals, result.Changes, result.Warnings, result.Report);
        });
    }

    [McpServerTool(Name = "stretch_blueprint", ReadOnly = true)]
    [Description("Previews a row blueprint made longer or shorter: machines evenly spaced in one or more rows become the " +
        "given number per row, belt rows are rebuilt to the new length, each added machine gets the sorters of the last " +
        "original one (same slots, shifted), and power poles repeat at the original spacing. Blueprints it can't stretch " +
        "(turning or branching belts, storage, stations, splitters, foundations, uneven spacing) are refused with the reason. " +
        "Starts from a blueprint file or an earlier preview; returns a preview id for write_blueprint.")]
    public string StretchBlueprint(
        [Description("Machines per row in the new blueprint.")] int machines,
        [Description("The source blueprint's path as list_blueprints shows it (or give preview).")] string? path = null,
        [Description("An earlier preview's id to start from instead of a file.")] string? preview = null,
        [Description("The new blueprint's name; by default the source's with the count in brackets.")] string? name = null,
        [Description("Which copy of the source file to read: game, library, wip or imported.")] string? where = null)
    {
        return GameContext.Answer(() =>
        {
            var (source, origin) = context.StartFrom(path, preview, where);
            var result = BlueprintStretch.Stretch(source, context.Data, machines, name, DateTime.Now);
            return Previewed(origin, result.Blueprint, result.Refusals, result.Changes, result.Warnings, result.Report);
        });
    }

    private object Previewed(object origin, Blueprint? blueprint, List<string> refusals, List<string> changes, List<string> warnings, Core.Analysis.BlueprintReport? report)
    {
        string? previewId = null;
        string? writesTo = null;
        if (blueprint is not null)
        {
            previewId = context.KeepPreview(blueprint);
            writesTo = Path.Combine(context.BuilderFolder, BlueprintFiles.SafeName(blueprint.Header.ShortDescription) + ".txt");
        }
        return new
        {
            gameBuild = context.Data.GameVersion,
            source = origin,
            previewId,
            writesTo,
            refusals,
            changes,
            warnings,
            report,
        };
    }

    [McpServerTool(Name = "write_blueprint", Destructive = false, Idempotent = false)]
    [Description("Writes a previewed blueprint as a new file in the AI folder of the game's blueprint folder, where the game's " +
        "blueprint browser shows it. Never writes over a file (a taken name gets a number). The file is read back from disk " +
        "and checked, including by the installed game's own blueprint code, before it gets its name.")]
    public string WriteBlueprint(
        [Description("The preview id retarget_blueprint or stretch_blueprint returned.")] string previewId)
    {
        return GameContext.Answer(() =>
        {
            var blueprint = context.Preview(previewId);
            var gameCheck = GameBlueprintCheck.For(context.Settings.Install);
            var path = BlueprintFiles.WriteNew(context.BuilderFolder, blueprint, text => gameCheck.Problem(text, blueprint.Buildings.Count));
            return new
            {
                written = path,
                name = blueprint.Header.ShortDescription,
                buildings = blueprint.Buildings.Count,
                inTheGame = "Open the blueprint browser and look in the AI folder; a new file appears there without restarting.",
            };
        });
    }
}
