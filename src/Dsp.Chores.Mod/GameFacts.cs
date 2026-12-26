using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Dsp.Chores.Mod;

/// <summary>Reads what a chore is reckoned from out of the running game. It changes nothing.</summary>
internal sealed class GameFacts(GameData data, PlanetFactory factory)
{
    /// <summary>How far past the player's reach what stands still counts, in metres.</summary>
    private const float Beyond = 40;

    /// <summary>What is higher than this stands in the way of an ejector, in metres.</summary>
    private const float Tall = 4.9f;

    /// <summary>How high over the planet's surface buildings stand, in metres.</summary>
    private const float OnGround = 0.2f;

    /// <summary>The level from which a hive attacks from space; the guide warns of it from the same one.</summary>
    private const int HiveLevel = 5;

    private static readonly int[] Towers = [ProtoIds.TeslaTower, ProtoIds.Substation, ProtoIds.WirelessTower];

    /// <summary>
    /// The order that decides between turrets that serve as well: lasers need no ammunition, missiles reach the farthest. The jammer is
    /// none of them: it only slows what comes.
    /// </summary>
    private static readonly int[] TurretItems = [ProtoIds.Laser, ProtoIds.Missile, ProtoIds.Gauss, ProtoIds.Implosion, ProtoIds.SrPlasma];

    private readonly PlanetData _planet = factory.planet;
    private readonly Player _player = data.mainPlayer;

    private float Level => _planet.realRadius + 0.2f;

    public Ground Ground()
    {
        var physics = _planet.physics;
        var raw = _planet.data;
        var aux = _planet.aux;
        // The land has to be no more than this below the building's floor; water is land's upper end where there is some.
        var lowest = _planet.realRadius - 0.3f;
        if (_planet.waterItemId != 0)
        {
            lowest = Math.Max(lowest, _planet.realRadius + _planet.waterHeight - 0.27f);
        }
        return new Ground
        {
            Radius = Level,
            Player = Of(_player.position),
            Reach = _player.mecha.buildArea,
            Standing = Standing(physics),
            Grid = Grid(),
            // Both only read the planet's tables, so the reckoning may ask them beside the game's own work.
            Dry = foot => raw.QueryModifiedHeight(To(foot)) > lowest,
            Snap = at => Of(aux.Snap(To(at), true)),
        };
    }

    public List<Vein> Veins(Vector3 around)
    {
        // Foundation laid over veins sinks them 50 m or more: out of sight, and out of any miner's reach.
        var buried = factory.planet.realRadius - (PlanetFactory.VEIN_BURIED_OFS / 2);
        var mined = Mined();
        var veins = new List<Vein>();
        for (var i = 1; i < factory.veinCursor; i++)
        {
            ref var vein = ref factory.veinPool[i];
            if (vein.id == i && vein.type != EVeinType.Oil && vein.type != EVeinType.None && vein.pos.magnitude > buried && (vein.pos - around).sqrMagnitude < 120 * 120)
            {
                veins.Add(new Vein
                {
                    Id = i,
                    At = Of(vein.pos),
                    Ore = vein.productId,
                    Amount = vein.amount,
                    Patch = vein.groupIndex,
                    Mined = mined.Contains(i),
                });
            }
        }
        return veins;
    }

    /// <summary>The machines that mine: the one the player carries first, the simple one before the advanced.</summary>
    public List<Drill> Drills()
    {
        return new[] { ProtoIds.Miner, ProtoIds.AdvancedMiner }
            .Select(id => LDB.items.Select(id))
            .Select(item => new Drill
            {
                Kind = Kind(item),
                Advanced = item.prefabDesc.isVeinCollector,
                // The advanced one is a station: a belt joins it on any of three sides.
                Outlet = item.prefabDesc.isVeinCollector ? null : Of(item.prefabDesc.portPoses[0].position),
            })
            .Where(d => d.Kind.Known || d.Kind.Carried > 0)
            .OrderByDescending(d => d.Kind.Carried > 0)
            .ToList();
    }

