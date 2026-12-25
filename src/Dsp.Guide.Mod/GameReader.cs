using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Guide;
using UnityEngine;

namespace Dsp.Guide.Mod;

/// <summary>
/// Reads the running game into facts, a piece at a time: every step of <see cref="Read"/> is short, so that a look at
/// a large factory is spread over many frames. It only reads.
/// </summary>
internal sealed partial class GameReader
{
    /// <summary>How many machines are looked at in one step.</summary>
    private const int Piece = 200;

    private const double UnitsInLightYear = 2400000;

    /// <summary>How far a player on foot sees veins, in metres.</summary>
    private const double Sight = 150;

    private readonly Playbook _play;
    private readonly int _fractionating;
    private GameData _data = null!;

    public GameReader(Playbook play)
    {
        _play = play;
        _fractionating = LDB.recipes.dataArray
            .Where(r => r.Type == ERecipeType.Fractionate)
            .Select(r => r.ID)
            .First();
    }

    /// <summary>The last look that was finished; null before the first.</summary>
    public Facts? Latest { get; private set; }

    public static double Megawatts(double perTick)
    {
        return perTick * 60 / 1e6;
    }

    /// <summary>One look at the game. It is done when the steps end, and <see cref="Latest"/> then holds it.</summary>
    public IEnumerable<int> Read(GameData data)
    {
        _data = data;
        var history = data.history;
        var facts = new Facts
        {
            Tick = GameMain.gameTick,
            DarkFog = data.gameDesc.isCombatMode && !history.combatSettings.isEnemyPassive,
            MissionDone = history.missionAccomplished,
            OrePerItem = history.miningCostRate,
            Player = Player(data),
            Research = Research(history),
            DysonPower = data.dysonSpheres.Where(s => s != null).Sum(s => Megawatts(s.energyGenCurrentTick)),
        };
        yield return 0;

        var stars = new HashSet<int>();
        for (var i = 0; i < data.factoryCount; i++)
        {
            var factory = data.factories[i];
            if (factory?.factorySystem == null || factory.entityCount == 0)
            {
                continue;
            }
            var planet = Planet(factory.planet);
            planet.Built = true;
            facts.Planets.Add(planet);
            stars.Add(factory.planet.star.id);
            foreach (var step in Factory(factory, planet, facts.DarkFog))
            {
                yield return step;
            }
        }
        foreach (var star in data.galaxy.stars)
        {
            foreach (var planet in star.planets.Where(p => (p.factory == null || p.factory.entityCount == 0) && (Seen(p) || p == data.localPlanet)))
            {
                var seen = Planet(planet);
                Patches(planet, seen);
                facts.Planets.Add(seen);
            }
            yield return 0;
        }
        if (facts.DarkFog)
        {
            foreach (var star in stars)
            {
                Hives(data.galaxy.StarById(star), facts);
            }
        }
        Latest = facts;
    }

    private PlanetFacts Planet(PlanetData planet)
    {
        return new PlanetFacts
        {
            Id = planet.id,
            Name = planet.displayName,
            Star = planet.star.id,
            StarName = planet.star.displayName,
            Away = _data.localStar == planet.star ? 0 : LightYears(planet.star.uPosition),
            Wind = planet.windStrength,
            Sun = planet.luminosity,
            Sea = planet.waterItemId > 0 ? planet.waterItemId : 0,
            Gas = planet.type == EPlanetType.Gas,
        };
    }

    private double LightYears(VectorLF3 to)
    {
        return (to - _data.mainPlayer.uPosition).magnitude / UnitsInLightYear;
    }

    /// <summary>Whether the game shows the player how much ore a planet has, by the rule of its planet window.</summary>
    private bool Seen(PlanetData planet)
    {
        var level = _data.history.universeObserveLevel;
        if (!planet.scanned)
        {
            return false;
        }
        if (planet == _data.localPlanet || planet.factory != null)
        {
            return level >= 1;
        }
        if (planet.star == _data.localStar)
        {
            return level >= 2;
        }
        return level >= ((planet.uPosition - _data.mainPlayer.uPosition).magnitude < 14400000 ? 3 : 4);
    }

