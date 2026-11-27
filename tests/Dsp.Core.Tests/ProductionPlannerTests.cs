using Dsp.Core.Analysis;
using Dsp.Core.Game;
using Dsp.Core.Planning;

namespace Dsp.Core.Tests;

public class ProductionPlannerTests
{
    private static readonly ProductionPlanner Planner = new(Fixtures.Data);

    private static int Id(string name)
    {
        return Fixtures.Data.FindItem(name).Id;
    }

    private static Plan PlanFor(params (string Item, double PerMinute)[] targets)
    {
        return Planner.Make(targets.Select(t => new PlanTarget(Id(t.Item), t.PerMinute)).ToList());
    }

    private static double Raw(Plan plan, string item)
    {
        return plan.RawInputs.SingleOrDefault(r => r.Item == item)?.PerMinute ?? 0;
    }

    [Fact]
    public void ElectromagneticMatrix_SizesEveryStepFromTheGamesRecipes()
    {
        var plan = PlanFor(("Electromagnetic Matrix", 60));

        var labs = plan.Steps.Single(s => s.Item == "Electromagnetic Matrix");
        Assert.Equal("Matrix Lab", labs.Machine);
        Assert.Equal(3, labs.Machines);
        Assert.Equal(0.75, plan.Steps.Single(s => s.Item == "Magnet").Machines);
        Assert.Equal(120, Raw(plan, "Iron Ore"));
        Assert.Equal(60, Raw(plan, "Copper Ore"));
        Assert.Empty(plan.Surplus);
        Assert.Equal(["Electromagnetic Matrix"], plan.Research);
    }

    [Fact]
    public void Plastic_RefinesCrudeOil_AndReportsTheSpareHydrogen()
    {
        var plan = PlanFor(("Plastic", 60));

        Assert.Equal(3, plan.Steps.Single(s => s.Item == "Plastic").Machines);
        var refining = plan.Steps.Single(s => s.Item == "Refined Oil");
        Assert.Equal("Plasma Refining", refining.Recipe);
        Assert.Equal(4, refining.Machines);
        Assert.Equal(120, Raw(plan, "Crude Oil"));
        Assert.Equal(new Rate(Id("Hydrogen"), "Hydrogen", 60), Assert.Single(plan.Surplus));
    }

    [Fact]
    public void MinedResources_AreTakenRaw_EvenWhenTheyHaveARecipe()
    {
        var plan = PlanFor(("High-purity Silicon", 60));

        Assert.DoesNotContain(plan.Steps, s => s.Item == "Silicon Ore");
        Assert.Equal(120, Raw(plan, "Silicon Ore"));
    }

    [Fact]
    public void TwoTargets_ShareTheirIntermediates()
    {
        var plan = PlanFor(("Plastic", 60), ("Graphene", 60));

        Assert.Equal(plan.Steps.Count, plan.Steps.Select(s => s.Item).Distinct().Count());
        Assert.Equal(5.5, plan.Steps.Single(s => s.Item == "Refined Oil").Machines);
        Assert.Equal(6, plan.Machines.Single(m => m.Item == "Oil Refinery").Count);
    }

    [Fact]
    public void ByProducts_CountAgainstWhatElseIsNeeded()
    {
        var plan = PlanFor(("Plastic", 60), ("Deuterium", 60));

        // Deuterium takes 120 hydrogen a minute; refining oil for the plastic makes 60 of it.
        Assert.Equal(60, Raw(plan, "Hydrogen"));
        Assert.Empty(plan.Surplus);
    }

    [Fact]
    public void ItemsMarkedRaw_AreNotMade()
    {
        var plan = Planner.Make([new PlanTarget(Id("Plastic"), 60)], new PlanOptions { Raw = [Id("Refined Oil")] });

        Assert.DoesNotContain(plan.Steps, s => s.Item == "Refined Oil");
        Assert.Equal(120, Raw(plan, "Refined Oil"));
    }

