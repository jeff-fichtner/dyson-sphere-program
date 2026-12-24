using System.Collections.Generic;
using System.Linq;
using Dsp.Guide;
using UnityEngine;

namespace Dsp.Guide.Mod;

internal sealed partial class GameReader
{
    /// <summary>A machine on a grid that serves less than this stands still, as the game has it.</summary>
    private const float Standstill = PowerSystem.kOffPower;

    /// <summary>The kinds of machine in a group, to name it after the most common.</summary>
    private readonly Dictionary<MachineGroup, Dictionary<int, int>> _kinds = [];

    private IEnumerable<int> Factory(PlanetFactory factory, PlanetFacts facts, bool darkFog)
    {
        _kinds.Clear();
        var parts = new[]
        {
            Assemblers(factory, facts),
            Labs(factory, facts),
            Miners(factory, facts),
            Fractionators(factory, facts),
            Launchers(factory, facts),
            Stores(factory, facts),
            Veins(factory, facts),
            Grids(factory, facts),
            darkFog ? Defence(factory, facts) : [],
        };
        foreach (var part in parts)
        {
            foreach (var step in part)
            {
                yield return step;
            }
            yield return 0;
        }
        foreach (var group in _kinds)
        {
            group.Key.Machine = group.Value.OrderByDescending(k => k.Value).First().Key;
        }
        Rates(factory, facts);
    }

    private IEnumerable<int> Assemblers(PlanetFactory factory, PlanetFacts facts)
    {
        for (var i = 1; i < factory.factorySystem.assemblerCursor; i++)
        {
            if (i % Piece == 0)
            {
                yield return 0;
            }
            Assembler(factory, facts, i);
        }
    }

    private void Assembler(PlanetFactory factory, PlanetFacts facts, int index)
    {
        ref var machine = ref factory.factorySystem.assemblerPool[index];
        if (machine.id != index)
        {
            return;
        }
        if (machine.recipeId == 0)
        {
            facts.Unset++;
            facts.UnsetAt ??= At(factory, machine.entityId);
            return;
        }
        var recipe = machine.recipeExecuteData;
        var trouble = Powered(factory, machine.pcId);
        var group = Group(facts.Machines, machine.recipeId);
        // The most a machine keeps of what it made, by its kind.
        var most = machine.recipeType switch
        {
            ERecipeType.Smelt => 100,
            ERecipeType.Assemble => 9 * recipe.productCounts[0],
            _ => 19 * recipe.productCounts[0],
        };
        var waits = !machine.replicating || machine.time >= recipe.timeSpend;
        if (trouble == Trouble.None && waits)
        {
            trouble = Waiting(group, recipe, machine.served, machine.produced, most, machine.replicating);
        }
        Tell(group, trouble, factory, machine.entityId, 3600.0 * machine.speed / recipe.timeSpend);
    }

    /// <summary>What a machine that makes nothing waits for, noted on its group.</summary>
    private static Trouble Waiting(MachineGroup group, RecipeExecuteData recipe, int[] served, int[] produced, int most, bool replicating)
    {
        var full = false;
        for (var i = 0; i < recipe.products.Length; i++)
        {
            if (produced[i] + recipe.productCounts[i] > most)
            {
                full = true;
                Count(group.Blocked, recipe.products[i], 1);
            }
        }
        if (full)
        {
            return Trouble.Full;
        }
        if (replicating)
        {
            return Trouble.None;
        }
        var starved = false;
        for (var i = 0; i < recipe.requires.Length; i++)
        {
            if (served[i] < recipe.requireCounts[i])
            {
                starved = true;
                Count(group.Missing, recipe.requires[i], 1);
            }
        }
        return starved ? Trouble.Starved : Trouble.None;
    }

    private IEnumerable<int> Labs(PlanetFactory factory, PlanetFacts facts)
    {
        for (var i = 1; i < factory.factorySystem.labCursor; i++)
        {
            if (i % Piece == 0)
            {
                yield return 0;
            }
            Lab(factory, facts, i);
        }
    }

    private void Lab(PlanetFactory factory, PlanetFacts facts, int index)
    {
        ref var lab = ref factory.factorySystem.labPool[index];
        if (lab.id != index)
        {
            return;
        }
        var trouble = Powered(factory, lab.pcId);
        if (lab.researchMode)
        {
            var at = At(factory, lab.entityId);
            facts.Labs.Count++;
            facts.Labs.At ??= at;
            if (trouble != Trouble.None)
            {
                facts.Labs.NoPower++;
                facts.Labs.NoPowerAt ??= at;
            }
            for (var i = 0; i < LabComponent.matrixIds.Length; i++)
            {
                var matrix = LabComponent.matrixIds[i];
                // A lab keeps its matrices in points, 3,600 to one.
                if (lab.matrixServed != null && lab.matrixServed[i] >= 100)
                {
                    Count(facts.Labs.With, matrix, 1);
                }
                else if (!facts.Labs.Without.ContainsKey(matrix))
                {
                    facts.Labs.Without[matrix] = at;
                }
            }
        }
        else if (lab.recipeId > 0)
        {
            var recipe = lab.recipeExecuteData;
            var group = Group(facts.Machines, lab.recipeId);
            if (trouble == Trouble.None && (!lab.replicating || lab.time >= recipe.timeSpend))
            {
                trouble = Waiting(group, recipe, lab.served, lab.produced, 10 * ((lab.speed + 9999) / 10000), lab.replicating);
            }
            Tell(group, trouble, factory, lab.entityId, 3600.0 * lab.speed / recipe.timeSpend);
        }
        else
        {
            facts.Unset++;
            facts.UnsetAt ??= At(factory, lab.entityId);
        }
    }

