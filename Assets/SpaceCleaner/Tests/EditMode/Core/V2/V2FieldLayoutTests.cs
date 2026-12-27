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
                Assert.That(Math.Abs(f.X[i]), Is.LessThanOrEqualTo(c.LengthM / 2f + 1e-3f));
                Assert.That(Math.Abs(f.Y[i]), Is.LessThanOrEqualTo(c.WidthM / 2f + 1e-3f));
                Assert.That(Math.Abs(f.Z[i]), Is.LessThanOrEqualTo(c.HeightM / 2f + 1e-3f));
                Assert.That(f.DistanceFromShip(i), Is.GreaterThanOrEqualTo(c.ClearRadiusM), "no debris in the clear zone around the ship");
            }

            var rep = V2DensityMetrics.Measure(f, specs);
            Assert.That(rep.OverlapPairs, Is.EqualTo(0));
            Assert.That(rep.NnP05M, Is.GreaterThan(0.2));
        }

        [Test]
        public void Ship_IsInTheCentre_WithASmallClearZone_AndDebrisCloseToTheFurnace()
        {
            var w = World();
            var specs = V2WorldGenerator.Generate(w);
            var c = V2FieldConfig.Default();
            var f = V2FieldLayout.Build(w, specs, c);
            double mx = 0, my = 0, mz = 0;
            for (int i = 0; i < f.Count; i++)
            {
                mx += f.X[i];
                my += f.Y[i];
                mz += f.Z[i];
            }

            Assert.That(Math.Abs(mx / f.Count), Is.LessThan(2.0), "debris all around the ship (centroid at the ship)");
            Assert.That(Math.Abs(my / f.Count), Is.LessThan(2.0));
            Assert.That(Math.Abs(mz / f.Count), Is.LessThan(2.0));
            Assert.That(c.ClearShare, Is.LessThan(0.03), "the clear zone is a small share of the field");
            Assert.That(c.ClearRadiusM, Is.GreaterThan(c.HullRadiusM + 8f), "room to leave the ship, use the furnace and turn the camera");
            int nearest = f.Nearest(c.FurnaceX, c.FurnaceY, c.FurnaceZ, 60f, null);
            Assert.That(nearest, Is.GreaterThanOrEqualTo(0));
            double dx = f.X[nearest] - c.FurnaceX, dy = f.Y[nearest] - c.FurnaceY, dz = f.Z[nearest] - c.FurnaceZ;
            Assert.That(Math.Sqrt(dx * dx + dy * dy + dz * dz), Is.LessThan(25.0), "the first objects are a short flight from the furnace");
            double furnace = Math.Sqrt(c.FurnaceX * c.FurnaceX + c.FurnaceY * c.FurnaceY + c.FurnaceZ * c.FurnaceZ);
            Assert.That(furnace, Is.GreaterThan(c.HullRadiusM).And.LessThan(c.ClearRadiusM), "the furnace is outside the hull, inside the clear zone");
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
        public void Layout_IsUniformlyDense_InBothLayoutVersions()
        {
            var w = World();
            var specs = V2WorldGenerator.Generate(w);
            foreach (int version in new[] { 1, 2 })
            {
                var f = V2FieldLayout.Build(w, specs, V2FieldConfig.For(version));
                var rep = V2DensityMetrics.Measure(f, specs);
                // Chunk occupancy is tight (stratified): P10..P90 within 2x of the mean; the V2.3 size layers keep the density even
                Assert.That(rep.ChunkP10, Is.GreaterThan(rep.ChunkMean * 0.5), "layout " + version);
                Assert.That(rep.ChunkP90, Is.LessThan(rep.ChunkMean * 1.5), "layout " + version);
                Assert.That(rep.OverlapPairs, Is.EqualTo(0), "layout " + version);
            }
        }

        [Test]
        public void Layout1_TheV22Layout_HasNoDistanceTiers()
        {
            // V2.2 saves keep layout 1: valuable categories are not concentrated near or far from the ship
            var w = World();
            var specs = V2WorldGenerator.Generate(w);
            var f = V2FieldLayout.Build(w, specs, V2FieldConfig.For(1));
            var rep = V2DensityMetrics.Measure(f, specs);
            Assert.That(rep.SpecialShareNearShip, Is.EqualTo(rep.SpecialShareFar).Within(rep.SpecialShareFar * 0.5));
            Assert.That(f.LayerOf, Is.Null);
        }

        [Test]
        public void Layout1_IgnoresTheLayers_SoV22SavesKeepTheirPositions()
        {
            var w = World(11UL);
            var specs = V2WorldGenerator.Generate(w);
            var a = V2FieldLayout.Build(w, specs, V2FieldConfig.For(1));
            var other = V2FieldConfig.For(1);
            other.Layers = V2SizeLayer.Variant("C");
            var b = V2FieldLayout.Build(w, specs, other);
            CollectionAssert.AreEqual(a.X, b.X);
            CollectionAssert.AreEqual(a.Y, b.Y);
            CollectionAssert.AreEqual(a.Z, b.Z);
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
            float px = 60f, py = 10f, pz = -5f, r = 17f;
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
