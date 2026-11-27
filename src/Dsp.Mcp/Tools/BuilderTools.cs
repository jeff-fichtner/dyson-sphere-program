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
        "preview id for write_blueprint. A refused change has reasons and no preview id.")]
    public string RetargetBlueprint(
        [Description("The source blueprint's path as list_blueprints shows it.")] string path,
        [Description("The recipe the machines are to run, by name or id.")] string recipe,
        [Description("The recipe to replace, by name or id, when the machines run more than one.")] string? from = null,
        [Description("A building of the same kind to put in each machine's place, by name or id.")] string? machine = null,
        [Description("The new blueprint's name; by default the recipe's name with the source's in brackets.")] string? name = null,
        [Description("Which copy of the source to read: game, library, wip or imported.")] string? where = null)
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var copy = context.FindCopy(path, where);
            var source = BlueprintCodec.Parse(File.ReadAllText(copy.FullPath));
            var result = BlueprintRetarget.Retarget(source, data, new RetargetRequest
            {
                RecipeId = data.FindRecipe(recipe).Id,
                FromRecipeId = from is null ? null : data.FindRecipe(from).Id,
                MachineItemId = machine is null ? null : data.FindItem(machine).Id,
                Name = name,
            }, DateTime.Now);
            string? previewId = null;
            string? writesTo = null;
            if (result.Blueprint is not null)
            {
                previewId = context.KeepPreview(result.Blueprint);
                writesTo = Path.Combine(context.BuilderFolder, BlueprintFiles.SafeName(result.Blueprint.Header.ShortDescription) + ".txt");
            }
            return new
            {
                gameBuild = data.GameVersion,
                source = new { path = path.Replace('\\', '/'), readFrom = copy.Root.ToString().ToLowerInvariant() },
                previewId,
                writesTo,
                result.Refusals,
                result.Changes,
                result.Warnings,
                report = result.Report,
            };
        });
    }

    [McpServerTool(Name = "write_blueprint", Destructive = false, Idempotent = false)]
    [Description("Writes a previewed blueprint as a new file in the AI folder of the game's blueprint folder, where the game's " +
        "blueprint browser shows it. Never writes over a file (a taken name gets a number). The file is read back from disk " +
        "and checked, including by the installed game's own blueprint code, before it gets its name.")]
    public string WriteBlueprint(
        [Description("The preview id retarget_blueprint returned.")] string previewId)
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
