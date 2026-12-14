using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>Balance presets shared by the logic tests.</summary>
    internal static class TestBalances
    {
        /// <summary>
        /// The prototype defaults restricted to the landing zone, as they were in M3: no sectors and no
        /// cargo levels beyond the third (those only make sense with the heavy debris of the sectors).
        /// The M1–M3 tests check the landing zone with this; the M4 tests use the full defaults.
        /// </summary>
        public static GameBalance Prototype() => Landing(GameBalance.CreatePrototypeDefaults());

        /// <summary>Removes the M4 sectors and the cargo levels made for them, and everything from M5 on (paid by the sectors).</summary>
        public static GameBalance Landing(GameBalance b)
        {
            b.Sectors.Clear();
            b.Upgrades.RemoveAll(u => u.Effect == UpgradeEffectKind.InventoryCapacity && u.EffectValue > 45);
            b.Upgrades.RemoveAll(u => u.Effect > UpgradeEffectKind.CutterTier);
            b.FuelReturnTarget = 1_000_000; // M1–M4 value: the landing zone alone never reaches it
            b.Research = new ResearchSettings(); // M12: the technology tree belongs to the full game
            return b;
        }

        /// <summary>
        /// M5: the landing zone with cheap drones (1 credit each) so tests can buy them at once.
        /// Pieces are worth 1 unit; no wrecks.
        /// </summary>
        public static GameBalance LandingWithDrones()
        {
            var b = Prototype();
            foreach (var t in b.DebrisTypes)
            {
                t.Units = 1;
            }

            b.Wrecks.Count = 0;
            b.Upgrades.Clear();
            b.Upgrades.Add(new UpgradeDefinition { Id = "d1", DisplayName = "D1", CostCredits = 1, Effect = UpgradeEffectKind.DroneCount, EffectValue = 1 });
            b.Upgrades.Add(new UpgradeDefinition { Id = "d2", DisplayName = "D2", CostCredits = 1, Effect = UpgradeEffectKind.DroneCount, EffectValue = 3, RequiresUpgradeId = "d1" });
            b.Upgrades.Add(new UpgradeDefinition { Id = "t2", DisplayName = "T2", CostCredits = 1, Effect = UpgradeEffectKind.DroneTier, EffectValue = 2, RequiresUpgradeId = "d1" });
            b.Upgrades.Add(new UpgradeDefinition { Id = "t3", DisplayName = "T3", CostCredits = 1, Effect = UpgradeEffectKind.DroneTier, EffectValue = 3, RequiresUpgradeId = "t2" });
            return b;
        }

        /// <summary>
        /// Prototype defaults (same seed, 300 pieces) but every piece worth 1 unit, so tests can
        /// count pieces and units interchangeably. Only the cargo branch is kept: 300 credits do
        /// not pay for the whole shop, and validation would rightly reject that as a dead end.
        /// No large wrecks (they need the cutter, which this preset does not sell).
        /// </summary>
        public static GameBalance PrototypeOneUnit()
        {
            var b = Prototype();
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
            var b = Prototype();
            b.DebrisCount = 12;
            foreach (var t in b.DebrisTypes)
            {
                t.Units = 1;
            }

            b.InventoryBaseCapacityUnits = 3;
            b.FuelReturnTarget = 10; // M7: reachable, so sectors added to this world stay valid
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
            var b = Prototype();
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
        /// <summary>
        /// The tiny landing zone plus two small sectors without wrecks: "alpha" (pieces of 1 unit) and
        /// "beta" (pieces of 2 units). Each opens at 50 % of the one before it.
        /// </summary>
        public static GameBalance TinySectors()
        {
            var b = Tiny();
            b.Sectors.Add(SmallSector("alpha", "Альфа", 500f, 3, 1));
            b.Sectors.Add(SmallSector("beta", "Бета", -500f, 4, 2));
            return b;
        }

        public static SectorDefinition SmallSector(string id, string name, float z, int piecesPerChunk, long multiplier)
        {
            return new SectorDefinition
            {
                Id = id,
                DisplayName = name,
                CenterX = 0f,
                CenterY = 0f,
                CenterZ = z,
                RadiusMeters = 20f,
                HalfHeightMeters = 10f,
                ChunkSizeMeters = 8f,
                SafeRadiusMeters = 4f,
                PiecesPerChunk = piecesPerChunk,
                UnitMultiplier = multiplier,
                UnlockCleanFraction = 0.5,
                Debris = new System.Collections.Generic.List<SectorDebrisEntry>
                {
                    new SectorDebrisEntry { TypeId = "bolt", Weight = 1 },
                    new SectorDebrisEntry { TypeId = "wire", Weight = 1 },
                },
                WreckCount = 0,
            };
        }

        /// <summary>
        /// The tiny landing zone plus one huge sector of more than a billion pieces of 1 unit
        /// (about 536 000 chunks of 2 000 pieces). Logic only: nothing of it exists as objects.
        /// </summary>
        public static GameBalance BillionSector()
        {
            var b = Tiny();
            var s = SmallSector("deep", "Глубина", 2000f, 2000, 1);
            s.RadiusMeters = 1600f;
            s.HalfHeightMeters = 400f;
            s.ChunkSizeMeters = 20f;
            s.SafeRadiusMeters = 30f;
            s.UnlockCleanFraction = 0.01;
            b.Sectors.Add(s);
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