    /// <summary>The player as they are now: where, how much energy, and what they carry.</summary>
    public PlayerFacts Player(GameData data)
    {
        var player = data.mainPlayer;
        var mecha = player.mecha;
        var planet = data.localPlanet;
        var fuel = mecha.reactorEnergy;
        foreach (var grid in mecha.reactorStorage.grids)
        {
            if (grid.itemId > 0 && grid.count > 0)
            {
                fuel += (double)LDB.items.Select(grid.itemId).HeatValue * grid.count;
            }
        }
        var facts = new PlayerFacts
        {
            Planet = planet?.id ?? 0,
            Star = _data.localStar?.id ?? 0,
            At = planet == null ? null : Spot(planet.id, player.position),
            Energy = mecha.coreEnergy / mecha.coreEnergyCap,
            Fuel = fuel / mecha.coreEnergyCap,
            CanSail = mecha.thrusterLevel >= 2,
            CanWarp = mecha.thrusterLevel >= 3,
        };
        foreach (var grid in player.package.grids)
        {
            Count(facts.Bag, grid.itemId, grid.count);
        }
        if (player.deliveryPackage.unlocked)
        {
            foreach (var grid in player.deliveryPackage.grids)
            {
                Count(facts.Bag, grid.itemId, grid.count);
            }
        }
        facts.Bag.TryGetValue(_play.Mecha.Warper, out var warpers);
        facts.Warpers = warpers + mecha.warpStorage.grids.Where(g => g.itemId == _play.Mecha.Warper).Sum(g => g.count);

        // Planets are numbered from their star's number times 100; above a million are the Dark Fog's hives.
        var target = player.navigation._indicatorAstroId;
        var star = target is > 100 and < 1000000 ? _data.galaxy.StarById(target / 100) : null;
        if (star != null)
        {
            facts.HeadedFor = star.id;
            facts.HeadedForName = star.displayName;
            facts.HeadedForAway = LightYears(star.uPosition);
        }
        return facts;
    }

    private static ResearchFacts Research(GameHistoryData history)
    {
        var facts = new ResearchFacts
        {
            Current = history.currentTech,
            Queue = history.techQueue.Where(t => t > 0).ToList(),
            Recipes = [.. history.recipeUnlocked],
        };
        foreach (var tech in history.techStates)
        {
            if (tech.Value.unlocked)
            {
                facts.Done.Add(tech.Key);
            }
        }
        if (history.currentTech > 0 && history.techStates.TryGetValue(history.currentTech, out var state))
        {
            facts.Needed = state.hashNeeded;
            facts.Uploaded = state.hashUploaded;
        }
        return facts;
    }

    /// <summary>
    /// The ore of a planet the player stands on, has built on, or is shown: a patch for each group of veins. How much is in
    /// them is told only where the game tells it.
    /// </summary>
    private void Patches(PlanetData planet, PlanetFacts facts)
    {
        var groups = planet.runtimeVeinGroups;
        if (groups == null)
        {
            return;
        }
        var counted = Seen(planet);
        // Before the game shows veins from afar, the player knows of those they have been near.
        var shown = _data.history.universeObserveLevel > 0;
        var here = planet == _data.localPlanet ? Spot(planet.id, _data.mainPlayer.position) : null;
        for (var i = 1; i < groups.Length; i++)
        {
            var group = groups[i];
            if (!group.isNull && group.count > 0 && LDB.veins.Select((int)group.type) is { } vein)
            {
                var at = Spot(planet.id, group.pos * planet.realRadius);
                var near = here != null && Words.Metres(here, at) <= Sight;
                facts.Patches.Add(new PatchFacts
                {
                    Item = vein.MiningItem,
                    Counted = counted,
                    Amount = !counted ? 0 : group.type == EVeinType.Oil ? group.amount * VeinData.oilSpeedMultiplier * 60 : group.amount,
                    Endless = _data.gameDesc.isInfiniteResource,
                    Veins = group.count,
                    At = shown || near ? at : null,
                });
            }
        }
    }

    private void Hives(StarData star, Facts facts)
    {
        for (var hive = _data.spaceSector.dfHives[star.index]; hive != null; hive = hive.nextSibling)
        {
            if (hive.isAlive)
            {
                facts.Hives.Add(new HiveFacts
                {
                    Star = star.id,
                    StarName = star.displayName,
                    Name = hive.displayName.Trim(),
                    Level = hive.evolve.level,
                    Threat = Truce ? 0 : Share(hive.evolve),
                    Attacking = hive.hasIncomingAssaultingUnit && hive.evolve.waveTicks > 0,
                });
            }
        }
    }

    private static double Share(EvolveData evolve)
    {
        return evolve.maxThreat <= 0 ? 0 : Math.Min(1, evolve.threat / (double)evolve.maxThreat);
    }

    private static void Count(Dictionary<int, int> into, int item, int count)
    {
        if (item > 0 && count > 0)
        {
            into[item] = (into.TryGetValue(item, out var sum) ? sum : 0) + count;
        }
    }

    private static Place Spot(int planet, Vector3 at)
    {
        return new Place { Planet = planet, X = at.x, Y = at.y, Z = at.z };
    }
}
