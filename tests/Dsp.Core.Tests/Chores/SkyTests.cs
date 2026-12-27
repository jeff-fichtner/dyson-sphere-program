using Dsp.Chores;

namespace Dsp.Core.Tests.Chores;

public class SkyTests
{
    private readonly Recorded _place = Recorded.Read("fixtures/chores/sky.json");

    /// <summary>The fixture holds what the game's own ejectors and receivers did at moments through the long run.</summary>
    [Fact]
    public void AtEveryMomentItSaysWhatTheGamesOwnMachinesDid()
    {
        foreach (var did in _place.Machines)
        {
            var orbit = _place.Sky!.Orbits.SingleOrDefault(o => o.Id == did.Orbit);
            var ground = new Ground { Radius = did.At.Length };

            var says = SkyWork.Share(ground, _place.Sky, orbit == null ? _place.Receiver! : _place.Launcher!, orbit, did.At, [did.Time]);

            Assert.Equal(did.Works, says, 2);
        }
        Assert.True(_place.Machines.Count(m => m.Orbit > 0) > 100);
        Assert.True(_place.Machines.Count(m => m.Orbit == 0) > 100);
        Assert.Contains(_place.Machines, m => m.Orbit > 0 && m.Works == 0);
        Assert.Contains(_place.Machines, m => m.Orbit > 0 && m.Works == 1);
    }

    [Fact]
    public void LaunchersStandWhereTheyWorkTheLongest()
    {
        var plan = Plan(_place.Launcher!, 4);

        Assert.Equal(4, plan.Dishes.Count);
        Assert.All(plan.Shares, s => Assert.True(s > plan.Here - 0.02));
        Assert.All(plan.Shares, s => Assert.True(s < plan.Best + 0.02));
        Assert.True(plan.Shares[0] > plan.Shares[3] - 0.02);
    }

    [Fact]
    public void TheOrbitIsTheOneThatDoesBestFromThere()
    {
        var plan = Plan(_place.Launcher!, 1);
        var times = _place.Sky!.Times(SkyWork.Moments);

        Assert.All(_place.Sky.Orbits, o => Assert.True(
            SkyWork.Share(_place.Ground(), _place.Sky, _place.Launcher!, o, plan.Dishes[0].At, times) < plan.Shares[0] + 0.05));
    }

    [Fact]
    public void DishesKeepApartAndGetPower()
    {
        var launchers = Plan(_place.Launcher!, 6);
        var receivers = Plan(_place.Receiver!, 6);

        MinersTests.AssertApart(_place.Ground(), [.. launchers.Dishes, .. launchers.Wires.Towers]);
        MinersTests.AssertApart(_place.Ground(), [.. receivers.Dishes, .. receivers.Wires.Towers]);
        Assert.All(launchers.Dishes, d => Assert.All(launchers.Dishes.Where(o => o != d), o => Assert.True(o.At.To(d.At) > 10.6)));
        MinersTests.AssertPowered(
            [new Node { At = launchers.Wires.Towers[0].At, Connects = 22.5, Powers = 10.5 }], launchers.Dishes, launchers.Wires.Towers.Skip(1));
    }

    /// <summary>The game wants a tower 7.2 m and half its own width from a launcher, and doesn't hold a plan to it against itself.</summary>
    [Fact]
    public void TowersKeepOutOfTheWayOfTheLaunchersTheyServe()
    {
        var plan = Plan(_place.Launcher!, 20);

        Assert.All(plan.Dishes, d => Assert.Contains(plan.Wires.Towers, t => t.At.To(d.At) < _place.Tower!.Powers));
        Assert.All(plan.Wires.Towers, t => Assert.All(plan.Dishes, d => Assert.True(d.At.To(t.At) > 7.63)));
    }

    /// <summary>All the ground is taken but the tower's own place and a gap of half a metre, too small for a coarse look.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    [InlineData(80)]
    public void ALineToTheGridGoesThroughASmallGap(int way)
    {
        var tower = Plan(_place.Launcher!, 1).Wires.Towers.Single().At;
        var up = tower.Unit;
        var ahead = Turn.About(up, way) * (new Vec(0, 1, 0) - (up * up.Y)).Unit;
        var aside = Turn.About(up, 90) * ahead;
        Vec Beyond(double metres, double beside)
        {
            return (tower + (ahead * metres) + (aside * beside)).Unit * tower.Length;
        }
        var gap = Beyond(20, 0);
        _place.Grid = [new Node { At = Beyond(41, 0), Connects = 22.5, Powers = 10.5 }];
        for (var metres = -30; metres <= 60; metres += 2)
        {
            for (var beside = -40; beside <= 40; beside += 2)
            {
                var at = Beyond(metres, beside);
                var room = Math.Min(at.To(tower), at.To(gap)) - 0.5;
                if (room > 0.5)
                {
                    _place.Tower!.Clearances.Add(new Clearance { At = at, Distance = Math.Min(room, 4) });
                }
            }
        }

        var plan = Plan(_place.Launcher!, 1);

        Assert.True(plan.Wires.Connected);
        Assert.Contains(plan.Wires.Towers, t => t.At.To(gap) < 1);
    }

