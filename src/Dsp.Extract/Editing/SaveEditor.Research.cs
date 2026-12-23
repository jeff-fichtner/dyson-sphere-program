using System.Globalization;
using Dsp.Core.Game;

namespace Dsp.Extract;

public sealed partial class SaveEditor
{
    /// <summary>The feature the game marks once any research is done.</summary>
    private const int ResearchFeature = 1000100;

    /// <summary>The recipe that comes with the logistics slots beside the inventory.</summary>
    private const int LogisticsDistributorRecipe = 122;

    private const int QueueBeforeTheEnd = 8;

    private void DoResearch(SaveCopy copy, SaveEdit edit, List<SaveChange> changes)
    {
        var history = copy.Part<HistoryPart>(SavePartKind.History);
        var named = FindResearch(Need(edit.Research, "research", edit.Kind));
        var tech = edit.Level is int wanted
            ? named.FirstOrDefault(t => t.MaxLevel >= wanted) ?? named[^1]
            : named.FirstOrDefault(t => !StateOf(history, t).Unlocked) ?? named[^1];
        var state = StateOf(history, tech);
        if (state.Unlocked)
        {
            throw new InvalidOperationException($"{Title(tech, state.Level)} is done already");
        }
        // Research without levels is counted from 0 in the save, and is at 1 once done for everyone else.
        var level = edit.Level is null || (state.MaxLevel == 0 && edit.Level == 1) ? state.Level : edit.Level.Value;
        if (level < state.Level || level > state.MaxLevel)
        {
            throw new ArgumentException(level < state.Level
                ? $"{tech.Name} has level {state.Level - 1} done already; research can't be undone, as what it raised can't be told apart from what else did"
                : $"{tech.Name} ends at level {Math.Max(state.MaxLevel, 1)}, so level {level} can't be done");
        }
        var missing = MissingBefore(history, tech, []);
        if (missing.Count > 0)
        {
            throw new InvalidOperationException($"{Title(tech, state.Level)} needs {string.Join(", ", missing.Select(t => Title(t, t.Level)))} first; add an edit for each before it");
        }

        var numbers = NumbersOf(copy);
        var from = LevelDone(state);
        while (!state.Unlocked && state.Level <= level)
        {
            DoLevel(copy, history, tech, state, changes);
        }
        changes.Add(new SaveChange("research", tech.Name, from, LevelDone(state)));
        foreach (var (name, value) in NumbersOf(copy))
        {
            if (numbers[name] != value)
            {
                changes.Add(new SaveChange("research effects", name, numbers[name], value));
            }
        }
        SettleQueue(history, changes);
    }

    /// <summary>The last level done, or 0 for none; research without levels is at 1 once done.</summary>
    private static int LevelDone(ResearchRecord state)
    {
        return state.Unlocked ? Math.Max(state.MaxLevel, 1) : Math.Max(state.Level - 1, 0);
    }

    /// <summary>One level, as the game does it: the state moves on, then everything the research gives is given.</summary>
    private void DoLevel(SaveCopy copy, HistoryPart history, Tech tech, ResearchRecord state, List<SaveChange> changes)
    {
        var level = state.Level;
        if (state.Level >= state.MaxLevel)
        {
            state.Level = state.MaxLevel;
            state.HashDone = state.HashNeeded;
            state.Unlocked = true;
            state.UnlockedAt = copy.Progress.GameTick;
            foreach (var recipe in tech.UnlockRecipes)
            {
                UnlockRecipe(copy, history, recipe, changes);
            }
        }
        else
        {
            state.Level++;
            state.HashDone = 0;
            state.HashNeeded = tech.HashAt(state.Level);
        }
        var effects = new ResearchEffects(copy, history, data, changes);
        foreach (var effect in tech.Effects)
        {
            effects.Apply(tech.Name, effect, level);
        }
        foreach (var award in tech.Awards)
        {
            Give(copy, award.Item, award.Count, points: 0, $"what {tech.Name} gives", changes);
        }
        if (!history.Features.Contains(ResearchFeature))
        {
            history.Features = [.. history.Features, ResearchFeature];
        }
    }

