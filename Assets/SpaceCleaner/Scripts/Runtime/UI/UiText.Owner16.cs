using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Strings of the owner's 16 requirements pass (RU / EN).</summary>
    public static partial class UiText
    {
        public static string MailCategoryName(MailCategory c)
        {
            switch (c)
            {
                case MailCategory.Vega: return T("ВЕГА", "VEGA");
                case MailCategory.Story: return T("Сюжет", "Story");
                case MailCategory.Technical: return T("Техника", "Technical");
                case MailCategory.System: return T("Система", "System");
                case MailCategory.Personal: return T("Личные", "Personal");
                default: return T("Перехват", "Intercepted");
            }
        }

        /// <summary>
        /// Owner requirement 5: the name line above the [E] action for interactables without their own title (same font, size and
        /// place for all). Keyed by the component type name; null for unknown types (then only the action shows, as before).
        /// </summary>
        public static string InteractableTitle(string typeName)
        {
            switch (typeName)
            {
                case "ShopTerminal": return T("Магазин корабля", "Ship's shop");
                case "EquipmentTerminal": return T("Терминал оборудования", "Equipment terminal");
                case "IncineratorStation": return T("Мусоросжигатель", "Incinerator");
                case "PilotConsole": return T("Пульт пилота", "Pilot console");
                case "CapsuleHatch": return T("Шлюз капсулы", "Capsule airlock");
                case "BlackBox": return T("Бортовой самописец", "Flight recorder");
                case "ContainerView": return T("Грузовой контейнер", "Cargo container");
                case "SiteInteractable": return T("Оборудование обломка", "Derelict equipment");
                case "BeaconInteractable": return T("Магнитный буй", "Magnetic beacon");
                case "StationIntake": return T("Перерабатывающая станция", "Processing station");
                default: return T("Оборудование", "Equipment"); // a new type without its own name still gets a neutral line
            }
        }

        /// <summary>Tests: whether a type has its own entry in <see cref="InteractableTitle"/> (not the neutral fallback).</summary>
        public static bool HasInteractableTitle(string typeName) => InteractableTitle(typeName) != InteractableTitle(string.Empty);

        /// <summary>Owner requirement 11: the quest's sender (VEGA, the company dispatcher, unless the data names another).</summary>
        public static string QuestSender(QuestDefinition q)
        {
            string s = En ? q.SenderEn : q.SenderRu;
            return string.IsNullOrEmpty(s) ? T("ВЕГА", "VEGA") : s;
        }

        /// <summary>"Sender: text", without repeating a sender the text already starts with ("ВЕГА: «…»").</summary>
        public static string QuestLine(QuestDefinition q)
        {
            string sender = QuestSender(q), text = QuestText(q) ?? string.Empty;
            return text.StartsWith(sender + ":", System.StringComparison.Ordinal) ? text : sender + ": " + text;
        }

        public static string PdaEquipmentEmpty => T("Оборудования пока нет: его покупают в магазине и терминале корабля.", "No equipment yet: it is bought at the ship's shop and terminal.");

        public static string StatPlayTime => T("Время в игре", "Time played");
        public static string StatRecycled => T("Переработано", "Recycled");
        public static string StatCleaned => T("Очищено орбиты", "Orbit cleaned");
        public static string StatDrones => T("Доставлено дронами", "Delivered by drones");
        public static string StatQuests => T("Заданий выполнено", "Assignments done");
        public static string StatResearch => T("Исследований", "Research done");
        public static string StatSignals => T("Сигналов перехвачено", "Signals intercepted");
        public static string StatSites => T("Объектов найдено", "Sites found");
        public static string StatSecrets => T("Самописцев найдено", "Recorders found");
        public static string StatRareMade => T("Редких компонентов извлечено", "Rare components extracted");
        public static string StatDeaths => T("Аварийных возвратов", "Emergency returns");

        public static string StatTime(double seconds)
        {
            long s = (long)System.Math.Max(0, seconds);
            return T((s / 3600) + " ч " + (s / 60 % 60).ToString("00") + " мин", (s / 3600) + " h " + (s / 60 % 60).ToString("00") + " min");
        }

        public static string MailFilterAll => T("Все", "All");

        public static string MailFilterArchive => T("Архив", "Archive");

        public static string MailToArchive => T("В архив", "Archive");

        public static string MailFromArchive => T("Вернуть из архива", "Restore");

        public static string MailArchiveDenied => T("Сначала прочитайте письмо и ответьте на него", "Read and answer the message first");

        public static string MailNothingHere => T("Здесь пока пусто", "Nothing here yet");

        /// <summary>Arrival time as play time ("день 1, 00:42" style is not used: the game has no calendar).</summary>
        public static string MailTime(double? seconds)
        {
            if (!seconds.HasValue)
            {
                return T("время неизвестно", "time unknown");
            }

            long s = (long)seconds.Value;
            long h = s / 3600, m = s / 60 % 60;
            return h > 0 ? T(h + " ч " + m.ToString("00") + " мин игры", h + " h " + m.ToString("00") + " min in") : T(m + " мин игры", m + " min in");
        }

        public static string MailImportantMark => "!"; // a glyph every UI font has

        /// <summary>Owner requirement 3: what a catalogue item does, in the shop's own words (modules: principle + effect).</summary>
        public static string CatalogEffect(PdaCatalogEntry e, GameSession s)
        {
            if (e.IsModule)
            {
                var m = s.ModuleCatalog?.Find(e.Id);
                return ModuleDescription(e.ModuleKind) + (m != null ? " " + ModuleEffect(m) + ". " + ModulePayback(m, s.Balance.CreditsPerUnit) + "." : string.Empty);
            }

            var u = s.Balance.FindUpgrade(e.Id);
            return u != null ? UpgradeEffect(u, s.Balance, string.Empty) : string.Empty;
        }

        public static string ComponentFilterName(int f) => f == 1 ? T("Нужны", "Needed") : f == 2 ? T("Свободные", "Spare") : T("Все", "All");

        public static string ComponentSortName(int o) => o == 1 ? T("По числу", "By count") : o == 2 ? T("По редкости", "By rarity") : T("По имени", "By name");

        public static string RarityName(ComponentRarity r) => r == ComponentRarity.Experimental ? T("экспериментальный", "experimental")
            : r == ComponentRarity.Rare ? T("редкий", "rare") : T("обычный", "common");

        public static string HaveNeed(long have, int need) => "(" + T("есть", "have") + " " + System.Math.Min(have, need) + "/" + need + ")";

        public static string ComponentRepairPrefix => T("ремонт:", "repair:");

        /// <summary>One line on what the component is and where it comes from (no gameplay numbers; those live in the data).</summary>
        public static string ComponentAbout(string id)
        {
            switch (id)
            {
                case "satellite_cpu": return T("Бортовой процессор спутника. Встречается в обломках спутников.", "A satellite's on-board processor. Found in satellite wreckage.");
                case "magnetic_coil": return T("Обмотка от приводов и магнитных захватов.", "A winding from drives and magnetic grabs.");
                case "energy_core": return T("Накопитель энергии. Восстанавливает питание заброшенных кораблей.", "An energy store. Brings power back to derelicts.");
                case "gyroscope": return T("Узел ориентации спутников и станций.", "The attitude unit of satellites and stations.");
                case "filter_module": return T("Фильтр систем жизнеобеспечения.", "A life-support filter.");
                case "data_block": return T("Накопитель бортовых данных и журналов.", "An on-board data and log store.");
                case "hydraulic_drive": return T("Гидравлический привод механизмов и шлюзов.", "A hydraulic drive of mechanisms and airlocks.");
                case "rare_alloy": return T("Сплав с редкими металлами. Ценен для лаборатории.", "An alloy with rare metals. Valuable to the lab.");
                case "quantum_module": return T("Экспериментальный модуль неизвестного назначения.", "An experimental module of unknown purpose.");
                default: return string.Empty;
            }
        }

        /// <summary>Owner requirement 10: "4 ед. · 120 кг · ≈ 4 кр" (the value is the capsule payout with the current modules).</summary>
        public static string DebrisDetail(long units, float kg, long credits)
        {
            string mass = kg >= 1000f ? (kg / 1000f).ToString("0.#") + T(" т", " t") : Mathf.RoundToInt(kg) + T(" кг", " kg");
            string value = credits >= 0 ? " · ≈ " + credits + T(" кр", " cr") : string.Empty;
            return Units(units) + " · " + mass + value;
        }
    }
}
