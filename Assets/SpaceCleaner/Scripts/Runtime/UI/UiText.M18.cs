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
                default: return T("Станция перерабатывает быстрее.", "The station processes faster.");
            }
        }

        public static string ModuleEffect(ProcessingModuleDefinition m)
        {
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