    private void UnlockRecipe(SaveCopy copy, HistoryPart history, int recipe, List<SaveChange> changes)
    {
        if (!history.Recipes.Contains(recipe))
        {
            history.Recipes = [.. history.Recipes, recipe];
            changes.Add(new SaveChange("recipes", data.RecipeName(recipe), "locked", "unlocked"));
        }
        if (recipe == LogisticsDistributorRecipe)
        {
            copy.Part<LogisticsPackagePart>(SavePartKind.LogisticsPackage).Unlocked = true;
        }
    }

    /// <summary>Puts items in the inventory that the game would give the player there and then.</summary>
    private void Give(SaveCopy copy, int itemId, long count, long points, string why, List<SaveChange> changes)
    {
        var item = data.ItemsById[itemId];
        if (item.Id == Soil)
        {
            var soil = copy.Part<SoilPart>(SavePartKind.Soil);
            changes.Add(new SaveChange("player", $"{item.Name} ({why})", soil.Amount, soil.Amount + count));
            soil.Amount += count;
            return;
        }
        var inventory = copy.Part<StoragePart>(SavePartKind.Inventory);
        var had = CountIn(inventory, itemId);
        Put(inventory, item, count, points, $"The inventory, which gets {why},", blocked: 0);
        changes.Add(new SaveChange("inventory", $"{item.Name} ({why})", had, had + count));
    }

    private void SetQueue(SaveCopy copy, SaveEdit edit, List<SaveChange> changes)
    {
        var history = copy.Part<HistoryPart>(SavePartKind.History);
        var room = history.Upgrades["missionAccomplished"] != 0 ? history.Queue.Length : QueueBeforeTheEnd;
        var wanted = Need(edit.Queue, "queue", edit.Kind);
        if (wanted.Count > room)
        {
            throw new ArgumentException($"The queue has room for {room} research, not {wanted.Count}");
        }
        var queued = new List<Tech>();
        foreach (var name in wanted)
        {
            var tech = FindResearch(name).FirstOrDefault(t =>
            {
                var state = StateOf(history, t);
                return !state.Unlocked && state.Level + queued.Count(q => q.Id == t.Id) <= state.MaxLevel;
            }) ?? throw new InvalidOperationException($"{name} has nothing left to research where the queue has it");
            var missing = MissingBefore(history, tech, queued);
            if (missing.Count > 0)
            {
                throw new InvalidOperationException($"{Title(tech, tech.Level)} needs {string.Join(", ", missing.Select(t => Title(t, t.Level)))} done or before it in the queue");
            }
            queued.Add(tech);
        }
        var old = QueueNames(history);
        Replace(history, [.. queued.Select(t => t.Id), .. new int[history.Queue.Length - queued.Count]]);
        changes.Add(new SaveChange("research", "queue", old, QueueNames(history)));
    }

    /// <summary>Puts a queue in place with its first under way, unless research is paused: then it stays paused.</summary>
    private static void Replace(HistoryPart history, int[] queue)
    {
        var paused = history.CurrentResearch == 0 && history.Queue[0] != 0;
        history.Queue = queue;
        history.CurrentResearch = paused ? 0 : queue[0];
    }

    /// <summary>Takes research out of the queue that has no level left for its place there, as the game does when it is done.</summary>
    private void SettleQueue(HistoryPart history, List<SaveChange> changes)
    {
        var kept = new List<int>();
        foreach (var id in history.Queue.Where(id => id != 0))
        {
            var state = history.Research.FirstOrDefault(r => r.Id == id);
            if (state is not null && !state.Unlocked && state.Level + kept.Count(k => k == id) <= state.MaxLevel)
            {
                kept.Add(id);
            }
        }
        int[] queue = [.. kept, .. new int[history.Queue.Length - kept.Count]];
        if (queue.AsSpan().SequenceEqual(history.Queue))
        {
            return;
        }
        var old = QueueNames(history);
        Replace(history, queue);
        changes.Add(new SaveChange("research", "queue", old, QueueNames(history)));
    }

    private string[] QueueNames(HistoryPart history)
    {
        return [.. history.Queue.Where(id => id != 0).Select(id => data.TechsById.TryGetValue(id, out var tech) ? Title(tech, StateOf(history, tech).Level) : $"[research {id}]")];
    }

