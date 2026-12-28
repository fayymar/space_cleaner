using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>The developer menu's shortcuts leave a run that is valid, saveable and winnable.</summary>
    public sealed class V2DevToolsTests
    {
        private const int Owner = 1;

        private static V2Game NewGame() => new V2Game(V2WorldConfig.Default(11UL));

        private static V2FieldLayout FieldOf(V2Game g) => V2FieldLayout.Build(g.World, g.Specs, V2FieldConfig.For(g.LayoutVersion));

        private static V2Game Reload(V2Game g)
        {
            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(g.CaptureSave()), out var data, out string why), Is.True, why);
            var back = V2Game.TryRestore(data, out string error);
            Assert.That(back, Is.Not.Null, error);
            return back;
        }

        [Test]
        public void Credits_AreAddedAsEarned_AndBadAmountsAreRefused()
        {
            var g = NewGame();
            Assert.That(V2DevTools.AddCredits(g, 1_000_000), Is.True);
            Assert.That(g.Wallet.WholeCredits, Is.EqualTo(1_000_000));
            Assert.That(V2DevTools.AddCredits(g, 0), Is.False);
            Assert.That(V2DevTools.AddCredits(g, -5), Is.False);
            Assert.That(V2DevTools.AddCredits(g, long.MaxValue), Is.False);
            Assert.That(Reload(g).Wallet.WholeCredits, Is.EqualTo(1_000_000));
        }

        [Test]
        public void Tools_AndThenEverything_AreGrantedWithoutTouchingTheBalance()
        {
            var g = NewGame();
            V2DevTools.AddCredits(g, 123);
            Assert.That(V2DevTools.GrantTools(g), Is.EqualTo(5));
            Assert.That(V2DevTools.GrantTools(g), Is.EqualTo(0));
            foreach (var s in new[] { V2Stat.GravityUnlocked, V2Stat.NetUnlocked, V2Stat.GravitonUnlocked, V2Stat.PhaseUnlocked, V2Stat.RelayUnlocked })
            {
                Assert.That(g.Stats[s], Is.EqualTo(1.0), s.ToString());
            }

            V2DevTools.GrantEverything(g);
            var back = Reload(g);
            foreach (var item in g.Catalog.Items)
            {
                Assert.That(back.Shop.LevelOf(item.Id), Is.EqualTo(item.MaxLevel), item.Id);
            }

            Assert.That(back.Wallet.WholeCredits, Is.EqualTo(123));
        }

        [Test]
        public void Jumps_GoForwardOnly_BuyEquipment_AndTheLastOneWinsTheRun_EvenWithCargoInHands()
        {
            var g = NewGame();
            var field = FieldOf(g);
            Assert.That(V2DevTools.JumpTo(g, field, 0.25, Owner), Is.EqualTo(25_000));
            Assert.That(g.Shop.TotalPurchases, Is.GreaterThan(10));
            Assert.That(g.Wallet.TotalEarnedCents - g.Wallet.TotalSpentCents, Is.EqualTo(g.Wallet.CreditsCents));
            Assert.That(g.Meter.IdsPerMinute(g.PlaySeconds), Is.EqualTo(0.0), "a jump is not a rate");
            Assert.That(g.LastReceipts, Is.Empty);
            Assert.That(V2DevTools.JumpTo(g, field, 0.10, Owner), Is.EqualTo(0));
            Assert.That(V2DevTools.JumpTo(g, field, 0.25, Owner), Is.EqualTo(0));

            // the player and a drone hold something
            int held = 0;
            for (int p = 0; p < g.Ledger.OriginalCount && held < 2; p++)
            {
                if (g.Ledger.TryPickUp(p, held == 0 ? Owner : V2DroneFleet.CollectorOwnerBase + 1))
                {
                    held++;
                }
            }

            Assert.That(held, Is.EqualTo(2));
            int burned = g.Ledger.BurnedOriginals;
            var free = V2DevTools.WithoutCargo(g, out string error);
            Assert.That(free, Is.Not.Null, error);
            Assert.That(g.Ledger.BurnedOriginals, Is.EqualTo(burned), "the source run is unchanged");
            V2DevTools.JumpTo(free, field, 1.0, Owner);
            Assert.That(free.Ledger.BurnedOriginals, Is.EqualTo(100_000));
            Assert.That(free.ManualOriginalsBurned + free.AutomatedOriginalsBurned, Is.EqualTo(100_000));
            free.Advance(0.1);
            Assert.That(free.Endgame.State, Is.EqualTo(V2EndState.Ready));

            var back = Reload(free);
            Assert.That(back.Endgame.TryLaunch(back), Is.True);
            Assert.That(back.Endgame.Complete(back), Is.Not.Null);
        }
    }
}
