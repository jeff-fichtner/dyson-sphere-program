using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Dsp.Mcp.Tools;

[McpServerToolType]
public sealed class WorldTools(GameContext context)
{
    /// <summary>The game's own factor from a crude oil seep's stored amount to the oil it gives a second.</summary>
    private const double OilPerSecondPerAmount = 4e-5;

    private const int CrudeOilVein = 7;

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
