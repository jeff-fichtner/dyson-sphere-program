using Dsp.Core.Analysis;
using Dsp.Core.Blueprints;
using Dsp.Core.Game;

namespace Dsp.Core.Builder;

public sealed record StretchResult
{
    public Blueprint? Blueprint { get; init; }
    public BlueprintReport? Report { get; init; }
    public required List<string> Changes { get; init; }
    public required List<string> Warnings { get; init; }
    public required List<string> Refusals { get; init; }
}

/// <summary>
/// Makes a row blueprint longer or shorter: machines along X in one or more rows, evenly spaced or
/// in equal groups, become a given number per row. Belt rows are rebuilt to the new length, each
/// added machine gets the sorters of the machine it copies (same slots, same offsets, shifted), and
/// power poles repeat with the original rows' length as their period. A blueprint that isn't such
/// a row is refused with the reason.
/// </summary>
public static class BlueprintStretch
{
    private const float Tolerance = 0.02f;

    public static StretchResult Stretch(Blueprint source, GameData data, int machinesPerRow, string? name, DateTime now)
    {
        if (machinesPerRow < 1)
        {
            return Refused("A row needs at least one machine");
        }
        if (source.Areas.Count != 1)
        {
            return Refused($"It has {source.Areas.Count} areas; only single-area blueprints are stretched");
        }
        if (source.Reform.Rects.Count > 0)
        {
            return Refused("It lays foundations, which are not stretched yet");
        }

        var bp = BlueprintCodec.Parse(BlueprintCodec.Write(source));
        var all = bp.Buildings;
        var byIndex = all.ToDictionary(b => b.Index);
        var info = all.ToDictionary(b => b, b => BlueprintAnalysis.FindBuilding(data, b.ModelIndex, b.ItemId));

        var machines = all.Where(b => info[b] is { } x && (x.Assembler is not null || x.Lab is not null)).ToHashSet();
        var belts = all.Where(b => info[b]?.Belt is not null).ToHashSet();
        var sorters = all.Where(b => BlueprintBuilding.HasTwoEnds(b.ItemId)).ToHashSet();
        var poles = all.Where(b => info[b]?.Power is { Node: true } && !machines.Contains(b) && !belts.Contains(b) && !sorters.Contains(b)).ToHashSet();
        var others = all.Where(b => !machines.Contains(b) && !belts.Contains(b) && !sorters.Contains(b) && !poles.Contains(b)).ToList();
        if (machines.Count == 0)
        {
            return Refused("It has no machines");
        }
        if (others.Count > 0)
        {
            return Refused($"It holds {string.Join(", ", others.Select(o => data.ItemName(o.ItemId)).Distinct())}, which stretching doesn't place yet");
        }

        // Machines in rows sharing the same columns: groups of machines a fixed step apart, the
        // groups a fixed distance apart (one group when the whole row is evenly spaced).
        var rows = machines.GroupBy(m => MathF.Round(m.Y, 2)).OrderBy(g => g.Key).Select(g => g.OrderBy(m => m.X).ToList()).ToList();
        var columns = rows[0].Select(m => m.X).ToList();
        if (columns.Count < 2)
        {
            return Refused("Its rows have one machine each, so the spacing between machines is not known");
        }
        var n0 = columns.Count;
        var step = columns[1] - columns[0];
        var groupSize = 1;
        while (groupSize < n0 && MathF.Abs(columns[groupSize] - columns[groupSize - 1] - step) <= Tolerance)
        {
            groupSize++;
        }
        var groupPeriod = groupSize < n0 ? columns[groupSize] - columns[0] : n0 * step;
        if (new[] { step, groupPeriod }.Any(d => MathF.Abs(d - MathF.Round(d)) > Tolerance))
        {
            return Refused("Its machines are not a whole number of cells apart; only whole-cell spacing is stretched");
        }
        if (n0 % groupSize != 0)
        {
            return Refused($"Its machines come in groups of {groupSize} with the last group short; only whole groups are stretched");
        }
        float ColumnX(int k)
        {
            return columns[0] + (k / groupSize * groupPeriod) + (k % groupSize * step);
        }
        if (columns.Select((x, k) => MathF.Abs(x - ColumnX(k))).Any(d => d > Tolerance))
        {
            return Refused("Its machines are not evenly spaced along the row, in one run or in equal groups");
        }
        if (rows.Any(r => r.Count != n0 || r.Zip(columns).Any(p => MathF.Abs(p.First.X - p.Second) > Tolerance)))
        {
            return Refused("Its rows don't have their machines in the same columns");
        }
        // An added machine copies the last machine of an evenly spaced row, or the one in the same
        // place in the last group of a grouped row.
        int TemplateOf(int k)
        {
            return k < n0 ? k : groupSize == n0 ? n0 - 1 : n0 - groupSize + (k % groupSize);
        }
        var extension = (int)MathF.Round(ColumnX(machinesPerRow - 1) - ColumnX(n0 - 1));

        // Belt rows: straight runs along X, one cell per belt, linked in order, ending open.
        var beltRows = new List<BeltRow>();
        foreach (var group in belts.GroupBy(b => (Y: MathF.Round(b.Y, 2), Z: MathF.Round(b.Z, 2))))
        {
            var direction = Direction(group.First().Yaw);
            if (direction == 0 || group.Any(b => Direction(b.Yaw) != direction))
            {
                return Refused($"The belt at row {group.Key.Y} turns or runs across the row; only straight belt rows are stretched");
            }
            var ordered = (direction > 0 ? group.OrderBy(b => b.X) : group.OrderByDescending(b => b.X)).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                if (MathF.Abs(MathF.Abs(ordered[i].X - ordered[i - 1].X) - 1) > Tolerance || ordered[i - 1].OutputObjIndex != ordered[i].Index)
                {
                    return Refused($"The belt at row {group.Key.Y} has a gap or a branch; only unbroken belt rows are stretched");
                }
            }
            if (ordered[^1].OutputObjIndex >= 0)
            {
                return Refused($"The belt at row {group.Key.Y} runs into another building; only belts that end open are stretched");
            }
            if (ordered.Count + extension < 1)
            {
                return Refused($"The belt at row {group.Key.Y} would have no length left");
            }
            beltRows.Add(new BeltRow(direction, ordered));
        }

