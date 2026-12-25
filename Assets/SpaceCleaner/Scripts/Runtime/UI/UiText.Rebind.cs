namespace SpaceCleaner.Gameplay
{
    /// <summary>M16 key rebinding strings (RU/EN).</summary>
    public static partial class UiText
    {
        public static string RebindNote => T("Нажмите «Изменить», затем новую клавишу. Esc — отмена.", "Press Change, then the new key. Esc cancels.");
        public static string RebindChange => T("Изменить", "Change");
        public static string RebindPressKey => T("Нажмите клавишу…", "Press a key…");
        public static string RebindResetAll => T("Клавиши по умолчанию", "Default keys");
        public static string RebindResetDone => T("Восстановлены клавиши по умолчанию.", "Default keys restored.");
        public static string RebindCancelled => T("Клавиша не изменена.", "Key unchanged.");
        public static string RebindReserved => T("Эта клавиша зарезервирована (Esc, F1).", "This key is reserved (Esc, F1).");
        public static string RebindChanged(string command, string key) => T("Назначено: ", "Bound: ") + command + " — " + key;
        public static string RebindConflict(string command) => T("Клавиша уже занята: ", "That key is already used by: ") + command;

        public static string RebindFixedKeys => T(
            "Без изменения: мышь — обзор, ЛКМ — инструмент, ПКМ — дополнительное действие, колесо — смена инструмента, Esc — меню.",
            "Fixed: mouse look, LMB tool, RMB secondary action, wheel switches tools, Esc menu.");

        public static string RebindCommand(string id)
        {
            switch (id)
            {
                case "forward": return T("Вперёд", "Forward");
                case "back": return T("Назад", "Back");
                case "left": return T("Влево", "Left");
                case "right": return T("Вправо", "Right");
                case "up": return T("Вверх / прыжок", "Up / jump");
                case "down": return T("Вниз", "Down");
                case "boost": return T("Ускорение", "Boost");
                case "interact": return T("Подобрать / использовать", "Pick up / use");
                case "scanner": return T("Сканер (нажать) / фонарь (держать)", "Scanner (tap) / flashlight (hold)");
                case "track": return T("Отслеживать находку", "Track a find");
                case "inventory": return T("Грузовой отсек", "Cargo hold");
                case "deploy": return T("Поставить магнитный буй", "Deploy a magnetic beacon");
                case "tool1": return T("Ячейка инструмента 1", "Tool slot 1");
                case "tool2": return T("Ячейка инструмента 2", "Tool slot 2");
                case "tool3": return T("Ячейка инструмента 3", "Tool slot 3");
                case "tool4": return T("Ячейка инструмента 4", "Tool slot 4");
                case "tool5": return T("Ячейка инструмента 5", "Tool slot 5");
                case "tool6": return T("Ячейка инструмента 6", "Tool slot 6");
                case "pda": return T("КПК", "PDA");
                case "mail": return T("Почта (КПК)", "Mail (PDA)");
                case "hidehud": return T("Скрыть интерфейс", "Hide the HUD");
                default: return id;
            }
        }

        /// <summary>The current key for a hint written with its default key (see <see cref="InputBindings.Display(string)"/>).</summary>
        public static string K(string defaultKey) => InputBindings.Display(defaultKey);
    }
}
