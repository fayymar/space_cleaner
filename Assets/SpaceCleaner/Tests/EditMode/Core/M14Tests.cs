using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M14: debris clusters, density, depth, ids, saves and the migration of even-grid saves.</summary>
    public sealed class M14Tests
    {
        private static GameBalance Defaults() => GameBalance.CreatePrototypeDefaults();

        /// <summary>The ledger path of a cleaned piece (world → hold → recycled), without the wallet.</summary>
        private static void Recycle(GameSession s, int id)
        {
            Assert.That(s.Ledger.TryMove(id, DebrisLocation.World, DebrisLocation.Carried), Is.True, "id " + id);
            Assert.That(s.Ledger.TryMove(id, DebrisLocation.Carried, DebrisLocation.Recycled), Is.True, "id " + id);
        }

        [Test]
        public void Clusters_Stats_AreInTheTargetRanges()
        {
            var b = Defaults();
            Assert.That(b.Validate(), Is.Empty);
            var s = GameSession.CreateNew(b);
            for (int k = 1; k < s.SectorCount; k++)
            {
                var layout = s.GetSectorLayout(k);
                Assert.That(layout.IsClustered, Is.True);
                TestContext.WriteLine($"sector {layout.Definition.Id}: clusters {layout.Clusters.Count}, pieces {layout.SmallCount}, small units {layout.SmallUnits}, wreck units {layout.WreckUnits}, max cell {layout.MaxChunkEdge:0.0} m");
                foreach (var g in layout.Clusters.GroupBy(c => c.Shape))
                {
                    TestContext.WriteLine($"   {g.Key}: {g.Count()} × pieces {g.Min(c => c.InitialPieces)}–{g.Max(c => c.InitialPieces)}, radius {g.Min(c => c.Radius):0}–{g.Max(c => c.Radius):0}, cell {g.First().CellSize:0.0} m, "
                                          + $"density {g.Min(c => c.Density):0.#}–{g.Max(c => c.Density):0.#}/1000 m³, spacing {Math.Pow(1000.0 / g.Max(c => c.Density), 1.0 / 3):0.0}–{Math.Pow(1000.0 / g.Min(c => c.Density), 1.0 / 3):0.0} m, units {g.Sum(c => c.InitialUnits)}");
                }
            }

            // M14.1 target ranges per cluster kind (orientation values from the task, logical pieces, not objects)
            foreach (var c in s.GetSectorLayout(2).Clusters.Where(c => c.Shape == ClusterShape.Junkyard))
            {
                Assert.That(c.InitialPieces, Is.InRange(20_000, 100_000), "industrial junkyard");
            }

            for (int k = 1; k < s.SectorCount; k++)
            {
                var clouds = s.GetSectorLayout(k).Clusters.Where(c => c.Shape == ClusterShape.Cloud).OrderByDescending(c => c.InitialPieces).ToList();
                Assert.That(clouds[0].InitialPieces, Is.InRange(5_000, 15_000), "one large cloud per sector");
                foreach (var c in clouds.Skip(1))
                {
                    Assert.That(c.InitialPieces, Is.InRange(100, 2_000), "small / medium cloud");
                }
            }

            // M14 goal: ten to twenty times more pieces than the even grid of data version 8
            var old = GameSession.CreateNew(BalanceMigration.M8Defaults());
            long before = 0, after = 0;
            for (int k = 1; k < s.SectorCount; k++)
            {
                before += old.GetSectorLayout(k).SmallCount;
                var ol = old.GetSectorLayout(k);
                TestContext.WriteLine($"even grid {ol.Definition.Id}: {ol.SmallCount} pieces, chunk {ol.ChunkSize} m × {ol.PiecesPerChunk}, spacing {Math.Pow(Math.Pow(ol.ChunkSize, 3) / ol.PiecesPerChunk, 1.0 / 3):0.0} m");
                after += s.GetSectorLayout(k).SmallCount;
            }

            TestContext.WriteLine($"pieces: even grid {before}, clusters {after} (x{(double)after / before:0.0})");
            Assert.That((double)after / before, Is.InRange(10.0, 20.0));
        }

        [Test]
        public void Layout_IsDeterministic_IdsAreUnique_AndChunksAreFoundByPosition()
        {
            var b = Defaults();
            var a = SectorLayout.Build(b, 2, 1000, 500);
            var c = SectorLayout.Build(b.Clone(), 2, 1000, 500);
            Assert.That(a.Fingerprint(), Is.EqualTo(c.Fingerprint()));
            Assert.That(a.ChunkCount, Is.EqualTo(c.ChunkCount));
            var rnd = new Random(7);
            var near = new List<int>();
            for (int n = 0; n < 300; n++)
            {
                int chunk = rnd.Next(a.ChunkCount);
                var sa = a.GenerateChunk(chunk);
                var sc = c.GenerateChunk(chunk);
                for (int i = 0; i < sa.Length; i++)
                {
                    Assert.That(sa[i].Id, Is.EqualTo(a.IdOf(chunk, i)));
                    Assert.That(sa[i].Position, Is.EqualTo(sc[i].Position));
                    Assert.That(sa[i].Units, Is.EqualTo(sc[i].Units));
                    Assert.That(a.TypeIndexOf(sa[i].Id), Is.EqualTo(sa[i].TypeIndex));
                    Assert.That(a.UnitsOfLocal(sa[i].Id - a.FirstId), Is.EqualTo(sa[i].Units));
                    Assert.That(a.ChunkAt(sa[i].Position), Is.GreaterThanOrEqualTo(0), "a piece lies in some cell");
                    Assert.That((sa[i].Position - a.Center).Magnitude, Is.GreaterThan(a.Definition.SafeRadiusMeters), "the capsule's safe zone stays free");
                }

                // clusters may overlap: the cell found at a point must contain it
                var centre = a.ChunkCenter(chunk);
                int found = a.ChunkAt(centre);
                Assert.That(found, Is.GreaterThanOrEqualTo(0));
                var d = centre - a.ChunkCenter(found);
                float half = a.ChunkEdge(found) * 0.5f + 1e-3f;
                Assert.That(Math.Abs(d.X) <= half && Math.Abs(d.Y) <= half && Math.Abs(d.Z) <= half, Is.True);

                // the spatial hash finds exactly what a brute-force search finds
                var p = a.ChunkCenter(rnd.Next(a.ChunkCount)) + new Float3((float)rnd.NextDouble() * 40 - 20, (float)rnd.NextDouble() * 40 - 20, (float)rnd.NextDouble() * 40 - 20);
                float radius = 5 + (float)rnd.NextDouble() * 60;
                near.Clear();
                a.ChunksWithin(p, radius, near);
                var brute = new List<int>();
                for (int k = 0; k < a.ChunkCount; k++)
                {
                    float rr = radius + a.ChunkEdge(k) * 0.8660254f;
                    if ((a.ChunkCenter(k) - p).SqrMagnitude <= rr * rr)
                    {
                        brute.Add(k);
                    }
                }

                Assert.That(near.OrderBy(x => x), Is.EqualTo(brute));
            }

            // the ledger segments cover the small ids exactly and agree with the recipe of each piece
            int total = 0;
            foreach (var (count, pattern) in a.SmallSegments())
            {
                Assert.That(count % pattern.Length, Is.EqualTo(0));
                total += count;
            }

            Assert.That(total, Is.EqualTo(a.SmallCount));
            Assert.That(a.SmallUnitHistogram().Sum(pair => pair.Key * pair.Value), Is.EqualTo(a.SmallUnits));
        }

        [Test]
        public void Session_LedgerUnits_MatchTheGeneratedPieces_AndCleaningSurvivesSaving()
        {
            var b = Defaults();
            var s = GameSession.CreateNew(b);
            var layout = s.GetSectorLayout(2);
            for (int chunk = 0; chunk < layout.ChunkCount; chunk += 97)
            {
                foreach (var spawn in layout.GenerateChunk(chunk))
                {
                    Assert.That(s.Ledger.GetUnits(spawn.Id), Is.EqualTo(spawn.Units), "id " + spawn.Id);
                }
            }

            Assert.That(s.GetSectorTotalUnits(2), Is.EqualTo(layout.TotalUnits));
            s.ForceUnlockAllSectors();
            int first = layout.IdOf(layout.Clusters[3].FirstChunk, 0);
            for (int id = first; id < first + 200; id++)
            {
                Recycle(s, id);
            }

            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.2.0"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var loaded, out string error), Is.True, error);
            var r = GameSession.TryRestore(Defaults(), loaded, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.RestoreNotes, Is.Empty);
            Assert.That(r.GetSectorRecycledUnits(2), Is.EqualTo(s.GetSectorRecycledUnits(2)));
            Assert.That(r.Ledger.GetLocation(first + 199), Is.EqualTo(DebrisLocation.Recycled));
        }

        /// <summary>M14.10: a save from the even grid keeps the cleaned share and the cleaned places of each sector.</summary>
        [Test]
        public void EvenGridSave_IsCarriedOver_CleanShareAndPlacesKept()
        {
            var oldBalance = BalanceMigration.M8Defaults();
            var old = GameSession.CreateNew(oldBalance);
            old.ForceUnlockAllSectors();
            var grid = old.GetSectorLayout(1);
            Assert.That(grid.IsClustered, Is.False);

            // the player cleaned the half of the graveyard nearest to +X
            for (int chunk = 0; chunk < grid.ChunkCount; chunk++)
            {
                if (grid.ChunkCenter(chunk).X - grid.Center.X > 0)
                {
                    foreach (var spawn in grid.GenerateChunk(chunk))
                    {
                        Recycle(old, spawn.Id);
                    }
                }
            }

            double oldShare = (double)old.GetSectorRecycledUnits(1) / grid.SmallUnits;
            string text = SaveSerializer.Serialize(old.CreateSaveData(default, "0.1.3"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var loaded, out string error), Is.True, error);

            // the owner's asset is migrated to data version 9 on load (version 8 → clusters)
            var migratedConfig = BalanceMigration.Migrate(BalanceMigration.M8Defaults(), 8, new List<string>());
            Assert.That(migratedConfig.Sectors[0].Clusters.Enabled, Is.True);
            var r = GameSession.TryRestore(migratedConfig, loaded, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.RestoreNotes, Has.Some.Contains("carried over"));
            var now = r.GetSectorLayout(1);
            double newShare = (double)r.GetSectorRecycledUnits(1) / now.SmallUnits;
            TestContext.WriteLine($"clean share: {oldShare:P2} → {newShare:P2}");
            // the share is kept; where the clusters put more units into the cleared places it can only grow (cleared
            // places are never refilled)
            Assert.That(newShare, Is.GreaterThanOrEqualTo(oldShare - 0.005));
            Assert.That(newShare, Is.LessThan(oldShare + 0.25));

            // cleaned places stay clean: the +X side is clean. The clusters hold a different share of the units on each side,
            // so the rest of the cleaned share is placed nearest to the capsule (the -X side is cleaned much less).
            int plusClean = 0, plus = 0, minusClean = 0, minus = 0;
            for (int chunk = 0; chunk < now.ChunkCount; chunk += 7)
            {
                // the old grid cleaned whole 28 m cells with centres at X > 0; the band of one old cell around the border
                // belongs to either side, so it is left out of the comparison
                float x = now.ChunkCenter(chunk).X - now.Center.X;
                if (Math.Abs(x) < grid.ChunkSize)
                {
                    continue;
                }

                bool right = x > 0;
                foreach (var spawn in now.GenerateChunk(chunk))
                {
                    bool clean = r.Ledger.GetLocation(spawn.Id) == DebrisLocation.Recycled;
                    if (right)
                    {
                        plus++;
                        plusClean += clean ? 1 : 0;
                    }
                    else
                    {
                        minus++;
                        minusClean += clean ? 1 : 0;
                    }
                }
            }

            TestContext.WriteLine($"+X clean {plusClean}/{plus}, -X clean {minusClean}/{minus}");
            Assert.That((double)plusClean / plus, Is.GreaterThan(0.95));
            Assert.That((double)minusClean / minus, Is.LessThan(0.5 * plusClean / plus));
            Assert.That(r.Wallet.Credits, Is.EqualTo(old.Wallet.Credits), "nothing is paid again");
            Assert.That(r.CheckInvariants(out string problem), Is.True, problem);
        }

        /// <summary>
        /// M14.1 (PR #10 review): an even-grid save whose equipment holds pieces of the migrated sector keeps every
        /// stored piece: the suit hold, the container, a beacon, the station buffer and the vessel hold go through one
        /// id table. Nothing is paid for the migration; every piece is held by exactly one store.
        /// </summary>
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void EvenGridSave_KeepsTheCargoOfEveryStore(int fill)
        {
            var b8 = BalanceMigration.M8Defaults();
            var old = GameSession.CreateNew(b8);
            old.DebugCompleteAllResearch();
            foreach (var id in new[] { "beacon_1", "container_1", "station_1", "vessel_1", "drones_1", "hauler_1", "cutter_1" })
            {
                BuyChain(old, id);
            }

            foreach (var u in b8.Upgrades.Where(u => u.Effect == UpgradeEffectKind.InventoryCapacity).ToList())
            {
                BuyChain(old, u.Id);
            }

            // open the graveyard for real (debug unlocks are not saved): recycle the landing zone
            for (int id = 0; id < old.SmallDebrisCount; id++)
            {
                Recycle(old, id);
            }

            old.SetCapsuleLocation(CapsuleLocation.MotherShip); // the loadout changes aboard the ship
            old.TrySetLoadoutSlot(1, ToolKind.Cutter);
            old.SetCapsuleLocation(CapsuleLocation.DebrisField);
            Assert.That(old.TrySelectTool(ToolKind.Cutter), Is.True, string.Join(",", old.Loadout));
            foreach (var w in old.Wrecks.Where(w => w.SectorIndex == 0).ToList())
            {
                for (int p = 0; p < w.PointCount; p++)
                {
                    for (int i = 0; i < 200 && old.Ledger.GetLocation(w.FirstChunkId + p) == DebrisLocation.Attached; i++)
                    {
                        old.TickCut(w.Id, p, 0.5);
                    }
                }

                for (int part = w.FirstChunkId; part <= w.CoreChunkId; part++)
                {
                    if (old.Ledger.GetLocation(part) == DebrisLocation.World)
                    {
                        Recycle(old, part);
                    }
                }
            }

            Assume.That(old.IsSectorUnlocked(1), Is.True, "the landing zone alone opens the graveyard");
            var grid = old.GetSectorLayout(1);
            var pieces = new List<DebrisSpawn>();
            for (int c = 0; c < grid.ChunkCount && pieces.Count < 400; c++)
            {
                pieces.AddRange(grid.GenerateChunk(c));
            }

            int Take(int n) => fill == 0 ? 0 : fill == 1 ? Math.Max(1, n / 3) : n;
            var spot = pieces[0].Position;
            if (fill > 0)
            {
                Assert.That(old.TryDeployBeacon(1, spot), Is.EqualTo(EquipmentOutcome.Ok));
                Assert.That(old.TryAssignVessel(1, pieces[200].Position), Is.EqualTo(EquipmentOutcome.Ok));
                old.TickEquipment(fill == 1 ? 40 : 400, false);
                Assert.That(old.TryPlaceStation(1), Is.EqualTo(EquipmentOutcome.Ok));
            }

            int next = 0;
            var free = pieces.Where(p => old.Ledger.GetLocation(p.Id) == DebrisLocation.World).Select(p => p.Id).ToList();
            for (int i = 0; i < Take(6); i++)
            {
                Assert.That(old.TryCollect(free[next++]), Is.EqualTo(CollectOutcome.Collected));
            }

            if (fill > 0)
            {
                old.DeliverCargoToStation();
                Assert.That(old.TryDeployContainer(1, spot), Is.EqualTo(EquipmentOutcome.Ok));
                old.SetContainerFeeding(true);
                for (int i = 0; i < Take(6); i++)
                {
                    old.TryCollectRouted(free[next++]);
                }

                old.SetContainerFeeding(false);
                for (int i = 0; i < Take(6); i++)
                {
                    Assert.That(old.TryCollect(free[next++]), Is.EqualTo(CollectOutcome.Collected));
                }
            }

            Assert.That(old.CheckInvariants(out string oldProblem), Is.True, oldProblem);
            int carried = old.Inventory.Items.Count;
            int inContainer = old.Container?.Hold.Items.Count ?? 0;
            int inBeacon = old.Beacons.Count > 0 ? old.Beacons[0].Store.Items.Count : 0;
            int inStation = old.Station != null && old.Station.Placed ? old.Station.Buffer.Items.Count : 0;
            int inVessel = old.Vessel?.Hold?.Items.Count ?? 0;
            TestContext.WriteLine($"fill {fill}: hold {carried}, container {inContainer}, beacon {inBeacon}, station {inStation}, vessel {inVessel}");
            if (fill == 2)
            {
                Assert.That(carried * inContainer * inBeacon * inStation * inVessel, Is.GreaterThan(0), "every store holds something");
            }

            string text = SaveSerializer.Serialize(old.CreateSaveData(default, "0.2.0"));
            if (fill == 2 && Environment.GetEnvironmentVariable("SC_WRITE_FIXTURES") == "1")
            {
                System.IO.File.WriteAllText(FixturePath(), text); // frozen once; never rewritten by normal runs
            }

            Assert.That(SaveSerializer.TryDeserialize(text, out var loaded, out string error), Is.True, error);
            var config = BalanceMigration.Migrate(BalanceMigration.M8Defaults(), 8, new List<string>());
            var r = GameSession.TryRestore(config, loaded, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.CheckInvariants(out string problem), Is.True, problem);
            Assert.That(r.Wallet.Credits, Is.EqualTo(old.Wallet.Credits), "nothing paid for the migration");
            Assert.That(r.Wallet.Fuel, Is.EqualTo(old.Wallet.Fuel));
            Assert.That(r.RestoreNotes, Has.None.Contains("dropped"));
            Assert.That(r.Inventory.Items.Count, Is.EqualTo(carried), "suit hold");
            Assert.That(r.Container?.Hold.Items.Count ?? 0, Is.EqualTo(inContainer), "container");
            Assert.That(r.Beacons.Count > 0 ? r.Beacons[0].Store.Items.Count : 0, Is.EqualTo(inBeacon), "beacon");
            Assert.That(r.Station != null && r.Station.Placed ? r.Station.Buffer.Items.Count : 0, Is.EqualTo(inStation), "station");
            Assert.That(r.Vessel?.Hold?.Items.Count ?? 0, Is.EqualTo(inVessel), "vessel");

            var all = new List<int>(r.Inventory.Items);
            all.AddRange(r.Container?.Hold.Items ?? new List<int>());
            foreach (var be in r.Beacons)
            {
                all.AddRange(be.Store.Items);
            }

            all.AddRange(r.Station?.Buffer?.Items ?? new List<int>());
            all.AddRange(r.Vessel?.Hold?.Items ?? new List<int>());
            Assert.That(all.Distinct().Count(), Is.EqualTo(all.Count), "one piece, one store");
            Assert.That(all.Where(id => r.Ledger.GetLocation(id) == DebrisLocation.Recycled), Is.Empty, "no held piece was marked cleaned by the migration");
        }

        private static string FixturePath()
        {
            // Unity runs tests from the project folder; the .NET runner from tools/DotNet/Tests/bin/...
            System.IO.DirectoryInfo dir = null;
            foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
            {
                dir = new System.IO.DirectoryInfo(start);
                while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "Assets", "SpaceCleaner")))
                {
                    dir = dir.Parent;
                }

                if (dir != null)
                {
                    break;
                }
            }

            Assert.That(dir, Is.Not.Null, "project root");
            return System.IO.Path.Combine(dir.FullName, "Assets", "SpaceCleaner", "Tests", "EditMode", "Fixtures", "save_v7_data8_graveyard_equipment.txt");
        }

        /// <summary>
        /// A frozen save written by the data-version-8 game (schema 7, even grid, every store of the graveyard full): it must
        /// keep loading into the current world through the migration chain, after any future change.
        /// </summary>
        [Test]
        public void FrozenSaveOfDataVersion8_LoadsIntoTheCurrentWorld_WithEveryStoreKept()
        {
            string path = FixturePath();
            Assert.That(System.IO.File.Exists(path), Is.True, path);
            Assert.That(SaveSerializer.TryDeserialize(System.IO.File.ReadAllText(path), out var loaded, out string error), Is.True, error);
            var config = BalanceMigration.Migrate(BalanceMigration.M8Defaults(), 8, new List<string>());
            var r = GameSession.TryRestore(config, loaded, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.CheckInvariants(out string problem), Is.True, problem);
            Assert.That(r.RestoreNotes, Has.None.Contains("dropped"));
            Assert.That(r.Inventory.Items, Is.Not.Empty);
            Assert.That(r.Container.Hold.Items, Is.Not.Empty);
            Assert.That(r.Beacons[0].Store.Items, Is.Not.Empty);
            Assert.That(r.Station.Buffer.Items, Is.Not.Empty);
            Assert.That(r.Vessel.Hold.Items, Is.Not.Empty);
            Assert.That(r.Wallet.Credits, Is.EqualTo(loaded.Credits));
        }

        private static void BuyChain(GameSession s, string id)
        {
            var def = s.Balance.FindUpgrade(id);
            if (def == null || s.Upgrades.IsOwned(id))
            {
                return;
            }

            if (!string.IsNullOrEmpty(def.RequiresUpgradeId))
            {
                BuyChain(s, def.RequiresUpgradeId);
            }

            s.Wallet.TryAdd(ResourceKind.Credits, def.CostCredits);
            Assert.That(s.TryPurchaseUpgrade(id), Is.EqualTo(PurchaseOutcome.Purchased), id);
        }

        [Test]
        public void Economy_TheClusteredWorldPaysForTheWholeShop_AndTheWayHome()
        {
            var b = Defaults();
            var s = GameSession.CreateNew(b);
            long world = 0;
            for (int k = 0; k < s.SectorCount; k++)
            {
                world += s.GetSectorTotalUnits(k);
            }

            long shop = b.Upgrades.Sum(u => u.CostCredits);
            TestContext.WriteLine($"world {world} units, shop {shop} credits, way home {b.FuelReturnTarget} fuel");
            Assert.That(world * b.CreditsPerUnit, Is.GreaterThan(shop * 5 / 2), "2.5x margin for the whole shop");
            Assert.That(world, Is.GreaterThan(b.FuelReturnTarget * 5 / 2), "the way home needs at most 40 % of the orbit (main story ends about halfway, see M14Progression)");
        }

        [Test]
        public void DeadEnds_AreStillFound_WithClusters()
        {
            // no hold for the heaviest pieces of the clustered sectors
            var b = Defaults();
            long heaviest = 0;
            var s = GameSession.CreateNew(b);
            for (int k = 1; k < s.SectorCount; k++)
            {
                heaviest = Math.Max(heaviest, s.GetSectorLayout(k).SmallUnitHistogram().Keys.Max());
            }

            b.InventoryBaseCapacityUnits = Math.Min(b.InventoryBaseCapacityUnits, heaviest - 1);
            b.Upgrades.RemoveAll(u => u.Effect == UpgradeEffectKind.InventoryCapacity && u.EffectValue >= heaviest);
            Assert.That(b.Validate(), Has.Some.Contains("Dead end").Or.Some.Contains("can never be collected").Or.Some.Contains("never opens")
                .Or.Some.Contains("fit"));

            // a cluster too fine to build is reported, not built
            b = Defaults();
            b.Sectors[1].Clusters.Kinds[1].Density = 1_000_000f;
            Assert.That(b.Validate(), Has.Some.Contains("cluster").Or.Some.Contains("cells"));
        }
    }
}
