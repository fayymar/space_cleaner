using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// The suit's cargo hold: a list of carried debris ids with a capacity in logical units.
    /// It never holds more units than its capacity (capacity can only be raised by upgrades)
    /// and never holds the same id twice.
    /// </summary>
    public sealed class Inventory
    {
        private readonly List<int> _items = new List<int>();
        private readonly HashSet<int> _set = new HashSet<int>();

        public Inventory(long capacityUnits)
        {
            if (capacityUnits <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacityUnits), "Capacity must be positive.");
            }

            CapacityUnits = capacityUnits;
        }

        public long CapacityUnits { get; private set; }
        public long UsedUnits { get; private set; }
        public long FreeUnits => Math.Max(0, CapacityUnits - UsedUnits);
        public int Count => _items.Count;
        public bool IsEmpty => _items.Count == 0;
        public bool IsFull => UsedUnits >= CapacityUnits;

        public IReadOnlyList<int> Items => _items;

        public bool Contains(int id) => _set.Contains(id);

        public bool CanFit(long units) => units > 0 && units <= FreeUnits;

        public bool TryAdd(int id, long units)
        {
            if (!CanFit(units) || _set.Contains(id))
            {
                return false;
            }

            _items.Add(id);
            _set.Add(id);
            UsedUnits += units;
            return true;
        }

        /// <summary>Empties the hold and returns what was in it.</summary>
        public List<int> TakeAll()
        {
            var taken = new List<int>(_items);
            _items.Clear();
            _set.Clear();
            UsedUnits = 0;
            return taken;
        }

        /// <summary>Raises the capacity. Lowering is not allowed: an upgrade is never lost.</summary>
        public bool TryRaiseCapacity(long newCapacityUnits)
        {
            if (newCapacityUnits < CapacityUnits)
            {
                return false;
            }

            CapacityUnits = newCapacityUnits;
            return true;
        }
    }
}
