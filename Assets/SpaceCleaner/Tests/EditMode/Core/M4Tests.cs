using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    public class SectorLayoutTests
    {
        [Test]
        public void Layout_IsDeterministic_AndSpawnsMatchTheirChunks()
        {
            var b = TestBalances.TinySectors();
            var a = SectorLayout.Build(b, 1, 100, 0);
            var c = SectorLayout.Build(b, 1, 100, 0);
            Assert.That(a.ChunkCount, Is.GreaterThan(0));
            Assert.That(c.ChunkCount, Is.EqualTo(a.ChunkCount));
            Assert.That(a.Fingerprint(), Is.EqualTo(c.Fingerprint()));
            for (int chunk = 0; chunk < a.ChunkCount; chunk++)
            {
                var x = a.GenerateChunk(chunk);
                var y = c.GenerateChunk(chunk);
                Assert.That(x.Length, Is.EqualTo(a.PiecesPerChunk));
                for (int slot = 0; slot < x.Length; slot++)
                {
                    Assert.That(x[slot].Position, Is.EqualTo(y[slot].Position));
                    Assert.That(x[slot].Id, Is.EqualTo(a.IdOf(chunk, slot)));
                    Assert.That(a.GetSpawn(x[slot].Id).Position, Is.EqualTo(x[slot].Position));
                    Assert.That(a.TypeIndexOf(x[slot].Id), Is.EqualTo(x[slot].TypeIndex));
                    Assert.That(a.ChunkOfId(x[slot].Id), Is.EqualTo(chunk));
                    Assert.That(x[slot].Units, Is.EqualTo(a.SlotUnits[slot]));
                }
            }
        }

        [Test]
        public void Chunks_AreNotCopiesOfEachOther()
        {
            var layout = SectorLayout.Build(TestBalances.TinySectors(), 1, 0, 0);
            var offsets = new HashSet<string>();
            for (int chunk = 0; chunk < layout.ChunkCount; chunk++)
            {
                var first = layout.GenerateChunk(chunk)[0];
                offsets.Add((first.Position - layout.ChunkCenter(chunk)).ToString());
            }

            Assert.That(offsets.Count, Is.GreaterThan(layout.ChunkCount / 2), "Every chunk has its own random scatter.");
        }

        [Test]
        public void Pieces_StayInsideTheSector_AndOutOfTheSafeSphere()
        {
            var b = TestBalances.TinySectors();
            var layout = SectorLayout.Build(b, 1, 0, 0);
            var def = b.Sectors[0];
            float reach = Math.Max(def.RadiusMeters, def.HalfHeightMeters) + def.ChunkSizeMeters;
            for (int chunk = 0; chunk < layout.ChunkCount; chunk++)
            {
                foreach (var p in layout.GenerateChunk(chunk))
                {
                    float d = Float3.Distance(p.Position, layout.Center);
                    Assert.That(d, Is.GreaterThanOrEqualTo(def.SafeRadiusMeters - 0.01f), "Nothing spawns inside the arrival sphere.");
                    Assert.That(d, Is.LessThanOrEqualTo(reach));
                    Assert.That(p.Position.IsFinite, Is.True);
                }
            }
        }

        [Test]
        public void ChunkLookup_FindsChunksByPosition()
        {
            var layout = SectorLayout.Build(TestBalances.TinySectors(), 1, 0, 0);
            var found = new List<int>();
            for (int chunk = 0; chunk < layout.ChunkCount; chunk++)
            {
                var centre = layout.ChunkCenter(chunk);
                Assert.That(layout.ChunkAt(centre), Is.EqualTo(chunk));
                found.Clear();
                layout.ChunksWithin(centre, 0.1f, found);
                Assert.That(found, Does.Contain(chunk));
            }

            found.Clear();
            layout.ChunksWithin(layout.Center + new Float3(0f, 0f, 5000f), 50f, found);
            Assert.That(found, Is.Empty, "Far away nothing is streamed.");
            Assert.That(layout.ChunkAt(layout.Center + new Float3(0f, 0f, 5000f)), Is.EqualTo(-1));
            Assert.That(layout.DistanceToBounds(layout.Center), Is.EqualTo(0f));
            Assert.That(layout.DistanceToBounds(layout.Center + new Float3(0f, 0f, 5000f)), Is.GreaterThan(4900f));

            found.Clear();
            layout.ChunksWithin(layout.Center, 1000f, found);
            Assert.That(found.Count, Is.EqualTo(layout.ChunkCount), "A big radius covers the whole sector, each chunk once.");
            Assert.That(new HashSet<int>(found).Count, Is.EqualTo(found.Count));
        }

        [Test]
        public void Recipe_FollowsTheWeights_AndTheMultiplier()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var def = b.Sectors[0]; // rocket graveyard: weights 3/2/1/3/3 over 12 slots
            var (types, units) = SectorLayout.BuildRecipe(b, def);
            Assert.That(types.Length, Is.EqualTo(12));
            var counts = new Dictionary<string, int>();
            for (int i = 0; i < types.Length; i++)
            {
                var t = b.DebrisTypes[types[i]];
                counts[t.Id] = counts.TryGetValue(t.Id, out int n) ? n + 1 : 1;
                Assert.That(units[i], Is.EqualTo(t.Units * def.UnitMultiplier));
            }

            Assert.That(counts["bolt"], Is.EqualTo(3));
            Assert.That(counts["wire"], Is.EqualTo(2));
            Assert.That(counts["board"], Is.EqualTo(1));
            Assert.That(counts["panel"], Is.EqualTo(3));
            Assert.That(counts["tank"], Is.EqualTo(3));
        }

        [Test]
        public void DifferentSectors_GetDifferentLayouts()
        {
            var b = TestBalances.TinySectors();
            b.Sectors[1].CenterZ = b.Sectors[0].CenterZ;
            b.Sectors[1].PiecesPerChunk = b.Sectors[0].PiecesPerChunk;
            var a = SectorLayout.Build(b, 1, 0, 0).GenerateChunk(0);
            var c = SectorLayout.Build(b, 2, 0, 0).GenerateChunk(0);
            Assert.That(a[0].Position, Is.Not.EqualTo(c[0].Position), "The id seeds the sector.");
        }

        [Test]
        public void Fingerprint_ChangesWithTheLayout_NotWithTheName()
        {
            var b = TestBalances.TinySectors();
            ulong before = SectorLayout.Build(b, 1, 0, 0).Fingerprint();
            b.Sectors[0].DisplayName = "Другое имя";
            b.Sectors[0].UnlockCleanFraction = 0.9;
            Assert.That(SectorLayout.Build(b, 1, 0, 0).Fingerprint(), Is.EqualTo(before));
            b.Sectors[0].PiecesPerChunk = 5;
            Assert.That(SectorLayout.Build(b, 1, 0, 0).Fingerprint(), Is.Not.EqualTo(before));
        }

        [Test]
        public void DefaultSectors_HaveWrecksInsideTheirBounds()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            for (int k = 1; k <= b.Sectors.Count; k++)
            {
                var layout = SectorLayout.Build(b, k, 0, 0);
                var def = b.Sectors[k - 1];
                Assert.That(layout.Wrecks.Length, Is.EqualTo(def.WreckCount), def.Id);
                foreach (var w in layout.Wrecks)
                {
                    Assert.That(w.SectorIndex, Is.EqualTo(k));
                    Assert.That(Float3.Distance(w.Position, layout.Center), Is.LessThanOrEqualTo(def.RadiusMeters + 1f));
                }

                for (int i = 0; i < layout.Wrecks.Length; i++)
                {
                    for (int j = i + 1; j < layout.Wrecks.Length; j++)
                    {
                        Assert.That(Float3.Distance(layout.Wrecks[i].Position, layout.Wrecks[j].Position),
                            Is.GreaterThanOrEqualTo(def.WreckMinSpacingMeters - 0.01f), def.Id);
                    }
                }
            }
        }
    }

    public class PagedLedgerTests
    {
        [Test]
        public void ChunkedSegment_KeepsNoPerPieceMemory_UntilTouched()
        {
            var ledger = new DebrisLedger(new[]
            {
                LedgerSegment.Explicit(0, new long[] { 1, 2, 3 }, DebrisLocation.World),
                new LedgerSegment(1, 1_000_000, new long[] { 10, 20, 30, 40 }, DebrisLocation.World, 4),
            });
            Assert.That(ledger.Count, Is.EqualTo(1_000_003));
            Assert.That(ledger.TotalUnits, Is.EqualTo(6 + 250_000L * 100));
            Assert.That(ledger.GetGroupTotal(1), Is.EqualTo(25_000_000));
            Assert.That(ledger.TouchedPageCount, Is.EqualTo(0));
            Assert.That(ledger.GetUnits(3 + 5), Is.EqualTo(20));
            Assert.That(ledger.GroupOf(2), Is.EqualTo(0));
            Assert.That(ledger.GroupOf(3), Is.EqualTo(1));

            Assert.That(ledger.TryMove(8, DebrisLocation.World, DebrisLocation.Carried), Is.True);
            Assert.That(ledger.TryMove(8, DebrisLocation.World, DebrisLocation.Carried), Is.False);
            Assert.That(ledger.TryMove(8, DebrisLocation.Carried, DebrisLocation.Recycled), Is.True);
            Assert.That(ledger.TouchedPageCount, Is.EqualTo(1));
            Assert.That(ledger.GetGroupUnits(1, DebrisLocation.Recycled), Is.EqualTo(20));
            Assert.That(ledger.GroupCleanedFraction(1), Is.EqualTo(20.0 / 25_000_000));
            Assert.That(ledger.GetIds(DebrisLocation.Recycled), Is.EqualTo(new[] { 8 }));
            Assert.That(ledger.CheckInvariant(), Is.True);
        }

        [Test]
        public void LegacyConstructor_BehavesLikeBefore()
        {
            var units = new long[] { 1, 2, 3, 4, 5 };
            var ledger = new DebrisLedger(units, 3);
            Assert.That(ledger.FirstAttachedId, Is.EqualTo(3));
            Assert.That(ledger.WorldUnits, Is.EqualTo(6));
            Assert.That(ledger.AttachedUnits, Is.EqualTo(9));
            Assert.That(ledger.GetLocation(4), Is.EqualTo(DebrisLocation.Attached));
            Assert.That(ledger.TryMove(4, DebrisLocation.World, DebrisLocation.Carried), Is.False);
            Assert.That(ledger.TryMove(4, DebrisLocation.Attached, DebrisLocation.World), Is.True);
            Assert.That(ledger.GetIds(DebrisLocation.World), Is.EqualTo(new[] { 0, 1, 2, 4 }));
            Assert.That(ledger.GetIds(DebrisLocation.Attached), Is.EqualTo(new[] { 3 }));
            Assert.That(ledger.CheckInvariant(), Is.True);
        }

        [Test]
        public void RandomMoves_MatchASimpleModel()
        {
            var pattern = new long[] { 3, 1, 4, 1, 5 };
            const int count = 20_000;
            var ledger = new DebrisLedger(new[] { new LedgerSegment(0, count, pattern, DebrisLocation.World, 5) });
            var model = new DebrisLocation[count];
            var rng = new Random(7);
            for (int step = 0; step < 50_000; step++)
            {
                int id = rng.Next(count);
                var from = (DebrisLocation)rng.Next(5);
                var to = (DebrisLocation)rng.Next(5);
                bool expected = model[id] == from && DebrisLedger.IsLegalTransition(from, to);
                Assert.That(ledger.TryMove(id, from, to), Is.EqualTo(expected));
                if (expected)
                {
                    model[id] = to;
                }
            }

            var sums = new long[5];
            for (int i = 0; i < count; i++)
            {
                Assert.That(ledger.GetLocation(i), Is.EqualTo(model[i]));
                sums[(int)model[i]] += pattern[i % pattern.Length];
            }

            Assert.That(ledger.WorldUnits, Is.EqualTo(sums[(int)DebrisLocation.World]));
            Assert.That(ledger.CarriedUnits, Is.EqualTo(sums[(int)DebrisLocation.Carried]));
            Assert.That(ledger.RecycledUnits, Is.EqualTo(sums[(int)DebrisLocation.Recycled]));
            Assert.That(ledger.HauledUnits, Is.EqualTo(sums[(int)DebrisLocation.Hauled]));
            Assert.That(ledger.CheckInvariant(), Is.True);
        }
    }

    public class SectorSessionTests
    {
        [Test]
        public void IdsAreLaidOut_LandingFirst_ThenEachSector()
        {
            var s = GameSession.CreateNew(TestBalances.TinySectors());
            Assert.That(s.SectorCount, Is.EqualTo(3));
            Assert.That(s.SmallDebrisCount, Is.EqualTo(12));
            var alpha = s.GetSectorLayout(1);
            var beta = s.GetSectorLayout(2);
            Assert.That(alpha.FirstId, Is.EqualTo(12));
            Assert.That(beta.FirstId, Is.EqualTo(12 + alpha.IdCount));
            Assert.That(s.Ledger.Count, Is.EqualTo(12 + alpha.IdCount + beta.IdCount));
            Assert.That(s.SectorOf(0), Is.EqualTo(0));
            Assert.That(s.SectorOf(alpha.FirstId), Is.EqualTo(1));
            Assert.That(s.SectorOf(beta.FirstId), Is.EqualTo(2));
            Assert.That(s.GetSectorTotalUnits(0), Is.EqualTo(12));
            Assert.That(s.GetSectorTotalUnits(1), Is.EqualTo(alpha.SmallCount));
            Assert.That(s.GetSectorTotalUnits(2), Is.EqualTo(2L * beta.SmallCount));
            Assert.That(s.GetSpawn(beta.FirstId).Position, Is.EqualTo(beta.GetSpawn(beta.FirstId).Position));
            Assert.That(s.GetDebrisTypeIndex(beta.FirstId), Is.EqualTo(beta.TypeIndexOf(beta.FirstId)));
            Assert.That(s.GetSectorName(0), Is.EqualTo(s.Balance.LandingSectorName));
            Assert.That(s.GetSectorName(2), Is.EqualTo("Бета"));
            Assert.That(s.FindSector("beta"), Is.EqualTo(2));
            Assert.That(s.FindSector("nope"), Is.EqualTo(-1));
            Assert.That(s.ExplicitSpawns.Count, Is.EqualTo(12), "No wrecks here: only the landing pieces are explicit.");
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        [Test]
        public void Sector_OpensWhenThePreviousOneIsCleanedEnough()
        {
            var s = GameSession.CreateNew(TestBalances.TinySectors());
            var opened = new List<int>();
            s.SectorUnlocked += opened.Add;
            int alphaFirst = s.GetSectorLayout(1).FirstId;

            Assert.That(s.IsSectorUnlocked(0), Is.True);
            Assert.That(s.IsSectorUnlocked(1), Is.False);
            Assert.That(s.UnlockedSectorCount, Is.EqualTo(1));
            Assert.That(s.TryCollect(alphaFirst), Is.EqualTo(CollectOutcome.SectorLocked));
            Assert.That(s.SetCapsuleSector(1), Is.False);

            // 50 % of 12 units = 6 units = two full trips of 3.
            for (int trip = 0; trip < 2; trip++)
            {
                for (int i = 0; i < 3; i++)
                {
                    Assert.That(s.TryCollect(trip * 3 + i), Is.EqualTo(CollectOutcome.Collected));
                }

                Assert.That(opened, Is.Empty, "Carrying is not enough: the sector opens on recycling.");
                Assert.That(s.RecycleCarried().Success, Is.True);
            }

            Assert.That(opened, Is.EqualTo(new[] { 1 }));
            Assert.That(s.IsSectorUnlocked(1), Is.True);
            Assert.That(s.IsSectorUnlocked(2), Is.False);
            Assert.That(s.TryCollect(alphaFirst), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.SetCapsuleSector(1), Is.True);
            Assert.That(s.CapsuleSector, Is.EqualTo(1));
            Assert.That(s.SetCapsuleSector(2), Is.False);
            Assert.That(s.CapsuleSector, Is.EqualTo(1));
            s.SetCapsuleLocation(CapsuleLocation.MotherShip);
            Assert.That(s.CapsuleSector, Is.EqualTo(1), "Docking keeps the last sector for the next flight.");
            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            Assert.That(s.CapsuleSector, Is.EqualTo(0));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        [Test]
        public void ForceUnlock_OpensEverything_InOrder()
        {
            var s = GameSession.CreateNew(TestBalances.TinySectors());
            var opened = new List<int>();
            s.SectorUnlocked += opened.Add;
            s.ForceUnlockAllSectors();
            Assert.That(opened, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(s.UnlockedSectorCount, Is.EqualTo(3));
            Assert.That(s.TryCollect(s.GetSectorLayout(2).FirstId), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.Inventory.UsedUnits, Is.EqualTo(2));
        }

        [Test]
        public void CleaningASectorCompletely_OpensTheNextOne()
        {
            var s = GameSession.CreateNew(TestBalances.TinySectors());
            TestPlay.CollectEverythingFloating(s);
            Assert.That(s.GetSectorCleanedFraction(0), Is.EqualTo(1.0));
            Assert.That(s.GetSectorCleanedFraction(1), Is.EqualTo(1.0), "Alpha opened during the sweep and was collected too.");
            Assert.That(s.GetSectorCleanedFraction(2), Is.EqualTo(1.0));
            Assert.That(s.CleanedFraction, Is.EqualTo(1.0));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        [Test]
        public void LockedSectorWrecks_CannotBeCut()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(b);
            s.Wallet.TryAdd(ResourceKind.Credits, 1_000_000);
            Assert.That(s.TryPurchaseUpgrade("cutter_1"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.TrySelectTool(ToolKind.Cutter), Is.True);
            var (first, count) = s.GetSectorWrecks(1);
            Assert.That(count, Is.EqualTo(b.Sectors[0].WreckCount));
            Assert.That(s.TickCut(first, 0, 1000.0), Is.EqualTo(CutOutcome.SectorLocked));
            s.ForceUnlockAllSectors();
            var outcome = s.TickCut(first, 0, 1000.0);
            Assert.That(outcome == CutOutcome.PointCut || outcome == CutOutcome.WreckDestroyed || outcome == CutOutcome.Cutting, Is.True, outcome.ToString());
        }

        [Test]
        public void DefaultSession_HasEveryWreckOfEverySector()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(b);
            int total = b.Wrecks.Count;
            foreach (var sector in b.Sectors)
            {
                total += sector.WreckCount;
            }

            Assert.That(s.Wrecks.Count, Is.EqualTo(total));
            for (int w = 0; w < s.Wrecks.Count; w++)
            {
                Assert.That(s.Wrecks[w].Id, Is.EqualTo(w));
                Assert.That(s.IsWreckPart(s.Wrecks[w].CoreChunkId), Is.True);
                Assert.That(s.Ledger.GetLocation(s.Wrecks[w].CoreChunkId), Is.EqualTo(DebrisLocation.Attached));
            }

            Assert.That(s.GetSectorWrecks(0), Is.EqualTo((0, b.Wrecks.Count)));
            Assert.That(s.GetSectorWrecks(1).first, Is.EqualTo(b.Wrecks.Count));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }
    }

    public class SectorSaveTests
    {
        private static GameSession RoundTrip(GameSession s, GameBalance balance, out string error)
        {
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.4.0"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out error), Is.True, error);
            return GameSession.TryRestore(balance, data, out error);
        }

        private static GameSession PlayedSession()
        {
            var s = GameSession.CreateNew(TestBalances.TinySectors());
            s.ForceUnlockAllSectors();
            var alpha = s.GetSectorLayout(1);
            for (int i = 0; i < 3; i++)
            {
                Assert.That(s.TryCollect(alpha.FirstId + 2 * i), Is.EqualTo(CollectOutcome.Collected));
            }

            Assert.That(s.RecycleCarried().Success, Is.True);
            Assert.That(s.TryCollect(0), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.TryCollect(alpha.FirstId + 1), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.SetCapsuleSector(1), Is.True);
            return s;
        }

        [Test]
        public void SectorProgress_SurvivesSaving()
        {
            var s = PlayedSession();
            var data = s.CreateSaveData(default, "0.4.0");
            Assert.That(data.SchemaVersion, Is.EqualTo(SaveData.CurrentSchemaVersion));
            Assert.That(data.Sectors.Count, Is.EqualTo(1), "Untouched sectors are not written.");
            Assert.That(data.Sectors[0].Id, Is.EqualTo("alpha"));
            Assert.That(data.Sectors[0].CarriedIds, Is.EqualTo(new[] { 1 }), "Sector ids are saved relative to the sector.");
            Assert.That(data.CapsuleSectorId, Is.EqualTo("alpha"));

            var r = RoundTrip(s, TestBalances.TinySectors(), out string error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.RestoreNotes, Is.Empty);
            for (int id = 0; id < s.Ledger.Count; id++)
            {
                Assert.That(r.Ledger.GetLocation(id), Is.EqualTo(s.Ledger.GetLocation(id)), "id " + id);
            }

            Assert.That(r.Inventory.Items, Is.EqualTo(s.Inventory.Items));
            Assert.That(r.CapsuleSector, Is.EqualTo(1));
            Assert.That(r.GetSectorRecycledUnits(1), Is.EqualTo(3));
            Assert.That(r.CheckInvariants(out string problem), Is.True, problem);
        }

        [Test]
        public void ChangedSector_StartsFresh_RestIsKept()
        {
            var s = PlayedSession();
            var changed = TestBalances.TinySectors();
            changed.Sectors[0].PiecesPerChunk = 5;
            var r = RoundTrip(s, changed, out string error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.RestoreNotes, Has.Some.Contains("alpha"));
            Assert.That(r.GetSectorRecycledUnits(1), Is.EqualTo(0));
            Assert.That(r.Inventory.Items, Is.EqualTo(new[] { 0 }), "The landing piece in the cargo is kept.");
            Assert.That(r.Wallet.Credits, Is.EqualTo(s.Wallet.Credits));
            Assert.That(r.CheckInvariants(out string problem), Is.True, problem);
        }

        [Test]
        public void RemovedSector_IsDropped_WithANote()
        {
            var s = PlayedSession();
            var fewer = TestBalances.TinySectors();
            fewer.Sectors.RemoveAt(0);
            var r = RoundTrip(s, fewer, out string error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.RestoreNotes, Has.Some.Contains("no longer"));
            Assert.That(r.CapsuleSector, Is.EqualTo(0), "The capsule falls back to the landing zone.");
        }

        [Test]
        public void M3Save_LoadsIntoTheM4World()
        {
            var old = GameSession.CreateNew(TestBalances.Tiny());
            Assert.That(old.TryCollect(3), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(old.RecycleCarried().Success, Is.True);
            Assert.That(old.TryCollect(4), Is.EqualTo(CollectOutcome.Collected));
            var data = old.CreateSaveData(default, "0.3.0");
            data.SchemaVersion = 3;
            string text = SaveSerializer.Serialize(data);
            Assert.That(text, Does.Not.Contain("sector."));
            Assert.That(SaveSerializer.TryDeserialize(text, out var loaded, out string error), Is.True, error);
            var r = GameSession.TryRestore(TestBalances.TinySectors(), loaded, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.Ledger.GetLocation(3), Is.EqualTo(DebrisLocation.Recycled));
            Assert.That(r.Inventory.Items, Is.EqualTo(new[] { 4 }));
            Assert.That(r.CapsuleSector, Is.EqualTo(0));
            Assert.That(r.IsSectorUnlocked(1), Is.False);
        }

        [Test]
        public void CorruptSectorEntries_AreRejected()
        {
            var s = PlayedSession();
            var data = s.CreateSaveData(default, "0.4.0");
            data.Sectors[0].CarriedIds.Add(100_000);
            Assert.That(GameSession.TryRestore(TestBalances.TinySectors(), data, out string error), Is.Null);
            Assert.That(error, Does.Contain("alpha"));

            data = s.CreateSaveData(default, "0.4.0");
            data.Sectors.Add(data.Sectors[0]);
            Assert.That(GameSession.TryRestore(TestBalances.TinySectors(), data, out error), Is.Null);

            data = s.CreateSaveData(default, "0.4.0");
            data.Sectors[0].RecycledRanges.Add(new IdRange(0, 100_000));
            Assert.That(GameSession.TryRestore(TestBalances.TinySectors(), data, out error), Is.Null);

            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.4.0"));
            string broken = text.Replace("sector.alpha=", "sector.ALPHA!=");
            broken = broken.Substring(0, broken.IndexOf("checksum=", StringComparison.Ordinal));
            broken += "checksum=" + SaveSerializer.Checksum(broken) + "\n";
            Assert.That(SaveSerializer.TryDeserialize(broken, out _, out error), Is.False);
        }
    }

    public class SectorBalanceTests
    {
        [Test]
        public void Defaults_AreValid_AndThreeSectorsGrowTenfold()
        {
            // the even-grid world of data versions 4–8 (frozen; M14 clusters: M14Tests.Economy_*)
            var b = BalanceMigration.M8Defaults();
            Assert.That(b.Validate(), Is.Empty);
            Assert.That(b.Sectors.Count, Is.EqualTo(2), "Landing zone + 2 sectors = 3 approved sectors.");
            var s = GameSession.CreateNew(b);
            long landing = s.GetSectorTotalUnits(0);
            long rockets = s.GetSectorTotalUnits(1);
            long satellites = s.GetSectorTotalUnits(2);
            Assert.That(landing, Is.EqualTo(732));
            Assert.That(rockets, Is.EqualTo(35_550));
            Assert.That(satellites, Is.EqualTo(599_800));

            long shop = 0, m4Shop = 0, fullShop = 0;
            foreach (var u in b.Upgrades)
            {
                fullShop += u.CostCredits;
                shop += EquipmentDefaults.IsEquipmentEffect(u.Effect) ? 0 : u.CostCredits; // the shop up to M12
                m4Shop += u.Effect <= UpgradeEffectKind.CutterTier ? u.CostCredits : 0; // suit + tools: the M4 shop (M5 drones: +50 400)
            }

            Assert.That(m4Shop, Is.EqualTo(158_440));
            Assert.That((landing + rockets + satellites) * b.CreditsPerUnit, Is.GreaterThan(shop * 5 / 2), "The sectors pay for the whole shop with room to spare (2.5x since M6).");

            // M13 (owner decision pending, see docs/EQUIPMENT_BALANCE.md): the industrial equipment is a late-game choice paid by
            // the late game itself; the world still pays for every item including the equipment, with a 10 % margin.
            Assert.That((landing + rockets + satellites) * b.CreditsPerUnit, Is.GreaterThan(fullShop * 11 / 10), "The world pays for the full shop with the M13 equipment.");
            Assert.That(b.Sectors[0].UnitMultiplier, Is.EqualTo(10));
            Assert.That(b.Sectors[1].UnitMultiplier, Is.EqualTo(100));
        }

        [Test]
        public void BrokenSectors_AreReported()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[1].Id = b.Sectors[0].Id;
            Assert.That(b.Validate(), Has.Some.Contains("Duplicate sector id"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[0].Id = "Bad Id";
            Assert.That(b.Validate(), Has.Some.Contains("lowercase"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[0].Debris[0].TypeId = "nope";
            Assert.That(b.Validate(), Has.Some.Contains("unknown debris type"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[0].SafeRadiusMeters = b.Sectors[0].RadiusMeters;
            Assert.That(b.Validate(), Has.Some.Contains("SafeRadiusMeters"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[0].ChunkSizeMeters = 2f;
            b.Sectors[0].RadiusMeters = 9000f;
            Assert.That(b.Validate(), Has.Some.Contains("too many chunks"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[0].WreckTypeIds.Clear();
            Assert.That(b.Validate(), Has.Some.Contains("WreckTypeIds"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[0].UnlockCleanFraction = 0;
            Assert.That(b.Validate(), Has.Some.Contains("UnlockCleanFraction"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[0].CenterX = float.NaN;
            Assert.That(b.Validate(), Has.Some.Contains("centre"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[1].Clusters = null; // the even grid grows with the sector (clusters: M14Tests)
            b.Sectors[1].PiecesPerChunk = SectorDefinition.MaxPiecesPerChunk;
            b.Sectors[1].RadiusMeters = 5000f;
            b.Sectors[1].HalfHeightMeters = 2000f;
            b.Sectors[1].ChunkSizeMeters = 40f;
            Assert.That(b.Validate(), Has.Some.Contains("too many pieces"));
        }

        [Test]
        public void PiecesBiggerThanTheBiggestHold_AreADeadEnd()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[1].UnitMultiplier = 100_000;
            Assert.That(b.Validate(), Has.Some.Contains("can never be collected"));
        }

        [Test]
        public void UnreachableThreshold_IsADeadEnd()
        {
            // relies on the heavy (×100) belt pieces of the even-grid world; the M14 variant is in M14Tests
            var b = BalanceMigration.M8Defaults();
            b.Upgrades.RemoveAll(u => u.Id == "capacity_8" || u.Id == "capacity_7" || u.Id == "capacity_6" || u.Id == "capacity_5");
            var errors = b.Validate();
            Assert.That(errors, Has.Some.Contains("never opens").Or.Some.Contains("can never be collected"));
        }

        [Test]
        public void ShopTooExpensive_IsADeadEnd()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.FindUpgrade("capacity_8").CostCredits = 10_000_000;
            Assert.That(b.Validate(), Has.Some.Contains("never affordable").And.Some.Contains("capacity_8"));
        }

        [Test]
        public void CargoLevelBoughtTooLate_IsFoundByTheSimulation()
        {
            // The satellite belt has pieces of up to 500 units (tank x100 is absent; panel 5 x 100).
            // Without a hold for them the belt can only be cleaned partly. (Even-grid world of data version 8; M14: M14Tests.)
            var b = BalanceMigration.M8Defaults();
            b.Upgrades.RemoveAll(u => u.Effect == UpgradeEffectKind.InventoryCapacity && u.EffectValue > 300);
            Assert.That(b.Validate(), Has.Some.Contains("Dead end"));
        }

        [Test]
        public void Simulation_IsFast_ForABillionPieces()
        {
            var b = TestBalances.BillionSector();
            var watch = Stopwatch.StartNew();
            Assert.That(b.Validate(), Is.Empty);
            watch.Stop();
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(20), "Validation uses formulas, not a loop over pieces.");
        }
    }

    public class BalanceMigrationM4Tests
    {
        [Test]
        public void UntouchedM3Config_GetsTheSectors()
        {
            var notes = new List<string>();
            var m3 = BalanceMigration.M3Defaults();
            Assert.That(m3.Sectors, Is.Empty);
            var migrated = BalanceMigration.Migrate(m3, 3, notes);
            var expected = GameBalance.CreatePrototypeDefaults();
            Assert.That(migrated.Validate(), Is.Empty);
            Assert.That(migrated.Sectors.Count, Is.EqualTo(expected.Sectors.Count));
            Assert.That(migrated.Upgrades.Count, Is.EqualTo(expected.Upgrades.Count));
            Assert.That(migrated.FindUpgrade("capacity_8"), Is.Not.Null);
            Assert.That(notes, Has.Some.Contains("rocket_graveyard"));
        }

        [Test]
        public void M3DesignerEdits_AreKept()
        {
            var mine = BalanceMigration.M3Defaults();
            mine.FindUpgrade("cutter_1").CostCredits = 77;
            mine.OxygenCapacitySeconds = 140;
            var migrated = BalanceMigration.Migrate(mine, 3, new List<string>());
            Assert.That(migrated.FindUpgrade("cutter_1").CostCredits, Is.EqualTo(77));
            Assert.That(migrated.OxygenCapacitySeconds, Is.EqualTo(140));
            Assert.That(migrated.Sectors.Count, Is.EqualTo(2));
        }

        [Test]
        public void SectorEdits_AreKept_OnTheCurrentVersion()
        {
            var mine = GameBalance.CreatePrototypeDefaults();
            mine.Sectors[0].DisplayName = "Моё кладбище";
            mine.Sectors[0].UnlockCleanFraction = 0.4;
            var migrated = BalanceMigration.Migrate(mine, BalanceMigration.CurrentVersion, new List<string>());
            Assert.That(migrated.Sectors[0].DisplayName, Is.EqualTo("Моё кладбище"));
            Assert.That(migrated.Sectors[0].UnlockCleanFraction, Is.EqualTo(0.4));
            Assert.That(BalanceMigration.CurrentVersion, Is.EqualTo(10)); // data version 10: M14.1 start-zone field
        }

        [Test]
        public void Clone_CopiesSectorsDeeply()
        {
            var a = GameBalance.CreatePrototypeDefaults();
            var b = a.Clone();
            b.Sectors[0].Debris[0].Weight = 99;
            b.Sectors[0].WreckTypeIds.Add("x");
            b.Sectors.RemoveAt(1);
            Assert.That(a.Sectors.Count, Is.EqualTo(2));
            Assert.That(a.Sectors[0].Debris[0].Weight, Is.Not.EqualTo(99));
            Assert.That(a.Sectors[0].WreckTypeIds, Does.Not.Contain("x"));
        }
    }

    /// <summary>
    /// Load tests (logic only): a sector of more than a billion pieces. Nothing of it exists as
    /// objects; the ledger keeps a page only for touched chunks and the save stores only those.
    /// </summary>
    public class BillionLoadTests
    {
        [Test]
        public void BillionPieces_CostMemoryOnlyForWhatWasTouched()
        {
            var watch = Stopwatch.StartNew();
            var s = GameSession.CreateNew(TestBalances.BillionSector());
            double createSeconds = watch.Elapsed.TotalSeconds;
            var deep = s.GetSectorLayout(1);
            Assert.That((long)deep.SmallCount, Is.GreaterThan(1_000_000_000L));
            Assert.That(s.GetSectorTotalUnits(1), Is.EqualTo(deep.TotalUnits));
            Assert.That(s.Ledger.TotalUnits, Is.EqualTo(12 + deep.TotalUnits));
            Assert.That(s.Ledger.TouchedPageCount, Is.EqualTo(0));
            Assert.That(createSeconds, Is.LessThan(20));

            // Before the landing zone is 1 % clean the deep sector is closed.
            Assert.That(s.TryCollect(deep.FirstId), Is.EqualTo(CollectOutcome.SectorLocked));
            Assert.That(s.TryCollect(0), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.RecycleCarried().Success, Is.True);
            Assert.That(s.IsSectorUnlocked(1), Is.True);

            // 30 000 pickups spread over the whole sector, recycling every full hold.
            var rng = new Random(12345);
            var touchedChunks = new HashSet<int>();
            long recycledUnits = 0;
            watch.Restart();
            for (int i = 0; i < 30_000; i++)
            {
                int id = deep.FirstId + rng.Next(deep.SmallCount);
                var outcome = s.TryCollect(id);
                if (outcome == CollectOutcome.InventoryFull)
                {
                    recycledUnits += s.RecycleCarried().Units;
                    outcome = s.TryCollect(id);
                }

                if (outcome == CollectOutcome.Collected)
                {
                    touchedChunks.Add(deep.ChunkOfId(id));
                }
            }

            recycledUnits += s.RecycleCarried().Units;
            double playSeconds = watch.Elapsed.TotalSeconds;
            Assert.That(playSeconds, Is.LessThan(20));
            Assert.That(s.Ledger.TouchedPageCount, Is.EqualTo(touchedChunks.Count + 1), "One page per touched chunk (+ the landing zone).");
            Assert.That(s.GetSectorRecycledUnits(1), Is.EqualTo(recycledUnits));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);

            // The save lists only the touched pieces, not the billion.
            watch.Restart();
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.4.0"));
            Assert.That(text.Length, Is.LessThan(1_000_000));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(TestBalances.BillionSector(), data, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(30));
            Assert.That(r.GetSectorRecycledUnits(1), Is.EqualTo(recycledUnits));
            Assert.That(r.Ledger.TouchedPageCount, Is.EqualTo(s.Ledger.TouchedPageCount));
            Assert.That(r.CheckInvariants(out problem), Is.True, problem);
            TestContext.WriteLine($"create {createSeconds:0.00}s, 30k pickups {playSeconds:0.00}s, save {text.Length} chars, {touchedChunks.Count} chunks touched");
        }

        [Test]
        public void HeavySectors_KeepTheirUnitsExact()
        {
            // A sector whose pieces weigh a billion units each: totals, rewards and saves stay exact.
            var b = TestBalances.Tiny();
            var s0 = TestBalances.SmallSector("heavy", "Тяжёлый", 600f, 2, 1_000_000_000);
            s0.UnlockCleanFraction = 0.01;
            b.Sectors.Add(s0);
            b.InventoryBaseCapacityUnits = 3_000_000_000;
            var s = GameSession.CreateNew(b);
            var heavy = s.GetSectorLayout(1);
            Assert.That(s.GetSectorTotalUnits(1), Is.EqualTo(heavy.SmallCount * 1_000_000_000L));
            Assert.That(s.TryCollect(0), Is.EqualTo(CollectOutcome.Collected));
            s.RecycleCarried();
            Assert.That(s.TryCollect(heavy.FirstId), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(s.TryCollect(heavy.FirstId + 1), Is.EqualTo(CollectOutcome.Collected));
            var result = s.RecycleCarried();
            Assert.That(result.Units, Is.EqualTo(2_000_000_000L));
            Assert.That(result.Credits, Is.EqualTo(4_000_000_000L));
            Assert.That(s.Wallet.Credits, Is.EqualTo(4_000_000_002L));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }
    }
}
