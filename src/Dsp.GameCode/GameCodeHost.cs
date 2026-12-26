using Dsp.Extract;

namespace Dsp.GameCode;

/// <summary>The game's own code at work on saves, outside the game. It holds one game at a time.</summary>
public sealed class GameCodeHost : IGameCode
{
    private readonly Lock _gate = new();
    private readonly GameAssets _assets;

    public GameCodeHost(string install)
    {
        _assets = new GameAssets(install);
        SpeakEnglish(Path.Combine(install, "Locale"));
        GameTables.Load(_assets);
        _assets.Close();
        UnityLog.Take();
    }

    public IReadOnlyList<SaveChange> Rewrite(string source, string target, IReadOnlyList<GameEdit> edits)
    {
        lock (_gate)
        {
            UnityLog.Take();
            try
            {
                var game = LoadedGame.Open(source);
                RefuseErrors("load the save");
                var changes = new List<SaveChange>();
                foreach (var edit in edits)
                {
                    MakeOrRefuse(game.Data, edit, changes);
                    RefuseErrors("make the edit");
                }
                game.Write(target);
                RefuseErrors("write the save");
                return changes;
            }
            finally
            {
                _assets.Close();
            }
        }
    }

    /// <summary>The refusals made here say what to do; anything else is the game's code stopping half-way, which leaves nothing to trust.</summary>
    private static void MakeOrRefuse(GameData game, GameEdit edit, List<SaveChange> changes)
    {
        try
        {
            var had = Carried(game.mainPlayer);
            Make(game, edit, changes);
            changes.AddRange(TakenOrGiven(had, Carried(game.mainPlayer)));
        }
        catch (Exception e) when (e is not (InvalidOperationException or ArgumentException or KeyNotFoundException))
        {
            throw new InvalidOperationException($"The game's code stopped in {e.TargetSite?.DeclaringType?.Name}.{e.TargetSite?.Name} ({e.Message}), so nothing was written", e);
        }
    }

    /// <summary>Building takes the items of what is only planned, taking down gives items back, and levelling the ground yields or costs soil.</summary>
    private static IEnumerable<SaveChange> TakenOrGiven(Dictionary<(string Where, string What), long> had, Dictionary<(string Where, string What), long> has)
    {
        foreach (var thing in had.Keys.Union(has.Keys))
        {
            var (old, now) = (had.GetValueOrDefault(thing), has.GetValueOrDefault(thing));
            if (old != now)
            {
                yield return new SaveChange(thing.Where, thing.What, old, now);
            }
        }
    }

    private static Dictionary<(string Where, string What), long> Carried(Player player)
    {
        var carried = new Dictionary<(string Where, string What), long> { [("player", "Soil Pile")] = player.sandCount };
        Count("inventory", player.package.grids.Select(g => (g.itemId, g.count)));
        Count("logistics", player.deliveryPackage.grids.Select(g => (g.itemId, g.count)));
        return carried;

        void Count(string where, IEnumerable<(int Item, int Count)> slots)
        {
            foreach (var (item, count) in slots.Where(s => s.Item > 0))
            {
                var thing = (where, LDB.items.Select(item).name);
                carried[thing] = carried.GetValueOrDefault(thing) + count;
            }
        }
    }

    private static void Make(GameData game, GameEdit edit, List<SaveChange> changes)
    {
        var planet = game.galaxy.PlanetById(edit.Planet)
            ?? throw new KeyNotFoundException($"There is no planet {edit.Planet} in this save (star number × 100 + planet number)");
        switch (edit)
        {
            case MovePlayer move:
                PlayerMove.Make(game, planet, move, changes);
                break;
            case RemoveBuildings when planet.factory is null:
                throw new KeyNotFoundException($"Nothing stands on planet {edit.Planet}");
            case RemoveBuildings remove:
                using (var ground = new PlanetUnderfoot(game, planet))
                {
                    BuildingEdits.Remove(ground, remove, changes);
                }
                break;
            case AddBlueprint add:
                using (var ground = new PlanetUnderfoot(game, planet))
                {
                    BuildingEdits.Add(ground, add, changes);
                }
                break;
            case AddBuilding add:
                using (var ground = new PlanetUnderfoot(game, planet))
                {
                    BuildingEdits.Add(ground, add, changes);
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(edit), edit, "Not an edit the game's code makes");
        }
    }

    /// <summary>The names the game gives its things, which it looks up as its tables load.</summary>
    private static void SpeakEnglish(string locale)
    {
        const int English = 1033;
        Localization.CurrentLanguageLCID = English;
        if (!Localization.Load(locale))
        {
            throw new InvalidDataException($"The game's names couldn't be read from {locale}");
        }
    }

    /// <summary>The game's code goes on after most of its errors. Here one means the outcome can't be trusted.</summary>
    private static void RefuseErrors(string what)
    {
        var errors = UnityLog.Take();
        if (errors.Count > 0)
        {
            throw new InvalidOperationException($"The game's code couldn't {what} without errors, so nothing was written: {string.Join("; ", errors.Distinct().Take(3))}");
        }
    }
}
