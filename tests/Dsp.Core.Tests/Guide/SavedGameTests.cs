using Dsp.Guide;

namespace Dsp.Core.Tests.Guide;

/// <summary>What the guide says at saves of one game, from its first minutes to its end.</summary>
public class SavedGameTests
{
    [Theory]
    [InlineData("start", "Research Electromagnetism", "Craft 10 Magnetic Coil by hand")]
    [InlineData("early", "Bring Energy Matrix to the labs", "Build 34 destroyed buildings again", "Make Diamond with 3 Arc Smelters")]
    [InlineData("middle", "Connect 2 Gauss Turrets to power", "Bring Energy Matrix to the labs", "Build 21 Thermal Power Plants")]
    [InlineData("end", "Stand 4 Gauss Turrets facing the Dark Fog base", "Bring Energy Matrix to the labs", "Join a weak power grid to the main one")]
    public void ItSays(string save, params string[] titles)
    {
        Assert.Equal(titles, Situation.Choose(Situation.Saved(save)).Top.Select(s => s.Title));
    }

    [Theory]
    [InlineData("start")]
    [InlineData("early")]
    [InlineData("middle")]
    [InlineData("end")]
    public void EveryStepHasAGoalAReasonAndWordsForItsNeeds(string save)
    {
        var facts = Situation.Saved(save);
        foreach (var step in Situation.Choose(facts).Found.Values.SelectMany(l => l))
        {
            Assert.NotEqual("", step.Goal);
            Assert.False(string.IsNullOrEmpty(step.Why), step.Title);
            Assert.DoesNotContain(Panel.Lines(step, facts, Situation.Book), line => line.Contains("item ", StringComparison.Ordinal));
        }
    }
}
