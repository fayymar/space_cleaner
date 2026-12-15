using System;
using System.Collections.Generic;
using System.Reflection;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// Upgrades a balance saved by an older version of the game to the current defaults without
    /// losing the designer's edits. It is a three-way merge per field: a value still equal to the
    /// old default takes the new default; a value the designer changed is kept. Debris types and
    /// upgrades are matched by id; new ones are added, ones the designer added are kept.
    /// </summary>
    public static class BalanceMigration
    {
        /// <summary>
        /// Version 0/1 = M1 (one upgrade, all debris worth 1 unit). Version 2 = M2 (3×3 suit shop).
        /// Version 3 = M3 (tools, wreck parts, large wrecks). Version 4 = M4 (sectors, bigger cargo levels).
        /// Version 5 = M5–M9 (drones, hazards and protection, story, balance pass).
        /// Version 6 = M12 (technology tree, research components, scanner generations, lab slots).
        /// Version 7 = directional lock magnet (Tools.Lock: wide capture cone, magnetic lock, catch-up pull).
        /// Version 8 = M13 equipment (Equipment block, equipment upgrades, M13 technologies and component sources).
        /// Version 9 = M14 debris clusters (Sector.Clusters), denser landing field, retuned economy.
        /// Version 10 = M14.1 Field.NearCapsuleClusters (0 by default: the start zone itself is unchanged).
        /// </summary>
        public const int CurrentVersion = 10;

        /// <summary>The data-version-9 defaults: today's defaults (version 10 only added a neutral field). Pinned to the v9 hash.</summary>
        public static GameBalance M9Defaults() => GameBalance.CreatePrototypeDefaults();

        /// <summary>The data-version-8 defaults: today's defaults without the M14 density changes. Pinned to the v8 hash.</summary>
        public static GameBalance M8Defaults()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            DensityDefaults.Strip(b);
            return b;
        }

        /// <summary>The data-version-7 defaults: the version-8 ones without the M13 equipment. Pinned to the v7 hash.</summary>
        public static GameBalance M7Defaults()
        {
            var b = M8Defaults();
            EquipmentDefaults.Strip(b);
            return b;
        }

        /// <summary>The M12 defaults (data version 6): today's defaults without the lock magnet block. Pinned to the v6 hash.</summary>
        public static GameBalance M6Defaults()
        {
            var b = M7Defaults();
            b.Tools.Lock = null;
            return b;
        }

        /// <summary>
        /// The M5–M11 defaults (data version 5): today's defaults without the M12 additions. A test pins its dump to
        /// the hash shipped with version 5, so this stays frozen.
        /// </summary>
        public static GameBalance M5Defaults()
        {
            var b = M7Defaults();
            b.Upgrades.RemoveAll(u => u.Effect == UpgradeEffectKind.ScannerTier || u.Effect == UpgradeEffectKind.LabSlots);
            b.Research = new ResearchSettings();
            b.Tools.Lock = null; // data version 7
            return b;
        }

        /// <summary>The M1 defaults exactly as they shipped, frozen for comparison.</summary>
        public static GameBalance M1Defaults()
        {
            var b = new GameBalance();
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "bolt", DisplayName = "Болт", Units = 1, SpawnWeight = 3, MinScale = 0.25f, MaxScale = 0.4f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "wire", DisplayName = "Провод", Units = 1, SpawnWeight = 2, MinScale = 0.35f, MaxScale = 0.6f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "board", DisplayName = "Плата", Units = 1, SpawnWeight = 2, MinScale = 0.35f, MaxScale = 0.55f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "panel", DisplayName = "Обшивка", Units = 1, SpawnWeight = 1.5, MinScale = 0.5f, MaxScale = 0.9f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "tank", DisplayName = "Обломок бака", Units = 1, SpawnWeight = 1, MinScale = 0.5f, MaxScale = 0.8f });
            b.Upgrades.Add(new UpgradeDefinition
            {
                Id = "capacity_1",
                DisplayName = "Грузовая сетка Mk II",
                CostCredits = 20,
                Effect = UpgradeEffectKind.InventoryCapacity,
                EffectValue = 20,
            });
            return b;
        }

        /// <summary>The M2 defaults exactly as they shipped (data version 2), frozen for comparison.</summary>
        public static GameBalance M2Defaults()
        {
            var b = new GameBalance();
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "bolt", DisplayName = "Болт", Units = 1, SpawnWeight = 3, MinScale = 0.25f, MaxScale = 0.4f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "wire", DisplayName = "Провод", Units = 1, SpawnWeight = 2, MinScale = 0.35f, MaxScale = 0.6f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "board", DisplayName = "Плата", Units = 1, SpawnWeight = 2, MinScale = 0.35f, MaxScale = 0.55f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "panel", DisplayName = "Обшивка", Units = 2, SpawnWeight = 1.5, MinScale = 0.5f, MaxScale = 0.9f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "tank", DisplayName = "Обломок бака", Units = 3, SpawnWeight = 1, MinScale = 0.5f, MaxScale = 0.8f });
            Chain(b, UpgradeEffectKind.InventoryCapacity,
                ("capacity_1", "Грузовая сетка Mk II", 20, 20),
                ("capacity_2", "Грузовая сетка Mk III", 40, 30),
                ("capacity_3", "Грузовой контейнер", 70, 45));
            Chain(b, UpgradeEffectKind.OxygenCapacity,
                ("oxygen_1", "Большой баллон кислорода", 15, 180),
                ("oxygen_2", "Сдвоенный баллон кислорода", 30, 240),
                ("oxygen_3", "Регенератор кислорода", 50, 320));
            Chain(b, UpgradeEffectKind.JetpackSpeedPercent,
                ("jetpack_1", "Форсунки ранца", 15, 125),
                ("jetpack_2", "Усиленный ранец", 30, 150),
                ("jetpack_3", "Ранец «Комета»", 50, 180));
            return b;
        }

        /// <summary>The M3 defaults exactly as they shipped (data version 3), frozen for comparison.</summary>
        public static GameBalance M3Defaults()
        {
            var b = M2Defaults();
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "solar_panel", DisplayName = "Солнечная панель", Units = 5, SpawnWeight = 0, MinScale = 1.1f, MaxScale = 1.3f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "hull_section", DisplayName = "Секция корпуса", Units = 7, SpawnWeight = 0, MinScale = 1.1f, MaxScale = 1.3f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "engine_block", DisplayName = "Блок двигателя", Units = 10, SpawnWeight = 0, MinScale = 1.2f, MaxScale = 1.4f });
            b.WreckTypes.Add(new WreckTypeDefinition { Id = "satellite", DisplayName = "Спутник", AttachmentPoints = 4, PartTypeId = "solar_panel", CoreTypeId = "hull_section", CutSeconds = 2.5, Radius = 1.3f });
            b.WreckTypes.Add(new WreckTypeDefinition { Id = "fuel_tank", DisplayName = "Топливный бак", AttachmentPoints = 3, PartTypeId = "hull_section", CoreTypeId = "hull_section", CutSeconds = 3.0, Radius = 1.7f });
            b.WreckTypes.Add(new WreckTypeDefinition { Id = "rocket_stage", DisplayName = "Ступень ракеты", AttachmentPoints = 5, PartTypeId = "hull_section", CoreTypeId = "engine_block", CutSeconds = 3.0, Radius = 1.9f });
            Chain(b, UpgradeEffectKind.MagnetTier,
                ("magnet_1", "Магнит", 20, 1),
                ("magnet_2", "Магнит Mk II", 35, 2),
                ("magnet_3", "Магнитная ловушка", 55, 3));
            Chain(b, UpgradeEffectKind.CutterTier,
                ("cutter_1", "Плазменный резак", 45, 1),
                ("cutter_2", "Резак Mk II", 70, 2),
                ("cutter_3", "Резак «Сверхновая»", 95, 3));
            return b;
        }

        /// <summary>The M4 defaults exactly as they shipped (data version 4), frozen for comparison.</summary>
        public static GameBalance M4Defaults()
        {
            var b = M3Defaults();
            var cargo = new List<UpgradeDefinition>();
            foreach (var u in b.Upgrades)
            {
                if (u.Effect == UpgradeEffectKind.InventoryCapacity)
                {
                    cargo.Add(u);
                }
            }

            int at = b.Upgrades.IndexOf(cargo[cargo.Count - 1]) + 1;
            var more = new GameBalance();
            Chain(more, UpgradeEffectKind.InventoryCapacity,
                ("capacity_4", "Грузовой модуль", 300, 300),
                ("capacity_5", "Грузовой отсек «Баржа»", 1500, 1200),
                ("capacity_6", "Трюм «Кит»", 6000, 4000),
                ("capacity_7", "Трюм «Левиафан»", 30000, 15000),
                ("capacity_8", "Трюм «Гравитон»", 120000, 50000));
            more.Upgrades[0].RequiresUpgradeId = "capacity_3";
            b.Upgrades.InsertRange(at, more.Upgrades);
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
            });
            b.Drones = null; // did not exist yet
            b.Protection = null;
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

        /// <summary>The defaults a config of <paramref name="version"/> was created from.</summary>
        public static GameBalance DefaultsOfVersion(int version)
            => version <= 1 ? M1Defaults() : version == 2 ? M2Defaults() : version == 3 ? M3Defaults() : version == 4 ? M4Defaults() : version == 5 ? M5Defaults()
                : version == 6 ? M6Defaults() : version == 7 ? M7Defaults() : version == 8 ? M8Defaults() : M9Defaults();

        private static void Chain(GameBalance b, UpgradeEffectKind effect, params (string id, string name, long cost, long value)[] levels)
        {
            string previous = string.Empty;
            foreach (var (id, name, cost, value) in levels)
            {
                b.Upgrades.Add(new UpgradeDefinition { Id = id, DisplayName = name, CostCredits = cost, Effect = effect, EffectValue = value, RequiresUpgradeId = previous });
                previous = id;
            }
        }

        /// <summary>
        /// Returns a migrated copy of <paramref name="existing"/>. <paramref name="notes"/> receives
        /// one human-readable line per decision worth reporting (kept edits, added items).
        /// Balances already at <see cref="CurrentVersion"/> are returned as a plain copy.
        /// </summary>
        public static GameBalance Migrate(GameBalance existing, int fromVersion, List<string> notes)
        {
            notes = notes ?? new List<string>();
            var current = GameBalance.CreatePrototypeDefaults();
            if (existing == null)
            {
                notes.Add("No balance found: using the current defaults.");
                return current;
            }

            if (fromVersion >= CurrentVersion)
            {
                return existing.Clone();
            }

            var oldDefaults = DefaultsOfVersion(fromVersion);
            var result = existing.Clone();

            MergeFields(result, oldDefaults, current, "Balance", notes);
            result.Field = result.Field ?? current.Field.Clone();
            MergeFields(result.Field, oldDefaults.Field, current.Field, "Field", notes);

            result.DebrisTypes = MergeById(
                result.DebrisTypes, oldDefaults.DebrisTypes, current.DebrisTypes,
                t => t.Id, t => t.Clone(), "Debris type", notes);
            result.Upgrades = MergeById(
                result.Upgrades, oldDefaults.Upgrades, current.Upgrades,
                u => u.Id, u => u.Clone(), "Upgrade", notes);

            // M3 additions. An asset saved before they existed gets the defaults.
            result.Wrecks = result.Wrecks ?? current.Wrecks.Clone();
            MergeFields(result.Wrecks, oldDefaults.Wrecks, current.Wrecks, "Wrecks", notes);
            result.WreckTypes = MergeById(
                result.WreckTypes, oldDefaults.WreckTypes, current.WreckTypes,
                w => w.Id, w => w.Clone(), "Wreck type", notes);
            result.Tools = result.Tools ?? current.Tools.Clone();
            MergeFields(result.Tools, oldDefaults.Tools, current.Tools, "Tools", notes);
            if (result.Tools.MagnetRangeByTier == null || result.Tools.MagnetRangeByTier.Length == 0)
            {
                result.Tools.MagnetRangeByTier = (float[])current.Tools.MagnetRangeByTier.Clone();
            }

            if (result.Tools.MagnetPullSpeedByTier == null || result.Tools.MagnetPullSpeedByTier.Length == 0)
            {
                result.Tools.MagnetPullSpeedByTier = (float[])current.Tools.MagnetPullSpeedByTier.Clone();
            }

            // version 7: the lock magnet. A config without the block (or with a broken one) gets the defaults.
            if (result.Tools.Lock == null || result.Tools.Lock.ConeFullAngleByTier == null || result.Tools.Lock.ConeFullAngleByTier.Length == 0
                || result.Tools.Lock.HoldRangeByTier == null || result.Tools.Lock.HoldRangeByTier.Length == 0
                || result.Tools.Lock.MaxLockedByTier == null || result.Tools.Lock.MaxLockedByTier.Length == 0)
            {
                result.Tools.Lock = current.Tools.Lock.Clone();
                notes.Add("Tools.Lock: the directional lock magnet was added (wide capture cone, lock, catch-up pull).");
            }

            if (result.Tools.CutterSpeedByTier == null || result.Tools.CutterSpeedByTier.Length == 0)
            {
                result.Tools.CutterSpeedByTier = (float[])current.Tools.CutterSpeedByTier.Clone();
            }

            // M4 additions: sectors are matched by id like upgrades.
            result.Sectors = MergeById(
                result.Sectors, oldDefaults.Sectors, current.Sectors,
                x => x.Id, x => x.Clone(), "Sector", notes);

            // M5 additions: drones. Unity creates the block with its field defaults when an old asset lacks it.
            result.Drones = result.Drones ?? current.Drones.Clone();
            MergeFields(result.Drones, oldDefaults.Drones, current.Drones, "Drones", notes);
            if (result.Drones.SpeedByTier == null || result.Drones.SpeedByTier.Length == 0)
            {
                result.Drones.SpeedByTier = (float[])current.Drones.SpeedByTier.Clone();
            }

            if (result.Drones.RangeByTier == null || result.Drones.RangeByTier.Length == 0)
            {
                result.Drones.RangeByTier = (float[])current.Drones.RangeByTier.Clone();
            }

            // M6 additions: protection. Sector hazard fields are merged with the sectors above.
            result.Protection = result.Protection ?? current.Protection.Clone();
            MergeFields(result.Protection, oldDefaults.Protection, current.Protection, "Protection", notes);
            if (result.Protection.RadiationShieldByTier == null || result.Protection.RadiationShieldByTier.Length == 0)
            {
                result.Protection.RadiationShieldByTier = (float[])current.Protection.RadiationShieldByTier.Clone();
            }

            if (result.Protection.ArmorByTier == null || result.Protection.ArmorByTier.Length == 0)
            {
                result.Protection.ArmorByTier = (float[])current.Protection.ArmorByTier.Clone();
            }

            if (result.Protection.FlashlightRangeByTier == null || result.Protection.FlashlightRangeByTier.Length == 0)
            {
                result.Protection.FlashlightRangeByTier = (float[])current.Protection.FlashlightRangeByTier.Clone();
            }

            // M12 addition: the technology tree. An asset saved before it existed has an empty block (Unity fills the
            // field defaults); it gets the default tree. A tree the designer filled in is kept as it is.
            if (result.Research == null || result.Research.IsEmpty)
            {
                result.Research = current.Research.Clone();
                notes.Add("Research: the M12 technology tree, components and scanner were added.");
            }
            else if (result.Research.Scanner == null || result.Research.Scanner.Generations == 0)
            {
                result.Research.Scanner = current.Research.Scanner.Clone();
            }

            // M13 (data version 8): the equipment block, plus the M13 technologies and component sources when the designer
            // kept the tree (matched by id; designer techs stay). New sources are appended only to an unchanged source list,
            // so the indices of found containers in saves stay valid.
            if (result.Equipment == null || result.Equipment.IsEmpty)
            {
                result.Equipment = current.Equipment.Clone();
                notes.Add("Equipment: the M13 hand tools and industrial equipment were added.");
            }
            else if (oldDefaults.Equipment != null && !oldDefaults.Equipment.IsEmpty)
            {
                MergeFields(result.Equipment, oldDefaults.Equipment, current.Equipment, "Equipment", notes);
            }

            if (fromVersion < 8 && result.Research != null && !result.Research.IsEmpty && current.Research != null)
            {
                foreach (var t in current.Research.Techs)
                {
                    if (result.Research.FindTech(t.Id) == null && t.Id.StartsWith("t_m13_", StringComparison.Ordinal))
                    {
                        result.Research.Techs.Add(t.Clone());
                    }
                }

                int oldCount = oldDefaults.Research?.Sources?.Count ?? -1;
                if (result.Research.Sources != null && result.Research.Sources.Count == oldCount
                    && current.Research.Sources.Count == oldCount + EquipmentDefaults.SourceRuleCount)
                {
                    for (int i = oldCount; i < current.Research.Sources.Count; i++)
                    {
                        result.Research.Sources.Add(current.Research.Sources[i].Clone());
                    }
                }

                notes.Add("Research: the M13 equipment technologies were added.");
            }

            // M14 (data version 9): debris clusters for the default sectors the designer kept (matched by id). A sector the
            // designer added or reshaped keeps the even grid until clusters are set for it in the asset.
            if (fromVersion < 9)
            {
                foreach (var sector in result.Sectors ?? new List<SectorDefinition>())
                {
                    var fresh = current.Sectors.Find(x => x != null && sector != null && x.Id == sector.Id);
                    if (sector != null && (sector.Clusters == null || !sector.Clusters.Enabled) && fresh?.Clusters != null)
                    {
                        sector.Clusters = fresh.Clusters.Clone();
                        notes.Add("Sector '" + sector.Id + "': debris clusters added (M14).");
                    }
                }

                // the station and the vessel come earlier in the tree (only where the designer kept the version-8 node)
                foreach (string id in new[] { "t_m13_station_1", "t_m13_vessel_1" })
                {
                    var mine = result.Research?.FindTech(id);
                    var was = oldDefaults.Research?.FindTech(id);
                    var now = current.Research?.FindTech(id);
                    if (mine != null && was != null && now != null && mine.Tier == was.Tier && mine.ResearchSeconds == was.ResearchSeconds
                        && string.Join(";", mine.RequiresTechIds ?? new List<string>()) == string.Join(";", was.RequiresTechIds ?? new List<string>()))
                    {
                        mine.Tier = now.Tier;
                        mine.ResearchSeconds = now.ResearchSeconds;
                        mine.RequiresTechIds = new List<string>(now.RequiresTechIds);
                        notes.Add("Research: " + id + " moved earlier in the tree (M14).");
                    }
                }
            }

            if (fromVersion < 3)
            {
                FitBaseHoldToTheNewPieces(result, notes);
            }

            if (fromVersion < 5)
            {
                FitStormsToTheOxygenTank(result, notes);
            }

            return result;
        }

        /// <summary>
        /// M11: wreck parts (M3) bring debris types of up to 10 units. An M1/M2 base hold smaller than that was valid
        /// then, but the validation requires every type to fit the base hold, so the whole migration was refused
        /// and the game played the defaults (losing every edit). Only the base hold is raised, to the largest type.
        /// </summary>
        private static void FitBaseHoldToTheNewPieces(GameBalance balance, List<string> notes)
        {
            long largest = 0;
            foreach (var t in balance.DebrisTypes ?? new List<DebrisTypeDefinition>())
            {
                if (t != null && t.Units > largest)
                {
                    largest = t.Units;
                }
            }

            if (balance.InventoryBaseCapacityUnits > 0 && balance.InventoryBaseCapacityUnits < largest)
            {
                notes.Add("InventoryBaseCapacityUnits raised from " + balance.InventoryBaseCapacityUnits.ToString(System.Globalization.CultureInfo.InvariantCulture)
                          + " to " + largest.ToString(System.Globalization.CultureInfo.InvariantCulture) + " so the new wreck parts fit the base hold.");
                balance.InventoryBaseCapacityUnits = largest;
            }
        }

        /// <summary>
        /// Debris streams (M6) are new to configs older than version 5. Their defaults assume the default
        /// oxygen tank; when the designer made the tank smaller, a stream would drain it completely, which the
        /// validation forbids, and the whole migration would be refused. The new storm numbers are made gentler
        /// instead, so one stream takes at most 80 % of the designer's full tank; the designer's own values stay.
        /// </summary>
        private static void FitStormsToTheOxygenTank(GameBalance balance, List<string> notes)
        {
            double tank = balance.OxygenCapacitySeconds;
            double drain = balance.OxygenDrainPerSecond;
            if (!(tank > 0) || !SafeMath.IsFinite(tank) || !(drain >= 0) || !SafeMath.IsFinite(drain) || balance.Sectors == null)
            {
                return; // the validation reports the broken tank itself
            }

            double budget = tank * 0.8;
            foreach (var sector in balance.Sectors)
            {
                if (sector == null || !sector.HasStorms
                    || sector.StormOxygenDamagePerSecond * sector.StormSeconds + sector.StormSeconds * drain < tank)
                {
                    continue;
                }

                if (sector.StormSeconds * drain >= budget)
                {
                    sector.StormSeconds = (float)(tank * 0.5 / drain);
                }

                sector.StormOxygenDamagePerSecond = Math.Max(0.0, (budget - sector.StormSeconds * drain) / sector.StormSeconds);
                notes.Add("Sector '" + sector.Id + "': debris streams made gentler to fit your oxygen tank of "
                          + tank.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s.");
            }
        }

        private static List<T> MergeById<T>(List<T> existing, List<T> oldDefaults, List<T> newDefaults,
            Func<T, string> id, Func<T, T> clone, string label, List<string> notes) where T : class
        {
            var byId = new Dictionary<string, T>();
            foreach (var item in existing ?? new List<T>())
            {
                if (item != null && !string.IsNullOrEmpty(id(item)) && !byId.ContainsKey(id(item)))
                {
                    byId[id(item)] = item;
                }
            }

            var oldById = new Dictionary<string, T>();
            foreach (var item in oldDefaults)
            {
                oldById[id(item)] = item;
            }

            // Current defaults first (their order defines the shop levels), then the designer's own items.
            var result = new List<T>();
            var used = new HashSet<string>();
            foreach (var fresh in newDefaults)
            {
                string key = id(fresh);
                used.Add(key);
                if (byId.TryGetValue(key, out var mine))
                {
                    if (oldById.TryGetValue(key, out var old))
                    {
                        MergeFields(mine, old, fresh, label + " '" + key + "'", notes);
                    }

                    result.Add(mine);
                }
                else
                {
                    result.Add(clone(fresh));
                    notes.Add(label + " '" + key + "' added.");
                }
            }

            foreach (var item in existing ?? new List<T>())
            {
                if (item != null && !used.Contains(id(item)))
                {
                    used.Add(id(item));
                    result.Add(item);
                    notes.Add(label + " '" + id(item) + "' is your own and was kept.");
                }
            }

            return result;
        }

        /// <summary>Per simple field (numbers, strings, enums): unchanged from the old default → new default.</summary>
        private static void MergeFields(object target, object oldDefault, object newDefault, string label, List<string> notes)
        {
            if (target == null || oldDefault == null || newDefault == null)
            {
                return;
            }

            foreach (var field in target.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var type = field.FieldType;
                if (!(type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)))
                {
                    continue;
                }

                object mine = field.GetValue(target);
                object old = field.GetValue(oldDefault);
                object fresh = field.GetValue(newDefault);
                if (Equals(mine, old))
                {
                    field.SetValue(target, fresh);
                }
                else if (!Equals(mine, fresh))
                {
                    notes.Add(label + "." + field.Name + ": kept your value " + mine + " (new default " + fresh + ").");
                }
            }
        }
    }
}
