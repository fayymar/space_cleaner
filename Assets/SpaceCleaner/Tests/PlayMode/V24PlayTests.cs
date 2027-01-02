using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Gameplay;
using SpaceCleaner.Gameplay.V2;
using UnityEngine;
using UnityEngine.Rendering.Universal;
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
            for (float z = 1f; z <= 7f; z += 0.5f)
            {
                var p = ship.TransformPoint(new Vector3(0f, 1f, z));
                Assert.IsFalse(Physics.CheckSphere(p, 0.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !PlayerNear(p), "free centre at z " + z);
            }

            foreach (float x in new[] { -1.9f, 0f, 1.9f })
            {
                var from = ship.TransformPoint(new Vector3(x, 1.8f, 6.5f));
                Assert.IsTrue(Physics.Raycast(from, ship.forward, out var hit, 3.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));
                Assert.IsNotNull(hit.collider.GetComponentInParent<V2ShopTerminal>(), "x " + x);
            }
        }

        [UnityTest]
        public IEnumerator Hall_IsCompact_AndFitsTheHullItIsSeenIn()
        {
            yield return Build();
            var ship = _root.transform.root.GetComponentInChildren<MotherShip>().transform;
            var layout = ShipLayout.Of(ship);
            Assert.IsTrue(layout.Compact);
            Assert.Less(layout.HalfWidth, PrototypeWorldBuilder.HallHalfWidth * 0.5f);
            Assert.IsTrue(ship.Find("Hall/HallVolume").GetComponent<OxygenZone>().Contains(ship.TransformPoint(V2WorldBuilder.SpawnLocal)), "the player starts inside");
            if (V24HallArt.StationScreen(out var centre, out _))
            {
                Assert.That(centre.y, Is.InRange(1.6f, 2.1f), "the middle of the console's screen is at eye level");
            }

            var hull = ArtLighting.ExternalHullBounds("ship:exterior");
            if (hull.HasValue)
            {
                Assert.Less(layout.HalfWidth, hull.Value.max.x, "not wider than the ship seen from outside");
                Assert.Less(layout.Length, hull.Value.max.z);
                Assert.Less(layout.Height, hull.Value.max.y);
            }
        }

        [UnityTest]
        public IEnumerator Hall_IsNotLitByTheLampsOfTheHull_ThroughItsWalls()
        {
            yield return Build();
            yield return null;
            var ship = _root.transform.root.GetComponentInChildren<MotherShip>().transform;
            var hall = ship.Find(V24HallArt.RootName);
            if (hall == null)
            {
                Assert.Ignore("the V2.4 hall is not built (no materials)");
            }

            foreach (var r in hall.GetComponentsInChildren<Renderer>(true))
            {
                Assert.AreEqual(ArtLighting.InteriorLayer, r.renderingLayerMask, r.name);
            }

            foreach (string lamp in new[] { "NavLight_Port", "NavLight_Starboard", "EngineGlow_L", "EngineGlow_R" })
            {
                var l = ship.Find(lamp);
                Assert.IsNotNull(l, lamp);
                Assert.AreEqual(ArtLighting.ExteriorLayer, (uint)l.GetComponent<UniversalAdditionalLightData>().renderingLayers, lamp);
            }

            var fill = _root.transform.root.GetComponentsInChildren<Light>(true);
            foreach (var l in fill)
            {
                if (l.name == ToolViewModel.FillLightName)
                {
                    Assert.AreEqual(0u, (uint)l.GetComponent<UniversalAdditionalLightData>().renderingLayers & ArtLighting.InteriorLayer, "the gloves' light stays off the walls");
                }
            }

            var room = ship.Find("Hall/HallLight0").GetComponent<UniversalAdditionalLightData>();
            Assert.AreNotEqual(0u, (uint)room.renderingLayers & ArtLighting.InteriorLayer, "the hall's own lamp lights it");
        }

        [UnityTest]
        public IEnumerator InnerDoor_IsClosedFromSpace_AndOpenInside()
        {
            yield return Build();
            var ship = _root.transform.root.GetComponentInChildren<MotherShip>().transform;
            var door = ship.GetComponentInChildren<V24InnerDoor>();
            if (door == null)
            {
                Assert.Ignore("no airlock door model or no ready-made hull");
            }

            Assert.AreEqual(0, door.GetComponentsInChildren<Collider>(true).Length, "scenery only");
            yield return new WaitForSeconds(1.2f);
            Assert.AreEqual(1f, door.Opening, 1e-3f, "the player starts in the hall");
            _root.Player.Teleport(ship.TransformPoint(new Vector3(0f, 1.5f, -20f)), ship.eulerAngles.y, 0f);
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(0f, door.Opening, 1e-3f, "closed while the hall is not drawn");
        }

        [UnityTest]
        public IEnumerator Tools_AreHiddenInTheHudUntilBought_AndTheirKeysDoNothing()
        {
            yield return Build();
            var hud = _root.transform.root.GetComponentInChildren<V2HudCanvas>();
            yield return null;
            yield return null;
            Assert.IsTrue(hud.SlotVisible(V2Tool.Hands));
            for (int i = 1; i < V2Root.ToolCount; i++)
            {
                Assert.IsFalse(hud.SlotVisible((V2Tool)i), ((V2Tool)i).ToString());
            }

            _input.Press(new PlayerInputFrame { ToolSlotPressed = (int)V2Tool.Net + 1 });
            yield return null;
            yield return null;
            Assert.AreEqual(V2Tool.Hands, _root.SelectedTool);
            _root.Game.Wallet.TryAdd(1_000_000_00L);
            Assert.IsTrue(_root.TryBuy("gravity"));
            yield return null;
            yield return null;
            Assert.IsTrue(hud.SlotVisible(V2Tool.Gravity));
            Assert.IsFalse(hud.SlotVisible(V2Tool.Net));
        }

        [UnityTest]
        public IEnumerator Shop_IsPreparedInSmallSteps_BeforeItIsOpened()
        {
            yield return Build();
            var hud = _root.GetComponent<V2Hud>();
            for (int i = 0; i < 300 && !hud.WarmedUp; i++)
            {
                yield return null;
            }

            if (Application.isBatchMode && !hud.WarmedUp)
            {
                Assert.Ignore("no OnGUI without a screen: the styles are never made");
            }

            Assert.IsTrue(hud.WarmedUp);
            foreach (var it in _root.Game.Catalog.Items)
            {
                Assert.IsFalse(HudIconTexture.Prepare(V2Hud.IconOf(it), 256), it.Id + " is ready");
            }
        }

        [UnityTest]
        public IEnumerator Pda_RaisesTheLeftWrist_OnTabAndOnQ()
        {
            yield return Build();
            var vm = Object.FindAnyObjectByType<ToolViewModel>();
            foreach (var key in new[] { new PlayerInputFrame { InventoryPressed = true }, new PlayerInputFrame { PdaPressed = true } })
            {
                _input.Press(key);
                for (float t = 0f; t < 2f && vm.PdaRaise < 1f; t += Time.unscaledDeltaTime)
                {
                    yield return null;
                }

                yield return null;
                Assert.IsTrue(_root.StatsOpen);
                Assert.AreEqual(1f, vm.PdaRaise, 0.001f, "the wrist is up");
                Assert.AreEqual(ToolViewModel.HandAction.Pda, vm.LeftAction);
                _input.Press(key);
                yield return null;
                yield return null;
                Assert.IsFalse(_root.StatsOpen);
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
            Assert.LessOrEqual(door.LeafReach, V24AirlockDoor.HousingReach, "an open leaf is inside the wall");
            var from = ship.TransformPoint(new Vector3(0f, 1.5f, -6f));
            Assert.IsFalse(Physics.SphereCast(from, 0.4f, -ship.forward, out var hit, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider.transform.IsChildOf(ship), "the passage is free");
        }

        [UnityTest]
        public IEnumerator FromTheHall_OnlyTheFieldInTheAirlockIsDrawn()
        {
            yield return Build();
            var door = _root.transform.root.GetComponentInChildren<V24AirlockDoor>();
            var ship = door.transform.parent;
            bool was = V2FieldView.DoorwayCulling;
            try
            {
                // near the airlock wall, facing it: the door is open, most of the field is behind the wall
                _root.Player.Teleport(ship.TransformPoint(new Vector3(0f, 0.2f, 1f)), ship.eulerAngles.y + 180f, 0f);
                for (float t = 0f; t < 2f && door.Opening < 1f; t += Time.deltaTime)
                {
                    yield return null;
                }

                Assert.AreEqual(1f, door.Opening, 0.001f);
                V2FieldView.DoorwayCulling = false;
                yield return null;
                yield return null;
                int all = _root.FieldView.DrawnInstances;
                V2FieldView.DoorwayCulling = true;
                yield return null;
                yield return null;
                int open = _root.FieldView.DrawnInstances;
                Assert.Greater(open, 0, "the field still shows through the open airlock");
                Assert.Less(open, all, "the field behind the wall is skipped");

                // at the console, facing the airlock: the door has closed
                _root.Player.Teleport(ship.TransformPoint(new Vector3(0f, 0.2f, 6.5f)), ship.eulerAngles.y + 180f, 0f);
                for (float t = 0f; t < 2f && (t < 0.1f || door.Opening > 0f); t += Time.deltaTime)
                {
                    yield return null;
                }

                yield return null;
                Assert.AreEqual(0f, door.Opening, 0.001f);
                Assert.AreEqual(0, _root.FieldView.DrawnInstances, "nothing shows through a closed airlock");
            }
            finally
            {
                V2FieldView.DoorwayCulling = was;
            }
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
