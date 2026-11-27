using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Dsp.Mcp.Tools;

[McpServerToolType]
public sealed class WorldTools(GameContext context)
{
    /// <summary>The game's own factor from a crude oil seep's stored amount to the oil it gives a second.</summary>
    private const double OilPerSecondPerAmount = 4e-5;

    private const int CrudeOilVein = 7;

    private static readonly string[] Windows = ["10 seconds", "minute", "10 minutes", "hour", "10 hours", "100 hours"];

    [McpServerTool(Name = "production_rates", ReadOnly = true, Idempotent = true)]
    [Description("What a save's factories made and used per minute over a recent window, from the game's own production " +
        "statistics, added up over every planet: each item's made, used and net per minute, those used faster than they " +
        "are made (short), and power generated against power used. Windows: minute, 10 minutes, hour (the default), " +
        "10 hours, 100 hours.")]
    public string ProductionRates(
        [Description("A save's name as list_saves shows it, or \"newest\".")] string save = "newest",
        [Description("The window to average over: minute, 10 minutes, hour, 10 hours or 100 hours.")] string window = "hour",
        [Description("Only this item, by name or id.")] string? item = null)
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var level = Array.FindIndex(Windows, w => string.Equals(w, window.Trim(), StringComparison.OrdinalIgnoreCase));
            if (level < 1)
            {
                throw new ArgumentException($"\"{window}\" is not a window; use minute, 10 minutes, hour, 10 hours or 100 hours");
            }
            var progress = context.Progress(save);
            var minutes = Dsp.Extract.ItemFlow.WindowMinutes[level];
            int? only = item is null ? null : data.FindItem(item).Id;
            var items = progress.Production
                .Where(p => only is null || p.Key == only)
                .Select(p => new
                {
                    itemId = p.Key,
                    item = data.ItemName(p.Key),
                    made = Math.Round(p.Value.Made[level] / minutes, 1),
                    used = Math.Round(p.Value.Used[level] / minutes, 1),
                    net = Math.Round((p.Value.Made[level] - p.Value.Used[level]) / minutes, 1),
                    madeInAll = p.Value.Made[6],
                })
                .Where(p => p.made > 0 || p.used > 0 || only is not null)
                .OrderBy(p => data.ItemsById.TryGetValue(p.itemId, out var i) ? i.GridIndex : int.MaxValue)
                .ToList();
            var seconds = minutes * 60;
            var generated = progress.Power.Made[level] / seconds / 1e6;
            var consumed = progress.Power.Used[level] / seconds / 1e6;
            var notes = new List<string>();
            if (progress.Header.PlayTime.TotalMinutes < minutes)
            {
                notes.Add($"The save has {progress.Header.PlayTime.TotalMinutes:0} minutes of play, less than the window, so the rates read low");
            }
            return new
            {
                gameBuild = data.GameVersion,
                save = GameTools.SaveLabel(progress),
                window = Windows[level],
                factories = progress.Factories,
                powerMW = new { generated = Math.Round(generated, 1), consumed = Math.Round(consumed, 1), usedShare = generated > 0 ? Math.Round(consumed / generated, 3) : (double?)null },
                shortages = items.Where(i => i.used > i.made * 1.01 && i.used > 0).Select(i => new { i.item, i.made, i.used, i.net }).ToList(),
                items,
                notes = notes.Count > 0 ? notes : null,
            };
        });
    }

    [McpServerTool(Name = "compare_saves", ReadOnly = true, Idempotent = true)]
    [Description("What changed from one save to another: play time, research finished, recipes unlocked, the change in " +
        "each item's production and use per minute over a window (the game's own statistics), power, factories and " +
        "scanned planets. Both saves are only read.")]
    public string CompareSaves(
        [Description("The earlier save's name as list_saves shows it.")] string from,
        [Description("The later save's name, or \"newest\".")] string to = "newest",
        [Description("The window production is averaged over: minute, 10 minutes, hour (the default), 10 hours or 100 hours.")] string window = "hour")
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var level = Array.FindIndex(Windows, w => string.Equals(w, window.Trim(), StringComparison.OrdinalIgnoreCase));
            if (level < 1)
            {
                throw new ArgumentException($"\"{window}\" is not a window; use minute, 10 minutes, hour, 10 hours or 100 hours");
            }
            var a = context.Progress(from);
            var b = context.Progress(to);
            var minutes = Dsp.Extract.ItemFlow.WindowMinutes[level];
            string Tech(int id)
            {
                return data.TechsById.TryGetValue(id, out var t) ? t.Name : $"[research {id}]";
            }
            var finished = b.Research.Where(r => r.Value.Unlocked && !(a.Research.TryGetValue(r.Key, out var s) && s.Unlocked)).Select(r => Tech(r.Key)).ToList();
            var unfinished = a.Research.Where(r => r.Value.Unlocked && !(b.Research.TryGetValue(r.Key, out var s) && s.Unlocked)).Select(r => Tech(r.Key)).ToList();
            var items = a.Production.Keys.Union(b.Production.Keys)
                .Select(id =>
                {
                    var before = a.Production.GetValueOrDefault(id);
                    var after = b.Production.GetValueOrDefault(id);
                    double Rate(Dsp.Extract.ItemFlow? f, bool made)
                    {
                        return f is null ? 0 : Math.Round((made ? f.Made[level] : f.Used[level]) / minutes, 1);
                    }
                    return new
                    {
                        itemId = id,
                        item = data.ItemName(id),
                        madeBefore = Rate(before, true),
                        madeAfter = Rate(after, true),
                        usedBefore = Rate(before, false),
                        usedAfter = Rate(after, false),
                    };
                })
                .Where(i => i.madeBefore != i.madeAfter || i.usedBefore != i.usedAfter)
                .OrderByDescending(i => Math.Abs(i.madeAfter - i.madeBefore) + Math.Abs(i.usedAfter - i.usedBefore))
                .ToList();
            double Power(Dsp.Extract.ItemFlow f, bool made)
            {
                return Math.Round((made ? f.Made[level] : f.Used[level]) / (minutes * 60) / 1e6, 1);
            }
            var notes = new List<string>();
            if (a.Header.Galaxy!.Seed != b.Header.Galaxy!.Seed)
            {
                notes.Add($"The saves are of different games (seeds {a.Header.Galaxy.Seed} and {b.Header.Galaxy.Seed})");
            }
            if (b.Header.SavedAt < a.Header.SavedAt)
            {
                notes.Add($"\"{b.Header.Name}\" was saved before \"{a.Header.Name}\"");
            }
            return new
            {
                gameBuild = data.GameVersion,
                from = GameTools.SaveLabel(a),
                to = GameTools.SaveLabel(b),
                window = Windows[level],
                playTimeHours = new { before = Math.Round(a.Header.PlayTime.TotalHours, 1), after = Math.Round(b.Header.PlayTime.TotalHours, 1) },
                researchFinished = finished,
                researchNoLongerDone = unfinished.Count > 0 ? unfinished : null,
                recipesUnlocked = b.RecipesUnlocked.Except(a.RecipesUnlocked).Select(data.RecipeName).ToList(),
                factories = new { before = a.Factories, after = b.Factories },
                scannedPlanets = new { before = a.ScannedPlanets.Count, after = b.ScannedPlanets.Count },
                powerMW = new
                {
                    generatedBefore = Power(a.Power, true),
                    generatedAfter = Power(b.Power, true),
                    consumedBefore = Power(a.Power, false),
                    consumedAfter = Power(b.Power, false),
                },
                production = items,
                notes = notes.Count > 0 ? notes : null,
            };
        });
    }

    [McpServerTool(Name = "resources", ReadOnly = true, Idempotent = true)]
    [Description("What each scanned planet in a save holds: its vein groups by kind (iron, copper, stone, coal, oil, the rare " +
        "veins), how many veins and how much ore is left (crude oil as oil a second). Planets are named by their place in " +
        "the galaxy: star number and planet number. Saves made before save data version 13 don't keep scanned planets, " +
        "and say so.")]
    public string Resources(
        [Description("A save's name as list_saves shows it, or \"newest\".")] string save = "newest",
        [Description("Only this item or vein kind, by name (for example \"Iron Ore\" or \"Kimberlite Ore\").")] string? item = null,
        [Description("Only planets of this star, by its number (the hundreds of the planet's id).")] int? star = null)
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var progress = context.Progress(save);
            var veins = data.Veins.ToDictionary(v => v.Type);
            int? onlyItem = item is null ? null : data.FindItem(item).Id;
            var planets = progress.ScannedPlanets
                .Where(p => star is null || p.Key / 100 == star)
                .OrderBy(p => p.Key)
                .Select(p => new
                {
                    planet = p.Key,
                    star = p.Key / 100,
                    number = p.Key % 100,
                    veins = p.Value
                        .Where(g => g.Type != 0 && (onlyItem is null || (veins.TryGetValue(g.Type, out var v) && v.MiningItem == onlyItem)))
                        .GroupBy(g => g.Type)
                        .Select(g => new
                        {
                            kind = veins.TryGetValue(g.Key, out var v) ? data.ItemName(v.MiningItem) : $"[vein type {g.Key}]",
                            groups = g.Count(),
                            veins = g.Sum(x => x.Count),
                            amount = g.Key == CrudeOilVein ? (long?)null : g.Sum(x => x.Amount),
                            oilPerSecond = g.Key == CrudeOilVein ? Math.Round(g.Sum(x => x.Amount) * OilPerSecondPerAmount, 2) : (double?)null,
                        })
                        .OrderBy(v => v.kind, StringComparer.Ordinal)
                        .ToList(),
                })
                .Where(p => p.veins.Count > 0)
                .ToList();
            var totals = progress.ScannedPlanets
                .Where(p => star is null || p.Key / 100 == star)
                .SelectMany(p => p.Value)
                .Where(g => g.Type != 0 && (onlyItem is null || (veins.TryGetValue(g.Type, out var v) && v.MiningItem == onlyItem)))
                .GroupBy(g => g.Type)
                .Select(g => new
                {
                    kind = veins.TryGetValue(g.Key, out var v) ? data.ItemName(v.MiningItem) : $"[vein type {g.Key}]",
                    planets = progress.ScannedPlanets.Count(p => p.Value.Any(x => x.Type == g.Key)),
                    veins = g.Sum(x => x.Count),
                    amount = g.Key == CrudeOilVein ? (long?)null : g.Sum(x => x.Amount),
                    oilPerSecond = g.Key == CrudeOilVein ? Math.Round(g.Sum(x => x.Amount) * OilPerSecondPerAmount, 2) : (double?)null,
                })
                .OrderBy(t => t.kind, StringComparer.Ordinal)
                .ToList();
            return new
            {
                gameBuild = data.GameVersion,
                save = GameTools.SaveLabel(progress),
                scannedPlanets = progress.ScannedPlanets.Count,
                note = progress.Header.Galaxy!.DataVersion < 13 ? "This save was made before saves kept scanned planets; the game scans them again on load" : null,
                totals,
                planets,
            };
        });
    }
}
