using System;
using System.Collections.Generic;
using System.Linq;
using Dsp.Live.Protocol;
using UnityEngine;

namespace Dsp.Live.Tools
{
    /// <summary>
    /// The player's hands while a tool builds with them: what the game's own building tools share with the player's
    /// clicks is put aside and comes back at the end. Building at once lends the hand what it builds with, and the reach.
    /// </summary>
    internal sealed class Hands : IDisposable
    {
        private const float WholePlanet = 100000;

        private readonly Player _player;
        private readonly PlayerAction_Build _action;
        private readonly CommandState _command;
        private readonly List<BuildPreview> _template;
        private readonly bool _readyToBuild;
        private readonly float _reach;
        private readonly (int Item, int Count, int Inc) _held;
        private readonly bool _lent;
        private readonly bool _putAside;

        /// <param name="item">What is built.</param>
        /// <param name="lend">How many of it to lend the hand; none when the player pays.</param>
        public Hands(PlanetFactory factory, ItemProto item, int lend)
        {
            _action = BuildingTools.Builder(factory);
            _player = Here.Player;
            _command = _player.controller.cmd;
            _template = _action.templatePreviews;
            _readyToBuild = VFInput.readyToBuild;
            _reach = _player.mecha.buildArea;
            _held = (_player.inhandItemId, _player.inhandItemCount, _player.inhandItemInc);
            _lent = lend > 0;
            _putAside = !_lent && _held.Item != item.ID;
            _action.templatePreviews = new List<BuildPreview>();
            // The panels beside the cursor stay shut.
            VFInput.readyToBuild = false;
            if (_lent)
            {
                _player.mecha.buildArea = WholePlanet;
                Hold(item.ID, lend, 0);
            }
            else if (_putAside)
            {
                // Some of the game's tools use up what is in the hand without looking what it is.
                Hold(0, 0, 0);
            }
        }

        public void Dispose()
        {
            _player.controller.cmd = _command;
            _action.templatePreviews = _template;
            _action.model.cursorText = "";
            _action.model.promptText = "";
            _action.model.cursorState = 0;
            VFInput.readyToBuild = _readyToBuild;
            if (_lent)
            {
                _player.mecha.buildArea = _reach;
                Hold(_held.Item, _held.Count, _held.Inc);
            }
            else if (_putAside)
            {
                var (item, count, inc) = (_player.inhandItemId, _player.inhandItemCount, _player.inhandItemInc);
                Hold(_held.Item, _held.Count, _held.Inc);
                _player.TryAddItemToPackage(item, count, inc, true);
            }
        }

        /// <summary>How many of an item the player could build with now: in the inventory and in the hand.</summary>
        public static int Carried(Player player, int item)
        {
            return player.package.GetItemCount(item) + (player.inhandItemId == item ? player.inhandItemCount : 0);
        }

        /// <summary>A copy of the inventory for a check to take from.</summary>
        public static StorageComponent Copy(StorageComponent package)
        {
            var copy = new StorageComponent(package.size);
            Array.Copy(package.grids, copy.grids, package.size);
            return copy;
        }

        /// <summary>The model of an item as the player builds it.</summary>
        public static PrefabDesc Model(ItemProto item)
        {
            return LDB.models.Select(item.ModelIndex)?.prefabDesc ?? throw new ToolException($"{item.name} can't be built");
        }

        /// <summary>The building or construction order with an id, which is below zero for an order.</summary>
        public static int Object(PlanetFactory factory, int id)
        {
            var exists = id > 0
                ? id < factory.entityCursor && factory.entityPool[id].id == id
                : -id < factory.prebuildCursor && id != 0 && factory.prebuildPool[-id].id == -id;
            return exists ? id : throw new ToolException($"There is no building {id} on {factory.planet.displayName}");
        }

        private void Hold(int item, int count, int inc)
        {
            _player.SetHandItemId_Unsafe(item);
            _player.SetHandItemCount_Unsafe(count);
            _player.SetHandItemInc_Unsafe(inc);
        }
    }

    /// <summary>
    /// While orders are given that cost nothing: the hand is put aside, and at the end the inventory gets back what the
    /// orders took of it. What came in meanwhile stays.
    /// </summary>
    internal sealed class Unpaid : IDisposable
    {
        private readonly Player _player = Here.Player;
        private readonly (int Item, int Count, int Inc) _held;
        private readonly Dictionary<int, (int Count, int Inc)> _carried;

        public Unpaid()
        {
            _held = (_player.inhandItemId, _player.inhandItemCount, _player.inhandItemInc);
            _carried = Carried();
            Hold(0, 0, 0);
        }

        public void Dispose()
        {
            Hold(_held.Item, _held.Count, _held.Inc);
            var now = Carried();
            foreach (var before in _carried)
            {
                now.TryGetValue(before.Key, out var left);
                var taken = before.Value.Count - left.Count;
                if (taken > 0)
                {
                    _player.TryAddItemToPackage(before.Key, taken, Math.Max(0, before.Value.Inc - left.Inc), true);
                }
            }
        }

        private Dictionary<int, (int Count, int Inc)> Carried()
        {
            return _player.package.grids
                .Where(g => g.itemId > 0 && g.count > 0)
                .GroupBy(g => g.itemId)
                .ToDictionary(g => g.Key, g => (g.Sum(x => x.count), g.Sum(x => x.inc)));
        }

        private void Hold(int item, int count, int inc)
        {
            _player.SetHandItemId_Unsafe(item);
            _player.SetHandItemCount_Unsafe(count);
            _player.SetHandItemInc_Unsafe(inc);
        }
    }

    /// <summary>What the game says of buildings that are about to be ordered.</summary>
    internal static class Previews
    {
        public static object Objections(IEnumerable<BuildPreview> previews)
        {
            return previews
                .Where(p => p.condition != EBuildCondition.Ok)
                .GroupBy(p => $"{p.item.name}: {p.condition} ({p.conditionText})")
                .Select(g => new
                {
                    problem = g.Key,
                    count = g.Count(),
                    // Read now: the tool takes its previews back before the answer is written.
                    first = g
                        .Take(3)
                        .Select(p => new { latitude = Here.Latitude(p.lpos), longitude = Here.Longitude(p.lpos) })
                        .ToList(),
                })
                .ToList();
        }
    }
}
