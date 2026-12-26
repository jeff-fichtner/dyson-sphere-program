using Dsp.Chores;

namespace Dsp.Core.Tests.Chores;

public class TurretsTests
{
    private readonly Recorded _place = Recorded.Read("fixtures/chores/outpost.json");

    private List<House> Outpost => Turrets.Outpost(_place.Houses, _place.Pointed);

    private Gun Missile => _place.Guns.Single(g => g.Kind.Item == 3005);

    private Gun Gauss => _place.Guns.Single(g => g.Kind.Item == 3001);

    [Fact]
    public void EveryBuildingIsWithinRangeAndEveryTurretCoveredByAnother()
    {
        var plan = Plan(Gauss);

        Assert.NotEmpty(plan.Turrets);
        Assert.Equal(plan.Houses, plan.Guarded);
        Assert.Equal(0, plan.Alone);
        Assert.True(plan.Ground > 0.95);
    }

    [Fact]
    public void TheRingLeavesNoSideOpen()
    {
        var plan = Plan(Gauss);
        var middle = Outpost.Aggregate(default(Vec), (sum, h) => sum + h.At.Unit).Unit * _place.Radius;
        var guards = plan.Turrets.Select(t => t.At).Concat(_place.Guards.Select(g => g.At)).ToList();
        var turn = Turn.Standing(middle, 0);

        // Seen from the middle, a turret stands to every side.
        for (var side = 0; side < 360; side += 60)
        {
            var toward = turn * (Turn.About(Vec.Up, side) * new Vec(0, 0, 1));
            Assert.Contains(guards, g => (g - middle).Unit.Dot(toward) > 0.6);
        }
    }

    [Fact]
    public void NothingPlannedTouchesWhatStandsOrEachOther()
    {
        var plan = Plan(Gauss);

        MinersTests.AssertApart(_place.Ground(), [.. plan.Turrets, .. plan.Wires.Towers]);
    }

    [Fact]
    public void EveryTurretGetsPower()
    {
        var plan = Plan(Gauss);

        Assert.True(plan.Wires.Connected);
        MinersTests.AssertPowered(_place.Grid, plan.Turrets, plan.Wires.Towers);
    }

    [Fact]
    public void TheFirstTurretStandsTowardsTheNearestBase()
    {
        _place.Guards = [];
        var nest = _place.Threat!.Nests[0];

        var plan = Plan(Gauss);

        var nearest = plan.Turrets.Min(t => t.At.To(nest.At));
        Assert.True(plan.Turrets[0].At.To(nest.At) < nearest + 10);
    }

    [Fact]
    public void ARingThatStandsNeedsNoOther()
    {
        var plan = Plan(Gauss);
        _place.Guards.AddRange(plan.Turrets.Select(t => new Guard { At = t.At, Range = Gauss.Range }));

        var again = Plan(Gauss);

        Assert.Empty(again.Turrets);
        Assert.StartsWith("The ring is closed", Words.Of(again, _place.Threat!)[0]);
    }

    [Fact]
    public void ALongerReachTakesFewerTurrets()
    {
        Assert.True(Plan(Missile).Turrets.Count < Plan(Gauss).Turrets.Count);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(20)]
    public void ItPlacesAsManyAsAskedFor(int count)
    {
        Assert.Equal(count, Plan(Gauss, count).Turrets.Count);
    }

