using Dsp.Guide;

namespace Dsp.Core.Tests.Guide;

public class SkyTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 1)]
    [InlineData(104, 1)]
    [InlineData(6400, 64)]
    [InlineData(1000001, 0)]
    public void AStarAndItsPlanetsGiveTheStarAndAHiveNone(int body, int star)
    {
        Assert.Equal(star, Sky.StarOf(body));
    }
}
