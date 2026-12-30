using Dsp.Chores;

namespace Dsp.Core.Tests.Chores;

public class MinersTests
{
    private readonly Recorded _patch = Recorded.Read("fixtures/chores/patch.json");

    private int Pointed => Miners.PatchAt(_patch.Veins, _patch.Pointed)!.Value;

    [Fact]
    public void ThreeMinersCoverAPatchOfTwentyOneVeins()
    {
        var plan = Plan();

        Assert.Equal(21, plan.Veins);
        Assert.Equal(3, plan.Miners.Count);
        Assert.InRange(plan.NewVeins, 20, 21);
        Assert.True(plan.NewAmount > plan.Amount * 0.95);
    }

    [Fact]
    public void WhatAPlanCountsIsWhatItsMinersReach()
    {
        var plan = Plan();

        var reached = _patch.Veins
            .Where(v => v.Patch == Pointed && plan.Miners.Any(m => _patch.Drill!.Covers(m.At, m.Turn, v.At)))
            .ToList();

        Assert.Equal(plan.NewVeins, reached.Count);
        Assert.Equal(plan.NewAmount, reached.Sum(v => v.Amount), 3);
    }

    [Fact]
    public void NothingPlannedTouchesWhatStandsOrEachOther()
    {
        var plan = Plan();

        AssertApart(_patch.Ground(), [.. plan.Miners, .. plan.Wires.Towers]);
    }

    [Fact]
    public void ABeltLeavesEveryMinerStraightAhead()
    {
        var plan = Plan();

        foreach (var miner in plan.Miners)
        {
            var way = new Room(new Vec(0, 0.5, 5), new Vec(0.4, 0.3, 1.2), Turn.None).At(miner.At, miner.Turn);
            Assert.DoesNotContain(_patch.Standing, s => s.Touches(way));
            Assert.DoesNotContain(plan.Miners.Concat(plan.Wires.Towers).Where(m => m != miner), m => m.Kind.Rooms.Any(r => r.At(m.At, m.Turn).Touches(way)));
        }
    }

    [Fact]
    public void TheTowersReachFromTheGridToEveryMiner()
    {
        var plan = Plan();

        Assert.True(plan.Wires.Connected);
        AssertPowered(_patch.Grid, plan.Miners, plan.Wires.Towers);
    }

    [Fact]
    public void WithoutAGridItSaysSo()
    {
        _patch.Grid = [];

        var plan = Plan();

        Assert.False(plan.Wires.Connected);
        Assert.Null(plan.Wires.Away);
        Assert.Contains("No power: this planet has no grid yet", Words.Of(plan, "Coal"));
    }

    [Fact]
    public void AMinerWithNoRoomForATowerLeavesTheOthersTheirPower()
    {
        _patch.Grid.RemoveAll(n => n.At.To(_patch.Pointed) < 30);
        var hemmedIn = Plan().Miners[0];
        _patch.Tower!.Clearances.Add(new Clearance { At = hemmedIn.At, Distance = _patch.Tower.Powers });

        var plan = Plan();

        Assert.InRange(plan.Wires.Dark, 1, plan.Miners.Count - 1);
        Assert.Contains(Words.Of(plan, "Coal"), l => l == $"Power for {3 - plan.Wires.Dark} of 3: no tower can be set for the rest");
        var lit = plan.Miners.Where(m => m.At.To(hemmedIn.At) > 0.1).Take(3 - plan.Wires.Dark);
        MinersTests.AssertPowered(_patch.Grid, lit, plan.Wires.Towers);
    }

    [Fact]
    public void ALineThatCannotReachTheGridIsNotBegun()
    {
        var far = new Node { At = Turn.About(Vec.Up, 16) * _patch.Pointed, Connects = 22.5, Powers = 10.5 };
        _patch.Grid = [far];
        _patch.Tower!.Clearances.Add(new Clearance { At = far.At, Distance = 25 });

        var plan = Plan();

        Assert.Equal(plan.Miners.Count, plan.Wires.Dark);
        Assert.Matches(@"^No power: the nearest grid is \d+ m away$", Words.Of(plan, "Coal")[2]);
        Assert.All(plan.Wires.Towers, t => Assert.Contains(plan.Miners, m => m.At.To(t.At) < t.Kind.Powers));
    }