    [Fact]
    public void TowersForTurretsThatAreNotCarriedComeAfterTheOthers()
    {
        Gauss.Kind.Carried = 2;

        var plan = Plan(Gauss);

        Assert.True(plan.Wires.ForCarried < plan.Wires.Towers.Count);
        MinersTests.AssertPowered(_place.Grid, plan.Turrets.Take(2), plan.Wires.Towers.Take(plan.Wires.ForCarried));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void OneMoreTurretNeverGuardsLess(int more)
    {
        // An outpost so wide that the ring doesn't reach its middle.
        var flat = Turn.Standing(_place.Pointed, 0);
        var houses = Enumerable.Range(-7, 15)
            .SelectMany(i => Enumerable.Range(-7, 15).Select(j => new Vec(i * 8, 0, j * 8)))
            .Where(at => at.Length < 57)
            .Select(at => new House { At = (_place.Pointed + (flat * at)).Unit * _place.Radius, Size = 2 })
            .ToList();
        var ground = new Ground { Radius = _place.Radius, Player = _place.Pointed, Reach = 200 };
        TurretPlan Round(int? limit)
        {
            return Turrets.Plan(ground, houses, [], new Threat(), Gauss, _place.Tower!, limit);
        }
        var plain = Round(null);
        Assert.Equal(houses.Count, plain.Guarded);

        var asked = Round(plain.Turrets.Count + more);

        Assert.Equal(plain.Turrets.Count + more, asked.Turrets.Count);
        Assert.True(asked.Guarded >= (more < 0 ? Round(plain.Turrets.Count + more - 1).Guarded : houses.Count));
    }

    [Fact]
    public void ALonelyBuildingFarOffIsNoPartOfTheOutpost()
    {
        var far = new House { At = Turn.About(Vec.Up, 14) * _place.Pointed, Size = 1 };
        _place.Houses.RemoveAll(h => h.At.To(far.At) < 30);
        _place.Houses.Add(far);

        Assert.DoesNotContain(far, Outpost);
    }

    [Fact]
    public void WithoutABuildingThereIsNoOutpost()
    {
        Assert.Empty(Turrets.Outpost(_place.Houses, -_place.Pointed));
    }

    [Fact]
    public void WhatIsCarriedComesFirst()
    {
        // Four missile turrets are carried, and nothing else that shoots.
        Assert.Equal(3005, Turrets.Order(_place.Guns, _place.Threat!)[0].Kind.Item);
    }

    [Fact]
    public void AgainstAHiveATurretThatHitsSpaceGoesBeforeOneThatNeedsNoAmmunition()
    {
        _place.Guns.ForEach(g => g.Kind.Carried = 5);
        var from = new Threat { DarkFog = true, FromSpace = true };

        Assert.Equal(3002, Turrets.Order(_place.Guns, _place.Threat!)[0].Kind.Item);
        Assert.Equal(3005, Turrets.Order(_place.Guns, from)[0].Kind.Item);
    }

    [Fact]
    public void AnArmedTurretGoesBeforeOneWithNothingToFire()
    {
        _place.Guns.ForEach(g => g.Kind.Carried = g.Kind.Item is 3001 or 3005 ? 5 : 0);
        Missile.Ammunition.ForEach(a => a.Carried = 0);
        Gauss.Ammunition[0].Carried = 100;

        Assert.Equal(3001, Turrets.Order(_place.Guns, _place.Threat!)[0].Kind.Item);
    }

    [Fact]
    public void WhatIsNeitherCarriedNorResearchedIsNoChoice()
    {
        _place.Guns.ForEach(g => (g.Kind.Carried, g.Kind.Known) = (0, false));

        Assert.Empty(Turrets.Order(_place.Guns, _place.Threat!));
    }

    [Fact]
    public void ItTellsAboutAmmunitionAndPower()
    {
        Missile.Ammunition.ForEach(a => a.Carried = 0);

        var lines = Words.Of(Plan(Missile), _place.Threat!);

        Assert.Contains(lines, l => l.StartsWith("Ammunition: you carry none. It fires", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("Each uses 600 kW while it fires"));
        Assert.Contains(lines, l => l.StartsWith("The nearest Dark Fog base is level 3", StringComparison.Ordinal));
    }

    private TurretPlan Plan(Gun gun, int? limit = null)
    {
        return Turrets.Plan(_place.Ground(), Outpost, _place.Guards, _place.Threat!, gun, _place.Tower!, limit);
    }
}
