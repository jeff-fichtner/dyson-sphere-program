namespace Dsp.Core.Blueprints;

/// <summary>Where a blueprint file lives: the game's folder or one of the repo's.</summary>
public enum BlueprintRoot
{
    Game,
    Library,
    Wip,
    Imported,
}

public enum CopyStatus
{
    /// <summary>In the game's folder and the repo, the same everywhere.</summary>
    InStep,

    /// <summary>The same path holds different content in different places.</summary>
    Differs,

    GameOnly,
    RepoOnly,

    /// <summary>The file could not be read as a blueprint.</summary>
    Unreadable,
}

public sealed record BlueprintCopy(BlueprintRoot Root, string FullPath, string Signature);

/// <summary>
/// One blueprint path (relative to its folder, with forward slashes), every copy of it, and
/// other paths holding the same content.
/// </summary>
public sealed record BlueprintEntry
{
    public required string RelativePath { get; init; }
    public required string Name { get; init; }
    public required CopyStatus Status { get; init; }
    public required List<BlueprintCopy> Copies { get; init; }

    /// <summary>Other paths whose content is identical to a copy of this one.</summary>
    public required List<string> SameContentAt { get; init; }

    public string? Problem { get; init; }
}

public static class BlueprintLocations
{
    /// <summary>Every blueprint in the game's folder and the repo's library, wip and imported folders.</summary>
    public static List<BlueprintEntry> Scan(string gameFolder, string repoBlueprints)
    {
        var roots = new List<(BlueprintRoot Root, string Folder)>
        {
            (BlueprintRoot.Game, gameFolder),
            (BlueprintRoot.Library, Path.Combine(repoBlueprints, "library")),
            (BlueprintRoot.Wip, Path.Combine(repoBlueprints, "wip")),
            (BlueprintRoot.Imported, Path.Combine(repoBlueprints, "imported")),
        };

        var files = new List<(string RelativePath, BlueprintCopy Copy, string? Name, string? Problem)>();
        foreach (var (root, folder) in roots.Where(r => Directory.Exists(r.Folder)))
        {
            foreach (var path in Directory.EnumerateFiles(folder, "*.txt", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(folder, path).Replace('\\', '/');
                string? name = null;
                string? problem = null;
                var signature = "";
                try
                {
                    var text = File.ReadAllText(path);
                    signature = BlueprintCodec.Signature(text);
                    name = BlueprintCodec.ParseHeader(text).ShortDescription;
                }
                catch (Exception ex) when (ex is BlueprintFormatException or FormatException or IOException)
                {
                    problem = ex.Message;
                }
                files.Add((relative, new BlueprintCopy(root, path, signature), name, problem));
            }
        }

        var pathsBySignature = files
            .Where(f => f.Copy.Signature.Length > 0)
            .GroupBy(f => f.Copy.Signature, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(f => f.RelativePath).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), StringComparer.Ordinal);

        var entries = new List<BlueprintEntry>();
        foreach (var group in files.GroupBy(f => f.RelativePath, StringComparer.OrdinalIgnoreCase))
        {
            var copies = group.Select(f => f.Copy).OrderBy(c => c.Root).ToList();
            var problem = group.Select(f => f.Problem).FirstOrDefault(p => p is not null);
            var inGame = copies.Any(c => c.Root == BlueprintRoot.Game);
            var inRepo = copies.Any(c => c.Root != BlueprintRoot.Game);
            var status = problem is not null ? CopyStatus.Unreadable
                : copies.Select(c => c.Signature).Distinct(StringComparer.Ordinal).Count() > 1 ? CopyStatus.Differs
                : inGame && inRepo ? CopyStatus.InStep
                : inGame ? CopyStatus.GameOnly
                : CopyStatus.RepoOnly;
            var elsewhere = copies
                .SelectMany(c => pathsBySignature.GetValueOrDefault(c.Signature) ?? [])
                .Where(p => !string.Equals(p, group.Key, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.Ordinal)
                .ToList();
            entries.Add(new BlueprintEntry
            {
                RelativePath = group.First().RelativePath,
                Name = group.Select(f => f.Name).FirstOrDefault(n => n is not null) ?? Path.GetFileNameWithoutExtension(group.Key),
                Status = status,
                Copies = copies,
                SameContentAt = elsewhere,
                Problem = problem,
            });
        }
        return [.. entries.OrderBy(e => e.RelativePath, StringComparer.OrdinalIgnoreCase)];
    }
}
