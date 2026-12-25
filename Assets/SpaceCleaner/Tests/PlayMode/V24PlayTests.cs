using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Gameplay;
using SpaceCleaner.Gameplay.V2;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>V2.4 presentation: the shop's five tabs, the settings screen, the relay's recharge on the HUD and the new hall.</summary>
    public sealed partial class V2PlayTests
    {
        [UnityTest]
        public IEnumerator Shop_HasFiveTabs_AndEveryCatalogItemIsInExactlyOne()
        {
            yield return Build();
            Assert.AreEqual(5, V2Hud.Tabs.Length);
            foreach (var item in _root.Game.Catalog.Items)
            {
                int n = 0;
                foreach (var tab in V2Hud.Tabs)
                {
                    n += tab == item.Category ? 1 : 0;
                }

                Assert.AreEqual(1, n, item.Id);
            }
        }

        [UnityTest]
        public IEnumerator Settings_OpenAndClose_PauseTheGame_WithoutTouchingTheRun()
        {
            yield return Build();
            long credits = _root.Game.Wallet.CreditsCents;
            _root.SetSettingsOpen(true);
            yield return null;
            Assert.IsTrue(_root.IsModalOpen);
            _root.SetSettingsOpen(false);
            yield return null;
            Assert.IsFalse(_root.SettingsOpen);
            Assert.AreEqual(credits, _root.Game.Wallet.CreditsCents);
        }

        [UnityTest]
        public IEnumerator Hall_IsSymmetricWithAFreeCentre_AndTheTerminalAnswersAcrossTheScreen()
        {
            yield return Build();
            if (!V24HallArt.MaterialsReady)
            {
                Assert.Ignore("the V2.4 materials are built in the Editor: Space Cleaner/V2/Build V2.4 interior materials");
            }

            var ship = _root.GetComponentInParent<Transform>().root.GetComponentInChildren<MotherShip>().transform;
            Assert.IsTrue(V24HallArt.IsBuilt(ship));
            for (float z = 1f; z <= 13.5f; z += 0.5f)
            {
                var p = ship.TransformPoint(new Vector3(0f, 1f, z));
                Assert.IsFalse(Physics.CheckSphere(p, 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !PlayerNear(p), "free centre at z " + z);
            }

            foreach (float x in new[] { -2.8f, 0f, 2.8f })
            {
                var from = ship.TransformPoint(new Vector3(x, 2f, 13f));
                Assert.IsTrue(Physics.Raycast(from, ship.forward, out var hit, 3.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));
                Assert.IsNotNull(hit.collider.GetComponentInParent<V2ShopTerminal>(), "x " + x);
            }
        }

        private bool PlayerNear(Vector3 p) => Vector3.Distance(_root.Player.transform.position, p) < 2.5f;
    }
}
