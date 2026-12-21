using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    public enum V2DroneKind
    {
        Collector = 0,
        Transporter = 1,
        /// <summary>V2.2: replaces the dismantler. Takes large objects WHOLE to the furnace; never cuts, never creates pieces.</summary>
        Heavy = 2,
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
        /// <summary>Collectors: index of the container it unloads into (0 = the furnace).</summary>
        public int DropContainer;
        /// <summary>Transporters: source being emptied (+k = storage container k, -k = buoy k, 0 = none).</summary>
        public int Source;
        /// <summary>Seconds before an idle drone searches again after finding nothing (keeps empty-field searches cheap).</summary>
        public double SearchCooldown;
        public readonly List<int> Load = new List<int>();

        /// <summary>Telemetry: seconds spent idle (nothing to do) and busy (flying, working, delivering).</summary>
        public double IdleSeconds, BusySeconds;

        public V2Drone(V2DroneKind kind, int owner)
        {
            Kind = kind;
            Owner = owner;
        }

        public int LoadCount => Load.Count;
    }

    /// <summary>
    /// The automation layer (V2.2). Routes:
    /// collector → furnace, or collector → storage container → transporter → furnace; buoy → transporter → furnace;
    /// heavy collector → furnace. Drones choose the shorter available route on their own; containers and transporters are never
    /// required. Reservation through the ledger guarantees one owner per piece; the ledger's absorbing states guarantee
    /// exactly-once rewards; transporters deliver only to the furnace, so cargo never cycles between containers. Upgrades are read
    /// from the shared stat block, so they apply to every drone of the type at once. Drones fly around the ship's hull.
    /// </summary>
    public sealed class V2DroneFleet
    {
        public const int CollectorOwnerBase = 10_000;
        public const int TransporterOwnerBase = 20_000;
        public const int HeavyOwnerBase = 30_000;
        private const double PickupSeconds = 0.4;
        private const double EmptySearchBackoffSec = 0.75;
        /// <summary>A collector unloads into a container only when it saves at least this share of the way to the furnace.</summary>
        private const float ContainerAdvantage = 0.7f;
        /// <summary>Transporters only leave for a source holding at least this many pieces (or a full one).</summary>
        private const int MinHaul = 8;

        private readonly V2Game _game;
        private readonly V2FieldLayout _field;
        private readonly V2BuoyField _buoys;
        private readonly V2ContainerField _containers;
        private readonly List<V2Drone> _collectors = new List<V2Drone>();
        private readonly List<V2Drone> _transporters = new List<V2Drone>();
        private readonly List<V2Drone> _heavies = new List<V2Drone>();
        private readonly List<int> _rejected = new List<int>();
        private readonly float _fx, _fy, _fz;

        // search scratch (a cached delegate instead of a capturing lambda: no allocation per search)
        private readonly Func<int, bool> _accept;
        private V2SizeClass _qMin, _qMax;
        private float _qRadius2;

        public V2DroneFleet(V2Game game, V2FieldLayout field, V2BuoyField buoys = null, V2ContainerField containers = null)
        {
            _game = game;
            _field = field;
            _buoys = buoys;
            _containers = containers;
            _accept = Accept;
            _fx = field.Config.FurnaceX;
            _fy = field.Config.FurnaceY;
            _fz = field.Config.FurnaceZ;
        }

        /// <summary>Profiling counters: searches run and searches that found nothing.</summary>
        public long Searches { get; private set; }
        public long EmptySearches { get; private set; }
        public long PiecesFromBuoys { get; private set; }
        public long PiecesFromContainers { get; private set; }
        public long PiecesIntoContainers { get; private set; }
        public long PiecesDelivered { get; private set; }
        /// <summary>Pieces taken out of the field by each drone kind (index = (int)V2DroneKind).</summary>
        public readonly long[] Captured = new long[3];

        public int CollectorCount => _collectors.Count;
        public int TransporterCount => _transporters.Count;
        public int HeavyCount => _heavies.Count;
        public IReadOnlyList<V2Drone> Collectors => _collectors;
        public IReadOnlyList<V2Drone> Transporters => _transporters;
        public IReadOnlyList<V2Drone> Heavies => _heavies;

        public IEnumerable<V2Drone> All
        {
            get
            {
                foreach (var d in _collectors)
                {
                    yield return d;
                }

                foreach (var d in _transporters)
                {
                    yield return d;
                }

                foreach (var d in _heavies)
                {
                    yield return d;
                }
            }
        }

        public void SyncFleetSize()
        {
            Grow(_collectors, (int)_game.Stats[V2Stat.CollectorCount], V2DroneKind.Collector, CollectorOwnerBase);
            Grow(_transporters, (int)_game.Stats[V2Stat.TransporterCount], V2DroneKind.Transporter, TransporterOwnerBase);
            Grow(_heavies, (int)_game.Stats[V2Stat.HeavyCount], V2DroneKind.Heavy, HeavyOwnerBase);
        }

        private void Grow(List<V2Drone> list, int target, V2DroneKind kind, int ownerBase)
        {
            while (list.Count < target)
            {
                // a new drone leaves from the furnace bay
                list.Add(new V2Drone(kind, ownerBase + list.Count + 1) { X = _fx, Y = _fy, Z = _fz });
            }
        }

        public V2Drone FindByOwner(int owner)
        {
            SyncFleetSize();
            foreach (var d in All)
            {
                if (d.Owner == owner)
                {
                    return d;
                }
            }

            return null;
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
            foreach (var d in _heavies)
            {
                TickGatherer(d, dt, (float)_game.Stats[V2Stat.HeavySpeedMps], (float)_game.Stats[V2Stat.HeavyRadiusM],
                    Math.Max(1, (int)_game.Stats[V2Stat.HeavyCapacity]), V2SizeClass.Large, _game.Stats.Size(V2Stat.HeavyMaxSize),
                    _game.Stats[V2Stat.HeavyCycleSec], false);
            }

            foreach (var d in _collectors)
            {
                TickGatherer(d, dt, (float)_game.Stats[V2Stat.CollectorSpeedMps], (float)_game.Stats[V2Stat.CollectorRadiusM],
                    Math.Max(1, (int)_game.Stats[V2Stat.CollectorCapacity]), V2SizeClass.Small, _game.Stats.Size(V2Stat.CollectorMaxSize),
                    PickupSeconds, true);
            }

            foreach (var d in _transporters)
            {
                TickTransporter(d, dt);
            }
        }

        // ---------------- selection ----------------

        private bool Accept(int id)
        {
            var l = _game.Ledger;
            if (id >= l.OriginalCount || l.StateOf(id) != V2PieceState.InWorld)
            {
                return false;
            }

            var s = l.SizeOf(id);
            if (s < _qMin || s > _qMax)
            {
                return false;
            }

            float x = _field.X[id], y = _field.Y[id], z = _field.Z[id];
            return x * x + y * y + z * z <= _qRadius2;
        }

        /// <summary>Nearest free original of the given size range within the work radius (measured from the ship).</summary>
        private int FindTarget(float px, float py, float pz, float radiusFromShip, V2SizeClass min, V2SizeClass max)
        {
            Searches++;
            _qMin = min;
            _qMax = max;
            _qRadius2 = radiusFromShip * radiusFromShip;
            float step = 16f;
            float limit = radiusFromShip * 2f + 40f;
            while (step <= limit)
            {
                int n = _field.Nearest(px, py, pz, step, _accept, min, max);
                if (n >= 0)
                {
                    return n;
                }

                step *= 2f;
            }

            EmptySearches++;
            return -1;
        }

        // ---------------- movement (straight lines, around the hull) ----------------

        /// <summary>
        /// Flies towards (tx, ty, tz) for at most <paramref name="left"/> seconds. Returns true on arrival (the time used is taken
        /// from <paramref name="left"/>). A straight line through the ship's hull is replaced by a detour around it.
        /// </summary>
        private bool Fly(V2Drone d, float tx, float ty, float tz, double speed, ref double left)
        {
            for (int guard = 0; guard < 4; guard++)
            {
                Steer(d.X, d.Y, d.Z, tx, ty, tz, out float sx, out float sy, out float sz, out bool direct);
                float dx = sx - d.X, dy = sy - d.Y, dz = sz - d.Z;
                double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                double need = dist / speed;
                if (need > left)
                {
                    double k = left * speed / Math.Max(dist, 1e-6);
                    d.X += (float)(dx * k);
                    d.Y += (float)(dy * k);
                    d.Z += (float)(dz * k);
                    left = 0;
                    return false;
                }

                left -= need;
                d.X = sx;
                d.Y = sy;
                d.Z = sz;
                if (direct)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Where to fly now: the target itself, or a waypoint beside the hull when the straight line would cross it. The waypoint is
        /// refined until the line to IT is clear as well (each refinement halves the turn), so a drone never cuts through the hull.
        /// </summary>
        private void Steer(float px, float py, float pz, float tx, float ty, float tz, out float sx, out float sy, out float sz, out bool direct)
        {
            SteerOnce(px, py, pz, tx, ty, tz, out sx, out sy, out sz, out direct);
            for (int depth = 0; depth < 8 && !direct; depth++)
            {
                SteerOnce(px, py, pz, sx, sy, sz, out float wx, out float wy, out float wz, out bool clear);
                if (clear)
                {
                    return; // the line to the waypoint is clear: fly there
                }

                sx = wx;
                sy = wy;
                sz = wz;
            }
        }

        private void SteerOnce(float px, float py, float pz, float tx, float ty, float tz, out float sx, out float sy, out float sz, out bool direct)
        {
            float r = _field.Config.HullRadiusM;
            float ux = tx - px, uy = ty - py, uz = tz - pz;
            float len2 = ux * ux + uy * uy + uz * uz;
            float t = len2 > 1e-6f ? -(px * ux + py * uy + pz * uz) / len2 : 0f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            float cx = px + ux * t, cy = py + uy * t, cz = pz + uz * t;
            float c2 = cx * cx + cy * cy + cz * cz;
            if (c2 >= r * r || t <= 0f || t >= 1f)
            {
                sx = tx;
                sy = ty;
                sz = tz;
                direct = true;
                return;
            }

            // push the closest point of the segment out of the hull sphere (straight up when the line passes the centre)
            float c = (float)Math.Sqrt(c2);
            float k = (r + 4f) / Math.Max(c, 1e-3f);
            if (c < 1e-3f)
            {
                cx = 0f;
                cy = 0f;
                cz = 1f;
                k = r + 4f;
            }

            sx = cx * k;
            sy = cy * k;
            sz = cz * k;
            direct = false;
        }

        // ---------------- collectors and heavy collectors ----------------

        private void TickGatherer(V2Drone d, double dt, float speed, float radius, int cap, V2SizeClass minSize, V2SizeClass maxSize,
            double workSeconds, bool mayUseContainers)
        {
            speed = Math.Max(0.1f, speed);
            var l = _game.Ledger;
            double left = dt;
            for (int guard = 0; guard < 64 && (left > 1e-9 || d.State == V2DroneState.Delivering); guard++)
            {
                switch (d.State)
                {
                    case V2DroneState.Idle:
                    {
                        if (d.Load.Count >= cap)
                        {
                            BeginReturn(d, mayUseContainers);
                            break;
                        }

                        if (d.SearchCooldown > 0)
                        {
                            double wait = Math.Min(d.SearchCooldown, left);
                            d.SearchCooldown -= wait;
                            d.IdleSeconds += wait;
                            left -= wait;
                            if (d.SearchCooldown > 0)
                            {
                                return;
                            }

                            break;
                        }

                        int t = FindTarget(d.X, d.Y, d.Z, radius, minSize, maxSize);
                        if (t < 0 || !l.TryReserve(t, d.Owner))
                        {
                            if (d.Load.Count > 0)
                            {
                                BeginReturn(d, mayUseContainers);
                                break;
                            }

                            d.SearchCooldown = EmptySearchBackoffSec;
                            break;
                        }

                        d.Target = t;
                        d.State = V2DroneState.ToTarget;
                        break;
                    }

                    case V2DroneState.ToTarget:
                    {
                        if (l.StateOf(d.Target) != V2PieceState.Reserved || l.OwnerOf(d.Target) != d.Owner)
                        {
                            d.Target = -1; // stale (cannot happen through the public API): search again
                            d.State = V2DroneState.Idle;
                            break;
                        }

                        double before = left;
                        bool arrived = Fly(d, PosX(d.Target), PosY(d.Target), PosZ(d.Target), speed, ref left);
                        d.BusySeconds += before - left;
                        if (!arrived)
                        {
                            return;
                        }

                        d.Timer = workSeconds;
                        d.State = V2DroneState.Working;
                        break;
                    }

                    case V2DroneState.Working:
                    {
                        if (d.Timer > left)
                        {
                            d.Timer -= left;
                            d.BusySeconds += left;
                            return;
                        }

                        left -= d.Timer;
                        d.BusySeconds += d.Timer;
                        if (l.TryPickUp(d.Target, d.Owner))
                        {
                            d.Load.Add(d.Target);
                            Captured[(int)d.Kind]++;
                        }

                        d.Target = -1;
                        d.State = V2DroneState.Idle;
                        break;
                    }

                    case V2DroneState.Returning:
                    {
                        float tx = _fx, ty = _fy, tz = _fz;
                        var c = d.DropContainer > 0 ? _containers?.Find(d.DropContainer) : null;
                        if (d.DropContainer > 0 && (c == null || c.Mode != V2ContainerMode.Anchored || _containers.Free(c) <= 0))
                        {
                            BeginReturn(d, mayUseContainers); // the container moved or filled up meanwhile: choose again
                            c = d.DropContainer > 0 ? _containers?.Find(d.DropContainer) : null;
                        }

                        if (c != null)
                        {
                            tx = c.X;
                            ty = c.Y;
                            tz = c.Z;
                        }

                        double before = left;
                        bool arrived = Fly(d, tx, ty, tz, speed, ref left);
                        d.BusySeconds += before - left;
                        if (!arrived)
                        {
                            return;
                        }

                        d.State = V2DroneState.Delivering;
                        break;
                    }

                    case V2DroneState.Delivering:
                    {
                        if (d.DropContainer > 0)
                        {
                            var c = _containers?.Find(d.DropContainer);
                            for (int i = d.Load.Count - 1; i >= 0; i--)
                            {
                                if (c != null && _containers.TryStore(c, d.Load[i], d.Owner))
                                {
                                    PiecesIntoContainers++;
                                    d.Load.RemoveAt(i);
                                }
                            }

                            d.DropContainer = 0;
                            if (d.Load.Count > 0)
                            {
                                d.State = V2DroneState.Returning; // the rest goes on to the furnace
                                break;
                            }
                        }
                        else
                        {
                            DeliverHold(d);
                        }

                        d.State = V2DroneState.Idle;
                        break;
                    }
                }
            }
        }

        /// <summary>Chooses where a gatherer unloads: an anchored container with room that clearly shortens the way, else the furnace.</summary>
        private void BeginReturn(V2Drone d, bool mayUseContainers)
        {
            d.State = V2DroneState.Returning;
            d.DropContainer = 0;
            if (!mayUseContainers || _containers == null)
            {
                return;
            }

            float fdx = d.X - _fx, fdy = d.Y - _fy, fdz = d.Z - _fz;
            float toFurnace = (float)Math.Sqrt(fdx * fdx + fdy * fdy + fdz * fdz);
            var c = _containers.NearestAnchoredWithRoom(d.X, d.Y, d.Z, toFurnace * ContainerAdvantage);
            if (c != null)
            {
                d.DropContainer = c.Index;
            }
        }

        /// <summary>Instant furnace delivery of a drone's whole hold; anything the furnace refused goes back to the field (never lost).</summary>
        private void DeliverHold(V2Drone d)
        {
            _rejected.Clear();
            PiecesDelivered += _game.DeliverAll(d.Load, d.Owner, _rejected);
            foreach (int p in _rejected)
            {
                _game.Ledger.TryDrop(p, d.Owner);
            }

            d.Load.Clear();
        }

        // ---------------- transporters ----------------

        private bool SourceTaken(int source, V2Drone self)
        {
            foreach (var t in _transporters)
            {
                if (!ReferenceEquals(t, self) && t.Source == source && t.State != V2DroneState.Returning && t.State != V2DroneState.Delivering)
                {
                    return true;
                }
            }

            return false;
        }

        private bool SourcePosition(int source, out float x, out float y, out float z, out int count)
        {
            x = y = z = 0f;
            count = 0;
            if (source > 0)
            {
                var c = _containers?.Find(source);
                if (c == null || c.Mode != V2ContainerMode.Anchored)
                {
                    return false;
                }

                x = c.X;
                y = c.Y;
                z = c.Z;
                count = c.Count;
                return true;
            }

            if (source < 0)
            {
                var b = _buoys?.Find(-source);
                if (b == null || !b.Placed)
                {
                    return false;
                }

                x = b.X;
                y = b.Y;
                z = b.Z;
                count = b.Count;
                return true;
            }

            return false;
        }

        /// <summary>
        /// The fullest source (anchored container or placed buoy) in the service radius that no other transporter serves. A source
        /// is worth a trip from <see cref="MinHaul"/> pieces; when nothing has that much, any non-empty source is emptied (the last
        /// leftovers must reach the furnace too, otherwise the final objects would wait forever in a container).
        /// </summary>
        private int ChooseSource(V2Drone d, int cap)
        {
            int s = ChooseSourceMin(d, Math.Max(1, Math.Min(MinHaul, cap / 4)));
            return s != 0 ? s : ChooseSourceMin(d, 1);
        }

        private int ChooseSourceMin(V2Drone d, int min)
        {
            float radius = (float)_game.Stats[V2Stat.TransporterRadiusM];
            float r2 = radius * radius;
            int best = 0, bestCount = 0;
            if (_containers != null)
            {
                foreach (var c in _containers.Items)
                {
                    if (c.Mode == V2ContainerMode.Anchored && c.Count > bestCount && (c.Count >= min || _containers.Free(c) == 0)
                        && c.X * c.X + c.Y * c.Y + c.Z * c.Z <= r2 && !SourceTaken(c.Index, d))
                    {
                        best = c.Index;
                        bestCount = c.Count;
                    }
                }
            }

            if (_buoys != null)
            {
                foreach (var b in _buoys.Buoys)
                {
                    if (b.Placed && b.Count > bestCount && (b.Count >= min || b.Count >= _buoys.Capacity)
                        && b.X * b.X + b.Y * b.Y + b.Z * b.Z <= r2 && !SourceTaken(-b.Index, d))
                    {
                        best = -b.Index;
                        bestCount = b.Count;
                    }
                }
            }

            return best;
        }

        private void TickTransporter(V2Drone d, double dt)
        {
            double speed = Math.Max(0.1, _game.Stats[V2Stat.TransporterSpeedMps]);
            int cap = Math.Max(1, (int)_game.Stats[V2Stat.TransporterCapacity]);
            double left = dt;
            for (int guard = 0; guard < 64 && (left > 1e-9 || d.State == V2DroneState.Delivering); guard++)
            {
                switch (d.State)
                {
                    case V2DroneState.Idle:
                    {
                        if (d.Load.Count > 0)
                        {
                            d.State = V2DroneState.Returning;
                            break;
                        }

                        if (d.SearchCooldown > 0)
                        {
                            double wait = Math.Min(d.SearchCooldown, left);
                            d.SearchCooldown -= wait;
                            d.IdleSeconds += wait;
                            left -= wait;
                            if (d.SearchCooldown > 0)
                            {
                                return;
                            }

                            break;
                        }

                        int s = ChooseSource(d, cap);
                        if (s == 0)
                        {
                            d.SearchCooldown = EmptySearchBackoffSec * 2;
                            break;
                        }

                        d.Source = s;
                        d.State = V2DroneState.ToTarget;
                        break;
                    }

                    case V2DroneState.ToTarget:
                    {
                        if (!SourcePosition(d.Source, out float tx, out float ty, out float tz, out _))
                        {
                            d.Source = 0;
                            d.State = V2DroneState.Idle;
                            break;
                        }

                        double before = left;
                        bool arrived = Fly(d, tx, ty, tz, speed, ref left);
                        d.BusySeconds += before - left;
                        if (!arrived)
                        {
                            return;
                        }

                        d.Timer = PickupSeconds;
                        d.State = V2DroneState.Working;
                        break;
                    }

                    case V2DroneState.Working:
                    {
                        if (d.Timer > left)
                        {
                            d.Timer -= left;
                            d.BusySeconds += left;
                            return;
                        }

                        left -= d.Timer;
                        d.BusySeconds += d.Timer;
                        int room = cap - d.Load.Count;
                        if (d.Source > 0)
                        {
                            var c = _containers?.Find(d.Source);
                            if (c != null)
                            {
                                PiecesFromContainers += _containers.TakeFrom(c, d.Owner, room, d.Load);
                            }
                        }
                        else if (d.Source < 0)
                        {
                            var b = _buoys?.Find(-d.Source);
                            if (b != null)
                            {
                                PiecesFromBuoys += _buoys.TakeFrom(b, d.Owner, room, d.Load);
                            }
                        }

                        d.Source = 0;
                        d.State = d.Load.Count > 0 ? V2DroneState.Returning : V2DroneState.Idle;
                        break;
                    }

                    case V2DroneState.Returning:
                    {
                        double before = left;
                        bool arrived = Fly(d, _fx, _fy, _fz, speed, ref left);
                        d.BusySeconds += before - left;
                        if (!arrived)
                        {
                            return;
                        }

                        d.State = V2DroneState.Delivering;
                        break;
                    }

                    case V2DroneState.Delivering:
                    {
                        DeliverHold(d);
                        d.State = V2DroneState.Idle;
                        break;
                    }
                }
            }
        }

        // ---------------- persistence ----------------

        /// <summary>Saved drones: (owner, x, y, z) for every drone of the fleet.</summary>
        public List<float[]> ExportPositions()
        {
            var list = new List<float[]>();
            foreach (var d in All)
            {
                list.Add(new[] { d.Owner, d.X, d.Y, d.Z });
            }

            return list;
        }

        /// <summary>
        /// After a load: puts every drone back where it was and gives it the pieces the ledger says it carries (state Carried, owner =
        /// the drone). A drone with cargo heads for the furnace; reservations were not saved, so every other drone searches again.
        /// </summary>
        public void Restore(IEnumerable<float[]> positions)
        {
            SyncFleetSize();
            if (positions != null)
            {
                foreach (var p in positions)
                {
                    if (p == null || p.Length < 4 || float.IsNaN(p[1]) || float.IsNaN(p[2]) || float.IsNaN(p[3]))
                    {
                        continue;
                    }

                    var d = FindByOwner((int)p[0]);
                    if (d != null)
                    {
                        d.X = p[1];
                        d.Y = p[2];
                        d.Z = p[3];
                    }
                }
            }

            foreach (var d in All)
            {
                d.Load.Clear();
                d.State = V2DroneState.Idle;
                d.Target = -1;
                d.Source = 0;
                d.DropContainer = 0;
            }

            _game.Ledger.ForEachHeld((piece, st, owner) =>
            {
                if (st == V2PieceState.Carried && owner >= CollectorOwnerBase && owner < V2BuoyField.OwnerBase)
                {
                    var d = FindByOwner(owner);
                    if (d != null)
                    {
                        d.Load.Add(piece);
                        d.State = V2DroneState.Returning;
                    }
                }
            });
        }

        /// <summary>Telemetry: share of drone time spent idle, per kind (index = (int)V2DroneKind); -1 when the kind has no drones.</summary>
        public double[] IdleShare()
        {
            var r = new double[3];
            var lists = new[] { _collectors, _transporters, _heavies };
            for (int k = 0; k < 3; k++)
            {
                double idle = 0, busy = 0;
                foreach (var d in lists[k])
                {
                    idle += d.IdleSeconds;
                    busy += d.BusySeconds;
                }

                r[k] = idle + busy > 0 ? idle / (idle + busy) : -1;
            }

            return r;
        }
    }
}
