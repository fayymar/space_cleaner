using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>A kind of debris (bolt, wire, board...). Pure data.</summary>
    [Serializable]
    public sealed class DebrisTypeDefinition
    {
        public string Id = "bolt";
        public string DisplayName = "Bolt";

        /// <summary>Logical units of pollution one piece of this type represents.</summary>
        public long Units = 1;

        /// <summary>Relative spawn probability.</summary>
        public double SpawnWeight = 1.0;

        public float MinScale = 0.3f;
        public float MaxScale = 0.6f;

        public DebrisTypeDefinition Clone() => (DebrisTypeDefinition)MemberwiseClone();
    }

    public enum UpgradeEffectKind
    {
        /// <summary>Sets inventory capacity (in units) to <see cref="UpgradeDefinition.EffectValue"/>.</summary>
        InventoryCapacity = 0,

        /// <summary>Sets oxygen capacity (in seconds) to <see cref="UpgradeDefinition.EffectValue"/>.</summary>
        OxygenCapacity = 1,

        /// <summary>
        /// Sets jetpack speed and acceleration to <see cref="UpgradeDefinition.EffectValue"/> percent
        /// of the base flight settings (125 = 25 % faster).
        /// </summary>
        JetpackSpeedPercent = 2,

        /// <summary>
        /// Magnet tool tier: 1 = the magnet itself, 2–3 = more range and pull. <see cref="UpgradeDefinition.EffectValue"/>
        /// is the tier; the numbers of each tier are in <see cref="ToolSettings"/>.
        /// </summary>
        MagnetTier = 3,

        /// <summary>Cutter tool tier: 1 = the cutter itself, 2–3 = faster cutting (see <see cref="ToolSettings"/>).</summary>
        CutterTier = 4,

        /// <summary>M5: number of collector drones that work from the parked capsule (the value is the count).</summary>
        DroneCount = 5,

        /// <summary>M5: drone model tier (speed and reach, see <see cref="DroneSettings"/>). Owning any drone means tier 1.</summary>
        DroneTier = 6,

        /// <summary>M6: radiation shielding tier (share of the dose blocked, see <see cref="ProtectionSettings"/>).</summary>
        RadiationShieldTier = 7,

        /// <summary>M6: suit armour tier against debris streams (share of the oxygen loss blocked).</summary>
        ArmorTier = 8,

        /// <summary>M6: helmet lamp tier (range and brightness for dark sectors).</summary>
        FlashlightTier = 9,

        /// <summary>M12: suit scanner generation (Mk I = 1 is built in; the value is the generation, see <see cref="ScannerSettings"/>).</summary>
        ScannerTier = 10,

        /// <summary>M12: number of research slots of the lab (the value is the total).</summary>
        LabSlots = 11,

        // M13 (data version 8): equipment. The value is the tier (or the count) of the equipment, see EquipmentSettings.
        WinchTier = 12,
        GravityTier = 13,
        NetTier = 14,
        ShredderTier = 15,
        ContainerTier = 16,
        CompactorTier = 17,

        /// <summary>Number of magnetic beacons that may be deployed at the same time.</summary>
        BeaconCount = 18,
        BeaconTier = 19,

        /// <summary>Number of transport (hauler) drones.</summary>
        HaulerDroneCount = 20,

        /// <summary>Number of dismantler drones.</summary>
        DismantlerDroneCount = 21,
        StationTier = 22,
        VesselTier = 23,
    }

    /// <summary>
    /// A kind of large wreck (satellite, fuel tank, rocket stage). A wreck is held together by
    /// attachment points; cutting one releases one part as ordinary debris, and cutting the last one
    /// also releases the core. Its volume is exactly the sum of its parts, so nothing is created or lost.
    /// </summary>
    [Serializable]
    public sealed class WreckTypeDefinition
    {
        public const int MaxAttachmentPoints = 16;

        public string Id = "satellite";
        public string DisplayName = "Спутник";

        /// <summary>Number of attachment points (the approved range is 3–6).</summary>
        public int AttachmentPoints = 4;

        /// <summary>Debris type id of the part released by each cut. Must exist in <see cref="GameBalance.DebrisTypes"/>.</summary>
        public string PartTypeId = "solar_panel";

        /// <summary>Debris type id of the core released together with the last part.</summary>
        public string CoreTypeId = "hull_section";

        /// <summary>Seconds to cut one point with the tier-1 cutter.</summary>
        public double CutSeconds = 2.5;

        /// <summary>Body radius in metres; the attachment points sit on it.</summary>
        public float Radius = 1.5f;

        public WreckTypeDefinition Clone() => (WreckTypeDefinition)MemberwiseClone();
    }

    /// <summary>Where the large wrecks lie: a ring around the edge of the small-debris field.</summary>
    [Serializable]
    public sealed class WreckFieldSettings
    {
        /// <summary>Number of wrecks. Kinds take turns (satellite, tank, stage, satellite...).</summary>
        public int Count = 10;

        /// <summary>Distance range from the capsule (field centre), metres.</summary>
        public float MinDistance = 80f;
        public float MaxDistance = 100f;

        /// <summary>Maximum height above or below the field plane, metres.</summary>
        public float MaxHeight = 15f;

        /// <summary>No wreck within this many degrees of +Z: that is the capsule's route to the mother ship.</summary>
        public float RouteClearanceDegrees = 30f;

        /// <summary>How far (metres) a cut-off part drifts away from the wreck before it floats in place.</summary>
        public float PartDriftMeters = 1.2f;

        public WreckFieldSettings Clone() => (WreckFieldSettings)MemberwiseClone();
    }

    /// <summary>Numbers of the tools per tier (tier 1 = index 0). The shop sells the tiers as upgrades.</summary>
    [Serializable]
    public sealed class ToolSettings
    {
        /// <summary>
        /// Half-angle of the pre-M13 magnet cone, degrees. Since the directional lock magnet (data version 7) the cone
        /// comes from <see cref="Lock"/>; this field stays only so older configs keep their meaning in the migration.
        /// </summary>
        public float MagnetConeHalfAngleDegrees = 25f;

        /// <summary>Directional capture + magnetic lock (data version 7). Range and pull speed stay per tier above.</summary>
        public MagnetLockSettings Lock = new MagnetLockSettings();

        /// <summary>Magnet reach per tier, metres.</summary>
        public float[] MagnetRangeByTier = { 9f, 13f, 18f };

        /// <summary>Speed at which pulled debris flies to the player per tier, metres per second.</summary>
        public float[] MagnetPullSpeedByTier = { 5f, 8f, 12f };

        /// <summary>Cutter reach, metres.</summary>
        public float CutterRangeMeters = 7f;

        /// <summary>Cutting speed per tier (1 = the wreck's CutSeconds, 2 = twice as fast).</summary>
        public float[] CutterSpeedByTier = { 1f, 1.6f, 2.5f };

        public ToolSettings Clone()
        {
            var copy = (ToolSettings)MemberwiseClone();
            copy.MagnetRangeByTier = (float[])MagnetRangeByTier?.Clone();
            copy.MagnetPullSpeedByTier = (float[])MagnetPullSpeedByTier?.Clone();
            copy.CutterSpeedByTier = (float[])CutterSpeedByTier?.Clone();
            copy.Lock = Lock?.Clone();
            return copy;
        }
    }

    /// <summary>
    /// The casual magnet (data version 7): hold the button and sweep a wide cone over the debris; what the cone touches is
    /// locked and keeps chasing the player (even behind him) until it is collected, the button is released, the cargo has
    /// no room for it or it falls behind the hold range. Per-tier arrays: index 0 = the first magnet.
    /// </summary>
    [Serializable]
    public sealed class MagnetLockSettings
    {
        /// <summary>Full opening angle of the capture cone, degrees (90 = 45° to each side). Never 360: only ahead.</summary>
        public float[] ConeFullAngleByTier = { 90f, 100f, 110f };

        /// <summary>A locked piece farther than this from the player is let go (metres); larger than the capture range.</summary>
        public float[] HoldRangeByTier = { 22f, 30f, 40f };

        /// <summary>Pieces locked at the same time.</summary>
        public int[] MaxLockedByTier = { 4, 8, 12 };

        /// <summary>How fast a locked piece speeds up, m/s².</summary>
        public float PullAcceleration = 30f;

        /// <summary>The pull adds this × the player's speed, so pieces catch up with a flying player.</summary>
        public float CatchUpFactor = 1.35f;

        /// <summary>Upper limit of a piece's speed relative to the player, m/s.</summary>
        public float MaxPullSpeed = 60f;

        /// <summary>Inside this distance the pull slows down smoothly before the piece is taken in, metres.</summary>
        public float ArriveRadius = 2.5f;

        /// <summary>A locked piece this close to the collection point goes into the cargo, metres.</summary>
        public float CollectDistance = 1.3f;

        public MagnetLockSettings Clone()
        {
            var copy = (MagnetLockSettings)MemberwiseClone();
            copy.ConeFullAngleByTier = (float[])ConeFullAngleByTier?.Clone();
            copy.HoldRangeByTier = (float[])HoldRangeByTier?.Clone();
            copy.MaxLockedByTier = (int[])MaxLockedByTier?.Clone();
            return copy;
        }
    }

    /// <summary>
    /// M5 collector drones. They fly from the parked capsule to the nearest small piece in reach, pick it
    /// up, bring it back and burn it in the capsule incinerator (full price). They never touch wrecks or
    /// their parts: large objects need the player. Numbers per tier (tier 1 = index 0).
    /// </summary>
    [Serializable]
    public sealed class DroneSettings
    {
        /// <summary>Flight speed per tier, metres per second.</summary>
        public float[] SpeedByTier = { 4f, 6f, 9f };

        /// <summary>How far from the capsule drones look for debris, per tier, metres.</summary>
        public float[] RangeByTier = { 45f, 70f, 110f };

        /// <summary>Seconds a drone spends grabbing a piece.</summary>
        public float PickupSeconds = 1.5f;

        /// <summary>Upper limit of drones (and of the DroneCount upgrade values).</summary>
        public int MaxDrones = 8;

        public DroneSettings Clone()
        {
            var copy = (DroneSettings)MemberwiseClone();
            copy.SpeedByTier = (float[])SpeedByTier?.Clone();
            copy.RangeByTier = (float[])RangeByTier?.Clone();
            return copy;
        }
    }

    /// <summary>
    /// M6 protection numbers per tier (tier 1 = index 0; tier 0 = no protection) and how fast radiation
    /// leaves the body. Hazards themselves are per sector (<see cref="SectorDefinition"/>).
    /// </summary>
    [Serializable]
    public sealed class ProtectionSettings
    {
        /// <summary>Share of the radiation dose rate blocked, per tier (0..1).</summary>
        public float[] RadiationShieldByTier = { 0.4f, 0.7f, 0.9f };

        /// <summary>Share of the debris-stream oxygen loss blocked, per tier (0..1).</summary>
        public float[] ArmorByTier = { 0.35f, 0.6f, 0.85f };

        /// <summary>Helmet lamp range per tier, metres (tier 0 is the basic lamp).</summary>
        public float[] FlashlightRangeByTier = { 45f, 70f };

        public float BaseFlashlightRange = 28f;

        /// <summary>Dose (share of the lethal dose) that leaves per second in the capsule or the ship.</summary>
        public double RadiationRecoveryPerSecond = 0.05;

        /// <summary>Dose share at which the HUD warns.</summary>
        public double RadiationWarningFraction = 0.6;

        public ProtectionSettings Clone()
        {
            var copy = (ProtectionSettings)MemberwiseClone();
            copy.RadiationShieldByTier = (float[])RadiationShieldByTier?.Clone();
            copy.ArmorByTier = (float[])ArmorByTier?.Clone();
            copy.FlashlightRangeByTier = (float[])FlashlightRangeByTier?.Clone();
            return copy;
        }
    }

    /// <summary>One kind of small debris in a sector and how often it appears there.</summary>
    [Serializable]
    public sealed class SectorDebrisEntry
    {
        /// <summary>Id of a type in <see cref="GameBalance.DebrisTypes"/>.</summary>
        public string TypeId = "bolt";

        /// <summary>Relative share of the pieces of each chunk.</summary>
        public double Weight = 1.0;

        public SectorDebrisEntry Clone() => (SectorDebrisEntry)MemberwiseClone();
    }

    /// <summary>
    /// A sector beyond the landing zone (M4). Its small debris is generated chunk by chunk: the
    /// sector is an ellipsoid cut into cubic chunks, every chunk holds the same mix of
    /// <see cref="PiecesPerChunk"/> pieces at its own random positions. Each piece is worth
    /// <see cref="UnitMultiplier"/> times the units of its type ("heavier" debris further out).
    /// Large wrecks are scattered through the volume. The sector opens once the previous sector
    /// is cleaned to <see cref="UnlockCleanFraction"/>.
    /// </summary>
    [Serializable]
    public sealed class SectorDefinition
    {
        public const int MaxPiecesPerChunk = 4096;

        /// <summary>Stable id, used by saves: lowercase latin letters, digits and '_'.</summary>
        public string Id = "sector";
        public string DisplayName = "Сектор";

        /// <summary>Centre of the sector in world space, metres. The capsule docks here.</summary>
        public float CenterX;
        public float CenterY;
        public float CenterZ = 1000f;

        /// <summary>Horizontal radius of the sector ellipsoid, metres.</summary>
        public float RadiusMeters = 140f;

        /// <summary>Vertical half-height of the ellipsoid, metres.</summary>
        public float HalfHeightMeters = 35f;

        /// <summary>Edge of one cubic chunk, metres.</summary>
        public float ChunkSizeMeters = 28f;

        /// <summary>No debris closer than this to the centre: room for the docked capsule.</summary>
        public float SafeRadiusMeters = 15f;

        public int PiecesPerChunk = 12;

        /// <summary>Units of a piece = units of its type × this.</summary>
        public long UnitMultiplier = 10;

        /// <summary>Share of the previous sector (by units) that must be recycled to open this one.</summary>
        public double UnlockCleanFraction = 0.6;

        public List<SectorDebrisEntry> Debris = new List<SectorDebrisEntry>();

        public int WreckCount = 10;

        /// <summary>Wreck type ids placed in turn.</summary>
        public List<string> WreckTypeIds = new List<string>();

        /// <summary>Minimum distance between two wrecks, metres.</summary>
        public float WreckMinSpacingMeters = 14f;

        // M6 hazards. Field initialisers stay 0 (= safe) so older configs keep their sectors safe until
        // migrated; the default hazards are set in GameBalance.CreatePrototypeDefaults.

        /// <summary>Share of the lethal dose gained per second outside the capsule, unshielded (0 = none).</summary>
        public double RadiationPerSecond;

        /// <summary>A debris stream crosses the sector every this many seconds (0 = never).</summary>
        public float StormEverySeconds;

        /// <summary>How long a stream lasts, seconds.</summary>
        public float StormSeconds;

        /// <summary>Warning before a stream, seconds.</summary>
        public float StormWarningSeconds;

        /// <summary>Oxygen seconds lost per second in a stream outside the capsule, without armour.</summary>
        public double StormOxygenDamagePerSecond;

        /// <summary>0 = lit by the sun, 1 = pitch dark (lights are dimmed, the lamp matters).</summary>
        public float Darkness;

        /// <summary>
        /// M9: size of the small debris compared with the landing zone (0 = 1). Heavier sectors show bigger
        /// junk, so ×10 and ×100 units are visible. Allowed 0.5–3.
        /// </summary>
        public float PieceScale;

        public bool HasStorms => StormEverySeconds > 0f && StormSeconds > 0f;

        /// <summary>Colour of the sector beacon (0–1).</summary>
        public float TintR = 1f;
        public float TintG = 0.6f;
        public float TintB = 0.3f;

        /// <summary>
        /// M14 (data version 9): debris clusters instead of the even grid (null or disabled = the M4 grid). Saves made with
        /// the grid are migrated: the recycled units stay exactly, placed where the player had cleaned.
        /// </summary>
        public SectorClusterSettings Clusters;

        public Float3 Center => new Float3(CenterX, CenterY, CenterZ);

        public SectorDefinition Clone()
        {
            var copy = (SectorDefinition)MemberwiseClone();
            copy.Clusters = Clusters?.Clone();
            copy.Debris = new List<SectorDebrisEntry>();
            foreach (var d in Debris ?? new List<SectorDebrisEntry>())
            {
                copy.Debris.Add(d?.Clone());
            }

            copy.WreckTypeIds = new List<string>(WreckTypeIds ?? new List<string>());
            return copy;
        }
    }

    [Serializable]
    public sealed class UpgradeDefinition
    {
        public string Id = "capacity_1";
        public string DisplayName = "Cargo Net Mk II";
        public long CostCredits = 20;
        public UpgradeEffectKind Effect = UpgradeEffectKind.InventoryCapacity;
        public long EffectValue = 20;

        /// <summary>
        /// Optional id of an upgrade that must be owned first. Empty = none. Shop branches are chains:
        /// level 2 requires level 1 and so on.
        /// </summary>
        public string RequiresUpgradeId = string.Empty;

        public UpgradeDefinition Clone() => (UpgradeDefinition)MemberwiseClone();
    }

    /// <summary>Where and how densely the prototype debris field is generated.</summary>
    [Serializable]
    public sealed class DebrisFieldSettings
    {
        /// <summary>No debris closer than this to the capsule (world origin).</summary>
        public float SafeRadius = 7f;

        /// <summary>Outer limit of the field.</summary>
        public float OuterRadius = 70f;

        /// <summary>Vertical squash of the field (1 = sphere, smaller = flatter disc).</summary>
        public float VerticalSquash = 0.45f;

        public int ClusterCount = 14;
        public float ClusterRadius = 6f;

        /// <summary>Fraction of pieces placed into clusters; the rest are scattered.</summary>
        public double ClusteredFraction = 0.7;

        /// <summary>
        /// M14.1 (data version 10): how many of the clusters sit right outside the capsule's safe zone (within ~14 m of
        /// it), so the player can start cleaning right after leaving the capsule. 0 = every cluster anywhere in the field.
        /// </summary>
        public int NearCapsuleClusters;

        public DebrisFieldSettings Clone() => (DebrisFieldSettings)MemberwiseClone();
    }

    /// <summary>
    /// All tunable gameplay numbers for the core loop. These are prototype hypotheses
    /// (see docs/BALANCE.md), not release values. The Unity layer fills this from a
    /// ScriptableObject so designers can edit it without code.
    /// </summary>
    [Serializable]
    public sealed class GameBalance
    {
        public double OxygenCapacitySeconds = 120.0;

        /// <summary>Oxygen used per second outside the capsule (1 = real seconds).</summary>
        public double OxygenDrainPerSecond = 1.0;

        /// <summary>Oxygen restored per second inside the capsule.</summary>
        public double OxygenRefillPerSecond = 30.0;

        public double OxygenWarningFraction = 0.30;
        public double OxygenCriticalFraction = 0.10;

        public long InventoryBaseCapacityUnits = 10;

        public long CreditsPerUnit = 1;
        public long FuelPerUnit = 1;

        /// <summary>Fuel needed to fly home. Deliberately far above what M1 can produce.</summary>
        public long FuelReturnTarget = 1_000_000;

        /// <summary>
        /// M9: how much a full cargo hold slows the jetpack (0 = not at all, 0.3 = 30 % slower when full).
        /// Makes heavy cargo felt. Allowed 0–0.8.
        /// </summary>
        public double CargoSpeedPenalty;

        public int DebrisCount = 300;
        public ulong WorldSeed = 20261207UL;

        public DebrisFieldSettings Field = new DebrisFieldSettings();
        public List<DebrisTypeDefinition> DebrisTypes = new List<DebrisTypeDefinition>();
        public List<UpgradeDefinition> Upgrades = new List<UpgradeDefinition>();

        /// <summary>Large wrecks at the edge of the field (M3).</summary>
        public WreckFieldSettings Wrecks = new WreckFieldSettings();
        public List<WreckTypeDefinition> WreckTypes = new List<WreckTypeDefinition>();

        /// <summary>Magnet and cutter numbers per tier (M3).</summary>
        public ToolSettings Tools = new ToolSettings();

        /// <summary>Collector drones (M5).</summary>
        public DroneSettings Drones = new DroneSettings();

        /// <summary>Protection against hazards (M6).</summary>
        public ProtectionSettings Protection = new ProtectionSettings();

        /// <summary>Name of sector 0: the original debris field around the start (M4).</summary>
        public string LandingSectorName = "Зона высадки";

        /// <summary>Sectors beyond the landing zone, in the order they open (M4). Empty = only the landing zone.</summary>
        public List<SectorDefinition> Sectors = new List<SectorDefinition>();

        /// <summary>
        /// M12: research components, technology tree, component sources, lab and scanner. Empty = no tree (every
        /// upgrade is bought with credits only, as before M12).
        /// </summary>
        public ResearchSettings Research = new ResearchSettings();

        /// <summary>
        /// M13 (data version 8): hand tools (winch, gravity collector, capture net, shredder) and industrial equipment
        /// (container, compactor, beacons, drone roles, recycling station, salvage vessel). Null in older configs.
        /// </summary>
        public EquipmentSettings Equipment = new EquipmentSettings();

        /// <summary>
        /// Prototype defaults from docs/BALANCE.md (M3): bigger debris is worth more units; the shop
        /// on the mother ship sells three suit branches and two tools (magnet, cutter) of three levels
        /// each; ten large wrecks lie at the edge of the field and are cut apart into big parts.
        /// </summary>
        public static GameBalance CreatePrototypeDefaults()
        {
            var b = new GameBalance();
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "bolt", DisplayName = "Болт", Units = 1, SpawnWeight = 3, MinScale = 0.25f, MaxScale = 0.4f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "wire", DisplayName = "Провод", Units = 1, SpawnWeight = 2, MinScale = 0.35f, MaxScale = 0.6f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "board", DisplayName = "Плата", Units = 1, SpawnWeight = 2, MinScale = 0.35f, MaxScale = 0.55f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "panel", DisplayName = "Обшивка", Units = 2, SpawnWeight = 1.5, MinScale = 0.5f, MaxScale = 0.9f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "tank", DisplayName = "Обломок бака", Units = 3, SpawnWeight = 1, MinScale = 0.5f, MaxScale = 0.8f });

            // Parts of large wrecks. Spawn weight 0: they never appear in the small field, only from cutting.
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "solar_panel", DisplayName = "Солнечная панель", Units = 5, SpawnWeight = 0, MinScale = 1.1f, MaxScale = 1.3f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "hull_section", DisplayName = "Секция корпуса", Units = 7, SpawnWeight = 0, MinScale = 1.1f, MaxScale = 1.3f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "engine_block", DisplayName = "Блок двигателя", Units = 10, SpawnWeight = 0, MinScale = 1.2f, MaxScale = 1.4f });

            b.WreckTypes.Add(new WreckTypeDefinition { Id = "satellite", DisplayName = "Спутник", AttachmentPoints = 4, PartTypeId = "solar_panel", CoreTypeId = "hull_section", CutSeconds = 2.5, Radius = 1.3f });
            b.WreckTypes.Add(new WreckTypeDefinition { Id = "fuel_tank", DisplayName = "Топливный бак", AttachmentPoints = 3, PartTypeId = "hull_section", CoreTypeId = "hull_section", CutSeconds = 3.0, Radius = 1.7f });
            b.WreckTypes.Add(new WreckTypeDefinition { Id = "rocket_stage", DisplayName = "Ступень ракеты", AttachmentPoints = 5, PartTypeId = "hull_section", CoreTypeId = "engine_block", CutSeconds = 3.0, Radius = 1.9f });

            // Cargo hold (units). "capacity_1" keeps its M1 id so existing saves stay valid.
            // Levels 4+ (M4) grow tenfold with the sectors: debris out there is ten and a hundred times heavier.
            AddChain(b, UpgradeEffectKind.InventoryCapacity,
                ("capacity_1", "Грузовая сетка Mk II", 20, 20),
                ("capacity_2", "Грузовая сетка Mk III", 40, 30),
                ("capacity_3", "Грузовой контейнер", 70, 45),
                ("capacity_4", "Грузовой модуль", 300, 300),
                ("capacity_5", "Грузовой отсек «Баржа»", 1500, 1200),
                ("capacity_6", "Трюм «Кит»", 6000, 4000),
                ("capacity_7", "Трюм «Левиафан»", 30000, 15000),
                ("capacity_8", "Трюм «Гравитон»", 120000, 50000));

            // Oxygen tank (seconds).
            AddChain(b, UpgradeEffectKind.OxygenCapacity,
                ("oxygen_1", "Большой баллон кислорода", 15, 180),
                ("oxygen_2", "Сдвоенный баллон кислорода", 30, 240),
                ("oxygen_3", "Регенератор кислорода", 50, 320));

            // Jetpack (percent of base speed).
            AddChain(b, UpgradeEffectKind.JetpackSpeedPercent,
                ("jetpack_1", "Форсунки ранца", 15, 125),
                ("jetpack_2", "Усиленный ранец", 30, 150),
                ("jetpack_3", "Ранец «Комета»", 50, 180));

            // Tools (shop tab "Инструменты"). The value is the tool tier; its numbers are in Tools.
            AddChain(b, UpgradeEffectKind.MagnetTier,
                ("magnet_1", "Магнит", 20, 1),
                ("magnet_2", "Магнит Mk II", 35, 2),
                ("magnet_3", "Магнитная ловушка", 55, 3));
            AddChain(b, UpgradeEffectKind.CutterTier,
                ("cutter_1", "Плазменный резак", 45, 1),
                ("cutter_2", "Резак Mk II", 70, 2),
                ("cutter_3", "Резак «Сверхновая»", 95, 3));

            // M7: the contract. Fuel for the way home ≈ 40 % of all the debris (proposal: the exact
            // threshold is not approved yet). Below the total, so 100 % cleaning stays a separate goal.
            b.FuelReturnTarget = 250_000;

            // M9: the owner did not feel the ×10 / ×100 weight. A full hold now slows the jetpack by 30 %.
            b.CargoSpeedPenalty = 0.3;

            // M5: collector drones (shop tab "Дроны"). Bought with the money of the rocket graveyard.
            AddChain(b, UpgradeEffectKind.DroneCount,
                ("drones_1", "Дрон-сборщик", 400, 1),
                ("drones_2", "Второй дрон", 1500, 2),
                ("drones_3", "Звено дронов", 6000, 3),
                ("drones_4", "Рой дронов", 25000, 5));
            AddChain(b, UpgradeEffectKind.DroneTier,
                ("drone_tier_2", "Дроны Mk II", 2500, 2),
                ("drone_tier_3", "Дроны «Стриж»", 15000, 3));
            b.FindUpgrade("drone_tier_2").RequiresUpgradeId = "drones_1";

            // M6: protection (shop tab "Защита"). The landing zone is safe; hazards grow further out.
            AddChain(b, UpgradeEffectKind.RadiationShieldTier,
                ("rad_shield_1", "Свинцовая подкладка", 500, 1),
                ("rad_shield_2", "Радиационный экран", 2500, 2),
                ("rad_shield_3", "Поле «Кокон»", 10000, 3));
            AddChain(b, UpgradeEffectKind.ArmorTier,
                ("armor_1", "Бронепластины", 400, 1),
                ("armor_2", "Кевларовый слой", 2000, 2),
                ("armor_3", "Щит «Черепаха»", 8000, 3));
            AddChain(b, UpgradeEffectKind.FlashlightTier,
                ("lamp_1", "Мощный фонарь", 200, 1),
                ("lamp_2", "Прожектор шлема", 1500, 2));

            // M4: two sectors beyond the landing zone. Each opens at 60 % of the previous one.
            b.Sectors.Add(new SectorDefinition
            {
                Id = "rocket_graveyard",
                DisplayName = "Ракетное кладбище",
                CenterX = -1100f, CenterY = 60f, CenterZ = 900f,
                RadiusMeters = 140f, HalfHeightMeters = 35f, ChunkSizeMeters = 28f, SafeRadiusMeters = 15f,
                PiecesPerChunk = 12, UnitMultiplier = 10, UnlockCleanFraction = 0.6,
                Debris = Mix(("bolt", 3), ("wire", 2), ("board", 1), ("panel", 3), ("tank", 3)),
                WreckCount = 18, WreckTypeIds = new List<string> { "rocket_stage", "fuel_tank" }, WreckMinSpacingMeters = 16f,
                TintR = 1f, TintG = 0.55f, TintB = 0.25f,
                RadiationPerSecond = 0.002, // leaking reactor stages: mild
                StormEverySeconds = 180f, StormSeconds = 20f, StormWarningSeconds = 15f, StormOxygenDamagePerSecond = 2.0,
                Darkness = 0f,
                PieceScale = 1.35f, // M9: heavier junk looks bigger
            });
            b.Sectors.Add(new SectorDefinition
            {
                Id = "satellite_belt",
                DisplayName = "Пояс спутников",
                CenterX = 1300f, CenterY = -80f, CenterZ = 1500f,
                RadiusMeters = 170f, HalfHeightMeters = 45f, ChunkSizeMeters = 30f, SafeRadiusMeters = 15f,
                PiecesPerChunk = 20, UnitMultiplier = 100, UnlockCleanFraction = 0.6,
                Debris = Mix(("bolt", 6), ("wire", 4), ("board", 5), ("panel", 5)),
                WreckCount = 24, WreckTypeIds = new List<string> { "satellite" }, WreckMinSpacingMeters = 14f,
                TintR = 0.35f, TintG = 0.8f, TintB = 1f,
                RadiationPerSecond = 0.008, // old RTG satellites: full dose in ~2 minutes unshielded
                StormEverySeconds = 150f, StormSeconds = 25f, StormWarningSeconds = 15f, StormOxygenDamagePerSecond = 3.0,
                Darkness = 0.65f, // in the shadow of the Earth
                PieceScale = 1.7f,
            });

            // M12: scanner generations and lab slots, then the technology tree over all upgrades.
            ResearchDefaults.AddUpgrades(b);
            b.Research = ResearchDefaults.Create();

            // M13: equipment, its upgrades, technologies and component sources (data version 8).
            EquipmentDefaults.Apply(b);

            // M14: dense debris clusters, a denser start, the economy retuned (data version 9).
            DensityDefaults.Apply(b);
            return b;
        }

        private static List<SectorDebrisEntry> Mix(params (string id, double weight)[] entries)
        {
            var list = new List<SectorDebrisEntry>();
            foreach (var (id, weight) in entries)
            {
                list.Add(new SectorDebrisEntry { TypeId = id, Weight = weight });
            }

            return list;
        }

        private static void AddChain(GameBalance b, UpgradeEffectKind effect, params (string id, string name, long cost, long value)[] levels)
        {
            string previous = string.Empty;
            foreach (var (id, name, cost, value) in levels)
            {
                b.Upgrades.Add(new UpgradeDefinition
                {
                    Id = id,
                    DisplayName = name,
                    CostCredits = cost,
                    Effect = effect,
                    EffectValue = value,
                    RequiresUpgradeId = previous,
                });
                previous = id;
            }
        }

        public GameBalance Clone()
        {
            var copy = (GameBalance)MemberwiseClone();
            copy.Field = Field?.Clone();
            copy.DebrisTypes = new List<DebrisTypeDefinition>();
            foreach (var t in DebrisTypes)
            {
                copy.DebrisTypes.Add(t.Clone());
            }

            copy.Upgrades = new List<UpgradeDefinition>();
            foreach (var u in Upgrades)
            {
                copy.Upgrades.Add(u.Clone());
            }

            copy.Wrecks = Wrecks?.Clone();
            copy.WreckTypes = new List<WreckTypeDefinition>();
            foreach (var w in WreckTypes ?? new List<WreckTypeDefinition>())
            {
                copy.WreckTypes.Add(w?.Clone());
            }

            copy.Research = Research?.Clone();
            copy.Equipment = Equipment?.Clone();
            copy.Tools = Tools?.Clone();
            copy.Drones = Drones?.Clone();
            copy.Protection = Protection?.Clone();
            copy.Sectors = new List<SectorDefinition>();
            foreach (var sector in Sectors ?? new List<SectorDefinition>())
            {
                copy.Sectors.Add(sector?.Clone());
            }

            return copy;
        }

        public int FindDebrisTypeIndex(string id)
        {
            for (int i = 0; i < DebrisTypes.Count; i++)
            {
                if (DebrisTypes[i] != null && DebrisTypes[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Number of wrecks actually placed (0 when there are no wreck types).</summary>
        public int EffectiveWreckCount => Wrecks == null || WreckTypes == null || WreckTypes.Count == 0 ? 0 : Math.Max(0, Wrecks.Count);

        /// <summary>Above this many pieces <see cref="Validate"/> stops generating the field to price it exactly.</summary>
        public const int ExactFieldCheckLimit = 200_000;

        /// <summary>
        /// Total logical units of the whole field: small debris plus every part of every wreck.
        /// Deterministic for a given seed and settings.
        /// </summary>
        public long ComputeFieldUnits() => checked(ComputeSmallDebrisUnits() + ComputeWreckUnits());

        /// <summary>Units of the small debris only (what can be collected before owning a cutter).</summary>
        public long ComputeSmallDebrisUnits()
        {
            long total = 0;
            foreach (var spawn in DebrisFieldGenerator.Generate(this))
            {
                total = checked(total + spawn.Units);
            }

            return total;
        }

        /// <summary>Units locked in the large wrecks (sum of all their parts).</summary>
        public long ComputeWreckUnits()
        {
            long total = 0;
            foreach (var wreck in WreckFieldGenerator.Generate(this, DebrisCount).Wrecks)
            {
                total = checked(total + wreck.Units);
            }

            return total;
        }

        /// <summary>Credits needed to buy an upgrade together with all its prerequisites (long.MaxValue if impossible).</summary>
        public long CostWithPrerequisites(UpgradeDefinition upgrade)
        {
            long total = 0;
            var seen = new HashSet<string>();
            var current = upgrade;
            while (current != null)
            {
                if (!seen.Add(current.Id) || !SafeMath.TryAdd(total, current.CostCredits, out total))
                {
                    return long.MaxValue;
                }

                current = string.IsNullOrEmpty(current.RequiresUpgradeId) ? null : FindUpgrade(current.RequiresUpgradeId);
            }

            return total;
        }

        private static int TierCount(UpgradeEffectKind effect, ToolSettings tools)
        {
            if (tools == null)
            {
                return 0;
            }

            if (effect == UpgradeEffectKind.MagnetTier)
            {
                return Math.Min(tools.MagnetRangeByTier?.Length ?? 0, tools.MagnetPullSpeedByTier?.Length ?? 0);
            }

            return effect == UpgradeEffectKind.CutterTier ? tools.CutterSpeedByTier?.Length ?? 0 : 0;
        }

        private bool HasPrerequisiteCycle(UpgradeDefinition start)
        {
            var seen = new HashSet<string>();
            var current = start;
            while (current != null && !string.IsNullOrEmpty(current.RequiresUpgradeId))
            {
                if (!seen.Add(current.Id))
                {
                    return true;
                }

                current = FindUpgrade(current.RequiresUpgradeId);
                if (current == start)
                {
                    return true;
                }
            }

            return false;
        }

        public UpgradeDefinition FindUpgrade(string id)
        {
            foreach (var u in Upgrades)
            {
                if (u.Id == id)
                {
                    return u;
                }
            }

            return null;
        }

        /// <summary>
        /// Checks the configuration for values that would break the game: non-positive
        /// capacities, invalid types, duplicate ids, or progression dead ends (an upgrade
        /// that costs more credits than the whole field can ever produce).
        /// Returns an empty list when the config is valid.
        /// </summary>
        public List<string> Validate()
        {
            var errors = new List<string>();

            if (!(OxygenCapacitySeconds > 0) || !SafeMath.IsFinite(OxygenCapacitySeconds))
            {
                errors.Add("OxygenCapacitySeconds must be a positive finite number.");
            }

            if (!(OxygenDrainPerSecond > 0) || !SafeMath.IsFinite(OxygenDrainPerSecond))
            {
                errors.Add("OxygenDrainPerSecond must be a positive finite number.");
            }

            if (!(OxygenRefillPerSecond > 0) || !SafeMath.IsFinite(OxygenRefillPerSecond))
            {
                errors.Add("OxygenRefillPerSecond must be a positive finite number.");
            }

            if (!(OxygenCriticalFraction >= 0 && OxygenCriticalFraction < OxygenWarningFraction && OxygenWarningFraction < 1))
            {
                errors.Add("Oxygen thresholds must satisfy 0 <= critical < warning < 1.");
            }

            if (InventoryBaseCapacityUnits <= 0)
            {
                errors.Add("InventoryBaseCapacityUnits must be positive.");
            }

            if (CreditsPerUnit < 0 || FuelPerUnit < 0)
            {
                errors.Add("Rewards per unit must not be negative.");
            }

            if (FuelReturnTarget <= 0)
            {
                errors.Add("FuelReturnTarget must be positive.");
            }

            if (DebrisCount < 0)
            {
                errors.Add("DebrisCount must not be negative.");
            }

            if (Field == null)
            {
                errors.Add("Field settings are missing.");
            }
            else if (!(Field.OuterRadius > Field.SafeRadius) || Field.SafeRadius < 0 || Field.ClusterCount < 0)
            {
                errors.Add("Field radii must satisfy 0 <= SafeRadius < OuterRadius and ClusterCount >= 0.");
            }

            if (DebrisTypes == null || DebrisTypes.Count == 0)
            {
                errors.Add("At least one debris type is required.");
            }
            else
            {
                var typeIds = new HashSet<string>();
                double totalWeight = 0;
                foreach (var t in DebrisTypes)
                {
                    if (t == null || string.IsNullOrEmpty(t.Id))
                    {
                        errors.Add("Debris type with empty id.");
                        continue;
                    }

                    if (!typeIds.Add(t.Id))
                    {
                        errors.Add($"Duplicate debris type id '{t.Id}'.");
                    }

                    if (t.Units <= 0)
                    {
                        errors.Add($"Debris type '{t.Id}' must have positive Units.");
                    }

                    if (t.Units > InventoryBaseCapacityUnits)
                    {
                        errors.Add($"Debris type '{t.Id}' is larger than the base inventory and could never be collected.");
                    }

                    if (!(t.SpawnWeight >= 0) || !SafeMath.IsFinite(t.SpawnWeight))
                    {
                        errors.Add($"Debris type '{t.Id}' has an invalid SpawnWeight.");
                    }
                    else
                    {
                        totalWeight += t.SpawnWeight;
                    }

                    if (!(t.MinScale > 0) || t.MaxScale < t.MinScale)
                    {
                        errors.Add($"Debris type '{t.Id}' has invalid scale range.");
                    }
                }

                if (!(totalWeight > 0))
                {
                    errors.Add("Total debris spawn weight must be positive.");
                }
            }

            var upgradeIds = new HashSet<string>();
            long totalUpgradeCost = 0;
            foreach (var u in Upgrades ?? new List<UpgradeDefinition>())
            {
                if (u == null || string.IsNullOrEmpty(u.Id))
                {
                    errors.Add("Upgrade with empty id.");
                    continue;
                }

                if (!upgradeIds.Add(u.Id))
                {
                    errors.Add($"Duplicate upgrade id '{u.Id}'.");
                }

                // M11: the save stores owned upgrades as one comma-separated line: "a,b" would load as two
                // unknown ids (the purchase silently lost) and a line break would make every save unreadable.
                if (u.Id.IndexOfAny(new[] { ',', '=', '\n', '\r' }) >= 0)
                {
                    errors.Add($"Upgrade id '{u.Id}' must not contain commas, '=' or line breaks.");
                }

                if (u.CostCredits <= 0)
                {
                    errors.Add($"Upgrade '{u.Id}' must cost a positive amount of credits.");
                }
                else if (!SafeMath.TryAdd(totalUpgradeCost, u.CostCredits, out totalUpgradeCost))
                {
                    errors.Add("Total upgrade cost overflows.");
                }

                if (u.EffectValue <= 0)
                {
                    errors.Add($"Upgrade '{u.Id}' must have a positive EffectValue.");
                }

                if (!string.IsNullOrEmpty(u.RequiresUpgradeId) && FindUpgrade(u.RequiresUpgradeId) == null)
                {
                    errors.Add($"Upgrade '{u.Id}' requires unknown upgrade '{u.RequiresUpgradeId}'.");
                }

                if (u.Effect == UpgradeEffectKind.JetpackSpeedPercent && (u.EffectValue < 100 || u.EffectValue > 500))
                {
                    errors.Add($"Upgrade '{u.Id}': jetpack speed must be 100–500 percent.");
                }

                if (!Enum.IsDefined(typeof(UpgradeEffectKind), u.Effect))
                {
                    errors.Add($"Upgrade '{u.Id}' has an unknown effect.");
                }

                if (HasPrerequisiteCycle(u))
                {
                    errors.Add($"Upgrade '{u.Id}' can never be bought: its prerequisites form a loop.");
                }
            }

            ValidateWrecksAndTools(errors);
            ValidateDrones(errors);
            ValidateHazards(errors);
            ResearchValidation.Validate(this, errors);
            EquipmentValidation.Validate(this, errors);
            ProgressionCheck.ValidateSectors(this, errors);

            // M4: with sectors, the dead-end check is a simulation of the whole progression
            // (cargo size, cutter and sector unlocks all gate what can be collected).
            if (Sectors != null && Sectors.Count > 0)
            {
                if (errors.Count == 0)
                {
                    ProgressionCheck.Simulate(this, errors);
                }

                return errors;
            }

            // Progression dead-end check: the finite field must pay for every upgrade, and the small
            // debris alone must pay for the cutter (the wrecks cannot be opened without it).
            // The prototype field is small and deterministic, so its exact value is computed;
            // for huge fields only the guaranteed minimum (every piece of the cheapest type) is used.
            if (errors.Count == 0 && DebrisCount > 0 && DebrisCount <= ExactFieldCheckLimit)
            {
                long smallUnits = 0;
                bool overflow = false;
                foreach (var spawn in DebrisFieldGenerator.Generate(this))
                {
                    overflow |= !SafeMath.TryAdd(smallUnits, spawn.Units, out smallUnits);
                }

                long wreckUnits = 0;
                foreach (var wreck in WreckFieldGenerator.Generate(this, DebrisCount).Wrecks)
                {
                    overflow |= !SafeMath.TryAdd(wreckUnits, wreck.Units, out wreckUnits);
                }

                if (!overflow
                    && SafeMath.TryAdd(smallUnits, wreckUnits, out long fieldUnits)
                    && SafeMath.TryMultiply(fieldUnits, CreditsPerUnit, out long fieldCredits)
                    && SafeMath.TryMultiply(smallUnits, CreditsPerUnit, out long smallCredits))
                {
                    if (fieldCredits < totalUpgradeCost)
                    {
                        errors.Add($"Dead end: the whole field pays only {fieldCredits} credits but upgrades cost {totalUpgradeCost}.");
                    }

                    long cutterCost = CheapestCutterCost();
                    if (EffectiveWreckCount > 0 && cutterCost != long.MaxValue && smallCredits < cutterCost)
                    {
                        errors.Add($"Dead end: the small debris pays only {smallCredits} credits but the cutter needed for the wrecks costs {cutterCost}.");
                    }
                }

                return errors;
            }

            long minUnitsPerPiece = long.MaxValue;
            foreach (var t in DebrisTypes ?? new List<DebrisTypeDefinition>())
            {
                if (t != null && t.Units > 0 && t.SpawnWeight > 0)
                {
                    minUnitsPerPiece = Math.Min(minUnitsPerPiece, t.Units);
                }
            }

            if (minUnitsPerPiece != long.MaxValue && DebrisCount > 0)
            {
                bool okUnits = SafeMath.TryMultiply(minUnitsPerPiece, DebrisCount, out long guaranteedUnits);
                bool okCredits = SafeMath.TryMultiply(guaranteedUnits, CreditsPerUnit, out long guaranteedCredits);
                if (okUnits && okCredits && guaranteedCredits < totalUpgradeCost)
                {
                    errors.Add($"Dead end: the field guarantees only {guaranteedCredits} credits but upgrades cost {totalUpgradeCost}.");
                }
            }
            else if (totalUpgradeCost > 0)
            {
                errors.Add("Dead end: upgrades exist but the field contains no collectable debris.");
            }

            return errors;
        }

        private long CheapestCutterCost()
        {
            long best = long.MaxValue;
            foreach (var u in Upgrades ?? new List<UpgradeDefinition>())
            {
                if (u != null && u.Effect == UpgradeEffectKind.CutterTier && u.EffectValue >= 1)
                {
                    best = Math.Min(best, CostWithPrerequisites(u));
                }
            }

            return best;
        }

        private void ValidateWrecksAndTools(List<string> errors)
        {
            if (Tools == null)
            {
                errors.Add("Tool settings are missing.");
            }
            else
            {
                if (!(Tools.MagnetConeHalfAngleDegrees > 0f && Tools.MagnetConeHalfAngleDegrees <= 90f))
                {
                    errors.Add("Tools.MagnetConeHalfAngleDegrees must be in (0, 90].");
                }

                if (!(Tools.CutterRangeMeters > 0f) || float.IsInfinity(Tools.CutterRangeMeters))
                {
                    errors.Add("Tools.CutterRangeMeters must be positive.");
                }

                CheckTierArray(errors, "MagnetRangeByTier", Tools.MagnetRangeByTier);
                CheckTierArray(errors, "MagnetPullSpeedByTier", Tools.MagnetPullSpeedByTier);
                CheckTierArray(errors, "CutterSpeedByTier", Tools.CutterSpeedByTier);
                var l = Tools.Lock;
                if (l == null)
                {
                    errors.Add("Tools.Lock (directional magnet) is missing.");
                }
                else
                {
                    CheckTierArray(errors, "Lock.ConeFullAngleByTier", l.ConeFullAngleByTier);
                    CheckTierArray(errors, "Lock.HoldRangeByTier", l.HoldRangeByTier);
                    foreach (float a in l.ConeFullAngleByTier ?? Array.Empty<float>())
                    {
                        if (!(a > 0f && a < 180f))
                        {
                            errors.Add("Tools.Lock.ConeFullAngleByTier: every angle must be in (0, 180): the magnet never takes debris behind the player.");
                            break;
                        }
                    }

                    for (int i = 0; i < (l.HoldRangeByTier?.Length ?? 0) && i < (Tools.MagnetRangeByTier?.Length ?? 0); i++)
                    {
                        if (l.HoldRangeByTier[i] < Tools.MagnetRangeByTier[i])
                        {
                            errors.Add("Tools.Lock.HoldRangeByTier must not be shorter than MagnetRangeByTier (tier " + (i + 1) + ").");
                        }
                    }

                    if (l.MaxLockedByTier == null || l.MaxLockedByTier.Length == 0 || Array.Exists(l.MaxLockedByTier, n => n < 1))
                    {
                        errors.Add("Tools.Lock.MaxLockedByTier needs at least one value, each ≥ 1.");
                    }

                    if (!(l.PullAcceleration > 0f) || !(l.MaxPullSpeed > 0f) || l.CatchUpFactor < 1f || !(l.CollectDistance > 0f) || l.ArriveRadius < 0f
                        || float.IsInfinity(l.PullAcceleration) || float.IsInfinity(l.MaxPullSpeed) || float.IsInfinity(l.CatchUpFactor))
                    {
                        errors.Add("Tools.Lock: acceleration, speed and collect distance must be positive, CatchUpFactor ≥ 1.");
                    }
                }
            }

            foreach (var u in Upgrades ?? new List<UpgradeDefinition>())
            {
                if (u != null && (u.Effect == UpgradeEffectKind.MagnetTier || u.Effect == UpgradeEffectKind.CutterTier)
                    && u.EffectValue > TierCount(u.Effect, Tools))
                {
                    errors.Add($"Upgrade '{u.Id}': tool tier {u.EffectValue} has no numbers in Tools.");
                }
            }

            if (Wrecks == null)
            {
                errors.Add("Wreck settings are missing.");
                return;
            }

            if (Wrecks.Count < 0 || Wrecks.Count > 1000)
            {
                errors.Add("Wrecks.Count must be 0–1000.");
            }

            if (!(Wrecks.MinDistance > 0f) || !(Wrecks.MaxDistance >= Wrecks.MinDistance) || float.IsInfinity(Wrecks.MaxDistance)
                || !(Wrecks.MaxHeight >= 0f) || !(Wrecks.PartDriftMeters >= 0f)
                || !(Wrecks.RouteClearanceDegrees >= 0f && Wrecks.RouteClearanceDegrees < 170f))
            {
                errors.Add("Wreck placement must satisfy 0 < MinDistance <= MaxDistance, MaxHeight >= 0, PartDriftMeters >= 0, 0 <= RouteClearanceDegrees < 170.");
            }

            var ids = new HashSet<string>();
            foreach (var w in WreckTypes ?? new List<WreckTypeDefinition>())
            {
                if (w == null || string.IsNullOrEmpty(w.Id))
                {
                    errors.Add("Wreck type with empty id.");
                    continue;
                }

                if (!ids.Add(w.Id))
                {
                    errors.Add($"Duplicate wreck type id '{w.Id}'.");
                }

                if (w.AttachmentPoints < 1 || w.AttachmentPoints > WreckTypeDefinition.MaxAttachmentPoints)
                {
                    errors.Add($"Wreck type '{w.Id}' must have 1–{WreckTypeDefinition.MaxAttachmentPoints} attachment points.");
                }

                if (FindDebrisTypeIndex(w.PartTypeId) < 0 || FindDebrisTypeIndex(w.CoreTypeId) < 0)
                {
                    errors.Add($"Wreck type '{w.Id}' uses an unknown debris type for its parts or core.");
                }

                if (!(w.CutSeconds > 0) || !SafeMath.IsFinite(w.CutSeconds))
                {
                    errors.Add($"Wreck type '{w.Id}' must have a positive CutSeconds.");
                }

                if (!(w.Radius > 0f) || float.IsInfinity(w.Radius))
                {
                    errors.Add($"Wreck type '{w.Id}' must have a positive Radius.");
                }
            }

            if (EffectiveWreckCount > 0 && CheapestCutterCost() == long.MaxValue)
            {
                errors.Add("Dead end: there are wrecks but the shop sells no cutter, so they can never be dismantled.");
            }
        }

        private void ValidateDrones(List<string> errors)
        {
            bool sellsDrones = false;
            foreach (var u in Upgrades ?? new List<UpgradeDefinition>())
            {
                sellsDrones |= u != null && (u.Effect == UpgradeEffectKind.DroneCount || u.Effect == UpgradeEffectKind.DroneTier);
            }

            if (Drones == null)
            {
                if (sellsDrones)
                {
                    errors.Add("Drone settings are missing.");
                }

                return;
            }

            CheckTierArray(errors, "SpeedByTier", Drones.SpeedByTier, "Drones");
            CheckTierArray(errors, "RangeByTier", Drones.RangeByTier, "Drones");
            if (!(Drones.PickupSeconds >= 0f) || float.IsInfinity(Drones.PickupSeconds))
            {
                errors.Add("Drones.PickupSeconds must be zero or positive.");
            }

            if (Drones.MaxDrones < 1 || Drones.MaxDrones > 64)
            {
                errors.Add("Drones.MaxDrones must be 1–64.");
            }

            foreach (var u in Upgrades ?? new List<UpgradeDefinition>())
            {
                if (u == null)
                {
                    continue;
                }

                if (u.Effect == UpgradeEffectKind.DroneCount && u.EffectValue > Drones.MaxDrones)
                {
                    errors.Add($"Upgrade '{u.Id}': {u.EffectValue} drones is more than Drones.MaxDrones ({Drones.MaxDrones}).");
                }

                int tiers = Math.Min(Drones.SpeedByTier?.Length ?? 0, Drones.RangeByTier?.Length ?? 0);
                if (u.Effect == UpgradeEffectKind.DroneTier && u.EffectValue > tiers)
                {
                    errors.Add($"Upgrade '{u.Id}': drone tier {u.EffectValue} has no numbers in Drones.");
                }
            }
        }

        private void ValidateHazards(List<string> errors)
        {
            if (!(CargoSpeedPenalty >= 0 && CargoSpeedPenalty <= 0.8))
            {
                errors.Add("CargoSpeedPenalty must be between 0 and 0.8.");
            }

            foreach (var sector in Sectors ?? new List<SectorDefinition>())
            {
                if (sector != null && sector.PieceScale != 0f && !(sector.PieceScale >= 0.5f && sector.PieceScale <= 3f))
                {
                    errors.Add("Sector '" + sector.Id + "': PieceScale must be 0 (= 1) or between 0.5 and 3.");
                }
            }

            var p = Protection;
            bool sellsProtection = false;
            foreach (var u in Upgrades ?? new List<UpgradeDefinition>())
            {
                sellsProtection |= u != null && (u.Effect == UpgradeEffectKind.RadiationShieldTier || u.Effect == UpgradeEffectKind.ArmorTier || u.Effect == UpgradeEffectKind.FlashlightTier);
            }

            if (p == null)
            {
                if (sellsProtection)
                {
                    errors.Add("Protection settings are missing.");
                }
            }
            else
            {
                CheckShareArray(errors, "RadiationShieldByTier", p.RadiationShieldByTier);
                CheckShareArray(errors, "ArmorByTier", p.ArmorByTier);
                CheckTierArray(errors, "FlashlightRangeByTier", p.FlashlightRangeByTier, "Protection");
                if (!(p.BaseFlashlightRange > 0f) || float.IsInfinity(p.BaseFlashlightRange))
                {
                    errors.Add("Protection.BaseFlashlightRange must be positive.");
                }

                if (!(p.RadiationRecoveryPerSecond > 0) || !SafeMath.IsFinite(p.RadiationRecoveryPerSecond))
                {
                    errors.Add("Protection.RadiationRecoveryPerSecond must be positive.");
                }

                if (!(p.RadiationWarningFraction > 0 && p.RadiationWarningFraction < 1))
                {
                    errors.Add("Protection.RadiationWarningFraction must be between 0 and 1.");
                }

                foreach (var u in Upgrades ?? new List<UpgradeDefinition>())
                {
                    if (u == null)
                    {
                        continue;
                    }

                    float[] tiers = u.Effect == UpgradeEffectKind.RadiationShieldTier ? p.RadiationShieldByTier
                        : u.Effect == UpgradeEffectKind.ArmorTier ? p.ArmorByTier
                        : u.Effect == UpgradeEffectKind.FlashlightTier ? p.FlashlightRangeByTier : null;
                    if (tiers != null && u.EffectValue > tiers.Length)
                    {
                        errors.Add($"Upgrade '{u.Id}': protection tier {u.EffectValue} has no numbers in Protection.");
                    }
                }
            }

            foreach (var sector in Sectors ?? new List<SectorDefinition>())
            {
                if (sector == null)
                {
                    continue;
                }

                string name = $"Sector '{sector.Id}'";
                if (!(sector.RadiationPerSecond >= 0) || !SafeMath.IsFinite(sector.RadiationPerSecond))
                {
                    errors.Add($"{name}: RadiationPerSecond must be zero or positive.");
                }
                else if (sector.RadiationPerSecond > 1.0 / 60.0)
                {
                    // Fair-play rule: without any shielding the player must have at least a minute.
                    errors.Add($"{name}: radiation kills in less than 60 s without shielding (RadiationPerSecond <= {1.0 / 60.0:0.####}).");
                }

                if (!(sector.Darkness >= 0f && sector.Darkness <= 1f))
                {
                    errors.Add($"{name}: Darkness must be 0–1.");
                }

                if (!(sector.StormEverySeconds >= 0f) || !(sector.StormSeconds >= 0f) || !(sector.StormWarningSeconds >= 0f)
                    || float.IsInfinity(sector.StormEverySeconds) || !(sector.StormOxygenDamagePerSecond >= 0) || !SafeMath.IsFinite(sector.StormOxygenDamagePerSecond))
                {
                    errors.Add($"{name}: storm numbers must be zero or positive.");
                }
                else if (sector.HasStorms)
                {
                    if (sector.StormSeconds + sector.StormWarningSeconds >= sector.StormEverySeconds)
                    {
                        errors.Add($"{name}: StormSeconds + StormWarningSeconds must be shorter than StormEverySeconds (time to breathe between streams).");
                    }

                    // A full base tank must survive a whole stream without armour: hazards hurt, they do not trap.
                    if (sector.StormOxygenDamagePerSecond * sector.StormSeconds + sector.StormSeconds * OxygenDrainPerSecond >= OxygenCapacitySeconds)
                    {
                        errors.Add($"{name}: one debris stream drains more than a full base oxygen tank.");
                    }
                }
            }
        }

        private static void CheckShareArray(List<string> errors, string name, float[] values)
        {
            if (values == null || values.Length == 0)
            {
                errors.Add($"Protection.{name} needs at least one tier.");
                return;
            }

            foreach (float v in values)
            {
                if (!(v >= 0f && v < 1f))
                {
                    errors.Add($"Protection.{name} values must be 0 or more and below 1.");
                    return;
                }
            }
        }

        private static void CheckTierArray(List<string> errors, string name, float[] values, string owner = "Tools")
        {
            if (values == null || values.Length == 0)
            {
                errors.Add($"{owner}.{name} needs at least one tier.");
                return;
            }

            foreach (float v in values)
            {
                if (!(v > 0f) || float.IsInfinity(v))
                {
                    errors.Add($"{owner}.{name} values must be positive.");
                    return;
                }
            }
        }
    }
}
