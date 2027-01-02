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
        public static string FurnaceYield => T("Переработчик: кредиты / топливо", "Recycler: credits / fuel");
        public static string Drones => T("Дроны", "Drones");
        public static string DroneChargeName => T("Заряд дронов", "Drone charge");
        public static string DroneChargeLine(double charge, double capacity) => charge < 1
            ? T("Дроны ждут: собирайте мусор", "Drones are waiting: collect junk")
            : DroneChargeName + " " + System.Math.Max(1, (long)(100 * charge / System.Math.Max(1, capacity))) + "%";
        public static string DronesOutOfCharge => T("Дроны без заряда. Собирайте мусор инструментами, чтобы они работали", "The drones are out of charge. Collect junk with your tools to keep them working");
        public static string Automation => T("автоматизация", "automation");
        public static string ToShip => T("Корабль", "Ship");
        public static string ToFurnace => T("Переработчик", "Recycler");
        public static string FuelFull => T("Бак полон", "Tank full");
        public static string Towed => T("Контейнер", "Container");

        /// <summary>
        /// Share processed with hundredths, rounded DOWN: "100.00%" appears only when every object is processed
        /// (99 999 of 100 000 is still "99.99%").
        /// </summary>
        public static string Percent(int done, int total)
        {
            long bp = total > 0 ? 10000L * done / total : 0;
            return (bp / 100) + "." + (bp % 100).ToString("00") + "%";
        }

        // ---- the large screen in the hall
        public static string StationTitle => T("СТАНЦИЯ МОДЕРНИЗАЦИИ", "UPGRADE STATION");
        public static string StationHint => T("Подойдите к пульту, чтобы открыть терминал", "Step up to the console to open the terminal");

        public static string StationValues(long credits, int done, int total, int fuelPercent) =>
            T("Кредиты: ", "Credits: ") + N(credits) + "\n" + T("Свалка очищена: ", "Junkyard cleared: ") + Percent(done, total) + "\n"
            + T("Топливо: ", "Fuel: ") + fuelPercent + "%";

        /// <summary>"25 000 / 100 000 — 25.00%"</summary>
        public static string Progress(int done, int total) => N(done) + " / " + N(total) + " — " + Percent(done, total);

        public static string ToolName(V2Tool t)
        {
            switch (t)
            {
                case V2Tool.Hands: return T("Руки", "Hands");
                case V2Tool.Gravity: return T("Сборщик", "Collector");
                case V2Tool.Net: return T("Сеть", "Net");
                case V2Tool.Graviton: return T("Гравитон", "Graviton");
                case V2Tool.Phase: return T("Фаз. сеть", "Phase net");
                default: return T("Реле", "Relay");
            }
        }

        public static string ToolFullName(V2Tool t)
        {
            switch (t)
            {
                case V2Tool.Hands: return T("Перчатки скафандра", "Suit gloves");
                case V2Tool.Gravity: return T("Гравитационный сборщик", "Gravity collector");
                case V2Tool.Net: return T("Импульсная сеть", "Impulse net");
                case V2Tool.Graviton: return T("Гравитон", "Graviton");
                case V2Tool.Phase: return T("Фазовая сеть", "Phase net");
                default: return T("Квантовый ретранслятор", "Quantum relay");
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
        public static string HandPrompt => T("[E] Взять", "[E] Take");
        public static string NetPrompt => T("[ЛКМ] Выстрелить сетью", "[LMB] Fire the net");
        public static string GravityPrompt => T("[ЛКМ] держать — собирать", "[LMB] hold — collect");
        public static string PulledAtOnce(int n) => T(": до ", ": up to ") + n + T(" шт. одновременно", " pcs at once");
        public static string RelayPrompt => T("[ЛКМ] Отправить группу в переработчик", "[LMB] Send the group to the recycler");
        public static string TooFar => T("Слишком далеко", "Too far");
        public static string FurnaceUnload(int n) => T("[E] Переработать · " + N(n) + " шт.", "[E] Process · " + N(n) + " pcs");
        public static string FurnaceEmptyHands => T("Переработчик: принесите мусор — начисление мгновенное", "Recycler: bring junk — the payout is instant");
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

        /// <summary>A run of an earlier version was continued; retired equipment was paid back (credits, 0 when there was none).</summary>
        public static string ContinuedEarlier(long refundCredits)
        {
            string text = T("Продолжена партия прежней версии: мусор на прежних местах, её файл не изменяется. Новая свалка — «Новая игра» в меню.",
                "A run of an earlier version continues: the debris stays where it was and its file is not changed. New junkyard: \"New game\" in the menu.");
            return refundCredits > 0
                ? text + " " + T("За снятое оборудование возвращено " + N(refundCredits) + " кр.", N(refundCredits) + " cr returned for retired equipment.")
                : text;
        }

        public static string NewGame => T("Новая игра", "New game");
        public static string NewGameConfirm => T("Ещё раз — новая партия (копия в .bak)", "Again: new run (.bak copy kept)");
        public static string OldProfileKept => T("Сохранение V2.1 оставлено без изменений. Начат новый профиль.", "The V2.1 save is kept unchanged. A new profile starts.");
        public static string OxygenLow => T("Кислород на исходе — возвращайтесь в корабль", "Oxygen low — return to the ship");
        public static string Died => T("Кислород кончился. Содержимое рюкзака осталось в свалке.", "Out of oxygen. The backpack's contents drifted back into the junkyard.");
        public static string SettingsPickupNumbers => T("Числа при подборе (+1)", "Pickup numbers (+1)");

        /// <summary>PDA advice in one line: what slowed the cleaning most in the last five minutes, the purchase that helps, its price.</summary>
        public static string Advice(V2SlowdownAdvice a, V2ShopItem item)
        {
            string cause;
            switch (a.Cause)
            {
                case V2SlowdownCause.SmallBackpack: cause = T("маленький рюкзак", "small backpack"); break;
                case V2SlowdownCause.LongRoad: cause = T("долгая дорога к кораблю", "long way to the ship"); break;
                case V2SlowdownCause.LowPower: cause = T("не хватает мощности", "not enough power"); break;
                case V2SlowdownCause.FewDrones: cause = T("мало дронов", "few drones"); break;
                case V2SlowdownCause.LowOxygen: cause = T("кончается кислород", "oxygen runs out"); break;
                default: return string.Empty;
            }

            return T("Тормозит: ", "Slows you: ") + cause + T(". Поможет: ", ". Helps: ") + (UiText.En ? item.NameEn : item.NameRu) + (a.Level > 1 ? T(", ур. ", ", lvl ") + a.Level : string.Empty) + " · " + Credits(a.PriceCents) + T(" кр", " cr");
        }

        public static string BackpackFull => T("Рюкзак полон — отнесите груз в переработчик", "Backpack full — take the load to the recycler");
        public static string GravityFull => T("Контейнер инструмента полон — отнесите груз в переработчик", "Tool container full — take the load to the recycler");
        public static string RelayRecharging(double seconds) => T("Ретранслятор перезаряжается: " + N((long)System.Math.Ceiling(seconds)) + " с", "The relay is recharging: " + N((long)System.Math.Ceiling(seconds)) + " s");
        public static string RelayNothing => T("В луче нет подходящих объектов — заряд не потрачен", "Nothing suitable in the beam — no charge used");
        public static string TankFull => T("Топливный бак полон! Излишки топлива теперь превращаются в кредиты.", "The fuel tank is full! Surplus fuel now turns into credits.");

        public static string TooBig(V2SizeClass size, V2Tool needed)
        {
            string what = T("Слишком крупный объект (" + SizeName(size) + ")", "Too big (" + SizeName(size) + ")");
            return what + T(": нужен " + ToolFullName(needed) + " или улучшение мощности", ": needs the " + ToolFullName(needed) + " or a power upgrade");
        }

        public static string ContainerAnchored(int i) => T("Контейнер " + i + " оставлен: дроны-сборщики сами вывезут груз, когда он в их радиусе", "Container " + i + " left here: collector drones will empty it when it is within their radius");
        public static string ContainerTowed(int i) => T("Контейнер " + i + " на буксире: в него идёт всё, что не влезло в рюкзак", "Container " + i + " in tow: it takes whatever does not fit into the backpack");
        public static string ContainerUnloaded(int moved, int count, int cap) => T("В контейнер: " + N(moved) + " шт. · " + Pieces(count, cap), "Into the container: " + N(moved) + " pcs · " + Pieces(count, cap));
        public static string RaresBurned(int count, long bonusCents) => T("Редкие находки: " + count + " шт. +" + Credits(bonusCents) + " кр", "Rare finds: " + count + " +" + Credits(bonusCents) + " cr");
        public static string ReadyToLaunch => T("Свалка очищена и бак полон! Терминал корабля: «Вернуться домой».", "The junkyard is clear and the tank is full! Ship terminal: \"Return home\".");
        public static string RareBurned(V2Rare r, long bonusCents) => T("Редкая находка: " + RareName(r) + " +" + Credits(bonusCents) + " кр", "Rare find: " + RareName(r) + " +" + Credits(bonusCents) + " cr");
        public static string LastObjects(int left) => T("Осталось " + N(left) + " объектов — маркеры показывают ближайшие", N(left) + " objects left — markers show the nearest");

        // ---- sectors (the course map in the hall)
        private static readonly string[] SectorRu = { "Зона высадки", "Ракетное кладбище", "Пояс спутников" };
        private static readonly string[] SectorEn = { "Landing zone", "Rocket graveyard", "Satellite belt" };
        private static readonly string[] SectorAboutRu =
        {
            "Вещи экипажа и белая обшивка. Мелочь стоит мало, зато её легко собирать.",
            "Ступени ракет, баки и двигатели. Много лома, крупным кускам нужны мощные инструменты.",
            "Разбитые спутники, фольга и панели. Электроника, дорогие модули и ценные находки.",
        };
        private static readonly string[] SectorAboutEn =
        {
            "The crew's things and white plating. Small, cheap and easy to collect.",
            "Rocket stages, tanks and engines. Lots of scrap; the big pieces need strong tools.",
            "Wrecked satellites, foil and panels. Electronics, costly modules and valuable finds.",
        };

        public static string SectorName(int i) => UiText.En ? SectorEn[i] : SectorRu[i];
        public static string SectorAbout(int i) => UiText.En ? SectorAboutEn[i] : SectorAboutRu[i];
        public static string SectorClosed => T("закрыт", "locked");
        public static string MapTitle => T("КУРС КОРАБЛЯ", "SHIP'S COURSE");
        public static string MapPrompt => T("[E] Курс корабля: карта секторов", "[E] Set the ship's course");
        public static string MapHere => T("Корабль здесь", "The ship is here");
        public static string MapFly => T("Лететь", "Fly there");
        public static string MapClose => T("Закрыть (Esc)", "Close (Esc)");
        public static string MapMeanValue => T("Предмет в среднем, кр.", "Average object, credits");
        public static string MapCleared => T("Очищено", "Cleared");
        public static string MapUnlock(int sector) => T("Откроется после 60% очистки сектора «" + SectorRu[sector - 1] + "»", "Opens after 60% of the " + SectorEn[sector - 1] + " is cleared");
        public static string MapNote => T("Летит весь корабль: дроны и контейнеры возвращаются на борт вместе с грузом.", "The whole ship flies: drones and containers come aboard with their load.");
        public static string MapOldRun => T("В этой игре одно общее поле. Три сектора будут в новой игре.", "This run has one single field. A new game has the three sectors.");
        public static string FlightTo(int i) => T("КУРС: ", "COURSE: ") + SectorName(i).ToUpperInvariant();
        public static string SectorArrived(int i) => T("Корабль на месте: ", "Arrived: ") + SectorName(i);
        public static string SectorOpened(int i) => T("Открыт сектор «" + SectorRu[i] + "». Курс выбирают на столе в зале", "New sector open: " + SectorEn[i] + ". Set the course at the table in the hall");
        public static string SectorClean(int i) => T("Сектор «" + SectorRu[i] + "» чист. Выберите другой курс на столе в зале", SectorEn[i] + " is clean. Set another course at the table in the hall");

        // ---- tutorial (short contextual hints, no modal windows)
        public static string TutMove => T("[W][A][S][D] — движение, мышь — обзор. Шлюз в конце коридора ведёт в космос.", "[W][A][S][D] move, mouse to look. The airlock at the end of the corridor leads outside.");
        public static string TutFly => T("В космосе: [W][A][S][D], [Space]/[Ctrl] — вверх/вниз, [Shift] — ускорение.", "In space: [W][A][S][D], [Space]/[Ctrl] up/down, [Shift] boost.");
        public static string TutPickup => T("Наведите прицел на небольшой обломок и нажмите [E] или [ЛКМ] — он сразу окажется в рюкзаке.", "Aim at a small piece and press [E] or [LMB] — it goes straight into the backpack.");
        public static string TutBackpack => T("Рюкзак полон. Вернитесь к переработчику на корпусе корабля — вместимость считается в штуках.", "The backpack is full. Fly back to the recycler on the ship's hull — capacity counts pieces.");
        public static string TutOxygen => T("Кислород расходуется в открытом космосе. В корабле баллон пополняется.", "Oxygen drains in open space. The tank refills inside the ship.");
        public static string TutFurnace => T("У переработчика нажмите [E]: мусор мгновенно превращается в кредиты и топливо.", "At the recycler press [E]: junk instantly turns into credits and fuel.");
        public static string TutShop => T("Терминал магазина — в зале корабля. Купите первое улучшение.", "The shop terminal is in the ship's hall. Buy your first upgrade.");
        public static string TutGoal => T("Цель: переработать все 100 000 объектов и заполнить бак — тогда корабль вернётся на Землю.", "Goal: process all 100 000 objects and fill the tank — then the ship returns to Earth.");
        public static string TutTooBig => T("Крупные объекты берут старшие инструменты: Гравитон, Фазовая сеть, ретранслятор и улучшения мощности.", "Large objects need the later tools: Graviton, Phase net, the relay and power upgrades.");
        public static string TutGravity => T("Гравитационный сборщик [2]: держите [ЛКМ] — весь мусор впереди летит в рюкзак.", "Gravity collector [2]: hold [LMB] — all the junk ahead flies into the backpack.");
        public static string TutNet => T("Импульсная сеть [3]: [ЛКМ] — одним выстрелом ловит группу обломков в плотном скоплении.", "Impulse net [3]: [LMB] catches a whole group in a dense cluster with one shot.");
        public static string TutGraviton => T("Гравитон [4]: держите [ЛКМ] — широкое поле и большой контейнер, с улучшением берёт крупные объекты.", "Graviton [4]: hold [LMB] — a wide field and a large container; takes large objects once upgraded.");
        public static string TutPhase => T("Фазовая сеть [5]: [ЛКМ] — захватывает большую группу на дальней дистанции.", "Phase net [5]: [LMB] catches a large group at long range.");
        public static string TutRelay => T("Квантовый ретранслятор [6]: [ЛКМ] — группа в луче сразу уходит в переработчик, минуя рюкзак. Затем перезарядка.", "Quantum relay [6]: [LMB] sends the group in the beam straight to the recycler, past the backpack. Then it recharges.");
        public static string TutCollector => T("Дрон-сборщик возит мелкий мусор в переработчик, пока есть заряд. Заряд дают ваши инструменты: чем сильнее инструмент, тем больше.", "The collector drone takes small junk to the recycler while it has charge. Your tools give the charge: the stronger the tool, the more.");
        public static string TutContainer => T("Контейнер стоит у переработчика. [E] у контейнера — взять на буксир или выгрузить рюкзак.", "The container waits at the recycler. [E] at it — tow it or unload the backpack.");

        // ---- menus
        public static string Title => "SPACE CLEANER";
        public static string Continue => T("Продолжить", "Continue");
        public static string Quit => T("Выйти", "Quit");
        public static string Resume => T("Вернуться в игру", "Resume");
        public static string SaveAndQuit => T("Сохранить и выйти", "Save and quit");
        public static string Paused => T("Пауза", "Paused");
        public static string Close => T("Закрыть [Esc]", "Close [Esc]");
        public static string ShopTitle => T("Терминал корабля", "Ship terminal");
        public static string PdaSecondKey => T("КПК (вторая кнопка)", "PDA (second key)");
        public static string PdaClose => T("Закрыть  [Tab]", "Close  [Tab]");
        public static string PdaHeader => T("КПК", "PDA");
        private static readonly string[] PdaTabsRu = { "Письма", "Скафандр", "Инструменты", "Сектора", "Статистика" };
        private static readonly string[] PdaTabsEn = { "Letters", "Suit", "Tools", "Sectors", "Statistics" };
        public static string PdaTab(int i) => UiText.En ? PdaTabsEn[i] : PdaTabsRu[i];
        public static string LetterNew => T("Новое письмо", "New letter");
        public static string LetterRead => T("[Tab] прочитать", "[Tab] read");
        public static string LetterFrom(string who) => T("от: ", "from: ") + who;
        public static string LetterAnswered(string answer) => T("Ваш ответ: ", "Your answer: ") + answer;
        public static string LettersEmpty => T("Писем пока нет", "No letters yet");
        public static string StatsTitle => T("Статистика", "Statistics");
        public static string Buy => T("Купить", "Buy");
        public static string Settings => T("Настройки", "Settings");
        public static string Characteristic => T("Характеристика", "Characteristic");
        public static string Price => T("Цена", "Price");
        public static string Owned => T("Куплено", "Owned");
        public static string Locked => T("Закрыто", "Locked");
        public static string AllBought => T("Все уровни куплены", "Every level is bought");
        public static string MaxLevel => T("Максимум", "Maxed");
        public static string NeedsItem(string name) => T("Сначала: " + name, "Requires: " + name);
        public static string Level(int l, int max) => T("ур. " + l + "/" + max, "lvl " + l + "/" + max);
        public static string TakeApart => T("Разобрать", "Take apart");
        public static string PutTogether => T("Собрать", "Put together");

        /// <summary>Name of a part of a tool that was taken apart (keys of V2ShopHologram.Section).</summary>
        public static string ToolPart(string key)
        {
            switch (key)
            {
                case "body": return T("Корпус", "Body");
                case "emitter": return T("Излучатель", "Emitter");
                case "coils": return T("Катушки", "Coils");
                case "battery": return T("Батарея", "Battery");
                case "chamber": return T("Приёмник", "Receiver");
                case "barrel": return T("Ствол", "Barrel");
                case "canister": return T("Сеть", "Net");
                case "pods": return T("Грузы сети", "Net weights");
                case "bottle": return T("Баллон", "Gas bottle");
                case "reactor": return T("Реактор", "Reactor");
                case "petals": return T("Лепестки", "Petals");
                default: return T("Рукоять", "Grips");
            }
        }

        public static string Upgrade => T("Улучшить", "Upgrade");
        public static string UpgradeChosen => T("Выбрано улучшение", "Chosen upgrade");
        public static string NewToolChosen => T("Новый инструмент", "New tool");
        /// <summary>Title of an upgrade card: the size limit is called power there, as in the upgrades' names.</summary>
        public static string CardName(V2Stat s)
        {
            switch (s)
            {
                case V2Stat.GravityMaxSize:
                case V2Stat.NetMaxSize:
                case V2Stat.GravitonMaxSize:
                case V2Stat.PhaseMaxSize:
                case V2Stat.RelayMaxSize:
                case V2Stat.CollectorMaxSize: return T("Мощность", "Power");
                default: return StatName(s);
            }
        }

        public static string LevelOf(int l, int max) => T("ур. " + l + " из " + max, "lvl " + l + " of " + max);
        public static string RecyclerLevel(int l, int max, long restCents) =>
            T("Сейчас уровень " + l + " из " + max, "Level " + l + " of " + max + " now") + (restCents > 0 ? T(". Все уровни до конца: ", ". All levels to the end: ") + Credits(restCents) : string.Empty);
        public static string RecyclerCredits => T("Кредиты за тот же мусор", "Credits for the same junk");
        public static string RecyclerFuel => T("Топливо за тот же мусор", "Fuel for the same junk");
        public static string StartLevel => T("старт", "start");
        public static string AllTogether => T("Все вместе", "All together");
        public static string FleetTitle => T("Флот", "Fleet");
        public static string OutOf(int n, int max) => T(n + " из " + max, n + " of " + max);

        /// <summary>What the item on the stage is for, one phrase under its name (shop).</summary>
        public static string ShopPhrase(string id)
        {
            switch (id)
            {
                case "gravity": return T("Держишь кнопку: всё впереди летит в рюкзак", "Hold the button: everything ahead flies into the backpack");
                case "net": return T("Один выстрел ловит группу обломков", "One shot catches a group of debris");
                case "graviton": return T("Широкое поле и свой большой контейнер", "A wide field and a large container of its own");
                case "phase": return T("Большая группа на дальней дистанции", "A large group at long range");
                case "relay": return T("Группа сразу уходит в переработчик, минуя рюкзак", "The group goes straight into the recycler, past the backpack");
                case "furnace_yield": return T("Каждый уровень даёт больше и кредитов, и топлива", "Every level gives more credits and more fuel");
                case "container_count": return T("Берёт всё, что не влезло в рюкзак. Можно взять на буксир", "Takes what does not fit into the backpack. Can be towed");
                case "collector_count": return T("Возят мусор в переработчик, пока вы заряжаете их сбором", "They take junk to the recycler while your collecting charges them");
                default: return T("Рюкзак, кислород и ранец всегда на тебе", "The backpack, the oxygen and the jetpack are always on you");
            }
        }

        public static string ReturnHome => T("ВЕРНУТЬСЯ ДОМОЙ", "RETURN HOME");
        public static string NotReady(int left, double tank) => T("Возвращение домой: осталось " + N(left) + " объектов, бак " + (tank * 100).ToString("0.0") + " %",
            "Return home: " + N(left) + " objects left, tank " + (tank * 100).ToString("0.0") + " %");

        public static string Category(V2ShopCategory c)
        {
            switch (c)
            {
                case V2ShopCategory.Tools: return T("Инструменты", "Tools");
                case V2ShopCategory.Gear: return T("Снаряжение", "Gear");
                case V2ShopCategory.Furnace: return T("Переработчик", "Recycler");
                case V2ShopCategory.Equipment: return T("Оборудование", "Equipment");
                default: return T("Дроны", "Drones");
            }
        }

        private static string Sz(double v) => SizeName((V2SizeClass)(int)System.Math.Round(v));

        /// <summary>Name of a stat in the shop table; null for stats the shop does not show.</summary>
        public static string StatName(V2Stat s)
        {
            switch (s)
            {
                case V2Stat.BackpackCap: return T("Вместимость рюкзака", "Backpack capacity");
                case V2Stat.OxygenSec: return T("Запас кислорода", "Oxygen supply");
                case V2Stat.JetpackSpeedK: return T("Скорость полёта", "Flight speed");
                case V2Stat.GravityUnlocked:
                case V2Stat.NetUnlocked:
                case V2Stat.GravitonUnlocked:
                case V2Stat.PhaseUnlocked:
                case V2Stat.RelayUnlocked: return T("Инструмент", "Tool");
                case V2Stat.NetRangeM:
                case V2Stat.PhaseRangeM:
                case V2Stat.RelayRangeM: return T("Дальность", "Range");
                case V2Stat.GravityMaxSize:
                case V2Stat.NetMaxSize:
                case V2Stat.GravitonMaxSize:
                case V2Stat.PhaseMaxSize:
                case V2Stat.RelayMaxSize:
                case V2Stat.CollectorMaxSize: return T("Размер объектов до", "Objects up to");
                case V2Stat.NetSpreadM:
                case V2Stat.PhaseSpreadM: return T("Зона захвата", "Capture zone");
                case V2Stat.RelayRadiusM: return T("Радиус луча", "Beam radius");
                case V2Stat.NetMaxPieces:
                case V2Stat.PhaseMaxPieces: return T("Объектов за выстрел", "Objects per shot");
                case V2Stat.RelayMaxPieces: return T("Объектов за отправку", "Objects per transfer");
                case V2Stat.NetCooldownSec:
                case V2Stat.PhaseCooldownSec:
                case V2Stat.RelayCooldownSec: return T("Перезарядка", "Recharge");
                case V2Stat.GravityRadiusM:
                case V2Stat.GravitonRadiusM:
                case V2Stat.CollectorRadiusM: return T("Радиус", "Radius");
                case V2Stat.GravityPullMps: return T("Скорость притяжения", "Pull speed");
                case V2Stat.GravitonRatePps: return T("Скорость сбора", "Collection speed");
                case V2Stat.GravityMaxPulled: return T("Объектов одновременно", "Objects at once");
                case V2Stat.GravitonCapacity:
                case V2Stat.ContainerCapacity:
                case V2Stat.CollectorCapacity: return T("Вместимость", "Capacity");
                case V2Stat.FurnaceCreditBp: return T("Кредиты (и редкий бонус)", "Credits (and rare bonus)");
                case V2Stat.FurnaceFuelBp: return T("Выход топлива", "Fuel output");
                case V2Stat.ContainerCount: return T("Контейнеров", "Containers");
                case V2Stat.CollectorCount: return T("Сборщиков", "Collectors");
                case V2Stat.CollectorSpeedMps: return T("Скорость", "Speed");
                default: return null;
            }
        }

        /// <summary>Value of a stat with its unit: pieces, metres, seconds — never litres.</summary>
        public static string StatValue(V2Stat s, double v)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            string m = T(" м", " m"), sec = T(" с", " s");
            switch (s)
            {
                case V2Stat.GravityUnlocked:
                case V2Stat.NetUnlocked:
                case V2Stat.GravitonUnlocked:
                case V2Stat.PhaseUnlocked:
                case V2Stat.RelayUnlocked: return v > 0 ? T("есть", "owned") : T("нет", "not owned");
                case V2Stat.GravityMaxSize:
                case V2Stat.NetMaxSize:
                case V2Stat.GravitonMaxSize:
                case V2Stat.PhaseMaxSize:
                case V2Stat.RelayMaxSize:
                case V2Stat.CollectorMaxSize: return Sz(v);
                case V2Stat.OxygenSec: return v.ToString("0", c) + sec;
                case V2Stat.NetCooldownSec:
                case V2Stat.PhaseCooldownSec:
                case V2Stat.RelayCooldownSec: return v.ToString("0.#", c) + sec;
                case V2Stat.JetpackSpeedK: return "×" + v.ToString("0.00", c);
                case V2Stat.FurnaceCreditBp:
                case V2Stat.FurnaceFuelBp: return "×" + (v / 10000.0).ToString("0.00", c);
                case V2Stat.NetRangeM:
                case V2Stat.PhaseRangeM:
                case V2Stat.RelayRangeM:
                case V2Stat.NetSpreadM:
                case V2Stat.PhaseSpreadM:
                case V2Stat.RelayRadiusM:
                case V2Stat.GravityRadiusM:
                case V2Stat.GravitonRadiusM:
                case V2Stat.CollectorRadiusM: return v.ToString("0.#", c) + m;
                case V2Stat.GravitonRatePps: return v.ToString("0.0", c) + T(" шт./с", " pcs/s");
                case V2Stat.GravityPullMps:
                case V2Stat.CollectorSpeedMps: return v.ToString("0.#", c) + T(" м/с", " m/s");
                case V2Stat.ContainerCount:
                case V2Stat.CollectorCount: return N((long)v);
                default: return N((long)v) + " " + Pcs;
            }
        }

        /// <summary>One-line form "name value" (logs, reports).</summary>
        public static string StatLine(V2Stat s, double v)
        {
            string name = StatName(s);
            return name == null ? null : name + ": " + StatValue(s, v);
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
            sb.AppendLine("SPACE CLEANER V2.4 — run result");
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
