using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// A cargo hold: a list of debris ids with a capacity. Used for the suit's hold and (M13) for every equipment store
    /// (towed container, beacon, vessel hold, station buffer).
    ///
    /// M13: capacity is <b>volume</b>. A piece normally takes as much volume as it has logical units; the compactor and
    /// the shredder press it so it takes less (<see cref="TryCompress"/>). Its logical units, and therefore its price and
    /// its place in the debris ledger, never change: <see cref="ContentUnits"/> is what the ledger counts, <see cref="UsedUnits"/>
    /// is the volume the hold sees. Without compression both are equal (as before M13).
    /// It never holds more volume than its capacity and never holds the same id twice.
    /// </summary>
    public sealed class Inventory
    {
        private readonly List<int> _items = new List<int>();
        private readonly HashSet<int> _set = new HashSet<int>();
        private readonly Dictionary<int, long> _units = new Dictionary<int, long>();
        private readonly Dictionary<int, long> _volume = new Dictionary<int, long>();

        public Inventory(long capacityUnits)
        {
            if (capacityUnits <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacityUnits), "Capacity must be positive.");
            }

            CapacityUnits = capacityUnits;
        }

        /// <summary>Capacity (volume).</summary>
        public long CapacityUnits { get; private set; }

        /// <summary>Volume in use (equals <see cref="ContentUnits"/> unless something was compressed).</summary>
        public long UsedUnits { get; private set; }

        /// <summary>Logical debris units inside (what the ledger counts and what recycling pays for).</summary>
        public long ContentUnits { get; private set; }

        public long FreeUnits => Math.Max(0, CapacityUnits - UsedUnits);
        public int Count => _items.Count;
        public bool IsEmpty => _items.Count == 0;
        public bool IsFull => UsedUnits >= CapacityUnits;

        /// <summary>Fill share 0..1 (volume).</summary>
        public double Fill => CapacityUnits > 0 ? Math.Min(1.0, (double)UsedUnits / CapacityUnits) : 0.0;

        public IReadOnlyList<int> Items => _items;

        public bool Contains(int id) => _set.Contains(id);

        /// <summary>True when a piece of this volume fits now.</summary>
        public bool CanFit(long volume) => volume > 0 && volume <= FreeUnits;

        public bool TryAdd(int id, long units) => TryAdd(id, units, units);

        /// <summary>Adds a piece of <paramref name="units"/> logical units taking <paramref name="volume"/> (1..units).</summary>
        public bool TryAdd(int id, long units, long volume)
        {
            if (units <= 0 || volume <= 0 || volume > units || !CanFit(volume) || _set.Contains(id))
            {
                return false;
            }

            _items.Add(id);
            _set.Add(id);
            _units[id] = units;
            _volume[id] = volume;
            UsedUnits += volume;
            ContentUnits += units;
            return true;
        }

        public long UnitsOf(int id) => _units.TryGetValue(id, out long u) ? u : 0;

        public long VolumeOf(int id) => _volume.TryGetValue(id, out long v) ? v : 0;

        /// <summary>True when the piece is already pressed (takes less volume than its units).</summary>
        public bool IsCompressed(int id) => _volume.TryGetValue(id, out long v) && _units.TryGetValue(id, out long u) && v < u;

        /// <summary>Presses a piece to <paramref name="newVolume"/> (1..its current volume). Never grows a piece.</summary>
        public bool TryCompress(int id, long newVolume)
        {
            if (!_volume.TryGetValue(id, out long v) || newVolume < 1 || newVolume >= v)
            {
                return false;
            }

            _volume[id] = newVolume;
            UsedUnits -= v - newVolume;
            return true;
        }

        /// <summary>Takes one piece out. Returns false if it is not here.</summary>
        public bool TryRemove(int id)
        {
            if (!_set.Remove(id))
            {
                return false;
            }

            _items.Remove(id);
            UsedUnits -= _volume[id];
            ContentUnits -= _units[id];
            _volume.Remove(id);
            _units.Remove(id);
            return true;
        }

        /// <summary>Empties the hold and returns what was in it.</summary>
        public List<int> TakeAll()
        {
            var taken = new List<int>(_items);
            _items.Clear();
            _set.Clear();
            _units.Clear();
            _volume.Clear();
            UsedUnits = 0;
            ContentUnits = 0;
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
