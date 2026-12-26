using System.Text.Json;
using Dsp.Core.Game;

namespace Dsp.Extract;

/// <summary>
/// Makes a changed copy of a save. The save is only read; the copy is written beside its final name,
/// read back in full, compared with the save outside what changed, and checked for what the game
/// counts twice, and only then given its name. Edits that reach into parts of the save only the game
/// keeps in step are made by the game's own code, which <paramref name="gameCode"/> gets ready.
/// </summary>
public sealed partial class SaveEditor(SaveProgressReader reader, GameData data, Func<IGameCode> gameCode)
{
    /// <summary>
    /// Applies the edits in order and writes the result to <paramref name="target"/>, which must not
    /// exist. An edit that can't be made refuses the whole call and leaves no file.
    /// </summary>
    public EditedSave Apply(string source, string target, IReadOnlyList<SaveEdit> edits)
    {
        if (edits.Count == 0)
        {
            throw new ArgumentException("There is no edit to make");
        }
        if (File.Exists(target))
        {
            throw new IOException($"{target} already exists; an edited save never replaces a file");
        }
        var writing = target + ".writing";
        RefuseTaken(writing);
        var stages = Split(edits);
        var files = stages.Select((_, i) => i == stages.Count - 1 ? writing : $"{writing}-{i + 1}").ToList();
        files.ForEach(RefuseTaken);
        try
        {
            var made = new List<Stage>();
            for (var i = 0; i < stages.Count; i++)
            {
                var from = i == 0 ? source : files[i - 1];
                if (!IsMadeByTheGame(stages[i][0]))
                {
                    made.Add(MakeInPlace(from, files[i], stages[i]));
                    continue;
                }
                made.Add(MakeByTheGame(from, files[i], stages[i]));
                for (var later = i + 1; later < stages.Count; later++)
                {
                    stages[later] = Renumbered(stages[later], from, files[i]);
                }
            }
            var changes = made.SelectMany(m => m.Changes).ToList();
            if (changes.Count == 0)
            {
                throw new InvalidOperationException("The save already is as the edits ask, so there is nothing to write");
            }
            File.Move(writing, target);
            return new EditedSave(
                target,
                new FileInfo(target).Length,
                changes,
                [.. made.SelectMany(m => m.PartsChanged).Distinct()],
                made.Min(m => m.Compared),
                [.. made.SelectMany(m => m.Checks).Distinct()]);
        }
        finally
        {
            files.ForEach(File.Delete);
        }
    }

    /// <summary>What a run of edits did: the values and parts it changed, how many bytes it left alone, and what was checked.</summary>
    private sealed record Stage(IReadOnlyList<SaveChange> Changes, IReadOnlyList<string> PartsChanged, long Compared, IReadOnlyList<string> Checks);

    /// <summary>The edits in their order, in runs that are made the same way.</summary>
    private static List<List<SaveEdit>> Split(IReadOnlyList<SaveEdit> edits)
    {
        var runs = new List<List<SaveEdit>>();
        foreach (var edit in edits)
        {
            if (runs.Count == 0 || IsMadeByTheGame(runs[^1][0]) != IsMadeByTheGame(edit))
            {
                runs.Add([]);
            }
            runs[^1].Add(edit);
        }
        return runs;
    }

    /// <summary>Changes the parts the edits are about and carries every other byte over.</summary>
    private Stage MakeInPlace(string source, string target, List<SaveEdit> edits)
    {
        var copy = SaveCopy.Open(reader, source);
        var changes = Change(copy, edits);
        var changed = copy.Write(target);
        var written = SaveCopy.Open(reader, target);
        var compared = copy.CompareRest(target, changed);
        var checks = Check(SaveCopy.Open(reader, source), written, changed.Select(c => c.Location));
        return new Stage(changed.Count == 0 ? [] : changes, [.. changed.Select(c => c.Location.Name)], compared, checks);
    }

    private static void RefuseTaken(string path)
    {
        if (File.Exists(path))
        {
            throw new IOException($"{path} exists: another edit is writing it, or one was cut off. Remove it if nothing is running");
        }
    }

    /// <summary>Makes the edits, in order, in the opened save's parts alone; nothing is written.</summary>
    internal List<SaveChange> Change(SaveCopy copy, IEnumerable<SaveEdit> edits)
    {
        var changes = new List<SaveChange>();
        foreach (var edit in edits)
        {
            Change(copy, edit, changes);
        }
        return changes;
    }

