using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>V2.3: the shared "can this tool take it" rule behind the hover prompt, the scanner highlight and the tools.</summary>
    public sealed class V2ToolRulesTests
    {
        private static readonly V2ToolReach Hands = new V2ToolReach(V2SizeClass.Small, V2SizeClass.Small, false);
        private static readonly V2ToolReach Magnet = new V2ToolReach(V2SizeClass.Small, V2SizeClass.Medium, true);
        private static readonly V2ToolReach Net = new V2ToolReach(V2SizeClass.Small, V2SizeClass.Medium, false);
        private static readonly V2ToolReach Grabber = new V2ToolReach(V2SizeClass.Large, V2SizeClass.Large, false);

        [Test]
        public void Magnet_TakesOnlyMetal_EvenWhenTheSizeFits()
        {
            Assert.That(V2ToolRules.Fits(Magnet, V2SizeClass.Small, true), Is.True);
            Assert.That(V2ToolRules.Fits(Magnet, V2SizeClass.Small, false), Is.False, "a non-metal object is never shown as available to the magnet");
            Assert.That(V2ToolRules.Refusal(Magnet, V2SizeClass.Medium, false), Is.EqualTo(V2TakeRefusal.NotMetal));
            Assert.That(V2ToolRules.Fits(Net, V2SizeClass.Small, false), Is.True, "the net takes every material");
        }

        [Test]
        public void SizeAndPower_AreRespected_AndTheGrabberIsForLargeObjects()
        {
            Assert.That(V2ToolRules.Refusal(Hands, V2SizeClass.Medium, false), Is.EqualTo(V2TakeRefusal.TooBig));
            Assert.That(V2ToolRules.Refusal(Net, V2SizeClass.Large, true), Is.EqualTo(V2TakeRefusal.TooBig));
            Assert.That(V2ToolRules.Refusal(Grabber, V2SizeClass.Small, true), Is.EqualTo(V2TakeRefusal.TooSmallForGrabber));
            Assert.That(V2ToolRules.Refusal(Grabber, V2SizeClass.Huge, true), Is.EqualTo(V2TakeRefusal.TooBig), "huge needs the grabber's power upgrade");
            Assert.That(V2ToolRules.Fits(Grabber, V2SizeClass.Large, false), Is.True);
        }

        [Test]
        public void OnlyFreeObjects_AreTakeable_NotReservedHeldOrBurned()
        {
            var g = new V2Game(V2WorldConfig.Default(3UL, 50));
            int small = -1;
            for (int id = 0; id < g.Ledger.OriginalCount && small < 0; id++)
            {
                if (g.Ledger.SizeOf(id) == V2SizeClass.Small)
                {
                    small = id;
                }
            }

            Assert.That(V2ToolRules.CanTake(Hands, g.Ledger, small), Is.True);
            Assert.That(g.Ledger.TryReserve(small, 7), Is.True); // a drone's target
            Assert.That(V2ToolRules.CanTake(Hands, g.Ledger, small), Is.False, "reserved by a drone: never highlighted, never taken");
            Assert.That(g.Ledger.TryRelease(small, 7), Is.True);
            Assert.That(g.Ledger.TryPickUp(small, 1), Is.True);
            Assert.That(V2ToolRules.CanTake(Hands, g.Ledger, small), Is.False, "already held");
            g.DeliverAll(new System.Collections.Generic.List<int> { small }, 1);
            Assert.That(V2ToolRules.CanTake(Hands, g.Ledger, small), Is.False, "burned");
        }
    }
}
