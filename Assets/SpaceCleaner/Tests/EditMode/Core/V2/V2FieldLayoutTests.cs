using System;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    public sealed class V2FieldLayoutTests
    {
        private static V2WorldConfig World(ulong seed = 1UL) => V2WorldConfig.Default(seed, 500);

        [Test]
        public void Layout_PlacesAll100kIds_InsideTheFieldBox_WithoutOverlap()
        {
            var w = World();
            var specs = V2WorldGenerator.Generate(w);
            var f = V2FieldLayout.Build(w, specs, V2FieldConfig.Default());
            Assert.That(f.Count, Is.EqualTo(100000));
            var c = f.Config;
            for (int i = 0; i < f.Count; i++)
            {
                Assert.That(f.X[i], Is.InRange(0f, c.LengthM));
                Assert.That(Math.Abs(f.Y[i]), Is.LessThanOrEqualTo(c.WidthM / 2f + 1e-3f));
                Assert.That(Math.Abs(f.Z[i]), Is.LessThanOrEqualTo(c.HeightM / 2f + 1e-3f));
            }

            var rep = V2DensityMetrics.Measure(f, specs);
            Assert.That(rep.OverlapPairs, Is.EqualTo(0));
            Assert.That(rep.NnP05M, Is.GreaterThan(0.2));
        }

        [Test]
        public void Layout_IsDeterministic_AndSeedDependent()
        {
            var w = World(7UL);
            var specs = V2WorldGenerator.Generate(w);
            var a = V2FieldLayout.Build(w, specs, V2FieldConfig.Default());
            var b = V2FieldLayout.Build(w, specs, V2FieldConfig.Default());
            CollectionAssert.AreEqual(a.X, b.X);
            CollectionAssert.AreEqual(a.Z, b.Z);
            var w2 = World(8UL);
            var c = V2FieldLayout.Build(w2, V2WorldGenerator.Generate(w2), V2FieldConfig.Default());
            Assert.That(c.X, Is.Not.EqualTo(a.X));
        }

        [Test]
        public void Layout_IsUniformlyDense_NoDistanceTiers()
        {
            var w = World();
            var specs = V2WorldGenerator.Generate(w);
            var f = V2FieldLayout.Build(w, specs, V2FieldConfig.Default());
            var rep = V2DensityMetrics.Measure(f, specs);
            // Chunk occupancy is tight (stratified): P10..P90 within 2x of the mean
            Assert.That(rep.ChunkP10, Is.GreaterThan(rep.ChunkMean * 0.5));
            Assert.That(rep.ChunkP90, Is.LessThan(rep.ChunkMean * 1.5));
            // Valuable categories are not concentrated near or far from the ship.
            Assert.That(rep.SpecialShareNearShip, Is.EqualTo(rep.SpecialShareFar).Within(rep.SpecialShareFar * 0.5));
        }

        [Test]
        public void Layout_EveryIdIsReachableWithinTheOxygenBudget()
        {
            var w = World();
            var specs = V2WorldGenerator.Generate(w);
            var f = V2FieldLayout.Build(w, specs, V2FieldConfig.Default());
            var rep = V2DensityMetrics.Measure(f, specs);
            // 120 s tank. Round trip at boost speed must leave at least half the tank for work.
            Assert.That(rep.RoundTripBoostSec, Is.LessThan(60.0));
            Assert.That(rep.RoundTripWalkSec, Is.LessThan(120.0 * 1.0));
        }

        [Test]
        public void Query_FindsExactlyThePointsInsideTheSphere()
        {
            var w = World();
            var specs = V2WorldGenerator.Generate(w);
            var f = V2FieldLayout.Build(w, specs, V2FieldConfig.Default());
            float px = 90f, py = 10f, pz = -5f, r = 17f;
            int expected = 0;
            for (int i = 0; i < f.Count; i++)
            {
                float dx = f.X[i] - px, dy = f.Y[i] - py, dz = f.Z[i] - pz;
                if (dx * dx + dy * dy + dz * dz <= r * r)
                {
                    expected++;
                }
            }

            int got = 0;
            f.QuerySphere(px, py, pz, r, _ => got++);
            Assert.That(got, Is.EqualTo(expected));
            Assert.That(f.Nearest(px, py, pz, r, null), Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void Config_RejectsTooDenseFields()
        {
            var c = new V2FieldConfig { LengthM = 20, WidthM = 20, HeightM = 20 };
            Assert.That(c.Validate(100000), Is.Not.Empty);
        }
    }
}
