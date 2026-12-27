using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Gameplay.V2;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>The shop's reactions to a purchase and a refusal, and the hologram of the selected item.</summary>
    public sealed partial class V2PlayTests
    {
        [UnityTest]
        public IEnumerator ShopFeel_NeverBlocksTheNextPurchase_AndEndsOnTheRealSum()
        {
            yield return Build();
            BuyAll();
            var hud = _root.GetComponent<V2Hud>();
            _root.SetShopOpen(true);
            hud.OpenShopItem("backpack");
            yield return null;
            Assert.IsTrue(hud.BuySelected());
            Assert.IsTrue(hud.BuySelected(), "the next level at once, in the same frame");
            Assert.AreEqual(2, _root.Game.Shop.LevelOf("backpack"));
            Assert.Greater(hud.ShopFeel.CreditsShown(_root.Game.Wallet.CreditsCents), _root.Game.Wallet.CreditsCents);
            yield return new WaitForSecondsRealtime((float)V2ShopFeel.Longest + 0.1f);
            Assert.AreEqual(_root.Game.Wallet.CreditsCents, hud.ShopFeel.CreditsShown(_root.Game.Wallet.CreditsCents));
            _root.SetShopOpen(false);
        }

        [UnityTest]
        public IEnumerator ShopFeel_ARefusal_TakesNothing_AndMarksTheMissingSum()
        {
            yield return Build();
            var hud = _root.GetComponent<V2Hud>();
            _root.SetShopOpen(true);
            hud.OpenShopItem("gravity");
            yield return null;
            long credits = _root.Game.Wallet.CreditsCents;
            Assert.IsFalse(hud.BuySelected(), "a new run cannot afford it");
            Assert.AreEqual(credits, _root.Game.Wallet.CreditsCents);
            Assert.AreEqual(0, _root.Game.Shop.LevelOf("gravity"));
            Assert.Greater(hud.ShopFeel.Missing("gravity"), 0);
            _root.SetShopOpen(false);
        }

        [UnityTest]
        public IEnumerator Hologram_HasAModelForEveryItem_AndIsDrawnOnlyWhileTheShopIsOpen()
        {
            yield return Build();
            var hud = _root.GetComponent<V2Hud>();
            foreach (var it in _root.Game.Catalog.Items)
            {
                Assert.IsNotNull(V2ShopHologram.RoleOf(it.Id), it.Id);
            }

            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Assert.Ignore("no graphics device: nothing can be drawn");
            }

            hud.OpenShopItem("net");
            for (int i = 0; i < 300 && !hud.WarmedUp; i++)
            {
                yield return null; // the preparation draws every model once
            }

            int before = hud.Hologram.Drawn;
            yield return null;
            yield return null;
            Assert.LessOrEqual(hud.Hologram.Drawn - before, hud.WarmedUp ? 0 : 2, "closed shop");
            _root.SetShopOpen(true);
            foreach (var it in _root.Game.Catalog.Items)
            {
                hud.OpenShopItem(it.Id);
                before = hud.Hologram.Drawn;
                yield return null;
                yield return null;
                Assert.Greater(hud.Hologram.Drawn, before, it.Id);
                var p = hud.Hologram.PartPoint(0, it.Id);
                Assert.That(p.x, Is.InRange(0f, 1f), it.Id);
                Assert.That(p.y, Is.InRange(0f, 1f), it.Id);
            }

            _root.SetShopOpen(false);
        }

        /// <summary>Layout A: the upgrade cards of one item stand apart and leave the middle free for the hologram.</summary>
        [Test]
        public void ShopCards_NeverOverlap()
        {
            var catalog = V2ShopCatalog.CreateDefault();
            var middle = new Rect(790f, 176f, 600f, 600f);
            foreach (var a in catalog.Items)
            {
                if (a.Category == V2ShopCategory.Gear || a.Category == V2ShopCategory.Furnace)
                {
                    continue; // their screens have no cards around a hologram
                }

                var ra = V2Hud.PlaceOf(a);
                Assert.IsFalse(ra.Overlaps(middle), a.Id);
                foreach (var b in catalog.Items)
                {
                    if (a != b && V2Hud.StageItem(a) == V2Hud.StageItem(b))
                    {
                        Assert.IsFalse(ra.Overlaps(V2Hud.PlaceOf(b)), a.Id + " / " + b.Id);
                    }
                }
            }
        }

        /// <summary>"Take apart": the Graviton has five parts, every upgrade belongs to exactly one of them, the other tools stay whole.</summary>
        [Test]
        public void Graviton_CanBeTakenApart_OtherToolsStayWhole()
        {
            var hologram = new V2ShopHologram();
            var catalog = V2ShopCatalog.CreateDefault();
            foreach (var it in catalog.Items)
            {
                bool graviton = V2Hud.StageItem(it) == "graviton";
                Assert.AreEqual(graviton, hologram.CanOpen(it.Id), it.Id);
                if (graviton)
                {
                    int owners = 0;
                    foreach (var section in hologram.SectionsOf(it.Id))
                    {
                        owners += section.Item == it.Id ? 1 : 0;
                    }

                    Assert.AreEqual(1, owners, it.Id);
                }
            }

            Assert.AreEqual(5, hologram.SectionsOf("graviton").Length);
            Assert.IsFalse(hologram.IsOpen(0));
            hologram.Toggle(0);
            Assert.IsTrue(hologram.IsOpen(0));
            hologram.Dispose();
        }
    }
}
