using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>V2.4 quantum relay: straight into the recycler, exactly once, never a drone's object, recharge by time.</summary>
    public sealed class V2RelayTests
    {
        private static V2Relay NewRelay(out V2Game g, out V2FieldLayout f, bool buy = true, ulong seed = 61UL)
        {
            g = new V2Game(V2WorldConfig.Default(seed));
            f = V2FieldLayout.Build(g.World, g.Specs, V2FieldConfig.Default());
            f.BindLedger(g.Ledger);
            g.Wallet.TryAdd(1_000_000_000_00L);
            if (buy)
            {
                Assert.That(g.TryBuy("relay"), Is.EqualTo(V2PurchaseResult.Ok));
            }

            return new V2Relay(g, f);
        }

        /// <summary>An object of the start belt with a neighbour: a shot at it always has something to send.</summary>
        private static int Target(V2Game g) => Enumerable.Range(0, g.Ledger.OriginalCount).First(id => g.Ledger.SizeOf(id) == V2SizeClass.Small);

        private static V2RelayResult Fire(V2Relay r, V2FieldLayout f, int id, List<int> sent) => r.TryFire(f.X[id], f.Y[id], f.Z[id], f.X[id], f.Y[id], f.Z[id], sent);

        [Test]
        public void Shot_RecyclesTheGroupAtOnce_PaysOnce_CountsAsManual_AndStartsTheRecharge()
        {
            var r = NewRelay(out var g, out var f);
            var sent = new List<int>();
            int id = Target(g);
            long before = g.Wallet.TotalEarnedCents;
            Assert.That(r.Ready, Is.True);
            Assert.That(Fire(r, f, id, sent), Is.EqualTo(V2RelayResult.Sent));
            Assert.That(sent, Does.Contain(id));
            Assert.That(sent.Count, Is.InRange(1, (int)g.Stats[V2Stat.RelayMaxPieces]));
            Assert.That(sent.All(p => g.Ledger.StateOf(p) == V2PieceState.Burned), Is.True, "nothing waits in a backpack or a queue");
            long expected = sent.Sum(p => g.Specs[p].BaseCreditsCents + (g.Specs[p].Rare == V2Rare.None ? 0 : g.World.RareDef(g.Specs[p].Rare).BonusCents));
            Assert.That(g.Wallet.TotalEarnedCents - before, Is.EqualTo(expected));
            Assert.That(g.Tank.TotalProducedMilli, Is.EqualTo(sent.Sum(p => g.Specs[p].BaseFuelMilli)));
            Assert.That(g.ManualOriginalsBurned, Is.EqualTo(sent.Count));
            Assert.That(r.SecondsLeft, Is.EqualTo(g.Stats[V2Stat.RelayCooldownSec]).Within(1e-6));
        }

        [Test]
        public void RepeatedInput_WhileRecharging_SendsNothing_AndTheRechargeRunsOnGameTime()
        {
            var r = NewRelay(out var g, out var f);
            var sent = new List<int>();
            int id = Target(g);
            Fire(r, f, id, sent);
            long earned = g.Wallet.TotalEarnedCents;
            int next = Target(g.Ledger, g);
            for (int i = 0; i < 10; i++)
            {
                Assert.That(Fire(r, f, next, sent), Is.EqualTo(V2RelayResult.Recharging));
                Assert.That(sent, Is.Empty);
            }

            Assert.That(g.Wallet.TotalEarnedCents, Is.EqualTo(earned));
            double cd = r.CooldownSec;
            g.Advance(cd * 0.5);
            Assert.That(r.CooldownFraction, Is.EqualTo(0.5).Within(1e-6));
            Assert.That(r.Ready, Is.False);
            g.Advance(cd * 0.5 + 0.01);
            Assert.That(Fire(r, f, next, sent), Is.EqualTo(V2RelayResult.Sent));
        }

        private static int Target(V2Ledger l, V2Game g) =>
            Enumerable.Range(0, g.Ledger.OriginalCount).First(id => l.StateOf(id) == V2PieceState.InWorld && l.SizeOf(id) == V2SizeClass.Small);

        [Test]
        public void DroneTargetsAndHeldObjects_AreNeverTaken_AndAnEmptyShotKeepsTheCharge()
        {
            var r = NewRelay(out var g, out var f);
            int id = Target(g);
            var group = new List<int>();
            r.Select(f.X[id], f.Y[id], f.Z[id], group);
            const int drone = V2DroneFleet.CollectorOwnerBase + 1;
            // every free object in the beam becomes a drone's: some reserved, some already on board
            var all = new List<int>();
            f.QuerySphere(f.X[id], f.Y[id], f.Z[id], (float)g.Stats[V2Stat.RelayRadiusM], p => all.Add(p));
            for (int i = 0; i < all.Count; i++)
            {
                Assert.That(i % 2 == 0 ? g.Ledger.TryReserve(all[i], drone) : g.Ledger.TryPickUp(all[i], drone), Is.True);
            }

            var sent = new List<int>();
            Assert.That(group, Is.Not.Empty);
            Assert.That(Fire(r, f, id, sent), Is.EqualTo(V2RelayResult.NothingInBeam));
            Assert.That(sent, Is.Empty);
            Assert.That(r.Ready, Is.True, "no charge used");
            Assert.That(g.Ledger.BurnedOriginals, Is.EqualTo(0));
            Assert.That(all.All(p => g.Ledger.OwnerOf(p) == drone), Is.True, "still the drone's");

            // the drone releases one: only that one is sent
            Assert.That(g.Ledger.TryRelease(all[0], drone), Is.True);
            bool fits = V2ToolRules.CanTake(V2ToolRules.ReachOf(V2Tool.Relay, g.Stats), g.Ledger, all[0]);
            Assert.That(Fire(r, f, id, sent), Is.EqualTo(fits ? V2RelayResult.Sent : V2RelayResult.NothingInBeam));
            Assert.That(sent.Count, Is.EqualTo(fits ? 1 : 0));
        }

        [Test]
        public void NotOwned_OutOfRange_AndBadCoordinates_AreRefusedWithoutSideEffects()
        {
            var locked = NewRelay(out var g0, out var f0, false);
            var sent = new List<int>();
            Assert.That(Fire(locked, f0, Target(g0), sent), Is.EqualTo(V2RelayResult.NotOwned));
            var r = NewRelay(out var g, out var f);
            int id = Target(g);
            float far = (float)g.Stats[V2Stat.RelayRangeM] + 1f;
            Assert.That(r.TryFire(f.X[id] + far, f.Y[id], f.Z[id], f.X[id], f.Y[id], f.Z[id], sent), Is.EqualTo(V2RelayResult.OutOfRange));
            Assert.That(r.TryFire(float.NaN, 0f, 0f, f.X[id], f.Y[id], f.Z[id], sent), Is.EqualTo(V2RelayResult.OutOfRange));
            Assert.That(r.Ready, Is.True);
            Assert.That(g.Ledger.BurnedOriginals, Is.EqualTo(0));
        }

        [Test]
        public void SaveAndLoad_KeepTheRecharge_ACorruptClockCannotLockTheRelay()
        {
            var r = NewRelay(out var g, out var f);
            g.Advance(500.0);
            Fire(r, f, Target(g), new List<int>());
            g.Advance(3.0);
            double left = r.SecondsLeft;
            Assert.That(left, Is.GreaterThan(1.0));
            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(g.CaptureSave()), out var d, out string err), Is.True, err);
            var g2 = V2Game.TryRestore(d, out err);
            Assert.That(g2, Is.Not.Null, err);
            var r2 = new V2Relay(g2, f);
            Assert.That(r2.SecondsLeft, Is.EqualTo(left).Within(1e-6));
            foreach (double bad in new[] { double.NaN, double.PositiveInfinity, 1e12, -5.0 })
            {
                d.RelayReadyAt = bad;
                var g3 = V2Game.TryRestore(d, out err);
                Assert.That(g3, Is.Not.Null, err);
                Assert.That(new V2Relay(g3, f).SecondsLeft, Is.InRange(0.0, V2StatBlock.Start()[V2Stat.RelayCooldownSec]), "value " + bad);
            }
        }

        [Test]
        public void RelayAlone_CanFinishTheField_TheLastShotTriggersTheEnding()
        {
            var r = NewRelay(out var g, out var f);
            while (g.TryBuy("relay_radius") == V2PurchaseResult.Ok || g.TryBuy("relay_capacity") == V2PurchaseResult.Ok || g.TryBuy("relay_cooldown") == V2PurchaseResult.Ok)
            {
            }

            var sent = new List<int>();
            for (int id = 0; id < g.Ledger.OriginalCount; id++)
            {
                if (g.Ledger.StateOf(id) != V2PieceState.InWorld)
                {
                    continue;
                }

                while (g.Ledger.StateOf(id) == V2PieceState.InWorld)
                {
                    Assert.That(Fire(r, f, id, sent), Is.EqualTo(V2RelayResult.Sent), "object " + id + " (" + g.Ledger.SizeOf(id) + ")");
                    g.Advance(r.CooldownSec + 0.01);
                }
            }

            Assert.That(g.Ledger.BurnedOriginals, Is.EqualTo(100000));
            Assert.That(g.Endgame.State, Is.EqualTo(V2EndState.Ready));
        }
    }
}
