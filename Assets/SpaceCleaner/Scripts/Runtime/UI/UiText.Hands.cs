namespace SpaceCleaner.Gameplay
{
    /// <summary>Dual hand system and lock magnet strings (RU / EN).</summary>
    public static partial class UiText
    {
        public static string SettingsHandMotion => T("Движение рук", "Hand motion");

        public static string HandMotionName(int level)
        {
            switch (level)
            {
                case 0: return T("Выкл.", "Off");
                case 1: return T("Низкая", "Low");
                case 3: return T("Высокая", "High");
                default: return T("Средняя", "Medium");
            }
        }

        // wrist computer (left glove): short lines for a 34 × 22 mm screen
        public static string WristScanner(int tier) => T("СКАНЕР ", "SCANNER ") + Mk(tier);
        public static string WristReady => T("ГОТОВ", "READY");
        public static string WristScanning => T("СКАН…", "SCANNING…");
        public static string WristCooldown(double seconds) => T("ПЕРЕЗАРЯДКА ", "RECHARGE ") + System.Math.Ceiling(System.Math.Max(0, seconds)).ToString("0", C) + T(" С", " S");
        public static string WristSignals(int n) => T("СИГНАЛЫ: ", "SIGNALS: ") + n.ToString(C);
    }
}
