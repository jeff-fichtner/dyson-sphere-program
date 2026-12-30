using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>
    /// Finds places for buildings by itself and pays for each from what the player carries. It tries
    /// points of the planet's own grid outwards from a place, and the game decides whether each will do.
    /// </summary>
    internal sealed class Placer : IDisposable
    {
        private const float GridMetres = 1.3f;
        /// <summary>The room the mecha needs to walk out from between new buildings.</summary>
        private const float MechaMetres = 4;

        private const float VeinMetres = 4;
        private const float ReachMargin = 0.6f;
        private const int FrameMilliseconds = 12;

        /// <summary>No two buildings that overlap have their middles further apart than this.</summary>
        private const float CubeMetres = 12;

        private readonly PlanetFactory _factory;
        private readonly BlueprintPaster _paster = new BlueprintPaster();
        private readonly Stopwatch _frame = Stopwatch.StartNew();

        /// <summary>What stands where, by cubes of space: asking every building about every spot takes seconds on a full planet.</summary>
        private readonly Dictionary<(int, int, int), List<(Vector3 Place, float Narrow)>> _standing = new Dictionary<(int, int, int), List<(Vector3, float)>>();
        private readonly Dictionary<(int, int, int), List<(Vector3 Place, float Narrow)>> _veins = new Dictionary<(int, int, int), List<(Vector3, float)>>();

        /// <summary>The towers of every grid with a generator; read again once another is built.</summary>
        private List<PowerNodeComponent>? _nodes;

        public Placer(PlanetFactory factory)
        {
            _factory = factory;
            for (var i = 1; i < factory.entityCursor; i++)
            {
                if (factory.entityPool[i].id == i)
                {
                    Stand(_standing, factory.entityPool[i].pos, Narrow(LDB.items.Select(factory.entityPool[i].protoId).prefabDesc));
                }
            }
            for (var i = 1; i < factory.veinCursor; i++)
            {
                if (factory.veinPool[i].id == i)
                {
                    Stand(_veins, factory.veinPool[i].pos, 0);
                }
            }
            BuildingTools.Builder(factory);
        }

        /// <summary>The game's objections so far, with how often each came.</summary>
        public Dictionary<string, int> Objections { get; } = new Dictionary<string, int>();

        public List<int> Built { get; } = new List<int>();

        public int Towers { get; private set; }

        /// <summary>Why it stopped before everything was built.</summary>
        public string? Short { get; private set; }

        public void Dispose()
        {
            _paster.Dispose();
        }

        /// <summary>Builds machines, boxes or generators close to a place, with power towers wherever the grid must grow.</summary>
        public IEnumerator Near(ItemProto item, int recipe, int count, Vector3 centre, float radius, ItemProto tower)
        {
            var desc = item.prefabDesc;
            var needsCover = (desc.isPowerConsumer || desc.isPowerGen) && !desc.isPowerNode;
            var spots = Spiral(centre, radius);
            var turns = desc.minerType == EMinerType.Water ? new[] { 0f, 90, 180, 270 } : new[] { 0f };
            // Far from every grid, a generator starts one of its own.
            var mustJoin = desc.isPowerNode && Nodes().Any(n => Vector3.Distance(n.powerPoint, centre) < radius + n.connectDistance);
            while (Built.Count < count)
            {
                if (!Carries(item))
                {
                    yield break;
                }
                var found = false;
                for (var i = 0; i < spots.Count && !found; i++)
                {
                    if (_frame.ElapsedMilliseconds > FrameMilliseconds)
                    {
                        yield return null;
                        _frame.Restart();
                    }
                    var spot = spots[i];
                    if (spot == Vector3.zero)
                    {
                        continue;
                    }
                    if (NearVein(spot) || Taken(spot, desc))
                    {
                        spots[i] = Vector3.zero;
                        continue;
                    }
                    if (needsCover && !Covered(spot))
                    {
                        continue;
                    }
                    if (mustJoin && !Joins(spot, desc))
                    {
                        continue;
                    }
                    foreach (var yaw in turns)
                    {
                        found = TryBuild(item, recipe, spot, yaw, out var id);
                        if (found)
                        {
                            Built.Add(id);
                            break;
                        }
                    }
                    // Nothing that is built later makes room here, so a spot is tried once.
                    spots[i] = Vector3.zero;
                }
                if (found)
                {
                    continue;
                }
                if (!needsCover)
                {
                    Short = $"no more room within {radius} m";
                    yield break;
                }
                yield return Widen(spots, tower);
                if (Short != null)
                {
                    yield break;
                }
            }
        }

        /// <summary>Builds mining machines where each covers the most veins of an ore that no other covers yet.</summary>
        public IEnumerator OnOre(ItemProto item, int ore, int count, Vector3 near, float radius, ItemProto tower)
        {
            var desc = item.prefabDesc;
            var oil = desc.minerType == EMinerType.Oil;
            var tried = new HashSet<(int, int, int, int)>();
            while (Built.Count < count)
            {
                if (!Carries(item))
                {
                    yield break;
                }
                var veins = _factory.veinPool
                    .Take(_factory.veinCursor)
                    .Where(v => v.id > 0 && v.productId == ore && (v.type == EVeinType.Oil) == oil && v.minerCount == 0 && Vector3.Distance(v.pos, near) <= radius)
                    .ToList();
                if (veins.Count == 0)
                {
                    Short = $"no free {Here.ItemName(ore)} within {radius} m";
                    yield break;
                }
                var options = new List<(int Veins, double Away, Vector3 Spot, float Yaw)>();
                if (oil)
                {
                    options.AddRange(veins.Select(v => (1, (double)Vector3.Distance(v.pos, near), v.pos, 0f)));
                }
                else
                {
                    foreach (var spot in veins.SelectMany(v => Spiral(v.pos, MinerComponent.kFanRadius)).GroupBy(Key).Select(g => g.First()))
                    {
                        if (_frame.ElapsedMilliseconds > FrameMilliseconds)
                        {
                            yield return null;
                            _frame.Restart();
                        }
                        for (var yaw = 0f; yaw < 360; yaw += 90)
                        {
                            var pose = new Pose(spot, Maths.SphericalRotation(spot, yaw));
                            var covered = veins.Count(v => MinerComponent.IsTargetVeinInRange(v.pos, pose, desc));
                            if (covered > 0)
                            {
                                options.Add((covered, Vector3.Distance(spot, near), spot, yaw));
                            }
                        }
                    }
                }
                var found = false;
                foreach (var option in options.OrderByDescending(o => o.Veins).ThenBy(o => o.Away))
                {
                    var key = Key(option.Spot);
                    if (!tried.Add((key.Item1, key.Item2, key.Item3, (int)option.Yaw)) || Taken(option.Spot, desc))
                    {
                        continue;
                    }
                    if (_frame.ElapsedMilliseconds > FrameMilliseconds)
                    {
                        yield return null;
                        _frame.Restart();
                    }
                    if (TryBuild(item, 0, option.Spot, option.Yaw, out var id))
                    {
                        found = true;
                        Built.Add(id);
                        yield return Reach(_factory.entityPool[id].pos, tower);
                        break;
                    }
                }
                if (!found)
                {
                    Short = $"no place left for another on {Here.ItemName(ore)} within {radius} m";
                }
                if (Short != null)
                {
                    yield break;
                }
            }
        }

        /// <summary>Puts up towers from the nearest grid until a place has power.</summary>
        public IEnumerator Reach(Vector3 place, ItemProto tower)
        {
            var reach = tower.prefabDesc.powerConnectDistance;
            while (!Covered(place))
            {
                if (!Carries(tower))
                {
                    yield break;
                }
                var nodes = Nodes()
                    .OrderBy(n => (n.powerPoint - place).sqrMagnitude)
                    .Take(6)
                    .ToList();
                if (nodes.Count == 0)
                {
                    Short = "there is no power grid to connect to; build a generator first";
                    yield break;
                }
                var built = false;
                foreach (var node in nodes)
                {
                    var link = Math.Min(reach, node.connectDistance) - ReachMargin;
                    var away = Vector3.Distance(node.powerPoint, place);
                    var aim = Vector3.Lerp(node.powerPoint, place, Math.Min(1, (link - 2) / away));
                    var spots = Spiral(aim, 10)
                        .Where(s => Vector3.Distance(s + (s.normalized * tower.prefabDesc.powerPoint.y), node.powerPoint) < link)
                        .Where(s => Vector3.Distance(s, place) < away - 2)
                        .Where(s => !Taken(s, tower.prefabDesc));
                    foreach (var spot in spots)
                    {
                        if (_frame.ElapsedMilliseconds > FrameMilliseconds)
                        {
                            yield return null;
                            _frame.Restart();
                        }
                        if (TryBuild(tower, 0, spot, 0, out _))
                        {
                            built = true;
                            Towers++;
                            break;
                        }
                    }
                    if (built)
                    {
                        break;
                    }
                }
                if (!built)
                {
                    Short = $"found no place for a tower towards {Here.Latitude(place)}, {Here.Longitude(place)}";
                    yield break;
                }
            }
        }

        /// <summary>Grows the grid by one tower, at the nearest open spot that the towers don't cover yet.</summary>
        private IEnumerator Widen(List<Vector3> spots, ItemProto tower)
        {
            if (!Carries(tower))
            {
                yield break;
            }
            var desc = tower.prefabDesc;
            var nodes = Nodes();
            if (nodes.Count == 0)
            {
                Short = "there is no power grid to connect to; build a generator first";
                yield break;
            }
            var centre = spots.FirstOrDefault(s => s != Vector3.zero);
            if (centre == Vector3.zero)
            {
                Short = "no more room";
                yield break;
            }
            if (!nodes.Any(n => Vector3.Distance(n.powerPoint, centre) < Math.Min(n.connectDistance, desc.powerConnectDistance) - ReachMargin))
            {
                yield return Reach(centre, tower);
                yield break;
            }
            foreach (var spot in spots.Where(s => s != Vector3.zero).ToList())
            {
                if (_frame.ElapsedMilliseconds > FrameMilliseconds)
                {
                    yield return null;
                    _frame.Restart();
                }
                if (nodes.Any(n => Vector3.Distance(n.powerPoint, spot) < n.coverRadius + (desc.powerCoverRadius * 0.5f)) || NearVein(spot) || !Joins(spot, desc))
                {
                    continue;
                }
                if (TryBuild(tower, 0, spot, 0, out _))
                {
                    Towers++;
                    yield break;
                }
            }
            Short = "no more room that towers can reach";
        }

        private bool Carries(ItemProto item)
        {
            var stock = Stock.Read();
            stock.Carry(item.ID, 1);
            if (stock.Carried(item.ID) > 0)
            {
                return true;
            }
            Short = $"no {item.name} left";
            return false;
        }

        private bool TryBuild(ItemProto item, int recipe, Vector3 spot, float yaw, out int id)
        {
            id = 0;
            var blueprint = BlueprintTools.Single(item, recipe, yaw);
            BlueprintTools.CheckGround(_factory.planet, blueprint);
            _paster.PutAt(blueprint, spot, 0);
            if (!_paster.Check())
            {
                foreach (var condition in _paster.Placed.Select(p => p.condition.ToString()).DefaultIfEmpty("none placed"))
                {
                    Objections.TryGetValue(condition, out var times);
                    Objections[condition] = times + 1;
                }
                return false;
            }
            // The order itself takes the item from the player.
            if (Here.Player.package.GetItemCount(item.ID) == 0)
            {
                throw new ToolException($"The player doesn't carry a {item.name}");
            }
            id = BlueprintTools.Order(_factory, _paster, true).Single();
            Stand(_standing, _factory.entityPool[id].pos, Narrow(item.prefabDesc));
            if (item.prefabDesc.isPowerNode)
            {
                _nodes = null;
            }
            return true;
        }

        private List<PowerNodeComponent> Nodes()
        {
            var power = _factory.powerSystem;
            return _nodes ??= power.nodePool
                .Take(power.nodeCursor)
                .Where(n => n.id > 0 && power.netPool[n.networkId].generators.Count > 0)
                .ToList();
        }

        private bool Covered(Vector3 place)
        {
            return Nodes().Any(n => Vector3.Distance(n.powerPoint, place) < n.coverRadius - ReachMargin);
        }

        /// <summary>Whether a tower, or a generator that is one, would join a grid here.</summary>
        private bool Joins(Vector3 spot, PrefabDesc desc)
        {
            var top = spot + (spot.normalized * desc.powerPoint.y);
            return Nodes().Any(n => Vector3.Distance(n.powerPoint, top) < Math.Min(n.connectDistance, desc.powerConnectDistance) - ReachMargin);
        }

        private bool NearVein(Vector3 spot)
        {
            return Around(_veins, spot).Any(v => (v.Place - spot).sqrMagnitude < VeinMetres * VeinMetres);
        }

        /// <summary>Whether a building or the mecha stands so close that the two must overlap: it saves asking the game.</summary>
        private bool Taken(Vector3 spot, PrefabDesc desc)
        {
            var own = Narrow(desc);
            if ((GameMain.mainPlayer.position - spot).sqrMagnitude < (own + MechaMetres) * (own + MechaMetres))
            {
                return true;
            }
            return Around(_standing, spot).Any(b => (b.Place - spot).sqrMagnitude < (own + b.Narrow) * (own + b.Narrow));
        }

        private static void Stand(Dictionary<(int, int, int), List<(Vector3 Place, float Narrow)>> cubes, Vector3 place, float narrow)
        {
            var cube = Cube(place);
            if (!cubes.TryGetValue(cube, out var inside))
            {
                inside = new List<(Vector3, float)>();
                cubes[cube] = inside;
            }
            inside.Add((place, narrow));
        }

        private static IEnumerable<(Vector3 Place, float Narrow)> Around(Dictionary<(int, int, int), List<(Vector3 Place, float Narrow)>> cubes, Vector3 spot)
        {
            var (x, y, z) = Cube(spot);
            for (var i = 0; i < 27; i++)
            {
                if (cubes.TryGetValue((x - 1 + (i % 3), y - 1 + (i / 3 % 3), z - 1 + (i / 9)), out var inside))
                {
                    foreach (var one in inside)
                    {
                        yield return one;
                    }
                }
            }
        }

        private static (int, int, int) Cube(Vector3 place)
        {
            return ((int)Math.Floor(place.x / CubeMetres), (int)Math.Floor(place.y / CubeMetres), (int)Math.Floor(place.z / CubeMetres));
        }

        private static float Narrow(PrefabDesc desc)
        {
            return desc.hasBuildCollider ? Math.Min(desc.buildCollider.ext.x, desc.buildCollider.ext.z) * 0.95f : 0.3f;
        }

        /// <summary>The planet's grid points around a place, nearest first.</summary>
        private List<Vector3> Spiral(Vector3 centre, float radius)
        {
            var up = centre.normalized;
            var east = Vector3.Cross(Vector3.up, up).normalized;
            var north = Vector3.Cross(up, east);
            var steps = (int)(radius / GridMetres);
            var seen = new HashSet<(int, int, int)>();
            var spots = new List<Vector3>();
            for (var x = -steps; x <= steps; x++)
            {
                for (var y = -steps; y <= steps; y++)
                {
                    var flat = ((east * x) + (north * y)) * GridMetres;
                    if (flat.sqrMagnitude > radius * radius)
                    {
                        continue;
                    }
                    var spot = _factory.planet.aux.Snap(centre + flat, true);
                    if (seen.Add(Key(spot)))
                    {
                        spots.Add(spot);
                    }
                }
            }
            return spots
                .OrderBy(s => (s - centre).sqrMagnitude)
                .ToList();
        }

        private static (int, int, int) Key(Vector3 spot)
        {
            return ((int)Math.Round(spot.x * 4), (int)Math.Round(spot.y * 4), (int)Math.Round(spot.z * 4));
        }
    }
}
