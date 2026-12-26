using Dsp.Guide;

namespace Dsp.Core.Tests.Guide;

public class WordsTests
{
    [Theory]
    [InlineData(20, 0, "north")]
    [InlineData(-20, 0, "south")]
    [InlineData(0, 20, "east")]
    [InlineData(0, -20, "west")]
    [InlineData(20, 20, "north-east")]
    public void TheWayIsTheSideOfTheGamesOwnCompass(double latitude, double longitude, string side)
    {
        Assert.EndsWith(" m " + side, Words.Way(Situation.Spot(0, 0), Situation.Spot(latitude, longitude)));
    }

    [Fact]
    public void MetresRunAlongTheGround()
    {
        Assert.Equal(Math.PI * 100, Words.Metres(Situation.Spot(0, 0), Situation.Spot(90, 0)), 3);
        Assert.Null(Words.Way(Situation.Spot(0, 0), Situation.Spot(1, 1)));
    }

    [Theory]
    [InlineData("Matrix Lab", "Matrix Labs")]
    [InlineData("Oil Refinery", "Oil Refineries")]
    [InlineData("Assembling Machine Mk.II", "Assembling Machines Mk.II")]
    public void ManyOfAMachine(string one, string many)
    {
        Assert.Equal("3 " + many, Words.Of(3, one));
        Assert.Equal("1 " + one, Words.Of(1, one));
    }

    [Theory]
    [InlineData(950, "950")]
    [InlineData(361204, "361k")]
    [InlineData(8512000, "8.5M")]
    public void LargeNumbersAreRough(double number, string words)
    {
        Assert.Equal(words, Words.Rough(number));
    }
}
