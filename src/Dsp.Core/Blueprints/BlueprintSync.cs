namespace Dsp.Core.Blueprints;

/// <summary>A blueprint the sync copies from the game's folder into the repo.</summary>
public sealed record SyncCopy(string RelativePath, string From, string To);

/// <summary>A path whose copies differ, left for a person to settle.</summary>
public sealed record SyncConflict(string RelativePath, List<SyncSide> Sides);

public sealed record SyncSide(string Where, string Name, DateTime Saved, string Signature);

public sealed record SyncPlan
{
    public required List<SyncCopy> Copies { get; init; }
    public required List<SyncConflict> Conflicts { get; init; }

    /// <summary>Paths only in the repo; the sync never writes into the game's folder outside its AI folder.</summary>
    public required List<string> RepoOnly { get; init; }

    public required List<string> Unreadable { get; init; }
    public required int InStep { get; init; }
}

/// <summary>
/// Keeps the repo's blueprints in step with the game's folder without ever overwriting or
/// deleting: blueprints only in the game are copied into the repo (the builder's AI folder into
/// wip/AI, everything else into library at the same path); differing copies and repo-only
/// blueprints are reported and left alone.
/// </summary>
public static class BlueprintSync
{
    public const string BuilderFolder = "AI";

    public static SyncPlan Plan(string gameFolder, string repoBlueprints)
    {
        var entries = BlueprintLocations.Scan(gameFolder, repoBlueprints);
        var copies = new List<SyncCopy>();
        foreach (var entry in entries.Where(e => e.Status == CopyStatus.GameOnly))
        {
            var from = entry.Copies.Single(c => c.Root == BlueprintRoot.Game).FullPath;
            copies.Add(new SyncCopy(entry.RelativePath, from, RepoPath(repoBlueprints, entry.RelativePath)));
        }
        var conflicts = entries
            .Where(e => e.Status == CopyStatus.Differs)
            .Select(e => new SyncConflict(e.RelativePath, e.Copies.Select(c =>
            {
                var header = BlueprintCodec.ParseHeader(File.ReadAllText(c.FullPath));
                return new SyncSide(c.Root.ToString().ToLowerInvariant(), header.ShortDescription, header.Time, c.Signature);
            }).ToList()))
            .ToList();
        return new SyncPlan
        {
            Copies = copies,
            Conflicts = conflicts,
            RepoOnly = entries.Where(e => e.Status == CopyStatus.RepoOnly).Select(e => e.RelativePath).ToList(),
            Unreadable = entries.Where(e => e.Status == CopyStatus.Unreadable).Select(e => $"{e.RelativePath}: {e.Problem}").ToList(),
            InStep = entries.Count(e => e.Status == CopyStatus.InStep),
        };
    }

    /// <summary>Copies the plan's files, never over an existing one; returns the paths written.</summary>
    public static List<string> Apply(SyncPlan plan)
    {
        var written = new List<string>();
        foreach (var copy in plan.Copies)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(copy.To)!);
            File.Copy(copy.From, copy.To, overwrite: false);
            written.Add(copy.To);
        }
        return written;
    }

    /// <summary>Where a game blueprint goes in the repo: wip for the builder's AI folder, library for the rest.</summary>
    public static string RepoPath(string repoBlueprints, string relativePath)
    {
        var parts = relativePath.Split('/');
        var root = parts[0].Equals(BuilderFolder, StringComparison.OrdinalIgnoreCase) ? "wip" : "library";
        return Path.Combine([repoBlueprints, root, .. parts]);
    }
}
