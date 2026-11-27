namespace Dsp.Extract;

/// <summary>
/// The statistics block after the production statistics: the planets where each item was first
/// made, the favourite items, kills, interstellar traffic and the custom charts. Nothing in them is
/// kept; they are read past to reach the player.
/// </summary>
public sealed partial class SaveProgressReader
{
    private static void SkipStatisticsTail(BinaryReader r, string save, int version)
    {
        SkipInts(r, save, "first-made planets");
        SkipInts(r, save, "favourite items");
        if (version >= 1)
        {
            SkipKills(r, save);
        }
        if (version >= 2)
        {
            SkipTraffic(r, save);
        }
        if (version >= 3)
        {
            SkipCharts(r, save);
        }
    }

    private static void SkipKills(BinaryReader r, string save)
    {
        r.ReadInt32();
        for (var pool = 0; pool < 2; pool++)
        {
            var astros = Count(r, save, "kill statistics", 1 << 20);
            for (var i = 0; i < astros; i++)
            {
                if (r.ReadByte() == 1)
                {
                    SkipAstroKills(r, save);
                }
            }
        }
        if (r.ReadByte() == 1)
        {
            SkipAstroKills(r, save);
        }
        SkipInts(r, save, "favourite kills");
    }

    /// <summary>One star's or planet's kills: a slot for each of the game's 2048 enemy models.</summary>
    private static void SkipAstroKills(BinaryReader r, string save)
    {
        r.ReadInt32();
        for (var i = 0; i < 2048; i++)
        {
            if (r.ReadByte() != 1)
            {
                continue;
            }
            r.ReadInt32();
            SkipInts(r, save, "kill samples");
            SkipInts(r, save, "kill cursors");
            SkipInts(r, save, "kill totals");
            r.ReadInt32();
        }
    }

    private static void SkipTraffic(BinaryReader r, string save)
    {
        r.ReadInt32();
        for (var pool = 0; pool < 2; pool++)
        {
            var astros = Count(r, save, "traffic statistics", 1 << 20);
            for (var i = 0; i < astros; i++)
            {
                if (r.ReadByte() != 1)
                {
                    continue;
                }
                r.ReadInt32();
                r.ReadInt32();
                var cursor = Count(r, save, "traffic records", 1 << 20);
                for (var k = 1; k < cursor; k++)
                {
                    r.ReadInt32();
                    SkipInts(r, save, "traffic samples");
                    SkipInts(r, save, "traffic cursors");
                    var totals = Count(r, save, "traffic totals");
                    Skip(r, totals * 8L);
                    r.ReadInt32();
                }
                SkipInts(r, save, "traffic item indices");
            }
        }
    }

    private static void SkipCharts(BinaryReader r, string save)
    {
        r.ReadInt32();
        Skip(r, 2 * 4);
        r.ReadInt32();
        var cursor = Count(r, save, "chart statistics");
        var recycled = Count(r, save, "recycled chart statistics");
        for (var i = 1; i < cursor; i++)
        {
            var type = r.ReadInt32();
            if (type <= 0)
            {
                continue;
            }
            SkipStatPlan(r, save, type);
        }
        Skip(r, recycled * 4L);
        Skip(r, Math.Max(cursor - recycled - 1, 0) * 4L);
        r.ReadInt32();
        var pages = Count(r, save, "dashboard pages");
        for (var i = 0; i < pages; i++)
        {
            if (r.ReadInt32() == 0)
            {
                continue;
            }
            r.ReadInt32();
            if (r.ReadInt32() > 0)
            {
                r.ReadString();
            }
            var charts = Count(r, save, "charts on a dashboard page");
            for (var k = 0; k < charts; k++)
            {
                SkipChart(r, save);
            }
        }
        r.ReadInt32();
        var watched = Count(r, save, "watched charts");
        for (var i = 0; i < watched; i++)
        {
            SkipChart(r, save);
        }
    }

    /// <summary>A chart's statistic, laid out by its kind as the game's StatPlan classes write them, then the part every kind shares.</summary>
    private static void SkipStatPlan(BinaryReader r, string save, int type)
    {
        switch (type)
        {
            case 1:
            case 2:
                Skip(r, 4 * 4);
                break;
            case 3:
            case 6:
            case 54:
            case 56:
                Skip(r, 3 * 4);
                break;
            case 5:
                Skip(r, (3 * 4) + 1);
                break;
            case 8:
            case 11:
            case 12:
                Skip(r, 2 * 4);
                break;
            case 21:
                var version = r.ReadInt32();
                Skip(r, 2 * 4);
                if (version >= 1)
                {
                    r.ReadInt32();
                    var exhausted = Count(r, save, "exhausted veins");
                    Skip(r, exhausted * 16L);
                }
                break;
            case 51:
                Skip(r, (3 * 4) + 4);
                break;
            case 1000:
                r.ReadInt32();
                break;
            default:
                throw new InvalidDataException($"{save}: a chart has a statistic of kind {type}, which the game doesn't have");
        }
        var baseVersion = r.ReadInt32();
        Skip(r, 2 * 4);
        if (r.ReadInt32() > 0)
        {
            r.ReadString();
        }
        if (baseVersion >= 1)
        {
            r.ReadInt32();
        }
    }

    private static void SkipChart(BinaryReader r, string save)
    {
        var version = r.ReadInt32();
        Skip(r, 10 * 4);
        if (version >= 1)
        {
            r.ReadBoolean();
        }
        SkipInts(r, save, "chart display settings");
    }
}
