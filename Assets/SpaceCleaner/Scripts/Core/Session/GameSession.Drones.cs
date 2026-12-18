using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>What a collector drone is doing.</summary>
    public enum DronePhase
    {
        /// <summary>Docked at the capsule (nothing in reach, or the capsule is flying).</summary>
        Idle = 0,

        /// <summary>Flying from the capsule to its target piece.</summary>
        Outbound = 1,

        /// <summary>Grabbing the piece.</summary>
        Pickup = 2,

        /// <summary>Flying back to the capsule, with or without a piece.</summary>
        Returning = 3,
    }

    /// <summary>Read-only picture of one drone for the visuals and the HUD.</summary>
    public readonly struct DroneView
    {
        public readonly DronePhase Phase;

        /// <summary>Debris id it flies to or carries; -1 when none.</summary>
        public readonly int TargetId;

        /// <summary>True while the drone holds a piece (the piece is <see cref="DebrisLocation.Hauled"/>).</summary>
        public readonly bool Carrying;

        public readonly Float3 Home;
        public readonly Float3 Target;

        /// <summary>0..1 along the current leg (outbound: home→target, returning: target→home).</summary>
        public readonly float Progress;

        public DroneView(DronePhase phase, int targetId, bool carrying, Float3 home, Float3 target, float progress)
            : this(phase, targetId, carrying, home, target, progress, home, carrying ? 1 : 0)
        {
        }

        public DroneView(DronePhase phase, int targetId, bool carrying, Float3 home, Float3 target, float progress, Float3 from, int pieces)
        {
            Phase = phase;
            TargetId = targetId;
            Carrying = carrying;
            Home = home;
            Target = target;
            Progress = progress;
            From = from;
            Pieces = pieces;
        }

        /// <summary>M13: where the current outbound leg started (the capsule, or the previous piece for a multi-piece hold).</summary>
        public readonly Float3 From;

        /// <summary>M13: pieces in the drone's hold.</summary>
        public readonly int Pieces;

        /// <summary>Where the drone is now, on the straight line of its current leg.</summary>
        public Float3 Position
        {
            get
            {
                switch (Phase)
                {
                    case DronePhase.Outbound: return From + (Target - From) * Progress;
                    case DronePhase.Pickup: return Target;
                    case DronePhase.Returning: return Target + (Home - Target) * Progress;
                    default: return Home;
                }
            }
        }
    }

    /// <summary>A piece a drone brought to the capsule and burned.</summary>
    public readonly struct DroneDelivery
    {
        public readonly int DroneIndex;
        public readonly int DebrisId;
        public readonly long Units;
        public readonly long Credits;
        public readonly long Fuel;

        public DroneDelivery(int droneIndex, int debrisId, long units, long credits, long fuel)
        {
            DroneIndex = droneIndex;
            DebrisId = debrisId;
            Units = units;
            Credits = credits;
            Fuel = fuel;
        }
    }

    /// <summary>
    /// M5 collector drones: hybrid automation that works in parallel with the player. They start from
    /// the parked capsule, take the nearest small piece in reach (one per trip), bring it back and burn it
    /// at full price. They never touch wrecks or wreck parts. Nothing about them is saved except the
    /// upgrades: a piece a drone was carrying floats in the world again after loading.
    /// </summary>
    public sealed partial class GameSession
    {
        private const int MaxLegsPerTick = 100_000; // every leg takes at least 0.05 s, so this only guards against bad input

        private struct Drone
        {
            public DronePhase Phase;
            public int TargetId;
            public bool Carrying;
            public Float3 Target;
            public double Elapsed;
            public double Duration;

            /// <summary>M13: start of the current outbound leg (home, or the previous piece).</summary>
            public Float3 From;

            /// <summary>M13: pieces picked up on this trip (ledger: Hauled). Tier 1 holds one piece, as in M5.</summary>
            public List<int> Hold;
        }

        private struct DroneTarget
        {
            public int Id;
            public float DistanceSquared;
            public Float3 Position;
        }

        private Drone[] _drones = new Drone[0];
        private readonly List<DroneTarget> _droneTargets = new List<DroneTarget>();
        private readonly List<int> _droneChunks = new List<int>();
        private int _droneCursor;

        /// <summary>M14.1: pieces skipped because another owner held them (or they were away): tried again when the list runs out.</summary>
        private readonly List<DroneTarget> _droneRetry = new List<DroneTarget>();
        private int _droneTargetsSector = -1;
        private bool _droneTargetsValid;

        /// <summary>Raised when a drone grabs a piece (drone index, debris id): the piece leaves the world.</summary>
        public event Action<int, int> DronePickedUp;

        /// <summary>Raised when a drone burns its piece in the capsule.</summary>
        public event Action<DroneDelivery> DroneDelivered;

        public int DroneCount { get; private set; }

        /// <summary>0 without drones; 1 with the first drone; higher after the DroneTier upgrades.</summary>
        public int DroneTier { get; private set; }

        public float DroneSpeed => TierValue(_balance.Drones?.SpeedByTier, Math.Max(DroneCount > 0 ? 1 : 0, DroneTier));

        public float DroneRange => TierValue(_balance.Drones?.RangeByTier, Math.Max(DroneCount > 0 ? 1 : 0, DroneTier));

        /// <summary>Units the drones burned since the game started or was loaded (statistics, not saved).</summary>
        public long DroneDeliveredUnits { get; private set; }

        public int DroneDeliveredPieces { get; private set; }

        /// <summary>True when drones may fly: some are owned and the capsule is parked at an open sector.</summary>
        public bool DronesCanWork => DroneCount > 0 && CapsuleLocation == CapsuleLocation.DebrisField && IsSectorUnlocked(CapsuleSector);

        /// <summary>Where the drones start and return: the centre of the sector the capsule is parked at.</summary>
        public Float3 DroneHome => GetSectorCenter(CapsuleSector);

        public DroneView GetDrone(int index)
        {
            if (index < 0 || index >= _drones.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            var d = _drones[index];
            float progress = d.Duration > 0 ? (float)Math.Min(1.0, d.Elapsed / d.Duration) : 1f;
            int pieces = d.Hold?.Count ?? 0;
            return new DroneView(d.Phase, d.TargetId, pieces > 0, DroneHome, d.Target, progress, d.Phase == DronePhase.Outbound ? d.From : DroneHome, pieces);
        }

        /// <summary>Number of drones that are not docked.</summary>
        public int BusyDroneCount
        {
            get
            {
                int n = 0;
                foreach (var d in _drones)
                {
                    n += d.Phase != DronePhase.Idle ? 1 : 0;
                }

                return n;
            }
        }

        /// <summary>
        /// Advances the drones. <paramref name="capsuleParked"/> is false while the capsule flies on
        /// autopilot: then they are recalled. Large steps are handled exactly (several trips per call).
        /// </summary>
        public void TickDrones(double deltaSeconds, bool capsuleParked)
        {
            if (!capsuleParked || !DronesCanWork)
            {
                RecallDrones();
                return;
            }

            if (!(deltaSeconds > 0) || !SafeMath.IsFinite(deltaSeconds) || _drones.Length == 0)
            {
                return;
            }

            EnsureDroneTargets();
            for (int i = 0; i < _drones.Length; i++)
            {
                double left = deltaSeconds;
                for (int leg = 0; leg < MaxLegsPerTick && left > 0; leg++)
                {
                    left = AdvanceDrone(i, left);
                }
            }
        }

        /// <summary>
        /// Calls every drone back at once (the capsule is leaving). A drone that already holds a piece
        /// burns it on board; the others drop their target. Returns the number of pieces burned.
        /// </summary>
        public int RecallDrones()
        {
            int burned = 0;
            for (int i = 0; i < _drones.Length; i++)
            {
                int carried = _drones[i].Hold?.Count ?? 0;
                if (carried > 0)
                {
                    Deliver(i);
                    burned += carried;
                }

                if (_drones[i].Phase == DronePhase.Outbound || _drones[i].Phase == DronePhase.Pickup)
                {
                    Unreserve(_drones[i].TargetId, ReservationOwner.Drone);
                }

                _drones[i] = new Drone { Phase = DronePhase.Idle, TargetId = -1, Hold = _drones[i].Hold };
            }

            _droneTargetsValid = false;
            return burned;
        }

        private void SetDroneCount(int count)
        {
            int max = Math.Max(1, _balance.Drones?.MaxDrones ?? 1);
            count = Math.Max(0, Math.Min(count, max));
            if (count == _drones.Length)
            {
                return;
            }

            var resized = new Drone[count];
            for (int i = 0; i < count; i++)
            {
                resized[i] = i < _drones.Length ? _drones[i] : new Drone { Phase = DronePhase.Idle, TargetId = -1, Hold = new List<int>() };
            }

            _drones = resized;
            DroneCount = count;
            if (DroneTier < 1 && count > 0)
            {
                DroneTier = 1;
            }
        }

        private void InvalidateDroneTargets() => _droneTargetsValid = false;

        /// <returns>Seconds left over after the current leg ended (0 when the step was used up).</returns>
        private double AdvanceDrone(int i, double seconds)
        {
            ref var d = ref _drones[i];
            d.Hold = d.Hold ?? new List<int>();
            if (d.Phase == DronePhase.Idle)
            {
                if (!TryClaimTarget(out var target))
                {
                    return 0;
                }

                float speed = Math.Max(0.01f, DroneSpeed);
                d.Phase = DronePhase.Outbound;
                d.TargetId = target.Id;
                d.Target = target.Position;
                d.From = DroneHome;
                d.Carrying = false;
                d.Elapsed = 0;
                d.Duration = Math.Max(0.05, Math.Sqrt(target.DistanceSquared) / speed);
            }

            d.Elapsed += seconds;
            if (d.Elapsed < d.Duration)
            {
                return 0;
            }

            double rest = d.Elapsed - d.Duration;
            double legSeconds = d.Duration;
            switch (d.Phase)
            {
                case DronePhase.Outbound:
                    // The player may have taken the piece meanwhile: then the drone turns back (with what it already holds).
                    d.Elapsed = 0;
                    if (Ledger.GetLocation(d.TargetId) == DebrisLocation.World)
                    {
                        d.Phase = DronePhase.Pickup;
                        d.Duration = Math.Max(0, _balance.Drones?.PickupSeconds ?? 0);
                    }
                    else
                    {
                        Unreserve(d.TargetId, ReservationOwner.Drone);
                        d.Phase = DronePhase.Returning;
                        d.Duration = Math.Max(0.05, (d.Target - DroneHome).Magnitude / Math.Max(0.01f, DroneSpeed));
                    }

                    break;
                case DronePhase.Pickup:
                    d.Elapsed = 0;
                    Unreserve(d.TargetId, ReservationOwner.Drone);
                    if (Ledger.TryMove(d.TargetId, DebrisLocation.World, DebrisLocation.Hauled))
                    {
                        d.Hold.Add(d.TargetId);
                        d.Carrying = true;
                        DronePickedUp?.Invoke(i, d.TargetId);
                    }

                    // M13: a bigger hold goes on to the next piece before flying home
                    if (d.Hold.Count < CollectorHoldPieces && TryClaimTarget(out var next))
                    {
                        d.From = d.Target;
                        d.Phase = DronePhase.Outbound;
                        d.TargetId = next.Id;
                        d.Target = next.Position;
                        d.Duration = Math.Max(0.05, (next.Position - d.From).Magnitude / Math.Max(0.01f, DroneSpeed));
                        break;
                    }

                    d.Phase = DronePhase.Returning;
                    d.Duration = Math.Max(0.05, (d.Target - DroneHome).Magnitude / Math.Max(0.01f, DroneSpeed));
                    break;
                case DronePhase.Returning:
                    if (d.Hold.Count > 0)
                    {
                        Deliver(i);
                    }

                    d = new Drone { Phase = DronePhase.Idle, TargetId = -1, Hold = d.Hold };
                    break;
            }

            return rest;
        }

        /// <summary>M13: pieces a collector drone carries per trip (by the drone tier).</summary>
        public int CollectorHoldPieces => Math.Max(1, TierValue(Equip.DroneRoles.CollectorHoldPiecesByTier, Math.Max(1, DroneTier)));

        private long DroneCarriedUnits(int i)
        {
            long u = 0;
            foreach (int id in _drones[i].Hold ?? new List<int>())
            {
                u += Ledger.GetUnits(id);
            }

            return u;
        }

        /// <summary>Delivers everything the drone holds: into a station of the capsule's sector if there is room, else burned in the capsule.</summary>
        private void Deliver(int i)
        {
            var hold = _drones[i].Hold ?? new List<int>();
            _drones[i].Carrying = false;
            foreach (int id in hold)
            {
                if (Station != null && Station.Placed && Station.Sector == CapsuleSector && Station.Buffer.CanFit(Ledger.GetUnits(id))
                    && Ledger.TryMove(id, DebrisLocation.Hauled, DebrisLocation.Buffered))
                {
                    Station.Buffer.TryAdd(id, Ledger.GetUnits(id));
                    continue;
                }

                DeliverOne(i, id);
            }

            hold.Clear();
        }

        private void DeliverOne(int i, int id)
        {
            if (!Ledger.TryMove(id, DebrisLocation.Hauled, DebrisLocation.Recycled))
            {
                return;
            }

            long units = Ledger.GetUnits(id);
            long credits = 0, fuel = 0;
            var quote = QuotePayout(units, RecycleChannel.Drone); // M18: the one payout formula
            if (quote.Ok && Wallet.CanAdd(ResourceKind.Credits, quote.Credits))
            {
                credits = quote.Credits;
                Wallet.TryAdd(ResourceKind.Credits, credits);
            }

            if (quote.Ok && Wallet.CanAdd(ResourceKind.Fuel, quote.Fuel))
            {
                fuel = quote.Fuel;
                Wallet.TryAdd(ResourceKind.Fuel, fuel);
            }

            if (quote.Ok)
            {
                ExtractRare(units); // owner requirement 15: the drone channel feeds extraction like every other
            }

            DroneDeliveredUnits = SafeMath.TryAdd(DroneDeliveredUnits, units, out long total) ? total : long.MaxValue;
            DroneDeliveredPieces++;
            DroneDelivered?.Invoke(new DroneDelivery(i, id, units, credits, fuel));
            RaiseNewUnlocks();
        }

        /// <summary>Next free small piece in reach, nearest first. The cursor only moves forward.</summary>
        private bool TryClaimTarget(out DroneTarget target)
        {
            while (_droneCursor < _droneTargets.Count)
            {
                target = _droneTargets[_droneCursor++];
                var loc = Ledger.GetLocation(target.Id);
                if (loc == DebrisLocation.World && TryClaim(target.Id, ReservationOwner.Drone))
                {
                    return true; // M13: reserved, so no other drone, beacon or the player's magnet goes for it
                }

                if (loc != DebrisLocation.Recycled)
                {
                    _droneRetry.Add(target); // M14.1: held by someone else or away for a while; not gone
                }
            }

            // the list is used up: the skipped pieces that are free again come next (nearest first)
            for (int r = 0; r < _droneRetry.Count; r++)
            {
                var t = _droneRetry[r];
                var loc = Ledger.GetLocation(t.Id);
                if (loc == DebrisLocation.Recycled)
                {
                    _droneRetry.RemoveAt(r--);
                    continue;
                }

                if (loc == DebrisLocation.World && TryClaim(t.Id, ReservationOwner.Drone))
                {
                    _droneRetry.RemoveAt(r);
                    target = t;
                    return true;
                }
            }

            target = default;
            return false;
        }

        /// <summary>
        /// Lists the small pieces within drone reach of the capsule, sorted by distance. Rebuilt when the
        /// capsule moves, the reach grows, or the player died (pieces came back behind the cursor).
        /// </summary>
        private void EnsureDroneTargets()
        {
            if (_droneTargetsValid && _droneTargetsSector == CapsuleSector)
            {
                return;
            }

            _droneTargets.Clear();
            _droneRetry.Clear();
            _droneCursor = 0;
            _droneTargetsSector = CapsuleSector;
            _droneTargetsValid = true;
            Float3 home = DroneHome;
            float range = DroneRange;
            float range2 = range * range;
            if (CapsuleSector == 0)
            {
                for (int id = 0; id < SmallDebrisCount; id++)
                {
                    AddDroneTarget(_spawns[id], home, range2);
                }
            }
            else if (IsValidSector(CapsuleSector))
            {
                var layout = _layouts[CapsuleSector];
                _droneChunks.Clear();
                layout.ChunksWithin(home, range, _droneChunks);
                foreach (int chunk in _droneChunks)
                {
                    foreach (var spawn in layout.GenerateChunk(chunk))
                    {
                        AddDroneTarget(spawn, home, range2);
                    }
                }
            }

            _droneTargets.Sort((a, b) => a.DistanceSquared != b.DistanceSquared ? a.DistanceSquared.CompareTo(b.DistanceSquared) : a.Id.CompareTo(b.Id));
        }

        private void AddDroneTarget(DebrisSpawn spawn, Float3 home, float range2)
        {
            if (Ledger.GetLocation(spawn.Id) != DebrisLocation.World)
            {
                return;
            }

            float d2 = (spawn.Position - home).SqrMagnitude;
            if (d2 <= range2)
            {
                _droneTargets.Add(new DroneTarget { Id = spawn.Id, DistanceSquared = d2, Position = spawn.Position });
            }
        }

        /// <summary>Small pieces still waiting in drone reach (for the HUD). Walks the remaining list.</summary>
        public int CountDroneTargetsLeft()
        {
            if (!DronesCanWork)
            {
                return 0;
            }

            EnsureDroneTargets();
            int n = 0;
            for (int i = _droneCursor; i < _droneTargets.Count; i++)
            {
                n += Ledger.GetLocation(_droneTargets[i].Id) == DebrisLocation.World ? 1 : 0;
            }

            return n;
        }
    }
}
