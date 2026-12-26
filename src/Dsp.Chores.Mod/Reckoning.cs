using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Dsp.Chores.Mod;

public enum Chore
{
    Miners,
    Turrets,
    Launchers,
    Receivers,
}

/// <summary>What one chore came to: what to place, best first, and what to say about it.</summary>
public sealed class Outcome(List<Spot> spots, List<string> lines, int count = 0, int forCarried = 0, int swarmOrbit = 0, bool elsewhere = false)
{
    /// <summary>The chore's own buildings, and after them the towers.</summary>
    public List<Spot> Spots { get; } = spots;

    public List<string> Lines { get; } = lines;

    /// <summary>How many of the chore's own buildings are in it, without the towers.</summary>
    public int Count { get; } = count;

    /// <summary>How many of the spots, from the first, are the buildings and the towers that serve those the player carries.</summary>
    public int ForCarried { get; } = count + forCarried;

    /// <summary>Whether there is nothing to do where the player points, and there may be elsewhere.</summary>
    public bool Elsewhere { get; } = elsewhere;

    /// <summary>The orbit launchers are set to.</summary>
    public int SwarmOrbit { get; } = swarmOrbit;
}

/// <summary>
/// One chore at one place: its facts are read once, on the game's own thread, and it can be reckoned from them as often as needed on
/// any thread.
/// </summary>
public sealed class Reckoning
{
    /// <summary>How many launchers or receivers are shown when the player asks for no number.</summary>
    private const int Many = 20;

    private readonly Func<int, int?, Outcome> _work;

    private Reckoning(Ground ground, int kinds, Func<int, int?, Outcome> work)
    {
        Ground = ground;
        Kinds = kinds;
        _work = work;
    }

    /// <summary>How many kinds of building there are to choose from.</summary>
    public int Kinds { get; }

    /// <summary>The land; what the game refuses is added to it.</summary>
    public Ground Ground { get; }

    public static Reckoning Read(GameData data, PlanetFactory factory, Chore chore, Vector3 pointed)
    {
        var facts = new GameFacts(data, factory);
        var at = GameFacts.Of(pointed.normalized * (factory.planet.realRadius + 0.2f));
        return chore switch
        {
            Chore.Miners => ForMiners(facts, pointed, at),
            Chore.Turrets => ForTurrets(facts, at),
            _ => ForSky(facts, at, chore == Chore.Launchers),
        };
    }

    /// <param name="kind">Which kind of building: 0 is the one that suits best.</param>
    /// <param name="limit">How many at most; the chore decides when it has no value.</param>
    public Outcome Reckon(int kind, int? limit)
    {
        return _work(kind, limit);
    }

    private static Reckoning ForMiners(GameFacts facts, Vector3 pointed, Vec at)
    {
        // The land is read last: while the player looks for a patch, this is asked again and again.
        var veins = facts.Veins(pointed);
        if (Miners.PatchAt(veins, at) is not { } patch)
        {
            return Nothing("Point at an ore patch", true);
        }
        var ore = LDB.items.Select(veins.First(v => v.Patch == patch).Ore).name;
        if (veins.Where(v => v.Patch == patch).All(v => v.Mined))
        {
            return Nothing(Words.AllMined(ore, veins.Count(v => v.Patch == patch)), true);
        }
        var drills = facts.Drills();
        if (drills.Count == 0)
        {
            return Nothing("Research a miner first");
        }
        var ground = facts.Ground();
        var tower = facts.Tower(false);
        return new Reckoning(ground, drills.Count, (kind, limit) =>
        {
            var plan = Miners.Plan(ground, veins, patch, drills[kind], tower, limit);
            return new Outcome([.. plan.Miners, .. plan.Wires.Towers], Words.Of(plan, ore), plan.Miners.Count, plan.Wires.ForCarried);
        });
    }

    private static Reckoning ForTurrets(GameFacts facts, Vec at)
    {
        var outpost = Turrets.Outpost(facts.Houses(), at);
        if (outpost.Count == 0)
        {
            return Nothing("Point at a building of the outpost to guard", true);
        }
        var threat = facts.Threat();
        var guns = Turrets.Order(facts.Guns(), threat);
        if (guns.Count == 0)
        {
            return Nothing("Research a turret first: Weapon System brings the first one");
        }
        var ground = facts.Ground();
        var guards = facts.Guards();
        var tower = facts.Tower(false);
        return new Reckoning(ground, guns.Count, (kind, limit) =>
        {
            var plan = Turrets.Plan(ground, outpost, guards, threat, guns[kind], tower, limit);
            return new Outcome([.. plan.Turrets, .. plan.Wires.Towers], Words.Of(plan, threat), plan.Turrets.Count, plan.Wires.ForCarried);
        });
    }

    private static Reckoning ForSky(GameFacts facts, Vec at, bool launches)
    {
        var sky = facts.Sky();
        var dish = facts.Dish(launches);
        if (!dish.Kind.Known && dish.Kind.Carried == 0)
        {
            return Nothing($"Research the {dish.Kind.Name} first");
        }
        if (launches && sky.Orbits.Count == 0)
        {
            return Nothing("The Dyson swarm has no orbit to shoot at: add one in its editor");
        }
        var ground = facts.Ground();
        var tower = facts.Tower(launches);
        return new Reckoning(ground, 1, (_, limit) =>
        {
            var plan = SkyWork.Plan(ground, sky, dish, at, tower, limit ?? Math.Min(Many, Math.Max(1, dish.Kind.Carried)));
            return new Outcome([.. plan.Dishes, .. plan.Wires.Towers], Words.Of(plan, ground.Player, ground.Radius), plan.Dishes.Count, plan.Wires.ForCarried, plan.Orbit?.Id ?? 0);
        });
    }

    private static Reckoning Nothing(string why, bool elsewhere = false)
    {
        return new Reckoning(new Ground(), 1, (_, _) => new Outcome([], [why], elsewhere: elsewhere));
    }
}