    [Fact]
    public void ANamedRecipe_ReplacesTheUsualOne()
    {
        var advanced = Fixtures.Data.FindRecipe("Graphene (advanced)");

        var plan = Planner.Make([new PlanTarget(Id("Graphene"), 60)], new PlanOptions { RecipeFor = { [Id("Graphene")] = advanced.Id } });

        Assert.Equal("Graphene (advanced)", plan.Steps.Single(s => s.Item == "Graphene").Recipe);
        Assert.Equal(60, Raw(plan, "Fire Ice"));
        Assert.Contains(plan.Surplus, r => r.Item == "Hydrogen");
    }

    [Fact]
    public void ANamedMachine_ChangesTheCount()
    {
        var plan = Planner.Make(
            [new PlanTarget(Id("Circuit Board"), 90)],
            new PlanOptions { MachineFor = { [RecipeType.Assemble] = Id("Assembling Machine Mk.I") } });

        var step = plan.Steps.Single(s => s.Item == "Circuit Board");
        Assert.Equal("Assembling Machine Mk.I", step.Machine);
        Assert.Equal(1, step.Machines);
    }

    [Fact]
    public void AMachineThatCannotRunTheRecipes_IsRefused()
    {
        var options = new PlanOptions { MachineFor = { [RecipeType.Assemble] = Id("Arc Smelter") } };

        var ex = Assert.Throws<PlanException>(() => Planner.Make([new PlanTarget(Id("Gear"), 60)], options));

        Assert.Contains("Arc Smelter can't run Assemble recipes (it needs an assembler)", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Fractionation_IsSizedByTheBeltThroughEachFractionator()
    {
        var recipe = Fixtures.Data.FindRecipe("Deuterium Fractionation");

        var plan = Planner.Make([new PlanTarget(Id("Deuterium"), 36)], new PlanOptions { RecipeFor = { [Id("Deuterium")] = recipe.Id } });

        var step = plan.Steps.Single(s => s.Item == "Deuterium");
        Assert.Equal("Fractionator", step.Machine);
        Assert.Equal(2, step.Machines);
        Assert.Equal(36, Raw(plan, "Hydrogen"));
        Assert.Contains(plan.Notes, n => n.StartsWith("Fractionators are counted at 18/min", StringComparison.Ordinal));
    }

    [Fact]
    public void ARecipeThatUsesWhatItMakes_IsTakenAsAnInputWithANote()
    {
        var reformed = Fixtures.Data.FindRecipe("Reformed Refinement");

        var plan = Planner.Make([new PlanTarget(Id("Refined Oil"), 60)], new PlanOptions { RecipeFor = { [Id("Refined Oil")] = reformed.Id } });

        Assert.Contains(plan.Notes, n => n.StartsWith("Refined Oil is made from itself", StringComparison.Ordinal));
        Assert.Equal(60, Raw(plan, "Refined Oil"));
    }

    [Fact]
    public void BadTargets_AreRefusedByName()
    {
        Assert.Throws<PlanException>(() => Planner.Make([new PlanTarget(99999, 60)]));
        var zero = Assert.Throws<PlanException>(() => Planner.Make([new PlanTarget(Id("Gear"), 0)]));
        Assert.Contains("Gear", zero.Message, StringComparison.Ordinal);
        var wrong = Assert.Throws<PlanException>(() => Planner.Make(
            [new PlanTarget(Id("Gear"), 60)],
            new PlanOptions { RecipeFor = { [Id("Gear")] = Fixtures.Data.FindRecipe("Circuit Board").Id } }));
        Assert.Contains("Circuit Board does not make Gear", wrong.Message, StringComparison.Ordinal);
    }

    private static Plan Sprayed(string item, double perMinute, string proliferator, ProliferatorMode mode, params string[] raw)
    {
        return Planner.Make(
            [new PlanTarget(Id(item), perMinute)],
            new PlanOptions { Proliferator = new ProliferatorUse(Id(proliferator), mode), Raw = raw.Select(Id).ToHashSet() });
    }

    [Fact]
    public void Proliferators_AreTheGamesThree()
    {
        var names = Fixtures.Data.Items.Where(Proliferation.IsProliferator).Select(i => i.Name);

        Assert.Equal(["Proliferator Mk.I", "Proliferator Mk.II", "Proliferator Mk.III"], names);
    }

    [Fact]
    public void ExtraProducts_MeanFewerCyclesForTheSameOutput_AtHigherPower()
    {
        var plan = Sprayed("Electromagnetic Matrix", 60, "Proliferator Mk.III", ProliferatorMode.ExtraProducts, "Proliferator Mk.III");

        var labs = plan.Steps.Single(s => s.Item == "Electromagnetic Matrix");
        Assert.Equal("extra products +25%", labs.Proliferated);
        // 60 a minute at 25% extra is 48 cycles: 2.4 labs of 20 a minute, at 2.5 times 480 kW.
        Assert.Equal(48, labs.CyclesPerMinute);
        Assert.Equal(2.4, labs.Machines);
        Assert.Equal(2.88, labs.PowerMW);
        Assert.Contains(new Rate(Id("Magnetic Coil"), "Magnetic Coil", 48), labs.Uses);
    }

    [Fact]
    public void Speedup_MeansFewerMachinesForTheSameInputs()
    {
        var plan = Sprayed("Electromagnetic Matrix", 60, "Proliferator Mk.III", ProliferatorMode.Speedup, "Proliferator Mk.III");

        var labs = plan.Steps.Single(s => s.Item == "Electromagnetic Matrix");
        Assert.Equal("speed +100%", labs.Proliferated);
        Assert.Equal(60, labs.CyclesPerMinute);
        Assert.Equal(1.5, labs.Machines);
        Assert.Contains(new Rate(Id("Magnetic Coil"), "Magnetic Coil", 60), labs.Uses);
    }

    [Fact]
    public void TheProliferatorUsed_IsEverySprayedInputOverItsSprays()
    {
        var plan = Sprayed("Electromagnetic Matrix", 60, "Proliferator Mk.III", ProliferatorMode.ExtraProducts, "Proliferator Mk.III");

        var sprayed = plan.Steps.Sum(s => s.Uses.Sum(u => u.PerMinute));
        Assert.Equal(sprayed, plan.Proliferator!.SprayedPerMinute, 2);
        Assert.Equal(sprayed / 60, plan.Proliferator.PerMinute, 2);
        Assert.Equal(plan.Proliferator.PerMinute, Raw(plan, "Proliferator Mk.III"), 2);
    }

    [Fact]
    public void AProliferatorThatIsMade_IsPlannedWithItsOwnUseIncluded()
    {
        var plan = Sprayed("Electromagnetic Matrix", 60, "Proliferator Mk.I", ProliferatorMode.ExtraProducts);

        var making = plan.Steps.Single(s => s.Item == "Proliferator Mk.I");
        var sprayedEverywhere = plan.Steps.Sum(s => s.Uses.Sum(u => u.PerMinute));
        Assert.Equal(sprayedEverywhere / 12, plan.Proliferator!.PerMinute, 2);
        Assert.Equal(plan.Proliferator.PerMinute, making.Makes.Single(m => m.Item == "Proliferator Mk.I").PerMinute, 2);
        Assert.Equal("extra products +12.5%", plan.Steps.Single(s => s.Item == "Electromagnetic Matrix").Proliferated);
    }

    [Fact]
    public void ARecipeWithoutExtraProducts_IsSpedUpInstead_WithANote()
    {
        var plan = Sprayed("Deuterium", 60, "Proliferator Mk.II", ProliferatorMode.ExtraProducts, "Proliferator Mk.II");

        Assert.Equal("speed +50%", plan.Steps.Single(s => s.Item == "Deuterium").Proliferated);
        Assert.Contains(plan.Notes, n => n.Contains("speeds them up instead: Deuterium", StringComparison.Ordinal));
    }

    [Fact]
    public void SprayingSomethingElse_IsRefused()
    {
        var ex = Assert.Throws<PlanException>(() => Sprayed("Gear", 60, "Iron Ingot", ProliferatorMode.Speedup));

        Assert.Equal("Iron Ingot is not a proliferator", ex.Message);
    }

    /// <summary>The 14 recipes an early save on this machine has unlocked (save-dark-6).</summary>
    private static readonly HashSet<int> EarlySave = [1, 2, 3, 4, 5, 6, 50, 7, 8, 48, 9, 10, 56, 57];

    private static Plan Unlocked(IReadOnlySet<int> unlocked, string item, double perMinute, PlanOptions? options = null)
    {
        return Planner.Make([new PlanTarget(Id(item), perMinute)], (options ?? new PlanOptions()) with { Unlocked = unlocked });
    }

    [Fact]
    public void WithASavesRecipes_TheBestMachineItCanBuildIsUsed()
    {
        var plan = Unlocked(EarlySave, "Iron Ingot", 60);

        var step = plan.Steps.Single();
        Assert.Equal("Arc Smelter", step.Machine);
        Assert.Equal(1, step.Machines);
    }

    [Fact]
    public void WithEveryRecipe_TheFastestMachinesAreUsed()
    {
        var all = Fixtures.Data.Recipes.Select(r => r.Id).ToHashSet();

        Assert.Equal("Negentropy Smelter", Planner.BestUnlockedMachine(RecipeType.Smelt, all)!.Name);
        Assert.Equal("Re-composing Assembler", Planner.BestUnlockedMachine(RecipeType.Assemble, all)!.Name);
        Assert.Equal("Negentropy Smelter", Unlocked(all, "Iron Ingot", 60).Steps.Single().Machine);
    }

    [Fact]
    public void AKindOfMachineTheSaveCannotBuild_StopsThePlanByName()
    {
        var ex = Assert.Throws<PlanException>(() => Unlocked(EarlySave, "Circuit Board", 60));

        Assert.Equal("No assembler is unlocked in this save", ex.Message);
    }

    [Fact]
    public void AnItemWithNoUnlockedRecipe_IsTakenAsAnInput_WithTheResearchNamed()
    {
        var plan = Unlocked(EarlySave, "Plastic", 60);

        Assert.Empty(plan.Steps);
        Assert.Equal(60, Raw(plan, "Plastic"));
        var note = Assert.Single(plan.Notes, n => n.StartsWith("No recipe for Plastic is unlocked", StringComparison.Ordinal));
        Assert.Contains("unlocks Plastic", note, StringComparison.Ordinal);
    }

    [Fact]
    public void ANamedRecipeOrMachineTheSaveHasNotUnlocked_IsRefused()
    {
        var recipe = new PlanOptions { RecipeFor = { [Id("Graphene")] = Fixtures.Data.FindRecipe("Graphene (advanced)").Id } };
        var machine = new PlanOptions { MachineFor = { [RecipeType.Smelt] = Id("Plane Smelter") } };

        Assert.Equal("Graphene (advanced) isn't unlocked in this save", Assert.Throws<PlanException>(() => Unlocked(EarlySave, "Graphene", 60, recipe)).Message);
        Assert.Equal("Plane Smelter isn't unlocked in this save", Assert.Throws<PlanException>(() => Unlocked(EarlySave, "Iron Ingot", 60, machine)).Message);
    }

    [Theory]
    [InlineData("Electromagnetic Matrix")]
    [InlineData("Energy Matrix")]
    [InlineData("Structure Matrix")]
    [InlineData("Information Matrix")]
    [InlineData("Gravity Matrix")]
    [InlineData("Universe Matrix")]
    public void EveryMatrix_PlansDownToRawInputsWithoutLoops(string matrix)
    {
        var plan = PlanFor((matrix, 60));

        Assert.NotEmpty(plan.RawInputs);
        Assert.DoesNotContain(plan.Notes, n => n.Contains("made from itself", StringComparison.Ordinal));
        Assert.All(plan.Steps, s => Assert.True(s.Machines > 0));
    }
}
