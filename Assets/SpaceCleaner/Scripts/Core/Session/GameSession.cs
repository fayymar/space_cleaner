using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    public enum CollectOutcome
    {
        Collected = 0,
        UnknownDebris = 1,
        NotInWorld = 2,
        InventoryFull = 3,

        /// <summary>The piece lies in a sector that is not open yet (M4).</summary>
        SectorLocked = 4,
    }

    public readonly struct RecycleResult
    {
        public readonly bool Success;
        public readonly int Pieces;
        public readonly long Units;
        public readonly long Credits;
        public readonly long Fuel;
        public readonly string FailureReason;

        public RecycleResult(bool success, int pieces, long units, long credits, long fuel, string failureReason)
        {
            Success = success;
            Pieces = pieces;
            Units = units;
            Credits = credits;
            Fuel = fuel;
            FailureReason = failureReason;
        }

        public static RecycleResult Fail(string reason) => new RecycleResult(false, 0, 0, 0, 0, reason);
    }

    /// <summary>
    /// Where the capsule is parked. It flies between these places on autopilot. <see cref="DebrisField"/>
    /// means "at a sector" — which one is <see cref="GameSession.CapsuleSector"/> (0 = landing zone).
    /// </summary>
    public enum CapsuleLocation
    {
        DebrisField = 0,
        MotherShip = 1,
    }

    /// <summary>What the shop shows for one upgrade branch.</summary>
    public readonly struct ShopOffer
    {
        public readonly UpgradeEffectKind Branch;

        /// <summary>Levels of this branch the player owns.</summary>
        public readonly int OwnedLevels;

        public readonly int TotalLevels;

        /// <summary>The next level to buy, or null when the branch is complete.</summary>
        public readonly UpgradeDefinition Next;

        /// <summary>Prerequisites of <see cref="Next"/> are owned.</summary>
        public readonly bool Available;

        public readonly bool Affordable;

        /// <summary>M12: the technology that must be researched before <see cref="Next"/> is sold (null = none).</summary>
        public readonly TechDefinition ResearchNeeded;

        public ShopOffer(UpgradeEffectKind branch, int ownedLevels, int totalLevels, UpgradeDefinition next, bool available, bool affordable,
            TechDefinition researchNeeded = null)
        {
            Branch = branch;
            OwnedLevels = ownedLevels;
            TotalLevels = totalLevels;
            Next = next;
            Available = available;
            Affordable = affordable;
            ResearchNeeded = researchNeeded;
        }

        public bool IsComplete => Next == null;
    }

    /// <summary>Player transform data the Unity layer hands to the save system.</summary>
    public struct PlayerPose
    {
        public Float3 Position;
        public float Yaw;
        public float Pitch;

        public PlayerPose(Float3 position, float yaw, float pitch)
        {
            Position = position;
            Yaw = yaw;
            Pitch = pitch;
        }
    }

    /// <summary>
    /// The whole gameplay state and rules in plain C#. The Unity layer only forwards input
    /// ("player tried to collect id 42", "player is inside the capsule", "the cutter is on point 2
    /// of wreck 5 for 0.016 s") and renders the results.
    ///
    /// Invariants maintained by every operation:
    /// <list type="bullet">
    /// <item>World + Carried + Hauled + Recycled + Attached units are constant (no duplication, no loss);
    /// a wreck is exactly the sum of its parts.</item>
    /// <item>Inventory content equals the ledger's Carried set and never exceeds capacity.</item>
    /// <item>Rewards are paid only when a piece becomes Recycled (<see cref="RecycleCarried"/> or a drone's
    /// delivery), exactly once per piece.</item>
    /// <item>Oxygen stays in [0, capacity]; reaching 0 triggers death, which returns carried
    /// debris to the world but keeps money and upgrades.</item>
    /// </list>
    /// </summary>
    public sealed partial class GameSession
    {
        private readonly GameBalance _balance;
        private readonly DebrisSpawn[] _spawns;
        private readonly WreckSpawn[] _wrecks;
        private readonly int[] _cutMasks;
        private readonly Dictionary<int, double> _cutProgress = new Dictionary<int, double>();

        // M4: sector k (1..) of the balance's Sectors list; index 0 is the landing zone (null here).
        private readonly SectorLayout[] _layouts;
        private readonly int _landingIdCount;
        private readonly int _landingWreckCount;
        private readonly List<DebrisSpawn> _explicitSpawns = new List<DebrisSpawn>();
        private readonly Dictionary<int, int> _explicitIndex = new Dictionary<int, int>();
        private int _unlockedCount;
        private bool _forceUnlockAll;

        private GameSession(GameBalance balance)
        {
            var errors = balance.Validate();
            if (errors.Count > 0)
            {
                throw new ArgumentException("Invalid balance: " + string.Join(" ", errors), nameof(balance));
            }

            _balance = balance.Clone();
            var small = DebrisFieldGenerator.Generate(_balance);
            var layout = WreckFieldGenerator.Generate(_balance, small.Length);
            _spawns = new DebrisSpawn[small.Length + layout.Chunks.Length];
            Array.Copy(small, _spawns, small.Length);
            Array.Copy(layout.Chunks, 0, _spawns, small.Length, layout.Chunks.Length);
            _landingIdCount = _spawns.Length;
            _landingWreckCount = layout.Wrecks.Length;
            SmallDebrisCount = small.Length;

            var smallUnits = new long[small.Length];
            var partUnits = new long[layout.Chunks.Length];
            for (int i = 0; i < _spawns.Length; i++)
            {
                if (i < small.Length)
                {
                    smallUnits[i] = _spawns[i].Units;
                }
                else
                {
                    partUnits[i - small.Length] = _spawns[i].Units;
                }
            }

            var segments = new List<LedgerSegment>
            {
                LedgerSegment.Explicit(0, smallUnits, DebrisLocation.World),
                LedgerSegment.Explicit(0, partUnits, DebrisLocation.Attached),
            };
            var wrecks = new List<WreckSpawn>(layout.Wrecks);
            foreach (var spawn in _spawns)
            {
                AddExplicit(spawn);
            }

            // Sectors beyond the landing zone: chunked small debris, then the parts of their wrecks.
            int sectorCount = _balance.Sectors?.Count ?? 0;
            _layouts = new SectorLayout[sectorCount + 1];
            _clusterSegments = new List<(int cluster, int segment)>[sectorCount + 1];
            int nextId = _landingIdCount;
            for (int k = 1; k <= sectorCount; k++)
            {
                var sector = SectorLayout.Build(_balance, k, nextId, wrecks.Count);
                _layouts[k] = sector;
                _clusterSegments[k] = new List<(int, int)>();
                foreach (var (count, pattern, cluster) in sector.SmallSegmentsWithClusters())
                {
                    // M14: one segment per cluster part (its own recipe); the M4 grid has a single one
                    _clusterSegments[k].Add((cluster, segments.Count));
                    segments.Add(new LedgerSegment(k, count, pattern, DebrisLocation.World, Math.Max(1, sector.PiecesPerChunk)));
                }

                var parts = new long[sector.WreckParts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    parts[i] = sector.WreckParts[i].Units;
                    AddExplicit(sector.WreckParts[i]);
                }

                segments.Add(LedgerSegment.Explicit(k, parts, DebrisLocation.Attached));
                wrecks.AddRange(sector.Wrecks);
                nextId = checked(nextId + sector.IdCount);
            }

            _wrecks = wrecks.ToArray();
            _cutMasks = new int[_wrecks.Length];
            Ledger = new DebrisLedger(segments);
            CreateEndgameIfPresent(); // M15 experiment (feature flag: only when the balance has the sector)
            Inventory = new Inventory(_balance.InventoryBaseCapacityUnits);
            Oxygen = new OxygenTank(_balance.OxygenCapacitySeconds, _balance.OxygenWarningFraction, _balance.OxygenCriticalFraction);
            Wallet = new Wallet();
            Upgrades = new UpgradeState();
            LastOxygenStatus = Oxygen.Status;
            _unlockedCount = CountUnlocked();
            InitResearch();
        }

        private void AddExplicit(DebrisSpawn spawn)
        {
            _explicitIndex[spawn.Id] = _explicitSpawns.Count;
            _explicitSpawns.Add(spawn);
        }

        public event Action<int> DebrisCollected;
        public event Action<RecycleResult> DebrisRecycled;

        /// <summary>Raised on death with the ids that went back into the world.</summary>
        public event Action<IReadOnlyList<int>> PlayerDied;

        public event Action<UpgradeDefinition> UpgradePurchased;
        public event Action<OxygenStatus> OxygenStatusChanged;

        /// <summary>Raised when an attachment point is cut through (and when a wreck falls apart).</summary>
        public event Action<WreckCutResult> WreckPartCut;

        public event Action<ToolKind> ToolSelected;

        /// <summary>Raised when recycling opened a new sector (its index).</summary>
        public event Action<int> SectorUnlocked;

        /// <summary>Shop tab "Скафандр": suit branches in display order.</summary>
        public static readonly UpgradeEffectKind[] ShopBranches =
        {
            UpgradeEffectKind.InventoryCapacity,
            UpgradeEffectKind.OxygenCapacity,
            UpgradeEffectKind.JetpackSpeedPercent,
        };

        /// <summary>Shop tab "Инструменты": tool branches in display order.</summary>
        public static readonly UpgradeEffectKind[] ToolShopBranches =
        {
            UpgradeEffectKind.MagnetTier,
            UpgradeEffectKind.CutterTier,
        };

        /// <summary>M13: the new hand tools, shown in the "Инструменты" tab after the magnet and the cutter.</summary>
        public static readonly UpgradeEffectKind[] EquipmentToolShopBranches =
        {
            UpgradeEffectKind.WinchTier,
            UpgradeEffectKind.GravityTier,
            UpgradeEffectKind.NetTier,
            UpgradeEffectKind.ShredderTier,
        };

        /// <summary>M13 shop tab "Логистика": container and compactor.</summary>
        public static readonly UpgradeEffectKind[] LogisticsShopBranches =
        {
            UpgradeEffectKind.ContainerTier,
            UpgradeEffectKind.CompactorTier,
        };

        /// <summary>M13 shop tab "Индустрия": beacons, recycling station, salvage vessel.</summary>
        public static readonly UpgradeEffectKind[] IndustryShopBranches =
        {
            UpgradeEffectKind.BeaconCount,
            UpgradeEffectKind.BeaconTier,
            UpgradeEffectKind.StationTier,
            UpgradeEffectKind.VesselTier,
        };

        /// <summary>Shop tab "Защита" (M6): protection branches in display order.</summary>
        public static readonly UpgradeEffectKind[] ProtectionShopBranches =
        {
            UpgradeEffectKind.RadiationShieldTier,
            UpgradeEffectKind.ArmorTier,
            UpgradeEffectKind.FlashlightTier,
        };

        /// <summary>Shop tab "Дроны" (M5): drone branches in display order.</summary>
        public static readonly UpgradeEffectKind[] DroneShopBranches =
        {
            UpgradeEffectKind.DroneCount,
            UpgradeEffectKind.DroneTier,
        };

        /// <summary>M13: specialised drones, shown in the "Дроны" tab after the collectors.</summary>
        public static readonly UpgradeEffectKind[] SpecialDroneShopBranches =
        {
            UpgradeEffectKind.HaulerDroneCount,
            UpgradeEffectKind.DismantlerDroneCount,
        };

        /// <summary>Shop tab "Scanner and lab" (M12).</summary>
        public static readonly UpgradeEffectKind[] ScannerShopBranches =
        {
            UpgradeEffectKind.ScannerTier,
            UpgradeEffectKind.LabSlots,
        };

        /// <summary>Hotbar order: key 1 = hands, 2 = magnet, 3 = cutter.</summary>
        public static readonly ToolKind[] Hotbar = { ToolKind.Hands, ToolKind.Magnet, ToolKind.Cutter };

        public GameBalance Balance => _balance;

        /// <summary>The landing zone: its small debris (ids below <see cref="SmallDebrisCount"/>), then its wreck parts. Index = id.</summary>
        public IReadOnlyList<DebrisSpawn> Spawns => _spawns;

        /// <summary>
        /// Pieces that get their own GameObject for the whole game: the landing zone and the parts of every
        /// wreck in every sector. The chunked small debris of the other sectors is streamed instead.
        /// </summary>
        public IReadOnlyList<DebrisSpawn> ExplicitSpawns => _explicitSpawns;

        /// <summary>Small debris of the landing zone.</summary>
        public int SmallDebrisCount { get; }
        public IReadOnlyList<WreckSpawn> Wrecks => _wrecks;
        public DebrisLedger Ledger { get; }
        public Inventory Inventory { get; }
        public OxygenTank Oxygen { get; }
        public Wallet Wallet { get; }
        public UpgradeState Upgrades { get; }

        /// <summary>What the player has seen and decided in the story (M7). Run by <see cref="StoryDirector"/>.</summary>
        public StoryState Story { get; } = new StoryState();

        public long Deaths { get; private set; }
        public double PlayTimeSeconds { get; private set; }
        public OxygenStatus LastOxygenStatus { get; private set; }

        /// <summary>
        /// Where the capsule is (or is flying to). The Unity layer sets it when the autopilot
        /// starts, so a save made mid-flight resumes at the destination.
        /// </summary>
        public CapsuleLocation CapsuleLocation { get; private set; }

        /// <summary>Sector the capsule is parked at (or flying to) when <see cref="CapsuleLocation"/> is DebrisField.</summary>
        public int CapsuleSector { get; private set; }

        /// <summary>Jetpack speed factor from upgrades: 1 = base, 1.25 = 25 % faster.</summary>
        public double JetpackSpeedMultiplier { get; private set; } = 1.0;

        /// <summary>M9: 1 with an empty hold, down to 1 − CargoSpeedPenalty with a full one.</summary>
        public double CargoSpeedFactor
        {
            get
            {
                double fill = Inventory.CapacityUnits > 0 ? Math.Min(1.0, (double)Inventory.UsedUnits / Inventory.CapacityUnits) : 0.0;
                return 1.0 - _balance.CargoSpeedPenalty * fill;
            }
        }

        /// <summary>Speed multiplier the player actually flies with: jetpack upgrades times the cargo load.</summary>
        public double FlightSpeedMultiplier => JetpackSpeedMultiplier * CargoSpeedFactor;

        /// <summary>Owned magnet tier (0 = not bought).</summary>
        public int MagnetTier { get; private set; }

        /// <summary>Owned cutter tier (0 = not bought).</summary>
        public int CutterTier { get; private set; }

        public ToolKind SelectedTool { get; private set; } = ToolKind.Hands;

        public float MagnetRange => TierValue(_balance.Tools.MagnetRangeByTier, MagnetTier);
        public float MagnetPullSpeed => TierValue(_balance.Tools.MagnetPullSpeedByTier, MagnetTier);
        /// <summary>Half-angle of the capture cone of the owned magnet (data version 7: per tier, 45° on the first magnet).</summary>
        public float MagnetConeHalfAngle => MagnetLockStats.HalfAngleDegrees;

        /// <summary>The lock magnet numbers of the owned tier (cone, ranges, lock slots, pull).</summary>
        public MagnetStats MagnetLockStats => MagnetStats.For(_balance.Tools, MagnetTier);
        public float CutterRange => _balance.Tools.CutterRangeMeters;

        /// <summary>Cutting speed factor of the owned cutter (0 without a cutter).</summary>
        public float CutterSpeed => TierValue(_balance.Tools.CutterSpeedByTier, CutterTier);

        public double CleanedFraction => Ledger.CleanedFraction;
        public double FuelProgress => Math.Min(1.0, (double)Wallet.Fuel / _balance.FuelReturnTarget);

        public static GameSession CreateNew(GameBalance balance)
        {
            if (balance == null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            return new GameSession(balance);
        }

        /// <summary>
        /// After <see cref="TryRestore"/>: true if the player pose stored in the save can be used (finite, and the
        /// capsule is still where it was). False for new sessions.
        /// </summary>
        public bool SavedPoseUsable { get; private set; }

        /// <summary>
        /// Restores a session. Returns null and an explanation if the save does not fit this
        /// world (different seed or debris count) or is internally inconsistent; the caller then
        /// tries the backup and moves an unusable file aside (<see cref="SaveFileStore.SetAside"/>).
        /// </summary>
        public static GameSession TryRestore(GameBalance balance, SaveData save, out string error)
        {
            error = null;
            if (balance == null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            if (save == null)
            {
                error = "No save data.";
                return null;
            }

            if (save.WorldSeed != balance.WorldSeed || save.DebrisCount != balance.DebrisCount)
            {
                error = $"Save belongs to another world (seed {save.WorldSeed}, {save.DebrisCount} debris).";
                return null;
            }

            if (save.Credits < 0 || save.Fuel < 0 || save.Components < 0 || save.Deaths < 0)
            {
                error = "Save has negative resources.";
                return null;
            }

            // M11: a broken player position no longer rejects the whole save (it only says where the player
            // floats); SavedPoseUsable is false and the game respawns the player at the capsule instead.
            if (!SafeMath.IsFinite(save.OxygenSeconds) || !SafeMath.IsFinite(save.PlayTimeSeconds))
            {
                error = "Save has non-finite numbers.";
                return null;
            }

            var session = new GameSession(balance);
            int idCount = session._landingIdCount;
            int landingWrecks = session._landingWreckCount;
            int landingParts = idCount - session.SmallDebrisCount;

            // Landing zone wrecks: one bit mask per wreck. A save without wreck data (M1/M2) has every wreck intact.
            var masks = save.WreckCutMasks ?? new List<int>();
            bool anyCut = masks.Exists(m => m != 0);
            if (masks.Count > 0 && (masks.Count != landingWrecks || save.WreckChunkCount != landingParts))
            {
                if (anyCut)
                {
                    error = "Save belongs to another wreck layout.";
                    return null;
                }

                masks = new List<int>();
            }

            var released = new HashSet<int>();
            for (int w = 0; w < masks.Count; w++)
            {
                if (!session.TryApplyMask(w, masks[w], released))
                {
                    error = $"Save has an invalid cut mask for wreck {w}.";
                    return null;
                }
            }

            if (!IdRangeCodec.TryDecode(save.RecycledRanges, idCount, out var recycled))
            {
                error = "Save has invalid recycled ranges.";
                return null;
            }

            var recycledSet = new HashSet<int>(recycled);
            var carriedSet = new HashSet<int>();
            var carriedOrder = new List<int>();
            foreach (int id in save.CarriedIds ?? new List<int>())
            {
                if (id < 0 || id >= idCount || recycledSet.Contains(id) || !carriedSet.Add(id))
                {
                    error = $"Save has invalid carried id {id}.";
                    return null;
                }

                carriedOrder.Add(id);
            }

            // Sectors beyond the landing zone, matched by id. A sector whose layout changed in the config
            // starts fresh (its ids would mean other pieces now); the rest of the save is kept.
            var seenSectors = new HashSet<string>();
            foreach (var saved in save.Sectors ?? new List<SectorSaveData>())
            {
                var entry = saved;
                if (entry == null || !seenSectors.Add(entry.Id ?? string.Empty))
                {
                    error = "Save lists a sector twice.";
                    return null;
                }

                int k = session.FindSector(entry.Id);
                if (k <= 0)
                {
                    session._restoreNotes.Add($"Sector '{entry.Id}' is no longer in the config; its progress was dropped.");
                    continue;
                }

                var layout = session._layouts[k];
                if (entry.Fingerprint != layout.Fingerprint())
                {
                    // M14: an even-grid save of a now clustered sector is carried over (cleaned share and places kept)
                    var migrated = session.MigrateLegacySector(k, entry);
                    if (migrated == null)
                    {
                        session._restoreNotes.Add($"Sector '{entry.Id}' was changed in the config; it starts fresh.");
                        continue;
                    }

                    entry = migrated;
                }

                var sectorMasks = entry.WreckCutMasks ?? new List<int>();
                if (sectorMasks.Count > layout.Wrecks.Length)
                {
                    error = $"Save has too many wreck masks for sector '{entry.Id}'.";
                    return null;
                }

                for (int w = 0; w < sectorMasks.Count; w++)
                {
                    if (!session.TryApplyMask(layout.Wrecks[w].Id, sectorMasks[w], released))
                    {
                        error = $"Save has an invalid cut mask in sector '{entry.Id}'.";
                        return null;
                    }
                }

                if (!IdRangeCodec.TryDecode(entry.RecycledRanges, layout.IdCount, out var localRecycled))
                {
                    error = $"Save has invalid recycled ranges in sector '{entry.Id}'.";
                    return null;
                }

                foreach (int local in localRecycled)
                {
                    int id = layout.FirstId + local;
                    recycled.Add(id);
                    recycledSet.Add(id);
                }

                foreach (int local in entry.CarriedIds ?? new List<int>())
                {
                    int id = layout.FirstId + local;
                    if (local < 0 || local >= layout.IdCount || recycledSet.Contains(id) || !carriedSet.Add(id))
                    {
                        error = $"Save has invalid carried id {local} in sector '{entry.Id}'.";
                        return null;
                    }

                    carriedOrder.Add(id);
                }
            }

            foreach (int id in recycledSet)
            {
                if (session.IsWreckPart(id) && !released.Contains(id))
                {
                    error = $"Save has wreck part {id} recycled although it was never cut off.";
                    return null;
                }
            }

            foreach (int id in carriedSet)
            {
                if (session.IsWreckPart(id) && !released.Contains(id))
                {
                    error = $"Save has wreck part {id} carried although it was never cut off.";
                    return null;
                }
            }

            foreach (string upgradeId in save.OwnedUpgrades ?? new List<string>())
            {
                var def = session._balance.FindUpgrade(upgradeId);
                if (def == null)
                {
                    // An upgrade removed from the config is ignored rather than breaking the save.
                    continue;
                }

                session.Upgrades.Add(def.Id);
                session.ApplyUpgradeEffect(def);
            }

            session.Ledger.RestoreFrom(released, recycled, new List<int>());

            // Carried debris that no longer fits (capacity lowered in config) goes back to the world.
            // M13: pressed pieces keep their pressed volume.
            var cargoVolumes = session.PreloadCargoVolumes(save);
            foreach (int id in carriedOrder)
            {
                long u = session.Ledger.GetUnits(id);
                long vol = cargoVolumes.TryGetValue(id, out long v) ? Math.Max(1, Math.Min(v, u)) : u;
                if (session.Inventory.CanFit(vol))
                {
                    session.Ledger.TryMove(id, DebrisLocation.World, DebrisLocation.Carried);
                    session.Inventory.TryAdd(id, u, vol);
                }
            }

            session.Wallet.Restore(save.Credits, save.Fuel, save.Components);
            session.Oxygen.SetCurrent(save.OxygenSeconds);
            if (session.Oxygen.IsDepleted)
            {
                session.Oxygen.FillToMax();
            }

            var tool = (ToolKind)save.SelectedTool;
            session.SelectedTool = Enum.IsDefined(typeof(ToolKind), tool) && session.OwnsTool(tool) ? tool : ToolKind.Hands;
            session.CapsuleLocation = Enum.IsDefined(typeof(CapsuleLocation), save.CapsuleLocation)
                ? (CapsuleLocation)save.CapsuleLocation
                : CapsuleLocation.DebrisField;
            int capsuleSector = string.IsNullOrEmpty(save.CapsuleSectorId) ? 0 : session.FindSector(save.CapsuleSectorId);
            session.CapsuleSector = capsuleSector > 0 ? capsuleSector : 0;

            // The saved pose is only meaningful where the capsule was: if its sector is gone from the config the
            // capsule moves to the landing zone and the player, ~1.5 km away without air, must come with it.
            bool capsuleMoved = !string.IsNullOrEmpty(save.CapsuleSectorId) && capsuleSector <= 0;
            session.SavedPoseUsable = save.PlayerPosition.IsFinite && SafeMath.IsFinite(save.PlayerYaw)
                                      && SafeMath.IsFinite(save.PlayerPitch) && !capsuleMoved;
            session._unlockedCount = session.CountUnlocked();
            session.RestoreStory(save);
            string researchError = session.RestoreResearch(save);
            if (researchError != null)
            {
                error = researchError;
                return null;
            }

            session.RestorePda(save); // M16
            string equipmentError = session.RestoreEquipment(save);
            if (equipmentError != null)
            {
                error = equipmentError;
                return null;
            }

            session.Deaths = save.Deaths;
            session.PlayTimeSeconds = Math.Max(0, save.PlayTimeSeconds);
            session.LastOxygenStatus = session.Oxygen.Status;
            return session;
        }

        public SaveData CreateSaveData(PlayerPose pose, string gameVersion)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var data = CreateBaseSaveData(pose, gameVersion);
            double a = sw.Elapsed.TotalMilliseconds;
            WriteResearch(data);
            double b = sw.Elapsed.TotalMilliseconds;
            WriteEquipment(data);
            WritePda(data); // M16
            LastSaveBreakdown = $"base {a:0} ms, research {b - a:0} ms, equipment {sw.Elapsed.TotalMilliseconds - b:0} ms";
            return data;
        }

        /// <summary>M14.1 diagnostics: where the last <see cref="CreateSaveData"/> spent its time.</summary>
        public string LastSaveBreakdown { get; private set; } = string.Empty;

        private SaveData CreateBaseSaveData(PlayerPose pose, string gameVersion)
        {
            return new SaveData
            {
                SchemaVersion = SaveData.CurrentSchemaVersion,
                GameVersion = gameVersion ?? string.Empty,
                WorldSeed = _balance.WorldSeed,
                DebrisCount = _balance.DebrisCount,
                Credits = Wallet.Credits,
                Fuel = Wallet.Fuel,
                Components = Wallet.Components,
                OxygenSeconds = Oxygen.Current,
                Deaths = Deaths,
                PlayTimeSeconds = PlayTimeSeconds,
                OwnedUpgrades = new List<string>(Upgrades.Owned),
                RecycledRanges = IdRangeCodec.Encode(Ledger.GetIds(DebrisLocation.Recycled, 0, _landingIdCount)),
                CarriedIds = LandingCarried(),
                PlayerPosition = pose.Position,
                PlayerYaw = pose.Yaw,
                PlayerPitch = pose.Pitch,
                CapsuleLocation = (int)CapsuleLocation,
                WreckCutMasks = new List<int>(new ArraySegment<int>(_cutMasks, 0, _landingWreckCount)),
                WreckChunkCount = _landingIdCount - SmallDebrisCount,
                SelectedTool = (int)SelectedTool,
                CapsuleSectorId = CapsuleSector > 0 ? _layouts[CapsuleSector].Definition.Id : string.Empty,
                Sectors = CreateSectorSaves(),
                StoryDelivered = new List<string>(Story.Delivered),
                StoryRead = new List<string>(Story.Read),
                StoryChoices = StoryChoicesForSave(),
                StorySecrets = new List<string>(Story.SecretsFound),
                StoryEndings = new List<string>(Story.EndingsSeen),
                StoryTimes = StoryTimesForSave(),
                StoryArchived = new List<string>(Story.Archived),
            };
        }

        private List<string> StoryChoicesForSave()
        {
            var list = new List<string>();
            foreach (var pair in Story.Choices)
            {
                list.Add(pair.Key + ":" + pair.Value);
            }

            list.Sort(string.CompareOrdinal);
            return list;
        }

        private List<string> StoryTimesForSave()
        {
            var list = new List<string>();
            foreach (var pair in Story.DeliveredAt)
            {
                list.Add(pair.Key + ":" + ((long)Math.Max(0, Math.Floor(pair.Value))).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            list.Sort(string.CompareOrdinal);
            return list;
        }

        private void RestoreStory(SaveData save)
        {
            Story.Clear();
            foreach (var pair in save.StoryTimes ?? new List<string>())
            {
                int colon = pair.IndexOf(':');
                if (colon > 0 && long.TryParse(pair.Substring(colon + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long sec))
                {
                    Story.DeliveredAt[pair.Substring(0, colon)] = sec;
                }
            }

            foreach (var id in save.StoryArchived ?? new List<string>())
            {
                Story.Archived.Add(id);
            }

            foreach (var id in save.StoryDelivered ?? new List<string>())
            {
                if (!Story.Delivered.Contains(id))
                {
                    Story.Delivered.Add(id);
                }
            }

            foreach (var id in save.StoryRead ?? new List<string>())
            {
                Story.Read.Add(id);
            }

            foreach (var pair in save.StoryChoices ?? new List<string>())
            {
                int colon = pair.IndexOf(':');
                if (colon > 0)
                {
                    Story.Choices[pair.Substring(0, colon)] = pair.Substring(colon + 1);
                }
            }

            foreach (var id in save.StorySecrets ?? new List<string>())
            {
                if (!Story.SecretsFound.Contains(id))
                {
                    Story.SecretsFound.Add(id);
                }
            }

            foreach (var id in save.StoryEndings ?? new List<string>())
            {
                if (!Story.EndingsSeen.Contains(id))
                {
                    Story.EndingsSeen.Add(id);
                }
            }
        }

        private List<int> LandingCarried()
        {
            var result = new List<int>();
            foreach (int id in Inventory.Items)
            {
                if (id < _landingIdCount)
                {
                    result.Add(id);
                }
            }

            return result;
        }

        private List<SectorSaveData> CreateSectorSaves()
        {
            var result = new List<SectorSaveData>();
            for (int k = 1; k < _layouts.Length; k++)
            {
                var layout = _layouts[k];
                var recycled = Ledger.GetIds(DebrisLocation.Recycled, layout.FirstId, layout.FirstId + layout.IdCount);
                var carried = new List<int>();
                foreach (int id in Inventory.Items)
                {
                    if (layout.OwnsId(id))
                    {
                        carried.Add(id - layout.FirstId);
                    }
                }

                var masks = new List<int>();
                bool anyCut = false;
                foreach (var w in layout.Wrecks)
                {
                    masks.Add(_cutMasks[w.Id]);
                    anyCut |= _cutMasks[w.Id] != 0;
                }

                if (recycled.Count == 0 && carried.Count == 0 && !anyCut)
                {
                    continue; // untouched sector: nothing to remember
                }

                for (int i = 0; i < recycled.Count; i++)
                {
                    recycled[i] -= layout.FirstId;
                }

                result.Add(new SectorSaveData
                {
                    Id = layout.Definition.Id,
                    Fingerprint = layout.Fingerprint(),
                    RecycledRanges = IdRangeCodec.Encode(recycled),
                    CarriedIds = carried,
                    WreckCutMasks = anyCut ? masks : new List<int>(),
                });
            }

            return result;
        }

        // ---------------------------------------------------------------- sectors (M4)

        /// <summary>Landing zone plus the sectors of the config.</summary>
        public int SectorCount => _layouts.Length;

        /// <summary>Layout of a sector beyond the landing zone (null for 0 or an invalid index).</summary>
        public SectorLayout GetSectorLayout(int sector) => sector > 0 && sector < _layouts.Length ? _layouts[sector] : null;

        public bool IsValidSector(int sector) => sector >= 0 && sector < _layouts.Length;

        public string GetSectorName(int sector)
            => sector == 0 ? _balance.LandingSectorName : (IsValidSector(sector) ? _layouts[sector].Definition.DisplayName : "?");

        /// <summary>Centre of a sector in world space (the landing zone is at the origin).</summary>
        public Float3 GetSectorCenter(int sector) => sector > 0 && sector < _layouts.Length ? _layouts[sector].Center : Float3.Zero;

        public long GetSectorTotalUnits(int sector) => Ledger.GetGroupTotal(sector);

        public long GetSectorRecycledUnits(int sector) => Ledger.GetGroupUnits(sector, DebrisLocation.Recycled);

        /// <summary>Recycled share of one sector, 0–1.</summary>
        public double GetSectorCleanedFraction(int sector) => Ledger.GroupCleanedFraction(sector);

        /// <summary>Share of the previous sector that must be recycled to open this one (0 for the landing zone).</summary>
        public double GetUnlockFraction(int sector) => sector > 0 && sector < _layouts.Length ? _layouts[sector].Definition.UnlockCleanFraction : 0;

        /// <summary>
        /// A sector is open when the one before it is open and cleaned to this sector's threshold.
        /// Recycling is permanent, so a sector never closes again.
        /// </summary>
        public bool IsSectorUnlocked(int sector)
        {
            if (sector == 0)
            {
                return true;
            }

            if (!IsValidSector(sector))
            {
                return false;
            }

            return _forceUnlockAll || sector < _unlockedCount || (IsSectorUnlocked(sector - 1)
                && GetSectorCleanedFraction(sector - 1) + 1e-12 >= GetUnlockFraction(sector));
        }

        public int UnlockedSectorCount => CountUnlocked();

        /// <summary>Sector of a debris id.</summary>
        public int SectorOf(int debrisId) => Ledger.GroupOf(debrisId);

        /// <summary>Sector index by config id (0 for the landing zone's empty id), or -1.</summary>
        public int FindSector(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return 0;
            }

            for (int k = 1; k < _layouts.Length; k++)
            {
                if (_layouts[k].Definition.Id == id)
                {
                    return k;
                }
            }

            return -1;
        }

        /// <summary>Wrecks of one sector: first global wreck id and count.</summary>
        public (int first, int count) GetSectorWrecks(int sector)
        {
            if (sector == 0)
            {
                return (0, _landingWreckCount);
            }

            var layout = GetSectorLayout(sector);
            return layout == null || layout.Wrecks.Length == 0 ? (0, 0) : (layout.Wrecks[0].Id, layout.Wrecks.Length);
        }

        public int DestroyedWreckCountIn(int sector)
        {
            var (first, count) = GetSectorWrecks(sector);
            int n = 0;
            for (int w = first; w < first + count; w++)
            {
                if (IsWreckDestroyed(w))
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>Spawn record of any debris id (generated on demand for streamed sectors).</summary>
        public DebrisSpawn GetSpawn(int debrisId)
        {
            if (_explicitIndex.TryGetValue(debrisId, out int index))
            {
                return _explicitSpawns[index];
            }

            for (int k = 1; k < _layouts.Length; k++)
            {
                if (_layouts[k].OwnsId(debrisId))
                {
                    return _layouts[k].GetSpawn(debrisId);
                }
            }

            throw new ArgumentOutOfRangeException(nameof(debrisId), $"Unknown debris id {debrisId}.");
        }

        /// <summary>Debris type of an id, or -1.</summary>
        public int GetDebrisTypeIndex(int debrisId)
        {
            if (_explicitIndex.TryGetValue(debrisId, out int index))
            {
                return _explicitSpawns[index].TypeIndex;
            }

            for (int k = 1; k < _layouts.Length; k++)
            {
                if (_layouts[k].OwnsId(debrisId))
                {
                    return _layouts[k].TypeIndexOf(debrisId);
                }
            }

            return -1;
        }

        /// <summary>True for a piece that belongs to a large wreck (any sector).</summary>
        public bool IsWreckPart(int debrisId) => debrisId >= SmallDebrisCount && _explicitIndex.ContainsKey(debrisId);

        /// <summary>Things the last restore had to drop (a sector changed in the config...). Empty normally.</summary>
        public IReadOnlyList<string> RestoreNotes => _restoreNotes;

        private readonly List<string> _restoreNotes = new List<string>();

        /// <summary>Debug/test aid: opens every sector regardless of cleaning. Not saved.</summary>
        public void ForceUnlockAllSectors()
        {
            _forceUnlockAll = true;
            RaiseNewUnlocks();
        }

        private int CountUnlocked()
        {
            int n = 1;
            while (n < _layouts.Length && IsSectorUnlockedByRule(n))
            {
                n++;
            }

            return n;
        }

        private bool IsSectorUnlockedByRule(int sector)
            => _forceUnlockAll || GetSectorCleanedFraction(sector - 1) + 1e-12 >= GetUnlockFraction(sector);

        private void RaiseNewUnlocks()
        {
            int now = CountUnlocked();
            while (_unlockedCount < now)
            {
                int opened = _unlockedCount;
                _unlockedCount++;
                SectorUnlocked?.Invoke(opened);
            }
        }

        private bool TryApplyMask(int wreckId, int mask, HashSet<int> released)
        {
            if (!IsValidWreck(wreckId))
            {
                return false;
            }

            var wreck = _wrecks[wreckId];
            if (mask < 0 || (mask & ~wreck.FullMask) != 0)
            {
                return false;
            }

            _cutMasks[wreckId] = mask;
            for (int p = 0; p < wreck.PointCount; p++)
            {
                if ((mask & (1 << p)) != 0)
                {
                    released.Add(wreck.PartChunkId(p));
                }
            }

            if (mask == wreck.FullMask)
            {
                released.Add(wreck.CoreChunkId);
            }

            return true;
        }

        // ---------------------------------------------------------------- tools

        public bool OwnsTool(ToolKind tool)
        {
            switch (tool)
            {
                case ToolKind.Hands: return true;
                case ToolKind.Magnet: return MagnetTier > 0;
                case ToolKind.Cutter: return CutterTier > 0;
                case ToolKind.Winch: return WinchTier > 0;
                case ToolKind.GravityCollector: return GravityTier > 0;
                case ToolKind.CaptureNet: return NetTier > 0;
                case ToolKind.Shredder: return ShredderTier > 0;
                default: return false;
            }
        }

        /// <summary>
        /// Switches the tool in hand. Returns false (and keeps the current one) for a tool not bought yet or not in the
        /// loadout (M13: the hands are always there; other tools are taken along via the ship's equipment terminal).
        /// </summary>
        public bool TrySelectTool(ToolKind tool)
        {
            if (!Enum.IsDefined(typeof(ToolKind), tool) || !OwnsTool(tool) || !IsInLoadout(tool))
            {
                return false;
            }

            if (SelectedTool != tool)
            {
                SelectedTool = tool;
                ToolSelected?.Invoke(tool);
            }

            return true;
        }

        /// <summary>True when the magnet may pull this piece now: it floats in space and fits into the cargo.</summary>
        public bool CanMagnetPull(int debrisId)
        {
            return MagnetTier > 0 && Ledger.IsValidId(debrisId)
                && Ledger.GetLocation(debrisId) == DebrisLocation.World
                && IsSectorUnlocked(Ledger.GroupOf(debrisId))
                && Inventory.CanFit(Ledger.GetUnits(debrisId));
        }

        // ---------------------------------------------------------------- wrecks

        public bool IsValidWreck(int wreckId) => wreckId >= 0 && wreckId < _wrecks.Length;

        public WreckTypeDefinition GetWreckType(int wreckId) => IsValidWreck(wreckId) ? _balance.WreckTypes[_wrecks[wreckId].TypeIndex] : null;

        public int GetCutMask(int wreckId) => IsValidWreck(wreckId) ? _cutMasks[wreckId] : 0;

        public bool IsPointCut(int wreckId, int point)
            => IsValidWreck(wreckId) && point >= 0 && point < _wrecks[wreckId].PointCount && (_cutMasks[wreckId] & (1 << point)) != 0;

        /// <summary>True when every attachment point of the wreck is cut and it fell apart.</summary>
        public bool IsWreckDestroyed(int wreckId) => IsValidWreck(wreckId) && _cutMasks[wreckId] == _wrecks[wreckId].FullMask;

        public int DestroyedWreckCount
        {
            get
            {
                int n = 0;
                for (int w = 0; w < _wrecks.Length; w++)
                {
                    if (_cutMasks[w] == _wrecks[w].FullMask)
                    {
                        n++;
                    }
                }

                return n;
            }
        }

        /// <summary>Progress of the current cut of one point, 0–1 (kept while the game runs, not saved).</summary>
        public double GetCutProgress(int wreckId, int point)
            => _cutProgress.TryGetValue(ProgressKey(wreckId, point), out double p) ? p : (IsPointCut(wreckId, point) ? 1.0 : 0.0);

        /// <summary>Seconds one point of this wreck takes with the owned cutter (infinity without a cutter).</summary>
        public double CutSecondsFor(int wreckId)
        {
            var type = GetWreckType(wreckId);
            float speed = CutterSpeed;
            return type == null || !(speed > 0f) ? double.PositiveInfinity : type.CutSeconds / speed;
        }

        /// <summary>
        /// Advances cutting one attachment point by <paramref name="deltaSeconds"/> of held trigger.
        /// When the point is cut through, its part (and with the last point also the core) moves from
        /// Attached to World: the units were in the ledger all along, nothing is created.
        /// </summary>
        public CutOutcome TickCut(int wreckId, int point, double deltaSeconds)
        {
            if (!IsValidWreck(wreckId) || point < 0 || point >= _wrecks[wreckId].PointCount)
            {
                return CutOutcome.InvalidTarget;
            }

            if (!IsSectorUnlocked(_wrecks[wreckId].SectorIndex))
            {
                return CutOutcome.SectorLocked;
            }

            if (CutterTier <= 0)
            {
                return CutOutcome.NoCutter;
            }

            if (SelectedTool != ToolKind.Cutter)
            {
                return CutOutcome.ToolNotSelected;
            }

            if (IsPointCut(wreckId, point))
            {
                return CutOutcome.AlreadyCut;
            }

            if (!(deltaSeconds > 0) || !SafeMath.IsFinite(deltaSeconds))
            {
                return CutOutcome.Cutting;
            }

            int key = ProgressKey(wreckId, point);
            _cutProgress.TryGetValue(key, out double progress);
            progress += deltaSeconds / CutSecondsFor(wreckId);
            if (progress < 1.0)
            {
                _cutProgress[key] = progress;
                return CutOutcome.Cutting;
            }

            _cutProgress.Remove(key);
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
                ReleaseWreckComponents(wreckId); // M12: the components inside are salvaged with the core
            }

            return destroyed ? CutOutcome.WreckDestroyed : CutOutcome.PointCut;
        }

        private static int ProgressKey(int wreckId, int point) => wreckId * 64 + point;

        private static float TierValue(float[] values, int tier)
        {
            if (tier <= 0 || values == null || values.Length == 0)
            {
                return 0f;
            }

            return values[Math.Min(tier, values.Length) - 1];
        }

        /// <summary>Tries to pick up one piece of debris into the inventory.</summary>
        public CollectOutcome TryCollect(int debrisId)
        {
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
            if (!Inventory.CanFit(units))
            {
                return CollectOutcome.InventoryFull;
            }

            Ledger.TryMove(debrisId, DebrisLocation.World, DebrisLocation.Carried);
            Inventory.TryAdd(debrisId, units);
            DebrisCollected?.Invoke(debrisId);
            return CollectOutcome.Collected;
        }

        /// <summary>
        /// Burns everything in the inventory and pays credits and fuel. All-or-nothing: rewards are
        /// computed and checked for overflow before anything changes.
        /// </summary>
        public RecycleResult RecycleCarried()
        {
            if (Inventory.IsEmpty)
            {
                return RecycleResult.Fail("Inventory is empty.");
            }

            var items = Inventory.Items;
            long units = 0;
            foreach (int id in items)
            {
                if (Ledger.GetLocation(id) != DebrisLocation.Carried)
                {
                    return RecycleResult.Fail($"Debris {id} is not carried.");
                }

                if (!SafeMath.TryAdd(units, Ledger.GetUnits(id), out units))
                {
                    return RecycleResult.Fail("Unit overflow.");
                }
            }

            var quote = QuotePayout(units, RecycleChannel.Capsule); // M18: the one payout formula
            long credits = quote.Credits, fuel = quote.Fuel;
            if (!quote.Ok || !Wallet.CanAdd(ResourceKind.Credits, credits) || !Wallet.CanAdd(ResourceKind.Fuel, fuel))
            {
                return RecycleResult.Fail("Reward overflow.");
            }

            var taken = Inventory.TakeAll();
            foreach (int id in taken)
            {
                Ledger.TryMove(id, DebrisLocation.Carried, DebrisLocation.Recycled);
            }

            Pay(quote);
            var result = new RecycleResult(true, taken.Count, units, credits, fuel, null);
            DebrisRecycled?.Invoke(result);
            RaiseNewUnlocks();
            return result;
        }

        /// <summary>
        /// Advances time: drains oxygen outside the capsule, refills inside. Triggers death when
        /// oxygen runs out. Returns true if the player died during this step.
        /// </summary>
        public bool Tick(double deltaSeconds, bool insideCapsule) => Tick(deltaSeconds, insideCapsule, -1);

        /// <summary>
        /// Advances time. <paramref name="insideCapsule"/> = in an oxygen zone (capsule or ship).
        /// <paramref name="sector"/> is where the player floats (-1 = open space): its hazards apply
        /// outside the oxygen zones (M6). Returns true if the player died during this step.
        /// </summary>
        public bool Tick(double deltaSeconds, bool insideCapsule, int sector)
        {
            if (!(deltaSeconds > 0) || !SafeMath.IsFinite(deltaSeconds))
            {
                return false;
            }

            PlayTimeSeconds += deltaSeconds;
            TickResearch(deltaSeconds);
            if (insideCapsule)
            {
                Oxygen.Refill(deltaSeconds, _balance.OxygenRefillPerSecond);
            }
            else
            {
                Oxygen.Drain(deltaSeconds, _balance.OxygenDrainPerSecond);
            }

            TickHazards(deltaSeconds, insideCapsule, sector);

            bool died = false;
            if (Oxygen.IsDepleted)
            {
                LastDeathCause = DeathCause.Oxygen;
                Die();
                died = true;
            }
            else if (RadiationDose >= 1.0)
            {
                LastDeathCause = DeathCause.Radiation;
                Die();
                died = true;
            }

            UpdateOxygenStatus();
            return died;
        }

        /// <summary>
        /// Death: everything carried goes back to its place in the world, oxygen is refilled,
        /// credits, fuel and upgrades are kept. The Unity layer moves the player to the capsule.
        /// </summary>
        public IReadOnlyList<int> Die()
        {
            var returned = Inventory.TakeAll();
            foreach (int id in returned)
            {
                Ledger.TryMove(id, DebrisLocation.Carried, DebrisLocation.World);
            }

            // M13: what a hand tool held in flight (net bundle, harpoon) floats free; equipment stores keep their cargo.
            ReleaseAllCaptured();
            if (Container != null)
            {
                Container.Feeding = false;
            }

            Oxygen.FillToMax();
            RadiationDose = 0;
            Deaths++;
            PiecesReturnedToWorld(); // M14.1: drones, beacons and the vessel see the returned pieces again
            UpdateOxygenStatus();
            PlayerDied?.Invoke(returned);
            return returned;
        }

        /// <summary>
        /// M15.1/M16: what <see cref="TryPurchaseUpgrade"/> would answer right now, without buying.
        /// <see cref="PurchaseOutcome.Purchased"/> means "can be bought now". The single authority for the shop, the
        /// HUD indicator and the PDA catalogue, so they never disagree.
        /// </summary>
        public PurchaseOutcome CheckPurchase(string upgradeId)
        {
            var def = _balance.FindUpgrade(upgradeId);
            if (def == null)
            {
                return PurchaseOutcome.UnknownUpgrade;
            }

            if (Upgrades.IsOwned(def.Id))
            {
                return PurchaseOutcome.AlreadyOwned;
            }

            if (!string.IsNullOrEmpty(def.RequiresUpgradeId) && !Upgrades.IsOwned(def.RequiresUpgradeId))
            {
                return PurchaseOutcome.MissingPrerequisite;
            }

            // M12: equipment of an advanced technology is sold only after its research.
            var tech = Research.TechForUpgrade(def.Id);
            if (tech != null && !IsTechUnlockedForPurchase(tech))
            {
                return PurchaseOutcome.ResearchRequired;
            }

            if (Wallet.Credits < def.CostCredits)
            {
                return PurchaseOutcome.NotEnoughCredits;
            }

            // M12 (audit D1): never let a purchase make an essential tool unaffordable for good.
            if (EssentialStarvedBy(def) != null)
            {
                return PurchaseOutcome.ReservedForEssential;
            }

            return PurchaseOutcome.Purchased;
        }

        public PurchaseOutcome TryPurchaseUpgrade(string upgradeId)
        {
            var check = CheckPurchase(upgradeId);
            if (check != PurchaseOutcome.Purchased)
            {
                return check;
            }

            var def = _balance.FindUpgrade(upgradeId);
            if (!Wallet.TrySpend(ResourceKind.Credits, def.CostCredits))
            {
                return PurchaseOutcome.NotEnoughCredits;
            }

            Upgrades.Add(def.Id);
            ApplyUpgradeEffect(def);
            UpgradePurchased?.Invoke(def);
            return PurchaseOutcome.Purchased;
        }

        /// <summary>Records where the capsule is parked or heading. Invalid values are ignored.</summary>
        public void SetCapsuleLocation(CapsuleLocation location)
        {
            if (Enum.IsDefined(typeof(CapsuleLocation), location))
            {
                RecallDrones();
                CapsuleLocation = location;
                if (location == CapsuleLocation.DebrisField)
                {
                    CapsuleSector = 0;
                }
            }
        }

        /// <summary>Parks (or sends) the capsule at a sector. Returns false for an unknown or closed sector.</summary>
        public bool SetCapsuleSector(int sector)
        {
            if (!IsValidSector(sector) || !IsSectorUnlocked(sector))
            {
                return false;
            }

            if (CapsuleLocation != CapsuleLocation.DebrisField || CapsuleSector != sector)
            {
                RecallDrones();
            }

            CapsuleLocation = CapsuleLocation.DebrisField;
            CapsuleSector = sector;
            return true;
        }

        /// <summary>Shop state of one branch: owned levels and the next level, in config order.</summary>
        public ShopOffer GetShopOffer(UpgradeEffectKind branch)
        {
            int owned = 0;
            int total = 0;
            UpgradeDefinition next = null;
            foreach (var u in _balance.Upgrades)
            {
                if (u.Effect != branch)
                {
                    continue;
                }

                total++;
                if (Upgrades.IsOwned(u.Id))
                {
                    owned++;
                }
                else if (next == null)
                {
                    next = u;
                }
            }

            bool available = next != null && (string.IsNullOrEmpty(next.RequiresUpgradeId) || Upgrades.IsOwned(next.RequiresUpgradeId));
            var tech = next != null ? Research.TechForUpgrade(next.Id) : null;
            bool needsResearch = tech != null && !IsTechUnlockedForPurchase(tech);
            available &= !needsResearch;
            bool affordable = next != null && Wallet.Credits >= next.CostCredits;
            return new ShopOffer(branch, owned, total, next, available, affordable, needsResearch ? tech : null);
        }

        /// <summary>Buys the next level of a shop branch.</summary>
        public PurchaseOutcome TryPurchaseBranch(UpgradeEffectKind branch)
        {
            var offer = GetShopOffer(branch);
            if (offer.Next == null)
            {
                return offer.TotalLevels == 0 ? PurchaseOutcome.UnknownUpgrade : PurchaseOutcome.AlreadyOwned;
            }

            return TryPurchaseUpgrade(offer.Next.Id);
        }

        /// <summary>The next upgrade that can be bought (not owned, prerequisites met), or null.</summary>
        public UpgradeDefinition NextAvailableUpgrade()
        {
            foreach (var u in _balance.Upgrades)
            {
                if (!Upgrades.IsOwned(u.Id) && (string.IsNullOrEmpty(u.RequiresUpgradeId) || Upgrades.IsOwned(u.RequiresUpgradeId)))
                {
                    return u;
                }
            }

            return null;
        }

        /// <summary>
        /// M15.1 HUD indicator: shop upgrades that <see cref="TryPurchaseUpgrade"/> would sell right now (not owned,
        /// prerequisite owned, research done, enough credits, not reserved for an essential tool). Same rules, no
        /// side effects; the purchase itself still happens only at the ship's shop.
        /// </summary>
        public int CountPurchasableUpgrades()
        {
            int n = 0;
            foreach (var def in _balance.Upgrades)
            {
                if (CheckPurchase(def.Id) == PurchaseOutcome.Purchased)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>Full consistency check, used by tests and the debug overlay.</summary>
        public bool CheckInvariants(out string problem)
        {
            problem = null;
            if (!Ledger.CheckInvariant())
            {
                problem = "Ledger totals do not add up.";
                return false;
            }

            if (Inventory.ContentUnits != Ledger.CarriedUnits || Inventory.Count != Ledger.GetIds(DebrisLocation.Carried).Count)
            {
                problem = "Inventory and ledger disagree about carried debris.";
                return false;
            }

            foreach (int id in Inventory.Items)
            {
                if (Ledger.GetLocation(id) != DebrisLocation.Carried)
                {
                    problem = $"Inventory holds {id}, which is not carried.";
                    return false;
                }
            }

            if (Inventory.UsedUnits > Inventory.CapacityUnits)
            {
                problem = "Inventory exceeds capacity.";
                return false;
            }

            if (!CheckEquipmentInvariants(out problem))
            {
                return false;
            }

            if (Wallet.Credits < 0 || Wallet.Fuel < 0 || Wallet.Components < 0)
            {
                problem = "Negative resources.";
                return false;
            }

            foreach (long c in _components)
            {
                if (c < 0)
                {
                    problem = "Negative research components.";
                    return false;
                }
            }

            for (int w = 0; w < _wrecks.Length; w++)
            {
                var wreck = _wrecks[w];
                for (int p = 0; p <= wreck.PointCount; p++)
                {
                    bool cut = p < wreck.PointCount ? (_cutMasks[w] & (1 << p)) != 0 : _cutMasks[w] == wreck.FullMask;
                    bool attached = Ledger.GetLocation(wreck.FirstChunkId + p) == DebrisLocation.Attached;
                    if (cut == attached)
                    {
                        problem = $"Wreck {w} part {p} is {(attached ? "attached" : "free")} but the cut mask says otherwise.";
                        return false;
                    }
                }
            }

            if (!(Oxygen.Current >= 0 && Oxygen.Current <= Oxygen.Capacity))
            {
                problem = "Oxygen out of range.";
                return false;
            }

            return true;
        }

        private void ApplyUpgradeEffect(UpgradeDefinition def)
        {
            switch (def.Effect)
            {
                case UpgradeEffectKind.InventoryCapacity:
                    Inventory.TryRaiseCapacity(def.EffectValue);
                    break;
                case UpgradeEffectKind.OxygenCapacity:
                    if (def.EffectValue > Oxygen.Capacity)
                    {
                        Oxygen.SetCapacity(def.EffectValue);
                    }

                    break;
                case UpgradeEffectKind.JetpackSpeedPercent:
                    JetpackSpeedMultiplier = Math.Max(JetpackSpeedMultiplier, def.EffectValue / 100.0);
                    break;
                case UpgradeEffectKind.MagnetTier:
                    MagnetTier = (int)Math.Max(MagnetTier, Math.Min(def.EffectValue, int.MaxValue));
                    AutoLoadout(ToolKind.Magnet); // M13: a bought tool lands in a free loadout slot
                    break;
                case UpgradeEffectKind.CutterTier:
                    CutterTier = (int)Math.Max(CutterTier, Math.Min(def.EffectValue, int.MaxValue));
                    AutoLoadout(ToolKind.Cutter);
                    break;
                case UpgradeEffectKind.DroneCount:
                    SetDroneCount((int)Math.Max(DroneCount, Math.Min(def.EffectValue, int.MaxValue)));
                    break;
                case UpgradeEffectKind.DroneTier:
                    DroneTier = (int)Math.Max(DroneTier, Math.Min(def.EffectValue, int.MaxValue));
                    InvalidateDroneTargets();
                    break;
                case UpgradeEffectKind.RadiationShieldTier:
                    RadiationShieldTier = (int)Math.Max(RadiationShieldTier, Math.Min(def.EffectValue, int.MaxValue));
                    break;
                case UpgradeEffectKind.ArmorTier:
                    ArmorTier = (int)Math.Max(ArmorTier, Math.Min(def.EffectValue, int.MaxValue));
                    break;
                case UpgradeEffectKind.FlashlightTier:
                    FlashlightTier = (int)Math.Max(FlashlightTier, Math.Min(def.EffectValue, int.MaxValue));
                    break;
                case UpgradeEffectKind.ScannerTier:
                    ScannerTierBought = (int)Math.Max(ScannerTierBought, Math.Min(def.EffectValue, int.MaxValue));
                    break;
                case UpgradeEffectKind.LabSlots:
                    LabSlotsBought = (int)Math.Max(LabSlotsBought, Math.Min(def.EffectValue, ResearchValidation.MaxLabSlots));
                    break;
                default:
                    ApplyEquipmentEffect(def); // M13
                    break;
            }
        }

        private void UpdateOxygenStatus()
        {
            var status = Oxygen.Status;
            if (status != LastOxygenStatus)
            {
                LastOxygenStatus = status;
                OxygenStatusChanged?.Invoke(status);
            }
        }
    }
}
