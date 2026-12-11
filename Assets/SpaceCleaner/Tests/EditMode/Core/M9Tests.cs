using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M9: weight is felt (a full hold slows the jetpack) and seen (heavier sectors show bigger junk).</summary>
    public class WeightFeelTests
    {
        [Test]
        public void FullHold_SlowsTheJetpack_ByThePenalty()
        {
            var b = TestBalances.Tiny();
            b.CargoSpeedPenalty = 0.3;
            var s = GameSession.CreateNew(b);
            Assert.That(s.CargoSpeedFactor, Is.EqualTo(1.0));
            Assert.That(s.FlightSpeedMultiplier, Is.EqualTo(s.JetpackSpeedMultiplier));

            int id = 0;
            while (s.Inventory.UsedUnits < s.Inventory.CapacityUnits && id < s.Ledger.Count)
            {
                s.TryCollect(id++);
            }

            double fill = (double)s.Inventory.UsedUnits / s.Inventory.CapacityUnits;
            Assert.That(fill, Is.GreaterThan(0.5));
            Assert.That(s.CargoSpeedFactor, Is.EqualTo(1.0 - 0.3 * fill).Within(1e-9));
            Assert.That(s.FlightSpeedMultiplier, Is.LessThan(s.JetpackSpeedMultiplier));

            s.RecycleCarried();
            Assert.That(s.CargoSpeedFactor, Is.EqualTo(1.0), "An empty hold flies at full speed again.");
        }

        [Test]
        public void PieceScale_MakesTheSectorsJunkBigger_WithoutMovingIt()
        {
            var b = TestBalances.TinySectors();
            var plain = SectorLayout.Build(b, 1, 1000, 0).GenerateChunk(0);
            b.Sectors[0].PieceScale = 2f;
            var big = SectorLayout.Build(b, 1, 1000, 0).GenerateChunk(0);
            Assert.That(big.Length, Is.EqualTo(plain.Length));
            for (int i = 0; i < plain.Length; i++)
            {
                Assert.That(big[i].Scale, Is.EqualTo(plain[i].Scale * 2f).Within(1e-5f));
                Assert.That(big[i].Position.X, Is.EqualTo(plain[i].Position.X), "Positions do not change: saves stay valid.");
                Assert.That(big[i].Units, Is.EqualTo(plain[i].Units));
            }
        }

        [Test]
        public void Validation_RejectsAbsurdWeightSettings()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            Assert.That(b.Validate(), Is.Empty);
            b.CargoSpeedPenalty = 0.95;
            Assert.That(b.Validate(), Has.Some.Contains("CargoSpeedPenalty"));
            b.CargoSpeedPenalty = 0.3;
            b.Sectors[0].PieceScale = 10f;
            Assert.That(b.Validate(), Has.Some.Contains("PieceScale"));
        }

        [Test]
        public void Migration_FromM4_AddsTheWeightFeel_KeepingOwnerEdits()
        {
            var m4 = BalanceMigration.M4Defaults();
            Assert.That(m4.CargoSpeedPenalty, Is.EqualTo(0));
            // M11: the name promised kept owner edits, but there were none. Two M4-era edits:
            m4.Sectors.Find(x => x.Id == "rocket_graveyard").UnitMultiplier = 12;
            m4.FindUpgrade("capacity_3").CostCredits = 333;
            var migrated = BalanceMigration.Migrate(m4, 4, new List<string>());
            Assert.That(migrated.CargoSpeedPenalty, Is.EqualTo(0.3));
            Assert.That(migrated.Sectors.Find(x => x.Id == "rocket_graveyard").PieceScale, Is.EqualTo(1.35f));
            Assert.That(migrated.Sectors.Find(x => x.Id == "satellite_belt").PieceScale, Is.EqualTo(1.7f));
            Assert.That(migrated.Sectors.Find(x => x.Id == "rocket_graveyard").UnitMultiplier, Is.EqualTo(12), "Owner edit kept.");
            Assert.That(migrated.FindUpgrade("capacity_3").CostCredits, Is.EqualTo(333), "Owner edit kept.");
            Assert.That(migrated.Validate(), Is.Empty);
        }
    }
}
