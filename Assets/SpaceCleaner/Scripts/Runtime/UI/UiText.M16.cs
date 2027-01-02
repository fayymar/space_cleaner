using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M16 PDA strings (RU/EN).</summary>
    public static partial class UiText
    {
        public static string PdaTitle => T("КПК · ПЕРСОНАЛЬНЫЙ АССИСТЕНТ", "PDA · PERSONAL DATA ASSISTANT");
        public static string PdaTimeSlowed(float scale) => T("Время ×", "Time ×") + scale.ToString("0.0#", C);
        public static string PdaClose => T("Закрыть  [Q]", "Close  [Q]");
        public static string PdaKeyHint => T("Q — КПК", "Q — PDA");

        public static string PdaTabName(PdaTab tab)
        {
            switch (tab)
            {
                case PdaTab.Mail: return T("Почта", "Mail");
                case PdaTab.Catalog: return T("Каталог", "Catalogue");
                case PdaTab.Components: return T("Компоненты", "Components");
                case PdaTab.Research: return T("Исследования", "Research");
                case PdaTab.Quests: return T("Задания", "Assignments");
                case PdaTab.Signals: return T("Сигналы", "Signals");
                case PdaTab.Equipment: return T("Оборудование", "Equipment");
                case PdaTab.Statistics: return T("Статистика", "Statistics");
                default: return T("Обзор", "Overview");
            }
        }

        // ---- overview
        public static string PdaCredits(long credits) => T("Кредиты: ", "Credits: ") + Number(credits);
        public static string PdaFuel(long fuel, long target) => T("Топливо: ", "Fuel: ") + Number(fuel) + " / " + Number(target);
        public static string PdaOrbit(double fraction) => T("Очищено на орбите: ", "Orbit cleaned: ") + PercentAdaptive(fraction);
        public static string PdaUnread(int unread, bool pending) => pending ? T("Письмо ждёт ответа", "A message awaits your answer")
            : unread > 0 ? T("Новых писем: ", "New messages: ") + unread.ToString(C) : T("Новых писем нет", "No new messages");
        public static string PdaResearchLine(int running, int slots) => T("Исследования: ", "Research: ") + running.ToString(C) + " / " + slots.ToString(C) + T(" слотов занято", " slots busy");
        public static string PdaPurchasable(int n) => n > 0 ? T("Можно купить в магазине корабля: ", "Can be bought at the ship's shop: ") + n.ToString(C) : T("Пока нечего купить", "Nothing affordable yet");
        public static string PdaTrackedHeader => T("Отслеживаемые покупки", "Tracked purchases");
        public static string PdaNoTracked => T("Отметьте товары в каталоге, чтобы следить за накоплением кредитов.", "Mark items in the catalogue to track your savings.");

        // ---- catalogue
        public static string PdaCatalogNote => T("Только просмотр. Покупка — в магазине главного корабля.", "View only. Buy at the mother ship's shop.");
        public static string PdaFilterAll => T("Все", "All");
        public static string PdaFilterAvailable => T("Доступно", "Available");
        public static string PdaFilterTracked => T("Отслеживаемые", "Tracked");
        public static string PdaTrack => T("Отслеживать", "Track");
        public static string PdaUntrack => T("Не отслеживать", "Untrack");
        public static string PdaLevel(int level, int levels) => levels > 1 ? T("ур. ", "lvl ") + level.ToString(C) + "/" + levels.ToString(C) : string.Empty;
        public static string PdaCost(long cost) => Number(cost) + T(" кр.", " cr");

        public static string PdaStatus(PdaCatalogEntry e)
        {
            switch (e.Status)
            {
                case PdaItemStatus.Available: return T("Доступно", "Available");
                case PdaItemStatus.Owned: return T("Приобретено", "Owned");
                case PdaItemStatus.MaxLevel: return T("Максимальный уровень", "Max level");
                case PdaItemStatus.NotEnoughCredits: return T("Не хватает ", "Short by ") + Number(e.MissingCredits) + T(" кр.", " cr");
                case PdaItemStatus.ResearchRequired: return T("Нужно исследование: ", "Research needed: ") + (e.RequiredTech ?? "?");
                case PdaItemStatus.PreviousLevelFirst: return T("Сначала предыдущий уровень", "Previous level first");
                case PdaItemStatus.ReservedForEssential: return T("Кредиты отложены на резак", "Credits kept for the cutter");
                default: return T("Недоступно", "Unavailable");
            }
        }

        public static string PdaFavoriteAvailable(string name, int more) => T("КПК: можно купить «", "PDA: you can now buy “") + name + T("»", "”")
            + (more > 0 ? T(" и ещё ", " and ") + more.ToString(C) + T("", " more") : string.Empty) + T(" — магазин корабля", " — ship's shop");

        // ---- components
        public static string PdaComponentsEmpty => T("Компонентов пока нет. Их находят сканером в тайниках и обломках.", "No components yet. The scanner finds them in caches and wrecks.");
        public static string PdaComponentNeeded => T("Нужно для:", "Needed for:");
        public static string PdaComponentSpare => T("Сейчас ни для чего не нужен", "Not needed by any open research");

        // ---- research
        public static string PdaResearchNote => T("Начать исследование можно только в лаборатории корабля.", "Research is started at the ship's lab.");
        public static string PdaResearchIdle => T("Сейчас ничего не исследуется.", "Nothing is being researched.");
        public static string PdaResearchDone(int done, int total) => T("Изучено технологий: ", "Technologies researched: ") + done.ToString(C) + " / " + total.ToString(C);
        public static string PdaSecondsLeft(double seconds) => T("осталось ", "left ") + PdaDuration(seconds);

        private static string PdaDuration(double seconds)
        {
            int s = (int)System.Math.Ceiling(System.Math.Max(0, seconds));
            return s >= 60 ? (s / 60).ToString(C) + T(" мин ", " min ") + (s % 60).ToString(C) + T(" с", " s") : s.ToString(C) + T(" с", " s");
        }

        public static string WristLetter => T("ПИСЬМО", "LETTER");
        public static string PdaOxygen(double seconds) => "O₂ " + ((int)System.Math.Ceiling(System.Math.Max(0, seconds))).ToString(C) + T(" с", " s");
    }
}
