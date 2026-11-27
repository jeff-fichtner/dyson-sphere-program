using Dsp.Core.Game;

namespace Dsp.Core.Planning;

/// <summary>
/// One way to make a given amount of power: a kind of generator, how many of it, and for a fuelled
/// one, the fuel and how much of it burns each minute. <see cref="Note"/> says what the figure
/// depends on that the game data alone can't tell (wind, light, heat, a Dyson sphere).
/// </summary>
public sealed record PowerOption(
    int GeneratorItemId,
    string Generator,
    double MegawattsEach,
    int Count,
    int? FuelItemId,
    string? Fuel,
    double? FuelPerMinute,
    string? Note);

/// <summary>The ways to make a given amount of power, from the game's own generator and fuel tables.</summary>
public static class PowerPlanner
{
    /// <summary>
    /// Every generator (those <paramref name="canBuild"/> allows, or all) with the count that makes
    /// <paramref name="watts"/> at its full output; a fuelled generator once per fuel it takes, with
    /// the fuel burned per minute while making exactly that power. Fuelled generators come first,
    /// each kind's fuels by how little of them burns.
    /// </summary>
    public static IReadOnlyList<PowerOption> Plan(GameData data, double watts, Func<int, bool>? canBuild = null)
    {
        if (!(watts > 0) || double.IsInfinity(watts))
        {
            throw new PlanException($"{watts / 1e6} MW is not an amount of power to plan for");
        }
        var options = new List<PowerOption>();
        foreach (var building in data.Buildings.Where(b => b.Power is { Generator: true, GenEnergyPerTick: > 0 }))
        {
            if (canBuild is not null && !canBuild(building.ItemId))
            {
                continue;
            }
            var power = building.Power!;
            var each = power.GenWatts;
            var count = (int)Math.Ceiling((watts / each) - 1e-9);
            if (power.FuelMask != 0)
            {
                // At exactly the planned output the generators burn fuel energy in the ratio of their fuel draw to their output.
                var fuelWatts = watts * power.UseFuelPerTick / power.GenEnergyPerTick;
                foreach (var fuel in data.Items.Where(i => (i.FuelType & power.FuelMask) != 0 && i.HeatValue > 0))
                {
                    options.Add(new PowerOption(building.ItemId, building.Name, Round(each / 1e6), count, fuel.Id, fuel.Name,
                        Round(fuelWatts * 60 / fuel.HeatValue), null));
                }
                continue;
            }
            var note = power switch
            {
                { Wind: true } => "Output scales with the planet's wind strength; the count is for a planet at full strength",
                { Photovoltaic: true } => "Output scales with the star's light and stops at night unless the planet is tidally locked; the count is at full light",
                { Geothermal: true } => "Output scales with the heat where it stands (built on a lava vein); the count is at full strength",
                { Gamma: true } => "Power comes from a Dyson sphere around the star; the count is at full output",
                _ => null,
            };
            options.Add(new PowerOption(building.ItemId, building.Name, Round(each / 1e6), count, null, null, null, note));
        }
        return options
            .OrderBy(o => o.FuelItemId is null ? 1 : 0)
            .ThenByDescending(o => o.MegawattsEach)
            .ThenBy(o => o.FuelPerMinute ?? 0)
            .ToList();
    }

    private static double Round(double value)
    {
        return Math.Round(value, 3);
    }
}
