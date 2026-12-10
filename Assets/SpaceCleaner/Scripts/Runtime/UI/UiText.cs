using System.Globalization;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// All player-facing strings in one place (Russian for the prototype). Localization (M8)
    /// will replace this class with a table lookup.
    /// </summary>
    public static class UiText
    {
        private static readonly CultureInfo Ru = CreateCulture();

        public const string Title = "SPACE CLEANER — прототип M7";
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
        public const string OxygenWarning = "Кислород на исходе — вернитесь в капсулу";
        public const string OxygenCritical = "КИСЛОРОД КРИТИЧЕСКИЙ!";
        public const string Respawned = "Кислород закончился. Вы очнулись в капсуле. Несданный мусор вернулся в космос.";
        public const string ShopPrompt = "[E] Магазин улучшений";
        public const string ShopTitle = "МАГАЗИН УЛУЧШЕНИЙ";
        public const string ShopTabSuit = "Скафандр";
        public const string ShopTabTools = "Инструменты";
        public const string ShopTabDrones = "Дроны";
        public const string ShopTabProtection = "Защита";
        public const string ShopClose = "Закрыть (Esc)";
        public const string ShopMaxLevel = "Максимальный уровень";
        public const string ShopNotEnough = "не хватает кредитов";
        public const string ShipZoneLabel = "Корабль";
        public const string CapsuleZoneLabel = "Капсула";
        public const string InventoryTitle = "Грузовой отсек";
        public const string InventoryEmpty = "Пусто";
        public const string UpgradesTitle = "Улучшения";
        public const string NoUpgrades = "Нет";
        public const string IncineratorEmptyPrompt = "Камера сжигания: груз пуст";
        public const string ToolsTitle = "Инструменты";
        public const string ToolLocked = "магазин";
        public const string CutterCutPrompt = "Удерживайте ЛКМ — резать крепление";
        public const string CutterTakePrompt = "Крепление обломка: возьмите резак [3]";
        public const string CutterBuyPrompt = "Крепление обломка: нужен резак (магазин корабля)";
        public const string InventoryFull = "Грузовой отсек заполнен — сдайте мусор в камеру сжигания";
        public const string Controls =
            "Мышь — обзор   W/S — вперёд/назад по взгляду   A/D — вбок   Space/Ctrl — вверх/вниз   Shift — ускорение\n" +
            "На корабле: WASD — ходьба, Space — прыжок, Shift — бег   Пульт в капсуле — карта полётов\n" +
            "E — подобрать/использовать   1 руки, 2 магнит, 3 резак; ЛКМ — применить (держать)   F — фонарь   Tab — груз   J — журнал   Esc — пауза   F1 — отладка";

        public static string ToolName(ToolKind tool)
        {
            switch (tool)
            {
                case ToolKind.Hands: return "Руки";
                case ToolKind.Magnet: return "Магнит";
                case ToolKind.Cutter: return "Резак";
                default: return tool.ToString();
            }
        }

        public static string ToolInHand(ToolKind tool)
        {
            switch (tool)
            {
                case ToolKind.Magnet: return "Магнит: держите ЛКМ — мелкий мусор перед вами летит в грузовой отсек";
                case ToolKind.Cutter: return "Резак: наведите на светящееся крепление обломка и держите ЛКМ";
                default: return "Руки: E или ЛКМ — подобрать";
            }
        }

        public static string ToolNotOwned(ToolKind tool) => ToolName(tool) + " ещё не куплен — магазин на корабле, вкладка «Инструменты»";
        public static string EmptyToolSlot(int slot) => "Слот " + slot.ToString(Ru) + " пуст";
        public static string HotbarSlot(int slot, ToolKind tool) => slot.ToString(Ru) + "  " + ToolName(tool);
        public static string PartCutOff(string partName) => "Отрезано: " + partName;
        public static string WreckDismantled(string wreckName) => wreckName + " разобран полностью";
        public static string CutProgress(double fraction, double secondsLeft)
            => "Резка " + ((int)(fraction * 100)).ToString(Ru) + " %   ещё " + secondsLeft.ToString("0.0", Ru) + " с";
        public static string MagnetStatus(int pulled) => pulled > 0 ? "Магнит: тянет " + pulled.ToString(Ru) : "Магнит: нет мусора в конусе";
        public static string Wrecks(int dismantled, int total) => "Крупные обломки  " + dismantled.ToString(Ru) + " / " + total.ToString(Ru) + " разобрано";

        public static string CollectPrompt(string debrisName) => "[E] Подобрать: " + debrisName;
        public static string InventoryFullPrompt(string debrisName) => debrisName + " — отсек полон";
        public static string IncineratorPrompt(long units) => "[E] Сжечь груз (" + Units(units) + ")";

        public static string InZone(string zoneLabel) => zoneLabel + ": кислород пополняется";

        public static string LocationName(CapsuleLocation location)
            => location == CapsuleLocation.MotherShip ? "корабль" : "сектор";

        public const string ShipName = "Корабль-база";

        public const string NavigationPrompt = "[E] Автопилот: карта полётов (корабль и сектора)";

        public static string AutopilotStarted(string place, float seconds)
            => "Автопилот: курс на «" + place + "», в пути " + Mathf.CeilToInt(seconds).ToString(Ru) + " с";

        public const string ArrivedAtShip = "Капсула пристыкована к кораблю. Магазин — в зале за шлюзом.";

        public static string ArrivedAtSector(string sector) => "Капсула в секторе «" + sector + "». Выход — через люк сзади.";

        public static string AutopilotStatus(string place, float secondsLeft)
            => "АВТОПИЛОТ → " + place + "   осталось " + Mathf.CeilToInt(secondsLeft).ToString(Ru) + " с";

        // ---- M4: sectors and the flight map

        public const string NavigationTitle = "Карта полётов";
        public const string NavigationClose = "Закрыть (Esc)";
        public const string NavigationHere = "Капсула здесь";
        public const string NavigationShipNote = "магазин, кислород";
        public const string OpenSpace = "Открытый космос";

        public const string SectorProgressReset =
            "Сектор изменён в настройках: его прогресс начат заново (остальное сохранение цело).";

        public static string NavigationFly(float seconds) => "Лететь (~" + Mathf.CeilToInt(seconds).ToString(Ru) + " с)";

        public static string NavigationSector(string name, double cleaned, long units)
            => name + "   очищено " + Percent(cleaned) + "   (мусора на " + Units(units) + ")";

        public static string NavigationLocked(string previous, double need, double now)
            => "Закрыт: очистите «" + previous + "» на " + Percent(need) + " (сейчас " + Percent(now) + ")";

        public static string NavigationDistance(float metres)
            => metres >= 1000f ? (metres / 1000f).ToString("0.0", Ru) + " км" : Mathf.RoundToInt(metres).ToString(Ru) + " м";

        public static string NavigationTotal(double fraction) => "Всё пространство очищено на " + Percent(fraction);

        public static string SectorUnlocked(string sector)
            => "Открыт новый сектор: «" + sector + "». Лететь — через пульт капсулы.";

        public static string SectorLocked(string sector, string previous, double need, double now)
            => "Сектор «" + sector + "» закрыт: очистите «" + previous + "» на " + Percent(need) + " (сейчас " + Percent(now) + ")";

        public static string SectorCleaned(string sector, double fraction) => sector + ": очищено " + Percent(fraction);

        public static string Percent(double fraction) => (fraction * 100.0).ToString(fraction > 0 && fraction < 0.1 ? "0.0" : "0", Ru) + " %";

        public static string BranchName(UpgradeEffectKind branch)
        {
            switch (branch)
            {
                case UpgradeEffectKind.InventoryCapacity: return "Грузовой отсек";
                case UpgradeEffectKind.OxygenCapacity: return "Кислород";
                case UpgradeEffectKind.JetpackSpeedPercent: return "Реактивный ранец";
                case UpgradeEffectKind.MagnetTier: return "Магнит";
                case UpgradeEffectKind.CutterTier: return "Плазменный резак";
                case UpgradeEffectKind.DroneCount: return "Дроны-сборщики";
                case UpgradeEffectKind.DroneTier: return "Модель дронов";
                case UpgradeEffectKind.RadiationShieldTier: return "Защита от радиации";
                case UpgradeEffectKind.ArmorTier: return "Броня скафандра";
                case UpgradeEffectKind.FlashlightTier: return "Фонарь шлема";
                default: return branch.ToString();
            }
        }

        /// <summary>What a value of this branch means for the player, e.g. "вместимость 30 ед.".</summary>
        public static string BranchEffect(UpgradeEffectKind branch, double value)
        {
            switch (branch)
            {
                case UpgradeEffectKind.InventoryCapacity: return "вместимость " + Units((long)value);
                case UpgradeEffectKind.OxygenCapacity: return "запас " + ((long)value).ToString(Ru) + " с";
                case UpgradeEffectKind.JetpackSpeedPercent: return "скорость ×" + value.ToString("0.00", Ru);
                case UpgradeEffectKind.DroneCount: return "дронов: " + ((long)value).ToString(Ru);
                default: return value.ToString(Ru);
            }
        }

        /// <summary>What a tool tier gives, e.g. "дальность 13 м, тяга 8 м/с".</summary>
        public static string ToolTierEffect(UpgradeEffectKind branch, int tier, GameBalance balance)
        {
            if (tier <= 0)
            {
                return branch == UpgradeEffectKind.FlashlightTier && balance.Protection != null
                    ? "обычный, луч " + balance.Protection.BaseFlashlightRange.ToString("0", Ru) + " м"
                    : "нет";
            }

            var tools = balance.Tools;
            switch (branch)
            {
                case UpgradeEffectKind.MagnetTier:
                    return "дальность " + Pick(tools.MagnetRangeByTier, tier).ToString("0", Ru) + " м, тяга " + Pick(tools.MagnetPullSpeedByTier, tier).ToString("0", Ru) + " м/с";
                case UpgradeEffectKind.CutterTier:
                    return "скорость резки ×" + Pick(tools.CutterSpeedByTier, tier).ToString("0.0#", Ru);
                case UpgradeEffectKind.RadiationShieldTier:
                    return balance.Protection == null ? tier.ToString(Ru) : "блокирует " + Percent(Pick(balance.Protection.RadiationShieldByTier, tier)) + " дозы";
                case UpgradeEffectKind.ArmorTier:
                    return balance.Protection == null ? tier.ToString(Ru) : "гасит " + Percent(Pick(balance.Protection.ArmorByTier, tier)) + " ударов";
                case UpgradeEffectKind.FlashlightTier:
                    return balance.Protection == null ? tier.ToString(Ru) : "луч " + Pick(balance.Protection.FlashlightRangeByTier, tier).ToString("0", Ru) + " м";
                case UpgradeEffectKind.DroneTier:
                    return balance.Drones == null ? tier.ToString(Ru)
                        : "радиус " + Pick(balance.Drones.RangeByTier, tier).ToString("0", Ru) + " м, скорость " + Pick(balance.Drones.SpeedByTier, tier).ToString("0", Ru) + " м/с";
                default:
                    return tier.ToString(Ru);
            }
        }

        private static float Pick(float[] values, int tier)
        {
            if (values == null || values.Length == 0)
            {
                return 0f;
            }

            return values[System.Math.Max(0, System.Math.Min(tier, values.Length) - 1)];
        }

        public static string ShopLevel(int owned, int total) => "уровень " + owned.ToString(Ru) + " / " + total.ToString(Ru);
        public static string ShopBuy(long cost) => "Купить за " + Number(cost) + " кр.";
        public static string NextUpgradeHint(string name, long cost) => "Следующее: " + name + " — " + Number(cost) + " кр. (магазин на корабле)";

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

        // ---------------------------------------------------------------- M5 drones

        /// <summary>Status panel line, e.g. "Дроны: 2 из 3 в работе · сожжено 1 234 ед.".</summary>
        public static string DroneStatus(int busy, int count, bool canWork, bool traveling, long deliveredUnits)
        {
            string state = traveling ? "на борту (полёт)"
                : !canWork ? "ждут у капсулы в секторе"
                : busy == 0 ? "в радиусе нет мусора"
                : busy.ToString(Ru) + " из " + count.ToString(Ru) + " в работе";
            return "Дроны: " + state + (deliveredUnits > 0 ? " · сожгли " + Units(deliveredUnits) : string.Empty);
        }

        // ---------------------------------------------------------------- M6 hazards

        public const string RespawnedRadiation = "Доза радиации смертельна. Вы очнулись в капсуле. Несданный мусор вернулся в космос.";
        public const string StormStarted = "Поток обломков! Снаружи кислород уходит быстрее — укройтесь в капсуле";
        public const string StormEnded = "Поток обломков прошёл";
        public const string DarkSector = "Здесь темно — включите фонарь [F]";

        public static string StormWarning(float seconds) => "Поток обломков через " + System.Math.Max(1, (int)System.Math.Ceiling(seconds)).ToString(Ru) + " с! Вернитесь в капсулу";

        public static string RadiationWarning(double dose) => "Радиация: доза " + Percent(dose) + "! Вернитесь в капсулу";

        public static string Radiation(double dose) => "Радиация: " + Percent(dose);

        /// <summary>Status line for streams in the current sector.</summary>
        public static string StormStatus(StormState storm)
        {
            switch (storm.Phase)
            {
                case StormPhase.Active: return "ПОТОК ОБЛОМКОВ: ещё " + System.Math.Max(1, (int)System.Math.Ceiling(storm.SecondsLeft)).ToString(Ru) + " с";
                case StormPhase.Warning: return "Поток обломков через " + System.Math.Max(1, (int)System.Math.Ceiling(storm.SecondsLeft)).ToString(Ru) + " с";
                default: return "Следующий поток через " + System.Math.Max(1, (int)System.Math.Ceiling(storm.SecondsLeft)).ToString(Ru) + " с";
            }
        }

        /// <summary>Shown when the player enters a dangerous sector.</summary>
        public static string SectorHazards(SectorDefinition def)
        {
            string text = def.DisplayName + ": ";
            bool first = true;
            if (def.RadiationPerSecond > 0)
            {
                text += "радиация";
                first = false;
            }

            if (def.HasStorms)
            {
                text += (first ? string.Empty : ", ") + "потоки обломков";
                first = false;
            }

            if (def.Darkness >= 0.5f)
            {
                text += (first ? string.Empty : ", ") + "темнота";
            }

            return text + ". Защита — в магазине корабля.";
        }

        public static string DronesBought(int count) => "Дроны: " + count.ToString(Ru) + ". Они работают, пока капсула стоит в секторе.";

        // ---------------------------------------------------------------- M7 story

        public const string TakeBlackBox = "[E] Забрать чёрный ящик";
        public const string JournalTitle = "ЖУРНАЛ";
        public const string JournalEmpty = "Сообщений пока нет. Работайте — эфир оживёт.";
        public const string JournalClose = "Закрыть (J / Esc)";
        public const string JournalAnswer = "Ответ:";
        public const string JournalChoiceFinal = "Выбор окончательный и сразу сохраняется.";
        public const string ReturnHomeButton = "ВЕРНУТЬСЯ НА ЗЕМЛЮ (финал)";
        public const string ReturnHomeHint = "Топлива хватает на дорогу домой. После финала можно продолжить уборку.";
        public const string EndingContinue = "Продолжить уборку";
        public const string EndingTitle = "ФИНАЛ";

        public static string ChannelName(StoryChannel channel)
        {
            switch (channel)
            {
                case StoryChannel.Terminal: return "Терминал";
                case StoryChannel.Letter: return "Письмо";
                case StoryChannel.BlackBox: return "Чёрный ящик";
                case StoryChannel.Document: return "Документ";
                default: return "Радио";
            }
        }

        public static string StoryIncoming(StoryMessage m, bool needsAnswer)
        {
            string head = m.Channel == StoryChannel.Radio ? "Радио · " + m.From + ": «" + FirstSentence(m.Text) + "»"
                : ChannelName(m.Channel) + " — " + (string.IsNullOrEmpty(m.Title) ? m.From : m.Title);
            return head + "   [J — журнал" + (needsAnswer ? ", ждут ответа" : string.Empty) + "]";
        }

        /// <summary>Status line under the HUD panel: unread messages and a pending choice.</summary>
        public static string JournalStatus(int unread, bool pendingChoice)
            => "Журнал [J]: " + (unread > 0 ? "новых " + unread.ToString(Ru) : "всё прочитано") + (pendingChoice ? " · ждут ответа" : string.Empty);

        public static string JournalEntry(StoryMessage m, bool unread)
            => (unread ? "● " : "   ") + ChannelName(m.Channel) + ": " + (string.IsNullOrEmpty(m.Title) ? m.From : m.Title);

        public static string JournalFrom(StoryMessage m) => ChannelName(m.Channel) + " · " + m.From;

        public static string JournalChosen(string option) => "Вы ответили: " + option;

        public static string SecretsProgress(int found, int total) => "Чёрные ящики: " + found.ToString(Ru) + " из " + total.ToString(Ru);

        public static string BlackBoxFound(int found, int total) => "Чёрный ящик найден (" + found.ToString(Ru) + " из " + total.ToString(Ru) + "). Запись — в журнале [J]";

        public static string ReturnHomeLocked(long fuel, long target)
            => "Домой: нужно " + target.ToString("N0", Ru) + " топлива (сейчас " + fuel.ToString("N0", Ru) + ")";

        /// <summary>Statistics block of the ending screen.</summary>
        public static string EndingStats(GameSession s, int secretsFound, int secretsTotal, int endingsSeen, int endingsTotal)
        {
            var t = System.TimeSpan.FromSeconds(System.Math.Max(0, s.PlayTimeSeconds));
            return "Время в космосе: " + ((int)t.TotalHours).ToString(Ru) + " ч " + t.Minutes.ToString(Ru) + " мин\n" +
                   "Очищено всего пространства: " + Percent(s.CleanedFraction) + "\n" +
                   "Сожжено мусора: " + Units(s.Ledger.RecycledUnits) + "\n" +
                   "Гибелей: " + s.Deaths.ToString(Ru) + "\n" +
                   SecretsProgress(secretsFound, secretsTotal) + "\n" +
                   "Финалов увидено: " + endingsSeen.ToString(Ru) + " из " + endingsTotal.ToString(Ru);
        }

        private static string FirstSentence(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            int cut = text.IndexOfAny(new[] { '.', '!', '?', '\n' });
            string first = cut > 0 ? text.Substring(0, cut + (text[cut] == '\n' ? 0 : 1)) : text;
            return first.Length > 90 ? first.Substring(0, 87) + "…" : first;
        }
    }
}
