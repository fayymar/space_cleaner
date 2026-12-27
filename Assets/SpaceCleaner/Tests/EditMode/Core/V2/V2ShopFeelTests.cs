using System;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>The shop's reactions: short, never blocking, at most three flashes a second, and never a wrong sum at the end.</summary>
    public sealed class V2ShopFeelTests
    {
        private static V2ShopItem Item(string id) => V2ShopCatalog.CreateDefault().Find(id);

        [Test]
        public void Credits_RunDownToTheRealSum_WithinTheLimit()
        {
            var f = new V2ShopFeel();
            f.Bought(Item("backpack"), 1, 120_000);
            Assert.AreEqual(620_000, f.CreditsShown(500_000), "starts at the old sum");
            long last = long.MaxValue;
            for (double t = 0; t < V2ShopFeel.Longest; t += 0.05)
            {
                long shown = f.CreditsShown(500_000);
                Assert.LessOrEqual(shown, last);
                last = shown;
                f.Tick(0.05);
            }

            Assert.AreEqual(500_000, f.CreditsShown(500_000));
        }

        [Test]
        public void Credits_OfTwoQuickPurchases_AddUp()
        {
            var f = new V2ShopFeel();
            f.Bought(Item("backpack"), 1, 100_000);
            f.Tick(0.1);
            long before = f.CreditsShown(900_000);
            f.Bought(Item("backpack"), 2, 200_000);
            Assert.AreEqual(before, f.CreditsShown(700_000), "no jump at the second click");
            f.Tick(V2ShopFeel.Longest);
            Assert.AreEqual(700_000, f.CreditsShown(700_000));
        }

        [Test]
        public void EveryReaction_IsOverInTime()
        {
            var f = new V2ShopFeel();
            f.Bought(Item("net"), 1, 1);
            f.Refused("relay");
            f.Tick(V2ShopFeel.Longest);
            Assert.AreEqual(0, f.Flash("net"));
            Assert.AreEqual(1, f.LevelFill("net"));
            Assert.AreEqual(0, f.NewToolGlow("net"));
            Assert.AreEqual(0, f.Shake("relay"));
            Assert.AreEqual(0, f.Missing("relay"));
        }

        [Test]
        public void Flashes_StartAtMostThreeTimesASecond_HoweverFastTheBuying()
        {
            var f = new V2ShopFeel();
            int starts = 0;
            double last = 0;
            for (int i = 0; i < 100; i++) // ten seconds, a purchase every tenth of a second
            {
                f.Bought(Item("collector_count"), i + 1, 1);
                double v = f.Flash("collector_count");
                starts += v > last ? 1 : 0;
                last = v;
                f.Tick(0.1);
            }

            Assert.LessOrEqual(starts, 30);
            Assert.Greater(starts, 10, "but it does answer");
        }

        [Test]
        public void ARefusal_ShakesOnce_EvenWhenTheButtonIsHammered()
        {
            var f = new V2ShopFeel();
            int starts = 0;
            double last = 0;
            for (int i = 0; i < 100; i++)
            {
                f.Refused("net");
                double v = f.Missing("net");
                starts += v > last ? 1 : 0;
                last = v;
                Assert.LessOrEqual(Math.Abs(f.Shake("net")), 1);
                Assert.AreEqual(0, f.Shake("gravity"), "only the refused item");
                f.Tick(0.05);
            }

            Assert.LessOrEqual(starts, 15, "five seconds");
        }

        [Test]
        public void OnlyTheFirstLevelOfATool_CountsAsANewTool()
        {
            foreach (var it in V2ShopCatalog.CreateDefault().Items)
            {
                bool tool = it.Id == "gravity" || it.Id == "net" || it.Id == "graviton" || it.Id == "phase" || it.Id == "relay";
                Assert.AreEqual(tool, V2ShopFeel.IsNewTool(it, 1), it.Id);
                Assert.IsFalse(V2ShopFeel.IsNewTool(it, 2), it.Id);
            }
        }
    }
}
