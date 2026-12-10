using System.Globalization;
using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// All player-facing strings in one place (Russian for the prototype). Localization (M8)
    /// will replace this class with a table lookup.
    /// </summary>
    public static class UiText
    {
        private static readonly CultureInfo Ru = CreateCulture();

        public const string Title = "SPACE CLEANER — прототип M1";
        public const string Paused = "ПАУЗА";
        public const string Resume = "Продолжить";
        public const string SaveGame = "Сохранить";
        public const string NewGame = "Начать заново (удалить сохранение)";
        public const string ConfirmNewGame = "Точно удалить сохранение? Нажмите ещё раз.";
        public const string Quit = "Выйти из игры";
        public const string Saved = "Игра сохранена";
        public const string SaveFailed = "Не удалось сохранить игру";
        public const string LoadedBackup = "Основное сохранение повреждено — загружена резервная копия";
        public const string LoadFailed = "Сохранение не читается — начата новая игра (файл не удалён)";
        public const string OxygenWarning = "Кислород на исходе — вернитесь к капсуле";
        public const string OxygenCritical = "КИСЛОРОД КРИТИЧЕСКИЙ!";
        public const string Respawned = "Кислород закончился. Вы очнулись в капсуле. Несданный мусор вернулся в космос.";
        public const string InCapsule = "Капсула: кислород пополняется";
        public const string InventoryTitle = "Грузовой отсек";
        public const string InventoryEmpty = "Пусто";
        public const string UpgradesTitle = "Улучшения";
        public const string NoUpgrades = "Нет";
        public const string IncineratorEmptyPrompt = "Камера сжигания: груз пуст";
        public const string TerminalAllOwnedPrompt = "Терминал: все улучшения куплены";
        public const string ToolNotAvailable = "Инструменты появятся позже (M3). Сейчас — руки.";
        public const string InventoryFull = "Грузовой отсек заполнен — сдайте мусор в камеру сжигания";
        public const string Controls =
            "Мышь — обзор   W/S — вперёд/назад по взгляду   A/D — вбок   Space/Ctrl — вверх/вниз   Shift — ускорение\n" +
            "E или ЛКМ — подобрать/использовать   F — фонарь   Tab — груз   Esc — пауза   F1 — отладка (только редактор/dev)";

        public static string CollectPrompt(string debrisName) => "[E] Подобрать: " + debrisName;
        public static string InventoryFullPrompt(string debrisName) => debrisName + " — отсек полон";
        public static string IncineratorPrompt(long units) => "[E] Сжечь груз (" + Units(units) + ")";

        public static string TerminalPrompt(string upgradeName, long cost, bool affordable)
            => "[E] Купить «" + upgradeName + "» за " + Number(cost) + " кр." + (affordable ? string.Empty : " — не хватает кредитов");

        public static string Recycled(RecycleResult r) => "Сожжено: " + Units(r.Units) + "   +" + Number(r.Credits) + " кр.   +" + Number(r.Fuel) + " топлива";
        public static string Purchased(string upgradeName) => "Куплено: " + upgradeName;

        public static string PurchaseFailed(PurchaseOutcome outcome)
        {
            switch (outcome)
            {
                case PurchaseOutcome.NotEnoughCredits: return "Не хватает кредитов";
                case PurchaseOutcome.AlreadyOwned: return "Уже куплено";
                case PurchaseOutcome.MissingPrerequisite: return "Сначала купите предыдущее улучшение";
                default: return "Покупка невозможна";
            }
        }

        public static string Oxygen(double seconds) => "Кислород  " + ((int)System.Math.Ceiling(seconds)).ToString(Ru) + " с";
        public static string Cargo(long used, long capacity) => "Груз  " + Number(used) + " / " + Number(capacity);
        public static string Credits(long credits) => "Кредиты  " + Number(credits);
        public static string Fuel(long fuel, long target) => "Топливо до Земли  " + Number(fuel) + " / " + Number(target);
        public static string Cleaned(double fraction) => "Сектор очищен  " + (fraction * 100.0).ToString("0.0", Ru) + " %";

        public static string Number(long value) => value.ToString("N0", Ru);

        public static string Units(long units) => Number(units) + " ед.";

        private static CultureInfo CreateCulture()
        {
            try
            {
                return CultureInfo.GetCultureInfo("ru-RU");
            }
            catch (CultureNotFoundException)
            {
                return CultureInfo.InvariantCulture;
            }
        }
    }
}
