using System.ComponentModel;
using Dsp.Core.Analysis;
using ModelContextProtocol.Server;

namespace Dsp.Mcp.Tools;

[McpServerToolType]
public sealed class StockTools(GameContext context)
{
    [McpServerTool(Name = "stock", ReadOnly = true, Idempotent = true)]
    [Description("What a save holds, item by item: what the player carries (inventory and logistics package), what storage " +
        "boxes and tanks hold, and what logistics stations hold, on each planet and in all. Given a blueprint (a file or " +
        "an earlier preview), it also says whether the player carries the buildings to paste it, what is short, and how " +
        "many of each are stored on the planets. The save is only read.")]
    public string Stock(
        [Description("A save's name as list_saves shows it, or \"newest\".")] string save = "newest",
        [Description("Only this item, by name or id.")] string? item = null,
        [Description("Only this planet's storage and stations, by its id (star number × 100 + planet number).")] int? planet = null,
        [Description("A blueprint's path as list_blueprints shows it, to check its buildings against what is carried.")] string? path = null,
        [Description("An earlier preview's id, to check instead of a file.")] string? preview = null,
        [Description("Which copy of the blueprint file to read: game, library, wip or imported.")] string? where = null)
    {
        return GameContext.Answer(() =>
        {
            var data = context.Data;
            var progress = context.Progress(save, withFactories: true);
            var factories = progress.Built!;
            if (planet is not null && factories.All(f => f.PlanetId != planet))
            {
                throw new KeyNotFoundException($"\"{progress.Header.Name}\" has no factory on planet {planet}; it has factories on {string.Join(", ", factories.Select(f => f.PlanetId).Order())}");
            }
            int? only = item is null ? null : data.FindItem(item).Id;
            var carried = progress.Carried!;
            var chosen = factories.Where(f => planet is null || f.PlanetId == planet).ToList();
            var ids = carried.Keys
                .Concat(chosen.SelectMany(f => f.Stored.Keys.Concat(f.InStations.Keys)))
                .Where(id => only is null || id == only)
                .Distinct()
                .OrderBy(id => data.ItemsById.TryGetValue(id, out var i) ? i.GridIndex : int.MaxValue)
                .ToList();
            if (only is not null && ids.Count == 0)
            {
                ids.Add(only.Value);
            }
            var items = ids.Select(id =>
            {
                var stored = chosen.Sum(f => f.Stored.GetValueOrDefault(id));
                var inStations = chosen.Sum(f => f.InStations.GetValueOrDefault(id));
                var planets = chosen
                    .Where(f => f.Stored.ContainsKey(id) || f.InStations.ContainsKey(id))
                    .Select(f => new { planet = f.PlanetId, stored = f.Stored.GetValueOrDefault(id), inStations = f.InStations.GetValueOrDefault(id) })
                    .OrderByDescending(p => p.stored + p.inStations)
                    .ToList();
                return new
                {
                    item = data.ItemName(id),
                    carried = carried.GetValueOrDefault(id),
                    stored,
                    inStations,
                    total = carried.GetValueOrDefault(id) + stored + inStations,
                    planets = planets.Count > 0 ? planets : null,
                };
            }).ToList();

            object? paste = null;
            if (path is not null || preview is not null)
            {
                var (blueprint, origin) = context.StartFrom(path, preview, where);
                var report = BlueprintAnalysis.Analyze(blueprint, data);
                var needs = report.BuildCost
                    .Select(c =>
                    {
                        var have = carried.GetValueOrDefault(c.ItemId);
                        var elsewhere = factories.Sum(f => f.Stored.GetValueOrDefault(c.ItemId) + f.InStations.GetValueOrDefault(c.ItemId));
                        return new { item = c.Item, needed = c.Count, carried = have, @short = Math.Max(0, c.Count - have), storedOnPlanets = elsewhere };
                    })
                    .ToList();
                paste = new
                {
                    blueprint = origin,
                    name = blueprint.Header.ShortDescription,
                    carriedEnough = needs.All(n => n.@short == 0),
                    needs,
                };
            }
            return new
            {
                gameBuild = data.GameVersion,
                save = GameTools.SaveLabel(progress),
                planet,
                items,
                paste,
            };
        });
    }
}
