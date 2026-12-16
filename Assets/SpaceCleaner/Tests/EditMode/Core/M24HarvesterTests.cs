using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M24: buying rigs (tier order, limit, exact cost), the forecast, and the feature flag.</summary>
    public sealed class M24HarvesterTests
    {
        private static GameSession World()
        {
            var s = GameSession.CreateNew(EndgameExperiment.WithSector(GameBalance.CreatePrototypeDefaults()));
            s.ForceUnlockAllSectors();
            s.Endgame.Stage = 1;
            s.Wallet.TrySpend(ResourceKind.Credits, s.Wallet.Credits); // start from an empty wallet
            return s;
        }

        [Test]
        public void MainWorld_HasNoRigsToBuy()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            Assert.That(s.CheckRig(0, 1), Is.EqualTo(RigOutcome.NoEndgame));
            Assert.That(s.EndgameForecastHours(), Is.EqualTo(double.PositiveInfinity));
        }

        [Test]
        public void Rig_CostsExactlyItsPrice_AndTiersComeInOrder()
        {
            var s = World();
            var set = s.Endgame.Settings;
            Assert.That(s.CheckRig(0, 2), Is.EqualTo(RigOutcome.PreviousTierFirst));
            Assert.That(s.TryBuyRig(0, 1), Is.EqualTo(RigOutcome.NotEnoughCredits));
            s.Wallet.TryAdd(ResourceKind.Credits, set.RigCostByTier[0]);
            Assert.That(s.TryBuyRig(0, 1), Is.EqualTo(RigOutcome.Ok));
            Assert.That(s.Wallet.Credits, Is.Zero);
            s.Wallet.TryAdd(ResourceKind.Credits, set.RigCostByTier[1]);
            Assert.That(s.TryBuyRig(0, 2), Is.EqualTo(RigOutcome.AggregateTaken), "one aggregate, one rig");
            Assert.That(s.Wallet.Credits, Is.EqualTo(set.RigCostByTier[1]), "a refused purchase costs nothing");
            Assert.That(s.TryBuyRig(1, 2), Is.EqualTo(RigOutcome.Ok));
            Assert.That(s.Endgame.CheckInvariants(out string p), Is.True, p);
        }

        [Test]
        public void Rigs_StopAtTheStageLimit()
        {
            var s = World();
            int limit = s.Endgame.RigLimit;
            for (int i = 0; i < limit; i++)
            {
                s.Wallet.TryAdd(ResourceKind.Credits, s.Endgame.Settings.RigCostByTier[0]);
                Assert.That(s.TryBuyRig(i, 1), Is.EqualTo(RigOutcome.Ok));
            }

            s.Wallet.TryAdd(ResourceKind.Credits, s.Endgame.Settings.RigCostByTier[0]);
            Assert.That(s.TryBuyRig(limit, 1), Is.EqualTo(RigOutcome.LimitReached));
        }

        [Test]
        public void Forecast_MatchesTheRates()
        {
            var s = World();
            s.Wallet.TryAdd(ResourceKind.Credits, s.Endgame.Settings.RigCostByTier[0]);
            Assert.That(s.TryBuyRig(0, 1), Is.EqualTo(RigOutcome.Ok));
            double rate = s.Endgame.Settings.RigRateByTier[0];
            Assert.That(s.EndgameRate(), Is.EqualTo(rate));
            Assert.That(s.AggregateForecastHours(0), Is.EqualTo(s.Endgame.Aggregates[0].RemainingUnits / rate / 3600.0).Within(1e-9));
            Assert.That(s.AggregateForecastHours(1), Is.EqualTo(double.PositiveInfinity), "no rig there");
        }
    }
}