    private void Change(SaveCopy copy, SaveEdit edit, List<SaveChange> changes)
    {
        RefuseUnused(edit);
        switch (edit.Kind)
        {
            case SaveEditKind.Items:
                SetItems(copy, edit, changes);
                break;
            case SaveEditKind.Research:
                DoResearch(copy, edit, changes);
                break;
            case SaveEditKind.Queue:
                SetQueue(copy, edit, changes);
                break;
            case SaveEditKind.Veins:
                SetVeins(copy, edit, changes);
                break;
            case SaveEditKind.Building:
                SetBuilding(copy, edit, changes);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(edit), edit.Kind, "Not a kind of edit");
        }
    }

    /// <summary>Refuses an edit that sets something its kind doesn't use, which would otherwise go unmade without a word.</summary>
    private static void RefuseUnused(SaveEdit edit)
    {
        string[] used = edit.Kind switch
        {
            SaveEditKind.Items when edit.BuildingId is not null => [nameof(edit.Planet), nameof(edit.BuildingId), nameof(edit.Item), nameof(edit.Amount)],
            SaveEditKind.Items => [nameof(edit.Holder), nameof(edit.Item), nameof(edit.Amount)],
            SaveEditKind.Research => [nameof(edit.Research), nameof(edit.Level)],
            SaveEditKind.Queue => [nameof(edit.Queue)],
            SaveEditKind.Veins => [nameof(edit.Planet), nameof(edit.VeinGroup), nameof(edit.Amount)],
            SaveEditKind.Building =>
            [
                nameof(edit.Planet), nameof(edit.BuildingId), nameof(edit.Recipe), nameof(edit.Researching), nameof(edit.SpeedUp), nameof(edit.Filter), nameof(edit.BlockedSlots),
                .. edit.Slot is null ? Array.Empty<string>() : [nameof(edit.Slot), nameof(edit.Item), nameof(edit.Limit), nameof(edit.Local), nameof(edit.Remote)],
            ],
            SaveEditKind.Move => [nameof(edit.Planet), nameof(edit.Latitude), nameof(edit.Longitude)],
            SaveEditKind.Remove => [nameof(edit.Planet), nameof(edit.BuildingIds), nameof(edit.Discard)],
            SaveEditKind.Add =>
            [
                nameof(edit.Planet), nameof(edit.Latitude), nameof(edit.Longitude), nameof(edit.Within), nameof(edit.Planned),
                .. edit.Blueprint is null ? new[] { nameof(edit.Item), nameof(edit.Recipe), nameof(edit.Yaw) } : [nameof(edit.Blueprint), nameof(edit.Turns)],
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(edit), edit.Kind, "Not a kind of edit"),
        };
        var unused = typeof(SaveEdit).GetProperties()
            .Where(p => p.Name != nameof(edit.Kind) && p.GetValue(edit) is not null && !used.Contains(p.Name))
            .Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name))
            .ToList();
        if (unused.Count > 0)
        {
            throw new ArgumentException($"This {edit.Kind} edit has no use for {string.Join(", ", unused)}{(edit.Kind == SaveEditKind.Building ? "; a station's settings need its slot" : "")}");
        }
    }

    /// <summary>
    /// Runs every check on the parts that changed, in the save and in its copy, and refuses the copy
    /// for a disagreement the save doesn't have itself. Returns what was checked.
    /// </summary>
    private IReadOnlyList<string> Check(SaveCopy before, SaveCopy after, IEnumerable<SavePartLocation> changed)
    {
        var planets = changed
            .Select(c => c.Planet)
            .Where(p => p != 0)
            .Distinct()
            .ToList();
        var checks = new SaveChecks(data);
        var had = planets.Where(p => before.Map.Parts.Any(l => l.Planet == p));
        var known = checks.Disagreements(before, had).ToHashSet(StringComparer.Ordinal);
        var made = checks.Disagreements(after, planets).Where(d => !known.Contains(d)).ToList();
        if (made.Count > 0)
        {
            throw new InvalidOperationException($"The edits would leave the save disagreeing with itself, so it wasn't written: {string.Join("; ", made.Take(5))}{(made.Count > 5 ? $" and {made.Count - 5} more" : "")}");
        }
        return SaveChecks.Names(planets.Count > 0);
    }

    private static T Need<T>(T? value, string field, SaveEditKind kind) where T : struct
    {
        return value ?? throw new ArgumentException($"The {kind} edit needs {field}");
    }

    private static T Need<T>(T? value, string field, SaveEditKind kind) where T : class
    {
        return value ?? throw new ArgumentException($"The {kind} edit needs {field}");
    }

    /// <summary>The item a setting names, or null for "none".</summary>
    private Item? ItemOrNone(string name)
    {
        return IsNone(name) ? null : data.FindItem(name);
    }

    private static bool IsNone(string name)
    {
        return string.Equals(name.Trim(), "none", StringComparison.OrdinalIgnoreCase);
    }

    private string ItemOrNoneName(int id)
    {
        return id == 0 ? "none" : data.ItemName(id);
    }

    private string RecipeOrNoneName(int id)
    {
        return id == 0 ? "none" : data.RecipeName(id);
    }

    private static Entity FindBuilding(SaveCopy copy, int planet, int id)
    {
        return copy.Part<EntitiesPart>(SavePartKind.Entities, planet).EntityAt(id)
            ?? throw new KeyNotFoundException($"No building on planet {planet} has id {id}; inspect_save lists them");
    }

    private string Name(int planet, Entity building)
    {
        return $"{data.ItemName(building.Item)} {building.Id} on planet {planet}";
    }
}
