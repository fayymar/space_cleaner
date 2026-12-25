using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Core.V2.Sim;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>
    /// V2.3 (owner decision, docs/V23_DEBRIS_DISTRIBUTION.md): one continuous field around the ship whose size classes come in
    /// layers measured from the edge of the clear zone — small only at the start, then small + medium, then the first large
    /// objects (V2.4: no huge class). Exactly the same 100,000 IDs, composition and rares as before; only where each ID lies changes.
    /// </summary>
    public sealed class V2LayerTests
    {
        private static readonly ulong[] Seeds = { 1UL, 2UL, 77UL };

        private static V2FieldLayout Build(ulong seed, out V2DebrisSpec[] specs, V2FieldConfig cfg = null)
        {
            var w = V2WorldConfig.Default(seed);
            specs = V2WorldGenerator.Generate(w);
            return V2FieldLayout.Build(w, specs, cfg ?? V2FieldConfig.Default());
        }

        [Test]
        public void StartLayer_HoldsOnlySmallDebris()
        {
            foreach (ulong seed in Seeds)
            {
                var f = Build(seed, out var specs);
                int inStart = 0;
                for (int id = 0; id < f.Count; id++)
                {
                    if (f.LayerOf[id] == 0)
                    {
                        inStart++;
                        Assert.That(specs[id].Size, Is.EqualTo(V2SizeClass.Small), "seed " + seed + " id " + id);
                        double fromEdge = f.DistanceFromShip(id) - f.Config.ClearRadiusM;
                        Assert.That(fromEdge, Is.LessThan(f.Config.Layers[0].OuterM + f.CellEdge), "the start layer is next to the clear zone");
                    }
                }

                Assert.That(inStart, Is.GreaterThan(2000), "a real start layer, not a token one");
                Assert.That(f.LayerViolations, Is.EqualTo(0), "the 100k world never runs out of an allowed class");
            }
        }

        [Test]
        public void EveryLayer_HoldsOnlyItsAllowedSizes_AndEachNextLayerIncludesThePreviousClasses()
        {
            var f = Build(5UL, out var specs);
            var layers = f.Config.Layers;
            var present = new bool[layers.Length, 4];
            for (int id = 0; id < f.Count; id++)
            {
                int l = f.LayerOf[id];
                int s = (int)specs[id].Size;
                present[l, s] = true;
                if (l < layers.Length - 1)
                {
                    Assert.That(layers[l].Share[s], Is.GreaterThan(0), "layer " + layers[l].Name + " got " + specs[id].Size);
                }
            }

            for (int l = 1; l < layers.Length; l++)
            {
                for (int s = 0; s < 4; s++)
                {
                    if (present[l - 1, s])
                    {
                        Assert.That(present[l, s], Is.True, layers[l].Name + " lacks " + (V2SizeClass)s + " found in " + layers[l - 1].Name);
                    }
                }
            }

            // bigger objects only further out: the first medium after the start, large in the fourth; no huge objects anywhere
            Assert.That(present[0, (int)V2SizeClass.Medium], Is.False);
            Assert.That(present[1, (int)V2SizeClass.Medium], Is.True);
            Assert.That(present[2, (int)V2SizeClass.Large], Is.False);
            Assert.That(present[3, (int)V2SizeClass.Large], Is.True);
            for (int l = 0; l < layers.Length; l++)
            {
                Assert.That(present[l, (int)V2SizeClass.Huge], Is.False, layers[l].Name);
            }
        }

        [Test]
        public void World_KeepsExactly100kIds_TheSameComposition_AndEveryRare()
        {
            var f = Build(9UL, out var specs);
            Assert.That(f.Count, Is.EqualTo(100000));
            var bySize = new int[4];
            int rares = 0;
            for (int id = 0; id < f.Count; id++)
            {
                bySize[(int)specs[id].Size]++;
                if (specs[id].Rare != V2Rare.None)
                {
                    rares++;
                }
            }

            CollectionAssert.AreEqual(V2WorldConfig.Default(9UL).CountBySize(), bySize);
            Assert.That(rares, Is.EqualTo(750));
            // one object per cell: no two IDs share a position, nothing overlaps
            var seen = new HashSet<(float, float, float)>();
            for (int id = 0; id < f.Count; id++)
            {
                Assert.That(seen.Add((f.X[id], f.Y[id], f.Z[id])), Is.True, "duplicate position for id " + id);
            }

            Assert.That(V2DensityMetrics.Measure(f, specs).OverlapPairs, Is.EqualTo(0));
        }

        [Test]
        public void PreciousComponents_AreNeverInTheStartOrSecondLayer()
        {
            foreach (ulong seed in Seeds)
            {
                var f = Build(seed, out var specs);
                int n = 0;
                for (int id = 0; id < f.Count; id++)
                {
                    if (specs[id].Rare == V2Rare.PreciousComponent)
                    {
                        n++;
                        Assert.That(f.LayerOf[id], Is.GreaterThanOrEqualTo(2), "seed " + seed + ": a 15,000-credit find right at the start");
                    }
                }

                Assert.That(n, Is.EqualTo(8), "every precious component is still in the world");
            }
        }

        [Test]
        public void Layers_AreDeterministicPerSeed_AndDifferAcrossSeeds()
        {
            var a = Build(41UL, out _);
            var b = Build(41UL, out _);
            CollectionAssert.AreEqual(a.X, b.X);
            CollectionAssert.AreEqual(a.Y, b.Y);
            CollectionAssert.AreEqual(a.Z, b.Z);
            CollectionAssert.AreEqual(a.LayerOf, b.LayerOf);
            var c = Build(42UL, out _);
            Assert.That(c.X, Is.Not.EqualTo(a.X));
        }

        [Test]
        public void NoDebris_InsideTheShip_TheFurnace_OrTheAirlock()
        {
            // the hull, the furnace and the airlock all lie inside the clear zone; every object (centre + radius) stays outside it
            foreach (ulong seed in Seeds)
            {
                var f = Build(seed, out _);
                var c = f.Config;
                double furnace = Math.Sqrt(c.FurnaceX * c.FurnaceX + c.FurnaceY * c.FurnaceY + c.FurnaceZ * c.FurnaceZ);
                Assert.That(furnace + 3.0, Is.LessThan(c.ClearRadiusM));
                for (int id = 0; id < f.Count; id++)
                {
                    Assert.That(f.DistanceFromShip(id) - f.Radius[id], Is.GreaterThan(c.HullRadiusM + 5f), "id " + id);
                    Assert.That(f.DistanceFromShip(id), Is.GreaterThanOrEqualTo(c.ClearRadiusM));
                }
            }
        }

        [Test]
        public void StartLayer_PaysForTheFirstPurchases_AndTheFirstMassTool()
        {
            // the hands alone, in the start layer alone, must be able to pay for the first upgrades and the gravity collector with room to spare
            var catalog = V2ShopCatalog.CreateDefault();
            long device = catalog.Find("gravity").Prices[0];
            long cheapest = long.MaxValue;
            foreach (var it in catalog.Items)
            {
                if (it.Prices.Length > 0 && it.Prices[0] < cheapest)
                {
                    cheapest = it.Prices[0];
                }
            }

            foreach (ulong seed in Seeds)
            {
                var f = Build(seed, out var specs);
                long cents = 0;
                for (int id = 0; id < f.Count; id++)
                {
                    if (f.LayerOf[id] == 0)
                    {
                        cents += specs[id].BaseCreditsCents; // furnace yield x1, no rare bonus
                    }
                }

                long credits = cents / 100;
                Assert.That(credits, Is.GreaterThan(3 * (device + 4 * cheapest)),
                    "seed " + seed + ": " + credits + " cr in the start layer vs the gravity collector " + device + " + four first upgrades");
            }
        }

        [Test]
        public void NoSoftlock_ReasonablePlayersReachTheMassTools_OnTheLayeredField()
        {
            foreach (var s in new[] { V2SimStrategy.Normal, V2SimStrategy.Suboptimal, V2SimStrategy.Novice })
            {
                for (ulong seed = 60; seed < 63; seed++)
                {
                    var c = V2SimConfig.For(s);
                    // V2.4: the net is the second device; the random buyer reached it after 81-178 minutes in the study, the cheapest-first
                    // novice after 154-166: later than the plan, but never stuck
                    c.MaxHours = s == V2SimStrategy.Normal ? 2.5 : 4.0;
                    var r = V2EconomySim.Run(V2ShopCatalog.CreateDefault(), s, seed, c);
                    Assert.That(r.DeadEnd, Is.False, s + " seed " + seed + ": " + r.DeadEndReason);
                    Assert.That(r.GravityMinutes, Is.GreaterThan(0), s + " seed " + seed + " never afforded the gravity collector");
                    Assert.That(r.NetMinutes, Is.GreaterThan(0), s + " seed " + seed + " never afforded the net");
                }
            }
        }

        [Test]
        public void Validate_RejectsBadLayers()
        {
            var c = V2FieldConfig.Default();
            c.Layers = new[] { new V2SizeLayer("start", 20f, 0.5, 0.2, 0, 0), new V2SizeLayer("outer", float.MaxValue, 0, 0, 0, 0) };
            Assert.That(c.Validate(100000), Is.Not.Empty, "shares that do not add up to 1");
            c.Layers = new[] { new V2SizeLayer("a", 30f, 1, 0, 0, 0), new V2SizeLayer("b", 20f, 1, 0, 0, 0), new V2SizeLayer("outer", float.MaxValue, 0, 0, 0, 0) };
            Assert.That(c.Validate(100000), Is.Not.Empty, "layers that do not grow outwards");
            c = V2FieldConfig.For(3);
            Assert.That(c.Validate(100000), Is.Not.Empty, "unknown layout version");
        }
    }
}
