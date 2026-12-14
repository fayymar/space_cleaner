using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>How a hand tool is triggered.</summary>
    public enum ToolActivation
    {
        /// <summary>Works while the button is held (magnet, cutter, gravity collector, shredder).</summary>
        Hold = 0,

        /// <summary>One press = one use, then a cooldown (capture net).</summary>
        Single = 1,

        /// <summary>Hold to charge, release to fire; a second press acts on the fired thing (winch: reel / let go).</summary>
        Charge = 2,
    }

    /// <summary>Which hands the first-person view uses for a tool (animation hint for the view layer).</summary>
    public enum ToolGrip
    {
        OneHand = 0,
        TwoHands = 1,
    }

    /// <summary>
    /// M13: the common description of one hand tool. The runtime finds the behaviour by <see cref="Kind"/>; everything a
    /// designer may tune lives here or in the tool's own settings block, never in code. Per-tier arrays: index 0 = tier 1.
    /// </summary>
    [Serializable]
    public sealed class ToolDefinition
    {
        /// <summary>Stable id (<see cref="ToolIds"/>): saves, art roles and the localisation key use it.</summary>
        public string Id = string.Empty;

        public ToolKind Kind;
        public ToolActivation Activation;
        public ToolGrip Grip;

        /// <summary>The upgrade effect whose value is this tool's tier. Hands are always owned (tier 1).</summary>
        public UpgradeEffectKind TierEffect;

        public bool AlwaysOwned;

        /// <summary>Seconds after one use before the next (0 = none), per tier.</summary>
        public float[] CooldownSecondsByTier = { 0f };

        /// <summary>Seconds of holding before a Charge tool fires, per tier.</summary>
        public float[] ChargeSecondsByTier = { 0f };

        /// <summary>Sound keys for the view layer (procedural sounds). Empty = none.</summary>
        public string SfxUse = string.Empty;
        public string SfxLoop = string.Empty;

        public ToolDefinition Clone()
        {
            var copy = (ToolDefinition)MemberwiseClone();
            copy.CooldownSecondsByTier = (float[])CooldownSecondsByTier?.Clone();
            copy.ChargeSecondsByTier = (float[])ChargeSecondsByTier?.Clone();
            return copy;
        }
    }

    /// <summary>
    /// Grappling winch: a harpoon on a cable. Physics is a soft distance constraint (spring + damper along the cable) with
    /// the winch force capped, so a heavy object answers slowly and nothing can gain unbounded momentum.
    /// </summary>
    [Serializable]
    public sealed class WinchSettings
    {
        /// <summary>Cable length (and harpoon reach), metres.</summary>
        public float[] CableLengthByTier = { 25f, 35f, 50f };

        /// <summary>Reel-in speed of the drum, m/s.</summary>
        public float[] ReelSpeedByTier = { 3f, 5f, 8f };

        /// <summary>Largest pulling force of the winch, newtons.</summary>
        public float[] MaxForceByTier = { 4000f, 12000f, 30000f };

        /// <summary>Heaviest object the harpoon holds, debris units (containers count their contents plus their frame).</summary>
        public long[] MaxMassUnitsByTier = { 500, 1500, 4000 };

        /// <summary>The harpoon only bites into objects of at least this many units (small debris is for the magnet).</summary>
        public long MinTargetUnits = 3;

        /// <summary>Harpoon flight speed, m/s.</summary>
        public float LaunchSpeed = 45f;

        /// <summary>Cable spring stiffness, N per metre of stretch, and damping, N per m/s.</summary>
        public float Stiffness = 900f;
        public float Damping = 450f;

        /// <summary>Spin damping while the stabiliser is on (per second, share of the spin removed).</summary>
        public float StabiliseRate = 1.5f;

        /// <summary>Hard cap of the towed object's speed relative to the player, m/s.</summary>
        public float MaxRelativeSpeed = 12f;

        /// <summary>The cable snaps when stretched beyond this share of its length (e.g. 1.25 = 25 % over).</summary>
        public float BreakStretch = 1.25f;

        /// <summary>Mass of one debris unit, kg (the winch turns units into inertia).</summary>
        public float KgPerUnit = 8f;

        /// <summary>Player mass with suit and jetpack, kg (the reaction on the player).</summary>
        public float PlayerMassKg = 140f;

        public WinchSettings Clone()
        {
            var c = (WinchSettings)MemberwiseClone();
            c.CableLengthByTier = (float[])CableLengthByTier?.Clone();
            c.ReelSpeedByTier = (float[])ReelSpeedByTier?.Clone();
            c.MaxForceByTier = (float[])MaxForceByTier?.Clone();
            c.MaxMassUnitsByTier = (long[])MaxMassUnitsByTier?.Clone();
            return c;
        }
    }

    /// <summary>
    /// Gravity collector: a long, narrower directional field (never 360°) that draws a continuous stream of debris. Differs
    /// from the magnet by reach (long), field (opens up while held), throughput (steady, many pieces in a row, rate-limited
    /// instead of a few locks) and the heavier pieces it can lift. The magnet stays quicker for scattered groups nearby.
    /// </summary>
    [Serializable]
    public sealed class GravityCollectorSettings
    {
        /// <summary>Field reach, metres.</summary>
        public float[] RangeByTier = { 18f, 24f, 32f };

        /// <summary>Full opening angle when the field is fully open, degrees (it starts at <see cref="StartAngleDegrees"/>).</summary>
        public float[] FieldAngleByTier = { 50f, 60f, 70f };

        public float StartAngleDegrees = 12f;

        /// <summary>Seconds of holding until the field is fully open.</summary>
        public float OpenSeconds = 1.2f;

        /// <summary>Pieces that may enter the stream per second (throughput).</summary>
        public float[] PiecesPerSecondByTier = { 3f, 5f, 8f };

        /// <summary>Pieces in the stream at the same time.</summary>
        public int[] StreamSlotsByTier = { 10, 16, 24 };

        /// <summary>Heaviest single piece the field lifts, units (multiplied by the sector's unit scale, see <see cref="SectorScaled"/>).</summary>
        public long[] MaxPieceUnitsByTier = { 3, 7, 10 };

        /// <summary>When true the mass limit is per landing-zone unit: a piece's units are divided by its sector's unit multiplier.</summary>
        public bool SectorScaled = true;

        /// <summary>Acceleration of a piece in the field, m/s², and its top speed, m/s (slower than the magnet's snap).</summary>
        public float Acceleration = 9f;
        public float MaxSpeed = 16f;

        /// <summary>Spiral swirl around the field axis, radians per second (the visible vortex).</summary>
        public float Swirl = 2.2f;

        public GravityCollectorSettings Clone()
        {
            var c = (GravityCollectorSettings)MemberwiseClone();
            c.RangeByTier = (float[])RangeByTier?.Clone();
            c.FieldAngleByTier = (float[])FieldAngleByTier?.Clone();
            c.PiecesPerSecondByTier = (float[])PiecesPerSecondByTier?.Clone();
            c.StreamSlotsByTier = (int[])StreamSlotsByTier?.Clone();
            c.MaxPieceUnitsByTier = (long[])MaxPieceUnitsByTier?.Clone();
            return c;
        }
    }

    /// <summary>Orbital capture net: aimed area capture with limits, deploy and return time, cooldown.</summary>
    [Serializable]
    public sealed class CaptureNetSettings
    {
        /// <summary>Farthest point the net can open at, metres.</summary>
        public float[] RangeByTier = { 30f, 40f, 55f };

        /// <summary>Radius of the open net, metres.</summary>
        public float[] RadiusByTier = { 3f, 4.5f, 6f };

        /// <summary>Pieces one net holds.</summary>
        public int[] MaxPiecesByTier = { 15, 30, 60 };

        /// <summary>Total mass one net holds, units scaled by the sector multiplier like the gravity collector.</summary>
        public long[] MaxMassUnitsByTier = { 30, 70, 160 };

        /// <summary>Net flight speed out, m/s; seconds to open; reel-back speed, m/s.</summary>
        public float FlightSpeed = 35f;
        public float OpenSeconds = 0.5f;
        public float ReturnSpeed = 9f;


        public CaptureNetSettings Clone()
        {
            var c = (CaptureNetSettings)MemberwiseClone();
            c.RangeByTier = (float[])RangeByTier?.Clone();
            c.RadiusByTier = (float[])RadiusByTier?.Clone();
            c.MaxPiecesByTier = (int[])MaxPiecesByTier?.Clone();
            c.MaxMassUnitsByTier = (long[])MaxMassUnitsByTier?.Clone();

            return c;
        }
    }


    /// <summary>Industrial shredder: grinds a large free fragment into compact cargo. Units are kept, only volume shrinks.</summary>
    [Serializable]
    public sealed class ShredderSettings
    {
        /// <summary>Reach, metres.</summary>
        public float RangeMeters = 5f;

        /// <summary>Only fragments of at least this many landing-zone units (sector-scaled) are worth the shredder.</summary>
        public long MinPieceUnits = 3;

        /// <summary>Grinding speed, landing-zone units per second (sector-scaled).</summary>
        public float[] UnitsPerSecondByTier = { 2.5f, 5f, 10f };

        /// <summary>Shredded cargo takes 1/ratio of its volume in the hold (its units and price are unchanged).</summary>
        public float[] CompactRatioByTier = { 2f, 2.5f, 3f };

        public ShredderSettings Clone()
        {
            var c = (ShredderSettings)MemberwiseClone();
            c.UnitsPerSecondByTier = (float[])UnitsPerSecondByTier?.Clone();
            c.CompactRatioByTier = (float[])CompactRatioByTier?.Clone();
            return c;
        }
    }

    /// <summary>Towable cargo container: an extra hold the player tows with the winch and empties at the capsule or a station.</summary>
    [Serializable]
    public sealed class ContainerSettings
    {
        /// <summary>Capacity per container tier, units (volume).</summary>
        public long[] CapacityByTier = { 400, 3000, 25000 };

        /// <summary>Frame mass per tier, units of mass (the winch sees frame + contents).</summary>
        public long[] FrameMassUnitsByTier = { 40, 200, 1500 };

        /// <summary>Collected debris goes into a towed container while it is this close to the player, metres.</summary>
        public float FeedRadius = 30f;

        /// <summary>A container this close to the capsule or a station intake can be emptied there, metres.</summary>
        public float UnloadRadius = 18f;

        /// <summary>Unloading speed, units per second (shown as a progress bar).</summary>
        public float UnloadUnitsPerSecond = 400f;

        public ContainerSettings Clone()
        {
            var c = (ContainerSettings)MemberwiseClone();
            c.CapacityByTier = (long[])CapacityByTier?.Clone();
            c.FrameMassUnitsByTier = (long[])FrameMassUnitsByTier?.Clone();
            return c;
        }
    }

    /// <summary>Portable cargo compactor: presses collected cargo; the units and their price never change, only the volume.</summary>
    [Serializable]
    public sealed class CompactorSettings
    {
        /// <summary>Compressed cargo takes 1/ratio of its volume.</summary>
        public float[] RatioByTier = { 1.5f, 2f, 3f };

        /// <summary>Units pressed per second (landing-zone units; scaled by the heaviest sector the cargo comes from).</summary>
        public float[] UnitsPerSecondByTier = { 2f, 8f, 30f };

        public CompactorSettings Clone()
        {
            var c = (CompactorSettings)MemberwiseClone();
            c.RatioByTier = (float[])RatioByTier?.Clone();
            c.UnitsPerSecondByTier = (float[])UnitsPerSecondByTier?.Clone();
            return c;
        }
    }

    /// <summary>Deployable magnetic beacon: slowly gathers small debris in its radius into a limited store.</summary>
    [Serializable]
    public sealed class BeaconSettings
    {
        public float[] RadiusByTier = { 25f, 35f, 50f };

        /// <summary>Gathering speed, sector units per second (sector-scaled).</summary>
        public float[] UnitsPerSecondByTier = { 0.6f, 1.5f, 4f };

        /// <summary>Store, landing-zone units (sector-scaled).</summary>
        public long[] CapacityByTier = { 60, 160, 400 };

        /// <summary>Seconds a gathered piece takes to drift into the beacon (visible in the active sector).</summary>
        public float DriftSeconds = 3f;

        /// <summary>The player retrieves / empties a beacon from this close, metres.</summary>
        public float InteractRadius = 6f;

        public BeaconSettings Clone()
        {
            var c = (BeaconSettings)MemberwiseClone();
            c.RadiusByTier = (float[])RadiusByTier?.Clone();
            c.UnitsPerSecondByTier = (float[])UnitsPerSecondByTier?.Clone();
            c.CapacityByTier = (long[])CapacityByTier?.Clone();
            return c;
        }
    }

    /// <summary>M13 drone specialisations on top of the M5 collector drones (same swarm, same reservation rules).</summary>
    [Serializable]
    public sealed class DroneRoleSettings
    {
        /// <summary>Collector hold per drone tier, pieces (tier 1 = 1 piece = the M5 behaviour).</summary>
        public int[] CollectorHoldPiecesByTier = { 1, 3, 6 };

        /// <summary>Hauler: units carried per trip, per tier, sector-scaled; and flight speed, m/s.</summary>
        public long[] HaulerCapacityByTier = { 150, 400, 1000 };
        public float[] HaulerSpeedByTier = { 8f, 12f, 18f };

        /// <summary>Hauler transfer time at a source or destination, seconds.</summary>
        public float HaulerDockSeconds = 2f;

        /// <summary>Dismantler: cutting speed relative to the tier-1 cutter, per tier; flight speed, m/s.</summary>
        public float[] DismantlerCutSpeedByTier = { 0.5f, 0.8f, 1.2f };
        public float[] DismantlerSpeedByTier = { 5f, 7f, 10f };

        /// <summary>How far from their base the dismantlers look for wrecks, metres.</summary>
        public float DismantlerRange = 160f;

        public DroneRoleSettings Clone()
        {
            var c = (DroneRoleSettings)MemberwiseClone();
            c.CollectorHoldPiecesByTier = (int[])CollectorHoldPiecesByTier?.Clone();
            c.HaulerCapacityByTier = (long[])HaulerCapacityByTier?.Clone();
            c.HaulerSpeedByTier = (float[])HaulerSpeedByTier?.Clone();
            c.DismantlerCutSpeedByTier = (float[])DismantlerCutSpeedByTier?.Clone();
            c.DismantlerSpeedByTier = (float[])DismantlerSpeedByTier?.Clone();
            return c;
        }
    }

    /// <summary>Orbital recycling station: a buffer that processes delivered debris over time and pays when processed.</summary>
    [Serializable]
    public sealed class StationSettings
    {
        /// <summary>Buffer per tier, landing-zone units × the largest sector multiplier (see <see cref="EquipmentSettings.ScaleUnits"/>).</summary>
        public long[] BufferByTier = { 300, 1000, 4000 };

        /// <summary>Processing speed per tier, landing-zone units per second (same scaling).</summary>
        public float[] UnitsPerSecondByTier = { 0.8f, 2.5f, 8f };

        /// <summary>Intake bays (how many deliveries are accepted at the same time).</summary>
        public int[] IntakeBaysByTier = { 1, 2, 4 };

        /// <summary>
        /// Explicit, documented bonus of the industrial process: extra credits per processed unit, percent. Fuel is never
        /// boosted (it is the story's goal). This is the only output above 1 credit per unit in the game.
        /// </summary>
        public int[] BonusCreditsPercentByTier = { 0, 5, 10 };

        /// <summary>Distance beyond the sector's debris edge where the station is anchored, metres (a fixed, safe spot).</summary>
        public float AnchorOffsetMeters = 45f;

        public StationSettings Clone()
        {
            var c = (StationSettings)MemberwiseClone();
            c.BufferByTier = (long[])BufferByTier?.Clone();
            c.UnitsPerSecondByTier = (float[])UnitsPerSecondByTier?.Clone();
            c.IntakeBaysByTier = (int[])IntakeBaysByTier?.Clone();
            c.BonusCreditsPercentByTier = (int[])BonusCreditsPercentByTier?.Clone();
            return c;
        }
    }

    /// <summary>Industrial salvage vessel: a platform assigned on the strategic table that cleans an area of an open sector.</summary>
    [Serializable]
    public sealed class VesselSettings
    {
        /// <summary>Collection speed per tier, landing-zone units per second (sector-scaled).</summary>
        public float[] UnitsPerSecondByTier = { 2f, 6f };

        /// <summary>Hold per tier, landing-zone units (sector-scaled).</summary>
        public long[] HoldByTier = { 1500, 5000 };

        /// <summary>Radius of the work area around the chosen point, metres.</summary>
        public float WorkRadius = 70f;

        /// <summary>Cutting speed on wrecks relative to the tier-1 cutter.</summary>
        public float[] DismantleSpeedByTier = { 1f, 2f };

        /// <summary>Unloading into a station in the same sector, landing-zone units per second (sector-scaled).</summary>
        public float UnloadUnitsPerSecond = 20f;

        public VesselSettings Clone()
        {
            var c = (VesselSettings)MemberwiseClone();
            c.UnitsPerSecondByTier = (float[])UnitsPerSecondByTier?.Clone();
            c.HoldByTier = (long[])HoldByTier?.Clone();
            c.DismantleSpeedByTier = (float[])DismantleSpeedByTier?.Clone();
            return c;
        }
    }

    /// <summary>
    /// M13 (data version 8): hand tools and industrial equipment. Lives in <see cref="GameBalance.Equipment"/>; the
    /// ScriptableObject <c>SpaceCleanerConfig</c> wraps the whole balance, so every number here is editable in the asset.
    /// </summary>
    [Serializable]
    public sealed class EquipmentSettings
    {
        /// <summary>Loadout slots next to the hands (keys 2..1+N).</summary>
        public int LoadoutSlots = 3;

        public List<ToolDefinition> Tools = new List<ToolDefinition>();
        public WinchSettings Winch = new WinchSettings();
        public GravityCollectorSettings Gravity = new GravityCollectorSettings();
        public CaptureNetSettings Net = new CaptureNetSettings();
        public ShredderSettings Shredder = new ShredderSettings();
        public ContainerSettings Container = new ContainerSettings();
        public CompactorSettings Compactor = new CompactorSettings();
        public BeaconSettings Beacon = new BeaconSettings();
        public DroneRoleSettings DroneRoles = new DroneRoleSettings();
        public StationSettings Station = new StationSettings();
        public VesselSettings Vessel = new VesselSettings();

        public bool IsEmpty => Tools == null || Tools.Count == 0;

        public ToolDefinition FindTool(ToolKind kind)
        {
            foreach (var t in Tools ?? new List<ToolDefinition>())
            {
                if (t != null && t.Kind == kind)
                {
                    return t;
                }
            }

            return null;
        }

        public ToolDefinition FindTool(string id)
        {
            foreach (var t in Tools ?? new List<ToolDefinition>())
            {
                if (t != null && t.Id == id)
                {
                    return t;
                }
            }

            return null;
        }

        /// <summary>
        /// Limits written in landing-zone units grow with a sector's unit multiplier (a bolt in the satellite belt is 100
        /// units): the same net that holds 30 bolts at the landing zone holds 30 bolts there too.
        /// </summary>
        public static long ScaleUnits(long landingUnits, long sectorMultiplier)
        {
            long m = Math.Max(1, sectorMultiplier);
            return SafeMath.TryMultiply(landingUnits, m, out long r) ? r : long.MaxValue;
        }

        public EquipmentSettings Clone()
        {
            var c = (EquipmentSettings)MemberwiseClone();
            c.Tools = new List<ToolDefinition>();
            foreach (var t in Tools ?? new List<ToolDefinition>())
            {
                c.Tools.Add(t?.Clone());
            }

            c.Winch = Winch?.Clone();
            c.Gravity = Gravity?.Clone();
            c.Net = Net?.Clone();
            c.Shredder = Shredder?.Clone();
            c.Container = Container?.Clone();
            c.Compactor = Compactor?.Clone();
            c.Beacon = Beacon?.Clone();
            c.DroneRoles = DroneRoles?.Clone();
            c.Station = Station?.Clone();
            c.Vessel = Vessel?.Clone();
            return c;
        }

        /// <summary>The seven hand tools of M13 with their activation, grip and tier source.</summary>
        public static EquipmentSettings CreateDefaults()
        {
            var e = new EquipmentSettings();
            e.Tools.Add(new ToolDefinition { Id = ToolIds.Hands, Kind = ToolKind.Hands, Activation = ToolActivation.Single, Grip = ToolGrip.OneHand, AlwaysOwned = true });
            e.Tools.Add(new ToolDefinition { Id = ToolIds.Magnet, Kind = ToolKind.Magnet, Activation = ToolActivation.Hold, Grip = ToolGrip.OneHand, TierEffect = UpgradeEffectKind.MagnetTier, SfxLoop = "magnet" });
            e.Tools.Add(new ToolDefinition { Id = ToolIds.Cutter, Kind = ToolKind.Cutter, Activation = ToolActivation.Hold, Grip = ToolGrip.OneHand, TierEffect = UpgradeEffectKind.CutterTier, SfxLoop = "cutter" });
            e.Tools.Add(new ToolDefinition
            {
                Id = ToolIds.Winch, Kind = ToolKind.Winch, Activation = ToolActivation.Charge, Grip = ToolGrip.TwoHands, TierEffect = UpgradeEffectKind.WinchTier,
                CooldownSecondsByTier = new[] { 1.2f, 1f, 0.8f }, ChargeSecondsByTier = new[] { 0.35f, 0.3f, 0.25f }, SfxUse = "winch_fire", SfxLoop = "winch_reel",
            });
            e.Tools.Add(new ToolDefinition
            {
                Id = ToolIds.Gravity, Kind = ToolKind.GravityCollector, Activation = ToolActivation.Hold, Grip = ToolGrip.TwoHands, TierEffect = UpgradeEffectKind.GravityTier,
                SfxLoop = "gravity_hum",
            });
            e.Tools.Add(new ToolDefinition
            {
                Id = ToolIds.Net, Kind = ToolKind.CaptureNet, Activation = ToolActivation.Single, Grip = ToolGrip.TwoHands, TierEffect = UpgradeEffectKind.NetTier,
                CooldownSecondsByTier = new[] { 6f, 5f, 4f }, SfxUse = "net_fire",
            });
            e.Tools.Add(new ToolDefinition
            {
                Id = ToolIds.Shredder, Kind = ToolKind.Shredder, Activation = ToolActivation.Hold, Grip = ToolGrip.TwoHands, TierEffect = UpgradeEffectKind.ShredderTier,
                SfxLoop = "shredder",
            });
            return e;
        }
    }
}
