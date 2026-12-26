using System.Diagnostics;
using Dsp.Guide;

namespace Dsp.Core.Tests.Guide;

public class WatchTests
{
    private static readonly LookRules Rules = new() { Every = 5, Slice = 0.0001 };

    [Fact]
    public void ALookIsSpreadOverManyMomentsAndJudgedBesideThem()
    {
        var read = 0;
        IEnumerable<int> Look()
        {
            for (var i = 0; i < 50; i++)
            {
                read++;
                yield return 0;
            }
        }
        var watch = new Watch(Rules, Look, () => new Facts { Tick = 7 }, _ => new Advice(), e => throw e);

        Assert.False(watch.GoOn(1));
        Assert.InRange(read, 1, 5);
        Assert.True(Until(watch, 1));
        Assert.Equal(50, read);
        Assert.Equal(7, watch.Latest!.Value.Facts.Tick);
    }

    [Fact]
    public void TheNextLookWaitsItsTurn()
    {
        var looks = 0;
        IEnumerable<int> Look()
        {
            looks++;
            yield return 0;
        }
        var watch = new Watch(Rules, Look, () => new Facts(), _ => new Advice(), e => throw e);
        Assert.True(Until(watch, 1));

        watch.GoOn(5.9);
        Assert.Equal(1, looks);
        watch.GoOn(6.1);
        Assert.Equal(2, looks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnErrorIsToldOnceAndLeavesTheLastAdvice(bool whileReading)
    {
        var broken = false;
        var told = new List<Exception>();
        IEnumerable<int> Look()
        {
            yield return 0;
            if (broken && whileReading)
            {
                throw new InvalidOperationException("read");
            }
        }
        Advice Judge(Facts facts)
        {
            return broken ? throw new InvalidOperationException("judge") : new Advice();
        }
        var watch = new Watch(Rules, Look, () => new Facts(), Judge, told.Add);
        Assert.True(Until(watch, 1));
        var before = watch.Latest;

        broken = true;
        for (var now = 10; now < 50; now += 10)
        {
            Assert.False(Until(watch, now, 100));
        }
        Assert.Equal(whileReading ? "read" : "judge", Assert.Single(told).Message);
        Assert.Equal(before, watch.Latest);

        broken = false;
        Assert.True(Until(watch, 200));
    }

    /// <summary>Goes on at one moment of the game until there is new advice, or for so many milliseconds.</summary>
    private static bool Until(Watch watch, double now, int longest = 10000)
    {
        var spent = Stopwatch.StartNew();
        while (spent.ElapsedMilliseconds < longest)
        {
            if (watch.GoOn(now))
            {
                return true;
            }
            Thread.Yield();
        }
        return false;
    }
}
