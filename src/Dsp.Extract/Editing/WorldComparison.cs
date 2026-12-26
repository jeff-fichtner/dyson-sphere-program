namespace Dsp.Extract;

/// <summary>
/// Two saves the game's code wrote from one, without edits and with them. Everything the edits have
/// no part in has to be the same in both, byte for byte: the parts <see cref="SaveMap"/> knows, and
/// what lies between them.
/// </summary>
internal sealed class WorldComparison(SaveCopy before, SaveCopy after)
{
    /// <summary>A stretch of a save: a part, or what lies between two, which belongs to the planets on both sides up to where a planet's factory ends.</summary>
    private sealed record Stretch(string Name, SavePartLocation? Part, int[] Planets, long Start, long End);

    /// <summary>Returns the parts that differ and how many bytes are the same, or refuses when something else differs.</summary>
    public (IReadOnlyList<SavePartLocation> Changed, long Compared) Compare(IReadOnlyList<GameEdit> edits)
    {
        var built = edits
            .Where(e => e is not MovePlayer)
            .Select(e => e.Planet)
            .ToHashSet();
        var moved = edits.Any(e => e is MovePlayer);
        var shipsTurn = built.Any(p => !Interstellar(before, p).SetEquals(Interstellar(after, p)));
        var old = Stretches(before);
        // A planet without a factory gets one with its first building, after the others.
        var isNew = built.Where(p => before.Map.Parts.All(l => l.Planet != p)).ToHashSet();
        var now = Stretches(after);
        var end = now[^1];
        now.RemoveAll(s => s != end && s.Planets.Any(isNew.Contains));
        if (!old.Select(s => (s.Part?.Kind, s.Part?.Planet)).SequenceEqual(now.Select(s => (s.Part?.Kind, s.Part?.Planet))))
        {
            throw new InvalidOperationException("The edits changed which parts the save has, so it wasn't written");
        }
        var changed = new List<SavePartLocation>();
        var compared = 0L;
        for (var i = 0; i < old.Count; i++)
        {
            if (before.SameBytes(old[i].Start, old[i].End, after, now[i].Start, now[i].End))
            {
                compared += old[i].End - old[i].Start;
                continue;
            }
            if (!MayDiffer(old[i], built, moved, shipsTurn, i == old.Count - 1))
            {
                throw new InvalidOperationException($"The edits changed {old[i].Name}, which they have no part in, so the save wasn't written");
            }
            if (now[i].Part is not null)
            {
                changed.Add(now[i].Part!);
            }
        }
        changed.AddRange(after.Map.Parts.Where(p => isNew.Contains(p.Planet)));
        return (changed, compared);
    }

    /// <summary>
    /// Building reaches its planet, what the player carries, the sites the mecha's drones know, the records of what was built, and what
    /// the galaxy keeps of every factory: stations' traffic, targets and what lies on the ground.
    /// Ships of every planet turn back when an interstellar station they serve is gone.
    /// </summary>
    private static bool MayDiffer(Stretch stretch, HashSet<int> built, bool moved, bool shipsTurn, bool isLast)
    {
        if (stretch.Part?.Kind == SavePartKind.PlayerPlace)
        {
            return moved;
        }
        if (built.Count == 0)
        {
            return false;
        }
        return stretch.Part?.Kind switch
        {
            null => isLast || stretch.Planets.Any(p => p == 0 || built.Contains(p)),
            SavePartKind.Stations when shipsTurn => true,
            _ => stretch.Part.Planet == 0 || built.Contains(stretch.Part.Planet),
        };
    }

    /// <summary>The galaxy's numbers of the interstellar stations on a planet.</summary>
    private static HashSet<int> Interstellar(SaveCopy save, int planet)
    {
        return save.Map.Parts.Any(p => p.Kind == SavePartKind.Stations && p.Planet == planet)
            ? [.. save.Part<StationsPart>(SavePartKind.Stations, planet).Stations.OfType<StationRecord>().Where(s => s.Interstellar).Select(s => s.GalaxyId)]
            : [];
    }

    /// <summary>The save from its start to its end, without the size its head records, which goes with the rest.</summary>
    private static List<Stretch> Stretches(SaveCopy save)
    {
        var stretches = new List<Stretch>();
        var parts = save.Map.Parts.OrderBy(p => p.Start).ToList();
        var at = Core.Saves.SaveHeaderReader.SizeOffset + (long)sizeof(long);
        for (var i = 0; i <= parts.Count; i++)
        {
            var end = i < parts.Count ? parts[i].Start : save.Length;
            int[] planets = [.. new[] { i > 0 ? parts[i - 1].Planet : 0, i < parts.Count ? parts[i].Planet : 0 }.Distinct()];
            var name = i == 0 ? "the save's head" : i < parts.Count ? $"what lies between {parts[i - 1].Name} and {parts[i].Name}" : $"what follows {parts[i - 1].Name}";
            foreach (var planetEnd in save.Map.PlanetEnds.Where(e => i > 0 && e >= at && e <= end))
            {
                stretches.Add(new Stretch($"the end of planet {parts[i - 1].Planet}'s factory", null, [parts[i - 1].Planet], at, planetEnd));
                (at, planets) = (planetEnd, [i < parts.Count ? parts[i].Planet : 0]);
            }
            stretches.Add(new Stretch(name, null, i == 0 ? [] : planets, at, end));
            if (i < parts.Count)
            {
                stretches.Add(new Stretch(parts[i].Name, parts[i], [parts[i].Planet], parts[i].Start, parts[i].End));
                at = parts[i].End;
            }
        }
        return stretches;
    }
}
