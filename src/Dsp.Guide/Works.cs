namespace Dsp.Guide;

/// <summary>How the game runs a machine with a recipe: when it stops, for want of what, and how fast it goes.</summary>
public static class Works
{
    /// <summary>The most of a product a machine still puts the next ones on top of: a smelter fills one stack of 100.</summary>
    public static int SmelterKeeps(int count)
    {
        return 100 - count;
    }

    public static int AssemblerKeeps(int count)
    {
        return 9 * count;
    }

    /// <summary>Chemical plants, refineries and colliders.</summary>
    public static int PlantKeeps(int count)
    {
        return 19 * count;
    }

    /// <summary>A lab that makes matrices, by its speed (10,000 is one).</summary>
    public static int LabKeeps(int count, int speed)
    {
        return (10 * ((speed + 9999) / 10000)) - count;
    }

    /// <summary>
    /// What a machine waits for, noted on its group. One whose round is over keeps its products until there is room for
    /// every one of them; one that lacks something for the next round has its clock at the start.
    /// </summary>
    /// <param name="over">Whether the round is over.</param>
    /// <param name="runs">Whether it is at work, or was until its round ended.</param>
    /// <param name="keeps">The most it may hold of a product, from how many come at a time.</param>
    public static Trouble Waits(MachineGroup group, bool over, bool runs, (int[] Items, int[] Counts, int[] Held) products, (int[] Items, int[] Counts, int[] Held) parts, Func<int, int> keeps)
    {
        if (over)
        {
            var full = false;
            for (var i = 0; i < products.Items.Length; i++)
            {
                if (products.Held[i] > keeps(products.Counts[i]))
                {
                    full = true;
                    Count(group.Blocked, products.Items[i]);
                }
            }
            return full ? Trouble.Full : Trouble.None;
        }
        if (runs)
        {
            return Trouble.None;
        }
        var starved = false;
        for (var i = 0; i < parts.Items.Length; i++)
        {
            if (parts.Held[i] < parts.Counts[i])
            {
                starved = true;
                Count(group.Missing, parts.Items[i]);
            }
        }
        return starved ? Trouble.Starved : Trouble.None;
    }

    /// <summary>Rounds a minute, with what proliferator adds: a faster clock, or a second one that gives extra products.</summary>
    /// <param name="speed">The machine's own speed.</param>
    /// <param name="now">Its speed in this round; 0 before its first.</param>
    /// <param name="extra">The speed of the clock for extra products; 0 without proliferator.</param>
    public static double Rounds(int speed, int now, int time, int extra, int extraTime)
    {
        var rounds = 3600.0 * (now > 0 ? now : speed) / time;
        return extra > 0 && extraTime > 0 ? rounds + (3600.0 * extra / extraTime) : rounds;
    }

    private static void Count(Dictionary<int, int> counts, int item)
    {
        counts[item] = (counts.TryGetValue(item, out var sum) ? sum : 0) + 1;
    }
}
