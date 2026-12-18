using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M18 processing module strings (RU/EN).</summary>
    public static partial class UiText
    {
        public static string EquipmentTabModules => T("Переработка", "Processing");
        public static string ModulesTitle => T("МОДУЛИ ПЕРЕРАБОТКИ", "PROCESSING MODULES");
        public static string ModulesHint => T(
            "Модули ставятся в перерабатывающий отсек корабля и работают для всей переработки: капсулы, контейнера, станции, транспортировщиков и дронов. Бонус считается в момент переработки.",
            "Modules go into the ship's recycling bay and work for all recycling: the capsule, the container, the station, haulers and drones. The bonus applies when a piece is recycled.");

        public static string ModulesTotals(int credits, int fuel, int throughput) =>
            T("Сейчас: кредиты +", "Now: credits +") + credits + T(" %, топливо +", " %, fuel +") + fuel + T(" %, скорость станции +", " %, station speed +") + throughput + " %";

        public static string ModuleInstall => T("Установить", "Install");

        public static string ModuleName(ProcessingModuleKind kind)
        {
            switch (kind)
            {
                case ProcessingModuleKind.Separator: return T("Сепаратор материалов", "Material separator");
                case ProcessingModuleKind.PlasmaFurnace: return T("Плазменная печь", "Plasma furnace");
                case ProcessingModuleKind.FuelCondenser: return T("Топливный конденсатор", "Fuel condenser");
                case ProcessingModuleKind.CatalyticReactor: return T("Каталитический реактор", "Catalytic reactor");
                case ProcessingModuleKind.SpectralSorter: return T("Спектральный сортировщик", "Spectral sorter");
                case ProcessingModuleKind.Recuperator: return T("Система рекуперации тепла", "Heat recuperation system");
                case ProcessingModuleKind.IndustrialShredder: return T("Промышленный измельчитель", "Industrial shredder");
                case ProcessingModuleKind.RareExtractor: return T("Установка извлечения редких материалов", "Rare-material extractor");
                default: return T("Улучшенная камера переработки", "Improved processing chamber");
            }
        }

        public static string ModuleDescription(ProcessingModuleKind kind)
        {
            switch (kind)
            {
                case ProcessingModuleKind.Separator: return T("Отделяет ценные фракции до сжигания.", "Pulls the valuable fractions out before burning.");
                case ProcessingModuleKind.PlasmaFurnace: return T("Выплавляет сплавы из шлака.", "Recovers alloys from the slag.");
                case ProcessingModuleKind.FuelCondenser: return T("Конденсирует летучие фракции в топливо.", "Condenses volatile fractions into fuel.");
                case ProcessingModuleKind.CatalyticReactor: return T("Перерабатывает конденсат в дополнительное топливо.", "Cracks the condensate into more fuel.");
                case ProcessingModuleKind.SpectralSorter: return T("Точная сортировка: меньше потерь в смешанных партиях.", "Precise sorting: less is lost in mixed batches.");
                case ProcessingModuleKind.Recuperator: return T("Тепло печи, которое раньше уходило в радиаторы, греет конденсатор: больше топлива.", "The furnace heat that used to go to the radiators drives the condenser: more fuel.");
                case ProcessingModuleKind.IndustrialShredder: return T("Мелкая фракция горит и разделяется лучше: немного кредитов и топлива.", "A finer feed burns and separates better: a little more credits and fuel.");
                case ProcessingModuleKind.RareExtractor: return T("Улавливает редкие металлы из шлака сортировщика и отливает их в слитки.", "Catches rare metals in the sorter's slag and casts them into ingots.");
                default: return T("Станция перерабатывает быстрее.", "The station processes faster.");
            }
        }

        /// <summary>Owner requirement 15: when the module pays back its price, in processed units at the base rate.</summary>
        public static string ModulePayback(ProcessingModuleDefinition m, long creditsPerUnit)
        {
            long units = m.PaybackUnits(creditsPerUnit);
            return units > 0 ? T("Окупится после ≈ ", "Pays back after ≈ ") + Number(units) + T(" ед. переработки", " processed units")
                : T("Окупается топливом и ресурсами, не кредитами", "Pays back in fuel and materials, not credits");
        }

        public static string ModuleEffect(ProcessingModuleDefinition m)
        {
            if (m.UnitsPerComponent > 0)
            {
                return T("1 компонент на ", "1 component per ") + Number(m.UnitsPerComponent) + T(" ед.", " units");
            }

            if (m.CreditsPercent > 0 && m.FuelPercent > 0)
            {
                return T("Кредиты +", "Credits +") + m.CreditsPercent + T(" %, топливо +", " %, fuel +") + m.FuelPercent + " %";
            }

            if (m.ThroughputPercent > 0)
            {
                return T("Скорость станции +", "Station speed +") + m.ThroughputPercent + " %";
            }

            if (m.FuelPercent > 0)
            {
                return T("Топливо за единицу +", "Fuel per unit +") + m.FuelPercent + " %";
            }

            return T("Кредиты за единицу +", "Credits per unit +") + m.CreditsPercent + " %";
        }

        public static string ModuleState(ModuleOutcome state, ProcessingModuleDefinition m, GameSession s)
        {
            switch (state)
            {
                case ModuleOutcome.AlreadyInstalled: return T("Установлен", "Installed");
                case ModuleOutcome.Installed: return T("Можно установить", "Can be installed");
                case ModuleOutcome.NotEnoughCredits: return T("Не хватает кредитов", "Not enough credits");
                case ModuleOutcome.NeedsModule:
                    var req = s.ModuleCatalog.Find(m.RequiresModuleId);
                    return T("Сначала: ", "First: ") + (req != null ? ModuleName(req.Kind) : m.RequiresModuleId);
                case ModuleOutcome.NeedsUpgrade:
                    var up = s.Balance.FindUpgrade(m.RequiresUpgradeId);
                    return T("Нужно: ", "Needs: ") + (up != null ? up.DisplayName : m.RequiresUpgradeId);
                default: return string.Empty;
            }
        }

        // M17 volume sliders
        public static string SettingsAmbience => T("Окружение", "Ambience");
        public static string SettingsVoice => T("Голос и радио", "Voice and radio");
        public static string SettingsUiVolume => T("Интерфейс", "Interface");

        public static string ModuleInstalled(ProcessingModuleKind kind) => T("Установлен модуль: ", "Module installed: ") + ModuleName(kind);
    }
}
