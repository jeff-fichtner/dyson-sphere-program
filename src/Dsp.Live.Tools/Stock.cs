using System;
using System.Collections.Generic;
using System.Linq;

namespace Dsp.Live.Tools
{
    /// <summary>Everything that can be built with: what lies in storage boxes on every planet, and what the player carries.</summary>
    internal sealed class Stock
    {
        private readonly Player _player;
        private readonly List<StorageComponent> _boxes;
        private readonly HashSet<StorageComponent> _salvage;
        private readonly Dictionary<int, int> _boxed = new Dictionary<int, int>();

        private Stock(Player player, List<StorageComponent> boxes, HashSet<StorageComponent> salvage)
        {
            _player = player;
            _boxes = boxes;
            _salvage = salvage;
            foreach (var box in boxes)
            {
                foreach (var grid in box.grids)
                {
                    if (grid.itemId > 0 && grid.count > 0)
                    {
                        _boxed.TryGetValue(grid.itemId, out var sum);
                        _boxed[grid.itemId] = sum + grid.count;
                    }
                }
            }
        }

        public IReadOnlyDictionary<int, int> Boxed => _boxed;

        public int Boxes => _boxes.Count;

        public int FreeSlots => _boxes.Sum(b => b.grids.Take(b.size).Count(g => g.count == 0));

        public static Stock Read()
        {
            var boxes = new List<StorageComponent>();
            var salvage = new HashSet<StorageComponent>();
            foreach (var factory in Here.Data.factories)
            {
                if (factory == null)
                {
                    continue;
                }
                var pool = factory.factoryStorage.storagePool;
                for (var i = 1; i < factory.factoryStorage.storageCursor; i++)
                {
                    if (pool[i] != null && pool[i].id == i && pool[i].entityId > 0)
                    {
                        boxes.Add(pool[i]);
                        if (factory.entityPool[pool[i].entityId].battleBaseId > 0)
                        {
                            salvage.Add(pool[i]);
                        }
                    }
                }
            }
            return new Stock(Here.Player, boxes, salvage);
        }

        public int InBoxes(int item)
        {
            return _boxed.TryGetValue(item, out var count) ? count : 0;
        }

        public int Carried(int item)
        {
            return _player.package.GetItemCount(item);
        }

        public int Total(int item)
        {
            return InBoxes(item) + Carried(item);
        }

        /// <summary>
        /// Takes up to this many from the boxes and returns how many there were. Battlefield Analysis Bases come first,
        /// so that they keep room for what enemies drop.
        /// </summary>
        public int TakeFromBoxes(int item, int count)
        {
            var left = Math.Min(count, InBoxes(item));
            var wanted = left;
            foreach (var box in _salvage.Concat(_boxes))
            {
                if (left <= 0)
                {
                    break;
                }
                left -= box.TakeItem(item, left, out _);
            }
            var taken = wanted - left;
            _boxed[item] = InBoxes(item) - taken;
            return taken;
        }

        /// <summary>
        /// Puts items in the boxes, beside the same item first, and returns how many fitted. Battlefield Analysis Bases
        /// are left out: they need their room for what enemies drop.
        /// </summary>
        public int PutInBoxes(int item, int count)
        {
            var left = count;
            foreach (var box in _boxes.Where(b => !_salvage.Contains(b)).OrderByDescending(b => b.GetItemCount(item) > 0))
            {
                if (left <= 0)
                {
                    break;
                }
                left -= box.AddItem(item, left, 0, out _, false);
            }
            var put = count - left;
            _boxed[item] = InBoxes(item) + put;
            return put;
        }

        /// <summary>Moves items from the boxes to the player until they carry this many, as far as there are any and there is room.</summary>
        public void Carry(int item, int count)
        {
            var missing = count - Carried(item);
            if (missing <= 0)
            {
                return;
            }
            var taken = TakeFromBoxes(item, missing);
            var added = _player.package.AddItemStacked(item, taken, 0, out _);
            if (added < taken)
            {
                PutInBoxes(item, taken - added);
            }
        }
    }
}
