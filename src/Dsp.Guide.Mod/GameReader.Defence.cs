using System.Collections.Generic;
using System.Linq;
using Dsp.Guide;
using UnityEngine;

namespace Dsp.Guide.Mod;

internal sealed partial class GameReader
{
    /// <summary>Turrets nearer to each other than this stand together, in metres.</summary>
    private const float Together = 40;

    /// <summary>While a truce holds, no threat grows.</summary>
    private bool Truce => _data.history.dfTruceTimer > 0;

    private IEnumerable<int> Defence(PlanetFactory factory, PlanetFacts facts)
    {
        var defence = facts.Defence;
        Turrets(factory, defence);
        yield return 0;

        var bases = factory.enemySystem.bases;
        for (var i = 1; i < bases.cursor; i++)
        {
            var foe = bases.buffer[i];
            if (foe == null || foe.id != i || foe.enemyId <= 0 || factory.enemyPool[foe.enemyId].id != foe.enemyId)
            {
                continue;
            }
            var at = (Vector3)factory.enemyPool[foe.enemyId].pos;
            defence.Bases.Add(new BaseFacts
            {
                Id = i,
                Level = foe.evolve.level,
                Threat = Truce ? 0 : Share(foe.evolve),
                Attacking = foe.hasIncomingAssaultingUnit && foe.evolve.waveTicks > 0,
                At = Spot(factory.planetId, at),
                Nearest = Nearest(factory, at),
            });
            yield return 0;
        }

        for (var hive = _data.spaceSector.dfHives[factory.planet.star.index]; hive != null; hive = hive.nextSibling)
        {
            for (var i = 1; i < hive.relays.cursor; i++)
            {
                var relay = hive.relays.buffer[i];
                // On its way, from leaving the hive until it stands on the ground.
                if (relay != null && relay.id == i && relay.targetAstroId == factory.planetId && relay.direction > 0 && relay.stage is 0 or 1)
                {
                    defence.Landing++;
                }
            }
        }

        for (var i = 1; i < factory.prebuildCursor; i++)
        {
            if (i % (Piece * 5) == 0)
            {
                yield return 0;
            }
            ref var plan = ref factory.prebuildPool[i];
            if (plan.id == i && plan.isDestroyed)
            {
                defence.Destroyed++;
                defence.DestroyedAt ??= Spot(factory.planetId, plan.pos);
                Count(defence.DestroyedItems, plan.protoId, 1);
            }
        }
    }

    private static void Turrets(PlanetFactory factory, DefenceFacts defence)
    {
        var turrets = factory.defenseSystem.turrets;
        for (var i = 1; i < turrets.cursor; i++)
        {
            ref var turret = ref turrets.buffer[i];
            // A Jammer Tower slows what comes near and kills nothing, so it holds no side.
            if (turret.id != i || turret.type == ETurretType.Disturb)
            {
                continue;
            }
            var item = factory.entityPool[turret.entityId].protoId;
            var at = At(factory, turret.entityId);
            var stand = defence.Turrets.FirstOrDefault(t => t.Item == item && Words.Metres(t.At, at) < Together);
            if (stand == null)
            {
                stand = new TurretFacts { Item = item, At = at };
                defence.Turrets.Add(stand);
            }
            stand.Count++;
            if (Powered(factory, turret.pcId) != Trouble.None)
            {
                stand.NoPower++;
            }
            if (turret.ammoType != EAmmoType.None && turret.itemCount <= 0 && turret.bulletCount <= 0)
            {
                stand.Empty++;
                stand.EmptyAt ??= at;
            }
        }
        var towers = factory.defenseSystem.beacons;
        for (var i = 1; i < towers.cursor; i++)
        {
            defence.SignalTowers += towers.buffer[i].id == i ? 1 : 0;
        }
        var shields = factory.defenseSystem.fieldGenerators;
        for (var i = 1; i < shields.cursor; i++)
        {
            defence.Shields += shields.buffer[i].id == i ? 1 : 0;
        }
    }

    /// <summary>The power line or generator nearest to a base: the Dark Fog goes for what carries power.</summary>
    private static Place? Nearest(PlanetFactory factory, Vector3 from)
    {
        var best = float.MaxValue;
        var nearest = 0;
        for (var i = 1; i < factory.powerSystem.nodeCursor; i++)
        {
            ref var node = ref factory.powerSystem.nodePool[i];
            var away = node.id == i ? (node.powerPoint - from).sqrMagnitude : float.MaxValue;
            if (away < best)
            {
                best = away;
                nearest = node.entityId;
            }
        }
        return nearest == 0 ? null : At(factory, nearest);
    }
}
