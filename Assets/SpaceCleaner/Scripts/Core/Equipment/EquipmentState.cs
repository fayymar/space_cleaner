using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>Who has claimed a piece of debris for the next seconds (so two collectors never fly to the same piece).</summary>
    public enum ReservationOwner : byte
    {
        None = 0,
        Player = 1,
        Beacon = 2,
        Drone = 3,
        Vessel = 4,
    }

    /// <summary>Result of an equipment action (shown to the player as a short reason).</summary>
    public enum EquipmentOutcome
    {
        Ok = 0,
        NotOwned = 1,
        NotAtShip = 2,
        SectorLocked = 3,
        LimitReached = 4,
        NotFound = 5,
        TooFar = 6,
        Full = 7,
        Empty = 8,
        Busy = 9,
        InvalidTarget = 10,
        Protected = 11,
        TooHeavy = 12,
        TooSmall = 13,
        NotPlaced = 14,
    }

    /// <summary>Where the towable container is.</summary>
    public enum ContainerPlace
    {
        /// <summary>In the mother ship's bay (bought, recalled, or never taken out).</summary>
        AtShip = 0,

        /// <summary>Floating in a sector (towed or left behind). Its position is saved.</summary>
        InSpace = 1,
    }

    /// <summary>What the salvage vessel is doing.</summary>
    public enum VesselStatus
    {
        Docked = 0,
        Transit = 1,
        Working = 2,
        HoldFull = 3,
        AreaClean = 4,
        Unloading = 5,
    }

    /// <summary>Hauler drone phases.</summary>
    public enum HaulerPhase
    {
        Idle = 0,
        ToSource = 1,
        Loading = 2,
        ToDestination = 3,
        Unloading = 4,
        Waiting = 5,
    }

    /// <summary>Kinds of stores a hauler takes cargo from.</summary>
    public enum StoreKind
    {
        None = 0,
        Beacon = 1,
        Container = 2,
        Vessel = 3,
    }

    /// <summary>Dismantler drone phases.</summary>
    public enum DismantlerPhase
    {
        Idle = 0,
        Flying = 1,
        Cutting = 2,
    }

    /// <summary>A piece drifting towards a gatherer (beacon or vessel): reserved, still in the world until it arrives.</summary>
    public struct DriftingPiece
    {
        public int Id;
        public Float3 From;
        public double Elapsed;
        public double Duration;

        public float Progress => Duration > 0 ? (float)System.Math.Min(1.0, Elapsed / Duration) : 1f;
    }

    /// <summary>
    /// Logical area collection shared by the beacon and the salvage vessel: a nearest-first list of the debris around a
    /// point (built once from the sector layout, no physics), a rate budget and the pieces currently drifting in.
    /// Works the same in the active sector (the view animates the drifting pieces) and in far sectors (only numbers).
    /// </summary>
    public sealed class AreaGatherer
    {
        internal readonly List<(int id, float d2, Float3 pos)> Targets = new List<(int, float, Float3)>();
        internal int Cursor;
        internal bool Built;
        internal readonly List<DriftingPiece> Drifting = new List<DriftingPiece>();

        public int Sector;
        public Float3 Center;
        public float Radius;

        /// <summary>Units the gatherer may still take this step (rate × time, capped so it never piles up).</summary>
        public double Budget;

        /// <summary>M14.1: units of the piece the gatherer waits for; the budget may grow up to it (no piece is ever too heavy).</summary>
        internal double Need;

        /// <summary>M14.1: pieces skipped because they were away for a while (in a hold, a net, reserved): looked at again later.</summary>
        internal readonly List<int> Retry = new List<int>();

        /// <summary>M15.1: wreck parts still attached when the cursor reached them; they rejoin the list once cut off.</summary>
        internal readonly List<int> AttachedParts = new List<int>();

        public IReadOnlyList<DriftingPiece> InFlight => Drifting;

        /// <summary>True once every piece in reach was taken (or the area holds nothing).</summary>
        public bool Exhausted { get; internal set; }

        internal void Invalidate()
        {
            Built = false;
            Exhausted = false;
            Retry.Clear();
            AttachedParts.Clear();
        }
    }

    /// <summary>The towable cargo container (one, upgraded by tier).</summary>
    public sealed class CargoContainerState
    {
        public int Tier;
        public ContainerPlace Place = ContainerPlace.AtShip;
        public int Sector;
        public Float3 Position;
        public Inventory Hold;

        /// <summary>True while the runtime has it on the winch cable within feeding distance: collected debris goes in here.</summary>
        public bool Feeding;

        /// <summary>Unloading progress carried over between frames (units not moved yet).</summary>
        public double UnloadBudget;
    }

    public sealed class BeaconState
    {
        public int Sector;
        public Float3 Position;
        public Inventory Store;
        public readonly AreaGatherer Gatherer = new AreaGatherer();

        /// <summary>Units gathered since deployment (statistics).</summary>
        public long GatheredUnits;
    }

    public sealed class StationState
    {
        public bool Placed;
        public int Sector;
        public Float3 Position;
        public Inventory Buffer;
        public double ProcessBudget;

        /// <summary>Units processed since the game started (statistics, saved).</summary>
        public long ProcessedUnits;

        /// <summary>Smoothed processing rate, units per second (for the UI).</summary>
        public double RecentRate;

        /// <summary>Deliveries being unloaded right now (bounded by the intake bays).</summary>
        public int BusyBays;
    }

    public sealed class VesselState
    {
        public VesselStatus Status = VesselStatus.Docked;
        public int Sector = -1;
        public Float3 WorkCenter;
        public Float3 Position;
        public double TransitLeft;
        public Inventory Hold;
        public readonly AreaGatherer Gatherer = new AreaGatherer();
        public long CollectedUnits;
        public double RecentRate;
        public double UnloadBudget;
        public double DismantleProgress;

        /// <summary>M18: times the vessel moved on by itself to the next non-empty cluster of its sector (diagnostics).</summary>
        public int Relocations;

        /// <summary>M18: seconds in a row with nothing free to take in the work area (moves on after <c>VesselIdleBeforeHop</c>).</summary>
        public double IdleSeconds;
    }

    public struct HaulerState
    {
        public HaulerPhase Phase;
        public StoreKind SourceKind;
        public int SourceIndex;
        public Float3 From;
        public Float3 To;
        public double Elapsed;
        public double Duration;

        /// <summary>Ids being carried (ledger: Hauled).</summary>
        public List<int> Cargo;
        public long CargoUnits;

        public float Progress => Duration > 0 ? (float)System.Math.Min(1.0, Elapsed / Duration) : 1f;
        public Float3 Position => Phase == HaulerPhase.ToSource || Phase == HaulerPhase.ToDestination ? From + (To - From) * Progress : To;
    }

    public struct DismantlerState
    {
        public DismantlerPhase Phase;
        public int WreckId;
        public int Point;
        public Float3 From;
        public Float3 To;
        public double Elapsed;
        public double Duration;

        public float Progress => Duration > 0 ? (float)System.Math.Min(1.0, Elapsed / Duration) : 1f;
        public Float3 Position => Phase == DismantlerPhase.Flying ? From + (To - From) * Progress : To;
    }
}
