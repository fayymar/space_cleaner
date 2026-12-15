using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M15 experiment: the Great Orbital Junkyard aggregates (feature flag) and the billion-unit feasibility.</summary>
    public sealed class EndgameTests
    {
        private static EndgameState NewState(EndgameSettings settings = null)
            => new EndgameState(settings ?? new EndgameSettings(), new Float3(3000, 0, 2000), 260f, 42UL);

        [Test]
        public void Aggregates_HoldExactlyABillion_AreDeterministic_AndStable()
        {
            var a = NewState();
            var b = NewState();
            Assert.That(a.TotalUnits, Is.EqualTo(1_000_000_000L));
            Assert.That(a.Aggregates.Count, Is.EqualTo(60));
            for (int i = 0; i < a.Aggregates.Count; i++)
            {
                Assert.That(a.Aggregates[i].Id, Is.EqualTo(i));
                Assert.That(a.Aggregates[i].TotalUnits, Is.EqualTo(b.Aggregates[i].TotalUnits));
                Assert.That(a.Aggregates[i].Center, Is.EqualTo(b.Aggregates[i].Center));
                Assert.That(a.Aggregates[i].TotalUnits, Is.GreaterThan(0));
            }
        }

        [Test]
        public void Rigs_ProcessGradually_OneRigPerAggregate_AndCleanedAggregatesStayClean()
        {
            var s = NewState();
            s.Stage = 1; // four rigs
            var smallest = s.Aggregates.OrderBy(x => x.TotalUnits).First();
            Assert.That(s.TryDeployRig(smallest.Id, 3), Is.True);
            Assert.That(s.TryDeployRig(smallest.Id, 1), Is.False, "one aggregate, one rig (reservation)");
            long before = smallest.RemainingUnits;
            s.Tick(1.0);
            Assert.That(before - smallest.RemainingUnits, Is.EqualTo(12_500), "gradual: exactly the rig's rate");
            Assert.That(s.CheckInvariants(out string p), Is.True, p);

            // run it empty: the rig goes idle and the aggregate never comes back
            for (int i = 0; i < 100_000 && smallest.RemainingUnits > 0; i++)
            {
                s.Tick(10);
            }

            Assert.That(smallest.RemainingUnits, Is.EqualTo(0));
            Assert.That(s.Rigs[0].Aggregate, Is.EqualTo(-1), "idle: waits for the player");
            Assert.That(s.TryDeployRig(smallest.Id, 1), Is.False, "an empty aggregate cannot be worked again");
            Assert.That(s.CheckInvariants(out p), Is.True, p);

            var copy = NewState();
            Assert.That(copy.TryRestore(s.Serialize()), Is.True);
            Assert.That(copy.Aggregates[smallest.Id].RemainingUnits, Is.EqualTo(0), "saved cleaned, loaded cleaned");
            Assert.That(copy.ProcessedUnits, Is.EqualTo(s.ProcessedUnits));
            Assert.That(copy.TryRestore("garbage"), Is.False);
        }

        [Test]
        public void EconomySplit_ABillionUnitsDoNotPrintABillionCredits()
        {
            var s = NewState();
            s.Stage = 3;
            foreach (var a in s.Aggregates.Take(8))
            {
                s.TryDeployRig(a.Id, 3);
            }

            long credits = 0;
            for (int i = 0; i < 2000; i++)
            {
                s.Tick(5);
                credits += s.LastPayout.credits;
            }

            Assert.That(credits, Is.EqualTo(s.PaidCredits));
            Assert.That(s.PaidCredits, Is.EqualTo(s.ProcessedUnits * 5 / 1000).Within(1), "5 credits per 1 000 bulk units");
            Assert.That(s.PaidFuel, Is.Zero, "bulk processing gives no fuel: the way home is earned in sectors 1–3");
        }

        [Test]
        public void WorldWithTheExperimentalSector_SavesAndLoadsTheEndgame_AndTheMainWorldHasNone()
        {
            var plain = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            Assert.That(plain.Endgame, Is.Null, "feature flag off: the main progression is unchanged");

            var b = EndgameExperiment.WithSector(GameBalance.CreatePrototypeDefaults());
            Assert.That(b.Validate(), Is.Empty);
            var s = GameSession.CreateNew(b);
            Assert.That(s.Endgame, Is.Not.Null);
            s.ForceUnlockAllSectors();
            s.Endgame.Stage = 1;
            Assert.That(s.Endgame.TryDeployRig(0, 2), Is.True);
            long credits = s.Wallet.Credits;
            s.TickEquipment(600, false);
            Assert.That(s.Endgame.ProcessedUnits, Is.EqualTo(600 * 6_000L));
            Assert.That(s.Wallet.Credits - credits, Is.EqualTo(s.Endgame.PaidCredits));

            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.3.0"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(b, data, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.Endgame.ProcessedUnits, Is.EqualTo(s.Endgame.ProcessedUnits));
            Assert.That(r.Endgame.Aggregates[0].RemainingUnits, Is.EqualTo(s.Endgame.Aggregates[0].RemainingUnits));
            Assert.That(r.Endgame.CheckInvariants(out string p), Is.True, p);
        }

        /// <summary>
        /// 9.4: clean the billion at 10k–100k units/s with rigs, an active player re-targeting idle rigs to the nearest
        /// full aggregate (relocation 20 s). Reports hours, rigs, infrastructure cost, player actions, credits earned.
        /// </summary>
        [Test]
        public void Feasibility_Report()
        {
            TestContext.WriteLine("| Rate u/s | Rigs (tier) | Hours to a billion | Rig cost, cr | Player actions | Credits earned | Credits / shop (561 090) |");
            var ladder = new (double rate, int rigs, int tier)[] { (10_000, 4, 1), (24_000, 4, 2), (50_000, 4, 3), (75_000, 6, 3), (100_000, 8, 3) };
            foreach (var (rate, rigs, tier) in ladder)
            {
                var settings = new EndgameSettings { RigCountByStage = new[] { rigs } };
                var s = NewState(settings);
                int actions = 0;
                var order = s.Aggregates.OrderByDescending(a => a.TotalUnits).Select(a => a.Id).ToList();
                int next = 0;
                for (int r = 0; r < rigs && next < order.Count; r++)
                {
                    s.TryDeployRig(order[next++], tier);
                    actions++;
                }

                double t = 0;
                while (s.RemainingUnits > 0 && t < 3600 * 200)
                {
                    s.Tick(10);
                    t += 10;
                    for (int r = 0; r < s.Rigs.Count; r++)
                    {
                        if (s.Rigs[r].Aggregate < 0 && next < order.Count)
                        {
                            s.TryRelocateRig(r, order[next++]);
                            actions++;
                        }
                    }
                }

                long cost = settings.RigCostByTier[tier - 1] * rigs;
                Assert.That(s.CheckInvariants(out string p), Is.True, p);
                Assert.That(s.RemainingUnits, Is.Zero);
                TestContext.WriteLine($"| {rate:0} | {rigs} × T{tier} | {t / 3600:0.0} | {cost:N0} | {actions} | {s.PaidCredits:N0} | {s.PaidCredits / 561_090.0:0.0}× |");
            }

            Assert.That(EndgameExperiment.HoursAt(1_000_000_000, 23_148), Is.EqualTo(12.0).Within(0.01), "the task's reference: 23 148 u/s for 12 h");
        }
    }
}
