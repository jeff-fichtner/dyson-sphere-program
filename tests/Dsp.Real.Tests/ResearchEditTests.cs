using System.Globalization;
using Dsp.Core.Saves;
using Dsp.Extract;

namespace Dsp.Real.Tests;

/// <summary>
/// Research done by an edit, held against the same research done by the game: every number must come
/// out as the game itself saved it.
/// </summary>
public class ResearchEditTests(ITestOutputHelper output)
{
    /// <summary>What no research raises: the matrices fed to labs, and what the settings a game was created with give.</summary>
    private static readonly string[] NotFromResearch = ["universeMatrixPointUploaded", "minimalPropertyMultiplier"];

    private readonly SaveProgressReader _reader = SaveProgressReader.For(Machine.Settings.Install, Machine.Fresh);
    private readonly SortedSet<int> _effects = [];
    private readonly List<string> _differences = [];
    private int _limitsSame;
    private int _limitsOther;

    [Fact]
    public void ResearchDoneByEdit_GivesWhatTheGameSavedLaterInThatPlaythrough()
    {
        var pairs = 0;
        foreach (var saves in Saves().GroupBy(h => (h.Galaxy!.CreatedAt, h.Galaxy.Seed)).Select(g => g.ToList()))
        {
            for (var i = 1; i < saves.Count; i++)
            {
                var (earlier, later) = (SaveCopy.Open(_reader, saves[i - 1].Path), SaveCopy.Open(_reader, saves[i].Path));
                var edits = ResearchBetween(earlier, later);
                if (edits.Count == 0 || !CameFrom(later, earlier))
                {
                    continue;
                }

                Do(edits, earlier);

                Compare(earlier, later, $"{saves[i - 1].Name} to {saves[i].Name}");
                CompareStationLimits(earlier, later, edits);
                var (made, saved) = (History(earlier), History(later));
                Assert.Equal(saved.Recipes.Order(), made.Recipes.Order());
                Assert.Equal(States(saved), States(made));
                // The later save also marks what the player saw and built in between; research marks only these.
                Assert.Empty(made.Features.Except(saved.Features));
                Assert.DoesNotContain(saved.Features.Except(made.Features), key => key is 1000100 or > 1600000 and < 1700000);
                pairs++;
            }
        }
        output.WriteLine($"{_limitsSame} station limits as the game saved them, {_limitsOther} not");
        Assert.True(_limitsOther * 10 <= _limitsSame, $"{_limitsOther} station limits differ from the game's, {_limitsSame} don't");
        Report(pairs);
    }

    /// <summary>Every game starts with the same numbers, so a save's own come from its research alone.</summary>
    [Fact]
    public void ResearchDoneByEditInAYoungSave_GivesTheNumbersOfEveryOtherSave()
    {
        var saves = Saves();
        var young = saves.MinBy(h => History(SaveCopy.Open(_reader, h.Path)).Research.Count(r => r.Unlocked))!;
        var compared = 0;
        foreach (var other in saves.Where(h => h.Path != young.Path))
        {
            var (copy, later) = (SaveCopy.Open(_reader, young.Path), SaveCopy.Open(_reader, other.Path));

            Do(ResearchBetween(copy, later), copy);

            Compare(copy, later, $"{young.Name} to {other.Name}");
            compared++;
        }
        Report(compared);
    }

    private static List<SaveHeader> Saves()
    {
        return Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv")
            .Select(SaveHeaderReader.Read)
            .Where(h => h.Complete)
            .OrderBy(h => h.PlayTime)
            .ToList();
    }

    private void Do(List<SaveEdit> edits, SaveCopy copy)
    {
        // What research gives as items needs room, and has nothing to do with the numbers.
        var inventory = copy.Part<StoragePart>(SavePartKind.Inventory);
        inventory.Slots = [.. inventory.Slots.Select(_ => new StorageSlot())];
        new SaveEditor(_reader, Machine.Fresh, Machine.NoGameCode).Change(copy, edits);
        _effects.UnionWith(edits.SelectMany(e => Machine.Fresh.TechsById[Id(e)].Effects).Select(e => e.Function));
    }