    /// <param name="forLaunchers">Only one that reaches a launcher from where the game lets it stand: a wireless tower doesn't.</param>
    public Kind Tower(bool forLaunchers)
    {
        return Towers
            .Select(id => Kind(LDB.items.Select(id)))
            .Where(k => !forLaunchers || k.Powers > k.FromLaunchers + 1)
            .OrderByDescending(k => k.Carried > 0)
            .First();
    }

    public List<Gun> Guns()
    {
        return TurretItems
            .Select(id => LDB.items.Select(id))
            .Select(item => new Gun
            {
                Kind = Kind(item),
                Range = item.prefabDesc.turretMaxAttackRange,
                HitsSpace = (item.prefabDesc.turretVSCaps & VSLayerMask.OrbitAndSpace) != 0,
                Power = item.prefabDesc.workEnergyPerTick * 60.0,
                Ammunition = (ItemProto.turretNeeds[(int)item.prefabDesc.turretAmmoType] ?? [])
                    .Where(id => id > 0)
                    .Select(id => LDB.items.Select(id))
                    .OrderByDescending(shot => shot.Ability)
                    .Select(shot => new Ammunition { Name = shot.name, Carried = Carried(shot.ID) })
                    .ToList(),
            })
            .ToList();
    }

    public List<House> Houses()
    {
        var houses = new List<House>();
        for (var i = 1; i < factory.entityCursor; i++)
        {
            ref var entity = ref factory.entityPool[i];
            if (entity.id == i && House(entity.modelIndex, entity.pos) is { } house)
            {
                houses.Add(house);
            }
        }
        for (var i = 1; i < factory.prebuildCursor; i++)
        {
            ref var plan = ref factory.prebuildPool[i];
            if (plan.id == i && House(plan.modelIndex, plan.pos) is { } house)
            {
                houses.Add(house);
            }
        }
        return houses;
    }

    /// <summary>The turrets that can kill, standing or planned; destroyed ones guard nothing until they are built again.</summary>
    public List<Guard> Guards()
    {
        var guards = new List<Guard>();
        void Add(int model, Vector3 at)
        {
            var desc = PlanetFactory.PrefabDescByModelIndex[model];
            if (desc is { isTurret: true, turretMaxAttackRange: > 0 } && desc.turretType != ETurretType.Disturb)
            {
                guards.Add(new Guard { At = Of(at), Range = desc.turretMaxAttackRange });
            }
        }
        for (var i = 1; i < factory.entityCursor; i++)
        {
            if (factory.entityPool[i].id == i)
            {
                Add(factory.entityPool[i].modelIndex, factory.entityPool[i].pos);
            }
        }
        for (var i = 1; i < factory.prebuildCursor; i++)
        {
            if (factory.prebuildPool[i].id == i && !factory.prebuildPool[i].isDestroyed)
            {
                Add(factory.prebuildPool[i].modelIndex, factory.prebuildPool[i].pos);
            }
        }
        return guards;
    }

    public Threat Threat()
    {
        var threat = new Threat { DarkFog = data.gameDesc.isCombatMode && !data.history.combatSettings.isEnemyPassive };
        var bases = factory.enemySystem.bases;
        for (var i = 1; i < bases.cursor; i++)
        {
            var foe = bases.buffer[i];
            if (foe != null && foe.id == i && foe.enemyId > 0 && factory.enemyPool[foe.enemyId].id == foe.enemyId)
            {
                threat.Nests.Add(new Nest { At = Of(factory.enemyPool[foe.enemyId].pos), Level = foe.evolve.level });
            }
        }
        for (var hive = data.spaceSector.dfHives[_planet.star.index]; hive != null; hive = hive.nextSibling)
        {
            threat.FromSpace |= threat.DarkFog && hive.isAlive && hive.evolve.level >= HiveLevel;
        }
        return threat;
    }

