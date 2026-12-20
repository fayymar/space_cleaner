using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    public sealed class V2DroneTests
    {
        private static V2WorldConfig SmallWorld(ulong seed, int total = 3000)
        {
            var w = V2WorldConfig.Default(seed, 10);
            var def = V2WorldConfig.DefaultCategories();
            long sum = def.Sum(c => (long)c.Count);
            int assigned = 0;
            for (int i = 0; i < def.Count; i++)
            {
                def[i].Count = i == def.Count - 1 ? total - assigned : (int)(def[i].Count * (long)total / sum);
                if (def[i].Count < 1)
                {
                    def[i].Count = 1;
                }

                assigned += def[i].Count;
            }

            w.Categories = def;
            w.TotalCount = total;
            return w;
        }

        private static V2FieldConfig SmallField() => new V2FieldConfig { LengthM = 90f, WidthM = 50f, HeightM = 50f };

        private static void Fund(V2Game g)
        {
            g.Wallet.TryAdd(50_000_000_00L);
            var buy = new List<string> { "collector_count", "collector_count", "transporter_count", "dismantler_count" };
            for (int i = 0; i < 6; i++)
            {
                buy.Add("collector_radius");
                buy.Add("dismantler_radius");
            }

            foreach (var id in buy)
            {
                Assert.That(g.TryBuy(id), Is.EqualTo(V2PurchaseResult.Ok), id);
            }
        }

        [Test]
        public void Fleet_ClearsTheWholeField_PaysExactlyOnce_AndNeverSharesAPiece()
        {
            var g = new V2Game(SmallWorld(31UL));
            var field = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            Fund(g);
            var fleet = new V2DroneFleet(g, field);
            double t = 0;
            const double dt = 0.5;
            long fuelBefore = g.Tank.ContentMilli;
            while (g.Endgame.State != V2EndState.Ready && t < 6 * 3600)
            {
                fleet.Tick(dt);
                g.Advance(dt);
                t += dt;
                if (((int)(t / dt)) % 40 == 0)
                {
                    var held = new List<int>();
                    foreach (var d in fleet.Collectors.Concat(fleet.Transporters))
                    {
                        held.AddRange(d.Load);
                    }

                    Assert.That(held.Distinct().Count(), Is.EqualTo(held.Count), "a piece was carried by two drones");
                }
            }

            Assert.That(g.Endgame.State, Is.EqualTo(V2EndState.Ready), "fleet finished within 6 simulated hours (t=" + t + ")");
            Assert.That(g.Ledger.BurnedOriginals, Is.EqualTo(3000));
            Assert.That(g.Ledger.UnburnedPieces(), Is.EqualTo(0));
            Assert.That(fleet.PiecesCut, Is.GreaterThan(0), "big pieces needed the dismantler");
            Assert.That(fleet.DepotCount, Is.EqualTo(1));

            // Exactly-once: the wallet received every piece's credits (apportioned parts lose at most 1 cent each) and every rare bonus once.
            long expectedBase = g.Specs.Sum(s => s.BaseCreditsCents);
            long expectedRare = g.Specs.Where(s => s.Rare != V2Rare.None).Sum(s => g.World.RareDef(s.Rare).BonusCents);
            long earned = g.Wallet.TotalEarnedCents - 50_000_000_00L;
            Assert.That(earned, Is.LessThanOrEqualTo(expectedBase + expectedRare));
            Assert.That(earned, Is.GreaterThanOrEqualTo(expectedBase + expectedRare - g.Ledger.PartsBurned));
            Assert.That(g.Ledger.BurnedOriginals, Is.EqualTo(g.Specs.Length));
            Assert.That(g.Tank.ContentMilli, Is.GreaterThan(fuelBefore), "the furnace filled the tank; drones spent nothing");
        }

        [Test]
        public void Collectors_NeverTakeAnythingBeyondTheirSearchRadius()
        {
            var g = new V2Game(SmallWorld(34UL, 1500));
            var f = V2FieldLayout.Build(g.World, g.Specs, new V2FieldConfig { LengthM = 200f, WidthM = 40f, HeightM = 40f });
            g.Wallet.TryAdd(10_000_000_00L);
            g.TryBuy("collector_count");
            var fleet = new V2DroneFleet(g, f);
            double radius = g.Stats[V2Stat.CollectorRadiusM];
            for (int i = 0; i < 4000; i++)
            {
                fleet.Tick(0.5);
                g.Advance(0.5);
            }

            Assert.That(g.Ledger.BurnedOriginals, Is.GreaterThan(0));
            for (int id = 0; id < g.Ledger.OriginalCount; id++)
            {
                if (g.Ledger.StateOf(id) == V2PieceState.Burned)
                {
                    double d = System.Math.Sqrt((double)f.X[id] * f.X[id] + f.Y[id] * f.Y[id] + f.Z[id] * f.Z[id]);
                    Assert.That(d, Is.LessThanOrEqualTo(radius + 0.01), "piece " + id);
                }
            }
        }

        [Test]
        public void Fleet_IsDeterministic()
        {
            double Run()
            {
                var g = new V2Game(SmallWorld(32UL, 1500));
                var f = V2FieldLayout.Build(g.World, g.Specs, new V2FieldConfig { LengthM = 70f, WidthM = 40f, HeightM = 40f });
                Fund(g);
                var fleet = new V2DroneFleet(g, f);
                double t = 0;
                while (g.Endgame.State != V2EndState.Ready && t < 20000)
                {
                    fleet.Tick(0.5);
                    g.Advance(0.5);
                    t += 0.5;
                }

                return t * 1000 + g.Wallet.TotalEarnedCents;
            }

            Assert.That(Run(), Is.EqualTo(Run()));
        }

        [Test]
        public void Upgrades_ApplyToEveryDroneOfTheType_AndFleetGrowsWithPurchases()
        {
            var g = new V2Game(SmallWorld(33UL, 1200));
            var f = V2FieldLayout.Build(g.World, g.Specs, new V2FieldConfig { LengthM = 60f, WidthM = 40f, HeightM = 40f });
            g.Wallet.TryAdd(10_000_000_00L);
            var fleet = new V2DroneFleet(g, f);
            fleet.Tick(0.1);
            Assert.That(fleet.CollectorCount, Is.EqualTo(0));
            g.TryBuy("collector_count");
            g.TryBuy("collector_count");
            fleet.Tick(0.1);
            Assert.That(fleet.CollectorCount, Is.EqualTo(2));
            double speedBefore = g.Stats[V2Stat.CollectorSpeedMps];
            Assert.That(g.TryBuy("collector_speed"), Is.EqualTo(V2PurchaseResult.Ok));
            Assert.That(g.Stats[V2Stat.CollectorSpeedMps], Is.GreaterThan(speedBefore), "one stat block feeds all drones of the type");
            g.TryBuy("collector_count");
            fleet.Tick(0.1);
            Assert.That(fleet.CollectorCount, Is.EqualTo(3));
            Assert.That(fleet.TransporterCount, Is.EqualTo(0));
        }
    }
}
