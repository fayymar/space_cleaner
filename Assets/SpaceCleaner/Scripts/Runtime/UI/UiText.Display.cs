using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Display & graphics settings strings (RU / EN).</summary>
    public static partial class UiText
    {
        public static string SettingsTabGraphics => T("Графика", "Graphics");
        public static string DisplayModeLabel => T("Режим отображения", "Display mode");
        public static string DisplayResolution => T("Разрешение экрана", "Resolution");
        public static string DisplayRefresh => T("Частота обновления", "Refresh rate");
        public static string DisplayApply => T("Применить", "Apply");
        public static string DisplayFpsCap => T("Ограничение FPS", "FPS limit");
        public static string DisplayVSync => T("Вертикальная синхронизация (VSync)", "Vertical sync (VSync)");
        public static string DisplayResetGraphics => T("Сбросить графику", "Reset graphics");
        public static string Hz => T("Гц", "Hz");

        public static string DisplayModeName(DisplayWindowMode mode)
        {
            switch (mode)
            {
                case DisplayWindowMode.ExclusiveFullscreen: return T("Полноэкранный", "Fullscreen");
                case DisplayWindowMode.Borderless: return T("Без рамок", "Borderless");
                default: return T("Оконный", "Windowed");
            }
        }

        public static string DisplayModeHint(DisplayWindowMode mode)
        {
            switch (mode)
            {
                case DisplayWindowMode.ExclusiveFullscreen:
                    return T("Монитор переключается в выбранный режим; доступна любая частота обновления.",
                        "The monitor switches to the chosen mode; any refresh rate can be used.");
                case DisplayWindowMode.Borderless:
                    return T("Окно на весь экран без рамок: быстрое переключение между окнами, частота как у рабочего стола.",
                        "A frameless window over the whole screen: quick Alt+Tab, runs at the desktop refresh rate.");
                default:
                    return T("Окно с рамкой; размер должен помещаться на рабочем столе.",
                        "A framed window; it must fit on the desktop.");
            }
        }

        public static string HzValue(double hz) => DisplayRules.HzLabel(hz, Hz);

        public static string DisplayRefreshLocked(double desktopHz) =>
            T("Частота рабочего стола — " + HzValue(desktopHz) + ". Выбрать другую можно только в полноэкранном режиме.",
              "Desktop refresh rate: " + HzValue(desktopHz) + ". Another rate can only be chosen in fullscreen.");

        public static string DisplayNoRates => T("Монитор не сообщил частоты для этого разрешения.", "The monitor reports no refresh rates for this resolution.");

        /// <summary>"2560 × 1080, без рамок" (+ ", 144 Гц" for exclusive fullscreen).</summary>
        public static string DisplayChoiceText(DisplayChoice c)
        {
            string s = c.Width + " × " + c.Height + ", " + DisplayModeName(c.Mode).ToLowerInvariant();
            return c.Mode == DisplayWindowMode.ExclusiveFullscreen && c.Hz > 1 ? s + ", " + HzValue(c.Hz) : s;
        }

        public static string DisplayCurrent(DisplayChoice c) => T("Сейчас: ", "Now: ") + DisplayChoiceText(c);

        public static string DisplayEditorNote => T("В редакторе Unity режим экрана не меняется — проверяйте в сборке.",
            "The Unity Editor does not change the screen mode — check it in a build.");

        public static string FpsCapName(int cap) => cap > 0 ? cap.ToString(C) + " FPS" : T("Без ограничений", "Unlimited");

        /// <summary>What the VSync / FPS limit combination does, in plain words.</summary>
        public static string FrameSummary(bool vsync, int cap, double refreshHz, FrameLimit limit)
        {
            if (!vsync)
            {
                return cap > 0
                    ? T("Не больше " + cap.ToString(C) + Plural(cap, " кадра", " кадров", " кадров") + " в секунду.", "At most " + cap.ToString(C) + " frames per second.")
                    : T("Без ограничения: столько кадров, сколько успевает видеокарта.", "Unlimited: as many frames as the graphics card can draw.");
            }

            string fps = System.Math.Round(limit.ExpectedMaxFps).ToString("0", C);
            if (limit.VSyncCount <= 1)
            {
                string over = cap > 0 && cap > refreshHz + 0.5
                    ? T(" Ограничение " + cap.ToString(C) + " FPS выше частоты монитора и не действует.", " The " + cap.ToString(C) + " FPS limit is above the monitor rate and has no effect.")
                    : string.Empty;
                return T("VSync: не больше " + fps + " FPS — частота монитора, без разрывов кадра.", "VSync: at most " + fps + " FPS — the monitor rate, no tearing.") + over;
            }

            return T("VSync: каждый " + limit.VSyncCount.ToString(C) + "-й кадр монитора — не больше " + fps + " FPS (ближайшее к ограничению " + cap.ToString(C) + " FPS без разрывов).",
                "VSync: every " + Ordinal(limit.VSyncCount) + " monitor refresh — at most " + fps + " FPS (closest to the " + cap.ToString(C) + " FPS limit without tearing).");
        }

        private static string Ordinal(int n) => n == 2 ? "2nd" : n == 3 ? "3rd" : n.ToString(C) + "th";

        public static string DisplayConfirmTitle => T("Сохранить новые настройки экрана?", "Keep the new display settings?");

        public static string DisplayConfirmBody(DisplayChoice c, int seconds) =>
            T("Новый режим: " + DisplayChoiceText(c) + ".\nЕсли ничего не нажать, через " + seconds.ToString(C) + " с вернутся прежние настройки.",
              "New mode: " + DisplayChoiceText(c) + ".\nIf nothing is pressed, the previous settings return in " + seconds.ToString(C) + " s.");

        public static string DisplayConfirmKeep => T("Сохранить", "Save");
        public static string DisplayConfirmCancel => T("Отменить", "Cancel");

        public static string DisplayNoticeSafe(DisplayChoice safe) =>
            T("Сохранённый режим экрана не поддерживается этим монитором — включён безопасный: " + DisplayChoiceText(safe) + ".",
              "The saved display mode is not supported by this monitor — safe settings restored: " + DisplayChoiceText(safe) + ".");

        public static string DisplayNoticeRefresh(DisplayChoice safe) =>
            T("Монитор не поддерживает сохранённую частоту обновления — выбрана " + HzValue(safe.Hz) + ".",
              "The monitor does not support the saved refresh rate — using " + HzValue(safe.Hz) + ".");

        public static string DisplayFellBack(DisplayChoice asked, DisplayChoice actual) =>
            T("Система не включила режим «" + DisplayChoiceText(asked) + "» — сохранён тот, что на экране: " + DisplayChoiceText(actual) + ".",
              "The system did not switch to “" + DisplayChoiceText(asked) + "” — kept what is on screen: " + DisplayChoiceText(actual) + ".");

        public static string DisplayReverted => T("Прежние настройки экрана восстановлены.", "Previous display settings restored.");
        public static string DisplayKept => T("Настройки экрана сохранены.", "Display settings saved.");
    }
}
