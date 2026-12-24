using System.Security.Cryptography;
using Dsp.Core.Saves;
using Dsp.Extract;

namespace Dsp.Real.Tests;

/// <summary>Every save on this machine, written back with nothing changed, and held to the checks an edit is held to.</summary>
public class SaveCopyTests(ITestOutputHelper output)
{
    [Fact]
    public void EveryReadableSave_WrittenBackUnchanged_IsTheSameFile()
    {
        var reader = SaveProgressReader.For(Machine.Settings.Install, Machine.Fresh);
        var checks = new SaveChecks(Machine.Fresh);
        var (same, cutOff) = (0, 0);
        foreach (var path in Directory.EnumerateFiles(Machine.Settings.Saves, "*.dsv").Order(StringComparer.Ordinal))
        {
            var file = Path.GetFileName(path);
            if (!SaveHeaderReader.Read(path).Complete)
            {
                output.WriteLine($"{file}: cut off, so it can't be read in full");
                cutOff++;
                continue;
            }
            var copy = SaveCopy.Open(reader, path);
            foreach (var part in copy.Map.Parts)
            {
                copy.Part<ISaveRecord>(part.Kind, part.Planet);
            }
            var target = Path.Combine(Machine.Settings.EditedSaves, $"unchanged-{Guid.NewGuid():N}.dsv");
            try
            {
                Assert.Empty(copy.Write(target));
                Assert.True(Hash(path).SequenceEqual(Hash(target)), $"{file} isn't the same when it is written back");
            }
            finally
            {
                File.Delete(target);
            }
            var planets = copy.Map.Parts.Select(p => p.Planet).Where(p => p != 0).Distinct();
            var problems = checks.Disagreements(copy, planets).ToList();
            output.WriteLine($"{file}: the same, {copy.Map.Parts.Count} parts, {new FileInfo(path).Length:N0} bytes, {problems.Count} disagreements {string.Join(" | ", problems.Take(4))}");
            same++;
        }
        output.WriteLine($"{same} saves the same when written back, {cutOff} cut off");
        Assert.True(same > 0);
    }

    /// <summary>Breaks one thing at a time in a save's opened parts, where the checks have to find it.</summary>
    [Fact]
    public void EveryCheck_FindsTheDisagreementItIsFor()
    {
        var reader = SaveProgressReader.For(Machine.Settings.Install, Machine.Fresh);
        var checks = new SaveChecks(Machine.Fresh);
        var planet = reader.Read(Machine.SaveWithEveryKind, withFactories: true).Built!.MaxBy(f => f.Machines.Count(m => m.RecipeId > 0))!.PlanetId;
        (string Expected, Action<SaveCopy> Break)[] cases =
        [
            ("the planet around them", c => c.Part<PlayerPlacePart>(SavePartKind.PlayerPlace).LocalPlanet++),
            ("of the inventory holds", c => c.Part<StoragePart>(SavePartKind.Inventory).Slots[0] = new StorageSlot { Count = 5 }),
            ("is under way but the queue", c => { var h = c.Part<HistoryPart>(SavePartKind.History); h.Queue[0] = 1001; h.CurrentResearch = 1002; }),
            ("has a gap", c => { var h = c.Part<HistoryPart>(SavePartKind.History); h.Queue[0] = 0; h.Queue[1] = 1002; }),
            ("is in the queue and done", c => { var h = c.Part<HistoryPart>(SavePartKind.History); h.Queue[0] = h.Research.First(r => r.Unlocked).Id; }),
            ("is done at level", c => c.Part<HistoryPart>(SavePartKind.History).Research.First(r => r.Unlocked).Level--),
            ("isn't unlocked", c => c.Part<HistoryPart>(SavePartKind.History).Recipes = []),
            ("has id", c => Entities(c).Entities.Last(e => e.Id != 0).Id++),
            ("aren't the ones no", c => Entities(c).FreeIds = [.. Entities(c).FreeIds, 1]),
            ("in the lookup of places", c => Entities(c).Entities.First(e => e.Id != 0).HashAddress ^= 1 << 22),
            ("which isn't connected back", c => { var e = Entities(c).Entities.First(e => e.Id != 0 && e.Connections.Any(x => x != 0)); e.Connections[Array.FindIndex(e.Connections, x => x != 0)] = 0; }),
            ("holds 0", c => c.Part<VeinsPart>(SavePartKind.Veins, planet).Records.First(v => v.Id != 0).Amount = 0),
            ("but its sign shows", c => Running(c).Recipe++),
            ("doesn't hold what its recipe", c => Running(c).Served = []),
            ("don't name each other", c => Running(c).Entity = 0),
            ("filters", c => c.Part<SortersPart>(SavePartKind.Sorters, planet).Records.First(s => s.Id != 0).Filter++),
        ];

        foreach (var (expected, breakIt) in cases)
        {
            var copy = SaveCopy.Open(reader, Machine.SaveWithEveryKind);
            Assert.Empty(checks.Disagreements(copy, [planet]));

            breakIt(copy);

            Assert.Contains(checks.Disagreements(copy, [planet]), d => d.Contains(expected, StringComparison.Ordinal));
        }

        EntitiesPart Entities(SaveCopy copy) => copy.Part<EntitiesPart>(SavePartKind.Entities, planet);
        AssemblerRecord Running(SaveCopy copy) => copy.Part<AssemblersPart>(SavePartKind.Assemblers, planet).Records.First(m => m.Recipe > 0);
    }

    private static byte[] Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return SHA256.HashData(stream);
    }
}