        // Each sorter serves one machine, from or to a belt (or with its other end open).
        var sortersByMachine = new Dictionary<BlueprintBuilding, List<BlueprintBuilding>>();
        foreach (var sorter in sorters)
        {
            var input = byIndex.GetValueOrDefault(sorter.InputObjIndex);
            var output = byIndex.GetValueOrDefault(sorter.OutputObjIndex);
            var machine = input is not null && machines.Contains(input) ? input
                : output is not null && machines.Contains(output) ? output
                : null;
            var other = machine == input ? output : input;
            if (machine is null || (other is not null && !belts.Contains(other)))
            {
                return Refused("A sorter there doesn't run between a machine and a belt; only those are stretched");
            }
            sortersByMachine.TryAdd(machine, []);
            sortersByMachine[machine].Add(sorter);
        }

        var result = new List<BlueprintBuilding>();

        var newBelts = new Dictionary<(float X, float Y, float Z), BlueprintBuilding>();
        var chains = new List<List<BlueprintBuilding>>();
        foreach (var row in beltRows)
        {
            var count = row.Belts.Count + extension;
            var start = row.Direction > 0 ? row.Belts[0].X : row.Belts[0].X + extension;
            var chain = new List<BlueprintBuilding>();
            for (var i = 0; i < count; i++)
            {
                var belt = Copy(i == count - 1 ? row.Belts[^1] : row.Belts[0]);
                belt.X = belt.X2 = start + (i * row.Direction);
                belt.OutputObjIndex = -1;
                belt.InputObjIndex = -1;
                belt.Parameters = [];
                chain.Add(belt);
                newBelts[Key(belt, 0)] = belt;
            }
            // A belt's label (its item icon) stays as far from the end of the row it is nearer, so
            // labels on a line's last segments stay on its last segments.
            for (var j = 0; j < row.Belts.Count; j++)
            {
                if (row.Belts[j].Parameters is not { Length: > 0 } label || label[0] <= 0)
                {
                    continue;
                }
                var at = j < row.Belts.Count / 2.0 ? j : j + extension;
                if (at >= 0 && at < count)
                {
                    chain[at].Parameters = [.. label];
                }
            }
            chains.Add(chain);
            result.AddRange(chain);
        }

        var links = new List<(BlueprintBuilding Sorter, bool FeedsMachine, BlueprintBuilding Machine, BlueprintBuilding? Belt)>();
        var sorterCount = 0;
        foreach (var row in rows)
        {
            for (var k = 0; k < machinesPerRow; k++)
            {
                var template = row[TemplateOf(k)];
                var dx = ColumnX(k) - ColumnX(TemplateOf(k));
                var machine = Shifted(template, dx);
                result.Add(machine);
                foreach (var sorter in sortersByMachine.GetValueOrDefault(template) ?? [])
                {
                    var feedsMachine = byIndex.GetValueOrDefault(sorter.OutputObjIndex) == template;
                    var beltIndex = feedsMachine ? sorter.InputObjIndex : sorter.OutputObjIndex;
                    BlueprintBuilding? belt = null;
                    if (beltIndex >= 0 && !newBelts.TryGetValue(Key(byIndex[beltIndex], dx), out belt))
                    {
                        return Refused("A sorter's belt doesn't reach the added machines");
                    }
                    var copy = Shifted(sorter, dx);
                    result.Add(copy);
                    links.Add((copy, feedsMachine, machine, belt));
                    sorterCount++;
                }
            }
        }

