using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    public enum V2DroneKind
    {
        Collector = 0,
        Transporter = 1,
        Dismantler = 2,
    }

    public enum V2DroneState
    {
        Idle = 0,
        ToTarget,
        Working,
        Returning,
        Delivering,
    }

    /// <summary>One drone. Drones carry no fuel and never consume the player's tank; every parameter comes from the shared per-type stats.</summary>
    public sealed class V2Drone
    {
        public readonly V2DroneKind Kind;
        public readonly int Owner;
        public V2DroneState State;
        public float X, Y, Z;
        public double Timer;
        public int Target = -1;
        public int Depot;
        public readonly List<int> Load = new List<int>();
        public int LoadLiters;

        public V2Drone(V2DroneKind kind, int owner)
        {
            Kind = kind;
            Owner = owner;
        }
    }

    /// <summary>
    /// The automation layer: collectors gather pieces, transporters relay them from field depots to the furnace and dismantlers cut oversized pieces.
    /// Reservation through the ledger guarantees one owner per piece; the ledger's absorbing states guarantee exactly-once rewards.
    /// Purchased instance counts grow the fleet; upgrades are read from the shared stat block, so they apply to every drone of the type at once.
    /// </summary>
    public sealed class V2DroneFleet
    {
        public const int CollectorOwnerBase = 10_000;
        public const int TransporterOwnerBase = 20_000;
        public const int DismantlerOwnerBase = 30_000;
        private const int MaxDepots = 5;
        private const double PickupSeconds = 0.4;
        private const double CutOverheadSeconds = 0.5;

        private readonly V2Game _game;
        private readonly V2FieldLayout _field;
        private readonly List<V2Drone> _collectors = new List<V2Drone>();
        private readonly List<V2Drone> _transporters = new List<V2Drone>();
        private readonly List<V2Drone> _dismantlers = new List<V2Drone>();
        private readonly List<int>[] _depot = new List<int>[MaxDepots + 1];
        private readonly List<int> _loose = new List<int>();

        public V2DroneFleet(V2Game game, V2FieldLayout field)
        {
            _game = game;
            _field = field;
            for (int i = 0; i < _depot.Length; i++)
            {
                _depot[i] = new List<int>();
            }
        }

        public int CollectorCount => _collectors.Count;
        public int TransporterCount => _transporters.Count;
        public int DismantlerCount => _dismantlers.Count;
        public int LoosePieces => _loose.Count;
        public int DepotCount => Math.Min(_transporters.Count, MaxDepots);
        public long PiecesDelivered { get; private set; }
        public long PiecesCut { get; private set; }
        public IReadOnlyList<V2Drone> Collectors => _collectors;
        public IReadOnlyList<V2Drone> Transporters => _transporters;
        public IReadOnlyList<V2Drone> Dismantlers => _dismantlers;

        public static int PieceVolumeLimit(V2Game g) => (int)g.Stats[V2Stat.CollectorCapacityL];

        private void SyncFleetSize()
        {
            Grow(_collectors, (int)_game.Stats[V2Stat.CollectorCount], V2DroneKind.Collector, CollectorOwnerBase);
            Grow(_transporters, (int)_game.Stats[V2Stat.TransporterCount], V2DroneKind.Transporter, TransporterOwnerBase);
            Grow(_dismantlers, (int)_game.Stats[V2Stat.DismantlerCount], V2DroneKind.Dismantler, DismantlerOwnerBase);
        }

        private static void Grow(List<V2Drone> list, int target, V2DroneKind kind, int ownerBase)
        {
            while (list.Count < target)
            {
                list.Add(new V2Drone(kind, ownerBase + list.Count + 1));
            }
        }

        private float DepotX(int depot)
        {
            int d = DepotCount;
            return depot <= 0 || d == 0 ? 0f : _field.Config.LengthM * depot / (d + 1);
        }

        private float PosX(int piece) => _field.X[_game.Ledger.RootOf(piece)];
        private float PosY(int piece) => _field.Y[_game.Ledger.RootOf(piece)];
        private float PosZ(int piece) => _field.Z[_game.Ledger.RootOf(piece)];

        /// <summary>Advances every drone by <paramref name="dt"/> seconds (call with the same dt as the game clock).</summary>
        public void Tick(double dt)
        {
            if (!(dt > 0))
            {
                return;
            }

            SyncFleetSize();
            foreach (var d in _dismantlers)
            {
                TickDismantler(d, dt);
            }

            foreach (var d in _collectors)
            {
                TickCollector(d, dt);
            }

            foreach (var d in _transporters)
            {
                TickTransporter(d, dt);
            }
        }

        // ---------------- selection ----------------

        private bool Accept(int piece, int maxLiters, bool oversized)
        {
            var l = _game.Ledger;
            if (l.StateOf(piece) != V2PieceState.InWorld)
            {
                return false;
            }

            int v = l.VolumeLitersOf(piece);
            return oversized ? v > maxLiters : v <= maxLiters;
        }

        private int FindTarget(float px, float py, float pz, float radiusFromShip, int maxLiters, bool oversized)
        {
            int best = -1;
            float bestD = float.MaxValue;
            // loose parts first (cut pieces have no spatial index of their own)
            for (int i = _loose.Count - 1; i >= 0; i--)
            {
                int p = _loose[i];
                if (_game.Ledger.StateOf(p) != V2PieceState.InWorld)
                {
                    _loose.RemoveAt(i);
                    continue;
                }

                if (!Accept(p, maxLiters, oversized))
                {
                    continue;
                }

                float dx = PosX(p) - px, dy = PosY(p) - py, dz = PosZ(p) - pz;
                float d = dx * dx + dy * dy + dz * dz;
                if (d < bestD && Dist0(PosX(p), PosY(p), PosZ(p)) <= radiusFromShip)
                {
                    bestD = d;
                    best = p;
                }
            }

            float step = 20f;
            while (step <= radiusFromShip * 2f + 40f)
            {
                int n = _field.Nearest(px, py, pz, step, id => id < _game.Ledger.OriginalCount && Accept(id, maxLiters, oversized)
                    && Dist0(_field.X[id], _field.Y[id], _field.Z[id]) <= radiusFromShip);
                if (n >= 0)
                {
                    float dx = _field.X[n] - px, dy = _field.Y[n] - py, dz = _field.Z[n] - pz;
                    float d = dx * dx + dy * dy + dz * dz;
                    if (d < bestD)
                    {
                        best = n;
                    }

                    break;
                }

                step *= 2f;
            }

            return best;
        }

        private static float Dist0(float x, float y, float z) => (float)Math.Sqrt(x * x + y * y + z * z);

        private static double Dist(V2Drone d, float x, float y, float z)
        {
            float dx = d.X - x, dy = d.Y - y, dz = d.Z - z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        // ---------------- collectors ----------------

        private void TickCollector(V2Drone d, double dt)
        {
            double speed = Math.Max(0.1, _game.Stats[V2Stat.CollectorSpeedMps]);
            int cap = (int)_game.Stats[V2Stat.CollectorCapacityL];
            float radius = (float)_game.Stats[V2Stat.CollectorRadiusM];
            var l = _game.Ledger;
            double left = dt;
            for (int guard = 0; guard < 64 && left > 1e-9; guard++)
            {
                switch (d.State)
                {
                    case V2DroneState.Idle:
                    {
                        if (d.LoadLiters >= cap)
                        {
                            d.State = V2DroneState.Returning;
                            break;
                        }

                        int t = FindTarget(d.X, d.Y, d.Z, radius, cap - d.LoadLiters, false);
                        if (t < 0)
                        {
                            if (d.Load.Count > 0)
                            {
                                d.State = V2DroneState.Returning;
                                break;
                            }

                            return; // nothing to do right now
                        }

                        if (!l.TryReserve(t, d.Owner))
                        {
                            return;
                        }

                        d.Target = t;
                        d.State = V2DroneState.ToTarget;
                        break;
                    }

                    case V2DroneState.ToTarget:
                    {
                        float tx = PosX(d.Target), ty = PosY(d.Target), tz = PosZ(d.Target);
                        double dist = Dist(d, tx, ty, tz);
                        double need = dist / speed;
                        if (need > left)
                        {
                            Move(d, tx, ty, tz, left * speed / Math.Max(dist, 1e-6));
                            return;
                        }

                        left -= need;
                        d.X = tx;
                        d.Y = ty;
                        d.Z = tz;
                        d.Timer = PickupSeconds;
                        d.State = V2DroneState.Working;
                        break;
                    }

                    case V2DroneState.Working:
                    {
                        if (d.Timer > left)
                        {
                            d.Timer -= left;
                            return;
                        }

                        left -= d.Timer;
                        if (l.TryPickUp(d.Target, d.Owner))
                        {
                            d.Load.Add(d.Target);
                            d.LoadLiters += l.VolumeLitersOf(d.Target);
                        }

                        d.Target = -1;
                        d.State = V2DroneState.Idle;
                        break;
                    }

                    case V2DroneState.Returning:
                    {
                        int depot = NearestDepot(d.X);
                        d.Depot = depot;
                        float tx = DepotX(depot);
                        double dist = Dist(d, tx, 0f, 0f);
                        double need = dist / speed;
                        if (need > left)
                        {
                            Move(d, tx, 0f, 0f, left * speed / Math.Max(dist, 1e-6));
                            return;
                        }

                        left -= need;
                        d.X = tx;
                        d.Y = 0f;
                        d.Z = 0f;
                        d.State = V2DroneState.Delivering;
                        break;
                    }

                    case V2DroneState.Delivering:
                    {
                        // Drop everything: into the depot container (depot > 0) or straight into the furnace (depot 0).
                        for (int i = d.Load.Count - 1; i >= 0; i--)
                        {
                            int p = d.Load[i];
                            bool ok = d.Depot > 0 ? l.TryStoreInContainer(p, d.Owner, d.Depot) : _game.Furnace.TryEnqueue(p, d.Owner);
                            if (ok)
                            {
                                if (d.Depot > 0)
                                {
                                    _depot[d.Depot].Add(p);
                                }
                                else
                                {
                                    PiecesDelivered++;
                                }

                                d.LoadLiters -= l.VolumeLitersOf(p);
                                d.Load.RemoveAt(i);
                            }
                        }

                        if (d.Load.Count == 0)
                        {
                            d.LoadLiters = 0;
                            d.State = V2DroneState.Idle;
                            break;
                        }

                        return; // furnace queue full: wait and retry next tick
                    }
                }
            }
        }

        private int NearestDepot(float x)
        {
            int n = DepotCount;
            int best = 0;
            float bestD = Math.Abs(x);
            for (int i = 1; i <= n; i++)
            {
                float dd = Math.Abs(x - DepotX(i));
                if (dd < bestD)
                {
                    bestD = dd;
                    best = i;
                }
            }

            return best;
        }

        private static void Move(V2Drone d, float tx, float ty, float tz, double fraction)
        {
            d.X += (float)((tx - d.X) * fraction);
            d.Y += (float)((ty - d.Y) * fraction);
            d.Z += (float)((tz - d.Z) * fraction);
        }

        // ---------------- transporters ----------------

        private void TickTransporter(V2Drone d, double dt)
        {
            double speed = Math.Max(0.1, _game.Stats[V2Stat.TransporterSpeedMps]);
            int cap = (int)_game.Stats[V2Stat.TransporterCapacityL];
            var l = _game.Ledger;
            double left = dt;
            for (int guard = 0; guard < 64 && left > 1e-9; guard++)
            {
                switch (d.State)
                {
                    case V2DroneState.Idle:
                    {
                        int bestDepot = 0;
                        long bestLiters = 0;
                        for (int i = 1; i <= DepotCount; i++)
                        {
                            long liters = 0;
                            foreach (int p in _depot[i])
                            {
                                liters += l.VolumeLitersOf(p);
                            }

                            if (liters > bestLiters)
                            {
                                bestLiters = liters;
                                bestDepot = i;
                            }
                        }

                        if (bestDepot == 0)
                        {
                            return;
                        }

                        d.Depot = bestDepot;
                        d.State = V2DroneState.ToTarget;
                        break;
                    }

                    case V2DroneState.ToTarget:
                    {
                        float tx = DepotX(d.Depot);
                        double dist = Dist(d, tx, 0f, 0f);
                        double need = dist / speed;
                        if (need > left)
                        {
                            Move(d, tx, 0f, 0f, left * speed / Math.Max(dist, 1e-6));
                            return;
                        }

                        left -= need;
                        d.X = tx;
                        d.Y = 0f;
                        d.Z = 0f;
                        d.Timer = PickupSeconds;
                        d.State = V2DroneState.Working;
                        break;
                    }

                    case V2DroneState.Working:
                    {
                        if (d.Timer > left)
                        {
                            d.Timer -= left;
                            return;
                        }

                        left -= d.Timer;
                        var list = _depot[d.Depot];
                        for (int i = 0; i < list.Count;)
                        {
                            int p = list[i];
                            int v = l.VolumeLitersOf(p);
                            if (d.Load.Count > 0 && d.LoadLiters + v > cap)
                            {
                                i++;
                                continue;
                            }

                            if (l.TryTakeFromContainer(p, d.Depot, d.Owner))
                            {
                                d.Load.Add(p);
                                d.LoadLiters += v;
                                list.RemoveAt(i);
                            }
                            else
                            {
                                list.RemoveAt(i); // stale entry
                            }
                        }

                        d.State = d.Load.Count > 0 ? V2DroneState.Returning : V2DroneState.Idle;
                        break;
                    }

                    case V2DroneState.Returning:
                    {
                        double dist = Dist(d, 0f, 0f, 0f);
                        double need = dist / speed;
                        if (need > left)
                        {
                            Move(d, 0f, 0f, 0f, left * speed / Math.Max(dist, 1e-6));
                            return;
                        }

                        left -= need;
                        d.X = 0f;
                        d.Y = 0f;
                        d.Z = 0f;
                        d.State = V2DroneState.Delivering;
                        break;
                    }

                    case V2DroneState.Delivering:
                    {
                        for (int i = d.Load.Count - 1; i >= 0; i--)
                        {
                            int p = d.Load[i];
                            if (_game.Furnace.TryEnqueue(p, d.Owner))
                            {
                                d.LoadLiters -= l.VolumeLitersOf(p);
                                d.Load.RemoveAt(i);
                                PiecesDelivered++;
                            }
                        }

                        if (d.Load.Count == 0)
                        {
                            d.LoadLiters = 0;
                            d.State = V2DroneState.Idle;
                            break;
                        }

                        return;
                    }
                }
            }
        }

        // ---------------- dismantlers ----------------

        private void TickDismantler(V2Drone d, double dt)
        {
            double speed = 9.0;
            double rate = Math.Max(1.0, _game.Stats[V2Stat.DismantlerRateLps]);
            float radius = (float)_game.Stats[V2Stat.DismantlerRadiusM];
            int cap = (int)_game.Stats[V2Stat.CollectorCapacityL];
            var l = _game.Ledger;
            double left = dt;
            for (int guard = 0; guard < 32 && left > 1e-9; guard++)
            {
                switch (d.State)
                {
                    case V2DroneState.Idle:
                    {
                        int t = FindTarget(d.X, d.Y, d.Z, radius, cap, true);
                        if (t < 0 || !l.TryReserve(t, d.Owner))
                        {
                            return;
                        }

                        d.Target = t;
                        d.State = V2DroneState.ToTarget;
                        break;
                    }

                    case V2DroneState.ToTarget:
                    {
                        float tx = PosX(d.Target), ty = PosY(d.Target), tz = PosZ(d.Target);
                        double dist = Dist(d, tx, ty, tz);
                        double need = dist / speed;
                        if (need > left)
                        {
                            Move(d, tx, ty, tz, left * speed / Math.Max(dist, 1e-6));
                            return;
                        }

                        left -= need;
                        d.X = tx;
                        d.Y = ty;
                        d.Z = tz;
                        d.Timer = CutOverheadSeconds + l.VolumeLitersOf(d.Target) / rate;
                        d.State = V2DroneState.Working;
                        break;
                    }

                    case V2DroneState.Working:
                    {
                        if (d.Timer > left)
                        {
                            d.Timer -= left;
                            return;
                        }

                        left -= d.Timer;
                        int piece = d.Target;
                        int vol = l.VolumeLitersOf(piece);
                        int n = Math.Min(l.MaxParts(piece), Math.Max(2, (int)Math.Ceiling(vol / (double)Math.Max(50, cap))));
                        var w = new long[n];
                        for (int i = 0; i < n; i++)
                        {
                            w[i] = 1;
                        }

                        if (l.TryCut(piece, w, out int[] parts))
                        {
                            PiecesCut++;
                            foreach (int part in parts)
                            {
                                // parts inherit the reservation; hand them back to the world for collectors
                                if (l.TryRelease(part, d.Owner))
                                {
                                    _loose.Add(part);
                                }
                            }
                        }
                        else
                        {
                            l.TryRelease(piece, d.Owner);
                        }

                        d.Target = -1;
                        d.State = V2DroneState.Idle;
                        break;
                    }

                    default:
                        d.State = V2DroneState.Idle;
                        break;
                }
            }
        }
    }
}
