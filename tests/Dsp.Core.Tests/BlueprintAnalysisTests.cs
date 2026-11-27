using Dsp.Core.Analysis;
using Dsp.Core.Blueprints;

namespace Dsp.Core.Tests;

public class BlueprintAnalysisTests
{
    [Fact]
    public void Circuits360_MakesCircuitBoardsFromIronIngotsAndCopperOre()
    {
        var report = BlueprintAnalysis.Analyze(Fixtures.Library("Circuits 360.txt"), Fixtures.Data);

        Assert.Equal("Circuits 360", report.Name);
        Assert.Equal(new Rate(1301, "Circuit Board", 540), report.Outputs[0]);
        Assert.Contains(new Rate(1104, "Copper Ingot", 90), report.Outputs);
        Assert.Contains(new Rate(1101, "Iron Ingot", 540), report.Inputs);
        Assert.Contains(new Rate(1002, "Copper Ore", 360), report.Inputs);
        Assert.Contains(new Rate(1104, "Copper Ingot", 270), report.Internal);
        Assert.Contains(report.Recipes, r => r is { Recipe: "Circuit Board", Machine: "Assembling Machine Mk.I", Machines: 6, CyclesPerMinute: 270 });
    }

    [Fact]
    public void Circuits360_PowerIsEveryMachineWorking()
    {
        var report = BlueprintAnalysis.Analyze(Fixtures.Library("Circuits 360.txt"), Fixtures.Data);

        // 6 × 270 kW assemblers, 6 × 360 kW smelters, 36 × 36 kW and 12 × 18 kW sorters.
        Assert.Equal(5.292, report.PowerMW);
        Assert.Equal(0, report.GenerationMW);
    }

    [Fact]
    public void Circuits360_CostsOneOfEachBuilding()
    {
        var report = BlueprintAnalysis.Analyze(Fixtures.Library("Circuits 360.txt"), Fixtures.Data);

        Assert.Equal(report.Buildings.Sum(b => b.Count), report.BuildCost.Sum(c => c.Count));
        Assert.Contains(new ItemAmount(2001, "Conveyor Belt Mk.I", 140), report.BuildCost);
    }

    [Fact]
    public void Circuits360_NotesRatesAboveOneBelt()
    {
        var report = BlueprintAnalysis.Analyze(Fixtures.Library("Circuits 360.txt"), Fixtures.Data);

        Assert.Contains(report.Notes, n => n.StartsWith("Circuit Board at 540/min is more than one", StringComparison.Ordinal));
    }

    [Fact]
    public void Circuits360_ScoresTheMainOutput()
    {
        var report = BlueprintAnalysis.Analyze(Fixtures.Library("Circuits 360.txt"), Fixtures.Data);

        Assert.Equal("Circuit Board", report.Scores.MainOutput);
        Assert.Equal(540 * 100.0 / (15 * 30), report.Scores.PerMinutePerHundredCells);
        Assert.Equal(9.8, report.Scores.KilowattsPerUnitPerMinute);
    }

    [Fact]
    public void ARecipeOnAMachineThatCannotRunIt_IsNotedAndNotCounted()
    {
        var bp = OneMachine(itemId: 2302, modelIndex: 62, recipeId: 50);

        var report = BlueprintAnalysis.Analyze(bp, Fixtures.Data);

        Assert.Empty(report.Outputs);
        Assert.Contains(report.Notes, n => n.Contains("Circuit Board, which they can't run (it needs an assembler)", StringComparison.Ordinal));
    }

    [Fact]
    public void AnItemTheGameDoesNotKnow_IsNamedInTheNotes()
    {
        var bp = OneMachine(itemId: 9999, modelIndex: 9999, recipeId: 0);

        var report = BlueprintAnalysis.Analyze(bp, Fixtures.Data);

        Assert.Contains("Not in the game's data, so not counted: [item 9999]", report.Notes);
        Assert.Contains(report.Buildings, b => b.Name == "[item 9999]");
    }

    [Fact]
    public void SprayCoaters_AreNoted()
    {
        var bp = OneMachine(itemId: 2313, modelIndex: 120, recipeId: 0);

        var report = BlueprintAnalysis.Analyze(bp, Fixtures.Data);

        Assert.Contains(report.Notes, n => n.StartsWith("1 spray coater(s)", StringComparison.Ordinal));
    }

    [Fact]
    public void AnEmptyBlueprint_HasNoScores()
    {
        var bp = new Blueprint { Areas = [new BlueprintArea()] };

        var report = BlueprintAnalysis.Analyze(bp, Fixtures.Data);

        Assert.Null(report.Scores.MainOutput);
        Assert.Empty(report.Outputs);
    }

    [Theory]
    [MemberData(nameof(BlueprintCodecTests.LibraryFiles), MemberType = typeof(BlueprintCodecTests))]
    public void EveryLibraryBlueprint_AnalyzesWithEveryBuildingKnown(string file)
    {
        var report = BlueprintAnalysis.Analyze(Fixtures.Library(file), Fixtures.Data);

        Assert.DoesNotContain(report.Notes, n => n.StartsWith("Not in the game's data", StringComparison.Ordinal));
        Assert.DoesNotContain(report.Notes, n => n.Contains("can't run", StringComparison.Ordinal));
    }

    private static Blueprint OneMachine(short itemId, short modelIndex, int recipeId)
    {
        return new Blueprint
        {
            Areas = [new BlueprintArea { Width = 5, Height = 5 }],
            Buildings = [new BlueprintBuilding { ItemId = itemId, ModelIndex = modelIndex, RecipeId = recipeId }],
        };
    }
}
