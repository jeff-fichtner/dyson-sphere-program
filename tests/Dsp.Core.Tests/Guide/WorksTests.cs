using Dsp.Guide;

namespace Dsp.Core.Tests.Guide;

/// <summary>The rules of the game's own AssemblerComponent and LabComponent.</summary>
public class WorksTests
{
    private const int Graphene = 1123;
    private const int Hydrogen = 1120;
    private const int Refined = 1114;
    private const int Oil = 1007;

    [Theory]
    [InlineData(5, 19, Trouble.None)]
    [InlineData(5, 20, Trouble.Full)]
    [InlineData(38, 0, Trouble.None)]
    [InlineData(39, 0, Trouble.Full)]
    public void APlantStopsAtTwentyRoundsOfAnyOneProduct(int graphene, int hydrogen, Trouble trouble)
    {
        var group = new MachineGroup();

        var waits = Works.Waits(group, over: true, runs: false, ([Graphene, Hydrogen], [2, 1], [graphene, hydrogen]), ([1016], [1], [5]), Works.PlantKeeps);

        Assert.Equal(trouble, waits);
        Assert.Equal(hydrogen > 19 ? [Hydrogen] : graphene > 38 ? [Graphene] : Array.Empty<int>(), group.Blocked.Keys);
    }

    [Fact]
    public void ARefineryShortOfOilIsStarvedWhateverItHolds()
    {
        var group = new MachineGroup();

        var waits = Works.Waits(group, over: false, runs: false, ([Refined, Hydrogen], [2, 1], [38, 5]), ([Oil], [2], [1]), Works.PlantKeeps);

        Assert.Equal(Trouble.Starved, waits);
        Assert.Equal([Oil], group.Missing.Keys);
        Assert.Empty(group.Blocked);
    }

    [Fact]
    public void AMachineInTheMiddleOfARoundRuns()
    {
        Assert.Equal(Trouble.None, Works.Waits(new MachineGroup(), over: false, runs: true, ([Refined], [2], [60]), ([Oil], [2], [0]), Works.PlantKeeps));
    }

    [Fact]
    public void EachKindOfMachineKeepsItsOwnMost()
    {
        Assert.Equal(99, Works.SmelterKeeps(1));
        Assert.Equal(18, Works.AssemblerKeeps(2));
        Assert.Equal(38, Works.PlantKeeps(2));
        Assert.Equal(9, Works.LabKeeps(1, 10000));
        Assert.Equal(19, Works.LabKeeps(1, 12000));
    }

    [Fact]
    public void ProliferatorCountsInWhatAMachineMakes()
    {
        Assert.Equal(60, Works.Rounds(10000, 0, 600000, 0, 6000000));
        Assert.Equal(120, Works.Rounds(10000, 20000, 600000, 0, 6000000));
        Assert.Equal(75, Works.Rounds(10000, 10000, 600000, 25000, 6000000));
    }
}
