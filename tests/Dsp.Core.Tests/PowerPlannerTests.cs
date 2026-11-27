using Dsp.Core.Planning;

namespace Dsp.Core.Tests;

public class PowerPlannerTests
{
    private static PowerOption Option(IReadOnlyList<PowerOption> plan, string generator, string? fuel = null)
    {
        return plan.Single(o => o.Generator == generator && o.Fuel == fuel);
    }

    [Fact]
    public void ThermalPlants_OnCoal_BurnOneCoalASecondEachAtFullOutput()
    {
        // 2.16 MW each from 2.7 MW of fuel: coal's 2.7 MJ lasts a second.
        var plan = PowerPlanner.Plan(Fixtures.Data, 10 * 2.16e6);

        var coal = Option(plan, "Thermal Power Plant", "Coal");
        Assert.Equal(10, coal.Count);
        Assert.Equal(2.16, coal.MegawattsEach);
        Assert.Equal(600, coal.FuelPerMinute);
    }

    [Fact]
    public void MiniFusion_OnDeuteronRods_BurnsOneRodEveryFortySeconds()
    {
        var plan = PowerPlanner.Plan(Fixtures.Data, 15e6);

        var fusion = Option(plan, "Mini Fusion Power Plant", "Deuteron Fuel Rod");
        Assert.Equal(1, fusion.Count);
        Assert.Equal(1.5, fusion.FuelPerMinute);
    }

    [Fact]
    public void Counts_RoundUpToWholeGenerators_AndFuelFollowsThePowerAsked()
    {
        var plan = PowerPlanner.Plan(Fixtures.Data, 3e6);

        var coal = Option(plan, "Thermal Power Plant", "Coal");
        Assert.Equal(2, coal.Count);
        Assert.Equal(83.333, coal.FuelPerMinute);
        Assert.Equal(10, Option(plan, "Wind Turbine").Count);
    }

    [Fact]
    public void EachFuelledGenerator_IsListedOncePerFuelItTakes()
    {
        var plan = PowerPlanner.Plan(Fixtures.Data, 100e6);

        Assert.Contains(plan, o => o.Generator == "Thermal Power Plant" && o.Fuel == "Hydrogen Fuel Rod");
        Assert.Contains(plan, o => o.Generator == "Artificial Star" && o.Fuel == "Antimatter Fuel Rod");
        Assert.DoesNotContain(plan, o => o.Generator == "Thermal Power Plant" && o.Fuel == "Deuteron Fuel Rod");
        Assert.DoesNotContain(plan, o => o.Fuel == "Accumulator (full)");
    }

    [Fact]
    public void WindSolarGeothermalAndRayReceivers_SayWhatTheirOutputDependsOn()
    {
        var plan = PowerPlanner.Plan(Fixtures.Data, 10e6);

        Assert.Contains("wind", Option(plan, "Wind Turbine").Note, StringComparison.Ordinal);
        Assert.Contains("light", Option(plan, "Solar Panel").Note, StringComparison.Ordinal);
        Assert.Contains("heat", Option(plan, "Geothermal Power Station").Note, StringComparison.Ordinal);
        Assert.Contains("Dyson sphere", Option(plan, "Ray Receiver").Note, StringComparison.Ordinal);
    }

    [Fact]
    public void WithWhatASaveCanBuild_OnlyThoseGeneratorsAreListed()
    {
        var wind = Fixtures.Data.FindItem("Wind Turbine").Id;

        var plan = PowerPlanner.Plan(Fixtures.Data, 1e6, id => id == wind);

        Assert.All(plan, o => Assert.Equal("Wind Turbine", o.Generator));
        Assert.Equal(4, Assert.Single(plan).Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    public void NoPower_IsRefused(double watts)
    {
        Assert.Throws<PlanException>(() => PowerPlanner.Plan(Fixtures.Data, watts));
    }
}
