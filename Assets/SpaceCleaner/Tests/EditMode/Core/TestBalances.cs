using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>Balance presets shared by the logic tests.</summary>
    internal static class TestBalances
    {
        /// <summary>The real prototype defaults from docs/BALANCE.md.</summary>
        public static GameBalance Prototype() => GameBalance.CreatePrototypeDefaults();

        /// <summary>
        /// Prototype defaults (same seed, 300 pieces) but every piece worth 1 unit, so tests can
        /// count pieces and units interchangeably. Only the cargo branch is kept: 300 credits do
        /// not pay for the whole M2 shop, and validation would rightly reject that as a dead end.
        /// </summary>
        public static GameBalance PrototypeOneUnit()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            foreach (var t in b.DebrisTypes)
            {
                t.Units = 1;
            }

            b.Upgrades.RemoveAll(u => u.Effect != UpgradeEffectKind.InventoryCapacity);
            return b;
        }

        /// <summary>A tiny world that is easy to reason about: 12 pieces of 1 unit, capacity 3.</summary>
        public static GameBalance Tiny()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.DebrisCount = 12;
            foreach (var t in b.DebrisTypes)
            {
                t.Units = 1;
            }

            b.InventoryBaseCapacityUnits = 3;
            b.CreditsPerUnit = 2;
            b.FuelPerUnit = 1;
            b.OxygenCapacitySeconds = 10;
            b.OxygenRefillPerSecond = 5;
            b.Upgrades.Clear();
            b.Upgrades.Add(new UpgradeDefinition { Id = "cap", DisplayName = "Cap", CostCredits = 6, Effect = UpgradeEffectKind.InventoryCapacity, EffectValue = 6 });
            b.Upgrades.Add(new UpgradeDefinition { Id = "cap2", DisplayName = "Cap2", CostCredits = 10, Effect = UpgradeEffectKind.InventoryCapacity, EffectValue = 9, RequiresUpgradeId = "cap" });
            return b;
        }
    }
}
