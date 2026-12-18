namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Owner requirement 4: the intro cards of a new game. DRAFT texts in the canon's voice (Orbitex, the VEGA dispatcher,
    /// the daughter Mira); they add no new story facts beyond the owner's intro outline.
    /// </summary>
    public static partial class UiText
    {
        public static string IntroTitle(int page)
        {
            switch (page)
            {
                case 0: return T("«Орбитекс». Мы чистим небо", "Orbitex. We clean the sky");
                case 1: return T("Контракт оператора очистки", "Cleaning operator contract");
                default: return T("Зона высадки", "Landing zone");
            }
        }

        public static string IntroBody(int page)
        {
            switch (page)
            {
                case 0:
                    return T(
                        "Над Землёй кружат миллионы тонн мусора. Кто-то должен навести порядок.\n\n"
                        + "Корпорация «Орбитекс» приглашает операторов очистки на орбитальную смену.\n\n"
                        + "Чистая орбита. Чистая совесть. Чистая зарплата.*\n\n"
                        + "* Условия могут быть изменены в интересах сотрудника.",
                        "Millions of tons of debris circle the Earth. Someone has to tidy up.\n\n"
                        + "Orbitex Corporation invites cleaning operators to an orbital shift.\n\n"
                        + "Clean orbit. Clean conscience. Clean pay.*\n\n"
                        + "* Terms may change in the employee's interest.");
                case 1:
                    return T(
                        "•  Доставка на орбиту — за счёт корпорации.\n"
                        + "•  Личная капсула и доступ к кораблю-базе.\n"
                        + "•  Оплата за каждую тонну убранного мусора.\n"
                        + "•  Обратный рейс на Землю — по окончании смены.\n\n"
                        + "Вы подписали. Дома осталась дочь, Мира: она обещала считать дни до вашего возвращения.",
                        "•  Transport to orbit at the corporation's expense.\n"
                        + "•  A personal capsule and access to the mother ship.\n"
                        + "•  Pay for every ton of debris cleared.\n"
                        + "•  A return flight to Earth at the end of the shift.\n\n"
                        + "You signed. Your daughter Mira stayed at home: she promised to count the days until you are back.");
                default:
                    return T(
                        "Вы просыпаетесь в кабине капсулы. За стеклом — Земля и поле обломков до самого горизонта.\n\n"
                        + "Тишину нарушает радио: на связь выходит диспетчер «Орбитекса».\n\n"
                        + "Цель: собирать мусор, перерабатывать его в капсуле и копить топливо на дорогу домой.",
                        "You wake up in the capsule's cabin. Beyond the glass: the Earth and a debris field to the horizon.\n\n"
                        + "The radio breaks the silence: the Orbitex dispatcher is calling.\n\n"
                        + "Goal: collect debris, process it in the capsule and save up fuel for the way home.");
            }
        }

        public static string IntroNext => T("Далее  [Пробел]", "Next  [Space]");
        public static string IntroStart => T("Начать смену  [Пробел]", "Start the shift  [Space]");
        public static string IntroSkip => T("Пропустить вступление  [Esc]", "Skip the intro  [Esc]");
        public static string IntroCounter(int page, int count) => (page + 1) + " / " + count;
    }
}