        // Poles repeat once per copy of the original rows' length the new rows need. A copy that
        // would stand further past the new last machine than the original poles stood past theirs
        // is left out.
        var originalGroups = n0 / groupSize;
        var originalLength = originalGroups * groupPeriod;
        var newGroups = (machinesPerRow + groupSize - 1) / groupSize;
        var copiesNeeded = (newGroups + originalGroups - 1) / originalGroups;
        var trailing = poles.Count == 0 ? 0 : MathF.Max(0, poles.Max(p => p.X) - ColumnX(n0 - 1));
        var lastX = ColumnX(machinesPerRow - 1) + trailing + Tolerance;
        var poleCount = 0;
        foreach (var pole in poles)
        {
            for (var repeat = 0; repeat < copiesNeeded; repeat++)
            {
                var dx = repeat * originalLength;
                if (pole.X + dx > lastX)
                {
                    continue;
                }
                result.Add(Shifted(pole, dx));
                poleCount++;
            }
        }

        for (var i = 0; i < result.Count; i++)
        {
            result[i].Index = i;
        }
        foreach (var chain in chains)
        {
            for (var i = 0; i < chain.Count - 1; i++)
            {
                chain[i].OutputObjIndex = chain[i + 1].Index;
            }
        }
        foreach (var (sorter, feedsMachine, machine, belt) in links)
        {
            sorter.OutputObjIndex = feedsMachine ? machine.Index : belt?.Index ?? -1;
            sorter.InputObjIndex = feedsMachine ? belt?.Index ?? -1 : machine.Index;
        }

        bp.Buildings = result;
        bp.Areas[0].Width = Math.Max(1, bp.Areas[0].Width + extension);
        bp.DragBoxSizeX = Math.Max(1, bp.DragBoxSizeX + extension);
        bp.CursorOffsetX = bp.DragBoxSizeX / 2;
        bp.Header.ShortDescription = name ?? $"{source.Header.ShortDescription} ({machinesPerRow} per row)";
        bp.Header.Description = $"\"{source.Header.ShortDescription}\" stretched to {machinesPerRow} machines per row.";
        bp.Header.Time = now;
        bp.Header.GameVersion = data.GameVersion;

        var warnings = new List<string>();
        if (poles.Count == 0)
        {
            warnings.Add("It has no power poles, so the stretched blueprint has none either");
        }
        return new StretchResult
        {
            Blueprint = bp,
            Report = BlueprintAnalysis.Analyze(bp, data),
            Changes =
            [
                $"{rows.Count} row(s) of {n0} → {machinesPerRow} machines, {step:0} cells apart" + (groupSize < n0 ? $" in groups of {groupSize}, {groupPeriod:0} cells from group to group" : ""),
                $"{beltRows.Count} belt row(s) rebuilt to the new length; {sorterCount} sorters on the machines; {poleCount} power poles",
            ],
            Warnings = warnings,
            Refusals = [],
        };

        static StretchResult Refused(string reason)
        {
            return new StretchResult { Changes = [], Warnings = [], Refusals = [reason] };
        }
    }

    private sealed record BeltRow(int Direction, List<BlueprintBuilding> Belts);

    /// <summary>+1 for a belt running toward +X (yaw 90), -1 toward -X (yaw 270), 0 for anything else.</summary>
    private static int Direction(float yaw)
    {
        var y = ((yaw % 360) + 360) % 360;
        return MathF.Abs(y - 90) < 1 ? 1 : MathF.Abs(y - 270) < 1 ? -1 : 0;
    }

    private static (float X, float Y, float Z) Key(BlueprintBuilding b, float dx)
    {
        return (MathF.Round(b.X + dx, 2), MathF.Round(b.Y, 2), MathF.Round(b.Z, 2));
    }

    private static BlueprintBuilding Shifted(BlueprintBuilding b, float dx)
    {
        var copy = Copy(b);
        copy.X += dx;
        copy.X2 += dx;
        return copy;
    }

    private static BlueprintBuilding Copy(BlueprintBuilding b)
    {
        return new BlueprintBuilding
        {
            RecordVersion = b.RecordVersion,
            Index = b.Index,
            AreaIndex = b.AreaIndex,
            X = b.X,
            Y = b.Y,
            Z = b.Z,
            X2 = b.X2,
            Y2 = b.Y2,
            Z2 = b.Z2,
            Yaw = b.Yaw,
            Yaw2 = b.Yaw2,
            Tilt = b.Tilt,
            Tilt2 = b.Tilt2,
            Pitch = b.Pitch,
            Pitch2 = b.Pitch2,
            ItemId = b.ItemId,
            ModelIndex = b.ModelIndex,
            OutputObjIndex = b.OutputObjIndex,
            InputObjIndex = b.InputObjIndex,
            OutputToSlot = b.OutputToSlot,
            InputFromSlot = b.InputFromSlot,
            OutputFromSlot = b.OutputFromSlot,
            InputToSlot = b.InputToSlot,
            OutputOffset = b.OutputOffset,
            InputOffset = b.InputOffset,
            RecipeId = b.RecipeId,
            FilterId = b.FilterId,
            Parameters = [.. b.Parameters],
            Content = b.Content,
        };
    }
}
