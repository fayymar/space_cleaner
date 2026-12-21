using System.Collections.Generic;
using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Navigation targets of V2 for the approved V1 compass: the ship, the furnace, placed containers and buoys, and — after 95 %
    /// cleared — the remaining debris (<see cref="V2Remaining"/>). Built from existing registries a few times a second, never a pass
    /// over all pieces per frame.
    /// </summary>
    public sealed class V2CompassSource : ICompassSource
    {
        private readonly V2Root _root;

        public V2CompassSource(V2Root root) => _root = root;

        public bool CompassActive => _root != null && _root.Game != null && _root.Player != null && !_root.CutsceneRunning;
        public float Yaw => _root.Player.Look.Yaw;
        public Vector3 Eye => _root.Player.Head.position;

        public void CollectTargets(Vector3 eye, List<NavTarget> into)
        {
            into.Clear();
            var furnace = _root.Furnace;
            var low = _root.Oxygen != null && _root.Oxygen.Fraction <= _root.Balance.OxygenCriticalFraction && !_root.PlayerInAir;
            if (!_root.PlayerInAir)
            into.Add(new NavTarget
            {
                Kind = NavTargetKind.MotherShip, Key = 1, Position = V2Space.AirlockPosition.ToFloat3(), Label = V2Text.ToShip, Remaining = -1f, Urgent = low,
            });
            if (furnace != null && _root.CarriedTotal > 0)
            {
                into.Add(new NavTarget { Kind = NavTargetKind.Station, Key = 2, Position = furnace.IntakePoint.ToFloat3(), Label = V2Text.ToFurnace, Remaining = -1f });
            }

            foreach (var c in _root.Containers.Items)
            {
                if (c.Mode == V2ContainerMode.Anchored)
                {
                    into.Add(new NavTarget { Kind = NavTargetKind.Container, Key = 100 + c.Index, Position = V2Space.ToWorld(c.X, c.Y, c.Z).ToFloat3(), Remaining = -1f });
                }
            }

            foreach (var b in _root.Buoys.Buoys)
            {
                if (b.Placed)
                {
                    into.Add(new NavTarget { Kind = NavTargetKind.Beacon, Key = 200 + b.Index, Position = V2Space.ToWorld(b.X, b.Y, b.Z).ToFloat3(), Remaining = -1f });
                }
            }

            var rem = _root.Remaining;
            if (rem != null && rem.Active)
            {
                for (int i = 0; i < rem.Groups.Count; i++)
                {
                    var g = rem.Groups[i];
                    into.Add(new NavTarget
                    {
                        Kind = g.Count == 1 ? NavTargetKind.Selected : NavTargetKind.Cluster,
                        Key = 1000 + g.Key,
                        Position = g.Position.ToFloat3(),
                        Label = g.Count == 1 ? null : V2Text.N(g.Count),
                        Remaining = -1f,
                    });
                }
            }
        }
    }

    /// <summary>
    /// The last objects (prompt 16): after 95 % processed, the remaining FREE debris is grouped by spatial chunk every two seconds;
    /// the nearest groups and the few nearest single objects become markers (never thousands). Pieces held by the player, a tool,
    /// a drone, a container or a buoy are counted separately, so the player sees where everything left is — and a marker never
    /// points at a position an object has left (it is rebuilt from the live ledger).
    /// </summary>
    public sealed class V2Remaining
    {
        public const double StartShare = 0.95;
        public const int MaxGroups = 6;
        public const int MaxSingles = 3;

        public struct Group
        {
            public int Key;
            public Vector3 Position;
            public int Count;
        }

        private readonly V2Root _root;
        private float _timer;
        private readonly Dictionary<int, (Vector3 sum, int n)> _chunks = new Dictionary<int, (Vector3, int)>();
        private readonly List<Group> _all = new List<Group>();

        public V2Remaining(V2Root root) => _root = root;

        public bool Active { get; private set; }
        public readonly List<Group> Groups = new List<Group>();

        /// <summary>Remaining originals by where they are: field, player (backpack + tools), drones, containers, buoys.</summary>
        public int InField, WithPlayer, InDrones, InContainers, InBuoys;

        public int Total => _root.Game != null ? _root.Game.Ledger.RemainingOriginals : 0;

        public void Tick(float dt)
        {
            var g = _root.Game;
            if (g == null)
            {
                return;
            }

            Active = g.Ledger.BurnedOriginals >= g.Ledger.OriginalCount * StartShare && g.Ledger.RemainingOriginals > 0;
            if (!Active)
            {
                Groups.Clear();
                return;
            }

            _timer -= dt;
            if (_timer > 0f)
            {
                return;
            }

            _timer = 2f;
            Rebuild();
        }

        private void Rebuild()
        {
            var g = _root.Game;
            var f = _root.Field;
            var l = g.Ledger;
            _chunks.Clear();
            InField = 0;
            for (int c = 0; c < f.ChunkCount; c++)
            {
                if (f.AliveIn(c) == 0)
                {
                    continue; // live index: chunks without free objects are skipped without looking at them
                }

                for (int k = f.ChunkStart(c); k < f.ChunkStart(c) + f.ChunkSize(c); k++)
                {
                    int id = f.ChunkItem(k);
                    var st = l.StateOf(id);
                    if (st != V2PieceState.InWorld && st != V2PieceState.Reserved)
                    {
                        continue;
                    }

                    InField++;
                    var p = V2Space.ToWorld(f.X[id], f.Y[id], f.Z[id]);
                    _chunks.TryGetValue(c, out var acc);
                    _chunks[c] = (acc.sum + p, acc.n + 1);
                }
            }

            int player = 0, drones = 0, containers = 0, buoys = 0;
            l.ForEachHeld((piece, st, owner) =>
            {
                if (owner > 0 && owner < Ledger.AutomationOwnerBase || owner == -V2Root.GravityContainerId || owner == -V2Root.GrabberContainerId)
                {
                    player++;
                }
                else if (owner >= V2DroneFleet.CollectorOwnerBase && owner < V2BuoyField.OwnerBase)
                {
                    drones++;
                }
                else if (-owner > V2ContainerField.ContainerBase)
                {
                    containers++;
                }
                else if (-owner > V2BuoyField.ContainerBase)
                {
                    buoys++;
                }
            });
            WithPlayer = player;
            InDrones = drones;
            InContainers = containers;
            InBuoys = buoys;

            var eye = _root.Player != null ? _root.Player.Head.position : Vector3.zero;
            _all.Clear();
            foreach (var kv in _chunks)
            {
                _all.Add(new Group { Key = kv.Key, Position = kv.Value.sum / kv.Value.n, Count = kv.Value.n });
            }

            _all.Sort((a, b) => (a.Position - eye).sqrMagnitude.CompareTo((b.Position - eye).sqrMagnitude));
            Groups.Clear();
            for (int i = 0; i < _all.Count && Groups.Count < MaxGroups; i++)
            {
                Groups.Add(_all[i]);
            }

            // the nearest single objects get their own markers when few are left
            if (InField <= 200)
            {
                int singles = 0;
                for (int c = 0; c < f.ChunkCount && singles < MaxSingles; c++)
                {
                    // cheap: only the chunks of the nearest groups
                    bool near = false;
                    foreach (var gr in Groups)
                    {
                        if (gr.Key == c)
                        {
                            near = true;
                            break;
                        }
                    }

                    if (!near)
                    {
                        continue;
                    }

                    for (int k = f.ChunkStart(c); k < f.ChunkStart(c) + f.ChunkSize(c) && singles < MaxSingles; k++)
                    {
                        int id = f.ChunkItem(k);
                        if (l.StateOf(id) == V2PieceState.InWorld)
                        {
                            Groups.Add(new Group { Key = 1_000_000 + id, Position = V2Space.ToWorld(f.X[id], f.Y[id], f.Z[id]), Count = 1 });
                            singles++;
                        }
                    }
                }
            }
        }

        private static class Ledger
        {
            public const int AutomationOwnerBase = V2Ledger.AutomationOwnerBase;
        }
    }
}
