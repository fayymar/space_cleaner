using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M12 default technology tree, components and their sources (prototype hypotheses, see docs/BALANCE.md → M12).
    /// Every existing shop upgrade is a node of the tree; the early ones stay credit-only, the advanced ones need a
    /// research with components first. Prices of the upgrades are unchanged.
    /// </summary>
    public static class ResearchDefaults
    {
        public static ResearchSettings Create()
        {
            var r = new ResearchSettings();
            Component(r, "satellite_cpu", "Процессор спутника", ComponentRarity.Common);
            Component(r, "magnetic_coil", "Магнитная катушка", ComponentRarity.Common);
            Component(r, "energy_core", "Энергетическое ядро", ComponentRarity.Rare);
            Component(r, "gyroscope", "Гироскоп", ComponentRarity.Common);
            Component(r, "filter_module", "Модуль фильтрации", ComponentRarity.Common);
            Component(r, "data_block", "Блок данных", ComponentRarity.Common);
            Component(r, "hydraulic_drive", "Гидропривод", ComponentRarity.Common);
            Component(r, "rare_alloy", "Редкий сплав", ComponentRarity.Rare);
            Component(r, "quantum_module", "Квантовый модуль", ComponentRarity.Experimental);

            // ---------------------------------------------------------------- 1. life support
            Tech(r, "t_oxygen_1", "Большой баллон", "Баллон увеличенного объёма.", TechBranch.LifeSupport, TechTier.Basic, "oxygen_1", 0, null, null);
            Tech(r, "t_oxygen_2", "Сдвоенный баллон", "Два баллона с общим регулятором.", TechBranch.LifeSupport, TechTier.AdvancedI, "oxygen_2", 0, "t_oxygen_1", "filter_module");
            Tech(r, "t_oxygen_3", "Регенератор кислорода", "Замкнутый цикл: фильтры возвращают кислород из выдоха.", TechBranch.LifeSupport, TechTier.AdvancedII, "oxygen_3", 0, "t_oxygen_2", "filter_module+energy_core");
            Tech(r, "t_rad_1", "Свинцовая подкладка", "Слой свинца под обшивкой скафандра.", TechBranch.LifeSupport, TechTier.AdvancedI, "rad_shield_1", 1, "t_oxygen_1", "filter_module+rare_alloy");
            Tech(r, "t_rad_2", "Радиационный экран", "Активный экран из магнитных катушек.", TechBranch.LifeSupport, TechTier.AdvancedII, "rad_shield_2", 1, "t_rad_1", "rare_alloy+magnetic_coil");
            Tech(r, "t_rad_3", "Поле «Кокон»", "Экспериментальное поле, отклоняющее частицы.", TechBranch.LifeSupport, TechTier.Experimental, "rad_shield_3", 1, "t_rad_2;t_oxygen_3", "rare_alloy+quantum_module+filter_module");

            // ---------------------------------------------------------------- 2. mobility
            Tech(r, "t_jetpack_1", "Форсунки ранца", "Новые форсунки ранца.", TechBranch.Mobility, TechTier.Basic, "jetpack_1", 0, null, null);
            Tech(r, "t_jetpack_2", "Усиленный ранец", "Гидравлика управления тягой.", TechBranch.Mobility, TechTier.AdvancedI, "jetpack_2", 0, "t_jetpack_1", "hydraulic_drive");
            Tech(r, "t_jetpack_3", "Ранец «Комета»", "Гироскопическая стабилизация на высокой скорости.", TechBranch.Mobility, TechTier.AdvancedII, "jetpack_3", 0, "t_jetpack_2", "hydraulic_drive+gyroscope");

            // ---------------------------------------------------------------- 3. logistics and capacity
            Tech(r, "t_cargo_1", "Грузовая сетка Mk II", "Сетка для мелкого мусора.", TechBranch.Logistics, TechTier.Basic, "capacity_1", 0, null, null);
            Tech(r, "t_cargo_2", "Грузовая сетка Mk III", "Сетка большего объёма.", TechBranch.Logistics, TechTier.Basic, "capacity_2", 0, "t_cargo_1", null, column: 1);
            Tech(r, "t_cargo_3", "Грузовой контейнер", "Жёсткий контейнер на ранце.", TechBranch.Logistics, TechTier.Basic, "capacity_3", 0, "t_cargo_2", null, column: 2);
            Tech(r, "t_cargo_4", "Грузовой модуль", "Модуль с электромагнитными замками — для тяжёлых деталей кладбища.", TechBranch.Logistics, TechTier.AdvancedI, "capacity_4", 0, "t_cargo_3", "satellite_cpu+magnetic_coil", column: 3);
            Tech(r, "t_cargo_5", "Грузовой отсек «Баржа»", "Гидравлическая рама для деталей пояса спутников.", TechBranch.Logistics, TechTier.AdvancedII, "capacity_5", 0, "t_cargo_4", "hydraulic_drive+magnetic_coil", column: 4);
            Tech(r, "t_cargo_6", "Трюм «Кит»", "Промышленный трюм.", TechBranch.Logistics, TechTier.Industrial, "capacity_6", 0, "t_cargo_5", "hydraulic_drive+rare_alloy+energy_core", column: 5);
            Tech(r, "t_cargo_7", "Трюм «Левиафан»", "Трюм со стабилизацией груза.", TechBranch.Logistics, TechTier.Experimental, "capacity_7", 0, "t_cargo_6", "rare_alloy+gyroscope+quantum_module", column: 6);
            Tech(r, "t_cargo_8", "Трюм «Гравитон»", "Гравитационное сжатие груза.", TechBranch.Logistics, TechTier.Final, "capacity_8", 0, "t_cargo_7", "quantum_module+quantum_module+energy_core", column: 7);

            // ---------------------------------------------------------------- 4. salvage and dismantling
            Tech(r, "t_magnet_1", "Магнит", "Притягивает мелкий мусор.", TechBranch.Salvage, TechTier.Basic, "magnet_1", 0, null, null);
            Tech(r, "t_magnet_2", "Магнит Mk II", "Катушки большей мощности.", TechBranch.Salvage, TechTier.AdvancedI, "magnet_2", 0, "t_magnet_1", "magnetic_coil");
            Tech(r, "t_magnet_3", "Магнитная ловушка", "Сверхпроводящие катушки с питанием от ядра.", TechBranch.Salvage, TechTier.AdvancedII, "magnet_3", 0, "t_magnet_2", "magnetic_coil+energy_core");
            Tech(r, "t_cutter_1", "Плазменный резак", "Разрезает крепления крупных обломков.", TechBranch.Salvage, TechTier.Basic, "cutter_1", 1, null, null);
            Tech(r, "t_cutter_2", "Резак Mk II", "Более горячая плазма.", TechBranch.Salvage, TechTier.AdvancedI, "cutter_2", 1, "t_cutter_1", "magnetic_coil");
            Tech(r, "t_cutter_3", "Резак «Сверхновая»", "Плазма в сплавном сопле, питание от ядра.", TechBranch.Salvage, TechTier.Industrial, "cutter_3", 1, "t_cutter_2", "energy_core+rare_alloy");

            // ---------------------------------------------------------------- 5. automation
            Tech(r, "t_lab_2", "Второй исследовательский слот", "Лаборатория ведёт два исследования одновременно.", TechBranch.Automation, TechTier.AdvancedI, "lab_slot_2", 0, null, "data_block+satellite_cpu");
            Tech(r, "t_lab_3", "Исследовательский кластер", "Третий слот лаборатории.", TechBranch.Automation, TechTier.Industrial, "lab_slot_3", 0, "t_lab_2", "data_block+data_block");
            Tech(r, "t_drones_1", "Дрон-сборщик", "Собирает мелкий мусор вокруг припаркованной капсулы.", TechBranch.Automation, TechTier.AdvancedI, "drones_1", 1, "t_cutter_1", "satellite_cpu+hydraulic_drive");
            Tech(r, "t_drones_2", "Второй дрон", "Ещё один дрон.", TechBranch.Automation, TechTier.AdvancedII, "drones_2", 1, "t_drones_1", "satellite_cpu+gyroscope");
            Tech(r, "t_drones_3", "Звено дронов", "Третий дрон и общая навигация.", TechBranch.Automation, TechTier.Industrial, "drones_3", 1, "t_drones_2", "satellite_cpu+hydraulic_drive+data_block");
            Tech(r, "t_drones_4", "Рой дронов", "Пять дронов.", TechBranch.Automation, TechTier.Experimental, "drones_4", 1, "t_drones_3", "quantum_module+satellite_cpu+energy_core");
            Tech(r, "t_dtier_2", "Дроны Mk II", "Быстрее и дальше.", TechBranch.Automation, TechTier.AdvancedII, "drone_tier_2", 2, "t_drones_1", "data_block+magnetic_coil");
            Tech(r, "t_dtier_3", "Дроны «Стриж»", "Квантовая навигация дронов.", TechBranch.Automation, TechTier.Experimental, "drone_tier_3", 2, "t_dtier_2", "quantum_module+gyroscope+data_block");

            // ---------------------------------------------------------------- 6. scanning and protection
            Tech(r, "t_lamp_1", "Мощный фонарь", "Фонарь шлема дальнего света.", TechBranch.ScanningDefense, TechTier.Basic, "lamp_1", 0, null, null);
            Tech(r, "t_lamp_2", "Прожектор шлема", "Прожектор с процессорной фокусировкой.", TechBranch.ScanningDefense, TechTier.AdvancedII, "lamp_2", 0, "t_lamp_1", "satellite_cpu+filter_module");
            Tech(r, "t_armor_1", "Бронепластины", "Пластины против потоков обломков.", TechBranch.ScanningDefense, TechTier.AdvancedI, "armor_1", 1, "t_cutter_1", "rare_alloy");
            Tech(r, "t_armor_2", "Кевларовый слой", "Слой с гидравлическим демпфером.", TechBranch.ScanningDefense, TechTier.AdvancedII, "armor_2", 1, "t_armor_1", "rare_alloy+hydraulic_drive");
            Tech(r, "t_armor_3", "Щит «Черепаха»", "Экспериментальная броня.", TechBranch.ScanningDefense, TechTier.Experimental, "armor_3", 1, "t_armor_2", "rare_alloy+quantum_module");

            // scanner sub-branch (Mk I is part of the suit; Mk II is credits only)
            Tech(r, "t_scanner_2", "Сканер Mk II «Усилитель»", "Дальность 50 м, показывает расстояние до находок.", TechBranch.ScanningDefense, TechTier.Basic, "scanner_2", 2, null, null, subtree: "scanner");
            Tech(r, "t_scanner_3", "Сканер Mk III «Спектр»", "Дальность 80 м, определяет тип компонента и как его получить.", TechBranch.ScanningDefense, TechTier.AdvancedII, "scanner_3", 2, "t_scanner_2", "data_block+satellite_cpu", subtree: "scanner");
            Tech(r, "t_scanner_4", "Сканер Mk IV «Глубина»", "Дальность 120 м, находит компоненты внутри крупных обломков.", TechBranch.ScanningDefense, TechTier.Industrial, "scanner_4", 2, "t_scanner_3", "gyroscope+data_block+energy_core", subtree: "scanner");
            Tech(r, "t_scanner_5", "Сканер Mk V «Эксперимент»", "Дальность 170 м, находит экспериментальные технологии.", TechBranch.ScanningDefense, TechTier.Experimental, "scanner_5", 2, "t_scanner_4", "quantum_module+gyroscope+data_block", subtree: "scanner");
            Tech(r, "t_scanner_6", "Сканер Mk VI «Квант»", "Дальность 240 м, ведёт выбранную находку до получения.", TechBranch.ScanningDefense, TechTier.Final, "scanner_6", 2, "t_scanner_5", "quantum_module+satellite_cpu+energy_core+gyroscope", subtree: "scanner");

            // ---------------------------------------------------------------- sources (finite, from the seed)
            // Landing zone: everything needed for the first advanced technologies (cargo module, lab slot, jetpack…).
            Source(r, "", ComponentSourceKind.Container, null, 4, "satellite_cpu+magnetic_coil", "data_block+filter_module", "hydraulic_drive+gyroscope", "magnetic_coil+energy_core");
            Source(r, "", ComponentSourceKind.Wreck, "satellite", 0, "satellite_cpu", "gyroscope", "data_block");
            Source(r, "", ComponentSourceKind.Wreck, "fuel_tank", 0, "filter_module", "magnetic_coil");
            Source(r, "", ComponentSourceKind.Wreck, "rocket_stage", 0, "hydraulic_drive", "energy_core");

            // Rocket graveyard: alloy, cores, drives.
            Source(r, "rocket_graveyard", ComponentSourceKind.Container, null, 6, "energy_core+magnetic_coil", "rare_alloy+hydraulic_drive",
                "filter_module+gyroscope", "satellite_cpu+data_block", "rare_alloy+energy_core", "magnetic_coil+hydraulic_drive");
            Source(r, "rocket_graveyard", ComponentSourceKind.Wreck, "rocket_stage", 0, "hydraulic_drive", "energy_core", "rare_alloy");
            Source(r, "rocket_graveyard", ComponentSourceKind.Wreck, "fuel_tank", 0, "filter_module", "rare_alloy", "magnetic_coil");

            // Satellite belt: electronics and the experimental quantum modules.
            Source(r, "satellite_belt", ComponentSourceKind.Container, null, 8, "quantum_module+energy_core", "quantum_module+satellite_cpu",
                "rare_alloy+gyroscope", "data_block+quantum_module", "energy_core+rare_alloy", "quantum_module+rare_alloy",
                "magnetic_coil+data_block", "hydraulic_drive+quantum_module");
            Source(r, "satellite_belt", ComponentSourceKind.Wreck, "satellite", 0, "satellite_cpu", "gyroscope", "data_block", "quantum_module");

            r.BaseLabSlots = 1;
            r.EssentialUpgradeIds.Add("cutter_1");
            r.Scanner = new ScannerSettings();
            return r;
        }

        /// <summary>Scanner generations and lab slots: new upgrades of M12 (credits; the tree gates the later ones).</summary>
        public static void AddUpgrades(GameBalance b)
        {
            string previous = string.Empty;
            foreach (var (id, name, cost, tier) in new[]
                     {
                         ("scanner_2", "Сканер Mk II «Усилитель»", 150L, 2L),
                         ("scanner_3", "Сканер Mk III «Спектр»", 500L, 3L),
                         ("scanner_4", "Сканер Mk IV «Глубина»", 1500L, 4L),
                         ("scanner_5", "Сканер Mk V «Эксперимент»", 4000L, 5L),
                         ("scanner_6", "Сканер Mk VI «Квант»", 9000L, 6L),
                     })
            {
                b.Upgrades.Add(new UpgradeDefinition { Id = id, DisplayName = name, CostCredits = cost, Effect = UpgradeEffectKind.ScannerTier, EffectValue = tier, RequiresUpgradeId = previous });
                previous = id;
            }

            b.Upgrades.Add(new UpgradeDefinition { Id = "lab_slot_2", DisplayName = "Второй исследовательский слот", CostCredits = 500, Effect = UpgradeEffectKind.LabSlots, EffectValue = 2 });
            b.Upgrades.Add(new UpgradeDefinition { Id = "lab_slot_3", DisplayName = "Исследовательский кластер", CostCredits = 3000, Effect = UpgradeEffectKind.LabSlots, EffectValue = 3, RequiresUpgradeId = "lab_slot_2" });
        }

        private static void Component(ResearchSettings r, string id, string name, ComponentRarity rarity)
            => r.Components.Add(new ComponentDefinition { Id = id, DisplayName = name, Rarity = rarity });

        private static void Tech(ResearchSettings r, string id, string name, string description, TechBranch branch, TechTier tier,
            string upgradeId, int row, string requires, string components, int column = -1, string subtree = "")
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
                Subtree = subtree ?? string.Empty,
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

        private static void Source(ResearchSettings r, string sector, ComponentSourceKind kind, string wreckType, int count, params string[] contents)
        {
            r.Sources.Add(new ComponentSourceRule
            {
                SectorId = sector,
                Kind = kind,
                WreckTypeId = wreckType ?? string.Empty,
                Count = count,
                Contents = new List<string>(contents),
            });
        }
    }
}