    public Sky Sky()
    {
        var sphere = data.dysonSpheres[_planet.star.index];
        return new Sky
        {
            Here = _planet.id,
            Now = GameMain.gameTime,
            Globes = _planet.star.planets
                .Select(p => new Globe
                {
                    Id = p.id,
                    Radius = p.realRadius,
                    OrbitRadius = p.orbitRadius * 40000.0,
                    OrbitPeriod = p.orbitalPeriod,
                    OrbitPhase = p.orbitPhase,
                    Orbit = Of(p.runtimeOrbitRotation),
                    DayPeriod = p.rotationPeriod,
                    DayPhase = p.rotationPhase,
                    Axis = Of(p.runtimeSystemRotation),
                    Around = p.orbitAroundPlanet?.id ?? 0,
                })
                .ToList(),
            Orbits = Orbits(sphere),
            Glow = sphere == null ? 0 : sphere.grossRadius / (_planet.sunDistance * 40000.0),
        };
    }

    public Dish Dish(bool launches)
    {
        var item = LDB.items.Select(launches ? ProtoIds.Launcher : ProtoIds.Receiver);
        return new Dish
        {
            Kind = Kind(item),
            Launches = launches,
            Pivot = item.prefabDesc.ejectorPivotY,
            Muzzle = item.prefabDesc.ejectorMuzzleY,
            // The game wants 10.6 m between ejectors; receivers touch at 9.4. The rest is for the building grid, a belt, and the towers between them.
            Apart = launches ? 12 : 10,
        };
    }

    public static Vec Of(Vector3 at)
    {
        return new Vec(at.x, at.y, at.z);
    }

    public static Vector3 To(Vec at)
    {
        return new Vector3((float)at.X, (float)at.Y, (float)at.Z);
    }

    public static Quaternion To(Turn turn)
    {
        return new Quaternion((float)turn.X, (float)turn.Y, (float)turn.Z, (float)turn.W);
    }

    private static Turn Of(Quaternion turn)
    {
        return new Turn(turn.x, turn.y, turn.z, turn.w);
    }

    private Kind Kind(ItemProto item)
    {
        var desc = item.prefabDesc;
        return new Kind
        {
            Item = item.ID,
            Name = item.name,
            Rooms = (desc.buildColliders ?? []).Select(Room).ToList(),
            // The game measures the land under a foot from the building's floor.
            Feet = desc.landPoints.Select(p => new Vec(p.x, 0, p.z)).ToList(),
            Connects = desc.powerConnectDistance,
            Powers = desc.powerCoverRadius,
            Carried = Carried(item.ID),
            Known = data.history.ItemUnlocked(item.ID),
            Clearances = Clearances(desc),
            Launches = desc.isEjector,
            FromLaunchers = FromLaunchers(desc, OnGround),
        };
    }

    private int Carried(int item)
    {
        return _player.package.GetItemCount(item) + (_player.inhandItemId == item ? _player.inhandItemCount : 0);
    }

    /// <summary>
    /// What the game keeps this building away from: an ejector from what is tall, what is tall from ejectors, an advanced miner from
    /// logistics stations, and all from the landing capsule.
    /// </summary>
    private List<Clearance> Clearances(PrefabDesc desc)
    {
        var clearances = new List<Clearance>();
        if (_planet.id == _planet.galaxy.birthPlanetId && data.history.SpaceCapsuleExist())
        {
            clearances.Add(new Clearance { At = Of(_planet.birthPoint), Distance = 3.8 + Wide(desc) });
        }
        var away = FromLaunchers(desc, OnGround);
        if (!desc.isVeinCollector && away == 0)
        {
            return clearances;
        }
        void Add(int model, Vector3 at, Quaternion turn)
        {
            var other = PlanetFactory.PrefabDescByModelIndex[model];
            if (other == null || (at - _player.position).magnitude > _player.mecha.buildArea + Beyond)
            {
                return;
            }
            if (desc.isVeinCollector && other.isStation && !other.isVeinCollector)
            {
                clearances.Add(new Clearance { At = Of(at), Distance = other.isStellarStation ? 29.1 : 25.1 });
            }
            // The game measures an advanced miner's distance from 10 m behind its middle.
            if (desc.isEjector && other.isVeinCollector)
            {
                clearances.Add(new Clearance { At = Of(at - (turn * Vector3.forward * 10)), Distance = 14.7 });
                return;
            }
            if (desc.isVeinCollector && other.isEjector)
            {
                clearances.Add(new Clearance { At = Of(at), Distance = 14.7, Behind = 10 });
                return;
            }
            var apart = desc.isEjector ? FromLaunchers(other, at.magnitude - _planet.realRadius) : other.isEjector ? away : 0;
            if (apart > 0)
            {
                clearances.Add(new Clearance { At = Of(at), Distance = apart });
            }
        }
        for (var i = 1; i < factory.entityCursor; i++)
        {
            if (factory.entityPool[i].id == i)
            {
                Add(factory.entityPool[i].modelIndex, factory.entityPool[i].pos, factory.entityPool[i].rot);
            }
        }
        for (var i = 1; i < factory.prebuildCursor; i++)
        {
            if (factory.prebuildPool[i].id == i)
            {
                Add(factory.prebuildPool[i].modelIndex, factory.prebuildPool[i].pos, factory.prebuildPool[i].rot);
            }
        }
        return clearances;
    }