    private IEnumerable<int> Miners(PlanetFactory factory, PlanetFacts facts)
    {
        for (var i = 1; i < factory.factorySystem.minerCursor; i++)
        {
            if (i % Piece == 0)
            {
                yield return 0;
            }
            Miner(factory, facts, i);
        }
    }

    private void Miner(PlanetFactory factory, PlanetFacts facts, int index)
    {
        ref var miner = ref factory.factorySystem.minerPool[index];
        if (miner.id != index)
        {
            return;
        }
        var oil = 0f;
        var item = miner.type == EMinerType.Water ? factory.planet.waterItemId : miner.productId;
        for (var i = 0; miner.veins != null && i < miner.veinCount; i++)
        {
            ref var vein = ref factory.veinPool[miner.veins[i]];
            item = item > 0 ? item : vein.productId;
            oil += vein.amount * VeinData.oilSpeedMultiplier;
        }
        if (item <= 0)
        {
            // It never dug anything, and nothing is left to say what it was for.
            return;
        }
        var trouble = Powered(factory, miner.pcId);
        if (miner.type != EMinerType.Water && miner.veinCount == 0)
        {
            trouble = Trouble.Dry;
        }
        else if (trouble == Trouble.None && miner.productCount >= MinerComponent.kMaxStack)
        {
            trouble = Trouble.Full;
        }
        var many = miner.type switch
        {
            EMinerType.Vein => miner.veinCount,
            EMinerType.Oil => oil,
            _ => 1f,
        };
        var group = Group(facts.Miners, item);
        if (trouble == Trouble.Full)
        {
            Count(group.Blocked, item, 1);
        }
        Tell(group, trouble, factory, miner.entityId, 3600.0 * miner.speed * _data.history.miningSpeedScale * many / miner.period);
    }

    private IEnumerable<int> Fractionators(PlanetFactory factory, PlanetFacts facts)
    {
        for (var i = 1; i < factory.factorySystem.fractionatorCursor; i++)
        {
            if (i % Piece == 0)
            {
                yield return 0;
            }
            Fractionator(factory, facts, i);
        }
    }

    private void Fractionator(PlanetFactory factory, PlanetFacts facts, int index)
    {
        ref var machine = ref factory.factorySystem.fractionatorPool[index];
        if (machine.id != index)
        {
            return;
        }
        var recipe = LDB.recipes.Select(_fractionating);
        var group = Group(facts.Machines, _fractionating);
        var trouble = Powered(factory, machine.pcId);
        if (trouble == Trouble.None && machine.productOutputCount >= machine.productOutputMax)
        {
            trouble = Trouble.Full;
            Count(group.Blocked, recipe.Results[0], 1);
        }
        else if (trouble == Trouble.None && machine.fluidInputCount <= 0)
        {
            trouble = Trouble.Starved;
            Count(group.Missing, recipe.Items[0], 1);
        }
        Tell(group, trouble, factory, machine.entityId, _play.FractionatorMakes / recipe.ResultCounts[0]);
    }

    private static IEnumerable<int> Launchers(PlanetFactory factory, PlanetFacts facts)
    {
        var launch = facts.Launchers;
        for (var i = 1; i < factory.factorySystem.ejectorCursor; i++)
        {
            var ejector = factory.factorySystem.ejectorPool[i];
            if (ejector.id == i)
            {
                launch.Ejectors++;
                launch.EjectorsEmpty += ejector.bulletCount == 0 ? 1 : 0;
                launch.EjectorsUnset += ejector.orbitId == 0 && !ejector.autoOrbit ? 1 : 0;
                launch.EjectorAt ??= At(factory, ejector.entityId);
            }
        }
        yield return 0;
    }

