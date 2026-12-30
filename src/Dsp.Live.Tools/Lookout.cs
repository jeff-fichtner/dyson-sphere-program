using System;
using System.Collections.Generic;
using System.Linq;

namespace Dsp.Live.Tools
{
    /// <summary>
    /// Finds out what the game gives no notice of, by looking again and again and telling what became different:
    /// grids that can't feed their machines, buildings that show a warning sign, stations run dry, Dark Fog attacks,
    /// and where the player is. How things stood at the first look isn't told, but for grids that are short.
    /// </summary>
    internal sealed class Lookout
    {
        /// <summary>The signs above buildings that are worth telling: the kind of event, what is wrong, and what it is called when it is over.</summary>
        private static readonly Dictionary<uint, (string Kind, string Trouble, string? Over)> Signs = new Dictionary<uint, (string Kind, string Trouble, string? Over)>
        {
            [SignData.NO_POWER_CONN] = ("power", "not on a power grid", "on a power grid again"),
            [SignData.NO_POWER] = ("power", "without power", "powered again"),
            [SignData.NO_FUEL] = ("power", "out of fuel", "fuelled again"),
            [SignData.CUT_PRODUCTION_SOON] = ("vein", "on veins that run out soon", null),
            [SignData.NO_AMMO] = ("defence", "out of ammunition", "loaded again"),
            [SignData.SHIELD_BREAK] = ("defence", "with its shield broken", "shielding again"),
        };

        private readonly Action<string, string> _tell;
        private readonly HashSet<(int Planet, int Network)> _short = new HashSet<(int Planet, int Network)>();
        private readonly HashSet<(int Planet, int Base)> _attacking = new HashSet<(int Planet, int Base)>();
        private readonly HashSet<(int Star, int Orbit)> _hivesAttacking = new HashSet<(int Star, int Orbit)>();
        private readonly Dictionary<int, Building[]> _signs = new Dictionary<int, Building[]>();
        private readonly Dictionary<(int Planet, int Station), Slot[]> _stock = new Dictionary<(int Planet, int Station), Slot[]>();
        private GameData? _data;

        /// <summary>The planet the player walks or flies on; 0 out in space.</summary>
        private int? _on;
        private bool? _isAlive;

        /// <param name="tell">Is given the kind of event and what happened.</param>
        public Lookout(Action<string, string> tell)
        {
            _tell = tell;
        }

        /// <summary>Tells what is different since the look before. Another game starts afresh.</summary>
        public void Look(GameData data)
        {
            if (data != _data)
            {
                _data = data;
                _short.Clear();
                _attacking.Clear();
                _hivesAttacking.Clear();
                _signs.Clear();
                _stock.Clear();
                _on = null;
                _isAlive = null;
            }
            LookAtThePlayer(data);
            LookAtHives(data);
            for (var i = 0; i < data.factoryCount; i++)
            {
                LookAtPower(data.factories[i]);
                LookAtBases(data.factories[i]);
                LookAtSigns(data.factories[i]);
                LookAtStations(data.factories[i]);
            }
        }

        private void LookAtThePlayer(GameData data)
        {
            var player = data.mainPlayer;
            var on = player.movementState < EMovementState.Sail ? data.localPlanet?.id ?? 0 : 0;
            if (_on is int before && before != on)
            {
                if (before > 0)
                {
                    _tell("left", On(before));
                }
                if (on > 0)
                {
                    _tell("landed", On(on));
                }
            }
            _on = on;
            if (_isAlive == false && player.isAlive)
            {
                _tell("mecha", "The mecha is whole again");
            }
            _isAlive = player.isAlive;
        }

        private void LookAtHives(GameData data)
        {
            foreach (var first in data.spaceSector?.dfHives ?? Array.Empty<EnemyDFHiveSystem>())
            {
                for (var hive = first; hive != null; hive = hive.nextSibling)
                {
                    var key = (hive.starData.id, hive.hiveOrbitIndex);
                    var name = $"Dark Fog hive{hive.displayName} at {hive.starData.displayName}";
                    if (hive.hasAssaultingUnit)
                    {
                        if (_hivesAttacking.Add(key))
                        {
                            _tell("attack", $"{name} sends ships");
                        }
                    }
                    else if (_hivesAttacking.Remove(key))
                    {
                        _tell("attack", $"The attack from {name} is over");
                    }
                }
            }
        }

        private void LookAtPower(PlanetFactory factory)
        {
            const double Enough = 0.999;
            var power = factory.powerSystem;
            for (var id = 1; id < power.netCursor; id++)
            {
                var net = power.netPool[id];
                var key = (factory.planetId, id);
                var isShort = net != null && net.id == id && net.energyRequired > 0 && net.consumerRatio < Enough;
                if (isShort && _short.Add(key))
                {
                    _tell("power", $"Short on {On(factory.planetId)}, network {id}: {net!.consumerRatio * 100:0}% of what is needed");
                }
                else if (!isShort && _short.Remove(key))
                {
                    _tell("power", $"Enough again on {On(factory.planetId)}, network {id}");
                }
            }
        }

