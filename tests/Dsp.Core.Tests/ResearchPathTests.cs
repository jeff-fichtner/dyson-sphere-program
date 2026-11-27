using Dsp.Core.Planning;
using Dsp.Core.Saves;

namespace Dsp.Core.Tests;

public class ResearchPathTests
{
    private static int Item(string name)
    {
        return Fixtures.Data.FindItem(name).Id;
    }

    private static int Tech(string name)
    {
        return Fixtures.Data.Techs.Single(t => t.Name == name && t.Published).Id;
    }

    [Fact]
    public void FromTheStart_PlasticNeedsBasicChemicalEngineering_AfterWhatItRequires()
    {
        var plan = ResearchPath.ToMake(Fixtures.Data, Item("Plastic"), save: null);

        var names = plan.Steps.Select(s => s.Name).ToList();
        var chemistry = names.IndexOf("Basic Chemical Engineering");
        Assert.True(chemistry >= 0);
        foreach (var pre in Fixtures.Data.TechsById[Tech("Basic Chemical Engineering")].PreTechs)
        {
            Assert.True(names.IndexOf(Fixtures.Data.TechsById[pre].Name) < chemistry, $"{Fixtures.Data.TechsById[pre].Name} comes first");
        }
        Assert.Contains("Plastic", plan.Steps[chemistry].UnlocksNeeded);
    }

    [Fact]
    public void EveryStep_ComesAfterEverythingItRequires()
    {
        var plan = ResearchPath.ToMake(Fixtures.Data, Item("Universe Matrix"), save: null);

        var position = plan.Steps.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i);
        foreach (var step in plan.Steps)
        {
            var tech = Fixtures.Data.TechsById[step.Id];
            Assert.All(tech.PreTechs.Concat(tech.PreTechsImplicit), pre => Assert.True(position[pre] < position[step.Id]));
        }
    }

    [Fact]
    public void Costs_FollowTheGamesRule()
    {
        // 10 electromagnetic matrices a point over 72,000 hashes: 72000 × 10 / 3600 = 200.
        var plan = ResearchPath.ToFinish(Fixtures.Data, Tech("Basic Chemical Engineering"), save: null);

        var step = plan.Steps.Single(s => s.Name == "Basic Chemical Engineering");
        Assert.Equal(200, step.Cost.Single().Count);
        Assert.Equal(plan.Steps.SelectMany(s => s.Cost).Sum(c => c.Count), plan.TotalCost.Sum(c => c.Count));
    }

    [Fact]
    public void ResearchTheSaveHasDone_IsLeftOut_AndStartedResearchCostsOnlyWhatIsLeft()
    {
        var chemistry = Tech("Basic Chemical Engineering");
        var before = ResearchPath.ToFinish(Fixtures.Data, chemistry, save: null);
        var save = before.Steps.Where(s => s.Id != chemistry).ToDictionary(s => s.Id, _ => new ResearchState(true, 1, 1, 0, 0));
        save[chemistry] = new ResearchState(false, 1, 1, 36000, 72000);

        var after = ResearchPath.ToFinish(Fixtures.Data, chemistry, save);

        var step = Assert.Single(after.Steps);
        Assert.True(step.Started);
        Assert.Equal(36000, step.HashRemaining);
        Assert.Equal(100, step.Cost.Single().Count);
    }

    [Fact]
    public void SomethingKnownFromTheStart_NeedsNoResearch()
    {
        var plan = ResearchPath.ToMake(Fixtures.Data, Item("Iron Ingot"), save: null);

        Assert.DoesNotContain(plan.Steps, s => s.UnlocksNeeded.Contains("Iron Ingot"));
    }
}
