using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>One placed magnetic buoy. Position is in field coordinates (the ship at the origin).</summary>
    public sealed class V2Buoy
    {
        public readonly int Index;
        public float X, Y, Z;
        public bool Placed;
        /// <summary>Pieces in the buoy's hold (ledger state InContainer, container id = <see cref="ContainerId"/>).</summary>
        public readonly List<int> Hold = new List<int>();
        /// <summary>Pull work accumulated toward the next capture (pieces).</summary>
        public double Charge;
        public double SearchCooldown;
        public long PiecesCaptured;

        public V2Buoy(int index)
        {
            Index = index;
        }

        public int Owner => V2BuoyField.OwnerBase + Index;
        public int ContainerId => V2BuoyField.ContainerBase + Index;
        public int Count => Hold.Count;
    }

    /// <summary>
    /// Magnetic buoys: the player places them in the field; each one pulls free METAL debris (small and medium) within its radius into
    /// its own hold at a steady rate (pieces per second) until the hold is full. The player or transporter drones empty it and carry
    /// the pieces to the furnace. Buoys never burn anything, need no charging or fuel, and own pieces only through the ledger.
    /// A buoy concentrates a remote patch of the field into one pickup point (the gravity collector is carried, drones move).
    /// </summary>
    public sealed class V2BuoyField
    {
        public const int OwnerBase = 40_000;
        public const int ContainerBase = 100;
        private const double SearchCooldownSec = 0.25;

        /// <summary>Buoys pull metal up to this size class (the large wreckage needs the grabber or heavy drones).</summary>
        public const V2SizeClass MaxSize = V2SizeClass.Medium;

        private readonly V2Game _game;
        private readonly V2FieldLayout _field;
        private readonly List<V2Buoy> _buoys = new List<V2Buoy>();
        private float _limit;
        private float _qx, _qy, _qz;
        private readonly Func<int, bool> _accept;

        public V2BuoyField(V2Game game, V2FieldLayout field)
        {
            _game = game;
            _field = field;
            _accept = Accept;
        }

        public IReadOnlyList<V2Buoy> Buoys
        {
            get
            {
                Sync();
                return _buoys;
            }
        }

        public int Owned => (int)_game.Stats[V2Stat.BuoyCount];
        public double RadiusM => _game.Stats[V2Stat.BuoyRadiusM];
        public double RatePps => _game.Stats[V2Stat.BuoyRatePps];
        public int Capacity => (int)_game.Stats[V2Stat.BuoyCapacity];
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

        public V2Buoy Find(int index)
        {
            Sync();
            return index > 0 && index <= _buoys.Count ? _buoys[index - 1] : null;
        }

        private bool Accept(int id)
        {
            var l = _game.Ledger;
            return id < l.OriginalCount && l.StateOf(id) == V2PieceState.InWorld && l.IsMetal(id) && l.SizeOf(id) <= MaxSize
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
            int cap = Capacity;
            double rate = RatePps;
            var l = _game.Ledger;
            foreach (var b in _buoys)
            {
                if (!b.Placed || b.Count >= cap)
                {
                    b.Charge = 0;
                    continue;
                }

                b.Charge = Math.Min(b.Charge + rate * dt, cap - b.Count);
                b.SearchCooldown -= dt;
                if (b.SearchCooldown > 0)
                {
                    continue;
                }

                // several captures per tick are allowed when the charge covers them (keeps the rate frame-rate independent)
                for (int guard = 0; guard < 16 && b.Charge >= 1.0 && b.Count < cap; guard++)
                {
                    _qx = b.X;
                    _qy = b.Y;
                    _qz = b.Z;
                    _limit = radius * radius;
                    int id = _field.Nearest(b.X, b.Y, b.Z, radius, _accept, V2SizeClass.Small, MaxSize);
                    if (id < 0)
                    {
                        b.SearchCooldown = SearchCooldownSec * 4; // nothing left nearby: look again later
                        break;
                    }

                    if (!l.TryPickUp(id, b.Owner) || !l.TryStoreInContainer(id, b.Owner, b.ContainerId))
                    {
                        l.TryDrop(id, b.Owner);
                        break;
                    }

                    b.Charge -= 1.0;
                    b.Hold.Add(id);
                    b.PiecesCaptured++;
                    PiecesCaptured++;
                    captured?.Add(id);
                }

                if (b.Charge < 1.0)
                {
                    b.SearchCooldown = SearchCooldownSec;
                }
            }
        }

        /// <summary>
        /// Moves up to <paramref name="max"/> pieces from a buoy's hold to a new owner (player / drone, state Carried).
        /// Returns how many moved; nothing is lost on partial moves.
        /// </summary>
        public int TakeFrom(V2Buoy b, int newOwner, int max, List<int> into)
        {
            var l = _game.Ledger;
            int moved = 0;
            for (int i = b.Hold.Count - 1; i >= 0 && moved < max; i--)
            {
                int p = b.Hold[i];
                b.Hold.RemoveAt(i);
                if (l.TryTakeFromContainer(p, b.ContainerId, newOwner))
                {
                    into.Add(p);
                    moved++;
                }
            }

            return moved;
        }

        /// <summary>Fullest placed buoy with at least <paramref name="minPieces"/> in its hold, or null.</summary>
        public V2Buoy Fullest(int minPieces = 1)
        {
            V2Buoy best = null;
            foreach (var b in _buoys)
            {
                if (b.Placed && b.Count >= minPieces && (best == null || b.Count > best.Count))
                {
                    best = b;
                }
            }

            return best;
        }

        /// <summary>Rebuilds every hold from the ledger after a load (pieces InContainer with a buoy container id).</summary>
        public void RebuildFromLedger()
        {
            Sync();
            foreach (var b in _buoys)
            {
                b.Hold.Clear();
            }

            _game.Ledger.ForEachHeld((p, st, owner) =>
            {
                int id = -owner;
                if (st == V2PieceState.InContainer && id > ContainerBase && id <= ContainerBase + _buoys.Count)
                {
                    _buoys[id - ContainerBase - 1].Hold.Add(p);
                }
            });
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
