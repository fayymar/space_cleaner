using System.Text;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>All V2 player-facing strings, Russian and English (language from the existing settings).</summary>
    public static class V2Text
    {
        private static string T(string ru, string en) => InputBindings.RewriteHints(UiText.En ? en : ru);

        public static string N(long v) => UiText.Number(v);

        public static string Credits(long cents) => N(V2Units.CentsToCredits(cents));

        public static string Fuel(long milli) => (milli / 1000.0).ToString(UiText.En ? "N1" : "N1", System.Globalization.CultureInfo.GetCultureInfo(UiText.En ? "en-US" : "ru-RU"));

        // ---- HUD
        public static string Cleared => T("Очищено", "Cleared");
        public static string Remaining => T("осталось", "left");
        public static string CreditsLabel => T("Кредиты", "Credits");
        public static string FuelLabel => T("Топливо для возвращения", "Fuel for the trip home");
        public static string OxygenLabel => T("Кислород", "Oxygen");
        public static string CargoLabel => T("Груз скафандра", "Suit cargo");
        public static string GravityLabel => T("Гравиконтейнер", "Gravity container");
        public static string ContainerLabel => T("Буксируемый контейнер", "Towed container");
        public static string ContainerFar => T("далеко", "out of reach");
        public static string PerMinute => T("/мин", "/min");
        public static string IdsPerMinute => T("объектов/мин", "objects/min");
        public static string FurnaceYield => T("Доходность печи", "Furnace yield");
        public static string Buoys => T("Буи", "Buoys");
        public static string Drones => T("Дроны", "Drones");
        public static string ToShip => T("Корабль", "Ship");
        public static string ToFurnace => T("Печь", "Furnace");
        public static string FuelFull => T("Бак полон", "Tank full");

        public static string ToolName(V2Tool t)
        {
            switch (t)
            {
                case V2Tool.Hands: return T("Робо-рука", "Robo Hand");
                case V2Tool.Magnet: return T("Магнит", "Magnet");
                case V2Tool.Cutter: return T("Резак", "Cutter");
                case V2Tool.Buoy: return T("Магнитный буй", "Magnetic buoy");
                default: return T("Грависборщик", "Gravity collector");
            }
        }

        public static string RareName(V2Rare r)
        {
            switch (r)
            {
                case V2Rare.ValuablesContainer: return T("Контейнер с ценностями", "Valuables container");
                case V2Rare.FlightRecorder: return T("Бортовой самописец", "Flight recorder");
                case V2Rare.ComputeModule: return T("Вычислительный модуль", "Compute module");
                case V2Rare.PreciousComponent: return T("Драгоценный компонент", "Precious component");
                default: return "";
            }
        }

        public static string CategoryName(V2Category c)
        {
            switch (c)
            {
                case V2Category.SmallDebris: return T("Мелкий мусор", "Small junk");
                case V2Category.IndustrialScrap: return T("Промышленный лом", "Industrial scrap");
                case V2Category.Electronics: return T("Электроника", "Electronics");
                case V2Category.TechModules: return T("Технический модуль", "Tech module");
                case V2Category.LargeWreckage: return T("Крупный обломок", "Large wreckage");
                default: return T("Особо ценный обломок", "High-value wreck");
            }
        }

        // ---- prompts
        public static string HandPrompt(float seconds) => T("[ЛКМ] держать — взять (" + seconds.ToString("0.0") + " с)", "[LMB] hold — take (" + seconds.ToString("0.0") + " s)");
        public static string HandBreakPrompt(float seconds) => T("[ЛКМ] держать — отломить часть (" + seconds.ToString("0.0") + " с)", "[LMB] hold — break off a part (" + seconds.ToString("0.0") + " s)");
        public static string TooFar => T("Слишком далеко для руки", "Too far for the hand");
        public static string CutPrompt => T("[ЛКМ] — разрезать", "[LMB] — cut");
        public static string FurnaceUnload(int n) => T("[E] Выгрузить в печь (" + n + " шт.)", "[E] Unload into the furnace (" + n + ")");
        public static string FurnaceEmptyHands => T("Печь: принесите мусор — переработка мгновенная", "Furnace: bring junk — processing is instant");
        public static string BuoyPlacePrompt(int unplaced) => unplaced > 0 ? T("[ЛКМ] — поставить буй (свободно: " + unplaced + ")", "[LMB] — place a buoy (" + unplaced + " left)") : T("[ЛКМ] — переставить самый пустой буй сюда", "[LMB] — move the emptiest buoy here");
        public static string BuoyPrompt(int index, int pieces, int liters, int cap) => T("[E] Буй " + index + ": забрать " + pieces + " шт. (" + N(liters) + " / " + N(cap) + " л)", "[E] Buoy " + index + ": take " + pieces + " (" + N(liters) + " / " + N(cap) + " L)");
        public static string TerminalShop => T("[E] Терминал: магазин", "[E] Terminal: shop");
        public static string TerminalReady => T("[E] Терминал: ВЕРНУТЬСЯ ДОМОЙ", "[E] Terminal: RETURN HOME");

        // ---- messages
        public static string Welcome => T("Свалку нужно очистить полностью, а бак — заполнить. Выйдите через шлюз, соберите мусор рукой [ЛКМ] и выгрузите его в печь снаружи корабля [E].",
            "Clear the whole junkyard and fill the tank. Leave through the airlock, collect junk with the hand [LMB] and unload it into the furnace outside the ship [E].");
        public static string SaveRefused => T("Сохранение V2 не подошло — начата новая игра (копия старого файла сохранена рядом)", "The V2 save could not be used — a new run started (a copy of the old file was kept)");
        public static string OxygenLow => T("Кислород на исходе — возвращайтесь в корабль", "Oxygen low — return to the ship");
        public static string Died => T("Кислород кончился. Груз скафандра остался в свалке.", "Out of oxygen. The suit cargo drifted back into the junkyard.");
        public static string CargoFull => T("Груз полон — выгрузите его в печь", "Cargo full — unload it at the furnace");
        public static string GravityFull => T("Гравиконтейнер полон — выгрузите его в печь", "Gravity container full — unload it at the furnace");
        public static string TankFull => T("Топливный бак полон! Излишки топлива теперь превращаются в кредиты.", "The fuel tank is full! Surplus fuel now turns into credits.");
        public static string BuoyPlaced(int index) => T("Буй " + index + " установлен: он сам притягивает мусор в свой трюм", "Buoy " + index + " placed: it pulls junk into its hold by itself");
        public static string RaresBurned(int count, long bonusCents) => T("Редкие находки: " + count + " шт. +" + Credits(bonusCents) + " кр", "Rare finds: " + count + " +" + Credits(bonusCents) + " cr");
        public static string CutterTooSmall => T("Эту деталь уже не разрезать", "This piece cannot be cut any further");
        public static string CutterTooBig(int max) => T("Слишком крупно для резака (до " + N(max) + " л). Рука справится медленно.", "Too big for the cutter (up to " + N(max) + " L). The hand can do it slowly.");
        public static string ReadyToLaunch => T("Свалка очищена и бак полон! Терминал корабля: «Вернуться домой».", "The junkyard is clear and the tank is full! Ship terminal: \"Return home\".");
        public static string RareBurned(V2Rare r, long bonusCents) => T("Редкая находка: " + RareName(r) + " +" + Credits(bonusCents) + " кр", "Rare find: " + RareName(r) + " +" + Credits(bonusCents) + " cr");

        // ---- menus
        public static string Title => "SPACE CLEANER";
        public static string Continue => T("Продолжить", "Continue");
        public static string Quit => T("Выйти", "Quit");
        public static string Resume => T("Вернуться в игру", "Resume");
        public static string SaveAndQuit => T("Сохранить и выйти", "Save and quit");
        public static string Paused => T("Пауза", "Paused");
        public static string Language => T("Язык: русский", "Language: English");
        public static string Close => T("Закрыть [Esc]", "Close [Esc]");
        public static string ShopTitle => T("Терминал корабля", "Ship terminal");
        public static string Buy => T("Купить", "Buy");
        public static string MaxLevel => T("Максимум", "Maxed");
        public static string NeedsItem(string name) => T("Сначала: " + name, "Requires: " + name);
        public static string Level(int l, int max) => T("ур. " + l + "/" + max, "lvl " + l + "/" + max);
        public static string ReturnHome => T("ВЕРНУТЬСЯ ДОМОЙ", "RETURN HOME");
        public static string NotReady(int left, double tank) => T("Возвращение домой: осталось " + N(left) + " объектов, бак " + (tank * 100).ToString("0.0") + " %",
            "Return home: " + N(left) + " objects left, tank " + (tank * 100).ToString("0.0") + " %");

        public static string Category(V2ShopCategory c)
        {
            switch (c)
            {
                case V2ShopCategory.Tools: return T("Инструменты", "Tools");
                case V2ShopCategory.Gear: return T("Снаряжение", "Gear");
                case V2ShopCategory.Furnace: return T("Печь", "Furnace");
                default: return T("Автоматизация", "Automation");
            }
        }

        public static string StatLine(V2Stat s, double v)
        {
            switch (s)
            {
                case V2Stat.CarryLiters: return T("объём груза " + N((long)v) + " л", "cargo " + N((long)v) + " L");
                case V2Stat.HandRateLps: return T("рука " + v.ToString("0") + " л/с", "hand " + v.ToString("0") + " L/s");
                case V2Stat.HandReachM: return T("дальность " + v.ToString("0.0") + " м", "reach " + v.ToString("0.0") + " m");
                case V2Stat.OxygenSec: return T("кислород " + v.ToString("0") + " с", "oxygen " + v.ToString("0") + " s");
                case V2Stat.MagnetRadiusM: return T("радиус " + v.ToString("0") + " м", "radius " + v.ToString("0") + " m");
                case V2Stat.MagnetPull: return T("одновременно " + v.ToString("0") + " шт.", v.ToString("0") + " at once");
                case V2Stat.CutterCooldownSec: return T("перезарядка " + v.ToString("0.0") + " с", "cooldown " + v.ToString("0.0") + " s");
                case V2Stat.CutterMaxLiters: return T("до " + N((long)v) + " л", "up to " + N((long)v) + " L");
                case V2Stat.GravityRadiusM: return T("радиус " + v.ToString("0") + " м", "radius " + v.ToString("0") + " m");
                case V2Stat.GravityCapacityL: return T("объём " + N((long)v) + " л", "volume " + N((long)v) + " L");
                case V2Stat.GravityMaxLiters: return T("предмет до " + N((long)v) + " л", "items up to " + N((long)v) + " L");
                case V2Stat.ContainerCapacityL: return T("объём " + N((long)v) + " л", "volume " + N((long)v) + " L");
                case V2Stat.CompressorRatio: return T("сжатие ×" + v.ToString("0.0"), "compression ×" + v.ToString("0.0"));
                case V2Stat.FurnaceCreditBp: return T("доходность ×" + (v / 10000.0).ToString("0.00") + " (и редкий бонус)", "yield ×" + (v / 10000.0).ToString("0.00") + " (incl. rare bonus)");
                case V2Stat.BuoyCount: return T("буёв: " + v.ToString("0"), "buoys: " + v.ToString("0"));
                case V2Stat.BuoyRadiusM: return T("радиус " + v.ToString("0") + " м", "radius " + v.ToString("0") + " m");
                case V2Stat.BuoyRateLps: return T("притяжение " + N((long)v) + " л/с", "pull " + N((long)v) + " L/s");
                case V2Stat.BuoyCapacityL: return T("трюм " + N((long)v) + " л", "hold " + N((long)v) + " L");
                case V2Stat.CollectorCount: return T("сборщиков: " + v.ToString("0"), "collectors: " + v.ToString("0"));
                case V2Stat.TransporterCount: return T("транспортировщиков: " + v.ToString("0"), "transporters: " + v.ToString("0"));
                case V2Stat.DismantlerCount: return T("демонтажников: " + v.ToString("0"), "dismantlers: " + v.ToString("0"));
                case V2Stat.CollectorRadiusM:
                case V2Stat.DismantlerRadiusM: return T("радиус " + v.ToString("0") + " м", "radius " + v.ToString("0") + " m");
                case V2Stat.CollectorCapacityL:
                case V2Stat.TransporterCapacityL: return T("ёмкость " + N((long)v) + " л", "capacity " + N((long)v) + " L");
                case V2Stat.CollectorSpeedMps:
                case V2Stat.TransporterSpeedMps: return T("скорость " + v.ToString("0") + " м/с", "speed " + v.ToString("0") + " m/s");
                case V2Stat.DismantlerRateLps: return T("разбор " + N((long)v) + " л/с", "dismantling " + N((long)v) + " L/s");
                default: return null;
            }
        }

        // ---- result
        public static string ResultTitle => T("Возвращение домой", "Home again");
        public static string NewRun => T("Новая игра (новая свалка)", "New game (new junkyard)");
        public static string PlayTime => T("Время игры", "Play time");
        public static string Earned => T("Заработано", "Earned");
        public static string Spent => T("Потрачено", "Spent");
        public static string FuelProduced => T("Выработано топлива", "Fuel produced");
        public static string RareFound => T("Редких находок сожжено", "Rare finds burned");
        public static string Purchases => T("Покупок", "Purchases");
        public static string ManualShare => T("Вручную / автоматикой", "Manual / automated");
        public static string OverflowIncome => T("Кредиты за излишки топлива", "Credits from surplus fuel");
        public static string RareIncome => T("Бонусы редких находок", "Rare find bonuses");
        public static string DroneCount => T("Дронов", "Drones");
        public static string ShopNow => T("сейчас", "now");
        public static string ShopNext => T("после покупки", "after purchase");
        public static string NeedCredits(long cents) => T("Не хватает " + Credits(cents) + " кр", "Need " + Credits(cents) + " more cr");

        public static string Duration(double seconds)
        {
            int s = (int)seconds;
            return (s / 3600) + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        public static string ResultRecord(V2RunResult r, V2Root root)
        {
            var sb = new StringBuilder();
            sb.AppendLine("SPACE CLEANER V2 — run result");
            sb.AppendLine("seed=" + r.Seed.ToString("X16") + " rare=" + r.RareCount);
            sb.AppendLine("play_seconds=" + r.PlaySeconds.ToString("0"));
            sb.AppendLine("ids_burned=" + r.IdsBurned + " rare_burned=" + r.RareBurned);
            sb.AppendLine("credits_earned=" + V2Units.CentsToCredits(r.CreditsEarnedCents));
            sb.AppendLine("fuel_produced_milli=" + r.FuelProducedMilli + " overflow_milli=" + r.FuelOverflowMilli + " overflow_credits=" + V2Units.CentsToCredits(r.OverflowCreditsCents));
            sb.AppendLine("rare_bonus_credits=" + V2Units.CentsToCredits(r.RareBonusCents));
            sb.AppendLine("purchases=" + r.Purchases);
            sb.AppendLine("manual_ids=" + root.ManualOriginalsBurned + " automated_ids=" + root.AutomatedOriginalsBurned);
            return sb.ToString();
        }
    }
}
