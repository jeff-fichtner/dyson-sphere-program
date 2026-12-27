using Dsp.Chores;

namespace Dsp.Core.Tests.Chores;

public class BesideTests
{
    [Theory]
    // In the middle: right of the cursor and above it.
    [InlineData(600, 300, 620, 470)]
    // Near the right edge: left of the cursor.
    [InlineData(1200, 300, 880, 470)]
    // Near the top: as high as it goes.
    [InlineData(600, 700, 620, 708)]
    // At the bottom edge.
    [InlineData(600, 0, 620, 170)]
    public void TheTextIsWholeOnTheScreenAndBesideTheCursor(double x, double y, double left, double top)
    {
        Assert.Equal((left, top), Beside.Cursor(x, y, 300, 150, 1280, 720));
    }

    [Fact]
    public void AScreenTooNarrowForBothSidesKeepsTheStartOfEachLine()
    {
        Assert.Equal(12, Beside.Cursor(300, 300, 400, 150, 600, 720).Left);
    }
}
