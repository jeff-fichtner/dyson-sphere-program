using Dsp.Core.Blueprints;
using Dsp.Core.Builder;
using Dsp.Core.Game;
using Dsp.Core.Planning;

namespace Dsp.Core.Tests;

public class PlanBlueprintsTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 3, 0, 0, DateTimeKind.Local);

    private static readonly Lazy<List<BlueprintTemplate>> LibraryTemplates = new(() => Repo.LibraryBlueprints()
        .Select(p => new BlueprintTemplate(Path.GetRelativePath(Repo.Library, p).Replace('\\', '/'), BlueprintCodec.Parse(File.ReadAllText(p))))
        .ToList());

    private static List<StepBlueprint> For(string item, double perMinute, PlanOptions? options = null)
    {
        var plan = new ProductionPlanner(Fixtures.Data).Make([new PlanTarget(Fixtures.Data.FindItem(item).Id, perMinute)], options);
        return PlanBlueprints.ForPlan(plan, Fixtures.Data, LibraryTemplates.Value, Now);
    }

    [Fact]
    public void EachStepWithATemplate_GetsABlueprintWithEnoughMachinesOnItsRecipe()
    {
        var steps = For("Electromagnetic Matrix", 120);

        var circuits = steps.Single(s => s.Item == "Circuit Board");
        Assert.NotNull(circuits.From);
        Assert.True(circuits.Machines >= circuits.MachinesNeeded);
        var recipe = Fixtures.Data.FindRecipe("Circuit Board").Id;
        var machines = circuits.Blueprint!.Buildings.Where(b => b.RecipeId == recipe).ToList();
        Assert.Equal(circuits.Machines, machines.Count);
        Assert.All(machines, m => Assert.Equal(Fixtures.Data.FindItem("Assembling Machine Mk.III").Id, m.ItemId));
    }

    [Fact]
    public void TheBlueprintMade_MakesAtLeastWhatTheStepNeeds()
    {
        var plan = new ProductionPlanner(Fixtures.Data).Make([new PlanTarget(Fixtures.Data.FindItem("Electromagnetic Matrix").Id, 120)]);
        var steps = PlanBlueprints.ForPlan(plan, Fixtures.Data, LibraryTemplates.Value, Now);

        foreach (var step in steps.Where(s => s.Blueprint is not null))
        {
            var need = plan.Steps.Single(p => p.Item == step.Item).Makes.Single(m => m.Item == step.Item).PerMinute;
            var made = step.Report!.Outputs.Concat(step.Report.Internal).Where(o => o.Item == step.Item).Sum(o => o.PerMinute);
            Assert.True(made >= need - 0.01, $"{step.Item}: {made}/min from {step.From}, plan needs {need}");
        }
    }

    [Fact]
    public void SmeltingSteps_SwapTheTemplatesSmeltersForThePlansMachine()
    {
        var steps = For("Iron Ingot", 240);

        var iron = steps.Single();
        Assert.NotNull(iron.From);
        Assert.All(iron.Blueprint!.Buildings.Where(b => b.RecipeId > 0), b => Assert.Equal(Fixtures.Data.FindItem("Plane Smelter").Id, b.ItemId));
    }

    [Fact]
    public void ATemplateAlreadyOnTheRecipe_IsPreferred()
    {
        var steps = For("Magnet", 160);

        Assert.Equal("Magnet 180 mk3.txt", steps.Single().From);
        Assert.Contains("Copper 180 mk3.txt", steps.Single().Alternatives);
    }

    [Fact]
    public void AStepWithNoFittingTemplate_SaysWhy()
    {
        var plan = new ProductionPlanner(Fixtures.Data).Make([new PlanTarget(Fixtures.Data.FindItem("Electromagnetic Matrix").Id, 60)]);

        var steps = PlanBlueprints.ForPlan(plan, Fixtures.Data, [], Now);

        Assert.Equal("No stretchable blueprint has only labs in rows", steps.Single(s => s.Item == "Electromagnetic Matrix").Problem);
        Assert.Equal("No stretchable blueprint has only smelters in rows", steps.Single(s => s.Item == "Magnet").Problem);
        Assert.All(steps, s => Assert.Null(s.Blueprint));
    }

    [Fact]
    public void FractionationSteps_AreNotBuiltFromTemplates()
    {
        var options = new PlanOptions { RecipeFor = { [Fixtures.Data.FindItem("Deuterium").Id] = Fixtures.Data.FindRecipe("Deuterium Fractionation").Id } };

        var steps = For("Deuterium", 36, options);

        Assert.Equal("Fractionators aren't built from templates yet", steps.Single().Problem);
    }

    [Fact]
    public void ASprayedPlan_WarnsThatTheBlueprintsRatesAreUnsprayed()
    {
        var options = new PlanOptions
        {
            Proliferator = new ProliferatorUse(Fixtures.Data.FindItem("Proliferator Mk.III").Id, ProliferatorMode.Speedup),
            Raw = [Fixtures.Data.FindItem("Proliferator Mk.III").Id],
        };

        var steps = For("Gear", 360, options);

        Assert.Contains(steps.Single(s => s.Item == "Gear").Warnings, w => w.StartsWith("The plan sprays proliferator", StringComparison.Ordinal));
    }
}
