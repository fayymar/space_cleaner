using SpaceCleaner.Core;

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

        public static string MailImportantMark => "★ ";
    }
}
