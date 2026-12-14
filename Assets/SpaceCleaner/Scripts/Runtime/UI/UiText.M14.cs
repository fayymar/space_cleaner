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