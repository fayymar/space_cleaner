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

        /// <summary>A small field around the ship (the ship at the centre, a clear zone around it).</summary>
        private static V2FieldConfig SmallField() => new V2FieldConfig { LengthM = 90f, WidthM = 90f, HeightM = 50f, ClearRadiusM = 25f };

        private static void Buy(V2Game g, string id, int times = 1)
        {
            for (int i = 0; i < times; i++)
            {
                Assert.That(g.TryBuy(id), Is.EqualTo(V2PurchaseResult.Ok), id);
            }
        }

        private static void Fund(V2Game g, bool heavy = true)
        {
            g.Wallet.TryAdd(5_000_000_000_00L);
            Buy(g, "collector_count", 2);
            Buy(g, "collector_power");
            Buy(g, "collector_radius", 5);
            if (heavy)
            {
                Buy(g, "heavy_count");
                Buy(g, "heavy_power");
                Buy(g, "heavy_radius", 4);
            }
        }

        private static double D0(V2FieldLayout f, int id) => System.Math.Sqrt((double)f.X[id] * f.X[id] + f.Y[id] * f.Y[id] + f.Z[id] * f.Z[id]);

        [Test]
        public void Fleet_ClearsTheWholeField_PaysExactlyOnce_AndNeverSharesAPiece()
        {
            var g = new V2Game(SmallWorld(31UL));
            var field = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            field.BindLedger(g.Ledger);
            Fund(g);
            var fleet = new V2DroneFleet(g, field);
            double t = 0;
            const double dt = 0.5;
            long fuelBefore = g.Tank.ContentMilli;
            int pieces = g.Ledger.PieceCount;
            while (g.Endgame.State != V2EndState.Ready && t < 8 * 3600)
            {
                fleet.Tick(dt);
                g.Advance(dt);
                t += dt;
                if (((int)(t / dt)) % 40 == 0)
                {
                    var held = new List<int>();
                    foreach (var d in fleet.All)
                    {
                        held.AddRange(d.Load);
                    }

                    Assert.That(held.Distinct().Count(), Is.EqualTo(held.Count), "a piece was carried by two drones");
                }
            }

            Assert.That(g.Endgame.State, Is.EqualTo(V2EndState.Ready), "fleet finished within 8 simulated hours (t=" + t + ")");
            Assert.That(g.Ledger.BurnedOriginals, Is.EqualTo(3000));
            Assert.That(g.Ledger.UnburnedPieces(), Is.EqualTo(0));
            Assert.That(g.Ledger.PieceCount, Is.EqualTo(pieces), "V2.2: nothing is ever cut, no piece is created");
            Assert.That(fleet.Captured[(int)V2DroneKind.Heavy], Is.EqualTo(g.Specs.Count(s => s.Size >= V2SizeClass.Large)),
                "the heavy collectors took every large and huge object whole");

            // exactly once: the wallet received every object's credits and every rare bonus once (no cuts: no rounding loss)
            long expectedBase = g.Specs.Sum(s => s.BaseCreditsCents);
            long expectedRare = g.Specs.Where(s => s.Rare != V2Rare.None).Sum(s => g.World.RareDef(s.Rare).BonusCents);
            long earned = g.Wallet.TotalEarnedCents - 5_000_000_000_00L - g.OverflowCreditsCents;
            Assert.That(earned, Is.EqualTo(expectedBase + expectedRare));
            Assert.That(g.AutomatedOriginalsBurned, Is.EqualTo(3000), "sequential attribution: every original was collected by automation");
            Assert.That(g.Tank.ContentMilli, Is.GreaterThan(fuelBefore), "the furnace filled the tank; drones spent nothing");
        }

        [Test]
        public void WithoutHeavyDrones_CollectorsLeaveLargeObjects_TheyAreNeverCut()
        {
            var g = new V2Game(SmallWorld(41UL));
            var field = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            field.BindLedger(g.Ledger);
            Fund(g, heavy: false);
            var fleet = new V2DroneFleet(g, field);
            for (int i = 0; i < 20000; i++)
            {
                fleet.Tick(0.5);
                g.Advance(0.5);
            }

            int large = g.Specs.Count(s => s.Size >= V2SizeClass.Large);
            Assert.That(g.Ledger.RemainingOriginals, Is.EqualTo(large), "only the large and huge objects are left");
            for (int id = 0; id < g.Ledger.OriginalCount; id++)
            {
                if (g.Specs[id].Size >= V2SizeClass.Large)
                {
                    Assert.That(g.Ledger.StateOf(id), Is.EqualTo(V2PieceState.InWorld), "untouched, whole");
                }
            }
        }

        [Test]
        public void Drones_NeverWaitAtTheFurnace_TheWholeHoldIsProcessedOnArrival()
        {
            var g = new V2Game(SmallWorld(35UL));
            var field = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            Fund(g);
            Buy(g, "collector_count", 8);
            Buy(g, "collector_capacity", 5);
            var fleet = new V2DroneFleet(g, field);
            int delivering = 0;
            long burnedBefore = 0;
            for (int step = 0; step < 40000 && g.Endgame.State != V2EndState.Ready; step++)
            {
                fleet.Tick(0.5);
                g.Advance(0.5);
                foreach (var d in fleet.All)
                {
                    if (d.State == V2DroneState.Delivering)
                    {
                        delivering++;
                    }
                }

                Assert.That(g.Ledger.BurnedOriginals, Is.GreaterThanOrEqualTo(burnedBefore));
                burnedBefore = g.Ledger.BurnedOriginals;
            }

            Assert.That(delivering, Is.EqualTo(0), "Delivering is resolved inside the same tick: no drone ever stays at the furnace");
            Assert.That(fleet.PiecesDelivered, Is.GreaterThan(0));
            Assert.That(g.Ledger.UnburnedPieces(), Is.EqualTo(0), "everything collected; nothing lost or stuck");
        }

        [Test]
        public void Drones_FlyAroundTheHull_NeverThroughIt()
        {
            var g = new V2Game(SmallWorld(44UL));
            var field = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            Fund(g);
            Buy(g, "collector_count", 4);
            var fleet = new V2DroneFleet(g, field);
            float hull = field.Config.HullRadiusM;
            double closest = double.MaxValue;
            for (int step = 0; step < 6000; step++)
            {
                fleet.Tick(0.25);
                g.Advance(0.25);
                foreach (var d in fleet.All)
                {
                    closest = System.Math.Min(closest, System.Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z));
                }
            }

            Assert.That(closest, Is.GreaterThanOrEqualTo(hull - 0.5), "a drone entered the hull sphere (closest " + closest + " m)");
        }

        [Test]
        public void IdleDrones_BackOffWhenNothingIsInRange()
        {
            var g = new V2Game(SmallWorld(36UL, 1500));
            var f = V2FieldLayout.Build(g.World, g.Specs, new V2FieldConfig { LengthM = 300f, WidthM = 60f, HeightM = 40f, ClearRadiusM = 25f });
            g.Wallet.TryAdd(10_000_000_00L);
            g.TryBuy("collector_count");
            var fleet = new V2DroneFleet(g, f);
            // burn everything within the start radius by hand: afterwards the drone finds nothing
            double r = g.Stats[V2Stat.CollectorRadiusM];
            for (int id = 0; id < g.Ledger.OriginalCount; id++)
            {
                if (D0(f, id) <= r + 1)
                {
                    g.Ledger.TryPickUp(id, 1);
                    g.Deliver(id, 1);
                }
            }

            for (int i = 0; i < 600; i++)
            {
                fleet.Tick(1.0 / 60.0); // ten seconds at 60 FPS
            }

            Assert.That(fleet.Searches, Is.LessThan(40), "an idle drone searches about once per 0.75 s, not every frame (" + fleet.Searches + ")");
            Assert.That(fleet.EmptySearches, Is.EqualTo(fleet.Searches));
        }

        [Test]
        public void Buoys_PullOnlyMetalSmallAndMedium_WithinRadius_AndTransportersEmptyThem()
        {
            var g = new V2Game(SmallWorld(37UL));
            var f = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            g.Wallet.TryAdd(10_000_000_00L);
            Assert.That(g.TryBuy("buoy_count"), Is.EqualTo(V2PurchaseResult.Ok));
            var buoys = new V2BuoyField(g, f);
            Assert.That(buoys.Unplaced, Is.EqualTo(1));
            var b = buoys.Place(38f, 0f, 0f);
            Assert.That(b, Is.Not.Null);
            Assert.That(buoys.Place(10f, 0f, 0f), Is.Null, "only owned buoys can be placed");
            var captured = new List<int>();
            for (int i = 0; i < 1200; i++)
            {
                buoys.Tick(0.1, captured);
            }

            Assert.That(b.Hold.Count, Is.GreaterThan(0));
            Assert.That(b.Count, Is.LessThanOrEqualTo(buoys.Capacity));
            foreach (int p in b.Hold)
            {
                Assert.That(g.Ledger.StateOf(p), Is.EqualTo(V2PieceState.InContainer));
                Assert.That(g.Ledger.IsMetal(p), Is.True, "buoys pull metal only");
                Assert.That(g.Ledger.SizeOf(p), Is.LessThanOrEqualTo(V2SizeClass.Medium));
                double dx = f.X[p] - 38f, dy = f.Y[p], dz = f.Z[p];
                Assert.That(System.Math.Sqrt(dx * dx + dy * dy + dz * dz), Is.LessThanOrEqualTo(buoys.RadiusM + 0.01));
                Assert.That(g.Ledger.CollectedBy(p), Is.EqualTo(V2Collector.Automation));
            }

            Assert.That(g.Ledger.BurnedOriginals, Is.EqualTo(0), "buoys never burn anything themselves");
            int held = b.Hold.Count;
            Assert.That(g.TryBuy("transporter_count"), Is.EqualTo(V2PurchaseResult.Ok));
            var fleet = new V2DroneFleet(g, f, buoys);
            for (int i = 0; i < 2000 && (b.Hold.Count > 0 || fleet.Transporters.Any(t => t.Load.Count > 0)); i++)
            {
                fleet.Tick(0.5);
                g.Advance(0.5);
            }

            Assert.That(fleet.PiecesFromBuoys, Is.GreaterThanOrEqualTo(held));
            Assert.That(g.Ledger.BurnedOriginals, Is.GreaterThanOrEqualTo(held), "emptied pieces were processed by the furnace");
            Assert.That(g.AutomatedOriginalsBurned, Is.EqualTo(g.Ledger.BurnedOriginals), "a buoy's catch counts as automation, once");
        }

        [Test]
        public void Buoys_PlayerTakesUpToFreePieces_NothingLost_AndPlacementsRoundTrip()
        {
            var g = new V2Game(SmallWorld(38UL));
            var f = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            g.Wallet.TryAdd(10_000_000_00L);
            g.TryBuy("buoy_count");
            g.TryBuy("buoy_count");
            var buoys = new V2BuoyField(g, f);
            var b = buoys.Place(36f, 5f, -5f);
            for (int i = 0; i < 900; i++)
            {
                buoys.Tick(0.1);
            }

            int before = b.Hold.Count;
            Assert.That(before, Is.GreaterThan(4));
            var into = new List<int>();
            int moved = buoys.TakeFrom(b, 1, 3, into);
            Assert.That(moved, Is.EqualTo(3), "pieces, not litres: exactly the free room of 3");
            Assert.That(b.Hold.Count + moved, Is.EqualTo(before));
            foreach (int p in into)
            {
                Assert.That(g.Ledger.StateOf(p), Is.EqualTo(V2PieceState.Carried));
                Assert.That(g.Ledger.OwnerOf(p), Is.EqualTo(1));
            }

            var placements = buoys.ExportPlacements();
            var again = new V2BuoyField(g, f);
            again.ImportPlacements(placements);
            Assert.That(again.Find(1).Placed, Is.True);
            Assert.That(again.Find(1).X, Is.EqualTo(36f));
            Assert.That(again.Unplaced, Is.EqualTo(1));
            again.RebuildFromLedger();
            Assert.That(again.Find(1).Count, Is.EqualTo(b.Count), "the hold is rebuilt from the ledger after a load");
        }

        [Test]
        public void Collectors_UseAnAnchoredContainer_TransportersEmptyItIntoTheFurnace_NoCycles()
        {
            var g = new V2Game(SmallWorld(45UL));
            var f = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            f.BindLedger(g.Ledger);
            Fund(g);
            Buy(g, "container_count");
            Buy(g, "transporter_count");
            var containers = new V2ContainerField(g);
            var c = containers.Find(1);
            Assert.That(c.Mode, Is.EqualTo(V2ContainerMode.Parked), "a bought container starts parked at the furnace");
            containers.SetPosition(c, -38f, 0f, 0f); // on the far side of the ship from the furnace
            containers.SetMode(c, V2ContainerMode.Anchored);
            var fleet = new V2DroneFleet(g, f, null, containers);
            for (int step = 0; step < 60000 && g.Endgame.State != V2EndState.Ready; step++)
            {
                fleet.Tick(0.5);
                g.Advance(0.5);
                Assert.That(c.Count, Is.LessThanOrEqualTo(containers.Capacity));
            }

            Assert.That(g.Endgame.State, Is.EqualTo(V2EndState.Ready), "everything reached the furnace, also the last leftovers in the container");
            Assert.That(fleet.PiecesIntoContainers, Is.GreaterThan(0), "collectors unloaded into the closer container");
            Assert.That(fleet.PiecesFromContainers, Is.EqualTo(fleet.PiecesIntoContainers), "transporters carried exactly what was stored, to the furnace only");
            Assert.That(c.Count, Is.EqualTo(0));
        }

        [Test]
        public void Collectors_NeverTakeAnythingBeyondTheirSearchRadius()
        {
            var g = new V2Game(SmallWorld(34UL, 1500));
            var f = V2FieldLayout.Build(g.World, g.Specs, new V2FieldConfig { LengthM = 260f, WidthM = 60f, HeightM = 40f, ClearRadiusM = 25f });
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
                    Assert.That(D0(f, id), Is.LessThanOrEqualTo(radius + 0.01), "piece " + id);
                    Assert.That(g.Specs[id].Size, Is.EqualTo(V2SizeClass.Small), "without the grip upgrade collectors take small objects only");
                }
            }
        }

        [Test]
        public void Fleet_IsDeterministic()
        {
            double Run()
            {
                var g = new V2Game(SmallWorld(32UL, 1500));
                var f = V2FieldLayout.Build(g.World, g.Specs, new V2FieldConfig { LengthM = 70f, WidthM = 70f, HeightM = 40f, ClearRadiusM = 22f });
                Fund(g);
                var fleet = new V2DroneFleet(g, f);
                double t = 0;
                while (g.Endgame.State != V2EndState.Ready && t < 30000)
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
            var f = V2FieldLayout.Build(g.World, g.Specs, new V2FieldConfig { LengthM = 70f, WidthM = 70f, HeightM = 40f, ClearRadiusM = 22f });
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
            Assert.That(fleet.HeavyCount, Is.EqualTo(0));
        }

        [Test]
        public void Save_KeepsDroneCargoContainerAndBuoyHolds_NothingReturnsToTheField_NothingDuplicated()
        {
            // a full default world: a save always restores the default world of its seed
            var g = new V2Game(V2WorldConfig.Default(46UL));
            var f = V2FieldLayout.Build(g.World, g.Specs, V2FieldConfig.Default());
            Fund(g);
            Buy(g, "container_count");
            Buy(g, "buoy_count");
            var containers = new V2ContainerField(g);
            var c = containers.Find(1);
            containers.SetPosition(c, -45f, 0f, 0f);
            containers.SetMode(c, V2ContainerMode.Anchored);
            var buoys = new V2BuoyField(g, f);
            buoys.Place(0f, 45f, 0f);
            var fleet = new V2DroneFleet(g, f, buoys, containers);
            for (int i = 0; i < 1200; i++)
            {
                buoys.Tick(0.5);
                fleet.Tick(0.5);
                g.Advance(0.5);
            }

            // the player holds two pieces as well
            int p1 = Enumerable.Range(0, g.Ledger.OriginalCount).First(id => g.Ledger.StateOf(id) == V2PieceState.InWorld);
            Assert.That(g.Ledger.TryPickUp(p1, 1), Is.True);
            var loads = fleet.All.ToDictionary(d => d.Owner, d => d.Load.OrderBy(x => x).ToArray());
            Assert.That(loads.Values.Sum(l => l.Length) + c.Count + buoys.Find(1).Count, Is.GreaterThan(0), "something is in flight");

            g.ContainerPlacements.AddRange(containers.ExportPlacements());
            g.BuoyPlacements.AddRange(buoys.ExportPlacements());
            g.DronePositions.AddRange(fleet.ExportPositions());
            var bytes = V2SaveCodec.Encode(g.CaptureSave());
            Assert.That(V2SaveCodec.TryDecode(bytes, out var data, out string err), Is.True, err);
            var r = V2Game.TryRestore(data, out string why);
            Assert.That(r, Is.Not.Null, why);
            var f2 = V2FieldLayout.Build(r.World, r.Specs, V2FieldConfig.Default());
            var containers2 = new V2ContainerField(r);
            containers2.ImportPlacements(r.ContainerPlacements);
            containers2.RebuildFromLedger();
            var buoys2 = new V2BuoyField(r, f2);
            buoys2.ImportPlacements(r.BuoyPlacements);
            buoys2.RebuildFromLedger();
            var fleet2 = new V2DroneFleet(r, f2, buoys2, containers2);
            fleet2.Restore(r.DronePositions);

            Assert.That(containers2.Find(1).Hold.OrderBy(x => x), Is.EqualTo(c.Hold.OrderBy(x => x)), "container hold kept");
            Assert.That(containers2.Find(1).Mode, Is.EqualTo(V2ContainerMode.Anchored));
            Assert.That(buoys2.Find(1).Hold.OrderBy(x => x), Is.EqualTo(buoys.Find(1).Hold.OrderBy(x => x)), "buoy hold kept");
            foreach (var d in fleet2.All)
            {
                Assert.That(d.Load.OrderBy(x => x).ToArray(), Is.EqualTo(loads[d.Owner]), "drone " + d.Owner + " keeps its cargo");
            }

            Assert.That(r.Ledger.StateOf(p1), Is.EqualTo(V2PieceState.Carried));
            Assert.That(r.Ledger.OwnerOf(p1), Is.EqualTo(1), "the player's piece is still in the backpack");
            for (int id = 0; id < g.Ledger.OriginalCount; id++)
            {
                var before = g.Ledger.StateOf(id) == V2PieceState.Reserved ? V2PieceState.InWorld : g.Ledger.StateOf(id);
                Assert.That(r.Ledger.StateOf(id), Is.EqualTo(before), "piece " + id + " (reservations are released, nothing else changes)");
            }
        }
    }
}
