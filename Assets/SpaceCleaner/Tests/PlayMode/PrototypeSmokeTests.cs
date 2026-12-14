using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// End-to-end smoke tests of the core loop (M1 rules, updated for M2) in a running game world.
    /// </summary>
    public class PrototypeSmokeTests : PrototypeWorldFixture
    {
        [UnityTest]
        public IEnumerator World_StartsWith300Debris_AndAllCoreObjects()
        {
            yield return BuildWorld();
            Assert.That(Root.Session, Is.Not.Null);
            Assert.That(Root.Field.Pieces.Count, Is.EqualTo(Root.Session.ExplicitSpawns.Count), "One object per explicit piece, wreck parts of every sector included.");
            Assert.That(Root.Field.VisibleCount, Is.EqualTo(300), "Wreck parts stay hidden until they are cut off.");
            Assert.That(Root.Player, Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<IncineratorStation>(), Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<ShopTerminal>(), Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<PilotConsole>(), Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<HudView>(), Is.Not.Null);
            Assert.That(Root.Ship, Is.Not.Null);
            Assert.That(Camera.main, Is.Not.Null);
            Assert.That(Root.PlayerInCapsule, Is.True, "The player starts inside the capsule.");
            Assert.That(Root.PlayerInOxygenZone, Is.True);
            Assert.That(Root.Session.CapsuleLocation, Is.EqualTo(CapsuleLocation.DebrisField));
            Assert.That(Vector3.Distance(Root.Capsule.transform.position, Root.FieldDock.position), Is.LessThan(0.01f));
            Assert.That(Root.Player.Mode, Is.EqualTo(PlayerMoveMode.Flying), "The capsule cabin has no gravity.");
        }

        [UnityTest]
        public IEnumerator W_FlyesAlongLookDirection_ThenStabilizesWhenReleased()
        {
            yield return BuildWorld();
            var player = Root.Player;
            player.Teleport(new Vector3(0f, 30f, -30f), 180f, -40f); // look away from the capsule and upward
            Vector3 start = player.transform.position;

            InputScript.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f) };
            yield return WaitSeconds(1.2f);
            Vector3 moved = player.transform.position - start;
            Assert.That(moved.magnitude, Is.GreaterThan(2f), "W should accelerate the player.");
            Assert.That(moved.y, Is.GreaterThan(0.5f), "Looking up, W should climb.");
            Assert.That(moved.z, Is.LessThan(-0.5f), "Yaw 180 faces -Z.");

            InputScript.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f), Boost = true };
            yield return WaitSeconds(1.5f);
            float boosted = player.Velocity.magnitude;
            Assert.That(boosted, Is.GreaterThan(Root.Config.Flight.MaxSpeed * 1.2f), "Shift boosts above cruise speed.");

            InputScript.Held = default;
            yield return WaitSeconds(4f);
            Assert.That(player.Velocity.magnitude, Is.LessThan(0.05f), "Releasing keys brakes to a stop.");
        }

        [UnityTest]
        public IEnumerator MouseLook_ChangesYawAndPitch_WithoutRoll()
        {
            yield return BuildWorld();
            var before = Root.Player.Look;
            Press(new PlayerInputFrame { LookDelta = new Vector2(100f, 50f) });
            yield return null;
            yield return null;
            var after = Root.Player.Look;
            Assert.That(after.Yaw, Is.Not.EqualTo(before.Yaw));
            Assert.That(after.Pitch, Is.LessThan(before.Pitch), "Mouse up looks up (negative pitch).");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(Root.Player.Head.eulerAngles.z, 0f)), Is.LessThan(0.01f), "No roll.");
        }

        [UnityTest]
        public IEnumerator SpaceAndCtrl_MoveVertically()
        {
            yield return BuildWorld();
            var player = Root.Player;
            player.Teleport(new Vector3(0f, 20f, -20f), 0f, 0f);
            float y0 = player.transform.position.y;
            InputScript.Held = new PlayerInputFrame { Vertical = 1f };
            yield return WaitSeconds(1f);
            Assert.That(player.transform.position.y, Is.GreaterThan(y0 + 1f));
            InputScript.Held = new PlayerInputFrame { Vertical = -1f };
            yield return WaitSeconds(2.5f);
            Assert.That(player.Velocity.y, Is.LessThan(-1f));
        }

        /// <summary>M12: holding F toggles the lamp (a short press fires the scanner instead, see M12SmokeTests).</summary>
        [UnityTest]
        public IEnumerator Flashlight_TogglesWithF()
        {
            yield return BuildWorld();
            Assert.That(Root.Flashlight.IsOn, Is.False);
            InputScript.Held = new PlayerInputFrame { FlashlightHeld = true };
            yield return WaitSeconds(GameSettings.LongPressSeconds + 0.2f);
            InputScript.Held = default;
            yield return null;
            Assert.That(Root.Flashlight.IsOn, Is.True);
            InputScript.Held = new PlayerInputFrame { FlashlightHeld = true };
            yield return WaitSeconds(GameSettings.LongPressSeconds + 0.2f);
            InputScript.Held = default;
            yield return null;
            Assert.That(Root.Flashlight.IsOn, Is.False);
        }

        [UnityTest]
        public IEnumerator LookingAtDebris_AndPressingE_CollectsIt()
        {
            yield return BuildWorld();
            Vector3 target = Root.Field.Get(42).transform.position;
            PlaceAndLookAt(target + new Vector3(0f, -PlayerController.EyeOffset, -2.5f), target); // eyes level with piece 42, facing +Z
            yield return new WaitForFixedUpdate();
            yield return null;
            yield return null;

            // Usually piece 42 itself; in a dense cluster a nearer piece on the same line may win.
            var aimed = Root.Interactor.Target as DebrisPiece;
            Assert.That(aimed, Is.Not.Null, "The crosshair should find debris.");
            Press(new PlayerInputFrame { InteractPressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.Session.Ledger.GetLocation(aimed.DebrisId), Is.EqualTo(DebrisLocation.Carried));
            Assert.That(Root.Session.Inventory.Count, Is.EqualTo(1));
            yield return WaitSeconds(Root.Config.CollectFlightSeconds + 0.2f);
            Assert.That(aimed.gameObject.activeSelf, Is.False, "Collected debris flies into the suit and disappears.");
            Assert.That(Root.Field.VisibleCount, Is.EqualTo(299));
        }

        [UnityTest]
        public IEnumerator FullLoop_CollectToLimit_Recycle_BuyUpgrade()
        {
            yield return BuildWorld();
            var s = Root.Session;
            int id = 0;
            long earned = 0;
            long recycledUnits = 0;
            while (s.Wallet.Credits < 20)
            {
                while (Root.TryCollectDebris(id) == CollectOutcome.Collected)
                {
                    id++;
                }

                Assert.That(Root.TryCollectDebris(id), Is.EqualTo(CollectOutcome.InventoryFull), "Limit reached.");
                Assert.That(s.Inventory.UsedUnits + UnitsOf(id), Is.GreaterThan(s.Inventory.CapacityUnits), "The next piece really does not fit.");
                long units = s.Inventory.UsedUnits;
                var result = Root.RecycleCarried();
                Assert.That(result.Success, Is.True);
                Assert.That(result.Units, Is.EqualTo(units));
                Assert.That(result.Credits, Is.EqualTo(units * s.Balance.CreditsPerUnit));
                earned += result.Credits;
                recycledUnits += result.Units;
                Assert.That(id, Is.LessThan(60), "The first upgrade must be reachable within a few trips.");
            }

            yield return WaitSeconds(0.6f);
            Assert.That(s.Wallet.Credits, Is.EqualTo(earned));
            Assert.That(s.Wallet.Fuel, Is.EqualTo(recycledUnits * s.Balance.FuelPerUnit));
            Assert.That(Root.Field.VisibleCount, Is.EqualTo(300 - id));
            Assert.That(Root.TryBuyBranch(UpgradeEffectKind.InventoryCapacity), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.Inventory.CapacityUnits, Is.EqualTo(20));
            Assert.That(s.Wallet.Credits, Is.EqualTo(earned - 20));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        [UnityTest]
        public IEnumerator UsingTheIncineratorStation_WithE_RecyclesCargo()
        {
            yield return BuildWorld();
            Root.TryCollectDebris(1);
            Root.TryCollectDebris(2);
            long expected = (UnitsOf(1) + UnitsOf(2)) * Root.Session.Balance.CreditsPerUnit;
            var station = Object.FindAnyObjectByType<IncineratorStation>();
            Vector3 front = station.transform.position - station.transform.forward * 1.6f; // the burn mouth faces the cabin
            front.y = Root.SpawnPoint.position.y;
            PlaceAndLookAt(front, station.transform.position);
            yield return new WaitForFixedUpdate();
            yield return null;
            yield return null;
            Assert.That(Root.Interactor.Target, Is.SameAs(station));
            Press(new PlayerInputFrame { InteractPressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.Session.Wallet.Credits, Is.EqualTo(expected));
            Assert.That(Root.Session.Inventory.IsEmpty, Is.True);
        }

        [UnityTest]
        public IEnumerator OxygenRunsOut_PlayerRespawnsInCapsule_CarriedDebrisReturns()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Root.TryCollectDebris(5);
            Root.TryCollectDebris(6);
            yield return WaitSeconds(Root.Config.CollectFlightSeconds + 0.2f);
            Assert.That(Root.Field.Get(5).gameObject.activeSelf, Is.False);

            Root.Player.Teleport(new Vector3(0f, 40f, -40f), 0f, 0f); // far outside the capsule
            s.Oxygen.SetCurrent(0.3);
            yield return WaitSeconds(0.8f);

            Assert.That(s.Deaths, Is.EqualTo(1));
            Assert.That(s.Inventory.IsEmpty, Is.True);
            Assert.That(s.Ledger.GetLocation(5), Is.EqualTo(DebrisLocation.World));
            Assert.That(Root.Field.Get(5).gameObject.activeSelf, Is.True, "Returned debris is visible again.");
            Assert.That(Vector3.Distance(Root.Player.transform.position, Root.SpawnPoint.position), Is.LessThan(0.5f));
            Assert.That(s.Oxygen.Current, Is.GreaterThan(s.Oxygen.Capacity * 0.9));
        }

        [UnityTest]
        public IEnumerator Oxygen_DrainsOutside_AndRefillsInCapsule()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Root.Player.Teleport(new Vector3(0f, 30f, -30f), 0f, 0f);
            yield return WaitSeconds(1f);
            Assert.That(Root.PlayerInOxygenZone, Is.False);
            Assert.That(s.Oxygen.Current, Is.LessThan(s.Oxygen.Capacity - 0.5));
            Root.Player.Teleport(Root.SpawnPoint.position, 0f, 0f);
            yield return WaitSeconds(0.5f);
            Assert.That(Root.PlayerInCapsule, Is.True);
            Assert.That(s.Oxygen.Current, Is.EqualTo(s.Oxygen.Capacity).Within(1e-6));
        }

        [UnityTest]
        public IEnumerator SaveAndRestart_RestoresProgress_WithoutRegeneratingCleanedDebris()
        {
            yield return BuildWorld();
            // Collect until the cargo is full (bigger debris takes 2-3 units), then recycle.
            int collected = 0;
            while (Root.TryCollectDebris(collected) == CollectOutcome.Collected)
            {
                collected++;
            }

            Assert.That(collected, Is.GreaterThan(3));
            long units = Root.RecycleCarried().Units;
            Assert.That(Root.TryCollectDebris(50), Is.EqualTo(CollectOutcome.Collected));
            Root.Player.Teleport(new Vector3(3f, 4f, -5f), 90f, 10f);
            Assert.That(Root.SaveNow(), Is.True);
            Assert.That(File.Exists(Path.Combine(SaveDir, GameRoot.SaveFileName)), Is.True);

            DestroyWorld();
            yield return null;
            yield return BuildWorld();

            var s = Root.Session;
            Assert.That(s.Wallet.Credits, Is.EqualTo(units * s.Balance.CreditsPerUnit));
            Assert.That(s.Ledger.RecycledUnits, Is.EqualTo(units));
            Assert.That(s.Inventory.Items, Is.EqualTo(new[] { 50 }));
            Assert.That(Root.Field.Get(0).gameObject.activeSelf, Is.False, "Recycled debris must stay gone after loading.");
            Assert.That(Root.Field.Get(50).gameObject.activeSelf, Is.False, "Carried debris is not floating in space.");
            Assert.That(Root.Field.VisibleCount, Is.EqualTo(300 - collected - 1));
            Assert.That(Vector3.Distance(Root.Player.transform.position, new Vector3(3f, 4f, -5f)), Is.LessThan(0.1f));
            Assert.That(Root.Player.Look.Yaw, Is.EqualTo(90f).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator NewGame_FromPauseMenu_ResetsEverything()
        {
            yield return BuildWorld();
            Root.TryCollectDebris(0);
            Root.RecycleCarried();
            Root.SetPaused(true);
            Assert.That(Time.timeScale, Is.EqualTo(0f));
            Root.StartNewGame();
            yield return null;
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(Root.Session.Wallet.Credits, Is.EqualTo(0));
            Assert.That(Root.Session.Ledger.RecycledUnits, Is.EqualTo(0));
            yield return null;
            Assert.That(Root.Field.VisibleCount, Is.EqualTo(300));
        }

        [UnityTest]
        public IEnumerator Pause_StopsOxygenAndMovement()
        {
            yield return BuildWorld();
            Root.Player.Teleport(new Vector3(0f, 30f, -30f), 0f, 0f);
            yield return null;
            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.IsPaused, Is.True);
            double oxygen = Root.Session.Oxygen.Current;
            InputScript.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f) };
            Vector3 pos = Root.Player.transform.position;
            float end = Time.realtimeSinceStartup + 0.5f;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
            }

            Assert.That(Root.Session.Oxygen.Current, Is.EqualTo(oxygen));
            Assert.That(Vector3.Distance(pos, Root.Player.transform.position), Is.LessThan(0.01f));
            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.IsPaused, Is.False);
        }
    }
}
