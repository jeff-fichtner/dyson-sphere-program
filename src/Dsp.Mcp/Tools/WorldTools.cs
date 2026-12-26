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

    /// <summary>The game's statistics window by name; the 10-second window is too short to be a rate worth reading.</summary>
    private static int WindowLevel(string window)
    {
        var level = Array.FindIndex(Windows, w => string.Equals(w, window.Trim(), StringComparison.OrdinalIgnoreCase));
        if (level < 1)
        {
            throw new ArgumentException($"\"{window}\" is not a window; use minute, 10 minutes, hour, 10 hours or 100 hours");
        }
        return level;
    }

    [McpServerTool(Name = "whats_built", ReadOnly = true, Idempotent = true)]
    [Description("What stands on each planet in a save, read from its factories: the buildings by kind and count, those " +
        "planned but not built yet, the production machines grouped by recipe with what they make per minute at full " +
        "speed (no proliferator) and, where a group is the planet's only maker of its main product, the share of that " +
        "speed the statistics show it making; labs researching, machines with no recipe, and the planet's own production per minute " +
        "over a window from the game's statistics (made, used, and what is used faster than it is made), with its power. " +
        "Planets are named by star number and planet number, as in resources. The save is only read.")]
    public string WhatsBuilt(
        [Description("A save's name as list_saves shows it, or \"newest\".")] string save = "newest",
        [Description("Only this planet, by its id (star number × 100 + planet number, for example 102).")] int? planet = null,
        [Description("The window production is averaged over: minute, 10 minutes, hour (the default), 10 hours or 100 hours.")] string window = "hour")
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var level = WindowLevel(window);
            var progress = context.Progress(save, withFactories: true);
            var minutes = Dsp.Extract.ItemFlow.WindowMinutes[level];
            var factories = progress.Built!;
            if (planet is not null && factories.All(f => f.PlanetId != planet))
            {
                throw new KeyNotFoundException($"\"{progress.Header.Name}\" has no factory on planet {planet}; it has factories on {string.Join(", ", factories.Select(f => f.PlanetId).Order())}");
            }
            var chosen = factories
                .Where(f => planet is null ? f.Buildings.Count > 0 || f.Planned.Count > 0 : f.PlanetId == planet)
                .OrderByDescending(f => f.Buildings.Values.Sum())
                .ToList();
            var empty = factories.Count(f => f.Buildings.Count == 0 && f.Planned.Count == 0);
            var notes = new List<string>();
            if (planet is null && empty > 0)
            {
                notes.Add($"{empty} more planet{(empty == 1 ? " has" : "s have")} a factory with nothing built on it");
            }
            if (progress.Header.PlayTime.TotalMinutes < minutes)
            {
                notes.Add($"The save has {progress.Header.PlayTime.TotalMinutes:0} minutes of play, less than the window, so the rates read low");
            }
            return new
            {
                gameBuild = data.GameVersion,
                save = GameTools.SaveLabel(progress),
                window = Windows[level],
                planets = chosen.Select(f => Planet(data, f, level, minutes)).ToList(),
                notes = notes.Count > 0 ? notes : null,
            };
        });
    }

    private static object Planet(Dsp.Core.Game.GameData data, Dsp.Extract.SavedFactory factory, int level, double minutes)
    {
        object Counts(IReadOnlyDictionary<int, int> counts)
        {
            return counts
                .OrderByDescending(c => c.Value)
                .ThenBy(c => data.ItemsById.TryGetValue(c.Key, out var i) ? i.GridIndex : int.MaxValue)
                .Select(c => new { item = data.ItemName(c.Key), count = c.Value })
                .ToList();
        }

        var groups = factory.Machines.GroupBy(m => (m.BuildingItem, m.RecipeId, m.Researching)).ToList();
        // How many machine groups on the planet make each item; a group's share of full speed is only clear when it is the only maker.
        var makers = groups
            .Where(g => g.Key.RecipeId > 0 && data.RecipesById.ContainsKey(g.Key.RecipeId))
            .SelectMany(g => data.RecipesById[g.Key.RecipeId].Outputs.Select(o => o.Item))
            .GroupBy(item => item)
            .ToDictionary(x => x.Key, x => x.Count());
        var machines = groups
            .Select(g =>
            {
                var building = data.BuildingsByItem[g.Key.BuildingItem].FirstOrDefault();
                var speed = building?.Assembler?.Speed ?? building?.Lab?.AssembleSpeed;
                object? makes = null;
                double? share = null;
                if (g.Key.RecipeId > 0 && speed is not null && data.RecipesById.TryGetValue(g.Key.RecipeId, out var recipe))
                {
                    var cycles = speed.Value * 3600.0 / recipe.TimeSpend * g.Count();
                    makes = recipe.Outputs.Select(o => new { item = data.ItemName(o.Item), perMinute = Math.Round(o.Count * cycles, 1) }).ToList();
                    var main = recipe.Outputs[0];
                    var full = main.Count * cycles;
                    if (makers[main.Item] == 1 && full > 0)
                    {
                        var made = factory.Production.TryGetValue(main.Item, out var flow) ? flow.Made[level] / minutes : 0;
                        share = Math.Round(made / full, 2);
                    }
                }
                return new
                {
                    building = data.ItemName(g.Key.BuildingItem),
                    recipe = g.Key.RecipeId > 0 ? data.RecipeName(g.Key.RecipeId) : null,
                    researching = g.Key.Researching ? true : (bool?)null,
                    count = g.Count(),
                    fullSpeedPerMinute = makes,
                    madeShareOfFullSpeed = share,
                };
            })
            .OrderBy(m => m.recipe is null ? 1 : 0)
            .ThenByDescending(m => m.count)
            .ToList();
        var production = factory.Production
            .Select(p => new
            {
                itemId = p.Key,
                item = data.ItemName(p.Key),
                made = Math.Round(p.Value.Made[level] / minutes, 1),
                used = Math.Round(p.Value.Used[level] / minutes, 1),
            })
            .Where(p => p.made > 0 || p.used > 0)
            .OrderBy(p => data.ItemsById.TryGetValue(p.itemId, out var i) ? i.GridIndex : int.MaxValue)
            .Select(p => new { p.item, p.made, p.used, net = Math.Round(p.made - p.used, 1) })
            .ToList();
        var seconds = minutes * 60;
        var generated = factory.Power.Made[level] / seconds / 1e6;
        var consumed = factory.Power.Used[level] / seconds / 1e6;
        return new
        {
            planet = factory.PlanetId,
            star = factory.PlanetId / 100,
            number = factory.PlanetId % 100,
            buildingCount = factory.Buildings.Values.Sum(),
            buildings = Counts(factory.Buildings),
            planned = factory.Planned.Count > 0 ? Counts(factory.Planned) : null,
            machines,
            production,
            shortages = production.Where(p => p.used > p.made * 1.01 && p.used > 0).Select(p => p.item).ToList(),
            powerMW = new { generated = Math.Round(generated, 1), consumed = Math.Round(consumed, 1) },
        };
    }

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
            var level = WindowLevel(window);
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

    /// <summary>Buildings added and removed on each planet between two saves' factories, planets with the most change first.</summary>
    private static object BuildingChanges(Dsp.Core.Game.GameData data, IReadOnlyList<Dsp.Extract.SavedFactory> before, IReadOnlyList<Dsp.Extract.SavedFactory> after)
    {
        var empty = new Dictionary<int, int>();
        var planets = before.Select(f => f.PlanetId).Union(after.Select(f => f.PlanetId))
            .Select(id =>
            {
                var was = before.FirstOrDefault(f => f.PlanetId == id)?.Buildings ?? empty;
                var now = after.FirstOrDefault(f => f.PlanetId == id)?.Buildings ?? empty;
                var changes = was.Keys.Union(now.Keys)
                    .Select(item => (item, change: now.GetValueOrDefault(item) - was.GetValueOrDefault(item)))
                    .Where(c => c.change != 0)
                    .ToList();
                object List(IEnumerable<(int item, int change)> list)
                {
                    return list.OrderByDescending(c => Math.Abs(c.change)).Select(c => new { item = data.ItemName(c.item), count = Math.Abs(c.change) }).ToList();
                }
                return new
                {
                    planet = id,
                    before = was.Values.Sum(),
                    after = now.Values.Sum(),
                    moved = changes.Sum(c => Math.Abs(c.change)),
                    added = changes.Any(c => c.change > 0) ? List(changes.Where(c => c.change > 0)) : null,
                    removed = changes.Any(c => c.change < 0) ? List(changes.Where(c => c.change < 0)) : null,
                };
            })
            .Where(p => p.moved > 0)
            .OrderByDescending(p => p.moved)
            .Select(p => new { p.planet, p.before, p.after, p.added, p.removed })
            .ToList();
        return new
        {
            before = before.Sum(f => f.Buildings.Values.Sum()),
            after = after.Sum(f => f.Buildings.Values.Sum()),
            planets,
        };
    }

    [McpServerTool(Name = "compare_saves", ReadOnly = true, Idempotent = true)]
    [Description("What changed from one save to another: play time, research finished, recipes unlocked, the change in " +
        "each item's production and use per minute over a window (the game's own statistics), power, factories, " +
        "scanned planets, and the buildings added and removed on each planet. Both saves are only read.")]
    public string CompareSaves(
        [Description("The earlier save's name as list_saves shows it.")] string from,
        [Description("The later save's name, or \"newest\".")] string to = "newest",
        [Description("The window production is averaged over: minute, 10 minutes, hour (the default), 10 hours or 100 hours.")] string window = "hour")
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var level = WindowLevel(window);
            var a = context.Progress(from);
            var b = context.Progress(to);
            var notes = new List<string>();
            if (a.Header.Complete && b.Header.Complete)
            {
                a = context.Progress(from, withFactories: true);
                b = context.Progress(to, withFactories: true);
            }
            else
            {
                notes.Add($"\"{(a.Header.Complete ? b : a).Header.Name}\" is incomplete (the game didn't finish writing it), so buildings aren't compared");
            }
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
                buildings = a.Built is null || b.Built is null ? null : BuildingChanges(data, a.Built, b.Built),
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
        "veins), how many veins and how much ore is left when it was saved (crude oil as oil a second). Planets are named by their place in " +
        "the galaxy: star number and planet number. Saves made before save data version 13 don't keep scanned planets: " +
        "they show the planets with a factory, and say so.")]
    public string Resources(
        [Description("A save's name as list_saves shows it, or \"newest\".")] string save = "newest",
        [Description("Only this item or vein kind, by name (for example \"Iron Ore\" or \"Kimberlite Ore\").")] string? item = null,
        [Description("Only planets of this star, by its number (the hundreds of the planet's id).")] int? star = null)
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var path = context.SavePath(save);
            var complete = Dsp.Core.Saves.SaveHeaderReader.Read(path).Complete;
            var progress = context.SaveReader.Read(path, withFactories: complete);
            var held = progress.VeinsNow();
            var note = (scansKept: progress.Header.Galaxy!.DataVersion >= 13, complete) switch
            {
                (true, true) => null,
                (true, false) => "The game didn't finish writing this save, so its factories can't be read: a planet with a factory shows what its veins held when it was scanned",
                (false, true) => "This save was made before saves kept scanned planets, so only planets with a factory are shown; the game scans the rest again on load",
                (false, false) => "This save was made before saves kept scanned planets, and the game didn't finish writing it, so its factories can't be read either",
            };
            var veins = data.Veins.ToDictionary(v => v.Type);
            int? onlyItem = item is null ? null : data.FindItem(item).Id;
            var planets = held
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
            var totals = held
                .Where(p => star is null || p.Key / 100 == star)
                .SelectMany(p => p.Value)
                .Where(g => g.Type != 0 && (onlyItem is null || (veins.TryGetValue(g.Type, out var v) && v.MiningItem == onlyItem)))
                .GroupBy(g => g.Type)
                .Select(g => new
                {
                    kind = veins.TryGetValue(g.Key, out var v) ? data.ItemName(v.MiningItem) : $"[vein type {g.Key}]",
                    planets = held.Count(p => p.Value.Any(x => x.Type == g.Key)),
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
                note,
                totals,
                planets,
            };
        });
    }
}
