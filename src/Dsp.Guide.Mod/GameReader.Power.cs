using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Guide;
using UnityEngine;

namespace Dsp.Guide.Mod;

internal sealed partial class GameReader
{
    /// <summary>How many parts a turn of the planet is looked at in, to see the night coming.</summary>
    private const int Hours = 24;

    private IEnumerable<int> Grids(PlanetFactory factory, PlanetFacts facts)
    {
        var power = factory.powerSystem;
        var suns = Suns(factory.planet, out var hourSeconds);
        var steps = 0;
        for (var n = 1; n < power.netCursor; n++)
        {
            var net = power.netPool[n];
            if (net == null || net.id != n || net.consumers.Count == 0)
            {
                continue;
            }
            var grid = new GridFacts { Served = Math.Min(1, net.consumerRatio), Solar = new double[Hours], HourSeconds = hourSeconds };
            for (var i = 0; i < net.consumers.Count; i++)
            {
                if (++steps % (Piece * 5) == 0)
                {
                    yield return 0;
                }
                grid.Required += Megawatts(power.consumerPool[net.consumers[i]].requiredEnergy);
            }
            for (var i = 0; i < net.generators.Count; i++)
            {
                if (++steps % Piece == 0)
                {
                    yield return 0;
                }
                Generator(factory, facts, grid, net.generators[i], suns);
            }
            if (net.id != n || net.consumers.Count == 0)
            {
                // It was taken down or joined to another while it was read.
                continue;
            }
            foreach (var node in net.nodes)
            {
                ref var tower = ref power.nodePool[node.id];
                grid.Charging += tower.id == node.id && tower.isCharger ? Megawatts(tower.requiredEnergy) : 0;
            }
            foreach (var id in net.accumulators)
            {
                grid.Stored += power.accPool[id].curEnergy / 1e6;
                grid.StoredMost += power.accPool[id].maxEnergy / 1e6;
            }
            foreach (var id in net.exchangers)
            {
                var exchanger = power.excPool[id];
                if (exchanger.state <= -1)
                {
                    var able = exchanger.CalculateActualEnergyPerTick(isOutput: true);
                    var next = exchanger.fullCount > 0 && exchanger.emptyCount < 20;
                    grid.Steady += Megawatts(next ? able : Math.Min(able, exchanger.currPoolEnergy));
                }
            }
            if (net.generators.Count > 0)
            {
                grid.At ??= At(factory, power.genPool[net.generators[0]].entityId);
            }
            else
            {
                grid.At = At(factory, power.consumerPool[net.consumers[0]].entityId);
            }
            facts.Grids.Add(grid);
        }
    }

    private static void Generator(PlanetFactory factory, PlanetFacts facts, GridFacts grid, int id, Vector3[] suns)
    {
        ref var plant = ref factory.powerSystem.genPool[id];
        var item = factory.entityPool[plant.entityId].protoId;
        var full = Megawatts(plant.genEnergyPerTick);
        Count(grid.Generators, item, 1);
        if (plant.wind)
        {
            grid.Steady += full * factory.planet.windStrength;
        }
        else if (plant.photovoltaic)
        {
            for (var hour = 0; hour < Hours; hour++)
            {
                var sun = suns[hour];
                // The game's own curve: full light from a little above the horizon, none from a little below.
                var light = Mathf.Clamp01((((sun.x * plant.x) + (sun.y * plant.y) + (sun.z * plant.z)) * 2.5f) + 0.8572445f);
                grid.Solar[hour] += full * light * factory.planet.luminosity;
            }
        }
        else if (plant.gamma)
        {
            if (plant.productId > 0)
            {
                facts.Launchers.ReceiversForPhotons++;
            }
            else
            {
                facts.Launchers.ReceiversForPower++;
                facts.Launchers.ReceiverAt ??= At(factory, plant.entityId);
                // What the swarm and the sphere left for it in the last tick.
                grid.Steady += Megawatts(plant.capacityCurrentTick);
            }
        }
        else if (plant.geothermal)
        {
            grid.Steady += full * plant.gthStrength * plant.gthAffectStrength * plant.warmup;
        }
        else if (plant.fuelEnergy > 0 || plant.fuelCount > 0)
        {
            // Sprayed fuel, and that of the strange kind, gives more. The game works it out at its first tick.
            grid.Steady += plant.capacityCurrentTick > 0 ? Megawatts(plant.capacityCurrentTick) : full;
        }
        else
        {
            Count(grid.Cold, item, 1);
            grid.ColdAt ??= At(factory, plant.entityId);
        }
    }

    /// <summary>Where the sun stands over a planet at each hour of one turn, the first being now.</summary>
    private static Vector3[] Suns(PlanetData planet, out double hourSeconds)
    {
        var now = planet.runtimeLocalSunDirection.normalized;
        var year = planet.orbitAroundPlanet?.orbitalPeriod ?? planet.orbitalPeriod;
        // The way round the star turns the sun back a little; a planet that turns as it goes round keeps one side to it.
        var turnsPerSecond = (1 / planet.rotationPeriod) - (1 / year);
        var still = Math.Abs(turnsPerSecond) < 1e-7;
        hourSeconds = still ? 3600.0 / Hours : 1 / Math.Abs(turnsPerSecond) / Hours;
        var step = still ? 0 : (float)(Math.Sign(turnsPerSecond) * 2 * Math.PI / Hours);
        return Enumerable
            .Range(0, Hours)
            .Select(hour => Turned(now, step * hour))
            .ToArray();
    }

    private static Vector3 Turned(Vector3 sun, float angle)
    {
        var cos = Mathf.Cos(angle);
        var sin = Mathf.Sin(angle);
        return new Vector3((sun.x * cos) + (sun.z * sin), sun.y, (sun.z * cos) - (sun.x * sin));
    }
}
