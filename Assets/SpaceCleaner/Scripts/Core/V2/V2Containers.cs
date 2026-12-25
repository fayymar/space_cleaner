using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    public enum V2ContainerMode
    {
        /// <summary>Beside the furnace (bought, not deployed yet, or brought back): emptied together with the player at the furnace.</summary>
        Parked = 0,
        /// <summary>Left in the field: the player and collector drones unload into it, transporters empty it.</summary>
        Anchored = 1,
        /// <summary>Following the player on the tow line: takes what no longer fits into the backpack.</summary>
        Towed = 2,
    }

    /// <summary>One storage container. Position in field coordinates (the ship at the origin).</summary>
    public sealed class V2StorageContainer
    {
        public readonly int Index;
        public float X, Y, Z;
        public V2ContainerMode Mode;
        /// <summary>Pieces inside (ledger state InContainer, container id = <see cref="ContainerId"/>).</summary>
        public readonly List<int> Hold = new List<int>();

        public V2StorageContainer(int index)
        {
            Index = index;
        }

        public int ContainerId => V2ContainerField.ContainerBase + Index;
        public int Count => Hold.Count;
    }

    /// <summary>
    /// Storage containers (up to 6), the only external equipment since V2.4: intermediate points that shorten the way to the furnace. The player unloads into them
    /// (or tows one, which then takes the backpack's overflow), collector drones unload into the nearest anchored one with room
    /// when it is closer than the furnace, and transporter drones carry their contents to the furnace. Pieces are owned only
    /// through the ledger (state InContainer), so nothing is paid twice, lost or moved in a loop: transporters only ever deliver
    /// to the furnace and never into another container.
    /// </summary>
    public sealed class V2ContainerField
    {
        public const int ContainerBase = 200;

        private readonly V2Game _game;
        private readonly List<V2StorageContainer> _items = new List<V2StorageContainer>();

        public V2ContainerField(V2Game game)
        {
            _game = game;
        }

        public IReadOnlyList<V2StorageContainer> Items
        {
            get
            {
                Sync();
                return _items;
            }
        }

        public int Owned => (int)_game.Stats[V2Stat.ContainerCount];
        public int Capacity => (int)_game.Stats[V2Stat.ContainerCapacity];

        private void Sync()
        {
            var cfg = V2FieldConfig.Default();
            while (_items.Count < Owned)
            {
                var c = new V2StorageContainer(_items.Count + 1) { Mode = V2ContainerMode.Parked };
                // parked containers line up beside the furnace intake
                c.X = cfg.FurnaceX + 3f + 3.5f * _items.Count;
                c.Y = cfg.FurnaceY + 4f;
                c.Z = cfg.FurnaceZ;
                _items.Add(c);
            }
        }

        public V2StorageContainer Find(int index)
        {
            Sync();
            return index > 0 && index <= _items.Count ? _items[index - 1] : null;
        }

        public V2StorageContainer FindByContainerId(int containerId) => Find(containerId - ContainerBase);

        public bool IsContainerId(int containerId) => containerId > ContainerBase && containerId <= ContainerBase + 64;

        public int Free(V2StorageContainer c) => Math.Max(0, Capacity - c.Count);

        public V2StorageContainer Towed
        {
            get
            {
                Sync();
                foreach (var c in _items)
                {
                    if (c.Mode == V2ContainerMode.Towed)
                    {
                        return c;
                    }
                }

                return null;
            }
        }

        public void SetMode(V2StorageContainer c, V2ContainerMode mode)
        {
            if (c == null)
            {
                return;
            }

            if (mode == V2ContainerMode.Towed)
            {
                // only one container on the tow line at a time: the previous one is anchored where it is
                foreach (var other in _items)
                {
                    if (other != c && other.Mode == V2ContainerMode.Towed)
                    {
                        other.Mode = V2ContainerMode.Anchored;
                    }
                }
            }

            c.Mode = mode;
        }

        public void SetPosition(V2StorageContainer c, float x, float y, float z)
        {
            if (c != null && !float.IsNaN(x) && !float.IsNaN(y) && !float.IsNaN(z))
            {
                c.X = x;
                c.Y = y;
                c.Z = z;
            }
        }

        /// <summary>Stores a piece the owner holds (state Carried) in the container. False (nothing changes) when full or not held.</summary>
        public bool TryStore(V2StorageContainer c, int piece, int owner)
        {
            if (c == null || c.Count >= Capacity || !_game.Ledger.TryStoreInContainer(piece, owner, c.ContainerId))
            {
                return false;
            }

            c.Hold.Add(piece);
            return true;
        }

        /// <summary>Moves up to <paramref name="max"/> pieces to a new owner (state Carried). Returns how many moved.</summary>
        public int TakeFrom(V2StorageContainer c, int newOwner, int max, List<int> into)
        {
            int moved = 0;
            var l = _game.Ledger;
            for (int i = c.Hold.Count - 1; i >= 0 && moved < max; i--)
            {
                int p = c.Hold[i];
                c.Hold.RemoveAt(i);
                if (l.TryTakeFromContainer(p, c.ContainerId, newOwner))
                {
                    into.Add(p);
                    moved++;
                }
            }

            return moved;
        }

        /// <summary>Nearest anchored container with room within <paramref name="maxDistance"/> of a point (null when none).</summary>
        public V2StorageContainer NearestAnchoredWithRoom(float x, float y, float z, float maxDistance)
        {
            Sync();
            V2StorageContainer best = null;
            float bestD = maxDistance * maxDistance;
            foreach (var c in _items)
            {
                if (c.Mode != V2ContainerMode.Anchored || Free(c) <= 0)
                {
                    continue;
                }

                float dx = c.X - x, dy = c.Y - y, dz = c.Z - z;
                float d = dx * dx + dy * dy + dz * dz;
                if (d <= bestD)
                {
                    bestD = d;
                    best = c;
                }
            }

            return best;
        }

        /// <summary>Rebuilds every hold from the ledger after a load (pieces InContainer with a container id of this field).</summary>
        public void RebuildFromLedger()
        {
            Sync();
            foreach (var c in _items)
            {
                c.Hold.Clear();
            }

            _game.Ledger.ForEachHeld((p, st, owner) =>
            {
                if (st == V2PieceState.InContainer && IsContainerId(-owner))
                {
                    Find(-owner - ContainerBase)?.Hold.Add(p);
                }
            });
        }

        /// <summary>Saved placements: (index, mode, x, y, z).</summary>
        public List<float[]> ExportPlacements()
        {
            Sync();
            var list = new List<float[]>();
            foreach (var c in _items)
            {
                list.Add(new[] { c.Index, (float)c.Mode, c.X, c.Y, c.Z });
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
                if (p == null || p.Length < 5)
                {
                    continue;
                }

                var c = Find((int)p[0]);
                int mode = (int)p[1];
                if (c != null && mode >= 0 && mode <= 2)
                {
                    // a towed container is anchored where it was saved: the player starts in the ship after a load
                    c.Mode = mode == (int)V2ContainerMode.Towed ? V2ContainerMode.Anchored : (V2ContainerMode)mode;
                    SetPosition(c, p[2], p[3], p[4]);
                }
            }
        }
    }
}
