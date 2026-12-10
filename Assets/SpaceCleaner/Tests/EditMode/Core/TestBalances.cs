using NUnit.Framework;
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
        /// not pay for the whole shop, and validation would rightly reject that as a dead end.
        /// No large wrecks (they need the cutter, which this preset does not sell).
        /// </summary>
        public static GameBalance PrototypeOneUnit()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            foreach (var t in b.DebrisTypes)
            {
                t.Units = 1;
            }

            b.Upgrades.RemoveAll(u => u.Effect != UpgradeEffectKind.InventoryCapacity);
            b.Wrecks.Count = 0;
            return b;
        }

        /// <summary>A tiny world that is easy to reason about: 12 pieces of 1 unit, capacity 3, no wrecks.</summary>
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
            b.Wrecks.Count = 0;
            return b;
        }

        /// <summary>
        /// A small world with large wrecks: 12 pieces of 1 unit, capacity 30, two wrecks (a satellite
        /// and a fuel tank from the prototype defaults), a magnet and a cutter for 1 credit each.
        /// </summary>
        public static GameBalance TinyWithWrecks()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.DebrisCount = 12;
            foreach (var t in b.DebrisTypes)
            {
                if (t.SpawnWeight > 0)
                {
                    t.Units = 1;
                }
            }

            b.InventoryBaseCapacityUnits = 30;
            b.Upgrades.Clear();
            b.Upgrades.Add(new UpgradeDefinition { Id = "magnet_1", DisplayName = "Magnet", CostCredits = 1, Effect = UpgradeEffectKind.MagnetTier, EffectValue = 1 });
            b.Upgrades.Add(new UpgradeDefinition { Id = "cutter_1", DisplayName = "Cutter", CostCredits = 1, Effect = UpgradeEffectKind.CutterTier, EffectValue = 1 });
            b.Upgrades.Add(new UpgradeDefinition { Id = "cutter_2", DisplayName = "Cutter 2", CostCredits = 1, Effect = UpgradeEffectKind.CutterTier, EffectValue = 2, RequiresUpgradeId = "cutter_1" });
            b.Wrecks.Count = 2;
            return b;
        }
    }

    /// <summary>Play helpers shared by the logic tests.</summary>
    internal static class TestPlay
    {
        /// <summary>Selects the cutter and cuts every point of a wreck (the cutter must be owned).</summary>
        public static void CutWholeWreck(GameSession s, int wreckId)
        {
            Assert.That(s.TrySelectTool(ToolKind.Cutter), Is.True, "The cutter must be owned.");
            for (int p = 0; p < s.Wrecks[wreckId].PointCount; p++)
            {
                var outcome = s.TickCut(wreckId, p, 1000.0);
                Assert.That(outcome == CutOutcome.PointCut || outcome == CutOutcome.WreckDestroyed, Is.True, outcome.ToString());
            }

            Assert.That(s.IsWreckDestroyed(wreckId), Is.True);
        }

        /// <summary>Collects every piece floating in space, emptying the cargo into the incinerator when full.</summary>
        public static void CollectEverythingFloating(GameSession s, System.Action afterRecycle = null)
        {
            for (int id = 0; id < s.Ledger.Count; id++)
            {
                if (s.Ledger.GetLocation(id) != DebrisLocation.World)
                {
                    continue;
                }

                if (s.TryCollect(id) == CollectOutcome.InventoryFull)
                {
                    s.RecycleCarried();
                    afterRecycle?.Invoke();
                    Assert.That(s.TryCollect(id), Is.EqualTo(CollectOutcome.Collected));
                }
            }

            if (!s.Inventory.IsEmpty)
            {
                s.RecycleCarried();
                afterRecycle?.Invoke();
            }
        }
    }
}
