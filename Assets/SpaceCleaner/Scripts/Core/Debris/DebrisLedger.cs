using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>Where a piece of debris currently is.</summary>
    public enum DebrisLocation : byte
    {
        /// <summary>Floating in space, can be collected.</summary>
        World = 0,

        /// <summary>In the player's inventory, not yet recycled.</summary>
        Carried = 1,

        /// <summary>Burned in the incinerator. Final; never returns.</summary>
        Recycled = 2,

        /// <summary>Still part of a large wreck: becomes <see cref="World"/> when its attachment point is cut.</summary>
        Attached = 3,
    }

    /// <summary>
    /// Source of truth for the location of every piece of debris in the prototype field.
    /// Maintains running totals so that <c>World + Carried + Recycled + Attached == Total</c> holds
    /// after every operation (checked by <see cref="CheckInvariant"/>). Parts of large wrecks are in
    /// the ledger from the start (as Attached), so cutting a wreck only moves units, never creates them.
    ///
    /// M1 keeps one byte per piece (300 pieces). The architecture for M4 replaces this
    /// with per-chunk aggregates; the public operations stay the same.
    /// </summary>
    public sealed class DebrisLedger
    {
        private readonly DebrisLocation[] _locations;
        private readonly long[] _units;

        public DebrisLedger(IReadOnlyList<long> unitsPerPiece)
            : this(unitsPerPiece, unitsPerPiece?.Count ?? 0)
        {
        }

        /// <summary>Ids from <paramref name="firstAttachedId"/> on are wreck parts and start <see cref="DebrisLocation.Attached"/>.</summary>
        public DebrisLedger(IReadOnlyList<long> unitsPerPiece, int firstAttachedId)
        {
            if (unitsPerPiece == null)
            {
                throw new ArgumentNullException(nameof(unitsPerPiece));
            }

            _locations = new DebrisLocation[unitsPerPiece.Count];
            _units = new long[unitsPerPiece.Count];
            long total = 0;
            for (int i = 0; i < unitsPerPiece.Count; i++)
            {
                long u = unitsPerPiece[i];
                if (u <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(unitsPerPiece), $"Debris {i} has non-positive units {u}.");
                }

                _units[i] = u;
                total = checked(total + u);
            }

            if (firstAttachedId < 0 || firstAttachedId > unitsPerPiece.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(firstAttachedId));
            }

            FirstAttachedId = firstAttachedId;
            TotalUnits = total;
            ResetLocations();
        }

        /// <summary>First id of a wreck part; ids below it are small debris.</summary>
        public int FirstAttachedId { get; }

        public int Count => _locations.Length;
        public long TotalUnits { get; }
        public long WorldUnits { get; private set; }
        public long CarriedUnits { get; private set; }
        public long RecycledUnits { get; private set; }
        public long AttachedUnits { get; private set; }

        public int RecycledCount { get; private set; }

        /// <summary>Recycled share of the total pollution, in [0, 1].</summary>
        public double CleanedFraction => TotalUnits == 0 ? 1.0 : (double)RecycledUnits / TotalUnits;

        public bool IsValidId(int id) => id >= 0 && id < _locations.Length;

        public DebrisLocation GetLocation(int id)
        {
            EnsureValid(id);
            return _locations[id];
        }

        public long GetUnits(int id)
        {
            EnsureValid(id);
            return _units[id];
        }

        /// <summary>
        /// Moves a piece between locations. Only the transitions of the game loop are legal:
        /// World→Carried (collect), Carried→World (death), Carried→Recycled (incinerate),
        /// Attached→World (a wreck part is cut off).
        /// Returns false and changes nothing for anything else.
        /// </summary>
        public bool TryMove(int id, DebrisLocation from, DebrisLocation to)
        {
            if (!IsValidId(id) || _locations[id] != from || !IsLegalTransition(from, to))
            {
                return false;
            }

            long u = _units[id];
            AddToTotal(from, -u);
            AddToTotal(to, u);
            _locations[id] = to;
            if (to == DebrisLocation.Recycled)
            {
                RecycledCount++;
            }

            return true;
        }

        public static bool IsLegalTransition(DebrisLocation from, DebrisLocation to)
        {
            return (from == DebrisLocation.World && to == DebrisLocation.Carried)
                || (from == DebrisLocation.Carried && to == DebrisLocation.World)
                || (from == DebrisLocation.Carried && to == DebrisLocation.Recycled)
                || (from == DebrisLocation.Attached && to == DebrisLocation.World);
        }

        /// <summary>Recomputes totals from scratch and compares them with the running counters.</summary>
        public bool CheckInvariant()
        {
            long w = 0, c = 0, r = 0, a = 0;
            for (int i = 0; i < _locations.Length; i++)
            {
                switch (_locations[i])
                {
                    case DebrisLocation.World: w += _units[i]; break;
                    case DebrisLocation.Carried: c += _units[i]; break;
                    case DebrisLocation.Recycled: r += _units[i]; break;
                    case DebrisLocation.Attached: a += _units[i]; break;
                    default: return false;
                }
            }

            return w == WorldUnits && c == CarriedUnits && r == RecycledUnits && a == AttachedUnits
                && checked(WorldUnits + CarriedUnits + RecycledUnits + AttachedUnits) == TotalUnits
                && WorldUnits >= 0 && CarriedUnits >= 0 && RecycledUnits >= 0 && AttachedUnits >= 0;
        }

        public List<int> GetIds(DebrisLocation location)
        {
            var result = new List<int>();
            for (int i = 0; i < _locations.Length; i++)
            {
                if (_locations[i] == location)
                {
                    result.Add(i);
                }
            }

            return result;
        }

        /// <summary>
        /// Rebuilds state from a save: small debris starts in the world and wreck parts attached,
        /// then released (cut off), recycled and carried ids are applied. Throws if the ids are invalid
        /// or overlap; the caller validates first so a corrupt save never reaches this point.
        /// </summary>
        internal void RestoreFrom(IEnumerable<int> releasedIds, IEnumerable<int> recycledIds, IEnumerable<int> carriedIds)
        {
            ResetLocations();
            foreach (int id in releasedIds)
            {
                if (!TryMove(id, DebrisLocation.Attached, DebrisLocation.World))
                {
                    throw new InvalidOperationException($"Cannot release wreck part {id}.");
                }
            }

            foreach (int id in recycledIds)
            {
                if (!TryMove(id, DebrisLocation.World, DebrisLocation.Carried) || !TryMove(id, DebrisLocation.Carried, DebrisLocation.Recycled))
                {
                    throw new InvalidOperationException($"Cannot restore recycled debris {id}.");
                }
            }

            foreach (int id in carriedIds)
            {
                if (!TryMove(id, DebrisLocation.World, DebrisLocation.Carried))
                {
                    throw new InvalidOperationException($"Cannot restore carried debris {id}.");
                }
            }
        }

        private void ResetLocations()
        {
            WorldUnits = 0;
            CarriedUnits = 0;
            RecycledUnits = 0;
            AttachedUnits = 0;
            RecycledCount = 0;
            for (int i = 0; i < _locations.Length; i++)
            {
                bool attached = i >= FirstAttachedId;
                _locations[i] = attached ? DebrisLocation.Attached : DebrisLocation.World;
                if (attached)
                {
                    AttachedUnits += _units[i];
                }
                else
                {
                    WorldUnits += _units[i];
                }
            }
        }

        private void AddToTotal(DebrisLocation loc, long delta)
        {
            switch (loc)
            {
                case DebrisLocation.World: WorldUnits = checked(WorldUnits + delta); break;
                case DebrisLocation.Carried: CarriedUnits = checked(CarriedUnits + delta); break;
                case DebrisLocation.Recycled: RecycledUnits = checked(RecycledUnits + delta); break;
                case DebrisLocation.Attached: AttachedUnits = checked(AttachedUnits + delta); break;
            }
        }

        private void EnsureValid(int id)
        {
            if (!IsValidId(id))
            {
                throw new ArgumentOutOfRangeException(nameof(id), $"Unknown debris id {id}.");
            }
        }
    }
}
