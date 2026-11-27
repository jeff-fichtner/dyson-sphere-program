using System.ComponentModel;
using Dsp.Core.Analysis;
using Dsp.Core.Blueprints;
using ModelContextProtocol.Server;

namespace Dsp.Mcp.Tools;

[McpServerToolType]
public sealed class BlueprintTools(GameContext context)
{
    [McpServerTool(Name = "list_blueprints", ReadOnly = true, Idempotent = true)]
    [Description("Lists every blueprint in the game's blueprint folder and the repo's library, wip and imported folders: " +
        "its path, name, where each copy is, whether the copies match (InStep, Differs, GameOnly, RepoOnly, Unreadable), " +
        "other paths holding the same content, and what it mainly makes per minute at full speed.")]
    public string ListBlueprints(
        [Description("Only blueprints whose path or name contains this text (any case).")] string? search = null,
        [Description("Only blueprints with this status: InStep, Differs, GameOnly, RepoOnly or Unreadable.")] string? status = null)
    {
        return GameContext.Answer(() =>
        {
            CopyStatus? wanted = null;
            if (status is not null)
            {
                wanted = Enum.TryParse<CopyStatus>(status, ignoreCase: true, out var parsed)
                    ? parsed
                    : throw new ArgumentException($"\"{status}\" is not a status; use InStep, Differs, GameOnly, RepoOnly or Unreadable");
            }
            var entries = BlueprintLocations.Scan(context.Settings.GameBlueprints, context.Settings.RepoBlueprints)
                .Where(e => wanted is null || e.Status == wanted)
                .Where(e => search is null
                    || e.RelativePath.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || e.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var data = context.Data;
            return new
            {
                gameBuild = data.GameVersion,
                count = entries.Count,
                blueprints = entries.Select(e =>
                {
                    BlueprintReport? report = null;
                    if (e.Status != CopyStatus.Unreadable)
                    {
                        report = BlueprintAnalysis.Analyze(BlueprintCodec.Parse(File.ReadAllText(e.Copies[0].FullPath)), data);
                    }
                    return new
                    {
                        path = e.RelativePath,
                        name = e.Name,
                        status = e.Status.ToString(),
                        where = e.Copies.Select(c => c.Root.ToString().ToLowerInvariant()),
                        sameContentAt = e.SameContentAt.Count > 0 ? e.SameContentAt : null,
                        makes = report?.Scores.MainOutput,
                        perMinute = report?.Scores.MainOutputPerMinute,
                        buildings = report?.Buildings.Sum(b => b.Count),
                        problem = e.Problem,
                    };
                }),
            };
        });
    }

    [McpServerTool(Name = "sync_blueprints", Destructive = false)]
    [Description("Keeps the repo's blueprints in step with the game's blueprint folder without overwriting or deleting " +
        "anything. Without apply it only reports: blueprints only in the game (to be copied into the repo: the AI folder " +
        "into wip/AI, the rest into library at the same path), paths whose copies differ (left for you to settle), and " +
        "blueprints only in the repo (never written into the game's folder). With apply it makes the copies.")]
    public string SyncBlueprints(
        [Description("Make the copies; without it nothing is written.")] bool apply = false)
    {
        return GameContext.Answer(() =>
        {
            var plan = BlueprintSync.Plan(context.Settings.GameBlueprints, context.Settings.RepoBlueprints);
            var written = apply ? BlueprintSync.Apply(plan) : null;
            return new
            {
                applied = apply,
                toCopy = plan.Copies.Select(c => new { path = c.RelativePath, to = c.To }),
                written,
                differ = plan.Conflicts,
                repoOnly = plan.RepoOnly,
                unreadable = plan.Unreadable,
                inStep = plan.InStep,
            };
        });
    }

    [McpServerTool(Name = "inspect_blueprint", ReadOnly = true, Idempotent = true)]
    [Description("Everything about one blueprint: its buildings, the recipes they run, what it makes, uses and passes " +
        "around inside per minute at full speed, power, build cost, size, scores, and notes (belts too slow, recipes on the " +
        "wrong machine, content the game's data doesn't know).")]
    public string InspectBlueprint(
        [Description("The blueprint's path as list_blueprints shows it, for example \"Smelt/Mk3/Iron 360.txt\".")] string path,
        [Description("Which copy to read when there are several: game, library, wip or imported. Defaults to the game's copy, else the first.")] string? where = null)
    {
        return GameContext.Answer(() =>
        {
            var copy = context.FindCopy(path, where);
            var report = BlueprintAnalysis.Analyze(BlueprintCodec.Parse(File.ReadAllText(copy.FullPath)), context.Data);
            return new
            {
                gameBuild = context.Data.GameVersion,
                path = path.Replace('\\', '/'),
                readFrom = copy.Root.ToString().ToLowerInvariant(),
                file = copy.FullPath,
                report,
            };
        });
    }
}
