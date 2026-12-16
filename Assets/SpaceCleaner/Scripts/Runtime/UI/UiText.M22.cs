using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M21 signals and M22 exploration strings (RU/EN).</summary>
    public static partial class UiText
    {
        public static string SignalTitle(SignalDefinition s) => En ? s.TitleEn : s.TitleRu;
        public static string SiteTitle(SiteDefinition s) => En ? s.TitleEn : s.TitleRu;

        public static string SignalCategoryName(SignalCategory c)
        {
            switch (c)
            {
                case SignalCategory.Corporate: return T("Корпоративный", "Corporate");
                case SignalCategory.Sos: return "SOS";
                case SignalCategory.Unknown: return T("Неизвестный", "Unknown");
                case SignalCategory.Encrypted: return T("Зашифрованный", "Encrypted");
                case SignalCategory.Archive: return T("Архивный", "Archive");
                default: return T("Таинственный", "Mysterious");
            }
        }

        public static string SignalStatusName(SignalStatus s)
        {
            switch (s)
            {
                case SignalStatus.Intercepted: return T("перехвачен — идёт поиск", "intercepted — searching");
                case SignalStatus.Located: return T("координаты известны", "location known");
                case SignalStatus.Resolved: return T("найден", "found");
                default: return string.Empty;
            }
        }

        public static string SignalInterceptedNote(SignalDefinition s) => T("Шлем перехватил сигнал: ", "The helmet picked up a signal: ") + SignalTitle(s) + T(" (КПК → Сигналы)", " (PDA → Signals)");
        public static string SignalDecodedNote(SignalDefinition s) => T("Сигнал расшифрован: ", "Signal decoded: ") + SignalTitle(s);
        public static string SiteFoundNote(SiteDefinition s) => T("Найдено: ", "Found: ") + SiteTitle(s);

        public static string SignalSearchHint(float distance, float radius) =>
            T("Область поиска: ", "Search area: ") + Number((long)distance) + T(" м до центра, радиус ", " m to the centre, radius ") + Number((long)radius) + T(" м", " m");

        public static string SignalStrengthHint(float strength) => T("Сила сигнала: ", "Signal strength: ") + ((int)(strength * 100f)).ToString(C) + " %";
        public static string SignalOtherSector => T("Сигнал идёт из другого сектора.", "The signal comes from another sector.");
        public static string SignalsEmpty => T("Сигналов пока нет. Шлем слушает эфир сам.", "No signals yet. The helmet listens on its own.");
        public static string SignalArchiveDone => T("Прослушать", "Listen");

        public static string SiteRepairPrompt(SiteSystems s) => T("[E] Восстановить: ", "[E] Restore: ") + SystemName(s);

        public static string SiteRepairBlocked(SiteSystems s, SiteOutcome why)
        {
            switch (why)
            {
                case SiteOutcome.NeedsSystem: return SystemName(s) + T(": сначала питание", ": power first");
                case SiteOutcome.NeedsComponent: return SystemName(s) + T(": нужен энергоблок", ": needs an energy core");
                case SiteOutcome.AlreadyDone: return SystemName(s) + T(": работает", ": working");
                default: return SystemName(s);
            }
        }

        public static string SiteTakePrompt(SiteFind f) => T("[E] Забрать: ", "[E] Take: ") + (f == null ? string.Empty : En ? f.TitleEn : f.TitleRu);
        public static string SiteFindSealed(SiteFind f) => (f == null ? string.Empty : En ? f.TitleEn : f.TitleRu) + T(": заперто, нет питания", ": sealed, no power");

        public static string SiteSystemRestored(SiteSystems s) => T("Восстановлено: ", "Restored: ") + SystemName(s);

        public static string SiteFindTaken(string findId, GameSession s)
        {
            foreach (var site in s.Exploration.Sites)
            {
                var f = site.Finds.Find(x => x.Id == findId);
                if (f != null)
                {
                    return T("Находка: ", "Find: ") + (En ? f.TitleEn : f.TitleRu) + (f.Credits > 0 ? " +" + Number(f.Credits) + T(" кр.", " cr") : string.Empty);
                }
            }

            return findId;
        }

        public static string SystemName(SiteSystems s)
        {
            switch (s)
            {
                case SiteSystems.Power: return T("питание", "power");
                case SiteSystems.Lights: return T("освещение", "lights");
                case SiteSystems.Gravity: return T("гравитация", "gravity");
                case SiteSystems.Pressure: return T("герметичность", "pressure");
                default: return T("жизнеобеспечение", "life support");
            }
        }
    }
}
