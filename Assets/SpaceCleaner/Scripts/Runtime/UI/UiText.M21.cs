using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M21 quest strings (RU/EN). Quest titles and texts live in the quest data (both languages).</summary>
    public static partial class UiText
    {
        public static string QuestsActive => T("Активные задания", "Active assignments");
        public static string QuestsOffered => T("Предложения «Орбитекс»", "Orbitex offers");
        public static string QuestsDone => T("Выполнено", "Completed");
        public static string QuestsNoneActive => T("Нет активных заданий.", "No active assignments.");
        public static string QuestsNoneOffered => T("Новых предложений нет. Дополнительные задания необязательны.", "No new offers. Extra assignments are optional.");
        public static string QuestAccept => T("Принять", "Accept");
        public static string QuestDecline => T("Отказаться", "Decline");
        public static string QuestMakePrimary => T("Отслеживать", "Track");
        public static string QuestPrimaryMark => T("· основное", "· main");
        public static string QuestTrackedMark => T("· отслеживается", "· tracked");

        public static string QuestTitle(QuestDefinition q) => En ? q.TitleEn : q.TitleRu;
        public static string QuestText(QuestDefinition q) => En ? q.TextEn : q.TextRu;

        /// <summary>Owner requirement 11: HUD line for the primary tracked assignment ("Assignment: title · progress"), or null when none is active.</summary>
        public static string QuestTracker(GameSession s)
        {
            string id = s?.PrimaryQuest;
            var q = id != null ? s.QuestCatalog.Find(id) : null;
            if (q == null || s.GetQuestStatus(id) != QuestStatus.Active)
            {
                return null;
            }

            var (cur, target) = s.GetQuestProgress(id);
            string title = QuestTitle(q);
            if (title.Length > 34)
            {
                title = title.Substring(0, 33) + "…";
            }

            return T("Задание: ", "Assignment: ") + title + "  ·  " + QuestProgress(q, cur, target);
        }

        public static string QuestProgress(QuestDefinition q, long cur, long target)
        {
            switch (q.Objective)
            {
                case QuestObjectiveKind.CleanSector:
                    return T("Очищено ", "Cleared ") + (cur / 10.0).ToString("0.#", C) + " / " + (target / 10.0).ToString("0.#", C) + " %";
                case QuestObjectiveKind.ResearchTech:
                case QuestObjectiveKind.ReachSector:
                    return cur >= target ? T("Готово", "Done") : T("Не выполнено", "Not done yet");
                default:
                    return Number(cur) + " / " + Number(target);
            }
        }

        public static string QuestReward(QuestDefinition q, GameSession s)
        {
            string r = T("Награда: ", "Reward: ");
            bool any = false;
            if (q.RewardCredits > 0)
            {
                r += Number(q.RewardCredits) + T(" кр.", " cr");
                any = true;
            }

            if (q.RewardFuel > 0)
            {
                r += (any ? ", " : string.Empty) + Number(q.RewardFuel) + T(" топлива", " fuel");
                any = true;
            }

            if (!string.IsNullOrEmpty(q.RewardComponentId) && q.RewardComponentCount > 0)
            {
                int i = s.Research.FindComponentIndex(q.RewardComponentId);
                string name = i >= 0 ? s.Research.Components[i].DisplayName : q.RewardComponentId;
                r += (any ? ", " : string.Empty) + name + " ×" + q.RewardComponentCount.ToString(C);
                any = true;
            }

            return any ? r : string.Empty;
        }

        public static string QuestOfferedNote(QuestDefinition q) => T("ВЕГА: новое предложение — ", "VEGA: a new offer — ") + QuestTitle(q) + T(" (КПК → Задания)", " (PDA → Assignments)");
        public static string QuestStartedNote(QuestDefinition q) => T("Новое задание: ", "New assignment: ") + QuestTitle(q);
        public static string QuestCompletedNote(QuestDefinition q) => T("Задание выполнено: ", "Assignment complete: ") + QuestTitle(q);
    }
}
