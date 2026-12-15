using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M13 (data version 8) defaults: the equipment block, its shop upgrades, technologies and the extra component sources
    /// they need. Kept apart from the older defaults so the frozen version-7 defaults are "today minus this" exactly.
    /// Prices are prototype hypotheses checked by <see cref="ProgressionCheck"/> and the M13 progression model (docs/EQUIPMENT_BALANCE.md).
    /// </summary>
    public static class EquipmentDefaults
    {
        /// <summary>Upgrade effects introduced by M13.</summary>
        public static readonly UpgradeEffectKind[] Effects =
        {
            UpgradeEffectKind.WinchTier, UpgradeEffectKind.GravityTier, UpgradeEffectKind.NetTier, UpgradeEffectKind.ShredderTier,
            UpgradeEffectKind.ContainerTier, UpgradeEffectKind.CompactorTier, UpgradeEffectKind.BeaconCount, UpgradeEffectKind.BeaconTier,
            UpgradeEffectKind.HaulerDroneCount, UpgradeEffectKind.DismantlerDroneCount, UpgradeEffectKind.StationTier, UpgradeEffectKind.VesselTier,
        };

        /// <summary>Number of component-source rules M13 appends to the research settings (they come last, see <see cref="Apply"/>).</summary>
        public const int SourceRuleCount = 4;

        public static bool IsEquipmentEffect(UpgradeEffectKind effect) => System.Array.IndexOf(Effects, effect) >= 0;

        /// <summary>Adds the M13 block to a balance built from the version-7 defaults.</summary>
        public static void Apply(GameBalance b)
        {
            b.Equipment = EquipmentSettings.CreateDefaults();
            AddUpgrades(b);
            AddTechs(b.Research);
            AddSources(b.Research);
        }

        /// <summary>Removes exactly what <see cref="Apply"/> added (the frozen version-7 defaults).</summary>
        public static void Strip(GameBalance b)
        {
            b.Equipment = null;
            b.Upgrades.RemoveAll(u => IsEquipmentEffect(u.Effect));
            if (b.Research != null)
            {
                var ids = new HashSet<string>();
                foreach (var t in b.Research.Techs)
                {
                    if (t.Id.StartsWith("t_m13_", System.StringComparison.Ordinal))
                    {
                        ids.Add(t.Id);
                    }
                }

                b.Research.Techs.RemoveAll(t => ids.Contains(t.Id));
                int n = System.Math.Min(SourceRuleCount, b.Research.Sources.Count);
                b.Research.Sources.RemoveRange(b.Research.Sources.Count - n, n);
            }
        }

        private static void AddUpgrades(GameBalance b)
        {
            Chain(b, UpgradeEffectKind.WinchTier, null,
                ("winch_1", "Гарпун с лебёдкой", 300, 1),
                ("winch_2", "Лебёдка Mk II", 1500, 2),
                ("winch_3", "Лебёдка «Кашалот»", 4000, 3));
            Chain(b, UpgradeEffectKind.ContainerTier, "winch_1",
                ("container_1", "Буксируемый контейнер", 400, 1),
                ("container_2", "Контейнер Mk II", 1800, 2),
                ("container_3", "Контейнер «Тягач»", 6000, 3));
            Chain(b, UpgradeEffectKind.GravityTier, "magnet_1",
                ("gravity_1", "Гравитационный сборщик", 1200, 1),
                ("gravity_2", "Сборщик Mk II", 3500, 2),
                ("gravity_3", "Сборщик «Воронка»", 8000, 3));
            Chain(b, UpgradeEffectKind.NetTier, "winch_1",
                ("net_1", "Захватная сеть", 1000, 1),
                ("net_2", "Сеть Mk II", 3000, 2),
                ("net_3", "Сеть «Невод»", 7000, 3));
            Chain(b, UpgradeEffectKind.CompactorTier, "container_1",
                ("compactor_1", "Компрессор груза", 800, 1),
                ("compactor_2", "Компрессор Mk II", 2500, 2),
                ("compactor_3", "Пресс «Монолит»", 6000, 3));
            Chain(b, UpgradeEffectKind.BeaconCount, "gravity_1",
                ("beacon_1", "Магнитный буй", 2000, 1),
                ("beacon_2", "Второй буй", 3500, 2),
                ("beacon_3", "Сеть буёв", 7000, 4));
            Chain(b, UpgradeEffectKind.BeaconTier, "beacon_1",
                ("beacon_tier_2", "Буи Mk II", 4000, 2),
                ("beacon_tier_3", "Буи «Маяк»", 9000, 3));
            Chain(b, UpgradeEffectKind.HaulerDroneCount, "drones_1",
                ("hauler_1", "Дрон-транспортировщик", 3000, 1),
                ("hauler_2", "Пара транспортировщиков", 7000, 2),
                ("hauler_3", "Звено транспортировщиков", 14000, 4));
            Chain(b, UpgradeEffectKind.DismantlerDroneCount, "drones_1",
                ("dismantler_1", "Дрон-демонтажник", 5000, 1),
                ("dismantler_2", "Пара демонтажников", 12000, 2));
            Chain(b, UpgradeEffectKind.ShredderTier, "cutter_2",
                ("shredder_1", "Промышленный измельчитель", 4000, 1),
                ("shredder_2", "Измельчитель Mk II", 9000, 2),
                ("shredder_3", "Измельчитель «Жернов»", 18000, 3));
            Chain(b, UpgradeEffectKind.StationTier, "hauler_1",
                ("station_1", "Перерабатывающая станция", 12000, 1),
                ("station_2", "Станция Mk II", 20000, 2),
                ("station_3", "Станция «Горнило»", 32000, 3));
            Chain(b, UpgradeEffectKind.VesselTier, "station_1",
                ("vessel_1", "Корабль-сборщик", 40000, 1),
                ("vessel_2", "Корабль-сборщик «Атлас»", 60000, 2));
        }

        private static void AddTechs(ResearchSettings r)
        {
            if (r == null || r.IsEmpty)
            {
                return;
            }

            // Salvage: hand tools. Rows 2+ (magnet and cutter are rows 0 and 1).
            Tech(r, "t_m13_winch_1", "Гарпун с лебёдкой", "Гарпун на тросе: подтягивает, буксирует и успокаивает тяжёлые объекты.", TechBranch.Salvage, TechTier.Basic, "winch_1", 2, null, null);
            Tech(r, "t_m13_winch_2", "Лебёдка Mk II", "Длиннее трос, сильнее мотор.", TechBranch.Salvage, TechTier.AdvancedI, "winch_2", 2, "t_m13_winch_1", "hydraulic_drive");
            Tech(r, "t_m13_winch_3", "Лебёдка «Кашалот»", "Буксирует промышленные контейнеры.", TechBranch.Salvage, TechTier.AdvancedII, "winch_3", 2, "t_m13_winch_2", "hydraulic_drive+gyroscope");
            Tech(r, "t_m13_gravity_1", "Гравитационный сборщик", "Направленное гравитационное поле втягивает поток мелкого мусора.", TechBranch.Salvage, TechTier.AdvancedI, "gravity_1", 3, "t_magnet_1", "magnetic_coil+energy_core");
            Tech(r, "t_m13_gravity_2", "Сборщик Mk II", "Шире поле, выше пропускная способность.", TechBranch.Salvage, TechTier.AdvancedII, "gravity_2", 3, "t_m13_gravity_1", "energy_core+gyroscope");
            Tech(r, "t_m13_gravity_3", "Сборщик «Воронка»", "Поле дальнего действия для плотных свалок.", TechBranch.Salvage, TechTier.Industrial, "gravity_3", 3, "t_m13_gravity_2", "rare_alloy+energy_core");
            Tech(r, "t_m13_net_1", "Захватная сеть", "Раскрывающаяся сеть для компактных облаков мусора.", TechBranch.Salvage, TechTier.AdvancedI, "net_1", 4, "t_m13_winch_1", "satellite_cpu+hydraulic_drive");
            Tech(r, "t_m13_net_2", "Сеть Mk II", "Шире сеть, больше груза.", TechBranch.Salvage, TechTier.AdvancedII, "net_2", 4, "t_m13_net_1", "data_block+magnetic_coil");
            Tech(r, "t_m13_net_3", "Сеть «Невод»", "Промышленная сеть для крупных скоплений.", TechBranch.Salvage, TechTier.Industrial, "net_3", 4, "t_m13_net_2", "rare_alloy+data_block");
            Tech(r, "t_m13_shredder_1", "Промышленный измельчитель", "Перемалывает крупные фрагменты в компактный груз.", TechBranch.Salvage, TechTier.Industrial, "shredder_1", 5, "t_cutter_2", "rare_alloy+hydraulic_drive+energy_core");
            Tech(r, "t_m13_shredder_2", "Измельчитель Mk II", "Быстрее и плотнее.", TechBranch.Salvage, TechTier.Experimental, "shredder_2", 5, "t_m13_shredder_1", "rare_alloy+gyroscope+energy_core");
            Tech(r, "t_m13_shredder_3", "Измельчитель «Жернов»", "Промышленная скорость переработки.", TechBranch.Salvage, TechTier.Final, "shredder_3", 5, "t_m13_shredder_2", "quantum_module+rare_alloy");

            // Logistics: containers and compactors (rows 1–2; the cargo chain is row 0).
            Tech(r, "t_m13_container_1", "Буксируемый контейнер", "Дополнительный трюм на тросе гарпуна.", TechBranch.Logistics, TechTier.Basic, "container_1", 1, "t_m13_winch_1", null);
            Tech(r, "t_m13_container_2", "Контейнер Mk II", "Вместительный корпус с усиленной рамой.", TechBranch.Logistics, TechTier.AdvancedI, "container_2", 1, "t_m13_container_1", "magnetic_coil");
            Tech(r, "t_m13_container_3", "Контейнер «Тягач»", "Промышленный контейнер для пояса спутников.", TechBranch.Logistics, TechTier.AdvancedII, "container_3", 1, "t_m13_container_2", "hydraulic_drive+rare_alloy");
            Tech(r, "t_m13_compactor_1", "Компрессор груза", "Прессует собранный мусор: тот же груз занимает меньше места.", TechBranch.Logistics, TechTier.AdvancedI, "compactor_1", 2, "t_m13_container_1", "hydraulic_drive");
            Tech(r, "t_m13_compactor_2", "Компрессор Mk II", "Плотнее и быстрее.", TechBranch.Logistics, TechTier.AdvancedII, "compactor_2", 2, "t_m13_compactor_1", "hydraulic_drive+filter_module");
            Tech(r, "t_m13_compactor_3", "Пресс «Монолит»", "Промышленное сжатие груза.", TechBranch.Logistics, TechTier.Industrial, "compactor_3", 2, "t_m13_compactor_2", "rare_alloy+energy_core");

            // Automation: beacons, specialised drones, station, vessel (rows 3+; lab slots, drones and drone tiers are rows 0–2).
            Tech(r, "t_m13_beacon_1", "Магнитный буй", "Ставится в секторе и сам собирает мелкий мусор вокруг.", TechBranch.Automation, TechTier.AdvancedII, "beacon_1", 3, "t_m13_gravity_1", "magnetic_coil+satellite_cpu");
            Tech(r, "t_m13_beacon_2", "Второй буй", "Ещё один буй.", TechBranch.Automation, TechTier.AdvancedII, "beacon_2", 3, "t_m13_beacon_1", "magnetic_coil", column: 3);
            Tech(r, "t_m13_beacon_3", "Сеть буёв", "Четыре буя одновременно.", TechBranch.Automation, TechTier.Industrial, "beacon_3", 3, "t_m13_beacon_2", "energy_core+data_block", column: 4);
            Tech(r, "t_m13_beacon_tier_2", "Буи Mk II", "Шире радиус, быстрее сбор, больше хранилище.", TechBranch.Automation, TechTier.Industrial, "beacon_tier_2", 4, "t_m13_beacon_1", "gyroscope+magnetic_coil");
            Tech(r, "t_m13_beacon_tier_3", "Буи «Маяк»", "Промышленные буи.", TechBranch.Automation, TechTier.Experimental, "beacon_tier_3", 4, "t_m13_beacon_tier_2", "quantum_module+magnetic_coil");
            Tech(r, "t_m13_hauler_1", "Дрон-транспортировщик", "Забирает груз из буёв и контейнеров и доставляет на переработку.", TechBranch.Automation, TechTier.Industrial, "hauler_1", 5, "t_drones_2;t_m13_beacon_1", "satellite_cpu+hydraulic_drive+gyroscope");
            Tech(r, "t_m13_hauler_2", "Пара транспортировщиков", "Второй транспортировщик.", TechBranch.Automation, TechTier.Industrial, "hauler_2", 5, "t_m13_hauler_1", "data_block+hydraulic_drive", column: 4);
            Tech(r, "t_m13_hauler_3", "Звено транспортировщиков", "Четыре транспортировщика.", TechBranch.Automation, TechTier.Experimental, "hauler_3", 5, "t_m13_hauler_2", "quantum_module+hydraulic_drive", column: 5);
            Tech(r, "t_m13_dismantler_1", "Дрон-демонтажник", "Разбирает крупные конструкции на фрагменты, компоненты сохраняет.", TechBranch.Automation, TechTier.Industrial, "dismantler_1", 6, "t_drones_1;t_cutter_2", "rare_alloy+satellite_cpu+magnetic_coil");
            Tech(r, "t_m13_dismantler_2", "Пара демонтажников", "Второй демонтажник.", TechBranch.Automation, TechTier.Experimental, "dismantler_2", 6, "t_m13_dismantler_1", "quantum_module+rare_alloy", column: 4);
            Tech(r, "t_m13_station_1", "Перерабатывающая станция", "Орбитальная станция: принимает мусор, контейнеры и грузы дронов и перерабатывает их.", TechBranch.Automation, TechTier.Experimental, "station_1", 7, "t_m13_hauler_1;t_m13_shredder_1", "energy_core+rare_alloy+data_block+hydraulic_drive");
            Tech(r, "t_m13_station_2", "Станция Mk II", "Быстрее переработка, больше буфер.", TechBranch.Automation, TechTier.Experimental, "station_2", 7, "t_m13_station_1", "energy_core+quantum_module", column: 5);
            Tech(r, "t_m13_station_3", "Станция «Горнило»", "Промышленная переработка.", TechBranch.Automation, TechTier.Final, "station_3", 7, "t_m13_station_2", "quantum_module+energy_core+rare_alloy", column: 6);
            Tech(r, "t_m13_vessel_1", "Корабль-сборщик", "Промышленная платформа массовой очистки сектора.", TechBranch.Automation, TechTier.Final, "vessel_1", 8, "t_m13_station_1;t_m13_dismantler_1", "quantum_module+quantum_module+energy_core+rare_alloy");
            Tech(r, "t_m13_vessel_2", "Корабль-сборщик «Атлас»", "Вдвое быстрее, вместительнее.", TechBranch.Automation, TechTier.Final, "vessel_2", 8, "t_m13_vessel_1", "quantum_module+energy_core+gyroscope+data_block", column: 6);
        }

        /// <summary>
        /// Component supply for the M13 technologies: extra technical containers (rules appended at the END of the list, so
        /// every earlier source keeps its index and position and a save's found containers stay found).
        /// </summary>
        private static void AddSources(ResearchSettings r)
        {
            if (r == null || r.IsEmpty)
            {
                return;
            }

            AddSource(r, "", ComponentSourceKind.Container, 3, "hydraulic_drive+magnetic_coil", "satellite_cpu+energy_core", "hydraulic_drive+gyroscope");
            AddSource(r, "rocket_graveyard", ComponentSourceKind.Container, 12, "rare_alloy+hydraulic_drive", "energy_core+magnetic_coil", "data_block+satellite_cpu",
                "energy_core+gyroscope", "rare_alloy+energy_core", "hydraulic_drive+filter_module", "magnetic_coil+satellite_cpu", "rare_alloy+data_block",
                "rare_alloy+hydraulic_drive", "magnetic_coil+energy_core", "hydraulic_drive+rare_alloy", "magnetic_coil+hydraulic_drive");
            AddSource(r, "satellite_belt", ComponentSourceKind.Container, 10, "quantum_module+energy_core", "quantum_module+rare_alloy", "quantum_module+data_block",
                "energy_core+rare_alloy", "quantum_module+hydraulic_drive", "gyroscope+data_block", "quantum_module+magnetic_coil", "energy_core+gyroscope",
                "quantum_module+satellite_cpu", "rare_alloy+hydraulic_drive");
            AddSource(r, "satellite_belt", ComponentSourceKind.Container, 8, "quantum_module+energy_core", "quantum_module+quantum_module", "energy_core+rare_alloy",
                "quantum_module+gyroscope", "data_block+energy_core", "quantum_module+rare_alloy", "rare_alloy+energy_core", "hydraulic_drive+magnetic_coil");
        }

        private static void AddSource(ResearchSettings r, string sector, ComponentSourceKind kind, int count, params string[] contents)
        {
            r.Sources.Add(new ComponentSourceRule
            {
                SectorId = sector,
                Kind = kind,
                WreckTypeId = string.Empty,
                Count = count,
                Contents = new List<string>(contents),
            });
        }

        private static void Chain(GameBalance b, UpgradeEffectKind effect, string firstRequires, params (string id, string name, long cost, long value)[] levels)
        {
            string previous = firstRequires ?? string.Empty;
            foreach (var (id, name, cost, value) in levels)
            {
                b.Upgrades.Add(new UpgradeDefinition { Id = id, DisplayName = name, CostCredits = cost, Effect = effect, EffectValue = value, RequiresUpgradeId = previous });
                previous = id;
            }
        }

        private static void Tech(ResearchSettings r, string id, string name, string description, TechBranch branch, TechTier tier,
            string upgradeId, int row, string requires, string components, int column = -1)
        {
            var t = new TechDefinition
            {
                Id = id,
                DisplayName = name,
                Description = description,
                Branch = branch,
                Tier = tier,
                UpgradeId = upgradeId ?? string.Empty,
                ResearchSeconds = ResearchSettings.DefaultSeconds(tier),
                Column = column >= 0 ? column : (int)tier,
                Row = row,
                Subtree = string.Empty,
            };
            if (!string.IsNullOrEmpty(requires))
            {
                foreach (string req in requires.Split(';'))
                {
                    t.RequiresTechIds.Add(req.Trim());
                }
            }

            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (string c in ResearchSettings.SplitContents(components))
            {
                if (!counts.ContainsKey(c))
                {
                    counts[c] = 0;
                    order.Add(c);
                }

                counts[c]++;
            }

            foreach (string c in order)
            {
                t.Components.Add(new ComponentAmount { ComponentId = c, Count = counts[c] });
            }

            r.Techs.Add(t);
        }
    }
}
