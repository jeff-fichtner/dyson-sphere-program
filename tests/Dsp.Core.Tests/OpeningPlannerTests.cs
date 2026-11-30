using Dsp.Core.Planning;

namespace Dsp.Core.Tests;

public class OpeningPlannerTests
{
    private static int Item(string name)
    {
        return Fixtures.Data.FindItem(name).Id;
    }

    private static readonly Lazy<OpeningPlan> BlueAndRed = new(() => OpeningPlanner.Plan(Fixtures.Data, [Item("Electromagnetic Matrix"), Item("Energy Matrix")]));

    private static int IndexOf(OpeningPlan plan, Func<OpeningStep, bool> match)
    {
        return plan.Steps.FindIndex(s => match(s));
    }

    [Fact]
    public void ANewGame_StartsByResearchingElectromagnetism_WithCoilsCraftedFromOreMinedByHand()
    {
        var first = BlueAndRed.Value.Steps[0];

        Assert.Equal("research", first.Kind);
        Assert.Equal("Electromagnetism", first.Name);
        Assert.Contains(first.Handcraft, c => c.Item == "Magnetic Coil");
        Assert.Contains(first.MineByHand, m => m.Item == "Iron Ore");
    }

    [Fact]
    public void Research_ComesAfterEverythingItRequires()
    {
        var plan = BlueAndRed.Value;
        var researched = plan.Steps.Where(s => s.Kind == "research").Select(s => s.Name).ToList();

        foreach (var name in researched)
        {
            var tech = Fixtures.Data.Techs.Single(t => t.Name == name && t.Published);
            foreach (var pre in tech.PreTechs.Concat(tech.PreTechsImplicit).Select(id => Fixtures.Data.TechsById[id].Name))
            {
                Assert.True(pre == "Dyson Sphere Program" || researched.IndexOf(pre) < researched.IndexOf(name), $"{pre} before {name}");
            }
        }
    }

    [Fact]
    public void MiningMachines_GoDownBeforeTheFirstLine_AndTheFinishLinesComeLast()
    {
        var plan = BlueAndRed.Value;

        var miners = IndexOf(plan, s => s.Name.StartsWith("Mining machines", StringComparison.Ordinal));
        var blue = IndexOf(plan, s => s.Name.StartsWith("Electromagnetic Matrix line", StringComparison.Ordinal));
        var red = IndexOf(plan, s => s.Name.StartsWith("Energy Matrix line", StringComparison.Ordinal));
        Assert.InRange(miners, 1, blue - 1);
        Assert.Equal(plan.Steps.Count - 1, red);
        Assert.Equal(["Electromagnetic Matrix", "Energy Matrix"], plan.Finish.Select(f => f.Item));
    }

    [Fact]
    public void Research_PaidInBlueMatrices_IsDoneByLabsFedByTheBlueLine_NotByHandcrafting()
    {
        var plan = BlueAndRed.Value;
        var blue = IndexOf(plan, s => s.Name.StartsWith("Electromagnetic Matrix line", StringComparison.Ordinal));

        var later = plan.Steps.Skip(blue + 1).Where(s => s.Kind == "research").ToList();
        Assert.NotEmpty(later);
        Assert.All(later, s =>
        {
            Assert.Contains(s.ResearchUses, u => u.Item == "Electromagnetic Matrix");
            Assert.DoesNotContain(s.Handcraft, c => c.Item == "Electromagnetic Matrix");
            Assert.Contains(s.Notes, n => n.Contains("matrix labs set to research", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Steel_GetsALineBeforeTheBuildingsThatNeedIt()
    {
        var plan = BlueAndRed.Value;

        var steel = IndexOf(plan, s => s.Name.StartsWith("Steel line", StringComparison.Ordinal));
        var red = IndexOf(plan, s => s.Name.StartsWith("Energy Matrix line", StringComparison.Ordinal));
        Assert.InRange(steel, 0, red - 1);
        Assert.Contains(plan.Steps[red].Notes, n => n.Contains("Steel from the lines", StringComparison.Ordinal));
    }

    [Fact]
    public void Hydrogen_IsRefinedFromOil_NotTakenFromAGasGiant()
    {
        var red = BlueAndRed.Value.Steps.Last();

        Assert.Contains(red.Place, p => p.Item == "Oil Refinery");
        Assert.Contains(red.Place, p => p.Item == "Oil Extractor");
        Assert.Contains(red.Notes, n => n.Contains("Refined Oil", StringComparison.Ordinal));
    }

    [Fact]
    public void Lines_ComeWithBeltsSortersAndPower()
    {
        var blue = BlueAndRed.Value.Steps.First(s => s.Name.StartsWith("Electromagnetic Matrix line", StringComparison.Ordinal));

        foreach (var part in new[] { "Conveyor Belt Mk.I", "Sorter Mk.I", "Wind Turbine", "Tesla Tower" })
        {
            Assert.Contains(blue.Place, p => p.Item == part);
        }
    }

    [Fact]
    public void Steps_FollowOneAnother_AndAddUpToTheTotal()
    {
        var plan = BlueAndRed.Value;

        for (var i = 1; i < plan.Steps.Count; i++)
        {
            Assert.Equal(plan.Steps[i - 1].StartMinute + plan.Steps[i - 1].Minutes, plan.Steps[i].StartMinute, 0.15);
        }
        Assert.Equal(plan.Steps[^1].StartMinute + plan.Steps[^1].Minutes, plan.Minutes, 0.15);
        Assert.All(plan.Steps, s => Assert.True(s.Minutes >= 0));
    }

    [Fact]
    public void Handcrafting_OnlyNamesWhatTheMechaCanCraft()
    {
        var handcraftable = Fixtures.Data.Recipes.Where(r => r.Handcraft).SelectMany(r => r.Outputs.Select(o => o.Item)).ToHashSet();

        Assert.All(BlueAndRed.Value.Steps.SelectMany(s => s.Handcraft), c => Assert.Contains(c.ItemId, handcraftable));
    }

    [Fact]
    public void FinishingWithBlueOnly_NeedsNoOil()
    {
        var plan = OpeningPlanner.Plan(Fixtures.Data, [Item("Electromagnetic Matrix")]);

        Assert.DoesNotContain(plan.Steps, s => s.Name == "Plasma Extract Refining");
        Assert.Equal("Electromagnetic Matrix", Assert.Single(plan.Finish).Item);
        // Nothing researched after it uses blue, so its line makes one lab's worth.
        Assert.Equal(20, plan.Finish[0].PerMinute);
    }

    [Fact]
    public void NoFinishLine_IsRefused()
    {
        Assert.Throws<PlanException>(() => OpeningPlanner.Plan(Fixtures.Data, []));
    }
}
