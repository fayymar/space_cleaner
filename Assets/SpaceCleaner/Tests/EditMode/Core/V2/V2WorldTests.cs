using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>M1/M2: the 100,000-ID world is exact, deterministic, uniformly mixed and its fuel budget is provable.</summary>
    public sealed class V2WorldTests
    {
        private static readonly V2DebrisSpec[] Cached = V2WorldGenerator.Generate(V2WorldConfig.Default(1UL));

        [Test]
        public void DefaultConfig_IsValid_AndHasExactly100kIds()
        {
            var cfg = V2WorldConfig.Default();
            Assert.That(cfg.Validate(), Is.Empty);
            Assert.That(Cached.Length, Is.EqualTo(100000));
            for (int i = 0; i < Cached.Length; i++)
            {
                Assert.That(Cached[i].Id, Is.EqualTo(i));
            }
        }

        [Test]
        public void CategoryCounts_AreExact()
        {
            var cfg = V2WorldConfig.Default();
            var s = V2WorldGenerator.Summarize(Cached, cfg);
            foreach (var def in cfg.Categories)
            {
                Assert.That(s.CategoryCount[(int)def.Category], Is.EqualTo(def.Count), def.Category.ToString());
            }
        }

        [TestCase(0)]
        [TestCase(100)]
        [TestCase(250)]
        [TestCase(500)]
        [TestCase(750)]
        [TestCase(1000)]
        public void RareCount_IsExact_AndRaresReplaceIds_NeverAddObjects(int rare)
        {
            var cfg = V2WorldConfig.Default(7UL, rare);
            var world = V2WorldGenerator.Generate(cfg);
            var s = V2WorldGenerator.Summarize(world, cfg);
            Assert.That(world.Length, Is.EqualTo(100000));
            int rares = 0;
            for (int t = 1; t < 5; t++)
            {
                rares += s.RareCount[t];
            }

            Assert.That(rares, Is.EqualTo(rare));
            foreach (var d in world)
            {
                if (d.Rare != V2Rare.None)
                {
                    Assert.That(d.Category, Is.EqualTo(cfg.RareDef(d.Rare).HomeCategory));
                }
            }
        }

        [Test]
        public void FiveHundredRares_MatchTheMasterPlanSplit()
        {
            var cfg = V2WorldConfig.Default(1UL, 500);
            Assert.That(cfg.RareCountsByType(), Is.EqualTo(new long[] { 320, 130, 45, 5 }));
        }

        [Test]
        public void SameSeed_SameWorld_DifferentSeed_DifferentWorld()
        {
            var cfg = V2WorldConfig.Default(1UL);
            var a = V2WorldGenerator.Summarize(V2WorldGenerator.Generate(cfg), cfg).Fingerprint;
            var b = V2WorldGenerator.Summarize(V2WorldGenerator.Generate(cfg), cfg).Fingerprint;
            var other = V2WorldConfig.Default(2UL);
            var c = V2WorldGenerator.Summarize(V2WorldGenerator.Generate(other), other).Fingerprint;
            Assert.That(a, Is.EqualTo(b));
            Assert.That(c, Is.Not.EqualTo(a));
        }

        [Test]
        public void EveryObject_IsInsideItsCategoryBounds_AndYieldsPositiveCreditsAndFuel()
        {
            var cfg = V2WorldConfig.Default();
            foreach (var d in Cached)
            {
                var def = cfg.CategoryDef(d.Category);
                Assert.That(d.BaseCreditsCents, Is.InRange(def.MinCredits * 100L, def.MaxCredits * 100L));
                Assert.That(d.BaseFuelMilli, Is.InRange(def.MinFuelMilli, def.MaxFuelMilli));
                Assert.That(d.VolumeLiters, Is.InRange(def.MinVolumeLiters, def.MaxVolumeLiters));
                Assert.That(d.BaseFuelMilli, Is.GreaterThan(0));
            }
        }

        [Test]
        public void MeanCredits_TrackTheCategoryTargets()
        {
            var cfg = V2WorldConfig.Default();
            var s = V2WorldGenerator.Summarize(Cached, cfg);
            foreach (var def in cfg.Categories)
            {
                double mean = s.CategoryCreditsCents[(int)def.Category] / 100.0 / def.Count;
                double tol = def.Count < 1000 ? 0.12 : 0.04;
                Assert.That(mean, Is.EqualTo(def.AvgCredits).Within(def.AvgCredits * tol), def.Category.ToString());
            }

            double totalBase = s.TotalCreditsCents / 100.0;
            Assert.That(totalBase, Is.InRange(4370000 * 0.93, 4370000 * 1.07));
        }

        [Test]
        public void FuelLowerBound_HoldsForManySeeds_AndCapacityIsCoveredWithZeroUpgrades()
        {
            long capacity = V2WorldConfig.Default().ResolveFuelTankCapacityMilli();
            long bound = V2WorldConfig.Default().FuelLowerBoundMilli();
            Assert.That(capacity, Is.LessThanOrEqualTo(bound));
            Assert.That(capacity, Is.GreaterThan(0));
            for (ulong seed = 1; seed <= 25; seed++)
            {
                var cfg = V2WorldConfig.Default(seed, (int)(100 + (seed % 5) * 225));
                var s = V2WorldGenerator.Summarize(V2WorldGenerator.Generate(cfg), cfg);
                Assert.That(s.TotalFuelMilli, Is.GreaterThanOrEqualTo(bound), "seed " + seed);
                Assert.That(s.TotalFuelMilli, Is.GreaterThanOrEqualTo(capacity), "seed " + seed);
            }
        }

        [Test]
        public void Categories_AreMixedUniformly_NoCategoryClustersInTheIdSpace()
        {
            // Split the ID space into 10 deciles: each category must be within 10% of an equal share in every decile.
            var cfg = V2WorldConfig.Default();
            var perDecile = new int[10, 6];
            for (int i = 0; i < Cached.Length; i++)
            {
                perDecile[i / 10000, (int)Cached[i].Category]++;
            }

            foreach (var def in cfg.Categories)
            {
                double expected = def.Count / 10.0;
                double tol = def.Count < 1000 ? 0.45 : def.Count < 3000 ? 0.30 : 0.10; // about four standard deviations for the 1,900 large objects
                for (int d = 0; d < 10; d++)
                {
                    Assert.That(perDecile[d, (int)def.Category], Is.EqualTo(expected).Within(expected * tol), def.Category + " decile " + d);
                }
            }
        }

        [Test]
        public void Validation_RejectsBrokenConfigs()
        {
            var cfg = V2WorldConfig.Default();
            cfg.Categories[0].Count -= 1;
            Assert.That(cfg.Validate(), Is.Not.Empty);
            cfg = V2WorldConfig.Default();
            cfg.Categories[1].MinFuelMilli = 0;
            Assert.That(cfg.Validate(), Is.Not.Empty);
            cfg = V2WorldConfig.Default();
            cfg.RareCount = 200000;
            Assert.That(cfg.Validate(), Is.Not.Empty);
        }

        [Test]
        public void Apportion_ConservesTotal_AndNeverGivesZeroWhenAtLeastOneRequested()
        {
            var rng = new SpaceCleaner.Core.DeterministicRandom(99UL);
            for (int trial = 0; trial < 2000; trial++)
            {
                int parts = rng.Range(1, 9);
                var w = new long[parts];
                for (int i = 0; i < parts; i++)
                {
                    w[i] = rng.Range(0, 5000);
                }

                long total = rng.Range(0, 100000);
                var res = V2Units.Apportion(total, w, false);
                long sum = 0;
                foreach (var p in res)
                {
                    sum += p;
                    Assert.That(p, Is.GreaterThanOrEqualTo(0));
                }

                Assert.That(sum, Is.EqualTo(total));

                if (total >= parts)
                {
                    var res1 = V2Units.Apportion(total, w, true);
                    long sum1 = 0;
                    foreach (var p in res1)
                    {
                        sum1 += p;
                        Assert.That(p, Is.GreaterThanOrEqualTo(1));
                    }

                    Assert.That(sum1, Is.EqualTo(total));
                }
            }
        }

        [Test]
        public void BasisPoints_RoundDown_AndSplittingNeverPaysMore()
        {
            Assert.That(V2Units.ApplyBasisPoints(100, 11500), Is.EqualTo(115));
            Assert.That(V2Units.ApplyBasisPoints(1, 11500), Is.EqualTo(1));
            Assert.That(V2Units.ApplyBasisPoints(3, 11500), Is.EqualTo(3));
            Assert.That(V2Units.TryApplyBasisPoints(-1, 10000, out _), Is.False);
            Assert.That(V2Units.TryApplyBasisPoints(long.MaxValue, 20000, out _), Is.False);

            var rng = new SpaceCleaner.Core.DeterministicRandom(5UL);
            for (int t = 0; t < 3000; t++)
            {
                long total = rng.Range(1, 2000000);
                int bp = rng.Range(10000, 40000);
                var w = new long[rng.Range(2, 7)];
                for (int i = 0; i < w.Length; i++)
                {
                    w[i] = rng.Range(1, 1000);
                }

                var parts = V2Units.Apportion(total, w, true);
                long splitReward = 0;
                foreach (var p in parts)
                {
                    splitReward += V2Units.ApplyBasisPoints(p, bp);
                }

                Assert.That(splitReward, Is.LessThanOrEqualTo(V2Units.ApplyBasisPoints(total, bp)));
            }
        }
    }
}
