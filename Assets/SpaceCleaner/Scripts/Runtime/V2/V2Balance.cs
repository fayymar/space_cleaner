using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Presentation constants of the V2 Unity layer. Every gameplay number (tool ranges, capacities, rates, prices) comes from the
    /// Core balance data (V2CatalogData / V2CatalogModel) through the stat block; only aim and interaction distances live here.
    /// </summary>
    public static class V2Balance
    {
        /// <summary>Rare count of a new run: owner decision 21.12.2026, exactly 750 (one source: the Core world config).</summary>
        public const int RareCount = V2WorldConfig.DefaultRareCount;

        public const float AimRange = 60f;
        public const float InteractRange = 3.6f;
    }
}
