using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M14 strings: dense debris clusters (RU / EN).</summary>
    public static partial class UiText
    {
        public static string SectorProgressCarriedOver => T("Сектора стали плотнее: мусор собран в скопления. Ваша очистка перенесена — та же доля и те же расчищенные места.",
            "The sectors are denser now: the debris gathered into clusters. Your cleanup was carried over: the same share and the same cleared areas.");

        public static string ClusterShapeName(SpaceCleaner.Core.ClusterShape shape)
        {
            switch (shape)
            {
                case SpaceCleaner.Core.ClusterShape.Cloud: return T("облако", "cloud");
                case SpaceCleaner.Core.ClusterShape.Stream: return T("поток обломков", "debris stream");
                case SpaceCleaner.Core.ClusterShape.Clump: return T("плотный ком", "dense clump");
                case SpaceCleaner.Core.ClusterShape.Ring: return T("кольцо", "ring");
                case SpaceCleaner.Core.ClusterShape.Junkyard: return T("свалка", "junkyard");
                case SpaceCleaner.Core.ClusterShape.WreckHalo: return T("ореол обломка", "wreck halo");
                default: return T("мелкий фон", "fine field");
            }
        }

        // ---------------------------------------------------------------- M14.1 Orbital Compass

        public static string CompassCleared(float share) => T("очищено ", "cleared ") + Mathf.RoundToInt(Mathf.Clamp01(share) * 100f).ToString(C) + " %";
        public static string CompassCapsule => T("Капсула", "Capsule");
        public static string CompassShip => T("Корабль", "Ship");
        public static string CompassComponent => T("Компонент", "Component");
        public static string CompassExperimental => T("Эксп. технология", "Experimental tech");
        public static string CompassSelected => T("Цель", "Target");
        public static string CompassStory => T("Сигнал", "Signal");

        /// <summary>The RU or EN text of data that carries both (quest, signal and site titles).</summary>
        public static string Pick(string ru, string en) => T(ru, en);
        public static string CompassHazard => T("Опасно", "Danger");
        public static string SettingsCompassTitle => T("Навигационный компас", "Navigation compass");
        public static string SettingsCompass => T("Показывать компас", "Show the compass");
        public static string SettingsCompassScale => T("Размер компаса", "Compass size");
        public static string SettingsCompassOpacity => T("Прозрачность компаса", "Compass opacity");
        public static string SettingsCompassRange => T("Дальность маркеров", "Marker range");
        public static string SettingsCompassClusters => T("Скопления мусора на компасе", "Debris clusters on the compass");
        public static string SettingsCompassEquipment => T("Оборудование на компасе", "Equipment on the compass");
        public static string SettingsCompassDistances => T("Расстояния до целей", "Distances to targets");

        /// <summary>Mass collection counter: "+24 шт · 180 ед.".</summary>
        public static string CollectBurst(int pieces, long units) => En
            ? "+" + pieces.ToString(C) + " pcs · " + units.ToString("N0", C) + " u"
            : "+" + pieces.ToString(C) + " шт · " + units.ToString("N0", C) + " ед.";

        /// <summary>Strategic table line of a sector's clusters: "12 скоплений, очищено 7".</summary>
        public static string ClusterSummary(int clusters, int cleaned) => En
            ? clusters.ToString(C) + " clusters, " + cleaned.ToString(C) + " cleared"
            : "Скоплений: " + clusters.ToString(C) + ", очищено: " + cleaned.ToString(C);
    }
}