    [Fact]
    public void TheMinersThatAreCarriedDoWithTheFirstTowers()
    {
        _patch.Grid.RemoveAll(n => n.At.To(_patch.Pointed) < 30);
        _patch.Drill!.Kind.Carried = 1;

        var plan = Plan();

        AssertPowered(_patch.Grid, plan.Miners.Take(1), plan.Wires.Towers.Take(plan.Wires.ForCarried));
        AssertPowered(_patch.Grid, plan.Miners, plan.Wires.Towers);
    }

    [Fact]
    public void MinedVeinsAreLeftToTheirMiners()
    {
        var free = _patch.Veins.Where(v => v.Patch == Pointed).OrderBy(v => v.At.X).Take(6).ToList();
        _patch.Veins.Where(v => v.Patch == Pointed).Except(free).ToList().ForEach(v => v.Mined = true);

        var plan = Plan();

        Assert.Equal(15, plan.MinedVeins);
        Assert.InRange(plan.NewVeins, 1, 6);
        Assert.True(plan.Miners.Count <= 2);
    }

    [Fact]
    public void APatchThatIsAllMinedNeedsNothing()
    {
        _patch.Veins.ForEach(v => v.Mined = true);

        var plan = Plan();

        Assert.Empty(plan.Miners);
        Assert.Equal(["Coal: all 21 veins have miners already"], Words.Of(plan, "Coal"));
    }

    [Fact]
    public void AMinerNeverReachesTwoKindsOfOre()
    {
        var patch = Pointed;
        var others = _patch.Veins.Where(v => v.Patch == patch).OrderBy(v => v.At.Z).Take(4).ToList();
        var before = Plan();
        Assert.Contains(before.Miners, m => others.Any(o => _patch.Drill!.Covers(m.At, m.Turn, o.At)));
        others.ForEach(v => (v.Ore, v.Patch) = (1, 99));

        var plan = Miners.Plan(_patch.Ground(), _patch.Veins, patch, _patch.Drill!, _patch.Tower!);

        Assert.NotEmpty(plan.Miners);
        Assert.DoesNotContain(plan.Miners, m => others.Any(o => _patch.Drill!.Covers(m.At, m.Turn, o.At)));
    }

    [Fact]
    public void WithOneMinerItIsTheOneThatBringsTheMost()
    {
        var all = Plan();

        var one = Plan(limit: 1);

        Assert.Single(one.Miners);
        Assert.True(one.NewVeins >= all.Reaches.Max());
    }

    [Fact]
    public void APlaceTheGameRefusedIsNotTriedAgain()
    {
        var ground = _patch.Ground();
        var first = Miners.Plan(ground, _patch.Veins, Pointed, _patch.Drill!, _patch.Tower!);
        ground.Refused.Add(first.Miners[0]);

        var second = Miners.Plan(ground, _patch.Veins, Pointed, _patch.Drill!, _patch.Tower!);

        Assert.NotEmpty(second.Miners);
        Assert.All(second.Miners, m => Assert.True(m.At.To(first.Miners[0].At) > 1));
    }

    [Fact]
    public void NoMinerStandsInWater()
    {
        var ground = _patch.Ground();
        ground.Dry = _ => false;

        var plan = Miners.Plan(ground, _patch.Veins, Pointed, _patch.Drill!, _patch.Tower!);

        Assert.Empty(plan.Miners);
        Assert.Contains("there is no room", Words.Of(plan, "Coal")[0]);
    }

    [Fact]
    public void FromFarAwayItAsksToWalkCloser()
    {
        var ground = _patch.Ground();
        ground.Player = -_patch.Pointed;

        var plan = Miners.Plan(ground, _patch.Veins, Pointed, _patch.Drill!, _patch.Tower!);

        Assert.Equal(["Coal: too far away to build at. Walk closer"], Words.Of(plan, "Coal"));
    }

    /// <summary>The nearer one is less than a line past the reach, but no tower in reach comes near enough.</summary>
    [Theory]
    [InlineData(23)]
    [InlineData(22)]
    public void AGridOnTheFarSideOfThePatchAsksToWalkCloser(double degrees)
    {
        var grid = new Node { At = Turn.About(Vec.Up, degrees) * _patch.Pointed, Connects = 22.5, Powers = 10.5 };
        _patch.Grid = [grid];
        var ground = _patch.Ground();
        ground.Player = Turn.About(Vec.Up, -degrees) * _patch.Pointed;

        var plan = Miners.Plan(ground, _patch.Veins, Pointed, _patch.Drill!, _patch.Tower!);

        Assert.NotEmpty(plan.Miners);
        Assert.True(grid.At.To(ground.Player) > ground.Reach);
        Assert.EndsWith("m away, out of reach from here: walk closer", Words.Of(plan, "Coal")[2]);
    }

