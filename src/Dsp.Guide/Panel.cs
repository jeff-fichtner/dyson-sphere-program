namespace Dsp.Guide;

/// <summary>A step as the lines the panel shows, in order; which of them are drawn how is the panel's business.</summary>
public static class Panel
{
    /// <summary>The needs of a step with how much of each the player carries: "Gears 12/40, 200 in boxes".</summary>
    public static List<(string Text, bool Enough)> Needs(Step step, Facts facts, Book book)
    {
        var lines = new List<(string, bool)>();
        foreach (var need in step.Needs)
        {
            facts.Player.Bag.TryGetValue(need.Item, out var carried);
            var enough = carried >= need.Count;
            var stock = enough ? 0 : facts.Planets.Sum(p => p.Stock.TryGetValue(need.Item, out var s) ? s.Count : 0);
            lines.Add(($"{book.Name(need.Item)} {Words.Whole(carried)}/{Words.Whole(need.Count)}{(stock > 0 ? $", {Words.Rough(stock)} in boxes" : "")}", enough));
        }
        return lines;
    }

    /// <summary>Where a step is, seen from the player; null when it could be anywhere.</summary>
    public static string? Where(Step step, Facts facts)
    {
        var player = facts.Player;
        var id = step.At?.Planet ?? step.Planet;
        if (id == 0)
        {
            return null;
        }
        if (id == player.Planet)
        {
            if (step.At == null || player.At == null)
            {
                return null;
            }
            return $"{step.AtName}: {Words.Way(player.At, step.At) ?? "right here"}";
        }
        var planet = facts.Planets.FirstOrDefault(p => p.Id == id);
        if (planet == null)
        {
            return null;
        }
        var far = planet.Star == player.Star || planet.Away < 0.05 ? "" : $", {planet.Away:0.0} light years away";
        return $"{(step.At == null ? "" : step.AtName + ": ")}on {planet.Name}{far}";
    }

    /// <summary>All of a step as plain lines, for the log and the tests.</summary>
    public static List<string> Lines(Step step, Facts facts, Book book)
    {
        var lines = new List<string> { $"[{step.Kind}] {step.Goal} > {step.Title}" };
        if (step.Detail != null)
        {
            lines.Add("    " + step.Detail);
        }
        if (step.Needs.Count > 0)
        {
            lines.Add("    needs " + string.Join("; ", Needs(step, facts, book).Select(n => n.Text)));
        }
        if (Where(step, facts) is { } where)
        {
            lines.Add("    " + where);
        }
        if (step.Why != null)
        {
            lines.Add("    why: " + step.Why);
        }
        return lines;
    }
}