        private void LookAtBases(PlanetFactory factory)
        {
            var bases = factory.enemySystem.bases;
            for (var id = 1; id < bases.cursor; id++)
            {
                var one = bases.buffer[id];
                var key = (factory.planetId, id);
                var isAttacking = one != null && one.id == id && one.hasAssaultingUnit;
                if (isAttacking && _attacking.Add(key))
                {
                    _tell("attack", $"Dark Fog base {id} on {On(factory.planetId)} sends units");
                }
                else if (!isAttacking && _attacking.Remove(key))
                {
                    _tell("attack", $"The attack from Dark Fog base {id} on {On(factory.planetId)} is over");
                }
            }
        }

        /// <summary>
        /// The signs the game puts above buildings, on every planet. One counts from the second look that finds it,
        /// since a building has it for a moment while it is being connected.
        /// </summary>
        private void LookAtSigns(PlanetFactory factory)
        {
            var count = factory.entityCursor;
            var isFirst = !_signs.TryGetValue(factory.planetId, out var seen);
            seen ??= Array.Empty<Building>();
            if (seen.Length < count)
            {
                Array.Resize(ref seen, factory.entityPool.Length);
                _signs[factory.planetId] = seen;
            }
            var changed = new Dictionary<(uint Sign, bool IsOver, int Item), List<int>>();
            for (var id = 1; id < seen.Length; id++)
            {
                ref var building = ref seen[id];
                var isThere = id < count && factory.entityPool[id].id == id;
                var item = isThere ? (int)factory.entityPool[id].protoId : 0;
                if (item != building.Item)
                {
                    building = new Building { Item = item };
                }
                if (!isThere)
                {
                    continue;
                }
                var sign = factory.entitySignPool[id].signType;
                sign = Signs.ContainsKey(sign) ? sign : SignData.NONE;
                var isSteady = sign == building.Before || isFirst;
                building.Before = sign;
                if (!isSteady || sign == building.Told)
                {
                    continue;
                }
                if (!isFirst)
                {
                    var isOver = sign == SignData.NONE;
                    var key = (isOver ? building.Told : sign, isOver, item);
                    if (!changed.TryGetValue(key, out var ids))
                    {
                        changed[key] = ids = new List<int>();
                    }
                    ids.Add(id);
                }
                building.Told = sign;
            }
            foreach (var change in changed)
            {
                var about = Signs[change.Key.Sign];
                var how = change.Key.IsOver ? about.Over : about.Trouble;
                if (how != null)
                {
                    _tell(about.Kind, $"{Named(change.Key.Item, change.Value)} on {On(factory.planetId)}: {how}");
                }
            }
        }

        /// <summary>An item that a station had and has no more of; it counts as stocked again from a tenth of its slot on.</summary>
        private void LookAtStations(PlanetFactory factory)
        {
            const int Tenth = 10;
            var stations = factory.transport;
            for (var id = 1; id < stations.stationCursor; id++)
            {
                var station = stations.stationPool[id];
                var key = (factory.planetId, id);
                if (station == null || station.id != id || station.storage == null)
                {
                    _stock.Remove(key);
                    continue;
                }
                if (!_stock.TryGetValue(key, out var seen) || seen.Length != station.storage.Length)
                {
                    _stock[key] = seen = new Slot[station.storage.Length];
                }
                for (var i = 0; i < seen.Length; i++)
                {
                    var now = station.storage[i];
                    if (now.itemId != seen[i].Item)
                    {
                        seen[i] = new Slot { Item = now.itemId };
                    }
                    if (now.itemId == 0)
                    {
                        continue;
                    }
                    var where = $"{Here.ItemName(factory.entityPool[station.entityId].protoId)} {station.entityId} on {On(factory.planetId)}";
                    if (now.count > 0 && now.count >= now.max / Tenth)
                    {
                        if (seen[i].IsDry)
                        {
                            _tell("station", $"{where} has {Here.ItemName(now.itemId)} again");
                        }
                        seen[i].HadSome = true;
                        seen[i].IsDry = false;
                    }
                    else if (now.count > 0)
                    {
                        seen[i].HadSome = true;
                    }
                    else if (seen[i].HadSome && !seen[i].IsDry)
                    {
                        seen[i].IsDry = true;
                        _tell("station", $"{where} has run out of {Here.ItemName(now.itemId)}, which it {Does(now)}");
                    }
                }
            }
        }

        private static string Does(StationStore slot)
        {
            return (slot.localLogic, slot.remoteLogic) switch
            {
                (ELogisticStorage.Supply, _) or (_, ELogisticStorage.Supply) => "supplies",
                (ELogisticStorage.Demand, _) or (_, ELogisticStorage.Demand) => "asks for",
                _ => "stores",
            };
        }

        private static string Named(int item, List<int> ids)
        {
            const int Shown = 10;
            var list = string.Join(", ", ids.Take(Shown)) + (ids.Count > Shown ? ", ..." : "");
            return ids.Count == 1 ? $"{Here.ItemName(item)} {list}" : $"{ids.Count} × {Here.ItemName(item)} ({list})";
        }

        /// <summary>A planet by its name and id.</summary>
        internal static string On(int planetId)
        {
            var planet = GameMain.galaxy?.PlanetById(planetId);
            return planet == null ? $"planet {planetId}" : $"{planet.displayName} ({planet.id})";
        }

        private struct Building
        {
            public int Item;
            public uint Before;
            public uint Told;
        }

        private struct Slot
        {
            public int Item;
            public bool HadSome;
            public bool IsDry;
        }
    }
}
