using System.Text;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// All V2 player-facing strings, Russian and English (language from the existing settings). V2.2: every amount of debris is
    /// in PIECES ("шт."); litres never appear in the interface.
    /// </summary>
    public static class V2Text
    {
        private static string T(string ru, string en) => InputBindings.RewriteHints(UiText.En ? en : ru);

        public static string N(long v) => UiText.Number(v);

        public static string Credits(long cents) => N(V2Units.CentsToCredits(cents));

        public static string Fuel(long milli) => N(milli / 1000);

        public static string Pcs => T("шт.", "pcs");

        /// <summary>"18 / 50 шт."</summary>
        public static string Pieces(int have, int cap) => N(have) + " / " + N(cap) + " " + Pcs;

        // ---- HUD (the approved V1 layout: credits top left, progress top right, fuel right, O2 bottom left, cargo bottom right)
        public static string CreditsLabel => T("КРЕДИТЫ", "CREDITS");
        public static string ProgressLabel => T("ОЧИСТКА СВАЛКИ", "JUNKYARD CLEARED");
        public static string FuelLabel => T("ТОПЛИВО", "FUEL");
        public static string BackpackLabel => T("РЮКЗАК", "BACKPACK");
        public static string OxygenLabel => "O₂";
        public static string PerMinute => T("/мин", "/min");
        public static string IdsPerMinute => T("объектов/мин", "objects/min");
        public static string FurnaceYield => T("Доходность печи", "Furnace yield");
        public static string Buoys => T("Буи", "Buoys");
        public static string Drones => T("Дроны", "Drones");
        public static string Automation => T("автоматизация", "automation");
        public static string ToShip => T("Корабль", "Ship");
        public static string ToFurnace => T("Печь", "Furnace");
        public static string FuelFull => T("Бак полон", "Tank full");
        public static string Towed => T("Контейнер", "Container");

        /// <summary>"25 000 / 100 000 — 25%"</summary>
        public static string Progress(int done, int total) => N(done) + " / " + N(total) + " — " + (total > 0 ? (int)(100L * done / total) : 0) + "%";

        public static string ToolName(V2Tool t)
        {
            switch (t)
            {
                case V2Tool.Hands: return T("Руки", "Hands");
                case V2Tool.Magnet: return T("Магнит", "Magnet");
                case V2Tool.Net: return T("Сеть", "Net");
                case V2Tool.Gravity: return T("Сборщик", "Collector");
                default: return T("Захват", "Grabber");
            }
        }

        public static string ToolFullName(V2Tool t)
        {
            switch (t)
            {
                case V2Tool.Hands: return T("Робо-руки", "Robo Hand");
                case V2Tool.Magnet: return T("Электромагнит", "Electromagnet");
                case V2Tool.Net: return T("Импульсная сеть", "Impulse net");
                case V2Tool.Gravity: return T("Гравитационный сборщик", "Gravity collector");
                default: return T("Промышленный захват", "Industrial grabber");
            }
        }

        public static string SizeName(V2SizeClass s)
        {
            switch (s)
            {
                case V2SizeClass.Small: return T("мелкие", "small");
                case V2SizeClass.Medium: return T("средние", "medium");
                case V2SizeClass.Large: return T("крупные", "large");
                default: return T("огромные", "huge");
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

        // ---- prompts (V1 style: keycap, name, short info)
        public static string HandPrompt => T("[ЛКМ] Взять", "[LMB] Take");
        public static string MagnetPrompt => T("[ЛКМ] держать — притянуть металл", "[LMB] hold — pull metal");
        public static string NetPrompt => T("[ЛКМ] Выстрелить сетью", "[LMB] Fire the net");
        public static string GravityPrompt => T("[ЛКМ] держать — собирать", "[LMB] hold — collect");
        public static string GrabberPrompt => T("[ЛКМ] Захватить целиком", "[LMB] Grab it whole");
        public static string TooFar => T("Слишком далеко", "Too far");
        public static string FurnaceUnload(int n) => T("[E] Переработать в печи · " + N(n) + " шт.", "[E] Process in the furnace · " + N(n) + " pcs");
        public static string FurnaceEmptyHands => T("Печь: принесите мусор — переработка мгновенная", "Furnace: bring junk — processing is instant");
        public static string BuoyPrompt(int index, int pieces, int cap) => T("[E] Буй " + index + " · забрать " + Pieces(pieces, cap), "[E] Buoy " + index + " · take " + Pieces(pieces, cap));
        public static string ContainerPrompt(V2ContainerAction next, int index, int count, int cap, int backpack)
        {
            switch (next)
            {
                case V2ContainerAction.Anchored: return T("[E] Оставить контейнер " + index + " здесь · " + Pieces(count, cap), "[E] Leave container " + index + " here · " + Pieces(count, cap));
                case V2ContainerAction.Unloaded: return T("[E] Выгрузить рюкзак (" + N(backpack) + " шт.) в контейнер " + index + " · " + Pieces(count, cap),
                    "[E] Unload the backpack (" + N(backpack) + " pcs) into container " + index + " · " + Pieces(count, cap));
                default: return T("[E] Взять контейнер " + index + " на буксир · " + Pieces(count, cap), "[E] Tow container " + index + " · " + Pieces(count, cap));
            }
        }

        public static string TerminalShop => T("[E] Терминал: магазин", "[E] Terminal: shop");
        public static string TerminalReady => T("[E] Терминал: ВЕРНУТЬСЯ ДОМОЙ", "[E] Terminal: RETURN HOME");

        // ---- messages
        public static string Welcome => T("Очистите свалку и заполните бак — тогда корабль вернётся на Землю.", "Clear the junkyard and fill the tank — then the ship can return to Earth.");
        public static string SaveRefused => T("Сохранение не подошло — начата новая игра (копия файла сохранена рядом)", "The save could not be used — a new run started (a copy of the file was kept)");
        public static string ContinuedV22 => T("Продолжена партия V2.2: мусор на прежних местах, её файл не изменяется. Новая свалка со слоями — «Новая игра» в меню.",
            "Your V2.2 run continues: the debris stays where it was and its file is not changed. The new layered junkyard: \"New game\" in the menu.");
        public static string NewGame => T("Новая игра", "New game");
        public static string NewGameConfirm => T("Ещё раз — новая партия (копия в .bak)", "Again: new run (.bak copy kept)");
        public static string OldProfileKept => T("Сохранение V2.1 оставлено без изменений. V2.2 начинает новый профиль.", "The V2.1 save is kept unchanged. V2.2 starts a new profile.");
        public static string OxygenLow => T("Кислород на исходе — возвращайтесь в корабль", "Oxygen low — return to the ship");
        public static string Died => T("Кислород кончился. Содержимое рюкзака осталось в свалке.", "Out of oxygen. The backpack's contents drifted back into the junkyard.");
        public static string BackpackFull => T("Рюкзак полон — выгрузите его в печь", "Backpack full — unload it at the furnace");
        public static string GravityFull => T("Контейнер сборщика полон — выгрузите его в печь", "Collector container full — unload it at the furnace");
        public static string GrabberFull => T("Трюм захвата полон — выгрузите его в печь", "Grabber hold full — unload it at the furnace");
        public static string GrabberForLarge => T("Захват берёт только крупные объекты", "The grabber takes large objects only");
        public static string TankFull => T("Топливный бак полон! Излишки топлива теперь превращаются в кредиты.", "The fuel tank is full! Surplus fuel now turns into credits.");
        public static string ToolNotOwned(V2Tool t) => T(ToolFullName(t) + " — купите в магазине корабля", ToolFullName(t) + " — buy it at the ship's shop");

        public static string TooBig(V2SizeClass size, V2Tool needed)
        {
            string what = T("Слишком крупный объект (" + SizeName(size) + ")", "Too big (" + SizeName(size) + ")");
            return what + T(": нужен " + ToolFullName(needed) + " или улучшение мощности", ": needs the " + ToolFullName(needed) + " or a power upgrade");
        }

        public static string BuoyPlaced(int index) => T("Буй " + index + " установлен: он сам притягивает металлический мусор", "Buoy " + index + " placed: it pulls metal junk by itself");
        public static string NoBuoys => T("Магнитные буи — в магазине корабля", "Magnetic buoys are sold at the ship's shop");
        public static string BuoyTooClose => T("Слишком близко к кораблю для буя", "Too close to the ship for a buoy");
        public static string BuoyEmpty => T("Буй пока пуст", "The buoy is empty so far");
        public static string ContainerAnchored(int i) => T("Контейнер " + i + " оставлен: дроны-сборщики будут выгружаться в него", "Container " + i + " left here: collector drones will unload into it");
        public static string ContainerTowed(int i) => T("Контейнер " + i + " на буксире: в него идёт всё, что не влезло в рюкзак", "Container " + i + " in tow: it takes whatever does not fit into the backpack");
        public static string ContainerUnloaded(int moved, int count, int cap) => T("В контейнер: " + N(moved) + " шт. · " + Pieces(count, cap), "Into the container: " + N(moved) + " pcs · " + Pieces(count, cap));
        public static string RaresBurned(int count, long bonusCents) => T("Редкие находки: " + count + " шт. +" + Credits(bonusCents) + " кр", "Rare finds: " + count + " +" + Credits(bonusCents) + " cr");
        public static string ReadyToLaunch => T("Свалка очищена и бак полон! Терминал корабля: «Вернуться домой».", "The junkyard is clear and the tank is full! Ship terminal: \"Return home\".");
        public static string RareBurned(V2Rare r, long bonusCents) => T("Редкая находка: " + RareName(r) + " +" + Credits(bonusCents) + " кр", "Rare find: " + RareName(r) + " +" + Credits(bonusCents) + " cr");
        public static string LastObjects(int left) => T("Осталось " + N(left) + " объектов — маркеры показывают ближайшие", N(left) + " objects left — markers show the nearest");

        // ---- tutorial (short contextual hints, no modal windows)
        public static string TutMove => T("[W][A][S][D] — движение, мышь — обзор. Шлюз в конце коридора ведёт в космос.", "[W][A][S][D] move, mouse to look. The airlock at the end of the corridor leads outside.");
        public static string TutFly => T("В космосе: [W][A][S][D], [Space]/[Ctrl] — вверх/вниз, [Shift] — ускорение.", "In space: [W][A][S][D], [Space]/[Ctrl] up/down, [Shift] boost.");
        public static string TutPickup => T("Наведите прицел на небольшой обломок и нажмите [ЛКМ] — он сразу окажется в рюкзаке.", "Aim at a small piece and press [LMB] — it goes straight into the backpack.");
        public static string TutBackpack => T("Рюкзак полон. Вернитесь к печи у корабля — вместимость считается в штуках.", "The backpack is full. Fly back to the furnace at the ship — capacity counts pieces.");
        public static string TutOxygen => T("Кислород расходуется в открытом космосе. В корабле баллон пополняется.", "Oxygen drains in open space. The tank refills inside the ship.");
        public static string TutFurnace => T("У печи нажмите [E]: мусор мгновенно превращается в кредиты и топливо.", "At the furnace press [E]: junk instantly turns into credits and fuel.");
        public static string TutShop => T("Терминал магазина — в зале корабля. Купите первое улучшение.", "The shop terminal is in the ship's hall. Buy your first upgrade.");
        public static string TutGoal => T("Цель: переработать все 100 000 объектов и заполнить бак — тогда корабль вернётся на Землю.", "Goal: process all 100 000 objects and fill the tank — then the ship returns to Earth.");
        public static string TutTooBig => T("Крупные объекты берут другие инструменты: сборщик, захват или их улучшения мощности.", "Large objects need other tools: the gravity collector, the grabber or their power upgrades.");
        public static string TutMagnet => T("Электромагнит [2]: держите [ЛКМ] — притягивает сразу несколько металлических обломков.", "Electromagnet [2]: hold [LMB] — pulls several metal pieces at once.");
        public static string TutNet => T("Импульсная сеть [3]: [ЛКМ] — одним выстрелом ловит группу обломков в плотном скоплении.", "Impulse net [3]: [LMB] catches a whole group in a dense cluster with one shot.");
        public static string TutGravity => T("Гравитационный сборщик [4]: держите [ЛКМ] — непрерывный сбор в свой контейнер.", "Gravity collector [4]: hold [LMB] — continuous collection into its own container.");
        public static string TutGrabber => T("Промышленный захват [5]: [ЛКМ] по крупному объекту — берёт его целиком.", "Industrial grabber [5]: [LMB] on a large object — takes it whole.");
        public static string TutCollector => T("Дрон-сборщик работает сам: собирает мелкий мусор вокруг корабля и везёт в печь.", "The collector drone works on its own: it gathers small junk around the ship and takes it to the furnace.");
        public static string TutTransporter => T("Транспортировщик сам опустошает контейнеры и буи и возит груз в печь.", "The transporter empties containers and buoys by itself and hauls the load to the furnace.");
        public static string TutHeavy => T("Тяжёлый сборщик сам находит крупные объекты и доставляет их в печь целиком.", "The heavy collector finds large objects by itself and brings them to the furnace whole.");
        public static string TutBuoy => T("Магнитный буй: [B] — поставить впереди. Он сам притягивает металл; [E] у буя — забрать.", "Magnetic buoy: [B] places it ahead. It pulls metal by itself; [E] at the buoy takes the catch.");
        public static string TutContainer => T("Контейнер стоит у печи. [E] у контейнера — взять на буксир или выгрузить рюкзак.", "The container waits at the furnace. [E] at it — tow it or unload the backpack.");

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
        public static string StatsTitle => T("Статистика", "Statistics");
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
                case V2ShopCategory.Equipment: return T("Оборудование", "Equipment");
                default: return T("Дроны", "Drones");
            }
        }

        private static string Sz(double v) => SizeName((V2SizeClass)(int)System.Math.Round(v));

        /// <summary>Shop line of one stat: pieces, metres, seconds — never litres.</summary>
        public static string StatLine(V2Stat s, double v)
        {
            string pcs = " " + Pcs;
            switch (s)
            {
                case V2Stat.BackpackCap: return T("рюкзак " + N((long)v) + pcs, "backpack " + N((long)v) + pcs);
                case V2Stat.OxygenSec: return T("кислород " + v.ToString("0") + " с", "oxygen " + v.ToString("0") + " s");
                case V2Stat.JetpackSpeedK: return T("скорость полёта ×" + v.ToString("0.00"), "flight speed ×" + v.ToString("0.00"));
                case V2Stat.MagnetUnlocked:
                case V2Stat.NetUnlocked:
                case V2Stat.GravityUnlocked:
                case V2Stat.GrabberUnlocked: return v > 0 ? T("инструмент получен", "tool owned") : T("нет", "not owned");
                case V2Stat.MagnetRangeM:
                case V2Stat.NetRangeM:
                case V2Stat.GrabberRangeM: return T("дальность " + v.ToString("0") + " м", "range " + v.ToString("0") + " m");
                case V2Stat.MagnetPullCount: return T("одновременно " + v.ToString("0") + pcs, v.ToString("0") + " at once");
                case V2Stat.MagnetPullSpeedMps: return T("притяжение " + v.ToString("0") + " м/с", "pull " + v.ToString("0") + " m/s");
                case V2Stat.MagnetMaxSize:
                case V2Stat.NetMaxSize:
                case V2Stat.GravityMaxSize:
                case V2Stat.GrabberMaxSize:
                case V2Stat.CollectorMaxSize:
                case V2Stat.HeavyMaxSize: return T("объекты: до «" + Sz(v) + "»", "objects up to " + Sz(v));
                case V2Stat.NetSpreadM: return T("зона захвата " + v.ToString("0.0") + " м", "capture zone " + v.ToString("0.0") + " m");
                case V2Stat.NetMaxPieces: return T("за выстрел до " + N((long)v) + pcs, "up to " + N((long)v) + " per shot");
                case V2Stat.NetCooldownSec: return T("перезарядка " + v.ToString("0.0") + " с", "reload " + v.ToString("0.0") + " s");
                case V2Stat.GravityRadiusM:
                case V2Stat.BuoyRadiusM:
                case V2Stat.CollectorRadiusM:
                case V2Stat.HeavyRadiusM:
                case V2Stat.TransporterRadiusM: return T("радиус " + v.ToString("0") + " м", "radius " + v.ToString("0") + " m");
                case V2Stat.GravityRatePps:
                case V2Stat.BuoyRatePps: return T("сбор " + v.ToString("0.0") + " шт./с", "collects " + v.ToString("0.0") + " pcs/s");
                case V2Stat.GravityCapacity:
                case V2Stat.GrabberCapacity:
                case V2Stat.BuoyCapacity:
                case V2Stat.ContainerCapacity:
                case V2Stat.CollectorCapacity:
                case V2Stat.TransporterCapacity:
                case V2Stat.HeavyCapacity: return T("вместимость " + N((long)v) + pcs, "holds " + N((long)v) + pcs);
                case V2Stat.GrabberCycleSec:
                case V2Stat.HeavyCycleSec: return T("захват " + v.ToString("0.0") + " с", "grab " + v.ToString("0.0") + " s");
                case V2Stat.FurnaceCreditBp: return T("доходность ×" + (v / 10000.0).ToString("0.00") + " (и редкий бонус)", "yield ×" + (v / 10000.0).ToString("0.00") + " (incl. rare bonus)");
                case V2Stat.BuoyCount: return T("буёв: " + v.ToString("0"), "buoys: " + v.ToString("0"));
                case V2Stat.ContainerCount: return T("контейнеров: " + v.ToString("0"), "containers: " + v.ToString("0"));
                case V2Stat.CollectorCount: return T("сборщиков: " + v.ToString("0"), "collectors: " + v.ToString("0"));
                case V2Stat.TransporterCount: return T("транспортировщиков: " + v.ToString("0"), "transporters: " + v.ToString("0"));
                case V2Stat.HeavyCount: return T("тяжёлых сборщиков: " + v.ToString("0"), "heavy collectors: " + v.ToString("0"));
                case V2Stat.CollectorSpeedMps:
                case V2Stat.TransporterSpeedMps:
                case V2Stat.HeavySpeedMps: return T("скорость " + v.ToString("0.#") + " м/с", "speed " + v.ToString("0.#") + " m/s");
                default: return null;
            }
        }

        // ---- result
        public static string ResultTitle => T("Возвращение домой", "Home again");
        public static string NewRun => T("Новая игра (новая свалка)", "New game (new junkyard)");
        public static string PlayTime => T("Время игры", "Play time");
        public static string Earned => T("Заработано", "Earned");
        public static string Spent => T("Потрачено", "Spent");
        public static string Processed => T("Переработано объектов", "Objects processed");
        public static string FuelProduced => T("Топливный бак", "Fuel tank");
        public static string RareFound => T("Редкие находки", "Rare finds");
        public static string Purchases => T("Куплено улучшений", "Upgrades bought");
        public static string ManualShare => T("Вручную / автоматизацией", "Manual / automated");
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
            sb.AppendLine("SPACE CLEANER V2.2 — run result");
            sb.AppendLine("seed=" + r.Seed.ToString("X16") + " rare=" + r.RareCount);
            sb.AppendLine("play_seconds=" + r.PlaySeconds.ToString("0"));
            sb.AppendLine("ids_burned=" + r.IdsBurned + " rare_burned=" + r.RareBurned);
            sb.AppendLine("credits_earned=" + V2Units.CentsToCredits(r.CreditsEarnedCents) + " credits_spent=" + V2Units.CentsToCredits(r.CreditsSpentCents));
            sb.AppendLine("fuel_produced_milli=" + r.FuelProducedMilli + " overflow_milli=" + r.FuelOverflowMilli + " overflow_credits=" + V2Units.CentsToCredits(r.OverflowCreditsCents));
            sb.AppendLine("rare_bonus_credits=" + V2Units.CentsToCredits(r.RareBonusCents));
            sb.AppendLine("purchases=" + r.Purchases);
            sb.AppendLine("manual_ids=" + r.ManualOriginals + " automated_ids=" + r.AutomatedOriginals);
            if (r.ManualByHour != null)
            {
                for (int h = 0; h < r.ManualByHour.Length; h++)
                {
                    if (r.ManualByHour[h] + r.AutomatedByHour[h] > 0)
                    {
                        sb.AppendLine("hour_" + (h + 1) + "_manual=" + r.ManualByHour[h] + " automated=" + r.AutomatedByHour[h]);
                    }
                }
            }

            return sb.ToString();
        }
    }
}