    private void Compare(SaveCopy made, SaveCopy saved, string name)
    {
        var numbers = SaveEditor.NumbersOf(made);
        // A save from an older build lacks the numbers the game added since.
        foreach (var (number, value) in SaveEditor.NumbersOf(saved).Where(n => !NotFromResearch.Contains(n.Key) && numbers.ContainsKey(n.Key)))
        {
            if (numbers[number] != value)
            {
                _differences.Add($"{name}: {number} is {numbers[number]} by edit and {value} in the game");
            }
        }
    }

    /// <summary>
    /// Counts the station slots whose limit is the one the game saved, after research that raises them.
    /// The player sets limits too, so a few differ.
    /// </summary>
    private void CompareStationLimits(SaveCopy made, SaveCopy saved, List<SaveEdit> edits)
    {
        if (!edits.Any(e => Machine.Fresh.TechsById[Id(e)].Effects.Any(x => x.Function is 30 or 31)))
        {
            return;
        }
        foreach (var planet in made.Map.Parts.Where(p => p.Kind == SavePartKind.Stations).Select(p => p.Planet))
        {
            var now = saved.Part<StationsPart>(SavePartKind.Stations, planet).Stations;
            foreach (var station in made.Part<StationsPart>(SavePartKind.Stations, planet).Stations.OfType<StationRecord>())
            {
                var slots = station.Slots.Zip(now[station.Id - 1]?.Slots ?? []).Where(s => s.First.Item != 0 && s.First.Item == s.Second.Item).ToList();
                _limitsSame += slots.Count(s => s.First.Limit == s.Second.Limit);
                _limitsOther += slots.Count(s => s.First.Limit != s.Second.Limit);
            }
        }
    }

    private void Report(int compared)
    {
        output.WriteLine($"{compared} compared, with the game's effects {string.Join(", ", _effects)}");
        Assert.True(_differences.Count == 0, string.Join(Environment.NewLine, _differences));
        Assert.True(compared > 0, "No saves here to compare");
    }

    /// <summary>The research to do in the earlier save to have what the later one has, each after what it needs.</summary>
    private static List<SaveEdit> ResearchBetween(SaveCopy earlier, SaveCopy later)
    {
        var before = History(earlier).Research.ToDictionary(r => r.Id);
        var left = History(later).Research
            .Where(r => before.ContainsKey(r.Id) && !before[r.Id].Unlocked && (r.Unlocked || r.Level > before[r.Id].Level))
            .Select(r => new SaveEdit
            {
                Kind = SaveEditKind.Research,
                Research = r.Id.ToString(CultureInfo.InvariantCulture),
                Level = r.Unlocked ? r.MaxLevel : r.Level - 1,
            })
            .ToList();
        var edits = new List<SaveEdit>();
        while (left.Count > 0)
        {
            var next = left.First(e => Before(Machine.Fresh.TechsById[Id(e)]).All(id => left.All(l => Id(l) != id)));
            edits.Add(next);
            left.Remove(next);
        }
        return edits;
    }

    private static IEnumerable<int> Before(Dsp.Core.Game.Tech tech)
    {
        return tech.PreTechs.Concat(tech.PreTechsImplicit);
    }

    /// <summary>Whether a save was played on from another, rather than from an older save of the same game.</summary>
    private static bool CameFrom(SaveCopy later, SaveCopy earlier)
    {
        var (now, then) = (History(later), History(earlier));
        var doneNow = now.Research.Where(r => r.Id != 0).ToDictionary(r => r.Id, r => r.UnlockedAt);
        return !then.Features.Except(now.Features).Any()
            && then.Research.Where(r => r.Id != 0 && r.Unlocked).All(r => doneNow.GetValueOrDefault(r.Id) == r.UnlockedAt);
    }

    private static HistoryPart History(SaveCopy copy)
    {
        return copy.Part<HistoryPart>(SavePartKind.History);
    }

    private static IEnumerable<(int, bool, int, int, long)> States(HistoryPart history)
    {
        return history.Research
            .Where(r => r.Id != 0)
            .Select(r => (r.Id, r.Unlocked, r.Level, r.MaxLevel, r.HashNeeded));
    }

    private static int Id(SaveEdit edit)
    {
        return int.Parse(edit.Research!, CultureInfo.InvariantCulture);
    }
}
