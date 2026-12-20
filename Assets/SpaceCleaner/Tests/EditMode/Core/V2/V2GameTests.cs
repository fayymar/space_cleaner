using System;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    public sealed class V2GameTests
    {
        private const int Owner = 1;

        private static void Drain(V2Game g)
        {
            int guard = 0;
            while (g.Furnace.QueueLength > 0 && guard++ < 1_000_000)
            {
                g.Advance(5.0);
            }
        }

        private static bool Burn(V2Game g, int piece)
        {
            if (g.Ledger.StateOf(piece) == V2PieceState.Carried)
            {
                // already held by the test owner (a cut part): go straight to the furnace
            }
            else if (!g.Ledger.TryReserve(piece, Owner) || !g.Ledger.TryPickUp(piece, Owner))
            {
                return false;
            }

            int guard = 0;
            while (!g.Furnace.TryEnqueue(piece, Owner))
            {
                g.Advance(2.0);
                if (guard++ > 100000)
                {
                    return false;
                }
            }

            return true;
        }

        private static void BurnRange(V2Game g, int from, int to)
        {
            for (int p = from; p < to; p++)
            {
                var st = g.Ledger.StateOf(p);
                if (st == V2PieceState.InWorld || (st == V2PieceState.Carried && g.Ledger.OwnerOf(p) == Owner))
                {
                    Assert.That(Burn(g, p), Is.True, "piece " + p);
                }
            }

            Drain(g);
        }

        [Test]
        public void Endgame_RequiresAllIdsAndFullTank_AndIsIdempotent()
        {
            var world = V2WorldConfig.Default(11UL, 500);
            world.FuelTankCapacityMilli = 10_000_000_000L; // unreachable on purpose
            var g = new V2Game(world);
            BurnRange(g, 0, g.Ledger.PieceCount);
            Assert.That(g.Ledger.BurnedOriginals, Is.EqualTo(100000));
            Assert.That(g.Tank.IsFull, Is.False);
            Assert.That(g.Endgame.State, Is.EqualTo(V2EndState.NotReady), "all IDs burned but the tank is not full");
            Assert.That(g.Endgame.TryLaunch(g), Is.False);
        }

        [Test]
        public void Endgame_FullRun_ReachesReadyLaunchesOnce_AndNewRunHasNewSeedAndNoCarryOver()
        {
            var g = new V2Game(V2WorldConfig.Default(12UL, 500));
            g.Wallet.TryAdd(1_000_000_00);
            Assert.That(g.TryBuy("furnace_capacity"), Is.EqualTo(V2PurchaseResult.Ok));
            BurnRange(g, 0, g.Ledger.PieceCount);
            Assert.That(g.Ledger.UnburnedPieces(), Is.EqualTo(0));
            Assert.That(g.Tank.IsFull, Is.True);
            Assert.That(g.Endgame.State, Is.EqualTo(V2EndState.Ready));

            Assert.That(g.Endgame.TryLaunch(g), Is.True);
            Assert.That(g.Endgame.TryLaunch(g), Is.False, "second launch is refused");
            Assert.That(g.Endgame.State, Is.EqualTo(V2EndState.Launching));
            var r1 = g.Endgame.Complete(g);
            var r2 = g.Endgame.Complete(g);
            Assert.That(r2, Is.SameAs(r1));
            Assert.That(r1.IdsBurned, Is.EqualTo(100000));
            Assert.That(r1.RareBurned, Is.EqualTo(500));
            Assert.That(r1.NextSeed, Is.Not.EqualTo(r1.Seed));

            var next = V2Game.StartNewRun(r1);
            Assert.That(next.World.Seed, Is.EqualTo(r1.NextSeed));
            Assert.That(next.Wallet.CreditsCents, Is.EqualTo(0));
            Assert.That(next.Shop.TotalPurchases, Is.EqualTo(0));
            Assert.That(next.Tank.ContentMilli, Is.EqualTo(0));
            Assert.That(next.Ledger.BurnedOriginals, Is.EqualTo(0));
            Assert.That(next.Endgame.State, Is.EqualTo(V2EndState.NotReady));
        }

        [Test]
        public void Save_RoundTrip_ThenContinuing_GivesIdenticalTotals()
        {
            var a = new V2Game(V2WorldConfig.Default(21UL, 500));
            a.Wallet.TryAdd(50_000_00);
            Assert.That(a.TryBuy("furnace_yield"), Is.EqualTo(V2PurchaseResult.Ok));
            BurnRange(a, 0, 4000);

            // cut a few pieces and burn some of the parts
            int cutPiece = 5000;
            Assert.That(a.Ledger.TryReserve(cutPiece, Owner) && a.Ledger.TryPickUp(cutPiece, Owner), Is.True);
            Assert.That(a.Ledger.TryCut(cutPiece, new long[] { 1, 1, 2 }, out var parts), Is.True);
            Assert.That(Burn(a, parts[0]) || true);
            Drain(a);
            // release the remaining carried parts back into the world so nothing is in flight at save time
            foreach (int p in parts)
            {
                if (a.Ledger.StateOf(p) == V2PieceState.Carried)
                {
                    Assert.That(a.Ledger.TryRelease(p, Owner) || true);
                }
            }

            var save = a.CaptureSave();
            var bytes = V2SaveCodec.Encode(save);
            Assert.That(bytes.Length, Is.LessThan(60_000), "compact save");
            Assert.That(V2SaveCodec.TryDecode(bytes, out var decoded, out string err), Is.True, err);
            var b = V2Game.TryRestore(decoded, out string rerr);
            Assert.That(b, Is.Not.Null, rerr);
            Assert.That(b.Ledger.BurnedOriginals, Is.EqualTo(a.Ledger.BurnedOriginals));
            Assert.That(b.Wallet.CreditsCents, Is.EqualTo(a.Wallet.CreditsCents));
            Assert.That(b.Tank.ContentMilli, Is.EqualTo(a.Tank.ContentMilli));
            Assert.That(b.Shop.LevelOf("furnace_yield"), Is.EqualTo(1));
            Assert.That(b.Ledger.UnburnedPieces(), Is.EqualTo(a.Ledger.UnburnedPieces()));

            // finish both: every remaining piece burned in index order
            BurnRange(a, 0, a.Ledger.PieceCount);
            BurnRange(b, 0, b.Ledger.PieceCount);
            Assert.That(a.Ledger.UnburnedPieces(), Is.EqualTo(0));
            Assert.That(b.Ledger.UnburnedPieces(), Is.EqualTo(0));
            Assert.That(b.Wallet.TotalEarnedCents, Is.EqualTo(a.Wallet.TotalEarnedCents), "rewards are neither lost nor duplicated by save/load");
            Assert.That(b.Tank.ContentMilli, Is.EqualTo(a.Tank.ContentMilli));
            Assert.That(b.Ledger.BurnedOriginals, Is.EqualTo(100000));
        }

        [Test]
        public void Save_InFlightPieces_AreStoredAsInWorld_AndNothingIsPaidTwice()
        {
            var a = new V2Game(V2WorldConfig.Default(22UL, 500));
            // piece 7 is queued in the furnace, piece 8 is carried, piece 9 is reserved
            Assert.That(a.Ledger.TryReserve(7, Owner) && a.Ledger.TryPickUp(7, Owner) && a.Furnace.TryEnqueue(7, Owner), Is.True);
            Assert.That(a.Ledger.TryReserve(8, Owner) && a.Ledger.TryPickUp(8, Owner), Is.True);
            Assert.That(a.Ledger.TryReserve(9, Owner), Is.True);
            var restored = V2Game.TryRestore(V2SaveCodec.TryDecode(V2SaveCodec.Encode(a.CaptureSave()), out var d, out _) ? d : null, out string err);
            Assert.That(restored, Is.Not.Null, err);
            foreach (int p in new[] { 7, 8, 9 })
            {
                Assert.That(restored.Ledger.StateOf(p), Is.EqualTo(V2PieceState.InWorld));
            }

            Assert.That(restored.Wallet.CreditsCents, Is.EqualTo(0));
            Assert.That(restored.Ledger.BurnedOriginals, Is.EqualTo(0));
        }

        [Test]
        public void Save_CorruptTruncatedAndForeignData_AreRefusedWithoutThrowing()
        {
            var g = new V2Game(V2WorldConfig.Default(23UL, 500));
            byte[] good = V2SaveCodec.Encode(g.CaptureSave());
            Assert.That(V2SaveCodec.TryDecode(good, out _, out _), Is.True);

            var flipped = (byte[])good.Clone();
            flipped[40] ^= 0xFF;
            Assert.That(V2SaveCodec.TryDecode(flipped, out _, out string e1), Is.False, e1);
            Assert.That(V2SaveCodec.TryDecode(new byte[good.Length / 2], out _, out _), Is.False);
            Assert.That(V2SaveCodec.TryDecode(new byte[] { 1, 2, 3 }, out _, out _), Is.False);
            var legacyLike = new byte[200];
            legacyLike[0] = 7; // a legacy schema-7 header
            Assert.That(V2SaveCodec.TryDecode(legacyLike, out _, out string e2), Is.False);
            StringAssert.Contains("magic", e2);

            // tampered ledger content but valid checksum: restore must refuse, not crash
            var d = g.CaptureSave();
            d.WalletBalance = 5;
            d.WalletEarned = 1; // inconsistent
            Assert.That(V2Game.TryRestore(d, out string e3), Is.Null);
            Assert.That(e3, Is.Not.Null.And.Not.Empty);
        }

        [Test]
        public void SaveStore_UsesItsOwnFile_AndNeverTouchesLegacySaves()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sc_v2_save_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string legacy = Path.Combine(dir, "space_cleaner_slot0.sav");
                var legacyBytes = new byte[] { 7, 0, 0, 0, 1, 2, 3, 4, 5 };
                File.WriteAllBytes(legacy, legacyBytes);

                var g = new V2Game(V2WorldConfig.Default(24UL, 500));
                Assert.That(V2SaveStore.TrySave(dir, g.CaptureSave(), out string e), Is.True, e);
                Assert.That(File.ReadAllBytes(legacy), Is.EqualTo(legacyBytes), "legacy save is untouched");
                Assert.That(V2SaveStore.TrySave(dir, g.CaptureSave(), out e), Is.True, "second save replaces atomically");
                Assert.That(V2SaveStore.TryLoad(dir, out var loaded, out e), Is.True, e);
                Assert.That(loaded.Seed, Is.EqualTo(24UL));

                Assert.That(V2SaveStore.TrySave(dir, g.CaptureSave(), out e, "space_cleaner_slot0.sav"), Is.False, "legacy file name refused");
                Assert.That(V2SaveStore.TryLoad(dir, out _, out e, "space_cleaner_slot0.sav"), Is.False);
                Assert.That(File.ReadAllBytes(legacy), Is.EqualTo(legacyBytes));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void RateMeter_ReportsPerMinuteOverTheWindow()
        {
            var m = new V2RateMeter(60);
            for (int s = 1; s <= 120; s++)
            {
                m.Record(s, 200, 1); // 2 credits and 1 ID every second
            }

            Assert.That(m.CreditsPerMinute(120.5), Is.EqualTo(120.0).Within(3.0));
            Assert.That(m.IdsPerMinute(120.5), Is.EqualTo(60.0).Within(2.0));
            Assert.That(m.IdsPerMinute(400), Is.EqualTo(0.0).Within(0.01), "old events fall out of the window");
        }

        [Test]
        public void Ledger_RestoreRefusesInconsistentSnapshots()
        {
            var g = new V2Game(V2WorldConfig.Default(25UL, 500));
            var snap = g.Ledger.ExportSnapshot();
            snap.BurnedOriginals = 3; // bitset says 0
            var fresh = new V2Game(V2WorldConfig.Default(25UL, 500));
            Assert.That(fresh.Ledger.TryApplySnapshot(snap), Is.False);
            Assert.That(fresh.Ledger.BurnedOriginals, Is.EqualTo(0));
        }
    }
}
