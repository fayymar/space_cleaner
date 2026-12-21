using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>One placed magnetic buoy. Position is in field coordinates (x away from the ship).</summary>
    public sealed class V2Buoy
    {
        public readonly int Index;
        public float X, Y, Z;
        public bool Placed;
        /// <summary>Pieces in the buoy's hold (ledger state InContainer, container id = <see cref="ContainerId"/>).</summary>
        public readonly List<int> Hold = new List<int>();
        public int HoldLiters;
        /// <summary>Liters of pull work accumulated toward the next capture.</summary>
        public double Charge;
        public double SearchCooldown;
        public long PiecesCaptured;

        public V2Buoy(int index)
        {
            Index = index;
        }

        public int Owner => V2BuoyField.OwnerBase + Index;
        public int ContainerId => V2BuoyField.ContainerBase + Index;
    }

    /// <summary>
    /// Magnetic buoys (approved for V2.1): the player places them in the field; each one pulls free debris within its radius into its own
    /// hold at a steady rate (liters per second) until the hold is full. The player or transporter drones empty it and carry the pieces
    /// to the furnace. Buoys never burn anything, need no charging or fuel, and own pieces only through the ledger (no double capture).
    /// Their role differs from the gravity collector (carried by the player) and the drones (they move): a buoy concentrates a
    /// remote patch of the field into one pickup point.
    /// </summary>
    public sealed class V2BuoyField
    {
        public const int OwnerBase = 40_000;
        public const int ContainerBase = 100;
        private const double SearchCooldownSec = 0.25;

        private readonly V2Game _game;
        private readonly V2FieldLayout _field;
        private readonly List<V2Buoy> _buoys = new List<V2Buoy>();
        private float _limit;
        private float _qx, _qy, _qz;
        private int _qMax;
        private readonly Func<int, bool> _accept;

        public V2BuoyField(V2Game game, V2FieldLayout field)
        {
            _game = game;
            _field = field;
            _accept = Accept;
        }

        public IReadOnlyList<V2Buoy> Buoys => _buoys;
        public int Owned => (int)_game.Stats[V2Stat.BuoyCount];
        public double RadiusM => _game.Stats[V2Stat.BuoyRadiusM];
        public double RateLps => _game.Stats[V2Stat.BuoyRateLps];
        public int CapacityLiters => (int)_game.Stats[V2Stat.BuoyCapacityL];
        public long PiecesCaptured { get; private set; }

        private void Sync()
        {
            while (_buoys.Count < Owned)
            {
                _buoys.Add(new V2Buoy(_buoys.Count + 1));
            }
        }

        /// <summary>Buoys bought but not placed yet.</summary>
        public int Unplaced
        {
            get
            {
                Sync();
                int n = 0;
                foreach (var b in _buoys)
                {
                    if (!b.Placed)
                    {
                        n++;
                    }
                }

                return n;
            }
        }

        /// <summary>Places (or moves) a buoy. Moving keeps its hold. Returns the buoy or null when none is owned.</summary>
        public V2Buoy Place(float x, float y, float z, int preferIndex = -1)
        {
            Sync();
            V2Buoy target = null;
            if (preferIndex > 0 && preferIndex <= _buoys.Count)
            {
                target = _buoys[preferIndex - 1];
            }

            if (target == null)
            {
                foreach (var b in _buoys)
                {
                    if (!b.Placed)
                    {
                        target = b;
                        break;
                    }
                }
            }

            if (target == null)
            {
                return null;
            }

            target.X = x;
            target.Y = y;
            target.Z = z;
            target.Placed = true;
            target.SearchCooldown = 0;
            return target;
        }

        public V2Buoy Find(int index) => index > 0 && index <= _buoys.Count ? _buoys[index - 1] : null;

        private bool Accept(int id)
        {
            var l = _game.Ledger;
            return id < l.OriginalCount && l.StateOf(id) == V2PieceState.InWorld && l.VolumeLitersOf(id) <= _qMax
                && Dist2(_field.X[id] - _qx, _field.Y[id] - _qy, _field.Z[id] - _qz) <= _limit;
        }

        private static float Dist2(float a, float b, float c) => a * a + b * b + c * c;

        /// <summary>Advances the pull of every placed buoy. Captured pieces are reported through <paramref name="captured"/> (presentation: fly-in effect).</summary>
        public void Tick(double dt, List<int> captured = null)
        {
            if (!(dt > 0))
            {
                return;
            }

            Sync();
            float radius = (float)RadiusM;
            int cap = CapacityLiters;
            double rate = RateLps;
            var l = _game.Ledger;
            foreach (var b in _buoys)
            {
                if (!b.Placed || b.HoldLiters >= cap)
                {
                    b.Charge = 0;
                    continue;
                }

                b.Charge = Math.Min(b.Charge + rate * dt, cap);
                b.SearchCooldown -= dt;
                if (b.SearchCooldown > 0)
                {
                    continue;
                }

                // several captures per tick are allowed when the charge covers them (keeps the rate frame-rate independent)
                for (int guard = 0; guard < 16; guard++)
                {
                    _qx = b.X;
                    _qy = b.Y;
                    _qz = b.Z;
                    _qMax = (int)Math.Min(cap - b.HoldLiters, int.MaxValue);
                    _limit = radius * radius;
                    int id = _field.Nearest(b.X, b.Y, b.Z, radius, _accept);
                    if (id < 0)
                    {
                        b.SearchCooldown = SearchCooldownSec * 4; // nothing left nearby: look again later
                        break;
                    }

                    int v = l.VolumeLitersOf(id);
                    if (b.Charge < v)
                    {
                        b.SearchCooldown = SearchCooldownSec;
                        break;
                    }

                    if (!l.TryPickUp(id, b.Owner) || !l.TryStoreInContainer(id, b.Owner, b.ContainerId))
                    {
                        l.TryDrop(id, b.Owner);
                        break;
                    }

                    b.Charge -= v;
                    b.Hold.Add(id);
                    b.HoldLiters += v;
                    b.PiecesCaptured++;
                    PiecesCaptured++;
                    captured?.Add(id);
                }
            }
        }

        /// <summary>
        /// Moves pieces from a buoy's hold to a new owner (player hand / drone), up to <paramref name="maxLiters"/>.
        /// Returns the moved pieces (state Carried, owner = <paramref name="newOwner"/>); nothing is lost on partial moves.
        /// </summary>
        public int TakeFrom(V2Buoy b, int newOwner, int maxLiters, List<int> into)
        {
            var l = _game.Ledger;
            int moved = 0;
            for (int i = 0; i < b.Hold.Count;)
            {
                int p = b.Hold[i];
                int v = l.VolumeLitersOf(p);
                if (v > maxLiters)
                {
                    i++;
                    continue;
                }

                if (!l.TryTakeFromContainer(p, b.ContainerId, newOwner))
                {
                    b.Hold.RemoveAt(i); // stale entry (cannot happen through the public API)
                    continue;
                }

                b.Hold.RemoveAt(i);
                b.HoldLiters -= v;
                maxLiters -= v;
                into.Add(p);
                moved++;
            }

            return moved;
        }

        /// <summary>Fullest placed buoy with something in its hold (transporters empty buoys like depots), or null.</summary>
        public V2Buoy Fullest()
        {
            V2Buoy best = null;
            foreach (var b in _buoys)
            {
                if (b.Placed && b.Hold.Count > 0 && (best == null || b.HoldLiters > best.HoldLiters))
                {
                    best = b;
                }
            }

            return best;
        }

        /// <summary>Puts everything back into the field (used before a save: holds are stored as free pieces, positions are kept).</summary>
        public void ReleaseAll()
        {
            var l = _game.Ledger;
            foreach (var b in _buoys)
            {
                foreach (int p in b.Hold)
                {
                    if (l.TryTakeFromContainer(p, b.ContainerId, b.Owner))
                    {
                        l.TryDrop(p, b.Owner);
                    }
                }

                b.Hold.Clear();
                b.HoldLiters = 0;
            }
        }

        /// <summary>Saved placements (index, x, y, z) of placed buoys.</summary>
        public List<float[]> ExportPlacements()
        {
            var list = new List<float[]>();
            foreach (var b in _buoys)
            {
                if (b.Placed)
                {
                    list.Add(new[] { b.Index, b.X, b.Y, b.Z });
                }
            }

            return list;
        }

        public void ImportPlacements(IEnumerable<float[]> placements)
        {
            Sync();
            if (placements == null)
            {
                return;
            }

            foreach (var p in placements)
            {
                if (p == null || p.Length < 4)
                {
                    continue;
                }

                int idx = (int)p[0];
                if (idx >= 1 && idx <= _buoys.Count && !float.IsNaN(p[1]) && !float.IsNaN(p[2]) && !float.IsNaN(p[3]))
                {
                    Place(p[1], p[2], p[3], idx);
                }
            }
        }
    }
}
