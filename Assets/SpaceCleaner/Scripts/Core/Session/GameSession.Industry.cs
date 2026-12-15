using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>One processed batch at a recycling station.</summary>
    public readonly struct StationPayout
    {
        public readonly long Units;
        public readonly long Credits;
        public readonly long Fuel;

        public StationPayout(long units, long credits, long fuel)
        {
            Units = units;
            Credits = credits;
            Fuel = fuel;
        }
    }

    /// <summary>
    /// M13 industrial automation: magnetic beacons, the recycling station, the salvage vessel, hauler and dismantler drones.
    /// Everything is logical and runs in every sector the same way (aggregated simulation, no physics): the active sector's
    /// view only animates what these numbers say. Each piece moves through the ledger (World → Stored → Hauled → Buffered →
    /// Recycled) and is paid exactly once, when the station processes it or the capsule incinerator burns it.
    /// Nothing runs while the game is closed (no passive income offline).
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>Longest simulated step; bigger steps are cut into these (deterministic, bounded work per step).</summary>
        private const double IndustryStep = 0.25;

        private readonly List<BeaconState> _beacons = new List<BeaconState>();
        private HaulerState[] _haulers = new HaulerState[0];
        private DismantlerState[] _dismantlers = new DismantlerState[0];
        private readonly List<int> _scratchChunks = new List<int>();

        /// <summary>Sector the hauler drones serve (-1 = the sector where the capsule is parked).</summary>
        public int HaulerSector { get; private set; } = -1;

        /// <summary>Sector the dismantler drones work in (-1 = the capsule's sector).</summary>
        public int DismantlerSector { get; private set; } = -1;

        /// <summary>Haulers prefer: true = the fullest store first, false = the nearest store first.</summary>
        public bool HaulersFullestFirst { get; private set; } = true;

        public IReadOnlyList<BeaconState> Beacons => _beacons;
        public StationState Station { get; private set; }
        public VesselState Vessel { get; private set; }

        public event Action<StationPayout> StationProcessed;

        /// <summary>Raised when a gatherer (beacon or vessel) pulled a piece in (store, id).</summary>
        public event Action<StoreKind, int> PieceGathered;

        // ================================================================ tick

        /// <summary>
        /// Advances all equipment by <paramref name="deltaSeconds"/> of game time. <paramref name="capsuleParked"/> is false
        /// while the capsule flies (then capsule-based drones wait). Large steps are simulated in small slices.
        /// </summary>
        public void TickEquipment(double deltaSeconds, bool capsuleParked)
        {
            if (!(deltaSeconds > 0) || !SafeMath.IsFinite(deltaSeconds))
            {
                return;
            }

            double left = Math.Min(deltaSeconds, 3600.0 * 24);
            while (left > 1e-9)
            {
                double dt = Math.Min(IndustryStep, left);
                left -= dt;
                TickCompactor(dt);
                foreach (var b in _beacons)
                {
                    TickBeacon(b, dt);
                }

                TickVessel(dt);
                TickHaulers(dt, capsuleParked);
                TickDismantlers(dt, capsuleParked);
                TickStation(dt);
                TickEndgame(dt);
            }
        }

        // ================================================================ M15 experiment: the Great Orbital Junkyard

        /// <summary>The endgame aggregates, only in a world built with the experimental sector (feature flag); else null.</summary>
        public EndgameState Endgame { get; private set; }

        private void CreateEndgameIfPresent()
        {
            int k = FindSector(EndgameExperiment.SectorId);
            if (k > 0)
            {
                var def = _layouts[k].Definition;
                Endgame = new EndgameState(new EndgameSettings(), def.Center, def.RadiusMeters, _balance.WorldSeed);
            }
        }

        private void TickEndgame(double dt)
        {
            if (Endgame == null || !IsSectorUnlocked(FindSector(EndgameExperiment.SectorId)))
            {
                return;
            }

            if (Endgame.Tick(dt) > 0)
            {
                var (credits, fuel) = Endgame.LastPayout;
                if (credits > 0 && Wallet.CanAdd(ResourceKind.Credits, credits))
                {
                    Wallet.TryAdd(ResourceKind.Credits, credits);
                }

                if (fuel > 0 && Wallet.CanAdd(ResourceKind.Fuel, fuel))
                {
                    Wallet.TryAdd(ResourceKind.Fuel, fuel);
                }
            }
        }

        /// <summary>
        /// M14.1: a processing budget grows by rate × time up to two seconds of work, but never below the piece waiting
        /// at the head of the queue, so any piece is processed in finite time (units / rate) however heavy it is.
        /// Equipment with no rate (not bought) still never works.
        /// </summary>
        internal static double Accrue(double budget, double rate, double dt, double waitingUnits)
        {
            if (!(rate > 0) || !(dt > 0))
            {
                return Math.Max(0, budget);
            }

            double cap = Math.Max(Math.Max(rate * 2, 1), waitingUnits);
            return Math.Min(budget + rate * dt, cap);
        }

        /// <summary>M14.1: pieces came back into the world (death, a net let go, a hauler dropped its cargo): every list of targets is rebuilt.</summary>
        private void PiecesReturnedToWorld()
        {
            InvalidateDroneTargets();
            foreach (var b in _beacons)
            {
                b.Gatherer.Invalidate();
            }

            Vessel?.Gatherer.Invalidate();
        }

        // ================================================================ gatherers (beacon, vessel)

        private void BuildTargets(AreaGatherer g)
        {
            g.Targets.Clear();
            g.AttachedParts.Clear();
            g.Cursor = 0;
            g.Built = true;
            g.Exhausted = false;
            float r2 = g.Radius * g.Radius;
            if (g.Sector == 0)
            {
                for (int id = 0; id < SmallDebrisCount; id++)
                {
                    AddTarget(g, _spawns[id], r2);
                }
            }
            else if (IsValidSector(g.Sector))
            {
                var layout = _layouts[g.Sector];
                _scratchChunks.Clear();
                layout.ChunksWithin(g.Center, g.Radius, _scratchChunks);
                foreach (int chunk in _scratchChunks)
                {
                    foreach (var spawn in layout.GenerateChunk(chunk))
                    {
                        AddTarget(g, spawn, r2);
                    }
                }
            }

            // free wreck parts of the sector (cut off by the player or by drones)
            foreach (var spawn in _explicitSpawns)
            {
                if (spawn.Id >= SmallDebrisCount && Ledger.GroupOf(spawn.Id) == g.Sector)
                {
                    AddTarget(g, spawn, r2);
                }
            }

            g.Targets.Sort((a, b) => a.d2 != b.d2 ? a.d2.CompareTo(b.d2) : a.id.CompareTo(b.id));
        }

        private void AddTarget(AreaGatherer g, DebrisSpawn spawn, float r2)
        {
            var loc = Ledger.GetLocation(spawn.Id);
            if (loc != DebrisLocation.World && loc != DebrisLocation.Attached)
            {
                return;
            }

            float d2 = (spawn.Position - g.Center).SqrMagnitude;
            if (d2 <= r2)
            {
                g.Targets.Add((spawn.Id, d2, spawn.Position));
            }
        }

        /// <summary>
        /// One step of a gatherer: pieces already drifting in arrive (World → Stored when still free), and new ones are
        /// claimed nearest-first while the rate budget and the store allow. A piece the player or a drone took meanwhile is
        /// simply skipped. Attached wreck parts are kept in the list and become available once cut off.
        /// </summary>
        private void TickGatherer(AreaGatherer g, Inventory store, double unitsPerSecond, double dt, StoreKind kind, ReservationOwner owner, double driftSeconds)
        {
            for (int i = g.Drifting.Count - 1; i >= 0; i--)
            {
                var d = g.Drifting[i];
                d.Elapsed += dt;
                if (d.Elapsed < d.Duration)
                {
                    g.Drifting[i] = d;
                    continue;
                }

                g.Drifting.RemoveAt(i);
                Unreserve(d.Id, owner);
                long units = Ledger.GetUnits(d.Id);
                if (store.CanFit(units) && Ledger.TryMove(d.Id, DebrisLocation.World, DebrisLocation.Stored))
                {
                    store.TryAdd(d.Id, units);
                    InvalidateDroneTargets();
                    PieceStored?.Invoke(d.Id, kind);
                    PieceGathered?.Invoke(kind, d.Id);
                }
            }

            if (!IsSectorUnlocked(g.Sector))
            {
                return;
            }

            if (!g.Built)
            {
                BuildTargets(g);
            }

            g.Budget = Accrue(g.Budget, unitsPerSecond, dt, g.Need);
            long pending = 0;
            foreach (var d in g.Drifting)
            {
                pending += Ledger.GetUnits(d.Id);
            }

            // M14.1: pieces that were away (in a hold, a net, a hauler; or reserved by another owner) are looked at again
            // once the list ahead is used up; only a recycled piece is gone for good
            if (g.Cursor >= g.Targets.Count && g.Retry.Count > 0)
            {
                for (int r = g.Retry.Count - 1; r >= 0; r--)
                {
                    var loc = Ledger.GetLocation(g.Retry[r]);
                    if (loc == DebrisLocation.Recycled)
                    {
                        g.Retry.RemoveAt(r);
                    }
                    else if (loc == DebrisLocation.World && !IsReservedByOther(g.Retry[r], owner))
                    {
                        int id = g.Retry[r];
                        g.Retry.RemoveAt(r);
                        var spawn = GetSpawn(id);
                        g.Targets.Add((id, (spawn.Position - g.Center).SqrMagnitude, spawn.Position));
                    }
                }
            }

            // M15.1 (independent review): a wreck part still attached at the head of the list used to pin the cursor, so
            // a beacon next to an uncut wreck stopped looking past its 256-entry window for good. Such parts now leave
            // the list and come back (at the end) once cut off; while any is still attached the gatherer is not done.
            bool anyAttached = false;
            for (int a = g.AttachedParts.Count - 1; a >= 0; a--)
            {
                int part = g.AttachedParts[a];
                var partLoc = Ledger.GetLocation(part);
                if (partLoc == DebrisLocation.Attached)
                {
                    anyAttached = true;
                }
                else
                {
                    g.AttachedParts.RemoveAt(a);
                    if (partLoc != DebrisLocation.Recycled)
                    {
                        var spawn = GetSpawn(part);
                        g.Targets.Add((part, (spawn.Position - g.Center).SqrMagnitude, spawn.Position));
                    }
                }
            }

            int scanned = 0;
            for (int i = g.Cursor; i < g.Targets.Count && scanned < 256; i++, scanned++)
            {
                var (id, _, pos) = g.Targets[i];
                var loc = Ledger.GetLocation(id);
                if (loc == DebrisLocation.Attached)
                {
                    anyAttached = true;
                    if (i == g.Cursor)
                    {
                        g.Cursor++;
                        g.AttachedParts.Add(id);
                    }

                    continue;
                }

                if (loc != DebrisLocation.World || IsReservedByOther(id, owner))
                {
                    if (i == g.Cursor)
                    {
                        g.Cursor++;
                        if (loc != DebrisLocation.Recycled && !g.Retry.Contains(id))
                        {
                            g.Retry.Add(id); // away for a while, not gone: look again later
                        }
                    }

                    continue;
                }

                long units = Ledger.GetUnits(id);
                if (!store.CanFit(pending + units))
                {
                    return; // full: stop gathering (no endless pulling)
                }

                if (g.Budget < units)
                {
                    g.Need = units; // the budget may now grow to this piece (it never blocks the gatherer for good)
                    return;
                }

                if (!TryReserve(id, owner))
                {
                    continue;
                }

                g.Need = 0;
                g.Budget -= units;
                pending += units;
                g.Drifting.Add(new DriftingPiece { Id = id, From = pos, Duration = Math.Max(0.05, driftSeconds) });
                if (i == g.Cursor)
                {
                    g.Cursor++;
                }
            }

            g.Exhausted = g.Cursor >= g.Targets.Count && g.Drifting.Count == 0 && !anyAttached && g.Retry.Count == 0;
        }

        private void DropGatherer(AreaGatherer g, ReservationOwner owner)
        {
            foreach (var d in g.Drifting)
            {
                Unreserve(d.Id, owner);
            }

            g.Drifting.Clear();
            g.Invalidate();
        }

        // ================================================================ beacons

        public float BeaconRadius => TierValue(Equip.Beacon.RadiusByTier, Math.Max(BeaconCount > 0 ? 1 : 0, BeaconTier));
        public float BeaconRate => TierValue(Equip.Beacon.UnitsPerSecondByTier, Math.Max(BeaconCount > 0 ? 1 : 0, BeaconTier));
        public long BeaconCapacityLanding => TierValue(Equip.Beacon.CapacityByTier, Math.Max(BeaconCount > 0 ? 1 : 0, BeaconTier));

        public int BeaconsAvailable => Math.Max(0, BeaconCount - _beacons.Count);

        /// <summary>Deploys a beacon at a point of an open sector (the player is there). Its store is limited.</summary>
        public EquipmentOutcome TryDeployBeacon(int sector, Float3 position)
        {
            if (BeaconCount <= 0)
            {
                return EquipmentOutcome.NotOwned;
            }

            if (_beacons.Count >= BeaconCount)
            {
                return EquipmentOutcome.LimitReached;
            }

            if (!IsValidSector(sector) || !IsSectorUnlocked(sector))
            {
                return EquipmentOutcome.SectorLocked;
            }

            if (!position.IsFinite)
            {
                return EquipmentOutcome.InvalidTarget;
            }

            long cap = EquipmentSettings.ScaleUnits(BeaconCapacityLanding, SectorUnitScale(sector));
            var b = new BeaconState { Sector = sector, Position = position, Store = new Inventory(Math.Max(1, cap)) };
            b.Gatherer.Sector = sector;
            b.Gatherer.Center = position;
            b.Gatherer.Radius = BeaconRadius;
            _beacons.Add(b);
            return EquipmentOutcome.Ok;
        }

        /// <summary>Picks a beacon up again. Its store must be empty (empty it into the hold or let a hauler take it first).</summary>
        public EquipmentOutcome TryRetrieveBeacon(int index)
        {
            if (index < 0 || index >= _beacons.Count)
            {
                return EquipmentOutcome.NotFound;
            }

            var b = _beacons[index];
            if (!b.Store.IsEmpty)
            {
                return EquipmentOutcome.Full;
            }

            DropGatherer(b.Gatherer, ReservationOwner.Beacon);
            _beacons.RemoveAt(index);
            return EquipmentOutcome.Ok;
        }

        /// <summary>Moves what fits from a beacon into the suit's hold (E at the beacon). Returns pieces moved.</summary>
        public int TakeFromBeacon(int index)
        {
            if (index < 0 || index >= _beacons.Count)
            {
                return 0;
            }

            return MoveStoreToCargo(_beacons[index].Store);
        }

        private int MoveStoreToCargo(Inventory store)
        {
            int moved = 0;
            foreach (int id in new List<int>(store.Items))
            {
                long units = store.UnitsOf(id);
                long vol = store.VolumeOf(id);
                if (!Inventory.CanFit(vol))
                {
                    continue;
                }

                if (Ledger.TryMove(id, DebrisLocation.Stored, DebrisLocation.Carried))
                {
                    store.TryRemove(id);
                    Inventory.TryAdd(id, units, vol);
                    moved++;
                }
            }

            return moved;
        }

        private void RefreshBeaconCapacity()
        {
            foreach (var b in _beacons)
            {
                b.Store.TryRaiseCapacity(EquipmentSettings.ScaleUnits(BeaconCapacityLanding, SectorUnitScale(b.Sector)));
                if (Math.Abs(b.Gatherer.Radius - BeaconRadius) > 1e-3f)
                {
                    b.Gatherer.Radius = BeaconRadius;
                    DropGatherer(b.Gatherer, ReservationOwner.Beacon);
                }
            }
        }

        private void TickBeacon(BeaconState b, double dt)
        {
            double rate = BeaconRate * SectorUnitScale(b.Sector);
            long before = b.Store.ContentUnits;
            TickGatherer(b.Gatherer, b.Store, rate, dt, StoreKind.Beacon, ReservationOwner.Beacon, Equip.Beacon.DriftSeconds);
            b.GatheredUnits += Math.Max(0, b.Store.ContentUnits - before);
        }

        // ================================================================ recycling station

        private void EnsureStation()
        {
            if (Station == null)
            {
                Station = new StationState { Buffer = new Inventory(1) };
            }

            RefreshStationBuffer();
        }

        private void RefreshStationBuffer()
        {
            if (Station == null)
            {
                return;
            }

            long cap = EquipmentSettings.ScaleUnits(TierValue(Equip.Station.BufferByTier, StationTier), Station.Placed ? SectorUnitScale(Station.Sector) : 1);
            Station.Buffer.TryRaiseCapacity(Math.Max(1, cap));
        }

        public float StationRate => Station == null || !Station.Placed ? 0f : (float)(TierValue(Equip.Station.UnitsPerSecondByTier, StationTier) * SectorUnitScale(Station.Sector));
        public int StationBays => TierValue(Equip.Station.IntakeBaysByTier, StationTier);
        public int StationBonusPercent => TierValue(Equip.Station.BonusCreditsPercentByTier, StationTier);

        /// <summary>Fixed safe anchor of the station in a sector: off the sector centre, away from the capsule's parking spot.</summary>
        public Float3 StationAnchor(int sector)
        {
            // just outside the sector's debris (edge + offset), away from the ship's route: never inside the field
            var dir = new Float3(-0.62f, 0.22f, -0.75f);
            float len = dir.Magnitude;
            Float3 c = sector > 0 ? GetSectorCenter(sector) : Float3.Zero;
            float edge = sector > 0 ? _layouts[sector].Definition.RadiusMeters : (_balance.Field?.OuterRadius ?? 70f);
            return c + dir * ((edge + Equip.Station.AnchorOffsetMeters) / len);
        }

        /// <summary>Places (or moves) the station in an open sector, from the strategic table aboard the ship.</summary>
        public EquipmentOutcome TryPlaceStation(int sector)
        {
            if (Station == null)
            {
                return EquipmentOutcome.NotOwned;
            }

            if (!IsValidSector(sector) || !IsSectorUnlocked(sector))
            {
                return EquipmentOutcome.SectorLocked;
            }

            if (Station.Placed && Station.Sector != sector && !Station.Buffer.IsEmpty)
            {
                return EquipmentOutcome.Busy; // the buffer must be processed before the station moves
            }

            Station.Placed = true;
            Station.Sector = sector;
            Station.Position = StationAnchor(sector);
            RefreshStationBuffer();
            return EquipmentOutcome.Ok;
        }

        /// <summary>Unloads the suit's hold into the station intake (E at the intake). Returns pieces delivered.</summary>
        public int DeliverCargoToStation()
        {
            if (Station == null || !Station.Placed)
            {
                return 0;
            }

            int moved = 0;
            foreach (int id in new List<int>(Inventory.Items))
            {
                long units = Inventory.UnitsOf(id);
                if (!Station.Buffer.CanFit(units))
                {
                    continue;
                }

                if (Ledger.TryMove(id, DebrisLocation.Carried, DebrisLocation.Buffered))
                {
                    Inventory.TryRemove(id);
                    Station.Buffer.TryAdd(id, units);
                    moved++;
                }
            }

            return moved;
        }

        /// <summary>Unloads the towed container into the station buffer (when it is at the intake). Returns units moved.</summary>
        public long UnloadContainerToStation()
        {
            if (Station == null || !Station.Placed || Container == null || Container.Place != ContainerPlace.InSpace)
            {
                return 0;
            }

            return MoveStoreToBuffer(Container.Hold);
        }

        private long MoveStoreToBuffer(Inventory store)
        {
            long moved = 0;
            foreach (int id in new List<int>(store.Items))
            {
                long units = store.UnitsOf(id);
                if (!Station.Buffer.CanFit(units))
                {
                    continue;
                }

                if (Ledger.TryMove(id, DebrisLocation.Stored, DebrisLocation.Buffered))
                {
                    store.TryRemove(id);
                    Station.Buffer.TryAdd(id, units);
                    moved += units;
                }
            }

            return moved;
        }

        private void TickStation(double dt)
        {
            if (Station == null || !Station.Placed)
            {
                return;
            }

            double rate = StationRate;
            double head = Station.Buffer.IsEmpty ? 0 : Station.Buffer.UnitsOf(Station.Buffer.Items[0]);
            Station.ProcessBudget = Accrue(Station.ProcessBudget, rate, dt, head);
            long units = 0, credits = 0, fuel = 0;
            while (!Station.Buffer.IsEmpty)
            {
                int id = Station.Buffer.Items[0];
                long u = Station.Buffer.UnitsOf(id);
                if (Station.ProcessBudget < u)
                {
                    break;
                }

                if (!PayFor(u, StationBonusPercent, out long c, out long f) || !Ledger.TryMove(id, DebrisLocation.Buffered, DebrisLocation.Recycled))
                {
                    break;
                }

                Station.Buffer.TryRemove(id);
                Station.ProcessBudget -= u;
                units += u;
                credits += c;
                fuel += f;
            }

            if (Station.Buffer.IsEmpty)
            {
                Station.ProcessBudget = 0;
            }

            Station.ProcessedUnits += units;
            Station.RecentRate += (units / dt - Station.RecentRate) * Math.Min(1.0, dt / 5.0);
            if (units > 0)
            {
                StationProcessed?.Invoke(new StationPayout(units, credits, fuel));
                RaiseNewUnlocks();
            }
        }

        // ================================================================ salvage vessel

        private void EnsureVessel()
        {
            long hold = TierValue(Equip.Vessel.HoldByTier, VesselTier);
            if (Vessel == null)
            {
                Vessel = new VesselState { Hold = new Inventory(Math.Max(1, hold)) };
            }

            RefreshVesselHold();
        }

        private void RefreshVesselHold()
        {
            if (Vessel == null)
            {
                return;
            }

            long scale = Vessel.Sector > 0 ? SectorUnitScale(Vessel.Sector) : 1;
            Vessel.Hold.TryRaiseCapacity(Math.Max(1, EquipmentSettings.ScaleUnits(TierValue(Equip.Vessel.HoldByTier, VesselTier), scale)));
        }

        public float VesselRate => Vessel == null || Vessel.Sector < 0 ? 0f : (float)(TierValue(Equip.Vessel.UnitsPerSecondByTier, VesselTier) * SectorUnitScale(Vessel.Sector));

        /// <summary>Seconds the vessel needs to fly to a sector (on the strategic map; aggregated, no piloting).</summary>
        public const double VesselTransitSeconds = 30;

        /// <summary>
        /// Assigns the vessel to an area of an open sector (strategic table). It never works in closed sectors. Its hold
        /// keeps what it has; reassigning to another sector is allowed only with an empty hold (it unloads first).
        /// </summary>
        public EquipmentOutcome TryAssignVessel(int sector, Float3 workCenter)
        {
            if (Vessel == null)
            {
                return EquipmentOutcome.NotOwned;
            }

            if (!IsValidSector(sector) || !IsSectorUnlocked(sector))
            {
                return EquipmentOutcome.SectorLocked;
            }

            if (!workCenter.IsFinite)
            {
                return EquipmentOutcome.InvalidTarget;
            }

            if (Vessel.Sector >= 0 && Vessel.Sector != sector && !Vessel.Hold.IsEmpty)
            {
                return EquipmentOutcome.Busy;
            }

            bool sameSector = Vessel.Sector == sector && Vessel.Status != VesselStatus.Docked;
            DropGatherer(Vessel.Gatherer, ReservationOwner.Vessel);
            Vessel.Sector = sector;
            Vessel.WorkCenter = workCenter;
            Vessel.Gatherer.Sector = sector;
            Vessel.Gatherer.Center = workCenter;
            Vessel.Gatherer.Radius = Equip.Vessel.WorkRadius;
            Vessel.Status = sameSector ? VesselStatus.Working : VesselStatus.Transit;
            Vessel.TransitLeft = sameSector ? 0 : VesselTransitSeconds;
            Vessel.Position = workCenter + new Float3(0f, 55f, 0f); // hovers above its work area, clear of the debris
            RefreshVesselHold();
            return EquipmentOutcome.Ok;
        }

        /// <summary>The default work area of a sector: its centre region (used when the player only picks a sector).</summary>
        public Float3 DefaultWorkCenter(int sector)
        {
            Float3 c = sector > 0 ? GetSectorCenter(sector) : Float3.Zero;
            return c + new Float3(0f, 0f, sector > 0 ? 35f : 30f);
        }

        public EquipmentOutcome RecallVessel()
        {
            if (Vessel == null)
            {
                return EquipmentOutcome.NotOwned;
            }

            if (!Vessel.Hold.IsEmpty)
            {
                return EquipmentOutcome.Busy;
            }

            DropGatherer(Vessel.Gatherer, ReservationOwner.Vessel);
            Vessel.Status = VesselStatus.Docked;
            Vessel.Sector = -1;
            return EquipmentOutcome.Ok;
        }

        private void TickVessel(double dt)
        {
            var v = Vessel;
            if (v == null || v.Status == VesselStatus.Docked)
            {
                return;
            }

            if (v.Status == VesselStatus.Transit)
            {
                v.TransitLeft -= dt;
                if (v.TransitLeft > 0)
                {
                    return;
                }

                v.Status = VesselStatus.Working;
            }

            if (!IsSectorUnlocked(v.Sector))
            {
                return;
            }

            // unload into a station of the same sector whenever there is something to unload
            if (Station != null && Station.Placed && Station.Sector == v.Sector && !v.Hold.IsEmpty)
            {
                double unloadRate = Equip.Vessel.UnloadUnitsPerSecond * SectorUnitScale(v.Sector);
                v.UnloadBudget = Accrue(v.UnloadBudget, unloadRate, dt, v.Hold.UnitsOf(v.Hold.Items[0]));
                while (!v.Hold.IsEmpty)
                {
                    int id = v.Hold.Items[0];
                    long u = v.Hold.UnitsOf(id);
                    if (v.UnloadBudget < u || !Station.Buffer.CanFit(u) || !Ledger.TryMove(id, DebrisLocation.Stored, DebrisLocation.Buffered))
                    {
                        break;
                    }

                    v.Hold.TryRemove(id);
                    Station.Buffer.TryAdd(id, u);
                    v.UnloadBudget -= u;
                }
            }

            long before = v.Hold.ContentUnits;
            TickGatherer(v.Gatherer, v.Hold, VesselRate, dt, StoreKind.Vessel, ReservationOwner.Vessel, 2.5);
            long gained = Math.Max(0, v.Hold.ContentUnits - before);
            v.CollectedUnits += gained;
            bool nothingToTake = v.Gatherer.Built && v.Gatherer.Cursor >= v.Gatherer.Targets.Count && v.Gatherer.Drifting.Count == 0;
            v.IdleSeconds = nothingToTake ? v.IdleSeconds + dt : 0;
            v.RecentRate += (gained / dt - v.RecentRate) * Math.Min(1.0, dt / 5.0);

            // industrial dismantling of wrecks in the work area (their parts then become gatherer targets)
            if (v.Gatherer.Built && v.Gatherer.Drifting.Count == 0 && !v.Hold.IsFull)
            {
                int wreck = NearestWreckWithin(v.Sector, v.WorkCenter, Equip.Vessel.WorkRadius, -1);
                if (wreck >= 0)
                {
                    int point = FirstUncutPoint(wreck);
                    var type = GetWreckType(wreck);
                    double seconds = type != null ? type.CutSeconds / Math.Max(0.01, TierValue(Equip.Vessel.DismantleSpeedByTier, VesselTier)) : 1;
                    v.DismantleProgress += dt / Math.Max(0.05, seconds);
                    if (v.DismantleProgress >= 1)
                    {
                        v.DismantleProgress = 0;
                        CutPointInternal(wreck, point);
                    }
                }
            }

            if (v.Hold.IsFull)
            {
                v.Status = VesselStatus.HoldFull;
            }
            else if ((v.Gatherer.Exhausted || v.IdleSeconds >= VesselIdleBeforeHop) && NearestWreckWithin(v.Sector, v.WorkCenter, Equip.Vessel.WorkRadius, -1) < 0)
            {
                // (M18: "nothing free to take for a while" counts too: parts of a wreck whose centre is outside the
                // area, or pieces held by other owners, used to keep the area "not exhausted" forever)
                // M18 (economy audit: the vessel gave 12–16 % of its nominal rate because it emptied its 70 m area in
                // minutes and then idled): it moves on by itself to the nearest cluster of the same sector that still
                // holds debris. The flight costs real time; the sector and the station stay the same.
                if (TryRelocateVessel(v))
                {
                    return;
                }

                v.Status = v.Hold.IsEmpty ? VesselStatus.AreaClean : VesselStatus.Unloading;
            }
            else
            {
                v.Status = VesselStatus.Working;
            }
        }

        /// <summary>Speed of the vessel's short hop between clusters of one sector, m/s (flight time = distance / speed).</summary>
        public const double VesselHopSpeed = 25;

        /// <summary>Seconds with nothing free to take before the vessel moves on to the next cluster.</summary>
        public const double VesselIdleBeforeHop = 20;

        private readonly List<(int chunk, float d2)> _hopCandidates = new List<(int, float)>();

        /// <summary>
        /// M18: picks the nearest chunk of the vessel's sector (outside its exhausted area) that still holds free debris,
        /// and sends the vessel there (Transit for distance / <see cref="VesselHopSpeed"/>, at least 5 s). Wrecks still
        /// standing in reach keep it where it is (it dismantles them first). False = nothing left anywhere in reach of
        /// the search, the vessel then reports the area clean as before.
        /// </summary>
        private bool TryRelocateVessel(VesselState v)
        {
            if (v.Sector <= 0 || !IsValidSector(v.Sector))
            {
                return false; // the landing zone has no cluster layout; the player places the vessel there by hand
            }

            var layout = _layouts[v.Sector];
            _hopCandidates.Clear();
            float exhausted = Equip.Vessel.WorkRadius * 0.8f;
            for (int c = 0; c < layout.ChunkCount; c++)
            {
                float d2 = (layout.ChunkCenter(c) - v.WorkCenter).SqrMagnitude;
                if (d2 > exhausted * exhausted)
                {
                    _hopCandidates.Add((c, d2));
                }
            }

            _hopCandidates.Sort((a, b) => a.d2.CompareTo(b.d2));
            int checkedChunks = 0;
            foreach (var (chunk, d2) in _hopCandidates)
            {
                if (++checkedChunks > 600)
                {
                    break; // bounded work per call; a far-flung last piece is left to the player
                }

                foreach (var spawn in layout.GenerateChunk(chunk))
                {
                    if (Ledger.GetLocation(spawn.Id) == DebrisLocation.World && !IsReservedByOther(spawn.Id, ReservationOwner.Vessel))
                    {
                        var target = layout.ChunkCenter(chunk);
                        DropGatherer(v.Gatherer, ReservationOwner.Vessel);
                        v.WorkCenter = target;
                        v.Gatherer.Center = target;
                        v.Position = target + new Float3(0f, 55f, 0f);
                        v.Status = VesselStatus.Transit;
                        v.TransitLeft = Math.Max(5.0, Math.Sqrt(d2) / VesselHopSpeed);
                        v.Relocations++;
                        v.IdleSeconds = 0;
                        return true;
                    }
                }
            }

            return false;
        }

        // ================================================================ wrecks for machines

        /// <summary>Cuts one attachment point through (machines: dismantler drones, the vessel). Same rules as the cutter.</summary>
        private bool CutPointInternal(int wreckId, int point)
        {
            if (!IsValidWreck(wreckId) || point < 0 || point >= _wrecks[wreckId].PointCount || IsPointCut(wreckId, point)
                || !IsSectorUnlocked(_wrecks[wreckId].SectorIndex))
            {
                return false;
            }

            _cutProgress.Remove(ProgressKey(wreckId, point));
            var wreck = _wrecks[wreckId];
            _cutMasks[wreckId] |= 1 << point;
            var released = new List<int> { wreck.PartChunkId(point) };
            bool destroyed = _cutMasks[wreckId] == wreck.FullMask;
            if (destroyed)
            {
                released.Add(wreck.CoreChunkId);
            }

            foreach (int id in released)
            {
                Ledger.TryMove(id, DebrisLocation.Attached, DebrisLocation.World);
            }

            WreckPartCut?.Invoke(new WreckCutResult(wreckId, point, released, destroyed));
            if (destroyed)
            {
                ReleaseWreckComponents(wreckId); // research components go to the ship's storage, never lost
            }

            InvalidateDroneTargets();
            return true;
        }

        private int FirstUncutPoint(int wreckId)
        {
            var w = _wrecks[wreckId];
            for (int p = 0; p < w.PointCount; p++)
            {
                if (!IsPointCut(wreckId, p))
                {
                    return p;
                }
            }

            return -1;
        }

        private int NearestWreckWithin(int sector, Float3 center, float radius, int excludeBusy)
        {
            int best = -1;
            float bestD2 = radius * radius;
            for (int w = 0; w < _wrecks.Length; w++)
            {
                if (_wrecks[w].SectorIndex != sector || IsWreckDestroyed(w) || w == excludeBusy || IsWreckClaimed(w))
                {
                    continue;
                }

                float d2 = (_wrecks[w].Position - center).SqrMagnitude;
                if (d2 <= bestD2)
                {
                    bestD2 = d2;
                    best = w;
                }
            }

            return best;
        }

        private bool IsWreckClaimed(int wreckId)
        {
            foreach (var d in _dismantlers)
            {
                if (d.Phase != DismantlerPhase.Idle && d.WreckId == wreckId)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>World position of an attachment point (same math as the view).</summary>
        public Float3 AttachmentPointPosition(int wreckId, int point)
        {
            var w = _wrecks[wreckId];
            var type = GetWreckType(wreckId);
            return w.Position + WreckFieldGenerator.RotateYaw(WreckFieldGenerator.AttachmentLocal(type, point), w.YawDegrees);
        }

        // ================================================================ hauler drones

        public long HaulerCapacityLanding => TierValue(Equip.DroneRoles.HaulerCapacityByTier, Math.Max(1, DroneTier));
        public float HaulerSpeed => TierValue(Equip.DroneRoles.HaulerSpeedByTier, Math.Max(1, DroneTier));

        public IReadOnlyList<HaulerState> Haulers => _haulers;

        private void SetHaulerCount(int count)
        {
            count = Math.Max(0, Math.Min(count, 16));
            if (count == _haulers.Length)
            {
                return;
            }

            var resized = new HaulerState[count];
            for (int i = 0; i < count; i++)
            {
                resized[i] = i < _haulers.Length ? _haulers[i] : new HaulerState { Cargo = new List<int>() };
            }

            _haulers = resized;
            HaulerCount = count;
        }

        /// <summary>Strategic choice of the automation screen: which sector the haulers serve (-1 = follow the capsule).</summary>
        public EquipmentOutcome TryAssignHaulers(int sector, bool fullestFirst)
        {
            if (HaulerCount <= 0)
            {
                return EquipmentOutcome.NotOwned;
            }

            if (sector >= 0 && (!IsValidSector(sector) || !IsSectorUnlocked(sector)))
            {
                return EquipmentOutcome.SectorLocked;
            }

            HaulerSector = sector;
            HaulersFullestFirst = fullestFirst;
            return EquipmentOutcome.Ok;
        }

        public EquipmentOutcome TryAssignDismantlers(int sector)
        {
            if (DismantlerCount <= 0)
            {
                return EquipmentOutcome.NotOwned;
            }

            if (sector >= 0 && (!IsValidSector(sector) || !IsSectorUnlocked(sector)))
            {
                return EquipmentOutcome.SectorLocked;
            }

            DismantlerSector = sector;
            return EquipmentOutcome.Ok;
        }

        /// <summary>The sector the haulers work in now, or -1 when they have nowhere to work.</summary>
        public int HaulerWorkSector
        {
            get
            {
                int s = HaulerSector >= 0 ? HaulerSector : (CapsuleLocation == CapsuleLocation.DebrisField ? CapsuleSector : -1);
                return s >= 0 && IsSectorUnlocked(s) ? s : -1;
            }
        }

        /// <summary>Where the haulers deliver in a sector: the station if it is there, otherwise the parked capsule; null = nowhere.</summary>
        private bool TryHaulerDestination(int sector, bool capsuleParked, out Float3 at, out bool station)
        {
            if (Station != null && Station.Placed && Station.Sector == sector)
            {
                at = Station.Position;
                station = true;
                return true;
            }

            station = false;
            if (capsuleParked && CapsuleLocation == CapsuleLocation.DebrisField && CapsuleSector == sector)
            {
                at = DroneHome;
                return true;
            }

            at = Float3.Zero;
            return false;
        }

        private Inventory StoreOf(StoreKind kind, int index)
        {
            switch (kind)
            {
                case StoreKind.Beacon: return index >= 0 && index < _beacons.Count ? _beacons[index].Store : null;
                case StoreKind.Container: return Container != null && Container.Place == ContainerPlace.InSpace && !Container.Feeding ? Container.Hold : null;
                case StoreKind.Vessel: return Vessel != null ? Vessel.Hold : null;
                default: return null;
            }
        }

        private Float3 StorePosition(StoreKind kind, int index)
        {
            switch (kind)
            {
                case StoreKind.Beacon: return _beacons[index].Position;
                case StoreKind.Container: return Container.Position;
                default: return Vessel.Position;
            }
        }

        private bool IsStoreClaimed(StoreKind kind, int index, int except)
        {
            for (int i = 0; i < _haulers.Length; i++)
            {
                if (i != except && (_haulers[i].Phase == HaulerPhase.ToSource || _haulers[i].Phase == HaulerPhase.Loading)
                    && _haulers[i].SourceKind == kind && _haulers[i].SourceIndex == index)
                {
                    return true;
                }
            }

            return false;
        }

        private bool PickHaulerSource(int sector, Float3 from, int self, out StoreKind kind, out int index)
        {
            var bestKind = StoreKind.None;
            int bestIndex = -1;
            double best = double.MinValue;
            void Consider(StoreKind k, int i, Inventory store, Float3 at)
            {
                if (store == null || store.IsEmpty || IsStoreClaimed(k, i, self))
                {
                    return;
                }

                double score = HaulersFullestFirst ? store.Fill * 1000 - (at - from).Magnitude * 0.001 : -(at - from).Magnitude;
                if (score > best)
                {
                    best = score;
                    bestKind = k;
                    bestIndex = i;
                }
            }

            for (int i = 0; i < _beacons.Count; i++)
            {
                if (_beacons[i].Sector == sector)
                {
                    Consider(StoreKind.Beacon, i, _beacons[i].Store, _beacons[i].Position);
                }
            }

            if (Container != null && Container.Place == ContainerPlace.InSpace && Container.Sector == sector)
            {
                Consider(StoreKind.Container, 0, StoreOf(StoreKind.Container, 0), Container.Position);
            }

            if (Vessel != null && Vessel.Sector == sector && Vessel.Status != VesselStatus.Transit && Vessel.Status != VesselStatus.Docked)
            {
                bool vesselHasOwnStation = Station != null && Station.Placed && Station.Sector == sector;
                if (!vesselHasOwnStation || Vessel.Hold.Fill > 0.5)
                {
                    Consider(StoreKind.Vessel, 0, Vessel.Hold, Vessel.Position);
                }
            }

            kind = bestKind;
            index = bestIndex;
            return kind != StoreKind.None;
        }

        private void TickHaulers(double dt, bool capsuleParked)
        {
            if (_haulers.Length == 0)
            {
                return;
            }

            int sector = HaulerWorkSector;
            for (int i = 0; i < _haulers.Length; i++)
            {
                ref var h = ref _haulers[i];
                h.Cargo = h.Cargo ?? new List<int>();
                Float3 destAt = Float3.Zero;
                bool toStation = false;
                bool hasDest = sector >= 0 && TryHaulerDestination(sector, capsuleParked, out destAt, out toStation);

                switch (h.Phase)
                {
                    case HaulerPhase.Idle:
                        if (!hasDest)
                        {
                            break;
                        }

                        Float3 here = h.To.IsFinite && (h.To.SqrMagnitude > 0) ? h.To : destAt;
                        if (PickHaulerSource(sector, here, i, out var kind, out int index))
                        {
                            h.SourceKind = kind;
                            h.SourceIndex = index;
                            h.From = here;
                            h.To = StorePosition(kind, index);
                            h.Elapsed = 0;
                            h.Duration = Math.Max(0.5, (h.To - h.From).Magnitude / Math.Max(0.1f, HaulerSpeed));
                            h.Phase = HaulerPhase.ToSource;
                        }

                        break;
                    case HaulerPhase.ToSource:
                        h.Elapsed += dt;
                        if (h.Elapsed >= h.Duration)
                        {
                            h.Phase = HaulerPhase.Loading;
                            h.Elapsed = 0;
                            h.Duration = Equip.DroneRoles.HaulerDockSeconds;
                        }

                        break;
                    case HaulerPhase.Loading:
                        h.Elapsed += dt;
                        if (h.Elapsed < h.Duration)
                        {
                            break;
                        }

                        var store = StoreOf(h.SourceKind, h.SourceIndex);
                        if (store != null)
                        {
                            long cap = EquipmentSettings.ScaleUnits(HaulerCapacityLanding, SectorUnitScale(sector >= 0 ? sector : 0));
                            foreach (int id in new List<int>(store.Items))
                            {
                                long u = store.UnitsOf(id);
                                if (h.CargoUnits + u > cap && h.Cargo.Count > 0)
                                {
                                    break;
                                }

                                if (Ledger.TryMove(id, DebrisLocation.Stored, DebrisLocation.Hauled))
                                {
                                    store.TryRemove(id);
                                    h.Cargo.Add(id);
                                    h.CargoUnits += u;
                                }
                            }
                        }

                        h.From = h.To;
                        if (!hasDest)
                        {
                            h.To = h.From; // stays put with its cargo until there is somewhere to deliver
                            h.Phase = HaulerPhase.Waiting;
                            break;
                        }

                        h.To = destAt;
                        h.Elapsed = 0;
                        h.Duration = Math.Max(0.5, (h.To - h.From).Magnitude / Math.Max(0.1f, HaulerSpeed));
                        h.Phase = h.Cargo.Count > 0 ? HaulerPhase.ToDestination : HaulerPhase.Idle;
                        break;
                    case HaulerPhase.ToDestination:
                        h.Elapsed += dt;
                        if (h.Elapsed >= h.Duration)
                        {
                            h.Phase = HaulerPhase.Unloading;
                            h.Elapsed = 0;
                            h.Duration = Equip.DroneRoles.HaulerDockSeconds;
                        }

                        break;
                    case HaulerPhase.Waiting:
                    case HaulerPhase.Unloading:
                        h.Elapsed += dt;
                        if (h.Phase == HaulerPhase.Unloading && h.Elapsed < h.Duration)
                        {
                            break;
                        }

                        if (!hasDest)
                        {
                            h.Phase = HaulerPhase.Waiting;
                            break;
                        }

                        if (h.Phase == HaulerPhase.Waiting && (h.To - destAt).SqrMagnitude > 1f)
                        {
                            // the destination appeared or moved: fly there
                            h.From = h.To;
                            h.To = destAt;
                            h.Elapsed = 0;
                            h.Duration = Math.Max(0.5, (h.To - h.From).Magnitude / Math.Max(0.1f, HaulerSpeed));
                            h.Phase = HaulerPhase.ToDestination;
                            break;
                        }

                        UnloadHauler(ref h, toStation);
                        h.Phase = h.Cargo.Count == 0 ? HaulerPhase.Idle : HaulerPhase.Waiting; // a full buffer makes it wait
                        break;
                }
            }
        }

        private void UnloadHauler(ref HaulerState h, bool toStation)
        {
            for (int k = h.Cargo.Count - 1; k >= 0; k--)
            {
                int id = h.Cargo[k];
                long u = Ledger.GetUnits(id);
                if (toStation)
                {
                    if (!Station.Buffer.CanFit(u) || !Ledger.TryMove(id, DebrisLocation.Hauled, DebrisLocation.Buffered))
                    {
                        continue;
                    }

                    Station.Buffer.TryAdd(id, u);
                }
                else
                {
                    if (!PayFor(u, 0, out long c, out long f) || !Ledger.TryMove(id, DebrisLocation.Hauled, DebrisLocation.Recycled))
                    {
                        continue;
                    }

                    DebrisRecycled?.Invoke(new RecycleResult(true, 1, u, c, f, null));
                }

                h.Cargo.RemoveAt(k);
                h.CargoUnits -= u;
            }

            if (!toStation)
            {
                RaiseNewUnlocks();
            }
        }

        /// <summary>Haulers carrying cargo when the save is written put it back where it came from (the store or the world).</summary>
        private void ReturnHaulerCargo()
        {
            for (int i = 0; i < _haulers.Length; i++)
            {
                ref var h = ref _haulers[i];
                if (h.Cargo == null)
                {
                    continue;
                }

                foreach (int id in h.Cargo)
                {
                    Ledger.TryMove(id, DebrisLocation.Hauled, DebrisLocation.World);
                }

                h.Cargo.Clear();
                h.CargoUnits = 0;
                h.Phase = HaulerPhase.Idle;
            }

            PiecesReturnedToWorld();
        }

        // ================================================================ dismantler drones

        public IReadOnlyList<DismantlerState> Dismantlers => _dismantlers;

        public float DismantlerSpeed => TierValue(Equip.DroneRoles.DismantlerSpeedByTier, Math.Max(1, DroneTier));
        public float DismantlerCutSpeed => TierValue(Equip.DroneRoles.DismantlerCutSpeedByTier, Math.Max(1, DroneTier));

        private void SetDismantlerCount(int count)
        {
            count = Math.Max(0, Math.Min(count, 8));
            if (count == _dismantlers.Length)
            {
                return;
            }

            var resized = new DismantlerState[count];
            for (int i = 0; i < count; i++)
            {
                resized[i] = i < _dismantlers.Length ? _dismantlers[i] : new DismantlerState { WreckId = -1 };
            }

            _dismantlers = resized;
            DismantlerCount = count;
        }

        public int DismantlerWorkSector
        {
            get
            {
                int s = DismantlerSector >= 0 ? DismantlerSector : (CapsuleLocation == CapsuleLocation.DebrisField ? CapsuleSector : -1);
                return s >= 0 && IsSectorUnlocked(s) ? s : -1;
            }
        }

        private bool TryDismantlerBase(int sector, bool capsuleParked, out Float3 at)
        {
            if (Station != null && Station.Placed && Station.Sector == sector)
            {
                at = Station.Position;
                return true;
            }

            if (capsuleParked && CapsuleLocation == CapsuleLocation.DebrisField && CapsuleSector == sector)
            {
                at = DroneHome;
                return true;
            }

            at = Float3.Zero;
            return false;
        }

        private void TickDismantlers(double dt, bool capsuleParked)
        {
            if (_dismantlers.Length == 0)
            {
                return;
            }

            int sector = DismantlerWorkSector;
            Float3 baseAt = Float3.Zero;
            bool hasBase = sector >= 0 && TryDismantlerBase(sector, capsuleParked, out baseAt);

            for (int i = 0; i < _dismantlers.Length; i++)
            {
                ref var d = ref _dismantlers[i];
                if (!hasBase)
                {
                    d.Phase = DismantlerPhase.Idle;
                    d.WreckId = -1;
                    continue;
                }

                switch (d.Phase)
                {
                    case DismantlerPhase.Idle:
                    {
                        int wreck = NearestWreckWithin(sector, baseAt, Equip.DroneRoles.DismantlerRange, -1);
                        if (wreck < 0)
                        {
                            break;
                        }

                        d.WreckId = wreck;
                        d.Point = FirstUncutPoint(wreck);
                        d.From = d.To.SqrMagnitude > 0 ? d.To : baseAt;
                        d.To = AttachmentPointPosition(wreck, d.Point);
                        d.Elapsed = 0;
                        d.Duration = Math.Max(0.5, (d.To - d.From).Magnitude / Math.Max(0.1f, DismantlerSpeed));
                        d.Phase = DismantlerPhase.Flying;
                        break;
                    }

                    case DismantlerPhase.Flying:
                        d.Elapsed += dt;
                        if (d.Elapsed >= d.Duration)
                        {
                            d.Phase = DismantlerPhase.Cutting;
                        }

                        break;
                    case DismantlerPhase.Cutting:
                    {
                        if (!IsValidWreck(d.WreckId) || IsPointCut(d.WreckId, d.Point))
                        {
                            NextPointOrIdle(ref d);
                            break;
                        }

                        var type = GetWreckType(d.WreckId);
                        double seconds = type.CutSeconds / Math.Max(0.01, DismantlerCutSpeed);
                        int key = ProgressKey(d.WreckId, d.Point);
                        _cutProgress.TryGetValue(key, out double p);
                        p += dt / Math.Max(0.05, seconds);
                        if (p < 1.0)
                        {
                            _cutProgress[key] = p;
                            break;
                        }

                        CutPointInternal(d.WreckId, d.Point);
                        NextPointOrIdle(ref d);
                        break;
                    }
                }
            }
        }

        private void NextPointOrIdle(ref DismantlerState d)
        {
            if (IsValidWreck(d.WreckId) && !IsWreckDestroyed(d.WreckId))
            {
                d.Point = FirstUncutPoint(d.WreckId);
                d.From = d.To;
                d.To = AttachmentPointPosition(d.WreckId, d.Point);
                d.Elapsed = 0;
                d.Duration = Math.Max(0.3, (d.To - d.From).Magnitude / Math.Max(0.1f, DismantlerSpeed));
                d.Phase = DismantlerPhase.Flying;
                return;
            }

            d.Phase = DismantlerPhase.Idle;
            d.WreckId = -1;
        }

        // ================================================================ logistics problems (automation screen)

        /// <summary>Short machine-readable problems for the automation screen ("beacon_full:2", "no_destination", …).</summary>
        public List<string> LogisticsProblems()
        {
            var list = new List<string>();
            for (int i = 0; i < _beacons.Count; i++)
            {
                if (_beacons[i].Store.IsFull)
                {
                    list.Add("beacon_full:" + i);
                }
            }

            if (HaulerCount > 0 && HaulerWorkSector < 0)
            {
                list.Add("haulers_no_sector");
            }
            else if (HaulerCount > 0 && !TryHaulerDestination(HaulerWorkSector, true, out _, out _))
            {
                list.Add("haulers_no_destination");
            }

            if (Station != null && !Station.Placed)
            {
                list.Add("station_not_placed");
            }
            else if (Station != null && Station.Buffer.IsFull)
            {
                list.Add("station_buffer_full");
            }

            if (Vessel != null)
            {
                if (Vessel.Status == VesselStatus.Docked)
                {
                    list.Add("vessel_idle");
                }
                else if (Vessel.Status == VesselStatus.HoldFull)
                {
                    list.Add("vessel_full");
                }
                else if (Vessel.Status == VesselStatus.AreaClean)
                {
                    list.Add("vessel_area_clean");
                }
            }

            if (DismantlerCount > 0 && DismantlerWorkSector < 0)
            {
                list.Add("dismantlers_no_sector");
            }

            return list;
        }
    }
}
