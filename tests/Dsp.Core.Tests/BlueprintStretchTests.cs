using Dsp.Core.Blueprints;
using Dsp.Core.Builder;

namespace Dsp.Core.Tests;

public class BlueprintStretchTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 2, 0, 0, DateTimeKind.Local);

    private static StretchResult Stretch(string file, int machines, string? name = null)
    {
        return BlueprintStretch.Stretch(Fixtures.Library(file), Fixtures.Data, machines, name, Now);
    }

    private static int Count(Blueprint bp, string item)
    {
        var id = Fixtures.Data.FindItem(item).Id;
        return bp.Buildings.Count(b => b.ItemId == id);
    }

    [Fact]
    public void Assembler2_StretchedTo4_HasFourMachinesWithTheirSorters_AndLongerBelts()
    {
        var result = Stretch("Assembler 2.txt", 4);

        Assert.Empty(result.Refusals);
        var bp = result.Blueprint!;
        Assert.Equal(4, Count(bp, "Assembling Machine Mk.I"));
        Assert.Equal(12, Count(bp, "Sorter Mk.II"));
        // Three belt rows of 7, 7 and 8 cells, each 8 cells longer.
        Assert.Equal(46, Count(bp, "Conveyor Belt Mk.I"));
        Assert.Equal(16, bp.Areas[0].Width);
        Assert.Equal(16, bp.DragBoxSizeX);
        Assert.Equal(8, bp.CursorOffsetX);
    }

    [Fact]
    public void AddedMachines_GetTheLastMachinesSortersOnTheSameSlots_Shifted()
    {
        var source = Fixtures.Library("Assembler 2.txt");
        var bp = Stretch("Assembler 2.txt", 4).Blueprint!;

        var lastOriginal = source.Buildings.Where(b => b.ItemId == 2303).MaxBy(b => b.X)!;
        var template = Attached(source, lastOriginal).OrderBy(s => (s.X, s.Y)).ToList();
        foreach (var machine in bp.Buildings.Where(b => b.ItemId == 2303 && b.X > lastOriginal.X))
        {
            var dx = machine.X - lastOriginal.X;
            var copies = Attached(bp, machine).OrderBy(s => (s.X, s.Y)).ToList();
            Assert.Equal(template.Count, copies.Count);
            foreach (var (t, c) in template.Zip(copies))
            {
                Assert.Equal(t.X + dx, c.X, 3);
                Assert.Equal(t.Y, c.Y, 3);
                Assert.Equal(t.X2 + dx, c.X2, 3);
                Assert.Equal((t.OutputToSlot, t.InputFromSlot, t.OutputOffset, t.InputOffset), (c.OutputToSlot, c.InputFromSlot, c.OutputOffset, c.InputOffset));
                Assert.Equal(t.Parameters, c.Parameters);
            }
        }
    }

    [Fact]
    public void EverySorter_LinksToABeltAtTheSamePlaceRelativeToIt()
    {
        var source = Fixtures.Library("Assembler 2.txt");
        var bp = Stretch("Assembler 2.txt", 6).Blueprint!;
        var byIndex = bp.Buildings.ToDictionary(b => b.Index);

        foreach (var sorter in bp.Buildings.Where(b => BlueprintBuilding.HasTwoEnds(b.ItemId)))
        {
            var ends = new[] { sorter.InputObjIndex, sorter.OutputObjIndex }.Select(i => byIndex[i]).ToList();
            Assert.Single(ends, e => e.ItemId == 2303);
            var belt = Assert.Single(ends, e => e.ItemId == 2001);
            Assert.True(MathF.Abs(belt.X - sorter.X) <= 1.01f || MathF.Abs(belt.X - sorter.X2) <= 1.01f);
        }
    }

    [Fact]
    public void BeltRows_StayOneUnbrokenChainEach()
    {
        var bp = Stretch("Assembler 2.txt", 5).Blueprint!;
        var byIndex = bp.Buildings.ToDictionary(b => b.Index);
        var belts = bp.Buildings.Where(b => b.ItemId == 2001).ToList();

        foreach (var row in belts.GroupBy(b => MathF.Round(b.Y, 2)))
        {
            var heads = row.Where(b => !row.Any(o => o.OutputObjIndex == b.Index)).ToList();
            var head = Assert.Single(heads);
            var walked = 1;
            for (var b = head; b.OutputObjIndex >= 0; b = byIndex[b.OutputObjIndex])
            {
                Assert.Equal(1, MathF.Abs(byIndex[b.OutputObjIndex].X - b.X), 3);
                walked++;
            }
            Assert.Equal(row.Count(), walked);
        }
    }

    [Fact]
    public void TheStretchedBlueprint_MakesProportionallyMore()
    {
        var two = Stretch("Assembler 2.txt", 2).Blueprint!;
        var retargeted = BlueprintRetarget.Retarget(two, Fixtures.Data, new RetargetRequest { RecipeId = Fixtures.Data.FindRecipe("Gear").Id }, Now).Blueprint!;
        var six = BlueprintStretch.Stretch(retargeted, Fixtures.Data, 6, null, Now);

        Assert.Equal(6 * 45, six.Report!.Outputs.Single(o => o.Item == "Gear").PerMinute);
    }

    [Fact]
    public void AShorterRow_DropsTheMachinesAndTheirSorters()
    {
        var result = Stretch("Assembler 2.txt", 1);

        var bp = result.Blueprint!;
        Assert.Equal(1, Count(bp, "Assembling Machine Mk.I"));
        Assert.Equal(3, Count(bp, "Sorter Mk.II"));
        Assert.Equal(22 - 12, Count(bp, "Conveyor Belt Mk.I"));
    }

    [Fact]
    public void PowerPoles_RepeatWithTheOriginalLength()
    {
        var source = Fixtures.Library("Magnet 180 mk3.txt");
        var smelters = source.Buildings.Where(b => b.ItemId == Fixtures.Data.FindItem("Arc Smelter").Id).ToList();
        var perRow = smelters.Count / smelters.Select(s => MathF.Round(s.Y, 2)).Distinct().Count();

        var result = BlueprintStretch.Stretch(source, Fixtures.Data, perRow * 2, null, Now);

        Assert.Empty(result.Refusals);
        Assert.Equal(smelters.Count * 2, Count(result.Blueprint!, "Arc Smelter"));
        Assert.Equal(Count(source, "Tesla Tower") * 2, Count(result.Blueprint!, "Tesla Tower"));
    }

    [Fact]
    public void GroupedRows_KeepTheirGroupsAndGaps()
    {
        var source = Fixtures.Library("Iron Ingot 360.txt");
        var smelter = Fixtures.Data.FindItem("Arc Smelter").Id;
        var originalColumns = source.Buildings.Where(b => b.ItemId == smelter).Select(b => MathF.Round(b.X, 2)).Distinct().Order().ToList();

        var result = BlueprintStretch.Stretch(source, Fixtures.Data, 9, null, Now);

        Assert.Empty(result.Refusals);
        Assert.Contains("in groups of 3", result.Changes[0], StringComparison.Ordinal);
        var x0 = originalColumns[0];
        var expected = Enumerable.Range(0, 9).Select(k => x0 + (k / 3 * 10) + (k % 3 * 3)).ToList();
        var columns = result.Blueprint!.Buildings.Where(b => b.ItemId == smelter).Select(b => MathF.Round(b.X, 2)).Distinct().Order().ToList();
        Assert.Equal(expected.Count, columns.Count);
        Assert.All(expected.Zip(columns), p => Assert.Equal(p.First, p.Second, 0.01f));
        Assert.Equal(18, Count(result.Blueprint, "Arc Smelter"));
    }

    [Fact]
    public void GroupedRows_CanEndInAShortGroup()
    {
        var result = Stretch("Iron Ingot 360.txt", 7);

        Assert.Empty(result.Refusals);
        Assert.Equal(14, Count(result.Blueprint!, "Arc Smelter"));
    }

    [Fact]
    public void GroupedRows_RepeatTheirPolesPerCopyOfTheOriginal()
    {
        var source = Fixtures.Library("Iron Ingot 360.txt");

        var result = BlueprintStretch.Stretch(source, Fixtures.Data, 12, null, Now);

        Assert.Equal(Count(source, "Tesla Tower") * 2, Count(result.Blueprint!, "Tesla Tower"));
    }

    [Fact]
    public void TheNameAndHeader_SayWhatWasDone()
    {
        var result = Stretch("Assembler 2.txt", 4);

        Assert.Equal("Assembler 2 (4 per row)", result.Blueprint!.Header.ShortDescription);
        Assert.Equal(Now, result.Blueprint.Header.Time);
        Assert.Equal("Assembler 12", Stretch("Assembler 2.txt", 12, "Assembler 12").Blueprint!.Header.ShortDescription);
    }

    [Fact]
    public void ABlueprintThatIsNotARow_IsRefusedWithTheReason()
    {
        var result = Stretch("Circuits 360.txt", 4);

        Assert.Null(result.Blueprint);
        Assert.Single(result.Refusals);
    }

    [Fact]
    public void ZeroMachines_IsRefused()
    {
        Assert.Equal("A row needs at least one machine", Assert.Single(Stretch("Assembler 2.txt", 0).Refusals));
    }

    [Fact]
    public void TheSource_IsLeftAsItWas()
    {
        var source = Fixtures.Library("Assembler 2.txt");
        var before = BlueprintCodec.WriteContentBytes(source);

        BlueprintStretch.Stretch(source, Fixtures.Data, 6, null, Now);

        Assert.Equal(before, BlueprintCodec.WriteContentBytes(source));
    }

    [Theory]
    [InlineData(18)]
    [InlineData(3)]
    public void BeltLabels_StayOnTheSameEndsOfTheirRows(int machines)
    {
        var source = Fixtures.Library("Iron Ingot 360.txt");
        static List<(float Y, int Item, bool AtEnd)> Labels(Blueprint bp)
        {
            var belts = bp.Buildings.Where(b => b.ItemId is >= 2001 and <= 2009).ToList();
            return belts
                .Where(b => b.Parameters.Length > 0 && b.Parameters[0] > 0)
                .Select(b =>
                {
                    var row = belts.Where(x => MathF.Abs(x.Y - b.Y) < 0.01f).ToList();
                    var fed = row.Select(x => x.OutputObjIndex).ToHashSet();
                    var last = row.Single(x => !row.Any(y => y.Index == x.OutputObjIndex));
                    var first = row.Single(x => !fed.Contains(x.Index));
                    return (MathF.Round(b.Y, 2), b.Parameters[0], MathF.Abs(b.X - last.X) < MathF.Abs(b.X - first.X));
                })
                .OrderBy(l => l.Item1)
                .ThenBy(l => l.Item2)
                .ToList();
        }
        Assert.NotEmpty(Labels(source));

        var result = BlueprintStretch.Stretch(source, Fixtures.Data, machines, null, Now);

        Assert.Empty(result.Refusals);
        Assert.Equal(Labels(source), Labels(result.Blueprint!));
    }

    private static IEnumerable<BlueprintBuilding> Attached(Blueprint bp, BlueprintBuilding machine)
    {
        return bp.Buildings.Where(b => BlueprintBuilding.HasTwoEnds(b.ItemId) && (b.InputObjIndex == machine.Index || b.OutputObjIndex == machine.Index));
    }
}
