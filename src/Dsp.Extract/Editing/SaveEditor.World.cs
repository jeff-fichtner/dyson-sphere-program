using System.Text.Json;
using Dsp.Core.Game;

namespace Dsp.Extract;

public sealed partial class SaveEditor
{
    /// <summary>Whether the game's own code makes the edit, as it reaches into parts of the save only the game keeps in step.</summary>
    private static bool IsMadeByTheGame(SaveEdit edit)
    {
        return edit.Kind is SaveEditKind.Move or SaveEditKind.Add or SaveEditKind.Remove;
    }

    /// <summary>
    /// Has the game's code make the edits on a copy of the save, and make another copy with nothing
    /// changed. The two are compared, so that what the game writes in its own way when it saves
    /// doesn't hide what an edit reached that it shouldn't have.
    /// </summary>
    private Stage MakeByTheGame(string source, string target, IReadOnlyList<SaveEdit> edits)
    {
        var wanted = edits.Select(e => ForTheGame(source, e)).ToList();
        var unedited = target + ".unedited";
        RefuseTaken(unedited);
        try
        {
            var game = gameCode();
            game.Rewrite(source, unedited, []);
            RefuseLost(source, unedited);
            var changes = game.Rewrite(source, target, wanted);
            var before = SaveCopy.Open(reader, unedited);
            var after = SaveCopy.Open(reader, target);
            var (changed, compared) = new WorldComparison(before, after).Compare(wanted);
            var checks = Check(before, after, changed);
            return new Stage(changes, [.. changed.Select(c => c.Name)], compared, [.. checks, "the player, the research, the veins and the buildings are the same after the game's code has read and written them", "everything the edits have no part in is as the game itself would save it"]);
        }
        finally
        {
            File.Delete(unedited);
        }
    }

    /// <summary>
    /// Both copies come from the game's code, so comparing them can't show something it lost on the
    /// way: what the save holds is read from it and from the unedited copy, and has to be the same.
    /// Left out is what the game works out anew when it loads: a technology's last level and cost come
    /// from its own tables, and vein groups close up where one has run out.
    /// </summary>
    private void RefuseLost(string source, string unedited)
    {
        var inspector = new SaveInspector(reader, data);
        var (from, to) = (SaveCopy.Open(reader, source), SaveCopy.Open(reader, unedited));
        var had = inspector.Save(from);
        RefuseUnlike("the player, what they carry, the research or how much is built", OfTheSave(had), OfTheSave(inspector.Save(to)));
        RefuseForgotten(from.Part<HistoryPart>(SavePartKind.History), to.Part<HistoryPart>(SavePartKind.History));
        foreach (var planet in had.Planets.Select(p => p.Planet))
        {
            RefuseUnlike($"the veins of planet {planet}", OfTheSave(inspector.Veins(from, planet)), OfTheSave(inspector.Veins(to, planet)));
            RefuseUnlike($"the buildings of planet {planet}", inspector.Buildings(from, planet, null, null), inspector.Buildings(to, planet, null, null));
        }
    }

    /// <summary>The game drops a technology its own tables don't know, and adds the ones it has that the save lacks. Technology 0 stands for none.</summary>
    private void RefuseForgotten(HistoryPart had, HistoryPart has)
    {
        var research = had.Research.Where(r => r.Id != 0).Select(State).Except(has.Research.Select(State)).Select(r => data.TechsById.TryGetValue(r.Id, out var tech) ? tech.Name : $"technology {r.Id}");
        var recipes = had.Recipes.Except(has.Recipes).Select(r => $"recipe {data.RecipeName(r)}");
        var forgotten = research.Concat(recipes).ToList();
        if (forgotten.Count > 0)
        {
            throw new InvalidOperationException($"The game's code doesn't give back the research as the save has it ({string.Join(", ", forgotten)}), so the save wasn't written");
        }

        static (int Id, bool Unlocked, int Level, long HashDone) State(ResearchRecord r)
        {
            return (r.Id, r.Unlocked, r.Level, r.HashDone);
        }
    }

    private static SaveView OfTheSave(SaveView view)
    {
        return view with
        {
            Queue = [.. view.Queue.Select(r => r with { LastLevel = 0, HashNeeded = 0 })],
            ResearchStarted = [.. view.ResearchStarted.Select(r => r with { LastLevel = 0, HashNeeded = 0 })],
        };
    }

    private static List<VeinGroupView> OfTheSave(IReadOnlyList<VeinGroupView> veins)
    {
        return [.. veins.Select(v => v with { VeinGroup = 0 })];
    }