    [Theory]
    [InlineData(110, true)]
    [InlineData(150, false)]
    public void FromThePatchItAsksToWalkCloserOnlyToAGridALineCanSpan(double metres, bool walk)
    {
        var up = _patch.Pointed.Unit;
        var north = (Vec.Up - (up * up.Y)).Unit;
        var angle = metres / _patch.Radius;
        _patch.Grid = [new Node { At = ((up * Math.Cos(angle)) + (north * Math.Sin(angle))) * _patch.Radius, Connects = 22.5, Powers = 10.5 }];

        var plan = Plan();

        Assert.Equal(plan.Miners.Count, plan.Wires.Dark);
        Assert.Equal(walk, Words.Of(plan, "Coal")[2].EndsWith("walk closer", StringComparison.Ordinal));
    }

    /// <summary>The game measures an advanced miner's distance to a launcher from a point behind the miner's middle.</summary>
    [Fact]
    public void AClearanceCanCountFromBehindTheMiddle()
    {
        _patch.Drill!.Kind.Clearances.Add(new Clearance { At = _patch.Pointed, Distance = 14.7, Behind = 10 });

        var plan = Plan();

        Assert.NotEmpty(plan.Miners);
        Assert.All(plan.Miners, m => Assert.True((m.At + (m.Turn * new Vec(0, 0, -10))).To(_patch.Pointed) >= 14.7));
        Assert.Contains(plan.Miners, m => m.At.To(_patch.Pointed) < 14.7);
    }

    [Fact]
    public void NoPatchIsFoundWhereNoneIs()
    {
        Assert.Null(Miners.PatchAt(_patch.Veins, -_patch.Pointed));
    }

    /// <summary>A miner reaches 7.75 m in a fan ahead of its rear, measured from 1.2 m behind its middle.</summary>
    [Theory]
    [InlineData(0, -8.8, true)]
    [InlineData(0, -9.1, false)]
    [InlineData(4, -6, true)]
    [InlineData(6, -6, false)]
    [InlineData(0, 3, false)]
    public void ASimpleMinerReachesInAFan(double east, double north, bool reaches)
    {
        var at = new Vec(0, 0, -200);
        var turn = Turn.Standing(at, 0);

        Assert.Equal(reaches, new Drill().Covers(at, turn, at + (turn * new Vec(east, 0, north))));
    }

    [Theory]
    [InlineData(5, -14, true)]
    [InlineData(7, -10, false)]
    [InlineData(0, -17, true)]
    [InlineData(0, -18.5, false)]
    [InlineData(0, -1, false)]
    public void AnAdvancedMinerReachesUnderItsArms(double east, double north, bool reaches)
    {
        var at = new Vec(0, 0, -200);
        var turn = Turn.Standing(at, 0);

        Assert.Equal(reaches, new Drill { Advanced = true }.Covers(at, turn, at + (turn * new Vec(east, 0, north))));
    }

    internal static void AssertApart(Ground ground, IReadOnlyList<Spot> spots)
    {
        var rooms = spots.Select(s => s.Kind.Rooms.Select(r => r.At(s.At, s.Turn)).ToList()).ToList();
        for (var i = 0; i < rooms.Count; i++)
        {
            Assert.DoesNotContain(rooms[i], r => ground.Standing.Any(s => s.Touches(r)));
            for (var j = 0; j < i; j++)
            {
                Assert.DoesNotContain(rooms[i], r => rooms[j].Any(o => o.Touches(r)));
            }
        }
    }

    /// <summary>Follows the power from the grid from tower to tower, as the game joins them.</summary>
    internal static void AssertPowered(IEnumerable<Node> grid, IEnumerable<Spot> needy, IEnumerable<Spot> towers)
    {
        var live = grid.ToList();
        var left = towers.Select(t => new Node { At = t.At, Connects = t.Kind.Connects, Powers = t.Kind.Powers }).ToList();
        while (left.FirstOrDefault(t => live.Any(n => n.At.To(t.At) <= Math.Max(n.Connects, t.Connects))) is { } next)
        {
            left.Remove(next);
            live.Add(next);
        }
        Assert.Empty(left);
        Assert.All(needy, s => Assert.Contains(live, n => n.At.To(s.At) <= n.Powers));
    }

    private MinerPlan Plan(int? limit = null)
    {
        return Miners.Plan(_patch.Ground(), _patch.Veins, Pointed, _patch.Drill!, _patch.Tower!, limit);
    }
}
