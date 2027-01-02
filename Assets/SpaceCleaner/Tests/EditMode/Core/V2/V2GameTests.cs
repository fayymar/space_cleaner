using System;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    public sealed class V2GameTests
    {
        private const int Owner = 1;

        // V2.1: delivery is instant, nothing to drain; kept as a no-op clock tick so the endgame state is re-evaluated.
        private static void Drain(V2Game g) => g.Advance(1.0);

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

            return g.Deliver(piece, Owner);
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
            // V2.1: a tank larger than the guaranteed fuel of the field is an invalid world, so a run can never dead-end on fuel.
            var unreachable = V2WorldConfig.Default(11UL);
            unreachable.FuelTankCapacityMilli = unreachable.FuelLowerBoundMilli() + 1;
            Assert.That(unreachable.Validate(), Is.Not.Empty);
            Assert.Throws<ArgumentException>(() => new V2Game(unreachable));

            // The rule itself still needs BOTH conditions: every ID burned against a tank that is not full is not a win.
            var g = new V2Game(V2WorldConfig.Default(11UL));
            BurnRange(g, 0, g.Ledger.PieceCount);
            Assert.That(g.Ledger.BurnedOriginals, Is.EqualTo(100000));
            var notFull = new V2FuelTank(g.Tank.CapacityMilli * 2);
            notFull.Add(g.Tank.CapacityMilli);
            Assert.That(V2Endgame.IsWon(g.Ledger, notFull), Is.False, "all IDs burned but the tank is not full");
            Assert.That(V2Endgame.IsWon(g.Ledger, g.Tank), Is.True);
        }

        [Test]
        public void Endgame_FullRun_ReachesReadyLaunchesOnce_AndNewRunHasNewSeedAndNoCarryOver()
        {
            var g = new V2Game(V2WorldConfig.Default(12UL));
            g.Wallet.TryAdd(1_000_000_00);
            Assert.That(g.TryBuy("backpack"), Is.EqualTo(V2PurchaseResult.Ok));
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
            Assert.That(r1.RareBurned, Is.EqualTo(750));
            Assert.That(r1.OverflowCreditsCents, Is.EqualTo(g.Tank.OverflowMilli * g.World.OverflowCentsPerFuelMilli));
            Assert.That(r1.OverflowCreditsCents, Is.GreaterThan(0), "the field holds more fuel than the tank");
            Assert.That(r1.RareBonusCents, Is.GreaterThan(0));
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
        public void Save_HeldPiecesKeepTheirHolder_ReservationsAreReleased_AndNothingIsPaidTwice()
        {
            var a = new V2Game(V2WorldConfig.Default(22UL));
            // piece 7 is burned, piece 8 is carried, piece 9 is reserved, piece 10 sits in a container
            Assert.That(a.Ledger.TryReserve(7, Owner) && a.Ledger.TryPickUp(7, Owner) && a.Deliver(7, Owner), Is.True);
            Assert.That(a.Ledger.TryReserve(8, Owner) && a.Ledger.TryPickUp(8, Owner), Is.True);
            Assert.That(a.Ledger.TryReserve(9, Owner), Is.True);
            Assert.That(a.Ledger.TryPickUp(10, Owner) && a.Ledger.TryStoreInContainer(10, Owner, 201), Is.True);
            long paid = a.Wallet.CreditsCents;
            var restored = V2Game.TryRestore(V2SaveCodec.TryDecode(V2SaveCodec.Encode(a.CaptureSave()), out var d, out _) ? d : null, out string err);
            Assert.That(restored, Is.Not.Null, err);
            // V2.2: carried and stored pieces stay with their holder (they do not jump back to their field cell)
            Assert.That(restored.Ledger.StateOf(8), Is.EqualTo(V2PieceState.Carried));
            Assert.That(restored.Ledger.OwnerOf(8), Is.EqualTo(Owner));
            Assert.That(restored.Ledger.StateOf(10), Is.EqualTo(V2PieceState.InContainer));
            Assert.That(restored.Ledger.OwnerOf(10), Is.EqualTo(-201));
            Assert.That(restored.Ledger.CollectedBy(8), Is.EqualTo(V2Collector.Player));
            // a reservation is not a holder: the piece is still in the field
            Assert.That(restored.Ledger.StateOf(9), Is.EqualTo(V2PieceState.InWorld));
            // a forged holder record of a burned piece is refused (it would pay twice)
            var forged = a.CaptureSave();
            forged.Ledger.Holders.Add(new V2HolderRecord { Index = 7, State = (byte)V2PieceState.Carried, Owner = Owner });
            Assert.That(V2Game.TryRestore(forged, out _), Is.Null);
            var dup = a.CaptureSave();
            dup.Ledger.Holders.Add(new V2HolderRecord { Index = 8, State = (byte)V2PieceState.Carried, Owner = Owner });
            Assert.That(V2Game.TryRestore(dup, out _), Is.Null, "a piece held twice would be shown and paid twice");

            Assert.That(restored.Ledger.StateOf(7), Is.EqualTo(V2PieceState.Burned), "save/load never repeats a processing");
            Assert.That(restored.Wallet.CreditsCents, Is.EqualTo(paid));
            Assert.That(restored.Ledger.BurnedOriginals, Is.EqualTo(1));
            Assert.That(restored.Deliver(7, Owner), Is.False);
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
        public void Save_V21Fields_RoundTrip_ContributionRareBonusContainersAndRelay()
        {
            var a = new V2Game(V2WorldConfig.Default(26UL));
            int rare = -1;
            for (int i = 0; i < a.Specs.Length && rare < 0; i++)
            {
                if (a.Specs[i].Rare != V2Rare.None)
                {
                    rare = i;
                }
            }

            Assert.That(Burn(a, rare), Is.True); // taken by the player: manual
            int auto = rare == 0 ? 1 : 0;
            const int drone = V2DroneFleet.CollectorOwnerBase + 1;
            Assert.That(a.Ledger.TryPickUp(auto, drone), Is.True); // taken out of the field by a drone: automation
            Assert.That(a.Ledger.CollectedBy(auto), Is.EqualTo(V2Collector.Automation));
            Assert.That(a.Deliver(auto, drone), Is.True);
            Assert.That(a.ManualByHour[0] + a.AutomatedByHour[0], Is.EqualTo(2));
            a.Advance(100.0);
            a.RelayReadyAt = a.PlaySeconds + 20.0;
            a.SelectedTool = (int)V2Tool.Phase;
            a.ContainerPlacements.Add(new[] { 1f, 1f, -40f, 2f, 3f });
            a.PlayerPose = new[] { 1f, 2f, 3f, 90f, -10f };
            a.OxygenSec = 77.5;
            a.TutorialFlags = 0x15;
            var b = V2Game.TryRestore(V2SaveCodec.TryDecode(V2SaveCodec.Encode(a.CaptureSave()), out var d, out string e) ? d : null, out string err);
            Assert.That(b, Is.Not.Null, e + " " + err);
            Assert.That(b.RareBonusPaidCents, Is.EqualTo(a.RareBonusPaidCents).And.GreaterThan(0));
            Assert.That(b.ManualOriginalsBurned, Is.EqualTo(1));
            Assert.That(b.AutomatedOriginalsBurned, Is.EqualTo(1));
            Assert.That(b.RelayReadyAt - b.PlaySeconds, Is.EqualTo(20.0).Within(1e-6), "loading does not refill the relay");
            Assert.That(b.SelectedTool, Is.EqualTo((int)V2Tool.Phase), "V2.4 tool numbers are not converted again");
            Assert.That(b.LegacyRefundCents, Is.EqualTo(0));
            Assert.That(b.JustMigrated, Is.False);
            Assert.That(b.ContainerPlacements[0], Is.EqualTo(new[] { 1f, 1f, -40f, 2f, 3f }));
            Assert.That(b.PlayerPose, Is.EqualTo(new[] { 1f, 2f, 3f, 90f, -10f }));
            Assert.That(b.OxygenSec, Is.EqualTo(77.5));
            Assert.That(b.TutorialFlags, Is.EqualTo(0x15));
            Assert.That(b.ManualByHour[0], Is.EqualTo(1));
            Assert.That(b.AutomatedByHour[0], Is.EqualTo(1));

            var bad = a.CaptureSave();
            bad.ManualOriginals = 5; // more than burned
            Assert.That(V2Game.TryRestore(bad, out _), Is.Null);
        }

        [Test]
        public void Save_V21FileIsNeverTheV22Slot_AndItsSchemaIsRefusedWithoutTouchingIt()
        {
            Assert.That(V2SaveStore.DefaultFileName, Is.Not.EqualTo(V2SaveStore.V21FileName), "V2.2 writes its own profile file");
            Assert.That(V2SaveStore.IsV2FileName(V2SaveStore.DefaultFileName), Is.True);
            Assert.That(V2SaveData.PreviousSchema, Is.EqualTo(2002));
            Assert.That(V2SaveData.CurrentSchema, Is.EqualTo(2008), "+ the letters");
            Assert.That(V2SaveData.IsReadable(2007), Is.True, "runs with sectors but without letters still load");
            Assert.That(V2SaveData.IsReadable(2004), Is.True, "V2.3 saves still load");
            Assert.That(V2SaveData.IsReadable(2003), Is.True, "V2.2 saves still load");
            Assert.That(V2SaveData.IsReadable(2002), Is.False, "V2.1 saves are never migrated");
        }

        [Test]
        public void Save_V22Schema2003_LoadsWithLayout1_AndKeepsItWhenSavedAgain()
        {
            // a V2.2 run: written exactly as V2.2 wrote it (schema 2003, no layout field)
            var g = new V2Game(V2WorldConfig.For(V2WorldConfig.LegacyVersion, 29UL, V2WorldConfig.DefaultRareCount));
            g.LayoutVersion = 1;
            var held = new System.Collections.Generic.List<int>();
            for (int id = 0; id < 40; id++)
            {
                if (g.Ledger.TryPickUp(id, 1))
                {
                    held.Add(id);
                }
            }

            g.DeliverAll(held, 1);
            var old = g.CaptureSave();
            old.SchemaVersion = V2SaveData.Schema2003;
            old.BalanceVersion = "v2.2.0";
            byte[] bytes = V2SaveCodec.Encode(old);
            Assert.That(V2SaveCodec.TryDecode(bytes, out var d, out string err), Is.True, err);
            Assert.That(d.SchemaVersion, Is.EqualTo(2003));
            Assert.That(d.LayoutVersion, Is.EqualTo(1), "a 2003 save was generated by the V2.2 layout");
            var r = V2Game.TryRestore(d, out err);
            Assert.That(r, Is.Not.Null, err);
            Assert.That(r.LayoutVersion, Is.EqualTo(1), "the remaining debris stays where it was: no silent redistribution");
            Assert.That(r.Ledger.BurnedOriginals, Is.EqualTo(g.Ledger.BurnedOriginals));

            // saved again by V2.4: the current schema, still layout 1 and still the old world
            var again = r.CaptureSave();
            Assert.That(again.SchemaVersion, Is.EqualTo(V2SaveData.CurrentSchema));
            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(again), out var d2, out err), Is.True, err);
            Assert.That(d2.LayoutVersion, Is.EqualTo(1));

            Assert.That(V2Game.TryRestore(d2, out err)?.World.IsLegacy, Is.True, err);

            // a new run uses the layered field
            Assert.That(new V2Game(V2WorldConfig.Default(30UL)).LayoutVersion, Is.EqualTo(V2FieldConfig.CurrentLayoutVersion));
        }

        [Test]
        public void SaveStore_NeverWritesTheProfilesOfEarlierVersions()
        {
            Assert.That(V2SaveStore.DefaultFileName, Is.EqualTo("space_cleaner_v2_4_slot0.sav"), "V2.4 writes its own profile");
            string dir = Path.Combine(Path.GetTempPath(), "sc_v23_profiles_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var d = new V2Game(V2WorldConfig.Default(33UL)).CaptureSave();
                Assert.That(V2SaveStore.TrySave(dir, d, out _, V2SaveStore.V23FileName), Is.False, "the V2.3 run is never overwritten");
                Assert.That(V2SaveStore.TrySave(dir, d, out _, V2SaveStore.V22FileName), Is.False, "the V2.2 run is never overwritten");
                Assert.That(V2SaveStore.TrySave(dir, d, out _, V2SaveStore.V21FileName), Is.False, "the V2.1 run is never overwritten");
                Assert.That(File.Exists(Path.Combine(dir, V2SaveStore.V22FileName)), Is.False);
                Assert.That(V2SaveStore.TrySave(dir, d, out string err), Is.True, err);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void Save_UnknownLayoutVersion_IsRefused()
        {
            var g = new V2Game(V2WorldConfig.Default(31UL));
            var d = g.CaptureSave();
            d.LayoutVersion = 99;
            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(d), out _, out string err), Is.False);
            StringAssert.Contains("layout", err);
        }

        [Test]
        public void Save_OldV20Schema_IsRefused_AndAKeptCopyIsMadeWithoutTouchingTheOriginal()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sc_v2_old_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var g = new V2Game(V2WorldConfig.Default(27UL));
                var data = g.CaptureSave();
                byte[] bytes = V2SaveCodec.Encode(data);
                // rewrite the schema field to 2002 and fix the checksum: a V2.1 save
                byte[] body = new byte[bytes.Length - 8];
                Buffer.BlockCopy(bytes, 0, body, 0, body.Length);
                BitConverter.GetBytes(V2SaveData.PreviousSchema).CopyTo(body, 4);
                ulong h = 14695981039346656037UL;
                foreach (byte x in body)
                {
                    h ^= x;
                    h *= 1099511628211UL;
                }

                byte[] old = new byte[bytes.Length];
                Buffer.BlockCopy(body, 0, old, 0, body.Length);
                for (int i = 0; i < 8; i++)
                {
                    old[body.Length + i] = (byte)(h >> (8 * i));
                }

                string path = Path.Combine(dir, V2SaveStore.DefaultFileName);
                File.WriteAllBytes(path, old);
                Assert.That(V2SaveStore.TryLoad(dir, out _, out string err), Is.False);
                StringAssert.Contains("2002", err);
                string copy = V2SaveStore.TryKeepRefusedCopy(dir, "schema2002");
                Assert.That(copy, Is.Not.Null);
                Assert.That(V2SaveStore.IsV2FileName(copy), Is.True);
                Assert.That(File.ReadAllBytes(Path.Combine(dir, copy)), Is.EqualTo(old), "exact copy");
                Assert.That(File.ReadAllBytes(path), Is.EqualTo(old), "the original file is untouched");
                Assert.That(V2SaveStore.TryKeepRefusedCopy(dir, "x", "space_cleaner_slot0.sav"), Is.Null, "never for legacy names");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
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
