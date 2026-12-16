using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>Result of one step of the shredder.</summary>
    public enum ShredOutcome
    {
        Shredding = 0,
        Done = 1,
        NoShredder = 2,
        ToolNotSelected = 3,
        InvalidTarget = 4,
        TooSmall = 5,
        NoSpace = 6,
        SectorLocked = 7,
    }

    /// <summary>
    /// M13 hand tools and personal equipment: tiers, the loadout, pieces held by tools in flight (Captured), routing of
    /// collected debris into a towed container, the compactor and the shredder. All rules are here; the Unity layer does
    /// physics, aiming and effects and asks the session for every state change, so the ledger stays the only truth.
    /// </summary>
    public sealed partial class GameSession
    {
        private static readonly EquipmentSettings FallbackEquipment = EquipmentSettings.CreateDefaults();

        private ToolKind[] _loadout = new ToolKind[0];
        private readonly Dictionary<int, ReservationOwner> _reservations = new Dictionary<int, ReservationOwner>();
        private readonly HashSet<int> _captured = new HashSet<int>();
        private readonly Dictionary<int, double> _shredProgress = new Dictionary<int, double>();
        private double _compactBudget;
        private double _compactNeed;

        /// <summary>The equipment block of the balance (an older config without one gets the defaults; owning still needs the upgrades).</summary>
        public EquipmentSettings Equip => _balance.Equipment != null && !_balance.Equipment.IsEmpty ? _balance.Equipment : FallbackEquipment;

        public int WinchTier { get; private set; }
        public int GravityTier { get; private set; }
        public int NetTier { get; private set; }
        public int ShredderTier { get; private set; }
        public int ContainerTier { get; private set; }
        public int CompactorTier { get; private set; }
        public int BeaconCount { get; private set; }
        public int BeaconTier { get; private set; }
        public int HaulerCount { get; private set; }
        public int DismantlerCount { get; private set; }
        public int StationTier { get; private set; }
        public int VesselTier { get; private set; }

        /// <summary>The towed container, or null before it is bought.</summary>
        public CargoContainerState Container { get; private set; }

        /// <summary>Raised when the shredder finished a piece (id).</summary>
        public event Action<int> PieceShredded;

        /// <summary>Raised when a piece went into an equipment store (id, store).</summary>
        public event Action<int, StoreKind> PieceStored;

        // ---------------------------------------------------------------- tiers

        public int ToolTier(ToolKind tool)
        {
            switch (tool)
            {
                case ToolKind.Hands: return 1;
                case ToolKind.Magnet: return MagnetTier;
                case ToolKind.Cutter: return CutterTier;
                case ToolKind.Winch: return WinchTier;
                case ToolKind.GravityCollector: return GravityTier;
                case ToolKind.CaptureNet: return NetTier;
                case ToolKind.Shredder: return ShredderTier;
                default: return 0;
            }
        }

        public ToolDefinition ToolDef(ToolKind tool) => Equip.FindTool(tool);

        /// <summary>Cooldown of one use of the tool at its owned tier, seconds.</summary>
        public float ToolCooldown(ToolKind tool) => TierValue(ToolDef(tool)?.CooldownSecondsByTier, ToolTier(tool));

        public float ToolChargeSeconds(ToolKind tool) => TierValue(ToolDef(tool)?.ChargeSecondsByTier, ToolTier(tool));

        private static long TierValue(long[] values, int tier)
            => tier <= 0 || values == null || values.Length == 0 ? 0 : values[Math.Min(tier, values.Length) - 1];

        private static int TierValue(int[] values, int tier)
            => tier <= 0 || values == null || values.Length == 0 ? 0 : values[Math.Min(tier, values.Length) - 1];

        private void ApplyEquipmentEffect(UpgradeDefinition def)
        {
            int v = (int)Math.Min(def.EffectValue, int.MaxValue);
            switch (def.Effect)
            {
                case UpgradeEffectKind.WinchTier: WinchTier = Math.Max(WinchTier, v); AutoLoadout(ToolKind.Winch); break;
                case UpgradeEffectKind.GravityTier: GravityTier = Math.Max(GravityTier, v); AutoLoadout(ToolKind.GravityCollector); break;
                case UpgradeEffectKind.NetTier: NetTier = Math.Max(NetTier, v); AutoLoadout(ToolKind.CaptureNet); break;
                case UpgradeEffectKind.ShredderTier: ShredderTier = Math.Max(ShredderTier, v); AutoLoadout(ToolKind.Shredder); break;
                case UpgradeEffectKind.ContainerTier:
                    ContainerTier = Math.Max(ContainerTier, v);
                    EnsureContainer();
                    break;
                case UpgradeEffectKind.CompactorTier: CompactorTier = Math.Max(CompactorTier, v); break;
                case UpgradeEffectKind.BeaconCount: BeaconCount = Math.Max(BeaconCount, v); break;
                case UpgradeEffectKind.BeaconTier: BeaconTier = Math.Max(BeaconTier, v); RefreshBeaconCapacity(); break;
                case UpgradeEffectKind.HaulerDroneCount: SetHaulerCount(Math.Max(HaulerCount, v)); break;
                case UpgradeEffectKind.DismantlerDroneCount: SetDismantlerCount(Math.Max(DismantlerCount, v)); break;
                case UpgradeEffectKind.StationTier: StationTier = Math.Max(StationTier, v); EnsureStation(); break;
                case UpgradeEffectKind.VesselTier: VesselTier = Math.Max(VesselTier, v); EnsureVessel(); break;
            }
        }

        // ---------------------------------------------------------------- loadout (M13.11)

        /// <summary>The tools in the loadout slots (keys 2..). <see cref="ToolKind.Hands"/> = an empty slot.</summary>
        public IReadOnlyList<ToolKind> Loadout
        {
            get
            {
                EnsureLoadoutSize();
                return _loadout;
            }
        }

        /// <summary>Hotbar keys: 1 = hands, then one per loadout slot.</summary>
        public int HotbarSize => 1 + Math.Max(1, Math.Min(3, Equip.LoadoutSlots));

        /// <summary>The tool on a hotbar key (1-based). An empty slot or a bad key gives the hands.</summary>
        public ToolKind HotbarTool(int key)
        {
            EnsureLoadoutSize();
            return key >= 2 && key - 2 < _loadout.Length ? _loadout[key - 2] : ToolKind.Hands;
        }

        public bool IsInLoadout(ToolKind tool)
        {
            if (tool == ToolKind.Hands)
            {
                return true;
            }

            EnsureLoadoutSize();
            return Array.IndexOf(_loadout, tool) >= 0;
        }

        /// <summary>The loadout can only be changed aboard the mother ship (before a sortie).</summary>
        public bool CanChangeLoadout => CapsuleLocation == CapsuleLocation.MotherShip;

        /// <summary>
        /// Puts a tool into a loadout slot (0-based) at the ship's equipment terminal. A tool already in another slot moves.
        /// <see cref="ToolKind.Hands"/> empties the slot. Never blocks the player: the hands stay on key 1.
        /// </summary>
        public EquipmentOutcome TrySetLoadoutSlot(int slot, ToolKind tool)
        {
            EnsureLoadoutSize();
            if (slot < 0 || slot >= _loadout.Length || !Enum.IsDefined(typeof(ToolKind), tool))
            {
                return EquipmentOutcome.InvalidTarget;
            }

            if (!CanChangeLoadout)
            {
                return EquipmentOutcome.NotAtShip;
            }

            if (tool != ToolKind.Hands && !OwnsTool(tool))
            {
                return EquipmentOutcome.NotOwned;
            }

            for (int i = 0; i < _loadout.Length; i++)
            {
                if (i != slot && _loadout[i] == tool && tool != ToolKind.Hands)
                {
                    _loadout[i] = _loadout[slot];
                }
            }

            _loadout[slot] = tool;
            if (!IsInLoadout(SelectedTool))
            {
                TrySelectTool(ToolKind.Hands);
            }

            return EquipmentOutcome.Ok;
        }

        private void EnsureLoadoutSize()
        {
            int n = Math.Max(1, Math.Min(3, Equip.LoadoutSlots));
            if (_loadout.Length == n)
            {
                return;
            }

            var resized = new ToolKind[n];
            for (int i = 0; i < n; i++)
            {
                resized[i] = i < _loadout.Length ? _loadout[i] : ToolKind.Hands;
            }

            _loadout = resized;
        }

        /// <summary>A newly bought tool goes into a free slot by itself (it can be rearranged at the terminal).</summary>
        private void AutoLoadout(ToolKind tool)
        {
            EnsureLoadoutSize();
            if (IsInLoadout(tool))
            {
                return;
            }

            // the magnet and the cutter keep their historic keys 2 and 3 when those slots are free
            int preferred = PreferredSlot(tool);
            if (preferred >= 0 && preferred < _loadout.Length && _loadout[preferred] == ToolKind.Hands)
            {
                _loadout[preferred] = tool;
                return;
            }

            for (int i = 0; i < _loadout.Length; i++)
            {
                if (_loadout[i] == ToolKind.Hands && PreferredSlotIsReserved(i))
                {
                    continue; // keep key 2 / 3 free for the magnet / cutter not bought yet
                }

                if (_loadout[i] == ToolKind.Hands)
                {
                    _loadout[i] = tool;
                    return;
                }
            }

            for (int i = 0; i < _loadout.Length; i++)
            {
                if (_loadout[i] == ToolKind.Hands)
                {
                    _loadout[i] = tool;
                    return;
                }
            }
        }

        /// <summary>Historic key of a tool (slot index): magnet → key 2, cutter → key 3; -1 = none.</summary>
        public static int PreferredSlot(ToolKind tool) => tool == ToolKind.Magnet ? 0 : tool == ToolKind.Cutter ? 1 : -1;

        /// <summary>The tool whose historic key a slot is (key 2 = magnet, key 3 = cutter), or the hands.</summary>
        public static ToolKind DefaultToolOfSlot(int slot) => slot == 0 ? ToolKind.Magnet : slot == 1 ? ToolKind.Cutter : ToolKind.Hands;

        private bool PreferredSlotIsReserved(int slot)
        {
            var t = DefaultToolOfSlot(slot);
            return t != ToolKind.Hands && !OwnsTool(t);
        }

        /// <summary>Restores a saved loadout; unknown or unowned tools leave the slot empty.</summary>
        private void RestoreLoadout(IList<string> ids)
        {
            EnsureLoadoutSize();
            for (int i = 0; i < _loadout.Length; i++)
            {
                _loadout[i] = ToolKind.Hands;
            }

            if (ids == null || ids.Count == 0)
            {
                // a save from before M13: the magnet and the cutter keep their keys 2 and 3
                if (MagnetTier > 0)
                {
                    AutoLoadout(ToolKind.Magnet);
                }

                if (CutterTier > 0)
                {
                    AutoLoadout(ToolKind.Cutter);
                }

                return;
            }

            for (int i = 0; i < ids.Count && i < _loadout.Length; i++)
            {
                if (ToolIds.TryParse(ids[i], out var kind) && kind != ToolKind.Hands && OwnsTool(kind) && !IsInLoadout(kind))
                {
                    _loadout[i] = kind;
                }
            }
        }

        private List<string> LoadoutForSave()
        {
            EnsureLoadoutSize();
            var list = new List<string>();
            foreach (var k in _loadout)
            {
                list.Add(ToolIds.Of(k));
            }

            return list;
        }

        /// <summary>
        /// Strategic table hint (M13.11): three tools that suit a sector, from what it holds. Large wrecks → the cutter
        /// (and the shredder for their parts); heavy junk → the winch; dense chunks → the gravity collector and the net;
        /// the magnet always fits. Purely advice: any loadout can fly anywhere and come back.
        /// </summary>
        public List<ToolKind> RecommendedTools(int sector)
        {
            var scores = new Dictionary<ToolKind, int> { [ToolKind.Magnet] = 2 };
            void Add(ToolKind k, int v) => scores[k] = (scores.TryGetValue(k, out int x) ? x : 0) + v;
            var (first, count) = GetSectorWrecks(sector);
            if (count > 0)
            {
                Add(ToolKind.Cutter, 4);
                Add(ToolKind.Shredder, 2);
            }

            var layout = GetSectorLayout(sector);
            int perChunk = layout != null ? layout.PiecesPerChunk : 0;
            if (sector == 0 || perChunk >= 15)
            {
                Add(ToolKind.GravityCollector, 3);
                Add(ToolKind.CaptureNet, 2);
            }

            bool heavy = false;
            if (layout != null)
            {
                foreach (long u in layout.SlotUnits)
                {
                    heavy |= u / Math.Max(1, layout.Definition.UnitMultiplier) >= Equip.Winch.MinTargetUnits;
                }
            }

            if (heavy)
            {
                Add(ToolKind.Winch, 3);
                Add(ToolKind.CaptureNet, 1);
            }

            var list = new List<ToolKind>(scores.Keys);
            list.Sort((a, b) => scores[b] != scores[a] ? scores[b].CompareTo(scores[a]) : ((int)a).CompareTo((int)b));
            if (list.Count > 3)
            {
                list.RemoveRange(3, list.Count - 3);
            }

            return list;
        }

        // ---------------------------------------------------------------- scale and reservations

        /// <summary>Unit multiplier of the sector a piece belongs to (landing zone = 1).</summary>
        public long UnitScaleOf(int debrisId)
        {
            int sector = Ledger.IsValidId(debrisId) ? Ledger.GroupOf(debrisId) : 0;
            return SectorUnitScale(sector);
        }

        public long SectorUnitScale(int sector) => sector > 0 && sector < _layouts.Length ? Math.Max(1, _layouts[sector].Definition.UnitMultiplier) : 1;

        /// <summary>A piece's units in landing-zone terms (a satellite-belt bolt is 1, not 100): what tool limits compare against.</summary>
        public long LandingUnitsOf(int debrisId)
        {
            long u = Ledger.GetUnits(debrisId);
            long s = UnitScaleOf(debrisId);
            return Math.Max(1, (u + s - 1) / s);
        }

        /// <summary>Claims a free piece for an owner. Fails if someone else has it or it is not floating free.</summary>
        public bool TryReserve(int id, ReservationOwner owner)
        {
            if (!Ledger.IsValidId(id) || Ledger.GetLocation(id) != DebrisLocation.World)
            {
                return false;
            }

            if (_reservations.TryGetValue(id, out var current) && current != owner)
            {
                return false;
            }

            _reservations[id] = owner;
            return true;
        }

        /// <summary>
        /// M15.2 (review backlog): a NEW claim by automation (a drone, a beacon, the vessel). Unlike <see cref="TryReserve"/>
        /// it also fails when another unit of the same kind already holds the piece, so two drones or two overlapping beacons
        /// never fly for the same piece (no duplicates were possible before, but trips were wasted).
        /// </summary>
        public bool TryClaim(int id, ReservationOwner owner)
        {
            return !_reservations.ContainsKey(id) && TryReserve(id, owner);
        }

        public void Unreserve(int id, ReservationOwner owner)
        {
            if (_reservations.TryGetValue(id, out var current) && current == owner)
            {
                _reservations.Remove(id);
            }
        }

        public ReservationOwner ReservedBy(int id) => _reservations.TryGetValue(id, out var o) ? o : ReservationOwner.None;

        /// <summary>True when equipment other than <paramref name="me"/> has claimed the piece (a magnet must leave it alone).</summary>
        public bool IsReservedByOther(int id, ReservationOwner me) => _reservations.TryGetValue(id, out var o) && o != me;

        public int ReservationCount => _reservations.Count;

        // ---------------------------------------------------------------- captured (net, winch)

        /// <summary>Pieces held by a hand tool in flight.</summary>
        public IReadOnlyCollection<int> CapturedIds => _captured;

        /// <summary>A hand tool grabs a free piece (net bundle, harpoon): World → Captured. Not paid, not collected yet.</summary>
        public bool TryCapture(int id)
        {
            if (!Ledger.IsValidId(id) || !IsSectorUnlocked(Ledger.GroupOf(id)) || IsReservedByOther(id, ReservationOwner.Player))
            {
                return false;
            }

            if (!Ledger.TryMove(id, DebrisLocation.World, DebrisLocation.Captured))
            {
                return false;
            }

            _reservations.Remove(id);
            _captured.Add(id);
            InvalidateDroneTargets();
            return true;
        }

        /// <summary>The tool lets go: Captured → World (the piece floats where it is; nothing is lost).</summary>
        public bool ReleaseCaptured(int id)
        {
            if (!_captured.Remove(id))
            {
                return false;
            }

            Ledger.TryMove(id, DebrisLocation.Captured, DebrisLocation.World);
            PiecesReturnedToWorld();
            InvalidateDroneTargets();
            return true;
        }

        public int ReleaseAllCaptured()
        {
            var ids = new List<int>(_captured);
            foreach (int id in ids)
            {
                ReleaseCaptured(id);
            }

            return ids.Count;
        }

        /// <summary>
        /// A captured piece reached the player: into the towed container when it is feeding and has room, otherwise into
        /// the suit's hold. <see cref="CollectOutcome.InventoryFull"/> = no room anywhere (the piece stays captured; the
        /// caller decides to keep holding or let go).
        /// </summary>
        public CollectOutcome TryDeliverCaptured(int id) => TryDeliverCaptured(id, 0);

        /// <summary>Like <see cref="TryDeliverCaptured(int)"/> with a pressed volume (shredder output); 0 = not pressed.</summary>
        public CollectOutcome TryDeliverCaptured(int id, long volume)
        {
            if (!_captured.Contains(id) || Ledger.GetLocation(id) != DebrisLocation.Captured)
            {
                return CollectOutcome.NotInWorld;
            }

            long units = Ledger.GetUnits(id);
            long vol = volume > 0 ? Math.Min(volume, units) : units;
            if (ContainerFeedsNow && Container.Hold.CanFit(vol) && Ledger.TryMove(id, DebrisLocation.Captured, DebrisLocation.Stored))
            {
                _captured.Remove(id);
                Container.Hold.TryAdd(id, units, vol);
                PieceStored?.Invoke(id, StoreKind.Container);
                DebrisCollected?.Invoke(id);
                return CollectOutcome.Collected;
            }

            if (!Inventory.CanFit(vol))
            {
                return CollectOutcome.InventoryFull;
            }

            Ledger.TryMove(id, DebrisLocation.Captured, DebrisLocation.Carried);
            _captured.Remove(id);
            Inventory.TryAdd(id, units, vol);
            DebrisCollected?.Invoke(id);
            return CollectOutcome.Collected;
        }

        // ---------------------------------------------------------------- routed collection (magnet, gravity collector)

        /// <summary>True when the towed container takes collected debris now.</summary>
        public bool ContainerFeedsNow => Container != null && Container.Place == ContainerPlace.InSpace && Container.Feeding;

        /// <summary>Room for a piece of this volume where routed collection would put it (container first when feeding).</summary>
        public bool CanFitRouted(long volume) => (ContainerFeedsNow && Container.Hold.CanFit(volume)) || Inventory.CanFit(volume);

        /// <summary>
        /// Collection by a hand tool that may feed the towed container (magnet, gravity collector, net): the container first
        /// while it is on the cable and close, else the suit's hold. Hands keep using <see cref="TryCollect"/>.
        /// </summary>
        public CollectOutcome TryCollectRouted(int debrisId)
        {
            if (!ContainerFeedsNow)
            {
                return TryCollect(debrisId);
            }

            if (!Ledger.IsValidId(debrisId))
            {
                return CollectOutcome.UnknownDebris;
            }

            if (Ledger.GetLocation(debrisId) != DebrisLocation.World)
            {
                return CollectOutcome.NotInWorld;
            }

            if (!IsSectorUnlocked(Ledger.GroupOf(debrisId)))
            {
                return CollectOutcome.SectorLocked;
            }

            long units = Ledger.GetUnits(debrisId);
            if (!Container.Hold.CanFit(units))
            {
                return TryCollect(debrisId); // the container is full: the suit's hold takes over
            }

            Ledger.TryMove(debrisId, DebrisLocation.World, DebrisLocation.Stored);
            _reservations.Remove(debrisId);
            Container.Hold.TryAdd(debrisId, units, units);
            PieceStored?.Invoke(debrisId, StoreKind.Container);
            DebrisCollected?.Invoke(debrisId);
            return CollectOutcome.Collected;
        }

        // ---------------------------------------------------------------- gravity collector rules

        public float GravityRange => TierValue(Equip.Gravity.RangeByTier, GravityTier);
        public float GravityFieldAngle => TierValue(Equip.Gravity.FieldAngleByTier, GravityTier);
        public float GravityPiecesPerSecond => TierValue(Equip.Gravity.PiecesPerSecondByTier, GravityTier);
        public int GravityStreamSlots => TierValue(Equip.Gravity.StreamSlotsByTier, GravityTier);
        public long GravityMaxPieceUnits => TierValue(Equip.Gravity.MaxPieceUnitsByTier, GravityTier);

        /// <summary>Current full opening angle after holding the trigger for <paramref name="heldSeconds"/> (it opens up gradually).</summary>
        public float GravityAngleAfter(double heldSeconds)
        {
            var g = Equip.Gravity;
            float full = GravityFieldAngle;
            float t = g.OpenSeconds > 0 ? (float)Math.Min(1.0, Math.Max(0.0, heldSeconds) / g.OpenSeconds) : 1f;
            return g.StartAngleDegrees + (full - g.StartAngleDegrees) * t;
        }

        /// <summary>True when the field may lift this piece now (free, open sector, light enough, not claimed by other equipment).</summary>
        public bool CanGravityLift(int id)
        {
            if (GravityTier <= 0 || !Ledger.IsValidId(id) || Ledger.GetLocation(id) != DebrisLocation.World || !IsSectorUnlocked(Ledger.GroupOf(id))
                || IsReservedByOther(id, ReservationOwner.Player))
            {
                return false;
            }

            long units = Equip.Gravity.SectorScaled ? LandingUnitsOf(id) : Ledger.GetUnits(id);
            return units <= GravityMaxPieceUnits;
        }

        // ---------------------------------------------------------------- capture net rules

        public float NetRange => TierValue(Equip.Net.RangeByTier, NetTier);
        public float NetRadius => TierValue(Equip.Net.RadiusByTier, NetTier);
        public int NetMaxPieces => TierValue(Equip.Net.MaxPiecesByTier, NetTier);
        public long NetMaxMassUnits => TierValue(Equip.Net.MaxMassUnitsByTier, NetTier);

        /// <summary>
        /// Decides what one net wraps among <paramref name="candidates"/> (pieces the view found inside the open net, with
        /// their distance to the net centre): nearest first, at most the piece limit and the mass limit (landing units).
        /// The chosen pieces are captured. <paramref name="overloaded"/> tells that something was left out for weight.
        /// </summary>
        public List<int> CaptureWithNet(IReadOnlyList<(int id, float distance)> candidates, out bool overloaded)
        {
            overloaded = false;
            var result = new List<int>();
            if (NetTier <= 0 || candidates == null)
            {
                return result;
            }

            var sorted = new List<(int id, float distance)>(candidates);
            sorted.Sort((a, b) => a.distance != b.distance ? a.distance.CompareTo(b.distance) : a.id.CompareTo(b.id));
            long mass = 0;
            foreach (var (id, _) in sorted)
            {
                if (result.Count >= NetMaxPieces)
                {
                    break;
                }

                if (!Ledger.IsValidId(id) || Ledger.GetLocation(id) != DebrisLocation.World || result.Contains(id))
                {
                    continue;
                }

                long m = LandingUnitsOf(id);
                if (mass + m > NetMaxMassUnits)
                {
                    overloaded = true;
                    continue;
                }

                if (TryCapture(id))
                {
                    mass += m;
                    result.Add(id);
                }
            }

            return result;
        }

        // ---------------------------------------------------------------- winch rules

        public float WinchCableLength => TierValue(Equip.Winch.CableLengthByTier, WinchTier);
        public float WinchReelSpeed => TierValue(Equip.Winch.ReelSpeedByTier, WinchTier);
        public float WinchMaxForce => TierValue(Equip.Winch.MaxForceByTier, WinchTier);
        public long WinchMaxMassUnits => TierValue(Equip.Winch.MaxMassUnitsByTier, WinchTier);

        /// <summary>Mass the winch sees for a piece, kg.</summary>
        public float PieceMassKg(int id) => LandingUnitsOf(id) * Equip.Winch.KgPerUnit;

        /// <summary>Mass of the container (frame + contents), landing units and kg.</summary>
        public long ContainerMassUnits
        {
            get
            {
                if (Container == null)
                {
                    return 0;
                }

                long m = TierValue(Equip.Container.FrameMassUnitsByTier, Container.Tier);
                foreach (int id in Container.Hold.Items)
                {
                    m += LandingUnitsOf(id);
                }

                return m;
            }
        }

        public float ContainerMassKg => ContainerMassUnits * Equip.Winch.KgPerUnit;

        /// <summary>Can the harpoon hold this piece: free, large enough for the harpoon, light enough for the winch tier.</summary>
        public EquipmentOutcome CanWinchPiece(int id)
        {
            if (WinchTier <= 0)
            {
                return EquipmentOutcome.NotOwned;
            }

            if (!Ledger.IsValidId(id) || Ledger.GetLocation(id) != DebrisLocation.World)
            {
                return EquipmentOutcome.InvalidTarget;
            }

            if (!IsSectorUnlocked(Ledger.GroupOf(id)))
            {
                return EquipmentOutcome.SectorLocked;
            }

            long lu = LandingUnitsOf(id);
            if (lu < Equip.Winch.MinTargetUnits)
            {
                return EquipmentOutcome.TooSmall;
            }

            if (IsReservedByOther(id, ReservationOwner.Player))
            {
                return EquipmentOutcome.Busy; // a drone, a beacon or the vessel is already taking it
            }

            return lu > WinchMaxMassUnits ? EquipmentOutcome.TooHeavy : EquipmentOutcome.Ok;
        }

        public EquipmentOutcome CanWinchContainer()
        {
            if (WinchTier <= 0)
            {
                return EquipmentOutcome.NotOwned;
            }

            if (Container == null || Container.Place != ContainerPlace.InSpace)
            {
                return EquipmentOutcome.NotFound;
            }

            return ContainerMassUnits > WinchMaxMassUnits ? EquipmentOutcome.TooHeavy : EquipmentOutcome.Ok;
        }

        // ---------------------------------------------------------------- shredder

        public float ShredderRange => Equip.Shredder.RangeMeters;

        public double ShredProgress(int id) => _shredProgress.TryGetValue(id, out double p) ? p : 0;

        /// <summary>
        /// Advances grinding one free fragment by <paramref name="deltaSeconds"/> of held trigger. When done, the piece goes
        /// into the container or the hold as pressed cargo (1/ratio of its volume): its units and value are unchanged and it
        /// is paid only when recycled. Research components never pass through here: they are not debris (component
        /// containers and wreck cores release them to the ship's storage), and attached wreck parts cannot be targeted.
        /// </summary>
        public ShredOutcome TickShred(int id, double deltaSeconds)
        {
            if (ShredderTier <= 0)
            {
                return ShredOutcome.NoShredder;
            }

            if (SelectedTool != ToolKind.Shredder)
            {
                return ShredOutcome.ToolNotSelected;
            }

            if (!Ledger.IsValidId(id) || Ledger.GetLocation(id) != DebrisLocation.World)
            {
                return ShredOutcome.InvalidTarget;
            }

            if (!IsSectorUnlocked(Ledger.GroupOf(id)))
            {
                return ShredOutcome.SectorLocked;
            }

            long lu = LandingUnitsOf(id);
            if (lu < Equip.Shredder.MinPieceUnits)
            {
                return ShredOutcome.TooSmall;
            }

            long units = Ledger.GetUnits(id);
            float ratio = TierValue(Equip.Shredder.CompactRatioByTier, ShredderTier);
            long volume = Math.Max(1, (long)Math.Ceiling(units / Math.Max(1.0, ratio)));
            if (!CanFitRouted(volume))
            {
                return ShredOutcome.NoSpace;
            }

            if (!(deltaSeconds > 0) || !SafeMath.IsFinite(deltaSeconds))
            {
                return ShredOutcome.Shredding;
            }

            double rate = TierValue(Equip.Shredder.UnitsPerSecondByTier, ShredderTier); // landing units per second
            _shredProgress.TryGetValue(id, out double p);
            p += deltaSeconds * rate / lu;
            if (p < 1.0)
            {
                _shredProgress[id] = p;
                return ShredOutcome.Shredding;
            }

            _shredProgress.Remove(id);
            if (!TryCapture(id) || TryDeliverCaptured(id, volume) != CollectOutcome.Collected)
            {
                ReleaseCaptured(id);
                return ShredOutcome.NoSpace;
            }

            PieceShredded?.Invoke(id);
            return ShredOutcome.Done;
        }

        // ---------------------------------------------------------------- compactor

        public float CompactorRatio => TierValue(Equip.Compactor.RatioByTier, CompactorTier);

        /// <summary>Presses the suit's cargo over time. Units and value never change; only the volume shrinks.</summary>
        private void TickCompactor(double dt)
        {
            if (CompactorTier <= 0 || Inventory.IsEmpty)
            {
                _compactBudget = 0;
                return;
            }

            double rate = TierValue(Equip.Compactor.UnitsPerSecondByTier, CompactorTier);
            _compactBudget = Accrue(_compactBudget, rate, dt, _compactNeed);
            float ratio = CompactorRatio;
            foreach (int id in Inventory.Items)
            {
                if (Inventory.IsCompressed(id))
                {
                    continue;
                }

                long cost = LandingUnitsOf(id);
                if (_compactBudget < cost)
                {
                    _compactNeed = cost; // M14.1: the budget grows to the piece, a heavy part never blocks the press
                    break;
                }

                _compactNeed = 0;

                long units = Inventory.UnitsOf(id);
                long target = Math.Max(1, (long)Math.Ceiling(units / Math.Max(1.0, ratio)));
                if (Inventory.TryCompress(id, target))
                {
                    _compactBudget -= cost;
                    break; // one piece per step keeps the hold changes visible and cheap
                }
            }
        }

        // ---------------------------------------------------------------- container

        private void EnsureContainer()
        {
            long capacity = TierValue(Equip.Container.CapacityByTier, ContainerTier);
            if (capacity <= 0)
            {
                return;
            }

            if (Container == null)
            {
                Container = new CargoContainerState { Tier = ContainerTier, Hold = new Inventory(capacity) };
            }
            else
            {
                Container.Tier = ContainerTier;
                Container.Hold.TryRaiseCapacity(capacity);
            }
        }

        /// <summary>The container leaves the ship with the capsule: it is put into space next to the parking spot.</summary>
        public EquipmentOutcome TryDeployContainer(int sector, Float3 position)
        {
            if (Container == null)
            {
                return EquipmentOutcome.NotOwned;
            }

            if (!IsValidSector(sector) || !IsSectorUnlocked(sector))
            {
                return EquipmentOutcome.SectorLocked;
            }

            if (!position.IsFinite)
            {
                return EquipmentOutcome.InvalidTarget;
            }

            Container.Place = ContainerPlace.InSpace;
            Container.Sector = sector;
            Container.Position = position;
            Container.Feeding = false;
            return EquipmentOutcome.Ok;
        }

        /// <summary>Back into the ship's bay (from the equipment terminal), wherever it floats. Contents stay; nothing is lost.</summary>
        public EquipmentOutcome RecallContainer()
        {
            if (Container == null)
            {
                return EquipmentOutcome.NotOwned;
            }

            Container.Place = ContainerPlace.AtShip;
            Container.Feeding = false;
            return EquipmentOutcome.Ok;
        }

        /// <summary>The view reports where the towed container floats now (physics).</summary>
        public void SetContainerPose(int sector, Float3 position)
        {
            if (Container != null && Container.Place == ContainerPlace.InSpace && position.IsFinite && IsValidSector(sector))
            {
                Container.Sector = sector;
                Container.Position = position;
            }
        }

        /// <summary>The view tells whether the container is on the cable and close enough to take collected debris.</summary>
        public void SetContainerFeeding(bool feeding)
        {
            if (Container != null)
            {
                Container.Feeding = feeding && Container.Place == ContainerPlace.InSpace;
            }
        }

        /// <summary>Moves what fits from the suit's hold into the container (E at the container). Returns pieces moved.</summary>
        public int TransferCargoToContainer()
        {
            if (Container == null || Container.Place != ContainerPlace.InSpace)
            {
                return 0;
            }

            int moved = 0;
            foreach (int id in new List<int>(Inventory.Items))
            {
                long units = Inventory.UnitsOf(id);
                long vol = Inventory.VolumeOf(id);
                if (!Container.Hold.CanFit(vol))
                {
                    continue;
                }

                if (Ledger.TryMove(id, DebrisLocation.Carried, DebrisLocation.Stored))
                {
                    Inventory.TryRemove(id);
                    Container.Hold.TryAdd(id, units, vol);
                    moved++;
                }
            }

            return moved;
        }

        /// <summary>
        /// Empties the container at the capsule incinerator over time: Stored → Recycled, paid exactly like recycling the
        /// suit's hold. Returns the units burned in this step.
        /// </summary>
        public long TickContainerUnloadAtCapsule(double dt)
        {
            if (Container == null || Container.Hold.IsEmpty || !(dt > 0) || !SafeMath.IsFinite(dt))
            {
                return 0;
            }

            Container.UnloadBudget = Math.Min(Container.UnloadBudget + Equip.Container.UnloadUnitsPerSecond * dt * MaxScaleIn(Container.Hold),
                double.MaxValue / 4);
            long burned = 0;
            while (!Container.Hold.IsEmpty)
            {
                int id = Container.Hold.Items[0];
                long units = Container.Hold.UnitsOf(id);
                if (Container.UnloadBudget < units && burned > 0)
                {
                    break;
                }

                if (Container.UnloadBudget < units)
                {
                    break;
                }

                if (!PayFor(units, RecycleChannel.Container, out long credits, out long fuel) || !Ledger.TryMove(id, DebrisLocation.Stored, DebrisLocation.Recycled))
                {
                    break;
                }

                Container.Hold.TryRemove(id);
                Container.UnloadBudget -= units;
                burned += units;
                DebrisRecycled?.Invoke(new RecycleResult(true, 1, units, credits, fuel, null));
            }

            if (Container.Hold.IsEmpty)
            {
                Container.UnloadBudget = 0;
            }

            if (burned > 0)
            {
                RaiseNewUnlocks();
            }

            return burned;
        }

        /// <summary>Largest sector multiplier among the pieces of a store (unloading speeds are given in landing units).</summary>
        private long MaxScaleIn(Inventory hold)
        {
            long s = 1;
            foreach (int id in hold.Items)
            {
                s = Math.Max(s, UnitScaleOf(id));
            }

            return s;
        }

        /// <summary>Pays credits and fuel for recycled units through the M18 formula. False on overflow: nothing paid.</summary>
        private bool PayFor(long units, RecycleChannel channel, out long credits, out long fuel)
        {
            var quote = QuotePayout(units, channel);
            credits = 0;
            fuel = 0;
            if (!Pay(quote))
            {
                return false;
            }

            credits = quote.Credits;
            fuel = quote.Fuel;
            return true;
        }    }
}
