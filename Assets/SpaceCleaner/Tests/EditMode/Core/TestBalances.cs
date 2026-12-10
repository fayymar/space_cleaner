using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>Balance presets shared by the logic tests.</summary>
    internal static class TestBalances
    {
        /// <summary>The real prototype defaults from docs/BALANCE.md.</summary>
        public static GameBalance Prototype() => GameBalance.CreatePrototypeDefaults();

        /// <summary>A tiny world that is easy to reason about: 12 pieces of 1 unit, capacity 3.</summary>
        public static GameBalance Tiny()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.DebrisCount = 12;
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
