using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// M14.1 start-zone density experiment (A–D). Exact geometry of the generated fields plus a simple player model
    /// (greedy "nearest piece next", flight 6 m/s, 1.0 s per pickup, back to the capsule when the hold is full,
    /// 4 s to burn the hold, 45 s for a shop visit). The model is not a playtest: it compares the presets with each
    /// other on the same assumptions. Results feed docs/START_ZONE_DENSITY_TEST.md.
    /// </summary>
    public sealed class StartZoneDensityTests
    {
        private const double Speed = 6.0, Pickup = 1.0, Burn = 4.0, ShopVisit = 45.0;

        [Test]
        public void Presets_AreValid_KeepTheFieldSizeAndWrecks_AndDefaultIsA()
        {
            var a = GameBalance.CreatePrototypeDefaults();
            Assert.That(a.DebrisCount, Is.EqualTo(300), "the default stays preset A until the owner decides");
            foreach (char p in StartZonePresets.All)
            {
                var b = StartZonePresets.Apply(a, p);
                Assert.That(b.Validate(), Is.Empty, p.ToString());
                Assert.That(b.DebrisCount, Is.EqualTo(StartZonePresets.PiecesOf(p)));
                Assert.That(b.Field.OuterRadius, Is.EqualTo(a.Field.OuterRadius), "the start zone does not grow");
                var s = GameSession.CreateNew(b);
                Assert.That(s.Wrecks.Count(w => w.SectorIndex == 0), Is.EqualTo(10), "the 10 wrecks stay");
                foreach (var spawn in s.Spawns.Take(s.SmallDebrisCount))
                {
                    Assert.That(spawn.Position.Magnitude, Is.GreaterThanOrEqualTo(b.Field.SafeRadius - 1e-3f), "the capsule's safe zone stays free");
                }
            }

            // preset A is exactly the shipped field (same ids, positions and units)
            var sa = GameSession.CreateNew(StartZonePresets.Apply(a, 'A'));
            var s0 = GameSession.CreateNew(a);
            for (int id = 0; id < s0.SmallDebrisCount; id++)
            {
                Assert.That(sa.Spawns[id].Position, Is.EqualTo(s0.Spawns[id].Position));
                Assert.That(sa.Spawns[id].Units, Is.EqualTo(s0.Spawns[id].Units));
            }
        }

        [Test]
        public void Presets_Report()
        {
            var baseline = GameBalance.CreatePrototypeDefaults();
            TestContext.WriteLine("| Preset | Pieces | Small units | Base hold | Within 15 m | Within 25 m | Mean NN, m | Pieces/min | Returns/min | First 20 cr, s | Magnet, s | Cutter, s |");
            foreach (char p in StartZonePresets.All)
            {
                var b = StartZonePresets.Apply(baseline, p);
                var s = GameSession.CreateNew(b);
                var pieces = s.Spawns.Take(s.SmallDebrisCount).ToList();
                long units = pieces.Sum(x => x.Units);
                int near15 = pieces.Count(x => x.Position.Magnitude <= 15f);
                int near25 = pieces.Count(x => x.Position.Magnitude <= 25f);
                double nn = pieces.Average(x => pieces.Where(y => y.Id != x.Id).Min(y => (y.Position - x.Position).Magnitude));
                var r = Simulate(b, pieces, 600);
                long magnet = b.FindUpgrade("magnet_1").CostCredits, cutter = b.FindUpgrade("cutter_1").CostCredits;
                TestContext.WriteLine($"| {p} | {pieces.Count} | {units} | {b.InventoryBaseCapacityUnits} | {near15} | {near25} | {nn:0.0} | {r.PiecesPerMinute:0.0} | {r.ReturnsPerMinute:0.00} | {r.TimeTo(20):0} | {r.TimeTo(magnet):0} | {r.TimeTo(magnet + cutter, ShopVisit):0} |");

                Assert.That(units, Is.GreaterThanOrEqualTo(pieces.Count), "a piece weighs at least one unit");
                if (p != 'A')
                {
                    Assert.That(near15, Is.GreaterThan(0), "something to collect right outside the capsule");
                }
            }
        }

        private sealed class Run
        {
            public readonly List<(double t, long credits)> Credits = new List<(double, long)>();
            public double PiecesPerMinute, ReturnsPerMinute;

            /// <summary>Seconds until the credits reach a sum (+ extra seconds, e.g. a shop visit), or NaN.</summary>
            public double TimeTo(long credits, double extra = 0)
            {
                foreach (var (t, c) in Credits)
                {
                    if (c >= credits)
                    {
                        return t + extra;
                    }
                }

                return double.NaN;
            }
        }

        /// <summary>Greedy nearest-first collection by hand from the capsule for <paramref name="seconds"/>.</summary>
        private static Run Simulate(GameBalance b, List<DebrisSpawn> pieces, double seconds)
        {
            var left = new List<DebrisSpawn>(pieces);
            var run = new Run();
            double t = 0;
            long credits = 0, hold = 0;
            int collected = 0, returns = 0;
            var pos = Float3.Zero;
            while (t < seconds && left.Count > 0)
            {
                int best = 0;
                float bestD = float.MaxValue;
                for (int i = 0; i < left.Count; i++)
                {
                    float d = (left[i].Position - pos).Magnitude;
                    if (d < bestD && hold + left[i].Units <= b.InventoryBaseCapacityUnits)
                    {
                        bestD = d;
                        best = i;
                    }
                }

                if (bestD == float.MaxValue)
                {
                    // full: back to the capsule, burn, out again
                    t += pos.Magnitude / Speed + Burn;
                    credits += hold * b.CreditsPerUnit;
                    hold = 0;
                    pos = Float3.Zero;
                    returns++;
                    run.Credits.Add((t, credits));
                    continue;
                }

                t += bestD / Speed + Pickup;
                pos = left[best].Position;
                hold += left[best].Units;
                left.RemoveAt(best);
                collected++;
            }

            run.PiecesPerMinute = collected / (t / 60.0);
            run.ReturnsPerMinute = returns / (t / 60.0);
            return run;
        }
    }
}
