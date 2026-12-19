namespace SpaceCleaner.Gameplay
{
    public static partial class UiText
    {
        public static string MenuCredits => T("Титры", "Credits");
        public static string CreditsTitle => T("ТИТРЫ", "CREDITS");
        public static string CreditsGame => T("Игра в разработке. Сторонние материалы используются по их лицензиям:",
            "A game in development. Third-party content is used under its licences:");
        public static string CreditsFonts => T("Шрифт", "Font");
        public static string CreditsSounds => T("Звуки", "Sounds");
        public static string CreditsModels => T("3D-модели", "3D models");
        public static string CreditsBy => T("автор", "by");
        public static string CreditsChanges => T(
            "Изменения моделей: выбраны отдельные детали, упрощена геометрия, изменены масштаб и центр, текстуры уменьшены и перепакованы для движка игры.",
            "Changes to the models: individual parts extracted, geometry simplified, scale and pivot changed, textures downsized and repacked for Unity URP.");
        public static string CreditsNoEndorse => T("Авторы не связаны с игрой и не одобряли её.", "The authors are not affiliated with and do not endorse this game.");
        public static string CreditsEngine => T("Сделано на Unity.", "Made with Unity.");
    }
}
