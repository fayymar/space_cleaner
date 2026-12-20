using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>
    /// Contracts the V2 Unity layer relies on: dropping carried pieces back (oxygen loss), the presentation hook that keeps
    /// the field view in sync with drones, the hand's slow path (break a load off a big piece) conserving value, the chunk
    /// accessors used for rendering, and the victory check order.
    /// </summary>
    public sealed class V2RuntimeContractTests
    {
        private static V2Game NewGame(ulong seed = 5UL) => new V2Game(V2WorldConfig.Default(seed, 500));

        [Test]
        public void TryDrop_ReturnsACarriedPieceToTheField_OnlyForItsCarrier()
        {
            var g = NewGame();
            var l = g.Ledger;
            Assert.IsTrue(l.TryPickUp(7, 1));
            Assert.IsFalse(l.IsInField(7));
            Assert.IsFalse(l.TryDrop(7, 2), "someone else cannot drop it");
            Assert.IsTrue(l.TryDrop(7, 1));
            Assert.AreEqual(V2PieceState.InWorld, l.StateOf(7));
            Assert.IsTrue(l.IsInField(7));
            Assert.IsFalse(l.TryDrop(7, 1), "a piece in the world cannot be dropped again");
            Assert.AreEqual(0, g.Wallet.TotalEarnedCents, "dropping never pays");
        }

        [Test]
        public void TryDrop_RefusesQueuedAndBurnedPieces()
        {
            var g = NewGame();
            var l = g.Ledger;
            Assert.IsTrue(l.TryPickUp(3, 1));
            Assert.IsTrue(g.Furnace.TryEnqueue(3, 1));
            Assert.IsFalse(l.TryDrop(3, 1));
            g.Advance(600);
            Assert.AreEqual(V2PieceState.Burned, l.StateOf(3));
            Assert.IsFalse(l.TryDrop(3, 1));
        }

        [Test]
        public void VisibilityHook_FiresForPickUpDropAndCut_IncludingDroneStyleReservations()
        {
            var g = NewGame();
            var l = g.Ledger;
            var seen = new List<int>();
            l.VisibilityChanged = p => seen.Add(p);
            Assert.IsTrue(l.TryReserve(10, 20001));
            Assert.AreEqual(0, seen.Count, "a reservation keeps the piece visible");
            Assert.IsTrue(l.IsInField(10));
            Assert.IsTrue(l.TryPickUp(10, 20001));
            CollectionAssert.AreEqual(new[] { 10 }, seen);
            Assert.IsTrue(l.TryDrop(10, 20001));
            CollectionAssert.AreEqual(new[] { 10, 10 }, seen);
            seen.Clear();
            Assert.IsTrue(l.TryCut(10, new long[] { 1, 1 }, out int[] parts));
            CollectionAssert.AreEqual(new[] { 10, parts[0], parts[1] }, seen);
            Assert.IsTrue(l.IsInField(parts[0]) && l.IsInField(parts[1]));
            Assert.IsFalse(l.IsInField(10), "the split parent is no longer drawn");
        }

        [Test]
        public void HandSlowPath_BreakingLoadsOffABigPiece_ConservesValueFuelAndVolume()
        {
            var g = NewGame();
            var l = g.Ledger;
            int big = -1;
            for (int i = 0; i < g.Specs.Length; i++)
            {
                if (g.Specs[i].Category == V2Category.HighValueLarge)
                {
                    big = i;
                    break;
                }
            }

            Assert.GreaterOrEqual(big, 0);
            long credits = l.BaseCreditsOf(big), fuel = l.BaseFuelOf(big);
            int volume = l.VolumeLitersOf(big);
            const int carry = 500;
            var taken = new List<int>();
            int rest = big;
            while (l.VolumeLitersOf(rest) > carry)
            {
                int liters = l.VolumeLitersOf(rest);
                Assert.IsTrue(l.TryCut(rest, new long[] { carry, liters - carry }, out int[] parts));
                Assert.AreEqual(carry, l.VolumeLitersOf(parts[0]));
                taken.Add(parts[0]);
                rest = parts[1];
            }

            taken.Add(rest);
            long c = 0, f = 0;
            int v = 0;
            foreach (int p in taken)
            {
                c += l.BaseCreditsOf(p);
                f += l.BaseFuelOf(p);
                v += l.VolumeLitersOf(p);
                Assert.IsTrue(l.TryPickUp(p, 1), "every broken-off load can be taken");
            }

            Assert.AreEqual(credits, c);
            Assert.AreEqual(fuel, f);
            Assert.AreEqual(volume, v);
            Assert.AreEqual(0, l.BurnedOriginals);
        }

        [Test]
        public void ChunkAccessors_CoverEveryIdExactlyOnce_AndBoundsContainTheirItems()
        {
            var g = NewGame();
            var f = V2FieldLayout.Build(g.World, g.Specs, V2FieldConfig.Default());
            Assert.AreEqual(f.ChunksX * f.ChunksY * f.ChunksZ, f.ChunkCount);
            var seen = new bool[f.Count];
            int total = 0;
            for (int c = 0; c < f.ChunkCount; c++)
            {
                f.ChunkBounds(c, out float x, out float y, out float z, out float s);
                for (int k = 0; k < f.ChunkSize(c); k++)
                {
                    int id = f.ChunkItem(f.ChunkStart(c) + k);
                    Assert.IsFalse(seen[id]);
                    seen[id] = true;
                    total++;
                    Assert.AreEqual(c, f.ChunkIndex(f.X[id], f.Y[id], f.Z[id]));
                    Assert.That(f.X[id], Is.InRange(x - 1e-3f, x + s + 1e-3f));
                    Assert.That(f.Y[id], Is.InRange(y - 1e-3f, y + s + 1e-3f));
                    Assert.That(f.Z[id], Is.InRange(z - 1e-3f, z + s + 1e-3f));
                }
            }

            Assert.AreEqual(f.Count, total);
        }

        [Test]
        public void Victory_NeedsEveryIdAndAFullTank_InBothOrders()
        {
            var g = NewGame(9UL);
            var l = g.Ledger;
            Assert.IsFalse(V2Endgame.IsWon(l, g.Tank));
            for (int id = 0; id < l.OriginalCount - 1; id++)
            {
                Assert.IsTrue(l.TryPickUp(id, 1));
                Assert.IsTrue(g.Furnace.TryEnqueue(id, 1));
                g.Advance(1e6);
            }

            Assert.AreEqual(l.OriginalCount - 1, l.BurnedOriginals);
            Assert.IsTrue(g.Tank.IsFull, "with zero fuel upgrades the tank is full before the last object (fuel lower bound)");
            Assert.IsFalse(V2Endgame.IsWon(l, g.Tank), "99 999 + full tank is not a victory");
            Assert.AreEqual(V2EndState.NotReady, g.Endgame.State);
            int last = l.OriginalCount - 1;
            Assert.IsTrue(l.TryPickUp(last, 1));
            Assert.IsTrue(g.Furnace.TryEnqueue(last, 1));
            g.Advance(1e6);
            Assert.IsTrue(V2Endgame.IsWon(l, g.Tank));
            Assert.AreEqual(V2EndState.Ready, g.Endgame.State);
        }
    }
}