    /// <summary>The edits still to be made, with the vein groups they name under the numbers the game has given them in the new file.</summary>
    private List<SaveEdit> Renumbered(IReadOnlyList<SaveEdit> edits, string before, string after)
    {
        if (edits.All(e => e.VeinGroup is null))
        {
            return [.. edits];
        }
        var (old, now) = (SaveCopy.Open(reader, before), SaveCopy.Open(reader, after));
        return [.. edits.Select(e => e is { VeinGroup: int number, Planet: int planet } ? e with { VeinGroup = Number(planet, number) } : e)];

        int Number(int planet, int number)
        {
            if (old.Map.Parts.All(p => p.Kind != SavePartKind.Veins || p.Planet != planet))
            {
                return number;
            }
            var veins = old.Part<VeinsPart>(SavePartKind.Veins, planet).Records.Where(v => v.Id != 0 && v.Group == number).Select(v => v.Id).ToHashSet();
            if (veins.Count == 0)
            {
                throw NoVeinGroup(planet, number);
            }
            return now.Part<VeinsPart>(SavePartKind.Veins, planet).Records.FirstOrDefault(v => veins.Contains(v.Id))?.Group
                ?? throw new KeyNotFoundException($"Vein group {number} on planet {planet} is gone after the edits before this one");
        }
    }

    private static void RefuseUnlike(string what, object had, object has)
    {
        if (JsonSerializer.Serialize(had) != JsonSerializer.Serialize(has))
        {
            throw new InvalidOperationException($"The game's code doesn't give back {what} as the save has it, so the save wasn't written");
        }
    }

    private GameEdit ForTheGame(string source, SaveEdit edit)
    {
        RefuseUnused(edit);
        var planet = Need(edit.Planet, "planet", edit.Kind);
        switch (edit.Kind)
        {
            case SaveEditKind.Move:
                return new MovePlayer(planet, edit.Latitude, edit.Longitude);
            case SaveEditKind.Remove:
                var buildings = Need(edit.BuildingIds, "building ids", edit.Kind);
                return buildings.Count == 0
                    ? throw new ArgumentException("A Remove edit needs at least one building id")
                    : new RemoveBuildings(planet, [.. buildings.Distinct()], edit.Discard ?? false);
            default:
                return ForAdding(source, planet, edit);
        }
    }

    private GameEdit ForAdding(string source, int planet, SaveEdit edit)
    {
        var place = new BuildPlace(Need(edit.Latitude, "latitude", edit.Kind), Need(edit.Longitude, "longitude", edit.Kind), edit.Within ?? 0);
        var planned = edit.Planned ?? false;
        if (edit.Blueprint is not null)
        {
            var turns = edit.Turns ?? 0;
            return turns is < 0 or > 3
                ? throw new ArgumentException($"A blueprint is turned by 0 to 3 quarter turns, not {turns}")
                : new AddBlueprint(planet, place, edit.Blueprint, turns, planned);
        }
        var item = data.FindItem(edit.Item ?? throw new ArgumentException("An Add edit needs a building's item, or a blueprint"));
        var recipe = edit.Recipe is null || IsNone(edit.Recipe) ? null : data.FindRecipe(edit.Recipe);
        if (recipe is not null)
        {
            RefuseRecipe(source, item, recipe);
        }
        return new AddBuilding(planet, place, item.Id, recipe?.Id ?? 0, edit.Yaw ?? 0, planned);
    }

    private void RefuseRecipe(string source, Item item, Recipe recipe)
    {
        var building = data.BuildingsByModel.Values.FirstOrDefault(b => b.ItemId == item.Id && (b.Assembler is not null || b.Lab is not null))
            ?? throw new InvalidOperationException($"{item.Name} runs no recipe that can be set");
        var makes = building.Assembler?.RecipeType ?? RecipeType.Research;
        if (recipe.Type != makes)
        {
            throw new InvalidOperationException($"{item.Name} runs {makes} recipes, and {recipe.Name} is a {recipe.Type} recipe");
        }
        RefuseLocked(SaveCopy.Open(reader, source).Part<HistoryPart>(SavePartKind.History), recipe);
    }

    private void RefuseLocked(HistoryPart history, Recipe recipe)
    {
        if (!history.Recipes.Contains(recipe.Id))
        {
            throw new InvalidOperationException($"{recipe.Name} isn't unlocked in this save{(recipe.UnlockedBy is int tech ? $"; {data.TechsById[tech].Name} unlocks it" : "")}");
        }
    }
}