    /// <summary>How far the game keeps a building from ejectors, a little more for the rounding on its side; 0 when it is low.</summary>
    /// <param name="floor">How high over the planet's surface it stands, in metres.</param>
    private static double FromLaunchers(PrefabDesc desc, float floor)
    {
        if (desc.isEjector)
        {
            return 10.7;
        }
        return !desc.isInserter && floor + desc.cullingHeight > Tall ? 7.3 + Wide(desc) : 0;
    }

    private static float Wide(PrefabDesc desc)
    {
        var half = desc.buildCollider.ext;
        return Mathf.Sqrt((half.x * half.x) + (half.z * half.z));
    }

    private static House? House(int model, Vector3 at)
    {
        var desc = PlanetFactory.PrefabDescByModelIndex[model];
        return desc == null || desc.isBelt || desc.isInserter || desc.isTurret
            ? null
            : new House { At = Of(at), Size = Wide(desc) };
    }

    /// <summary>The shapes the game itself tries a new building against: of buildings, plans, veins, the Dark Fog's structures and ruins.</summary>
    private List<Room> Standing(PlanetPhysics physics)
    {
        var rooms = new List<Room>();
        var far = _player.mecha.buildArea + Beyond;
        void Add(int collider, Vector3 at, bool vein = false)
        {
            if ((at - _player.position).sqrMagnitude > far * far)
            {
                return;
            }
            for (var id = collider; id != 0;)
            {
                var shape = physics.GetColliderData(id);
                if (shape.idType != 0 && (vein || shape.isForBuild))
                {
                    rooms.Add(Room(shape));
                }
                id = shape.link;
            }
        }
        for (var i = 1; i < factory.entityCursor; i++)
        {
            if (factory.entityPool[i].id == i)
            {
                Add(factory.entityPool[i].colliderId, factory.entityPool[i].pos);
            }
        }
        for (var i = 1; i < factory.prebuildCursor; i++)
        {
            if (factory.prebuildPool[i].id == i)
            {
                Add(factory.prebuildPool[i].colliderId, factory.prebuildPool[i].pos);
            }
        }
        for (var i = 1; i < factory.veinCursor; i++)
        {
            if (factory.veinPool[i].id == i)
            {
                Add(factory.veinPool[i].colliderId, factory.veinPool[i].pos, true);
            }
        }
        for (var i = 1; i < factory.enemyCursor; i++)
        {
            if (factory.enemyPool[i].id == i && !factory.enemyPool[i].dynamic)
            {
                Add(factory.enemyPool[i].colliderId, factory.enemyPool[i].pos);
            }
        }
        for (var i = 1; i < factory.ruinCursor; i++)
        {
            if (factory.ruinPool[i].id == i)
            {
                Add(factory.ruinPool[i].colliderId, factory.ruinPool[i].pos);
            }
        }
        return rooms;
    }