    /// <summary>Boxes, tanks and stations, and what stations collect from a gas giant.</summary>
    private IEnumerable<int> Stores(PlanetFactory factory, PlanetFacts facts)
    {
        for (var i = 1; i < factory.factoryStorage.storageCursor; i++)
        {
            if (i % Piece == 0)
            {
                yield return 0;
            }
            var box = factory.factoryStorage.storagePool[i];
            if (box?.grids == null || box.id != i)
            {
                continue;
            }
            foreach (var grid in box.grids)
            {
                Stock(factory, facts, box.entityId, grid.itemId, grid.count);
            }
        }
        for (var i = 1; i < factory.factoryStorage.tankCursor; i++)
        {
            var tank = factory.factoryStorage.tankPool[i];
            if (tank.id == i)
            {
                Stock(factory, facts, tank.entityId, tank.fluidId, tank.fluidCount);
            }
        }
        yield return 0;
        for (var i = 1; i < factory.transport.stationCursor; i++)
        {
            if (i % Piece == 0)
            {
                yield return 0;
            }
            var station = factory.transport.stationPool[i];
            if (station?.storage == null || station.id != i)
            {
                continue;
            }
            foreach (var slot in station.storage)
            {
                Stock(factory, facts, station.entityId, slot.itemId, slot.count);
            }
            for (var c = 0; station.isCollector && c < station.collectionIds.Length; c++)
            {
                var perMinute = station.collectionPerTick[c] * 3600.0 * _data.history.miningSpeedScale;
                Tell(Group(facts.Miners, station.collectionIds[c]), Trouble.None, factory, station.entityId, perMinute);
            }
        }
    }

    private static void Stock(PlanetFactory factory, PlanetFacts facts, int entity, int item, int count)
    {
        if (item <= 0 || count <= 0)
        {
            return;
        }
        if (!facts.Stock.TryGetValue(item, out var stock))
        {
            stock = new StockFacts();
            facts.Stock[item] = stock;
        }
        stock.Count += count;
        if (count > stock.Most)
        {
            stock.Most = count;
            stock.At = At(factory, entity);
        }
    }

    /// <summary>The planet's ore, with how many veins of each patch have a miner.</summary>
    private IEnumerable<int> Veins(PlanetFactory factory, PlanetFacts facts)
    {
        var worked = new Dictionary<int, int>();
        for (var i = 1; i < factory.veinCursor; i++)
        {
            if (i % (Piece * 5) == 0)
            {
                yield return 0;
            }
            ref var vein = ref factory.veinPool[i];
            if (vein.id == i && vein.minerCount > 0)
            {
                Count(worked, vein.groupIndex, 1);
            }
        }
        Patches(factory.planet, facts);
        var groups = factory.veinGroups;
        var at = 0;
        for (var i = 1; i < groups.Length; i++)
        {
            if (!groups[i].isNull && groups[i].count > 0 && LDB.veins.Select((int)groups[i].type) != null)
            {
                facts.Patches[at].Worked = worked.TryGetValue(i, out var count) ? count : 0;
                at++;
            }
        }
    }

    /// <summary>What was made and used, from the statistics window's ten minutes.</summary>
    private static void Rates(PlanetFactory factory, PlanetFacts facts)
    {
        const int TenMinutes = 2;
        const int Used = TenMinutes + 7;
        var minutes = Mathf.Clamp(GameMain.gameTick / 3600f, 1, 10);
        var products = GameMain.data.statistics.production.factoryStatPool[factory.index];
        for (var i = 1; i < products.productCursor; i++)
        {
            var product = products.productPool[i];
            if (product.total[TenMinutes] > 0)
            {
                facts.Made[product.itemId] = product.total[TenMinutes] / minutes;
            }
            if (product.total[Used] > 0)
            {
                facts.Used[product.itemId] = product.total[Used] / minutes;
            }
        }
    }

    private static Trouble Powered(PlanetFactory factory, int consumer)
    {
        if (consumer <= 0)
        {
            return Trouble.None;
        }
        var net = factory.powerSystem.consumerPool[consumer].networkId;
        if (net <= 0)
        {
            return Trouble.Unplugged;
        }
        return factory.powerSystem.netPool[net].consumerRatio < Standstill ? Trouble.NoPower : Trouble.None;
    }

    private static MachineGroup Group(Dictionary<int, MachineGroup> groups, int key)
    {
        if (!groups.TryGetValue(key, out var group))
        {
            group = new MachineGroup();
            groups[key] = group;
        }
        return group;
    }

    private void Tell(MachineGroup group, Trouble trouble, PlanetFactory factory, int entity, double capacity)
    {
        group.Count++;
        group.Capacity += capacity;
        group.States[trouble] = group.In(trouble) + 1;
        if (!group.At.ContainsKey(trouble))
        {
            group.At[trouble] = At(factory, entity);
        }
        if (!_kinds.TryGetValue(group, out var kinds))
        {
            kinds = [];
            _kinds[group] = kinds;
        }
        Count(kinds, factory.entityPool[entity].protoId, 1);
    }

    private static Place At(PlanetFactory factory, int entity)
    {
        return Spot(factory.planetId, factory.entityPool[entity].pos);
    }
}