    /// <summary>The research before one that is neither done nor queued ahead of it, by the game's own rule.</summary>
    private List<Tech> MissingBefore(HistoryPart history, Tech tech, IReadOnlyCollection<Tech> queued)
    {
        return tech.PreTechs
            .Concat(tech.PreTechsImplicit)
            .Distinct()
            .Select(id => data.TechsById[id])
            .Where(before =>
            {
                var state = StateOf(history, before);
                if (state.Unlocked && (!tech.PreTechsMax || state.Level == state.MaxLevel))
                {
                    return false;
                }
                var ahead = queued.Count(t => t.Id == before.Id);
                return tech.PreTechsMax ? ahead - 1 + state.Level < state.MaxLevel : ahead == 0;
            })
            .ToList();
    }

    private static ResearchRecord StateOf(HistoryPart history, Tech tech)
    {
        return history.Research.FirstOrDefault(r => r.Id == tech.Id)
            ?? throw new InvalidOperationException($"The save holds no state for {tech.Name}: it is from before the game had it. Load the save in the game and save it again first");
    }

    /// <summary>
    /// The research an id or a name means, lowest level first: the game gives the levels of one upgrade
    /// to several researches of the same name.
    /// </summary>
    private List<Tech> FindResearch(string nameOrId)
    {
        var byId = int.TryParse(nameOrId, CultureInfo.InvariantCulture, out var id);
        var found = data.Techs
            .Where(t => t is { Published: true, Obsolete: false } && (byId ? t.Id == id : string.Equals(t.Name, nameOrId.Trim(), StringComparison.OrdinalIgnoreCase)))
            .OrderBy(t => t.Level)
            .ToList();
        return found.Count > 0 ? found : throw new KeyNotFoundException($"The game offers no research \"{nameOrId}\"");
    }

    /// <summary>A research's name, with the level meant when it has more than one.</summary>
    internal static string Title(Tech tech, int level)
    {
        return tech.MaxLevel > 1 ? $"{tech.Name} level {level}" : tech.Name;
    }

    /// <summary>Every number research can raise, by name, to tell what a research changed.</summary>
    internal static Dictionary<string, double> NumbersOf(SaveCopy copy)
    {
        var history = copy.Part<HistoryPart>(SavePartKind.History);
        var mecha = copy.Part<MechaPart>(SavePartKind.Mecha);
        var package = copy.Part<LogisticsPackagePart>(SavePartKind.LogisticsPackage);
        return new Dictionary<string, double>(history.Upgrades.Values)
        {
            ["inventorySlots"] = copy.Part<StoragePart>(SavePartKind.Inventory).Slots.Count,
            ["logisticsSlotColumns"] = package.Columns,
            ["logisticsSlotStacks"] = package.StackMultiplier,
            ["mechaCoreEnergyCap"] = mecha.CoreEnergyCap,
            ["mechaCoreLevel"] = mecha.CoreLevel,
            ["mechaReactorPower"] = mecha.ReactorPower,
            ["mechaThrusterLevel"] = mecha.ThrusterLevel,
            ["mechaReplicateSpeed"] = mecha.ReplicateSpeed,
            ["mechaWalkSpeed"] = mecha.WalkSpeed,
            ["mechaMaxSailSpeed"] = mecha.MaxSailSpeed,
            ["mechaMaxWarpSpeed"] = mecha.MaxWarpSpeed,
            ["constructionDrones"] = mecha.Drones,
            ["mechaHitPointsUpgrade"] = mecha.HitPointsUpgrade,
            ["mechaShield"] = mecha.ShieldUnlocked ? 1 : 0,
            ["mechaShieldRadius"] = mecha.ShieldRadius,
            ["mechaShieldCapacity"] = mecha.ShieldCapacity,
            ["mechaShieldBurst"] = mecha.ShieldBurstUnlocked ? 1 : 0,
            ["mechaLaserRange"] = mecha.LaserLocalRange,
            ["mechaLaserDamage"] = mecha.LaserLocalDamage,
            ["mechaGroundFleets"] = mecha.Ground.Fleets,
            ["mechaSpaceFleets"] = mecha.Space.Fleets,
        };
    }
}
