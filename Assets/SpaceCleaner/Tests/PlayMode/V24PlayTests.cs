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

        [Test]
        public void EveryRareFind_HasItsApprovedModels()
        {
            foreach (V2Rare r in System.Enum.GetValues(typeof(V2Rare)))
            {
                var roles = V2FieldView.RareRoles(r);
                Assert.AreEqual(r == V2Rare.None, roles.Count == 0, r.ToString());
                foreach (string role in roles)
                {
                    Assert.IsNotNull(ArtLibrary.Active.Find(role), r + ": " + role);
                }
            }
        }

        [Test]
        public void JunkyardPieces_JoinTheirCategories_WithFieldBudgets()
        {
            ArtLibrary.RegisterDebrisTypes(V2FieldView.LegacyTypeIds);
            var art = ArtLibrary.Active;
            int pieces = 0;
            foreach (var f in art.Families)
            {
                if (!f.Role.StartsWith("debrisv:") || !f.Name.StartsWith("Debris_Junk"))
                {
                    continue;
                }

                int type = System.Array.IndexOf(V2FieldView.LegacyTypeIds, f.Role.Split(':')[1]);
                Assert.GreaterOrEqual(type, 0, f.Role);
                var merged = art.Find(ArtLibrary.DebrisRole(type));
                foreach (var v in f.Variants)
                {
                    pieces++;
                    Assert.Contains(v, merged.Variants, f.Name);
                    Assert.IsNotNull(v.Hero, f.Name + " has the author's maps");
                    Assert.LessOrEqual(v.Lods[0].GetIndexCount(0) / 3, 1000u, f.Name);
                    Assert.LessOrEqual(v.Lods[v.Lods.Length - 1].GetIndexCount(0) / 3, 200u, f.Name);
                }
            }

            Assert.AreEqual(14, pieces);
        }

        [UnityTest]
        public IEnumerator Hall_UsesTheApprovedModels()
        {
            yield return Build();
            foreach (string role in new[] { V24Props.OxygenTank, V24Props.CagedLight, V24Props.SecurityLight, V24Props.Pipes, V24Props.Cables, V24Props.CorridorWall, V24Props.WallConsole, V24Props.Terminal })
            {
                Assert.IsTrue(V24Props.Has(role), role);
                string name = ArtLibrary.Active.Find(role).Name;
                var placed = System.Array.Find(_root.transform.root.GetComponentsInChildren<Transform>(true), t => t.name == name);
                Assert.IsNotNull(placed, name + " stands in the hall");
                Assert.IsEmpty(placed.GetComponentsInChildren<Collider>(true), name + " is scenery");
            }
        }

        [UnityTest]
        public IEnumerator AirlockDoor_OpensInTime_AndNeverBlocksThePassage()
        {
            yield return Build();
            var door = _root.transform.root.GetComponentInChildren<V24AirlockDoor>();
            Assert.IsNotNull(door);
            Assert.IsEmpty(door.GetComponentsInChildren<Collider>(true));
            door.Snap(false);
            var ship = door.transform.parent;
            _root.Player.Teleport(ship.TransformPoint(new Vector3(0f, 0.2f, -4f)), ship.eulerAngles.y + 180f, 0f);
            for (float t = 0f; t < 2f && door.Opening < 1f; t += Time.deltaTime)
            {
                yield return null;
            }

            Assert.AreEqual(1f, door.Opening, 0.001f);
            var from = ship.TransformPoint(new Vector3(0f, 1.5f, -6f));
            Assert.IsFalse(Physics.SphereCast(from, 0.4f, -ship.forward, out var hit, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider.transform.IsChildOf(ship), "the passage is free");
        }

        [UnityTest]
        public IEnumerator Recycler_ShowsThePortalParts_AndKeepsItsIntake()
        {
            yield return Build();
            foreach (string role in new[] { V24Props.RecyclerGateway, V24Props.RecyclerPortal, V24Props.RecyclerRotor, V24Props.RecyclerGate })
            {
                Assert.IsTrue(V24Props.Has(role), role);
            }

            var furnace = _root.transform.root.GetComponentInChildren<V2FurnaceIntake>().transform.parent;
            var intake = furnace.Find("Intake");
            Assert.AreEqual(-2.6f, intake.localPosition.z, 0.001f);
            var parts = furnace.GetComponentInChildren<V24Recycler>();
            if (parts != null) // needs the V2.3 furnace of the local art overlay
            {
                Assert.IsEmpty(parts.GetComponentsInChildren<Collider>(true));
            }
        }

        private bool PlayerNear(Vector3 p) => Vector3.Distance(_root.Player.transform.position, p) < 2.5f;
    }
}
