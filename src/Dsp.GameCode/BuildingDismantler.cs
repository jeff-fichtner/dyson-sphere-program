namespace Dsp.GameCode;

/// <summary>
/// The game's own dismantling tool, worked by code instead of the mouse: it says what else comes down
/// with a building, such as the sorters on a machine and the belt ends in its ports.
/// </summary>
internal sealed class BuildingDismantler : BuildTool_Dismantle, IDisposable
{
    /// <summary>The slots a building's next one up stands in.</summary>
    private static readonly int[] Above = [15, 13];

    public BuildingDismantler()
    {
        _Init(GameMain.data);
        SetFactoryReferences();
    }

    /// <summary>The buildings asked for and those that come down with them, each after what stands on it.</summary>
    public List<int> WithWhatComesDown(IReadOnlyList<int> buildings)
    {
        buildPreviews.Clear();
        foreach (var id in buildings)
        {
            var pose = GetObjectPose(id);
            buildPreviews.Add(new BuildPreview
            {
                item = GetItemProto(id),
                desc = GetPrefabDesc(id),
                lpos = pose.position,
                lrot = pose.rotation,
                objId = id,
                condition = EBuildCondition.Ok,
            });
        }
        DetermineMorePreviews();
        var all = buildPreviews
            .Select(p => p.objId)
            .Distinct()
            .ToList();
        for (var i = 0; i < all.Count; i++)
        {
            // What is only planned on top of a building has nothing left to stand on.
            if (Covering(all[i]) is < 0 and var plan && !all.Contains(plan))
            {
                all.Add(plan);
            }
        }
        var left = all.ToHashSet();
        foreach (var id in all)
        {
            if (Covering(id) is var above and not 0 && !left.Contains(above))
            {
                throw new InvalidOperationException($"{Name(above)} stands on {Name(id)}: remove it too, or first");
            }
        }
        var ordered = new List<int>();
        while (left.Count > 0)
        {
            var free = all.Where(id => left.Contains(id) && (Covering(id) is var above && (above == 0 || !left.Contains(above)))).ToList();
            if (free.Count == 0)
            {
                throw new InvalidOperationException("The buildings to remove stand on each other in a ring");
            }
            ordered.AddRange(free);
            left.ExceptWith(free);
        }
        return ordered;
    }

    public void Dispose()
    {
        buildPreviews.Clear();
    }

    private int Covering(int id)
    {
        var kind = GetPrefabDesc(id);
        if (!kind.multiLevel && !kind.isBattleBase)
        {
            return 0;
        }
        foreach (var slot in Above)
        {
            factory.ReadObjectConn(id, slot, out _, out var other, out _);
            if (other != 0)
            {
                return other;
            }
        }
        return 0;
    }

    private string Name(int id)
    {
        return $"{(id < 0 ? "a planned " : "")}{GetItemProto(id).name} {Math.Abs(id)}";
    }
}