    private static Room Room(ColliderData shape)
    {
        return new Room(Of(shape.pos), Of(shape.ext), Of(shape.q), shape.shape == EColliderShape.Box ? 0 : shape.radius);
    }

    private List<Node> Grid()
    {
        var power = factory.powerSystem;
        var live = new List<Node>();
        for (var n = 1; n < power.netCursor; n++)
        {
            var net = power.netPool[n];
            // Exchangers that give out what accumulators hold feed a grid as generators do.
            if (net == null || net.id != n || (net.generators.Count == 0 && !net.exchangers.Any(e => power.excPool[e].targetState < 0)))
            {
                continue;
            }
            foreach (var node in net.nodes)
            {
                live.Add(new Node
                {
                    At = new Vec(node.x, node.y, node.z),
                    Connects = Math.Sqrt(node.connDistance2),
                    Powers = Math.Sqrt(node.coverRadius2),
                });
            }
        }
        // Towers that are planned and will join the grid count with it, so two chores in a row don't bring power twice.
        var planned = new List<Node>();
        for (var i = 1; i < factory.prebuildCursor; i++)
        {
            ref var plan = ref factory.prebuildPool[i];
            var desc = plan.id == i && !plan.isDestroyed ? PlanetFactory.PrefabDescByModelIndex[plan.modelIndex] : null;
            if (desc != null && desc.isPowerNode)
            {
                planned.Add(new Node { At = Of(plan.pos.normalized * Level), Connects = desc.powerConnectDistance, Powers = desc.powerCoverRadius });
            }
        }
        while (planned.FirstOrDefault(p => live.Any(n => n.At.To(p.At) < Math.Max(n.Connects, p.Connects))) is { } next)
        {
            planned.Remove(next);
            live.Add(next);
        }
        return live;
    }

    private HashSet<int> Mined()
    {
        var mined = new HashSet<int>();
        var miners = factory.factorySystem.minerPool;
        for (var i = 1; i < factory.factorySystem.minerCursor; i++)
        {
            if (miners[i].id == i)
            {
                mined.UnionWith((miners[i].veins ?? []).Take(miners[i].veinCount));
            }
        }
        for (var i = 1; i < factory.prebuildCursor; i++)
        {
            ref var plan = ref factory.prebuildPool[i];
            var desc = plan.id == i && !plan.isDestroyed ? PlanetFactory.PrefabDescByModelIndex[plan.modelIndex] : null;
            if (desc != null && desc.veinMiner && plan.parameters != null)
            {
                // The advanced one keeps its settings as a station before its veins.
                mined.UnionWith(plan.parameters.Skip(desc.isVeinCollector ? 2048 : 0));
            }
        }
        return mined;
    }

    private List<SailOrbit> Orbits(DysonSphere? sphere)
    {
        if (sphere == null)
        {
            // The swarm a star gets with its first ejector has this one orbit (DysonSwarm.Init).
            var radius = Mathf.Round(_planet.star.dysonRadius * 40000f / 100f) * 100f;
            return [new SailOrbit { Id = 1, Radius = radius, Up = Vec.Up }];
        }
        return sphere.swarm.orbits
            .Take(sphere.swarm.orbitCursor)
            .Where((o, i) => i > 0 && o.id == i && o.enabled)
            .Select(o => new SailOrbit { Id = o.id, Radius = o.radius, Up = Of(o.up) })
            .ToList();
    }

    /// <summary>The game's numbers for the buildings the chores place.</summary>
    private static class ProtoIds
    {
        public const int Miner = 2301;
        public const int AdvancedMiner = 2316;
        public const int TeslaTower = 2201;
        public const int WirelessTower = 2202;
        public const int Substation = 2212;
        public const int Launcher = 2311;
        public const int Receiver = 2208;
        public const int Gauss = 3001;
        public const int Laser = 3002;
        public const int Implosion = 3003;
        public const int Missile = 3005;
        public const int SrPlasma = 3010;
    }
}