    /// <summary>On a planet that stands upright the sun never leaves the poles' horizon, and is up for half of the day everywhere else.</summary>
    [Fact]
    public void OnAnUprightPlanetAReceiverWorksHalfTheTime()
    {
        var sky = Upright();
        var times = sky.Times(SkyWork.Moments);

        Assert.Equal(0.5, SkyWork.Share(_place.Ground(), sky, _place.Receiver!, null, new Vec(200, 0, 0), times), 1);
        Assert.Equal(0.5, SkyWork.Share(_place.Ground(), sky, _place.Receiver!, null, new Vec(0, 200, 0), times), 3);
    }

    [Fact]
    public void ALargeSphereKeepsReceiversAtThePolesAtFullStrength()
    {
        var sky = Upright();
        sky.Glow = 0.2;

        var plan = SkyWork.Plan(_place.Ground(), sky, _place.Receiver!, _place.Pointed, _place.Tower!, 1);

        Assert.Equal(1, plan.Best, 2);
        Assert.True(Math.Abs(plan.BestAt.Unit.Y) > 0.9);
    }

    [Fact]
    public void ItTellsTheShareAndTheBestPlace()
    {
        var lines = Words.Of(Plan(_place.Launcher!, 2), _place.Pointed, _place.Radius);

        Assert.Matches(@"^2 EM-Rail Ejector: \d+%( to \d+%)? of the time it can shoot, in the long run, at swarm orbit \d$", lines[0]);
        Assert.Contains(lines, l => l.StartsWith("Best on this planet: ", StringComparison.Ordinal));
    }

    [Fact]
    public void ItTellsWhereTheyStandWhenThatIsOutOfSight()
    {
        var plan = Plan(_place.Receiver!, 1);
        var at = plan.Dishes[0].At;
        var up = at.Unit;
        var north = (new Vec(0, 1, 0) - (up * up.Y)).Unit;
        var angle = 60 / _place.Radius;
        var player = ((up * Math.Cos(angle)) + (north * Math.Sin(angle))) * _place.Radius;

        Assert.Contains("The nearest stands 60 m south of you", Words.Of(plan, player, _place.Radius));
        Assert.DoesNotContain(Words.Of(plan, at, _place.Radius), l => l.StartsWith("The nearest stands", StringComparison.Ordinal));
    }

    [Fact]
    public void ALongLineIsBrokenBetweenWords()
    {
        var line = "Ammunition: you carry none. It fires Superalloy Ammo Box, Titanium Ammo Box, Magnum Ammo Box, by hand or from a belt under it";

        var broken = Words.Wrap(line).ToList();

        Assert.Equal(2, broken.Count);
        Assert.All(broken, l => Assert.True(l.Length <= 72));
        Assert.Equal(line, string.Join(' ', broken));
        Assert.True(Math.Abs(broken[0].Length - broken[1].Length) <= 12);
        Assert.Equal(["Esc cancels"], Words.Wrap("Esc cancels"));
        Assert.Equal([new string('m', 100)], Words.Wrap(new string('m', 100)));
    }

    [Fact]
    public void WhatIsShortIsCounted()
    {
        _place.Launcher!.Kind.Carried = 1;

        var plan = Plan(_place.Launcher, 3);

        Assert.Contains(("EM-Rail Ejector", 2), Words.Missing(plan.Dishes));
        Assert.Contains(Words.Of(plan, _place.Pointed, _place.Radius), l => l.StartsWith("Costs 3 EM-Rail Ejector (you carry 1: 2 short)", StringComparison.Ordinal));
    }

    private static Sky Upright()
    {
        return new Sky
        {
            Here = 101,
            Globes = [new Globe { Id = 101, Radius = 200, OrbitRadius = 40000, OrbitPeriod = 3600, DayPeriod = 417 }],
        };
    }

    private SkyPlan Plan(Dish dish, int count)
    {
        return SkyWork.Plan(_place.Ground(), _place.Sky!, dish, _place.Pointed, _place.Tower!, count);
    }
}
