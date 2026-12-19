using System.Globalization;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// All player-facing strings in one place, in Russian and English (M8). The language comes from
    /// <see cref="GameSettings.Language"/> and can change at any moment (settings menu).
    /// Names from the config (debris, sectors, upgrades) are translated by <see cref="LocalizedNames"/>.
    /// </summary>
    public static partial class UiText
    {
        private static readonly CultureInfo RuCulture = CreateCulture("ru-RU");
        private static readonly CultureInfo EnCulture = CreateCulture("en-US");

        /// <summary>True while the game speaks English.</summary>
        public static bool En => GameSettings.Language == GameLanguage.English;

        /// <summary>Number format of the current language.</summary>
        private static CultureInfo C => En ? EnCulture : RuCulture;

        // M16: "[E]"-style key marks follow the player's rebound keys (no cost while every key is the default)
        private static string T(string ru, string en) => InputBindings.RewriteHints(En ? en : ru);

        // ---------------------------------------------------------------- menus

        // Art V1 wave F: the name is provisional and comes from one replaceable data file (GameBrand)
        public static string Title => GameBrand.Name + T(" — прототип", " — prototype");
        public static string Paused => T("ПАУЗА", "PAUSED");
        public static string Resume => T("Продолжить", "Resume");
        public static string SaveGame => T("Сохранить", "Save");
        public static string NewGame => T("Начать заново (удалить сохранение)", "Start over (delete the save)");
        public static string ConfirmNewGame => T("Точно удалить сохранение? Нажмите ещё раз.", "Really delete the save? Click again.");
        public static string Quit => T("Выйти из игры", "Quit the game");
        public static string Saved => T("Игра сохранена", "Game saved");
        public static string SaveFailed => T("Не удалось сохранить игру", "Could not save the game");
        public static string LoadedBackup => T("Основное сохранение повреждено — загружена резервная копия", "The main save is damaged. The backup was loaded.");
        /// <summary>M11: the unusable save was renamed, so the new game cannot overwrite it.</summary>
        public static string LoadFailedKept(string fileName) => T("Сохранение несовместимо с этой версией игры — начата новая игра. Старый файл сохранён как ",
                                                                  "The save is not compatible with this version of the game, so a new game was started. The old file was kept as ") + fileName;

        public static string LoadFailedSavingOff => T("Сохранение не читается, и его не удалось отложить — до перезапуска игра сохраняться не будет",
                                                      "The save cannot be read or moved aside. Saving is off until you restart the game");

        // M8: title screen and settings
        public static string TitleContinue => T("Продолжить", "Continue");
        public static string TitleNewGame => T("Новая игра", "New game");
        public static string TitleSettings => T("Настройки", "Settings");
        public static string TitleTagline => T("Уберите орбиту. Заработайте дорогу домой.", "Clean up the orbit. Earn your way home.");
        public static string SettingsTitle => T("НАСТРОЙКИ", "SETTINGS");
        public static string SettingsBack => T("Назад", "Back");
        public static string SettingsReset => T("Сбросить настройки", "Reset settings");
        public static string SettingsMaster => T("Общая громкость", "Master volume");
        public static string SettingsMusic => T("Музыка", "Music");
        public static string SettingsEffects => T("Звуки", "Sound effects");
        public static string SettingsMouse => T("Чувствительность мыши", "Mouse sensitivity");
        public static string SettingsInvertY => T("Инвертировать мышь по вертикали", "Invert mouse Y");
        public static string SettingsFov => T("Угол обзора", "Field of view");
        public static string SettingsGraphics => T("Качество графики", "Graphics quality");

        public static string GraphicsName(GraphicsQuality q)
        {
            switch (q)
            {
                case GraphicsQuality.Low: return T("Низкое", "Low");
                case GraphicsQuality.Medium: return T("Среднее", "Medium");
                case GraphicsQuality.Ultra: return T("Ультра", "Ultra");
                default: return T("Высокое", "High");
            }
        }
        public static string SettingsLanguage => T("Язык / Language", "Language / Язык");
        public static string LanguageName(GameLanguage language) => language == GameLanguage.English ? "English" : "Русский";
        public static string SettingsValuePercent(float v) => Pct(Mathf.RoundToInt(v * 100f).ToString(C));
        public static string SettingsValueScale(float v) => "×" + v.ToString("0.00", C);
        public static string SettingsValueDegrees(float v) => Mathf.RoundToInt(v).ToString(C) + "°";

        // ---------------------------------------------------------------- oxygen, shop, cargo

        public static string OxygenWarning => T("Кислород на исходе — вернитесь в капсулу", "Oxygen is running low: return to the capsule");
        public static string OxygenCritical => T("КРИТИЧЕСКИЙ УРОВЕНЬ КИСЛОРОДА!", "OXYGEN CRITICAL!");
        public static string Respawned => T("Кислород закончился. Вы очнулись в капсуле. Мусор из грузового отсека вернулся в космос.",
            "You ran out of oxygen and woke up in the capsule. The debris in your hold drifted back into space.");
        public static string ShopPrompt => T("[E] Открыть магазин улучшений", "[E] Open the upgrade shop");
        public static string ShopTitle => T("МАГАЗИН УЛУЧШЕНИЙ", "UPGRADE SHOP");
        public static string ShopTabSuit => T("Скафандр", "Suit");
        public static string ShopTabTools => T("Инструменты", "Tools");
        public static string ShopTabDrones => T("Дроны", "Drones");
        public static string ShopTabProtection => T("Защита", "Protection");
        public static string ShopClose => T("Закрыть (Esc)", "Close (Esc)");
        public static string ShopMaxLevel => T("Максимальный уровень", "Max level");
        public static string ShopNotEnough => T("не хватает кредитов", "not enough credits");
        public static string ShopNow(string effect) => T("сейчас: ", "now: ") + effect;
        public static string ShipZoneLabel => T("Корабль", "Ship");
        public static string CapsuleZoneLabel => T("Капсула", "Capsule");

        /// <summary>Full pass C: the pressurised cabin of a derelict once its pressure is restored.</summary>
        public static string SiteZoneLabel => T("Отсек «Пустельги-4»", "Kestrel-4 cabin");
        public static string InventoryTitle => T("Грузовой отсек", "Cargo hold");
        public static string InventoryEmpty => T("Пусто", "Empty");
        public static string UpgradesTitle => T("Улучшения", "Upgrades");
        public static string NoUpgrades => T("Нет", "None");
        public static string IncineratorEmptyPrompt => T("Камера сжигания: грузовой отсек пуст", "Incinerator: the cargo hold is empty");
        public static string ToolsTitle => T("Инструменты", "Tools");
        public static string ToolLocked => T("не куплен", "not bought");
        public static string CutterCutPrompt => T("[ЛКМ] Срезать крепление (удерживайте)", "[LMB] Cut the mount (hold)");
        public static string CutterTakePrompt => T("[3] Взять резак, чтобы срезать крепление", "[3] Take the cutter to cut the mount");
        public static string CutterBuyPrompt => T("Крепление обломка: нужен резак (магазин корабля)", "Wreck mount: needs a cutter (ship shop)");
        public static string InventoryFull => T("Грузовой отсек заполнен — сожгите мусор в камере сжигания", "The cargo hold is full: burn the debris in the incinerator");

        public static string Controls => T(
            "Мышь — обзор   W/S — вперёд/назад по взгляду   A/D — вбок   Space/Ctrl — вверх/вниз   Shift — ускорение\n" +
            "На корабле: WASD — ходьба, Space — прыжок, Shift — бег   Пульт в капсуле — автопилот\n" +
            "E — подобрать/использовать   1 — руки, 2–4 — инструменты снаряжения, колесо мыши — смена   ЛКМ — применить   ПКМ — отцепить трос / отпустить сеть\n" +
            "B — поставить магнитный буй   F — сканер (удерживать — фонарь)   Tab — груз   J — журнал   Esc — пауза",
            "Mouse — look   W/S — forward/back along the view   A/D — strafe   Space/Ctrl — up/down   Shift — boost\n" +
            "On the ship: WASD — walk, Space — jump, Shift — run   Capsule console — autopilot\n" +
            "E — pick up / use   1 — hands, 2–4 — loadout tools, mouse wheel — switch   LMB — use   RMB — release the cable / the net\n" +
            "B — deploy a magnetic beacon   F — scanner (hold — flashlight)   Tab — cargo   J — journal   Esc — pause");

        public static string ToolName(ToolKind tool)
        {
            switch (tool)
            {
                case ToolKind.Hands: return T("Руки", "Hands");
                case ToolKind.Magnet: return T("Магнит", "Magnet");
                case ToolKind.Cutter: return T("Резак", "Cutter");
                case ToolKind.Winch: return T("Лебёдка", "Winch");
                case ToolKind.GravityCollector: return T("Грав. сборщик", "Gravity collector");
                case ToolKind.CaptureNet: return T("Сеть", "Net");
                case ToolKind.Shredder: return T("Измельчитель", "Shredder");
                default: return tool.ToString();
            }
        }

        public static string ToolInHand(ToolKind tool)
        {
            switch (tool)
            {
                case ToolKind.Magnet: return T("Магнит: удерживайте ЛКМ — мелкий мусор перед вами полетит в грузовой отсек", "Magnet: hold LMB to pull small debris in front of you into the hold");
                case ToolKind.Cutter: return T("Резак: наведите на светящееся крепление обломка и удерживайте ЛКМ", "Cutter: aim at a glowing wreck mount and hold LMB");
                case ToolKind.Winch: return WinchReady;
                case ToolKind.GravityCollector: return T("Гравитационный сборщик: удерживайте ЛКМ и ведите поле по скоплению", "Gravity collector: hold LMB and sweep the field over a cluster");
                case ToolKind.CaptureNet: return T("Сеть: наведите кольцо на скопление и нажмите ЛКМ", "Net: aim the ring at a cluster and press LMB");
                case ToolKind.Shredder: return ShredderAim;
                default: return T("Руки: E или ЛКМ — подобрать", "Hands: E or LMB to pick up");
            }
        }

        public static string ToolNotOwned(ToolKind tool) => En
            ? "The " + ToolName(tool).ToLowerInvariant() + " is not bought yet: ship shop, “Tools” tab"
            : ToolName(tool) + " ещё не куплен — магазин корабля, вкладка «Инструменты»";

        public static string EmptyToolSlot(int slot) => T("Слот ", "Slot ") + slot.ToString(C) + T(" пуст", " is empty");
        /// <summary>A11: short contextual control hints (the full list is in the pause menu).</summary>
        public static string ContextHint(HintKind kind)
        {
            switch (kind)
            {
                case HintKind.Menu: return T("Esc — меню и управление", "Esc — menu and controls");
                case HintKind.Eva: return T("W/A/S/D — полёт   Space/Ctrl — вверх/вниз   Shift — ускорение", "W/A/S/D — fly   Space/Ctrl — up/down   Shift — boost");
                case HintKind.Walk: return T("Space — прыжок   Shift — бег", "Space — jump   Shift — run");
                case HintKind.Tools: return T("1 — руки · 2 — магнит · 3 — резак   ЛКМ — применить", "1 — hands · 2 — magnet · 3 — cutter   LMB — use");
                case HintKind.Scanner: return HintScanner;
                case HintKind.ShipHub: return HintShipHub;
                case HintKind.CargoFull: return T("Отсек полон — сожгите мусор в камере сжигания капсулы   Tab — груз", "Hold full — burn the debris in the capsule incinerator   Tab — cargo");
                default: return string.Empty;
            }
        }

        // ---------------------------------------------------------------- A12: crosshair explanations

        public static string KeyLmb => T("ЛКМ", "LMB");
        public static string AimPickUp => T("Подобрать", "Pick up");
        public static string AimNoRoom => T("Недостаточно места в грузовом отсеке", "Not enough room in the cargo hold");
        public static string AimTooHeavy => T("Объект слишком тяжёлый — нужен грузовой отсек побольше", "Too heavy: you need a bigger cargo hold");
        public static string AimFlyCloser => T("Подлетите ближе", "Fly closer");
        public static string AimNeedCutter => T("Требуется плазменный резак (магазин корабля)", "Plasma cutter required (ship shop)");
        public static string AimTakeCutter => T("Возьмите резак (клавиша 3)", "Take the cutter (key 3)");
        public static string AimHoldToCut => T("Срезать крепление (удерживайте)", "Cut the mount (hold)");
        public static string AimMountTitle => T("Крепление обломка", "Wreck mount");
        public static string AimWreckHint => T("Крупный обломок: срежьте резаком светящиеся крепления", "Large wreck: cut its glowing mounts with the cutter");
        public static string AimCutPartHint => T("Деталь на креплении: подлетите и срежьте её резаком", "Mounted part: get closer and cut it free with the cutter");
        public static string AimSectorClosed => T("Сектор ещё закрыт", "This sector is still closed");
        public static string WreckGeneric => T("Крупный обломок", "Large wreck");

        /// <summary>Shown instead of an internal id when a save mentions something the current config no longer has.</summary>
        public static string UnknownEntry => T("(нет в текущей версии)", "(not in this version)");

        // ---------------------------------------------------------------- A12: helmet HUD

        public static string HudCargo => T("ГРУЗ", "CARGO");
        public static string HudFuel => T("ТОПЛИВО", "FUEL");
        public static string HudOxygen => T("КИСЛОРОД", "OXYGEN");
        public static string HudSeconds(double seconds) => ((int)System.Math.Ceiling(System.Math.Max(0.0, seconds))).ToString(C) + T(" с", " s");
        public static string HudSectorProgress => T("ПРОГРЕСС ОЧИСТКИ СЕКТОРА", "SECTOR CLEANUP");
        public static string HudOrbitProgress(double fraction) => T("Вся орбита  ", "Whole orbit  ") + PercentAdaptive(fraction);
        public static string HudCredits => T("КРЕДИТЫ", "CREDITS");
        public static string HudComponents => T("КОМПОНЕНТЫ", "COMPONENTS");
        public static string HudOxygenSeconds(double seconds) => "O₂ " + ((int)System.Math.Ceiling(System.Math.Max(0.0, seconds))).ToString(C) + T(" с", " s");
        public static string HudReturnToCapsule => T("ВЕРНИТЕСЬ В КАПСУЛУ", "RETURN TO THE CAPSULE");
        public static string HudOxygenLow => T("Кислород на исходе", "Oxygen low");
        public static string HudCargoFull => T("Отсек полон — сожгите мусор", "Hold full — burn the debris");
        public static string HudFuelReady => T("Топлива хватает для возвращения на Землю", "Enough fuel to return to Earth");
        public static string HudJetpackLoad(double speedFactor) => T("Ранец  −", "Jetpack  −") + Pct(((int)System.Math.Round((1.0 - speedFactor) * 100.0)).ToString(C));
        public static string HudCargoValue(long used, long capacity) => Number(used) + " / " + Number(capacity);
        public static string HudFuelValue(long fuel, long target) => Number(fuel) + " / " + Number(target);
        public static string HudJournal(int unread, bool pending) => pending ? T("J — ждёт ответа", "J — answer needed") : T("J — новых: ", "J — new: ") + unread.ToString(C);

        /// <summary>M15.1 persistent mail indicator (top left): "New messages: 2 · [J]" (no emoji: the UI font has none).</summary>
        public static string HudMailBadge(int unread, bool pending) => pending
            ? T("Письмо ждёт ответа · [J]", "A message awaits your answer · [J]")
            : (En ? "New messages: " : "Новых писем: ") + unread.ToString(C) + " · [J]";

        /// <summary>M15.1 persistent shop indicator: how many upgrades could be bought now (only at the ship).</summary>
        public static string HudShopBadge(int count, bool atShip) => (En ? "Upgrades available: " : "Доступно улучшений: ") + count.ToString(C)
            + (atShip ? T(" · магазин", " · shop") : T(" · в магазине корабля", " · at the ship's shop"));

        /// <summary>
        /// A12: percentages that never show a stuck "0 %" once something was cleaned: whole numbers from 10 %,
        /// one decimal from 1 %, two from 0.1 %, then two significant digits (e.g. 0.0032 %).
        /// </summary>
        public static string PercentAdaptive(double fraction)
        {
            if (!(fraction > 0.0))
            {
                return Pct(0.ToString(C));
            }

            double p = System.Math.Min(100.0, fraction * 100.0);
            if (p < 100.0 && p >= 99.5)
            {
                return Pct(System.Math.Min(99.9, System.Math.Floor(p * 10.0) / 10.0).ToString("0.0", C)); // not finished yet
            }

            string format;
            if (p >= 10.0)
            {
                format = "0";
            }
            else if (p >= 1.0)
            {
                format = "0.0";
            }
            else if (p >= 0.1)
            {
                format = "0.00";
            }
            else
            {
                int decimals = System.Math.Min(8, 1 - (int)System.Math.Floor(System.Math.Log10(p)));
                format = "0." + new string('0', decimals);
            }

            return Pct(p.ToString(format, C));
        }

        /// <summary>
        /// Typography rule for percentages: Russian puts a space before the sign ("45 %", "1,4 %"),
        /// English does not ("45%", "1.4%"). Every percentage on screen goes through here.
        /// </summary>
        private static string Pct(string number) => En ? number + "%" : number + " %";

        /// <summary>
        /// Russian plural form agreeing with <paramref name="n"/>: <paramref name="one"/> for 1, 21, 101…,
        /// <paramref name="few"/> for 2–4, 22–24…, <paramref name="many"/> for 0, 5–20, 25… (1 сигнал / 2 сигнала / 5 сигналов).
        /// </summary>
        public static string Plural(long n, string one, string few, string many)
        {
            long a = System.Math.Abs(n) % 100;
            long b = a % 10;
            if (a >= 11 && a <= 19)
            {
                return many;
            }

            if (b == 1)
            {
                return one;
            }

            return b >= 2 && b <= 4 ? few : many;
        }


        // ---------------------------------------------------------------- A12: capsule side hatch

        public static string HatchOpenPrompt => T("[E] Открыть люк", "[E] Open the hatch");
        public static string HatchClosePrompt => T("[E] Закрыть люк", "[E] Close the hatch");
        public static string HatchMovingPrompt => T("Люк движется…", "Hatch moving…");
        public static string HatchBlockedPrompt => T("Проём занят — люк не закроется", "The doorway is blocked: the hatch cannot close");

        // ---------------------------------------------------------------- A12: dialogs, pause, settings

        public static string NewGameDialogTitle => T("Начать новую игру?", "Start a new game?");
        public static string NewGameDialogBody => T("У вас уже есть сохранённая игра. При начале новой игры текущий прогресс будет перезаписан.",
            "You already have a saved game. Starting a new game will overwrite your current progress.");
        public static string DialogCancel => T("Отмена", "Cancel");
        public static string DialogConfirmNewGame => T("Начать новую игру", "Start new game");
        public static string DialogEscHint => T("Esc — отмена", "Esc — cancel");
        public static string PauseControls => T("Управление", "Controls");
        public static string ControlsTitle => T("УПРАВЛЕНИЕ", "CONTROLS");
        public static string SettingsTabGeneral => T("Основные", "General");
        public static string SettingsTabInterface => T("Интерфейс", "Interface");
        public static string SettingsTabControls => T("Управление", "Controls");
        public static string SettingsHudScale => T("Масштаб интерфейса", "HUD scale");
        public static string SettingsHudOpacity => T("Непрозрачность интерфейса", "HUD opacity");
        public static string SettingsHudGlow => T("Свечение интерфейса", "HUD glow");
        public static string SettingsHudAnimations => T("Анимации интерфейса", "HUD animations");
        public static string SettingsHudHints => T("Контекстные подсказки (предупреждения показываются всегда)", "Context hints (warnings are always shown)");
        public static string SettingsHudHidden => T("Скрыть интерфейс для скриншотов (F2)", "Hide the HUD for screenshots (F2)");
        public static string SettingsHighlight => T("Подсветка мусора", "Debris highlight");
        public static string SettingsHighlightIntensity => T("Яркость подсветки", "Highlight intensity");
        public static string SettingsHighlightRange => T("Дальность подсветки", "Highlight range");
        public static string SettingsValueMetres(float m) => Mathf.RoundToInt(m).ToString(C) + T(" м", " m");

        /// <summary>A12: the full controls list (pause menu → Controls, settings → Controls), key / action pairs.</summary>
        public static string[][] ControlsTable => En
            ? new[]
            {
                new[] { "Mouse", "Look around" },
                new[] { "W / S", "Fly forward / back along the view" },
                new[] { "A / D", "Strafe" },
                new[] { "Space / Ctrl", "Up / down (in space)" },
                new[] { "Shift", "Boost (run on the ship)" },
                new[] { "Space", "Jump (on the ship)" },
                new[] { "E", "Pick up, use, open / close the hatch" },
                new[] { "LMB", "Use the tool (hold); pick up with bare hands" },
                new[] { "1 / 2 / 3", "Hands / magnet / cutter" },
                new[] { "F", "Scanner pulse (tap)" },
                new[] { "F (hold)", "Flashlight on / off" },
                new[] { "T", "Track the find under the crosshair (Scanner Mk VI)" },
                new[] { "Tab", "Cargo hold" },
                new[] { "Q", "PDA (wrist computer; time runs 5× slower)" },
                new[] { "J", "Mail (PDA)" },
                new[] { "F2", "Hide / show the HUD" },
                new[] { "Esc", "Pause menu" },
            }
            : new[]
            {
                new[] { "Мышь", "Обзор" },
                new[] { "W / S", "Полёт вперёд / назад по взгляду" },
                new[] { "A / D", "Смещение вбок" },
                new[] { "Space / Ctrl", "Вверх / вниз (в космосе)" },
                new[] { "Shift", "Ускорение (бег на корабле)" },
                new[] { "Space", "Прыжок (на корабле)" },
                new[] { "E", "Подобрать, использовать, открыть / закрыть люк" },
                new[] { "ЛКМ", "Применить инструмент (держать); подобрать руками" },
                new[] { "1 / 2 / 3", "Руки / магнит / резак" },
                new[] { "F", "Импульс сканера (короткое нажатие)" },
                new[] { "F (удерживать)", "Фонарь вкл. / выкл." },
                new[] { "T", "Отслеживать находку под прицелом (сканер Mk VI)" },
                new[] { "Tab", "Грузовой отсек" },
                new[] { "Q", "КПК (наручный компьютер; время идёт в 5 раз медленнее)" },
                new[] { "J", "Почта (КПК)" },
                new[] { "F2", "Скрыть / показать интерфейс" },
                new[] { "Esc", "Меню паузы" },
            };

        /// <summary>A12: the short first-time tutorial (one line at a time).</summary>
        public static string TutorialLine(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.Look: return T("Осмотритесь — двигайте мышью", "Look around: move the mouse");
                case TutorialStep.ExitCapsule: return T("Выйдите через боковой люк: подойдите и нажмите [E]", "Leave through the side hatch: walk up and press [E]");
                case TutorialStep.Fly: return T("Летите: W/A/S/D, Space/Ctrl — вверх/вниз, Shift — ускорение", "Fly: W/A/S/D, Space/Ctrl up/down, Shift boost");
                case TutorialStep.Collect: return T("Наведите прицел на подсвеченный мусор и нажмите [E]", "Aim at highlighted debris and press [E]");
                case TutorialStep.Recycle: return T("Вернитесь в капсулу и сожгите груз в камере сжигания [E]", "Go back to the capsule and burn the cargo in the incinerator [E]");
                default: return string.Empty;
            }
        }

        public static string HotbarSlot(int slot, ToolKind tool) => slot.ToString(C) + "  " + ToolName(tool);
        public static string PartCutOff(string partName) => T("Отрезано: ", "Cut off: ") + partName;
        // The wreck name can be any gender ("Ступень ракеты"), so the participle agrees with «обломок».
        public static string WreckDismantled(string wreckName) => T("Обломок разобран полностью: ", "Wreck fully dismantled: ") + wreckName;
        public static string CutProgress(double fraction, double secondsLeft)
            => T("Резка ", "Cutting ") + Pct(((int)(fraction * 100)).ToString(C)) + "   " + T("ещё ", "") + secondsLeft.ToString("0.0", C) + T(" с", " s left");
        public static string MagnetStatus(int pulled) => pulled > 0
            ? (En ? "Magnet: pulling " + pulled.ToString(C) + (pulled == 1 ? " piece" : " pieces")
                  : "Магнит: тянет " + pulled.ToString(C) + " " + Plural(pulled, "обломок", "обломка", "обломков"))
            : T("Магнит: нет мусора в конусе", "Magnet: no debris in the cone");
        public static string Wrecks(int dismantled, int total) => T("Крупные обломки  ", "Large wrecks  ") + dismantled.ToString(C) + " / " + total.ToString(C) + T(" разобрано", " dismantled");

        /// <summary>M9: the prompt shows the weight, so ×10 / ×100 pieces of far sectors are noticeable.</summary>
        public static string CollectPrompt(string debrisName, long units) => T("[E] Подобрать: ", "[E] Pick up: ") + debrisName + "  (" + Units(units) + ")";
        /// <summary>The piece does not fit: the weight is shown too, and a piece heavier than the whole hold says so.</summary>
        public static string InventoryFullPrompt(string debrisName, long units, bool heavierThanTheHold)
            => debrisName + "  (" + Units(units) + ")" + (heavierThanTheHold
                ? T(" — тяжелее всего отсека, нужен отсек побольше", ": heavier than the whole hold, upgrade the hold")
                : T(" — отсек полон", ": the hold is full"));

        public static string PieceHeavierThanTheHold => T("Этот кусок тяжелее всего грузового отсека — купите отсек побольше на корабле", "This piece is heavier than your whole cargo hold: buy a bigger hold on the ship");
        public static string IncineratorPrompt(long units) => T("[E] Сжечь груз (", "[E] Burn the cargo (") + Units(units) + ")";

        /// <summary>Zone labels are stored in the scene in Russian; they are translated here.</summary>
        public static string InZone(string zoneLabel)
        {
            // M11: the label is stored in the scene in the language the Editor had when the scene was generated
            // (Russian or English), so both spellings are translated.
            string label = zoneLabel == "Корабль" || zoneLabel == "Ship" ? ShipZoneLabel
                : zoneLabel == "Капсула" || zoneLabel == "Capsule" ? CapsuleZoneLabel : zoneLabel;
            return label + T(": кислород пополняется", ": oxygen refills");
        }

        public static string ShipName => T("Корабль-база", "Mother ship");

        /// <summary>Fallback prompt of the capsule autopilot console (no session yet).</summary>
        public static string NavigationPrompt => T("[E] Пульт автопилота", "[E] Autopilot console");

        /// <summary>Autopilot console in a sector: the capsule can only fly back to the mother ship.</summary>
        public static string AutopilotPromptToShip => T("[E] Вернуться на корабль-базу", "[E] Return to the mother ship");

        /// <summary>Autopilot console at the ship with an open destination chosen on the strategic table.</summary>
        public static string AutopilotPromptToSector(string sector) => T("[E] Отправиться: ", "[E] Fly to: ") + sector;

        /// <summary>Autopilot console at the ship without a usable destination (E still opens the console).</summary>
        public static string AutopilotPromptNoDestination => T("Сначала выберите сектор на стратегическом столе", "Choose a sector on the strategic table first");

        public static string AutopilotStarted(string place, float seconds) => En
            ? "Autopilot: heading for “" + place + "”, " + Mathf.CeilToInt(seconds).ToString(C) + " s on the way"
            : "Автопилот: курс на «" + place + "», в пути " + Mathf.CeilToInt(seconds).ToString(C) + " с";

        public static string ArrivedAtShip => T("Капсула пристыкована к кораблю-базе. В зале — стратегический стол, лаборатория и магазин.", "The capsule has docked with the mother ship. In the hall: the strategic table, the lab and the shop.");

        public static string ArrivedAtSector(string sector) => En
            ? "The capsule is in “" + sector + "”. Exit through the side hatch. F — scanner pulse."
            : "Капсула в секторе «" + sector + "». Выход — через боковой люк. F — импульс сканера.";

        public static string AutopilotStatus(string place, float secondsLeft)
            => T("АВТОПИЛОТ → ", "AUTOPILOT → ") + place + T("   осталось ", "   ") + Mathf.CeilToInt(secondsLeft).ToString(C) + T(" с", " s left");

        // ---- M4: sectors and the flight map

        public static string NavigationClose => T("Закрыть (Esc)", "Close (Esc)");
        public static string NavigationHere => T("Капсула здесь", "Capsule is here");
        public static string NavigationShipNote => T("магазин, кислород", "shop, oxygen");
        public static string SectorProgressReset => T("Сектор изменён в конфигурации игры: его очистка начата заново (остальной прогресс сохранён).",
            "A sector was changed in the game config: its cleanup starts over (the rest of your progress is kept).");

        public static string NavigationFly(float seconds) => T("Лететь (~", "Fly (~") + Mathf.CeilToInt(seconds).ToString(C) + T(" с)", " s)");

        public static string NavigationSector(string name, double cleaned, long units)
            => name + T("   очищено ", "   cleaned ") + Percent(cleaned) + T("   (мусора: ", "   (debris: ") + Units(units) + ")";

        public static string NavigationLocked(string previous, double need, double now) => En
            ? "Closed: clean “" + previous + "” to " + Percent(need) + " (now " + Percent(now) + ")"
            : "Закрыт: очистите «" + previous + "» на " + Percent(need) + " (сейчас " + Percent(now) + ")";

        public static string NavigationDistance(float metres)
            => metres >= 1000f ? (metres / 1000f).ToString("0.0", C) + T(" км", " km") : Mathf.RoundToInt(metres).ToString(C) + T(" м", " m");

        public static string NavigationTotal(double fraction) => T("Вся орбита очищена на ", "Whole orbit cleaned: ") + Percent(fraction);

        public static string SectorUnlocked(string sector) => En
            ? "New sector open: “" + sector + "”. Choose it on the strategic table in the ship's hall."
            : "Открыт новый сектор: «" + sector + "». Выберите его на стратегическом столе в зале корабля.";

        public static string SectorLocked(string sector, string previous, double need, double now) => En
            ? "Sector “" + sector + "” is closed: clean “" + previous + "” to " + Percent(need) + " (now " + Percent(now) + ")"
            : "Сектор «" + sector + "» закрыт: очистите «" + previous + "» на " + Percent(need) + " (сейчас " + Percent(now) + ")";

        public static string SectorCleaned(string sector, double fraction) => sector + T(": очищено ", ": cleaned ") + Percent(fraction);

        public static string Percent(double fraction) => Pct((fraction * 100.0).ToString(fraction > 0 && fraction < 0.1 ? "0.0" : "0", C));

        public static string BranchName(UpgradeEffectKind branch)
        {
            switch (branch)
            {
                case UpgradeEffectKind.InventoryCapacity: return T("Грузовой отсек", "Cargo hold");
                case UpgradeEffectKind.OxygenCapacity: return T("Кислород", "Oxygen");
                case UpgradeEffectKind.JetpackSpeedPercent: return T("Реактивный ранец", "Jetpack");
                case UpgradeEffectKind.MagnetTier: return T("Магнит", "Magnet");
                case UpgradeEffectKind.CutterTier: return T("Плазменный резак", "Plasma cutter");
                case UpgradeEffectKind.DroneCount: return T("Дроны-сборщики", "Collector drones");
                case UpgradeEffectKind.DroneTier: return T("Модель дронов", "Drone model");
                case UpgradeEffectKind.RadiationShieldTier: return T("Защита от радиации", "Radiation shield");
                case UpgradeEffectKind.ArmorTier: return T("Броня скафандра", "Suit armour");
                case UpgradeEffectKind.FlashlightTier: return T("Фонарь шлема", "Helmet flashlight");
                case UpgradeEffectKind.ScannerTier: return T("Сканер скафандра", "Suit scanner");
                case UpgradeEffectKind.LabSlots: return T("Слоты лаборатории", "Lab slots");
                case UpgradeEffectKind.WinchTier: return T("Гарпун с лебёдкой", "Grappling winch");
                case UpgradeEffectKind.GravityTier: return T("Гравитационный сборщик", "Gravity collector");
                case UpgradeEffectKind.NetTier: return T("Захватная сеть", "Capture net");
                case UpgradeEffectKind.ShredderTier: return T("Промышленный измельчитель", "Industrial shredder");
                case UpgradeEffectKind.ContainerTier: return T("Буксируемый контейнер", "Towable container");
                case UpgradeEffectKind.CompactorTier: return T("Компрессор груза", "Cargo compactor");
                case UpgradeEffectKind.BeaconCount: return T("Магнитные буи", "Magnetic beacons");
                case UpgradeEffectKind.BeaconTier: return T("Модель буёв", "Beacon model");
                case UpgradeEffectKind.HaulerDroneCount: return T("Дроны-транспортировщики", "Hauler drones");
                case UpgradeEffectKind.DismantlerDroneCount: return T("Дроны-демонтажники", "Dismantler drones");
                case UpgradeEffectKind.StationTier: return T("Перерабатывающая станция", "Recycling station");
                case UpgradeEffectKind.VesselTier: return T("Корабль-сборщик", "Salvage vessel");
                default: return branch.ToString();
            }
        }

        /// <summary>What a value of this branch means for the player, e.g. "вместимость 30 ед.".</summary>
        public static string BranchEffect(UpgradeEffectKind branch, double value)
        {
            switch (branch)
            {
                case UpgradeEffectKind.InventoryCapacity: return T("вместимость ", "capacity ") + Units((long)value);
                case UpgradeEffectKind.OxygenCapacity: return T("запас ", "supply ") + ((long)value).ToString(C) + T(" с", " s");
                case UpgradeEffectKind.JetpackSpeedPercent: return T("скорость ×", "speed ×") + value.ToString("0.00", C);
                case UpgradeEffectKind.DroneCount: return T("дронов: ", "drones: ") + ((long)value).ToString(C);
                case UpgradeEffectKind.LabSlots: return T("слотов: ", "slots: ") + ((long)value).ToString(C);
                case UpgradeEffectKind.ScannerTier: return Mk((int)value);
                case UpgradeEffectKind.BeaconCount: return T("буёв: ", "beacons: ") + ((long)value).ToString(C);
                case UpgradeEffectKind.HaulerDroneCount: return T("транспортировщиков: ", "haulers: ") + ((long)value).ToString(C);
                case UpgradeEffectKind.DismantlerDroneCount: return T("демонтажников: ", "dismantlers: ") + ((long)value).ToString(C);
                default: return value.ToString(C);
            }
        }

        /// <summary>What a tool tier gives, e.g. "дальность 13 м, тяга 8 м/с".</summary>
        public static string ToolTierEffect(UpgradeEffectKind branch, int tier, GameBalance balance)
        {
            string m = T(" м", " m");
            string ms = T(" м/с", " m/s");
            if (tier <= 0)
            {
                return branch == UpgradeEffectKind.FlashlightTier && balance.Protection != null
                    ? T("обычный, луч ", "basic, beam ") + balance.Protection.BaseFlashlightRange.ToString("0", C) + m
                    : T("нет", "none");
            }

            var tools = balance.Tools;
            switch (branch)
            {
                case UpgradeEffectKind.MagnetTier:
                    return T("дальность ", "range ") + Pick(tools.MagnetRangeByTier, tier).ToString("0", C) + m + T(", тяга ", ", pull ") + Pick(tools.MagnetPullSpeedByTier, tier).ToString("0", C) + ms;
                case UpgradeEffectKind.CutterTier:
                    return T("скорость резки ×", "cutting speed ×") + Pick(tools.CutterSpeedByTier, tier).ToString("0.0#", C);
                case UpgradeEffectKind.RadiationShieldTier:
                    return balance.Protection == null ? tier.ToString(C) : T("блокирует ", "blocks ") + Percent(Pick(balance.Protection.RadiationShieldByTier, tier)) + T(" дозы", " of the dose");
                case UpgradeEffectKind.ArmorTier:
                    return balance.Protection == null ? tier.ToString(C) : T("гасит ", "absorbs ") + Percent(Pick(balance.Protection.ArmorByTier, tier)) + T(" ударов", " of hits");
                case UpgradeEffectKind.FlashlightTier:
                    return balance.Protection == null ? tier.ToString(C) : T("луч ", "beam ") + Pick(balance.Protection.FlashlightRangeByTier, tier).ToString("0", C) + m;
                case UpgradeEffectKind.DroneTier:
                    return balance.Drones == null ? tier.ToString(C)
                        : T("радиус ", "radius ") + Pick(balance.Drones.RangeByTier, tier).ToString("0", C) + m + T(", скорость ", ", speed ") + Pick(balance.Drones.SpeedByTier, tier).ToString("0", C) + ms;
                default:
                    return EquipmentTierEffect(branch, tier, balance.Equipment) ?? tier.ToString(C);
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

        public static string ShopLevel(int owned, int total) => T("уровень", "level") + " " + owned.ToString(C) + " / " + total.ToString(C); // never split across lines
        public static string ShopBuy(long cost) => T("Купить за ", "Buy for ") + Number(cost) + T(" кр.", " cr");
        public static string NextUpgradeHint(string name, long cost) => T("Следующее: ", "Next: ") + name + " — " + Number(cost) + T(" кр. (магазин корабля)", " cr (ship shop)");

        public static string Recycled(RecycleResult r)
            => T("Сожжено: ", "Burned: ") + Units(r.Units) + "   +" + Number(r.Credits) + T(" кр.   +", " cr   +") + Number(r.Fuel) + T(" топлива", " fuel");
        public static string Purchased(string upgradeName) => T("Куплено: ", "Bought: ") + upgradeName;

        public static string PurchaseFailed(PurchaseOutcome outcome)
        {
            switch (outcome)
            {
                case PurchaseOutcome.NotEnoughCredits: return T("Не хватает кредитов", "Not enough credits");
                case PurchaseOutcome.AlreadyOwned: return T("Уже куплено", "Already owned");
                case PurchaseOutcome.MissingPrerequisite: return T("Сначала купите предыдущее улучшение", "Buy the previous upgrade first");
                case PurchaseOutcome.ResearchRequired: return T("Сначала исследуйте технологию в лаборатории корабля", "Research the technology in the ship's lab first");
                case PurchaseOutcome.ReservedForEssential: return T("Сначала купите плазменный резак: после этой покупки на него не хватит кредитов", "Buy the plasma cutter first: after this purchase you could no longer afford it");
                default: return T("Покупка невозможна", "Cannot buy this");
            }
        }

        public static string Oxygen(double seconds) => T("Кислород  ", "Oxygen  ") + ((int)System.Math.Ceiling(seconds)).ToString(C) + T(" с", " s");
        public static string Cargo(long used, long capacity, double speedFactor)
        {
            string text = T("Груз  ", "Cargo  ") + Number(used) + " / " + Number(capacity);
            int slower = (int)System.Math.Round((1.0 - speedFactor) * 100.0);
            return slower >= 5 ? text + T("   ранец −", "   jetpack −") + Pct(slower.ToString(C)) : text;
        }
        public static string Credits(long credits) => T("Кредиты  ", "Credits  ") + Number(credits);
        public static string Fuel(long fuel, long target) => T("Топливо до Земли  ", "Fuel to Earth  ") + Number(fuel) + " / " + Number(target);
        public static string Cleaned(double fraction) => T("Сектор очищен  ", "Sector cleaned  ") + Pct((fraction * 100.0).ToString("0.0", C));

        public static string Number(long value) => value.ToString("N0", C);

        public static string Units(long units) => Number(units) + T(" ед.", " u");

        private static CultureInfo CreateCulture(string name)
        {
            try
            {
                return CultureInfo.GetCultureInfo(name);
            }
            catch (CultureNotFoundException)
            {
                return CultureInfo.InvariantCulture;
            }
        }

        // ---------------------------------------------------------------- M5 drones

        /// <summary>Status panel line, e.g. "Дроны: 2 из 3 в работе · сожгли 1 234 ед.".</summary>
        public static string DroneStatus(int busy, int count, bool canWork, bool traveling, long deliveredUnits)
        {
            string state = traveling ? T("на борту (полёт)", "on board (flying)")
                : !canWork ? T("ждут, пока капсула встанет в секторе", "waiting for the capsule to park in a sector")
                : busy == 0 ? T("в радиусе нет мусора", "no debris in range")
                : busy.ToString(C) + T(" из ", " of ") + count.ToString(C) + T(" в работе", " working");
            return T("Дроны: ", "Drones: ") + state + (deliveredUnits > 0 ? T(" · сожгли ", " · burned ") + Units(deliveredUnits) : string.Empty);
        }

        public static string DronesBought(int count) => En
            ? "Drones: " + count.ToString(C) + ". They work while the capsule is parked in a sector."
            : "Дроны: " + count.ToString(C) + ". Они работают, пока капсула стоит в секторе.";

        // ---------------------------------------------------------------- M6 hazards

        public static string RespawnedRadiation => T("Доза радиации оказалась смертельной. Вы очнулись в капсуле. Мусор из грузового отсека вернулся в космос.",
            "The radiation dose was lethal. You woke up in the capsule. The debris in your hold drifted back into space.");
        public static string StormStarted => T("Поток обломков! Снаружи кислород уходит быстрее — укройтесь в капсуле", "Debris stream! Outside, oxygen drains faster: take cover in the capsule");
        public static string StormEnded => T("Поток обломков прошёл", "The debris stream has passed");
        public static string DarkSector => T("Здесь темно — включите фонарь (удерживайте F)", "It's dark here: hold F to turn on the flashlight");

        private static string Seconds(float seconds) => System.Math.Max(1, (int)System.Math.Ceiling(seconds)).ToString(C) + T(" с", " s");

        public static string StormWarning(float seconds) => T("Поток обломков через ", "Debris stream in ") + Seconds(seconds) + T("! Вернитесь в капсулу", "! Get back to the capsule");

        public static string RadiationWarning(double dose) => T("Радиация: доза ", "Radiation: dose ") + Percent(dose) + T("! Вернитесь в капсулу", "! Get back to the capsule");

        public static string Radiation(double dose) => T("Радиация: ", "Radiation: ") + Percent(dose);

        /// <summary>Status line for streams in the current sector.</summary>
        public static string StormStatus(StormState storm)
        {
            switch (storm.Phase)
            {
                case StormPhase.Active: return T("ПОТОК ОБЛОМКОВ: ещё ", "DEBRIS STREAM: ") + Seconds(storm.SecondsLeft) + T(string.Empty, " left");
                case StormPhase.Warning: return T("Поток обломков через ", "Debris stream in ") + Seconds(storm.SecondsLeft);
                default: return T("Следующий поток через ", "Next stream in ") + Seconds(storm.SecondsLeft);
            }
        }

        /// <summary>Shown when the player enters a dangerous sector.</summary>
        public static string SectorHazards(SectorDefinition def)
        {
            string text = def.DisplayName + ": ";
            bool first = true;
            if (def.RadiationPerSecond > 0)
            {
                text += T("радиация", "radiation");
                first = false;
            }

            if (def.HasStorms)
            {
                text += (first ? string.Empty : ", ") + T("потоки обломков", "debris streams");
                first = false;
            }

            if (def.Darkness >= 0.5f)
            {
                text += (first ? string.Empty : ", ") + T("темнота", "darkness");
            }

            return text + T(". Защита — в магазине корабля.", ". Protection is sold in the ship shop.");
        }

        // ---------------------------------------------------------------- M7 story

        public static string TakeBlackBox => T("[E] Забрать чёрный ящик", "[E] Take the black box");
        public static string JournalTitle => T("ЖУРНАЛ", "JOURNAL");
        public static string JournalEmpty => T("Сообщений пока нет. Работайте — эфир оживёт.", "No messages yet. Keep working: the radio will come alive.");
        public static string JournalClose => T("Закрыть (J / Esc)", "Close (J / Esc)");
        public static string JournalAnswer => T("Ответ:", "Answer:");
        public static string JournalChoiceFinal => T("Выбор окончательный и сразу сохраняется.", "The choice is final and saved at once.");
        public static string ReturnHomeButton => T("ВЕРНУТЬСЯ НА ЗЕМЛЮ (финал)", "RETURN TO EARTH (ending)");
        public static string ReturnHomeHint => T("Топлива хватает на дорогу домой. После финала можно продолжить уборку.", "There is enough fuel to get home. After the ending you can keep cleaning.");
        public static string EndingContinue => T("Продолжить уборку", "Keep cleaning");
        public static string EndingTitle => T("ФИНАЛ", "THE END");

        public static string ChannelName(StoryChannel channel)
        {
            switch (channel)
            {
                case StoryChannel.Terminal: return T("Терминал", "Terminal");
                case StoryChannel.Letter: return T("Письмо", "Letter");
                case StoryChannel.BlackBox: return T("Чёрный ящик", "Black box");
                case StoryChannel.Document: return T("Документ", "Document");
                default: return T("Радио", "Radio");
            }
        }

        public static string StoryIncoming(StoryMessage m, bool needsAnswer)
        {
            string head = m.Channel == StoryChannel.Radio ? ChannelName(StoryChannel.Radio) + " · " + m.From + ": " + T("«", "“") + FirstSentence(m.Text) + T("»", "”")
                : ChannelName(m.Channel) + " — " + (string.IsNullOrEmpty(m.Title) ? m.From : m.Title);
            return head + T("   [J — журнал", "   [J — journal") + (needsAnswer ? T(", ждут ответа", ", answer needed") : string.Empty) + "]";
        }

        /// <summary>Status line under the HUD panel: unread messages and a pending choice.</summary>
        public static string JournalStatus(int unread, bool pendingChoice)
            => T("Журнал [J]: ", "Journal [J]: ") + (unread > 0 ? T("новых ", "new ") + unread.ToString(C) : T("всё прочитано", "all read"))
               + (pendingChoice ? T(" · ждут ответа", " · answer needed") : string.Empty);

        public static string JournalEntry(StoryMessage m, bool unread)
            => (unread ? "● " : "   ") + ChannelName(m.Channel) + ": " + (string.IsNullOrEmpty(m.Title) ? m.From : m.Title);

        public static string JournalFrom(StoryMessage m) => ChannelName(m.Channel) + " · " + m.From;

        public static string JournalChosen(string option) => T("Вы ответили: ", "You answered: ") + option;

        public static string SecretsProgress(int found, int total) => T("Чёрные ящики: ", "Black boxes: ") + found.ToString(C) + T(" из ", " of ") + total.ToString(C);

        public static string BlackBoxFound(int found, int total) => En
            ? "Black box found (" + found.ToString(C) + " of " + total.ToString(C) + "). The recording is in the journal [J]"
            : "Чёрный ящик найден (" + found.ToString(C) + " из " + total.ToString(C) + "). Запись — в журнале [J]";

        public static string ReturnHomeLocked(long fuel, long target) => En
            ? "Way home: needs " + Number(target) + " fuel (now " + Number(fuel) + ")"
            : "Домой: нужно " + Number(target) + " топлива (сейчас " + Number(fuel) + ")";

        /// <summary>Statistics block of the ending screen.</summary>
        public static string EndingStats(GameSession s, int secretsFound, int secretsTotal, int endingsSeen, int endingsTotal)
        {
            var t = System.TimeSpan.FromSeconds(System.Math.Max(0, s.PlayTimeSeconds));
            string time = ((int)t.TotalHours).ToString(C) + T(" ч ", " h ") + t.Minutes.ToString(C) + T(" мин", " min");
            return T("Время в космосе: ", "Time in space: ") + time + "\n" +
                   T("Орбита очищена: ", "Orbit cleaned: ") + Percent(s.CleanedFraction) + "\n" +
                   T("Сожжено мусора: ", "Debris burned: ") + Units(s.Ledger.RecycledUnits) + "\n" +
                   T("Гибелей: ", "Deaths: ") + s.Deaths.ToString(C) + "\n" +
                   SecretsProgress(secretsFound, secretsTotal) + "\n" +
                   T("Открыто финалов: ", "Endings seen: ") + endingsSeen.ToString(C) + T(" из ", " of ") + endingsTotal.ToString(C);
        }

        // ---------------------------------------------------------------- M10 platform

        public static string AchievementUnlocked(string name) => T("Достижение: ", "Achievement: ") + name;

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
