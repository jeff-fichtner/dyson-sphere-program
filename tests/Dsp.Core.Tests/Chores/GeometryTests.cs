using Dsp.Chores;

namespace Dsp.Core.Tests.Chores;

public class GeometryTests
{
    private static readonly Vec Place = new(120, 90, -132);

    [Fact]
    public void ABuildingStandsUprightAndLooksNorth()
    {
        var standing = Turn.Standing(Place, 0);

        Assert.True((standing * Vec.Up).To(Place.Unit) < 1e-9);
        Assert.True((standing * new Vec(0, 0, 1)).Y > 0);
        Assert.Equal(0, (standing * new Vec(1, 0, 0)).Y, 9);
    }

    [Fact]
    public void AQuarterTurnLooksEast()
    {
        var north = Turn.Standing(Place, 0);
        var turned = Turn.Standing(Place, 90);

        Assert.True((turned * new Vec(0, 0, 1)).To(north * new Vec(1, 0, 0)) < 1e-9);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void ABuildingStandsUprightAtThePoles(int pole)
    {
        var standing = Turn.Standing(new Vec(0, 200 * pole, 0), 0);

        Assert.True((standing * Vec.Up).To(new Vec(0, pole, 0)) < 1e-9);
    }

    [Fact]
    public void TurningBackUndoesATurn()
    {
        var turn = Turn.Standing(Place, 37);

        Assert.True((turn.Back * (turn * Place)).To(Place) < 1e-9);
    }

    [Theory]
    [InlineData(1.9, 0, true)]
    [InlineData(2.1, 0, false)]
    [InlineData(2.3, 45, true)]
    [InlineData(2.5, 45, false)]
    public void BoxesTouchByTheirEdges(double apart, double turned, bool touch)
    {
        var one = new Room(default, new Vec(1, 1, 1), Turn.None);
        var other = new Room(new Vec(apart, 0, 0), new Vec(1, 1, 1), Turn.About(Vec.Up, turned));

        Assert.Equal(touch, one.Touches(other));
        Assert.Equal(touch, other.Touches(one));
    }

    [Theory]
    [InlineData(1.4, true)]
    [InlineData(1.6, false)]
    public void ABallTouchesABoxWithinItsRadius(double away, bool touch)
    {
        var box = new Room(default, new Vec(1, 1, 1), Turn.None);
        var ball = Room.Ball(new Vec(0, 0, away), 0.5);

        Assert.Equal(touch, box.Touches(ball));
        Assert.Equal(touch, ball.Touches(box));
    }
}
