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

        private static void Fund(V2Game g, bool large = true)
        {
            g.FreeDroneCharge = true; // these tests are about the fleet, not about its charge
            g.Wallet.TryAdd(5_000_000_000_00L);
            Buy(g, "collector_count", 2);
            Buy(g, "collector_power", large ? g.Catalog.Find("collector_power").MaxLevel : 1);
            Buy(g, "collector_radius", 5);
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
            Assert.That(fleet.Captured[(int)V2DroneKind.Collector], Is.EqualTo(3000), "V2.4: the full grip upgrade takes the large objects too, whole");

            // exactly once: the wallet received every object's credits and every rare bonus once (no cuts: no rounding loss)
            long expectedBase = g.Specs.Sum(s => s.BaseCreditsCents);
            long expectedRare = g.Specs.Where(s => s.Rare != V2Rare.None).Sum(s => g.World.RareDef(s.Rare).BonusCents);
            long earned = g.Wallet.TotalEarnedCents - 5_000_000_000_00L - g.OverflowCreditsCents;
            Assert.That(earned, Is.EqualTo(expectedBase + expectedRare));
            Assert.That(g.AutomatedOriginalsBurned, Is.EqualTo(3000), "sequential attribution: every original was collected by automation");
            Assert.That(g.Tank.ContentMilli, Is.GreaterThan(fuelBefore), "the furnace filled the tank; drones spent nothing");
        }

        /// <summary>A charged fleet with a store it can empty quickly; the player's work is given through AddDroneCharge.</summary>
        private static V2DroneFleet ChargedFleet(out V2Game g, out V2FieldLayout field)
        {
            g = new V2Game(SmallWorld(53UL));
            field = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            field.BindLedger(g.Ledger);
            g.Wallet.TryAdd(5_000_000_000_00L);
            Assert.That(g.DroneChargeCapacity, Is.EqualTo(0));
            g.AddDroneCharge(V2Tool.Net, 50);
            Assert.That(g.DroneCharge, Is.EqualTo(0), "no drones, nothing to charge");
            Buy(g, "collector_count");
            return new V2DroneFleet(g, field);
        }

        private static void Run(V2Game g, V2DroneFleet fleet, double seconds)
        {
            for (double t = 0; t < seconds; t += 0.5)
            {
                fleet.Tick(0.5);
                g.Advance(0.5);
            }
        }

        [Test]
        public void Charge_FirstDroneComesCharged_StopsWhenItIsUsedUp_AndToolsStartItAgain()
        {
            var fleet = ChargedFleet(out var g, out _);
            double full = g.DroneChargeCapacity;
            Assert.That(full, Is.GreaterThan(0));
            Assert.That(g.DroneCharge, Is.EqualTo(full));
            Run(g, fleet, 3600);
            Assert.That(fleet.PiecesDelivered, Is.EqualTo((long)full), "one object per unit, all of them delivered");
            Assert.That(g.DronesCharged, Is.False);
            long searches = fleet.Searches;
            Run(g, fleet, 3600);
            Assert.That(fleet.PiecesDelivered, Is.EqualTo((long)full), "an hour without the player adds nothing");
            Assert.That(fleet.Searches, Is.EqualTo(searches), "and costs no searches");
            g.AddDroneCharge(V2Tool.Net, 4);
            Run(g, fleet, 600);
            Assert.That(fleet.PiecesDelivered, Is.EqualTo((long)full + 12), "four objects by the net: twelve by the drone");
        }

        [Test]
        public void Charge_StrongerToolsGiveMore_AndTheStoreIsLimited()
        {
            for (int t = 1; t < V2ToolRules.ToolCount; t++)
            {
                Assert.That(V2CatalogData.DroneChargePerPiece[t], Is.GreaterThan(V2CatalogData.DroneChargePerPiece[t - 1]), ((V2Tool)t).ToString());
            }

            Assert.That(V2CatalogData.DroneChargePerPiece.Length, Is.EqualTo(V2ToolRules.ToolCount));
            ChargedFleet(out var g, out _);
            g.AddDroneCharge(V2Tool.Relay, 100_000);
            Assert.That(g.DroneCharge, Is.EqualTo(g.DroneChargeCapacity));
            double one = g.DroneChargeCapacity;
            Buy(g, "collector_count");
            Assert.That(g.DroneChargeCapacity, Is.GreaterThan(one), "a bigger fleet keeps more");
            Assert.That(g.DroneCharge, Is.EqualTo(one), "the second drone brings no charge of its own");
        }

        [Test]
        public void Charge_EmptyingThePlayersContainerIsFree()
        {
            ChargedFleet(out var g, out var field);
            g.AddDroneCharge(V2Tool.Hands, 1);
            Buy(g, "container_count");
            var containers = new V2ContainerField(g);
            var fleet = new V2DroneFleet(g, field, containers);
            Run(g, fleet, 3600); // uses the charge up
            long before = fleet.PiecesDelivered;
            var c = containers.Find(1);
            FillByPlayer(g, containers, c, 50);
            containers.SetPosition(c, -38f, 0f, 0f);
            containers.SetMode(c, V2ContainerMode.Anchored);
            Run(g, fleet, 3600);
            Assert.That(c.Count, Is.EqualTo(0));
            Assert.That(fleet.PiecesDelivered, Is.EqualTo(before + 50));
        }

        [Test]
        public void Charge_IsSaved_AnOlderSaveStartsFull_AndBadValuesAreRefused()
        {
            var g = new V2Game(V2WorldConfig.Default(77UL));
            g.Wallet.TryAdd(5_000_000_000_00L);
            Buy(g, "collector_count", 3);
            double full = g.DroneChargeCapacity;
            var d = g.CaptureSave();
            d.DroneCharge = 17.5;
            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(d), out var read, out var error), Is.True, error);
            Assert.That(V2Game.TryRestore(read, out error).DroneCharge, Is.EqualTo(17.5), error);
            foreach (double bad in new[] { double.NaN, -5, double.NegativeInfinity })
            {
                d.DroneCharge = bad;
                Assert.That(V2Game.TryRestore(d, out error).DroneCharge, Is.EqualTo(0), error);
            }

            d.DroneCharge = 1e12;
            Assert.That(V2Game.TryRestore(d, out error).DroneCharge, Is.EqualTo(full), error);

            d.SchemaVersion = V2SaveData.Schema2005;
            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(d), out read, out error), Is.True, error);
            var old = V2Game.TryRestore(read, out error);
            Assert.That(old, Is.Not.Null, error);
            Assert.That(old.DroneCharge, Is.EqualTo(full), "a run from before the charge continues with a full store");
            Assert.That(old.JustMigrated, Is.False);
            Assert.That(old.Shop.LevelOf("collector_count"), Is.EqualTo(3));
        }

        [Test]
        public void Charge_AnIdlePlayersDronesStop_AndSkippingNewToolsIsNotTheFastWay()
        {
            SpaceCleaner.Core.V2.Sim.V2SimResult Play(SpaceCleaner.Core.V2.Sim.V2SimAfterDrones after)
            {
                var cfg = SpaceCleaner.Core.V2.Sim.V2SimConfig.For(SpaceCleaner.Core.V2.Sim.V2SimStrategy.Normal);
                cfg.AfterDrones = after;
                cfg.MaxHours = 16; // with three sectors a run without new tools takes about 12 h
                return SpaceCleaner.Core.V2.Sim.V2EconomySim.Run(V2ShopCatalog.CreateDefault(), SpaceCleaner.Core.V2.Sim.V2SimStrategy.Normal, 1000UL, cfg);
            }

            var plays = Play(SpaceCleaner.Core.V2.Sim.V2SimAfterDrones.PlaysOn);
            var noTools = Play(SpaceCleaner.Core.V2.Sim.V2SimAfterDrones.NoNewTools);
            var idle = Play(SpaceCleaner.Core.V2.Sim.V2SimAfterDrones.Idle);
            Assert.That(plays.Finished && noTools.Finished, Is.True);
            Assert.That(noTools.FinishMinutes, Is.GreaterThan(plays.FinishMinutes * 1.25), "the tools pay off");
            Assert.That(idle.Finished, Is.False, "the junkyard is not cleared without the player");
            Assert.That(idle.DronesStoppedMinutes - idle.IdleSinceMinutes, Is.InRange(0.5, 10), "minutes the drones go on alone");
        }

        [Test]
        public void WithoutTheFullGrip_CollectorsLeaveLargeObjects_TheyAreNeverCut()
        {
            var g = new V2Game(SmallWorld(41UL));
            var field = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            field.BindLedger(g.Ledger);
            Fund(g, large: false);
            var fleet = new V2DroneFleet(g, field);
            for (int i = 0; i < 20000; i++)
            {
                fleet.Tick(0.5);
                g.Advance(0.5);
            }

            int large = g.Specs.Count(s => s.Size >= V2SizeClass.Large);
            Assert.That(g.Ledger.RemainingOriginals, Is.EqualTo(large), "only the large objects are left");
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

        /// <summary>Puts <paramref name="count"/> field objects into the container as the player would; returns them.</summary>
        private static List<int> FillByPlayer(V2Game g, V2ContainerField containers, V2StorageContainer c, int count, System.Func<int, bool> pick = null)
        {
            var ids = Enumerable.Range(0, g.Ledger.OriginalCount).Where(id => g.Ledger.StateOf(id) == V2PieceState.InWorld && (pick == null || pick(id))).Take(count).ToList();
            Assert.That(ids.Count, Is.EqualTo(count));
            foreach (int id in ids)
            {
                Assert.That(g.Ledger.TryPickUp(id, 1) && containers.TryStore(c, id, 1), Is.True);
            }

            return ids;
        }

        [Test]
        public void Collectors_CarryEverythingToTheRecycler_AndEmptyThePlayersContainer_NeverFillIt()
        {
            var g = new V2Game(SmallWorld(45UL));
            var f = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            f.BindLedger(g.Ledger);
            Fund(g, large: false);
            Buy(g, "container_count");
            var containers = new V2ContainerField(g);
            var c = containers.Find(1);
            Assert.That(c.Mode, Is.EqualTo(V2ContainerMode.Parked), "a bought container starts parked at the furnace");
            containers.SetPosition(c, -38f, 0f, 0f); // on the far side of the ship from the furnace
            containers.SetMode(c, V2ContainerMode.Anchored);
            // the player's load, with large objects the drones themselves could not grip yet
            int large = g.Specs.Count(s => s.Size >= V2SizeClass.Large);
            Assert.That(large, Is.GreaterThan(0));
            int byHand = System.Math.Min(large, 40);
            FillByPlayer(g, containers, c, byHand, id => g.Specs[id].Size >= V2SizeClass.Large);
            FillByPlayer(g, containers, c, 61, id => g.Specs[id].Size == V2SizeClass.Small);
            int stored = c.Count, before = stored;
            var fleet = new V2DroneFleet(g, f, containers);
            for (int step = 0; step < 60000 && g.Ledger.RemainingOriginals > large - byHand; step++)
            {
                fleet.Tick(0.5);
                g.Advance(0.5);
                Assert.That(c.Count, Is.LessThanOrEqualTo(before), "drones never unload into a container");
                before = c.Count;
            }

            Assert.That(g.Ledger.RemainingOriginals, Is.EqualTo(large - byHand), "only large objects beyond the grip are left in the field");
            Assert.That(c.Count, Is.EqualTo(0), "also the last leftovers");
            Assert.That(fleet.PiecesFromContainers, Is.EqualTo(stored));
            Assert.That(fleet.PiecesDelivered, Is.EqualTo(3000 - (large - byHand)), "everything went to the recycler by drone, each piece once");
            Assert.That(g.ManualOriginalsBurned, Is.EqualTo(stored), "what the player collected stays the player's");
        }

        [Test]
        public void Containers_ParkedTowedOrOutOfRadius_AreNotTouched_AndATowedOneReleasesItsDrone()
        {
            var g = new V2Game(SmallWorld(47UL));
            var f = V2FieldLayout.Build(g.World, g.Specs, SmallField());
            g.Wallet.TryAdd(1_000_000_000_00L);
            Buy(g, "collector_count", 2);
            Buy(g, "container_count", 3);
            var containers = new V2ContainerField(g);
            for (int i = 1; i <= 3; i++)
            {
                FillByPlayer(g, containers, containers.Find(i), 30);
            }

            containers.SetMode(containers.Find(2), V2ContainerMode.Towed);
            var far = containers.Find(3);
            containers.SetPosition(far, (float)g.Stats[V2Stat.CollectorRadiusM] + 5f, 0f, 0f);
            containers.SetMode(far, V2ContainerMode.Anchored);
            var fleet = new V2DroneFleet(g, f, containers);
            void Run(int steps)
            {
                for (int i = 0; i < steps; i++)
                {
                    fleet.Tick(0.5);
                    g.Advance(0.5);
                }
            }

            Run(400);
            Assert.That(new[] { 1, 2, 3 }.Select(i => containers.Find(i).Count), Is.EqualTo(new[] { 30, 30, 30 }));

            // in range now: a drone sets off; the player takes the container on the tow line before it arrives
            containers.SetPosition(far, -40f, 0f, 0f);
            for (int i = 0; i < 400 && fleet.All.All(d => d.Source == 0); i++)
            {
                Run(1);
            }

            Assert.That(fleet.All.Any(d => d.Source == 3), Is.True);
            containers.SetMode(far, V2ContainerMode.Towed);
            int held = far.Count;
            Run(200);
            Assert.That(far.Count, Is.EqualTo(held), "a towed container belongs to the player");
            Assert.That(fleet.All.All(d => d.Source == 0), Is.True);
            Assert.That(fleet.PiecesDelivered, Is.GreaterThan(0), "the drones went on working");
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
            Assert.That(fleet.CollectorCount, Is.EqualTo(4), "the third level adds two drones");
            Assert.That(fleet.All.Count(), Is.EqualTo(4), "one kind of drone, nothing else");
        }

        [Test]
        public void Load_ATowedContainerInTheAirlockWay_IsParkedAtTheFurnace_OthersStay()
        {
            var g = new V2Game(V2WorldConfig.Default(46UL));
            Fund(g);
            Buy(g, "container_count");
            Buy(g, "container_count");
            var saved = new V2ContainerField(g);
            float parkX = saved.Find(1).X, parkY = saved.Find(1).Y, parkZ = saved.Find(1).Z;
            Assert.That(V2ContainerField.InTheAirlockWay(parkX, parkY, parkZ), Is.False, "the parking place itself is clear of the airlock");
            saved.SetPosition(saved.Find(1), 17.5f, 0.3f, -1.9f); // from a real save: the crate hung in the airlock's mouth
            saved.SetMode(saved.Find(1), V2ContainerMode.Towed);
            saved.SetPosition(saved.Find(2), 37.2f, 31.5f, 5.1f);
            saved.SetMode(saved.Find(2), V2ContainerMode.Anchored);

            var loaded = new V2ContainerField(g);
            loaded.ImportPlacements(saved.ExportPlacements());

            var c = loaded.Find(1);
            Assert.That(c.Mode, Is.EqualTo(V2ContainerMode.Parked));
            Assert.That(new[] { c.X, c.Y, c.Z }, Is.EqualTo(new[] { parkX, parkY, parkZ }));
            Assert.That(loaded.Find(2).Mode, Is.EqualTo(V2ContainerMode.Anchored));
            Assert.That(loaded.Find(2).X, Is.EqualTo(37.2f));
        }

        [Test]
        public void Save_KeepsDroneCargoAndContainerHolds_NothingReturnsToTheField_NothingDuplicated()
        {
            // a full default world: a save always restores the default world of its seed
            var g = new V2Game(V2WorldConfig.Default(46UL));
            var f = V2FieldLayout.Build(g.World, g.Specs, V2FieldConfig.Default());
            Fund(g);
            Buy(g, "container_count");
            var containers = new V2ContainerField(g);
            var c = containers.Find(1);
            containers.SetPosition(c, -45f, 0f, 0f);
            containers.SetMode(c, V2ContainerMode.Anchored);
            FillByPlayer(g, containers, c, 120);
            var fleet = new V2DroneFleet(g, f, containers);
            for (int i = 0; i < 25; i++)
            {
                fleet.Tick(0.5);
                g.Advance(0.5);
            }

            // the player holds two pieces as well
            int p1 = Enumerable.Range(0, g.Ledger.OriginalCount).First(id => g.Ledger.StateOf(id) == V2PieceState.InWorld);
            Assert.That(g.Ledger.TryPickUp(p1, 1), Is.True);
            var loads = fleet.All.ToDictionary(d => d.Owner, d => d.Load.OrderBy(x => x).ToArray());
            Assert.That(loads.Values.Sum(l => l.Length), Is.GreaterThan(0), "something is in flight");
            Assert.That(c.Count, Is.GreaterThan(0), "and something is in the container");

            g.ContainerPlacements.AddRange(containers.ExportPlacements());
            g.DronePositions.AddRange(fleet.ExportPositions());
            var bytes = V2SaveCodec.Encode(g.CaptureSave());
            Assert.That(V2SaveCodec.TryDecode(bytes, out var data, out string err), Is.True, err);
            var r = V2Game.TryRestore(data, out string why);
            Assert.That(r, Is.Not.Null, why);
            var f2 = V2FieldLayout.Build(r.World, r.Specs, V2FieldConfig.Default());
            var containers2 = new V2ContainerField(r);
            containers2.ImportPlacements(r.ContainerPlacements);
            containers2.RebuildFromLedger();
            var fleet2 = new V2DroneFleet(r, f2, containers2);
            fleet2.Restore(r.DronePositions);

            Assert.That(containers2.Find(1).Hold.OrderBy(x => x), Is.EqualTo(c.Hold.OrderBy(x => x)), "container hold kept");
            Assert.That(containers2.Find(1).Mode, Is.EqualTo(V2ContainerMode.Anchored));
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
