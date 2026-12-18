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
    /// <summary>M2 in a running world: capsule cabin, autopilot, walking on the ship, shop, jetpack, saves.</summary>
    public class M2SmokeTests : PrototypeWorldFixture
    {
        private const float ShortFlight = 0.6f;

        private IEnumerator FlyTo(CapsuleLocation destination)
        {
            Assert.That(Root.StartAutopilot(destination), Is.True);
            yield return WaitUntil(() => !Root.IsTraveling, Root.Config.AutopilotSeconds + 3f, "autopilot arrival");
            yield return new WaitForFixedUpdate();
            yield return null;
        }

        /// <summary>Body position standing on the ship floor at a hall point (ship space x, z).</summary>
        private Vector3 OnShipFloor(float x, float z)
        {
            return Root.Ship.transform.TransformPoint(new Vector3(x, PlayerController.BodyHeight * 0.5f + 0.02f, z));
        }

        [UnityTest]
        public IEnumerator Autopilot_FliesToTheShip_Docks_AndFliesBack()
        {
            yield return BuildWorld(autopilotSeconds: 1.5f);
            var capsule = Root.Capsule;

            Assert.That(Root.StartAutopilot(CapsuleLocation.DebrisField), Is.False, "Already at the field.");
            Assert.That(Root.StartAutopilot(CapsuleLocation.MotherShip), Is.True);
            Assert.That(Root.StartAutopilot(CapsuleLocation.MotherShip), Is.False, "Already flying.");
            Assert.That(Root.IsTraveling, Is.True);
            Assert.That(Root.Player.IsSeated, Is.True);
            Assert.That(Root.Session.CapsuleLocation, Is.EqualTo(CapsuleLocation.MotherShip));

            yield return WaitSeconds(0.6f);
            Assert.That(Root.IsTraveling, Is.True);
            float fromField = Vector3.Distance(capsule.transform.position, Root.FieldDock.position);
            float toShip = Vector3.Distance(capsule.transform.position, Root.Ship.DockPoint.position);
            Assert.That(fromField, Is.GreaterThan(5f), "The capsule is on its way.");
            Assert.That(toShip, Is.GreaterThan(5f));
            Assert.That(Vector3.Distance(Root.Player.transform.position, capsule.Seat.position), Is.LessThan(0.2f), "The player rides in the seat.");
            Assert.That(Root.PlayerInCapsule, Is.True);

            yield return WaitUntil(() => !Root.IsTraveling, 3f, "arrival at the ship");
            yield return null;
            Assert.That(Vector3.Distance(capsule.transform.position, Root.Ship.DockPoint.position), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(capsule.transform.rotation, Root.Ship.DockPoint.rotation), Is.LessThan(0.1f));
            Assert.That(Root.Player.IsSeated, Is.False);
            Assert.That(Root.PlayerInCapsule, Is.True);
            string save = File.ReadAllText(Path.Combine(SaveDir, GameRoot.SaveFileName));
            Assert.That(save, Does.Contain("capsule=1"), "Arrival is saved.");

            yield return FlyTo(CapsuleLocation.DebrisField);
            Assert.That(Vector3.Distance(capsule.transform.position, Root.FieldDock.position), Is.LessThan(0.01f));
            Assert.That(Root.Session.CapsuleLocation, Is.EqualTo(CapsuleLocation.DebrisField));
        }

        [UnityTest]
        public IEnumerator PilotConsole_E_LaunchesStraightToTheNamedDestination_WithoutAMenu()
        {
            // M15.1 (owner): no departure menu. The prompt names the destination, E launches, no modal opens.
            yield return BuildWorld(autopilotSeconds: ShortFlight);
            var console = Object.FindAnyObjectByType<PilotConsole>();
            PlaceAndLookAt(Root.SpawnPoint.position, console.transform.position);
            yield return new WaitForFixedUpdate();
            yield return null;
            yield return null;
            Assert.That(Root.Interactor.Target, Is.SameAs(console));
            Assert.That(console.GetPrompt(Root), Does.Contain("корабл"));
            Press(new PlayerInputFrame { InteractPressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.NavigationOpen, Is.False, "E does not open a menu any more.");
            Assert.That(console.LeverPulls, Is.EqualTo(1), "M19: an allowed launch pulls the lever first.");
            yield return WaitSeconds(PilotConsole.LeverSeconds + 0.3f);
            Assert.That(Root.IsTraveling, Is.True, "E launched the autopilot after the lever.");
            Assert.That(Root.TravelDestination, Is.EqualTo(CapsuleLocation.MotherShip), "The destination named in the prompt.");
        }

        [UnityTest]
        public IEnumerator PilotConsole_MashedE_PullsTheLeverOnce_AndDuplicatesNothing()
        {
            // owner requirement 6: the direct launch is protected against repeated activation; cargo, fuel and credits are untouched
            yield return BuildWorld(autopilotSeconds: ShortFlight);
            var s = Root.Session;
            s.Wallet.TryAdd(SpaceCleaner.Core.ResourceKind.Credits, 1234);
            long credits = s.Wallet.Credits, fuel = s.Wallet.Fuel, cargo = s.Inventory.UsedUnits;
            var console = Object.FindAnyObjectByType<PilotConsole>();
            for (int i = 0; i < 5; i++)
            {
                console.Interact(Root);
            }

            yield return null;
            console.Interact(Root);
            Assert.That(console.LeverPulls, Is.EqualTo(1), "one pull however often E is pressed");
            var from = s.CapsuleLocation;
            yield return WaitSeconds(PilotConsole.LeverSeconds + 0.1f);
            Assert.That(Root.IsTraveling || s.CapsuleLocation != from, Is.True, "the one pull launched the flight");
            console.Interact(Root);
            Assert.That(console.LeverPulls, Is.EqualTo(1), "no second launch while flying or right after (relaunch lock)");
            Assert.That(s.Wallet.Credits, Is.EqualTo(credits), "credits");
            Assert.That(s.Wallet.Fuel, Is.EqualTo(fuel), "fuel");
            Assert.That(s.Inventory.UsedUnits, Is.EqualTo(cargo), "cargo");
        }

        [UnityTest]
        public IEnumerator PilotConsole_AtTheShipWithoutAChosenSector_RefusesAndStays()
        {
            // M15.1: the direct launch keeps the flight rules: from the ship only to the sector chosen on the table.
            yield return BuildWorld(autopilotSeconds: ShortFlight);
            yield return FlyTo(CapsuleLocation.MotherShip);
            Root.Session.ClearDestination();
            var console = Object.FindAnyObjectByType<PilotConsole>();
            console.Interact(Root);
            yield return WaitSeconds(PilotConsole.LeverSeconds + 0.3f);
            Assert.That(Root.IsTraveling, Is.False, "No destination: no flight.");
            Assert.That(console.LeverPulls, Is.Zero, "M19: a refused launch does not move the lever.");
            Assert.That(Root.NavigationOpen, Is.False, "And no menu either.");
            Assert.That(Root.Session.CapsuleLocation, Is.EqualTo(CapsuleLocation.MotherShip));
        }

        [UnityTest]
        public IEnumerator CapsuleCabin_WallsHold_AndTheHatchLetsYouOut()
        {
            yield return BuildWorld();
            var capsule = Root.Capsule.transform;

            // Towards the window: the glass stops the player.
            Root.Player.Teleport(Root.SpawnPoint.position, capsule.eulerAngles.y, 0f);
            InputScript.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f) };
            yield return WaitSeconds(2.5f);
            Vector3 local = capsule.InverseTransformPoint(Root.Player.transform.position);
            Assert.That(local.z, Is.LessThan(PrototypeWorldBuilder.CabinHalfLength), "The window is solid.");
            Assert.That(Root.PlayerInCapsule, Is.True);

            // A12: the entrance is the side hatch (capsule +x). Closed, it holds the player in.
            Vector3 spawnAtDoor = capsule.TransformPoint(new Vector3(0.2f, -0.25f, CapsuleHatch.DoorZCenter));
            Root.Player.Teleport(spawnAtDoor, capsule.eulerAngles.y + 90f, 0f);
            Assert.That(Root.Hatch, Is.Not.Null);
            Assert.That(Root.Hatch.State, Is.EqualTo(HatchState.Closed));
            InputScript.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f) };
            yield return WaitSeconds(2f);
            local = capsule.InverseTransformPoint(Root.Player.transform.position);
            float doorInnerFace = CapsuleHatch.HingeLocal.x + CapsuleHatch.LeafCenterFromHinge.x - CapsuleHatch.LeafSize.x * 0.5f;
            Assert.That(local.x, Is.LessThan(doorInnerFace), "The closed hatch is solid.");

            // E opens it; through the doorway out into space; it closes by itself behind the player.
            InputScript.Held = default;
            Root.Player.Teleport(spawnAtDoor, capsule.eulerAngles.y + 90f, 0f);
            yield return null;
            Press(new PlayerInputFrame { InteractPressed = true });
            yield return WaitUntil(() => Root.Hatch.State == HatchState.Open, 3f, "the hatch opens");
            InputScript.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f) };
            yield return WaitSeconds(2.5f);
            InputScript.Held = default;
            local = capsule.InverseTransformPoint(Root.Player.transform.position);
            Assert.That(local.x, Is.GreaterThan(PrototypeWorldBuilder.CapsuleHullOuterX), "The hatch let the player out.");
            Assert.That(Root.PlayerInOxygenZone, Is.False);
            Root.Player.Teleport(capsule.TransformPoint(new Vector3(6f, 0f, 0f)), 0f, 0f);
            yield return WaitUntil(() => Root.Hatch.State == HatchState.Closed, 6f, "the hatch closes after the player passed");
        }

        [UnityTest]
        public IEnumerator Ship_HasGravityAndAir_PlayerWalksAndJumps()
        {
            yield return BuildWorld();
            Vector3 start = Root.Ship.HallCenter.position + Vector3.up * 1.5f; // in the air above the floor
            Root.Player.Teleport(start, Root.Ship.transform.eulerAngles.y, 0f);
            yield return WaitSeconds(1.5f);

            float floorY = Root.Ship.transform.position.y;
            Assert.That(Root.Player.Mode, Is.EqualTo(PlayerMoveMode.Walking));
            Assert.That(Root.Player.IsGrounded, Is.True, "Gravity pulls the player to the floor.");
            Assert.That(Root.Player.transform.position.y, Is.EqualTo(floorY + PlayerController.BodyHeight * 0.5f).Within(0.08f));
            Assert.That(Root.PlayerInOxygenZone, Is.True);
            Assert.That(Root.CurrentOxygenZone.Label, Is.EqualTo(UiText.ShipZoneLabel));

            Vector3 before = Root.Player.transform.position;
            InputScript.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f) };
            yield return WaitSeconds(1f);
            Vector3 walked = Root.Player.transform.position - before;
            Assert.That(walked.z, Is.GreaterThan(2.5f), "W walks forward.");
            Assert.That(Mathf.Abs(walked.y), Is.LessThan(0.08f), "Walking stays on the floor.");
            float speed = new Vector2(Root.Player.Velocity.x, Root.Player.Velocity.z).magnitude;
            Assert.That(speed, Is.EqualTo(Root.Config.Walk.WalkSpeed).Within(0.3f));

            InputScript.Held = default;
            yield return WaitSeconds(0.5f);
            Assert.That(Root.Player.Velocity.magnitude, Is.LessThan(0.1f), "Releasing the keys stops.");

            float groundY = Root.Player.transform.position.y;
            Press(new PlayerInputFrame { JumpPressed = true });
            yield return WaitSeconds(0.25f);
            Assert.That(Root.Player.transform.position.y, Is.GreaterThan(groundY + 0.3f), "Space jumps.");
            Assert.That(Root.Player.IsGrounded, Is.False);
            yield return WaitSeconds(1.5f);
            Assert.That(Root.Player.IsGrounded, Is.True, "And lands again.");
            Assert.That(Root.Player.transform.position.y, Is.EqualTo(groundY).Within(0.08f));
        }

        [UnityTest]
        public IEnumerator Shop_OpensFromTheTerminal_SellsLevels_AndClosesWithEsc()
        {
            yield return BuildWorld();
            var s = Root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 1000);
            var terminal = Root.Ship.Shop;
            Vector3 body = OnShipFloor(0f, PrototypeWorldBuilder.HallLength - 3.5f);
            PlaceAndLookAt(body, terminal.transform.position);
            yield return new WaitForFixedUpdate();
            yield return null;
            yield return null;
            Assert.That(Root.Interactor.Target, Is.SameAs(terminal));

            Press(new PlayerInputFrame { InteractPressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.ShopOpen, Is.True);
            Assert.That(Root.Input.GameplayEnabled, Is.False, "The mouse is free to click the shop window.");

            Root.Session.DebugCompleteAllResearch(); // M12: later jetpack levels are researched in the lab first
            for (int level = 1; level <= 3; level++)
            {
                Assert.That(Root.TryBuyBranch(UpgradeEffectKind.JetpackSpeedPercent), Is.EqualTo(PurchaseOutcome.Purchased));
            }

            Assert.That(Root.TryBuyBranch(UpgradeEffectKind.JetpackSpeedPercent), Is.EqualTo(PurchaseOutcome.AlreadyOwned));
            Assert.That(s.JetpackSpeedMultiplier, Is.EqualTo(1.8).Within(1e-9));
            Assert.That(s.Wallet.Credits, Is.EqualTo(1000 - 15 - 30 - 50));

            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.ShopOpen, Is.False);
            Assert.That(Root.IsPaused, Is.False, "Esc closes the shop instead of pausing.");
            Assert.That(Root.Input.GameplayEnabled, Is.True);
            Assert.That(Root.Player.FlightSpeedMultiplier, Is.EqualTo(1.8f).Within(1e-5f));
        }

        [UnityTest]
        public IEnumerator JetpackUpgrade_MakesFlightFaster()
        {
            yield return BuildWorld();
            Root.Player.Teleport(new Vector3(0f, 30f, -30f), 180f, 0f);
            InputScript.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f) };
            yield return WaitSeconds(2f);
            float baseSpeed = Root.Player.Velocity.magnitude;
            Assert.That(baseSpeed, Is.EqualTo(Root.Config.Flight.MaxSpeed).Within(0.2f));

            Root.Session.Wallet.TryAdd(ResourceKind.Credits, 1000);
            Root.Session.DebugCompleteAllResearch(); // M12: later jetpack levels are researched in the lab first
            Root.TryBuyBranch(UpgradeEffectKind.JetpackSpeedPercent);
            Root.TryBuyBranch(UpgradeEffectKind.JetpackSpeedPercent);
            Root.TryBuyBranch(UpgradeEffectKind.JetpackSpeedPercent);
            yield return WaitSeconds(2f);
            Assert.That(Root.Player.Velocity.magnitude, Is.EqualTo(Root.Config.Flight.MaxSpeed * 1.8f).Within(0.3f));
        }

        [UnityTest]
        public IEnumerator SaveOnTheShip_LoadsWithTheCapsuleDocked()
        {
            yield return BuildWorld(autopilotSeconds: ShortFlight);
            yield return FlyTo(CapsuleLocation.MotherShip);
            Vector3 standing = OnShipFloor(3f, 6f);
            Root.Player.Teleport(standing, 45f, 5f);
            yield return WaitSeconds(0.3f);
            Vector3 saved = Root.Player.transform.position;
            Assert.That(Root.SaveNow(), Is.True);

            DestroyWorld();
            yield return null;
            yield return BuildWorld(autopilotSeconds: ShortFlight);

            Assert.That(Root.Session.CapsuleLocation, Is.EqualTo(CapsuleLocation.MotherShip));
            Assert.That(Vector3.Distance(Root.Capsule.transform.position, Root.Ship.DockPoint.position), Is.LessThan(0.01f));
            Assert.That(Vector3.Distance(Root.Player.transform.position, saved), Is.LessThan(0.1f));
            yield return WaitSeconds(0.3f);
            Assert.That(Root.Player.Mode, Is.EqualTo(PlayerMoveMode.Walking));
            Assert.That(Root.PlayerInOxygenZone, Is.True);
        }

        [UnityTest]
        public IEnumerator SaveDuringTheFlight_LoadsDocked_WithThePlayerInTheSeat()
        {
            yield return BuildWorld(autopilotSeconds: 5f);
            Assert.That(Root.StartAutopilot(CapsuleLocation.MotherShip), Is.True);
            yield return WaitSeconds(0.7f);
            Assert.That(Root.SaveNow(), Is.True);

            DestroyWorld();
            yield return null;
            yield return BuildWorld(autopilotSeconds: 5f);

            Assert.That(Root.IsTraveling, Is.False);
            Assert.That(Root.Session.CapsuleLocation, Is.EqualTo(CapsuleLocation.MotherShip));
            Assert.That(Vector3.Distance(Root.Capsule.transform.position, Root.Ship.DockPoint.position), Is.LessThan(0.01f));
            Assert.That(Vector3.Distance(Root.Player.transform.position, Root.Capsule.Seat.position), Is.LessThan(0.1f));
            Assert.That(Root.PlayerInCapsule, Is.True);
        }

        [UnityTest]
        public IEnumerator OutOfOxygen_WhileDockedAtTheShip_RespawnsInTheDockedCapsule()
        {
            yield return BuildWorld(autopilotSeconds: ShortFlight);
            yield return FlyTo(CapsuleLocation.MotherShip);
            Root.Player.Teleport(Root.Ship.transform.position + new Vector3(0f, 60f, -80f), 0f, 0f); // open space
            Root.Session.Oxygen.SetCurrent(0.3);
            yield return WaitSeconds(0.8f);

            Assert.That(Root.Session.Deaths, Is.EqualTo(1));
            Assert.That(Vector3.Distance(Root.Player.transform.position, Root.SpawnPoint.position), Is.LessThan(0.5f));
            Assert.That(Root.PlayerInCapsule, Is.True);
            Assert.That(Vector3.Distance(Root.SpawnPoint.position, Root.Ship.DockPoint.position), Is.LessThan(5f), "The respawn point travelled with the capsule.");
        }

        [UnityTest]
        public IEnumerator NewGame_DuringTheFlight_PutsTheCapsuleBackAtTheField()
        {
            yield return BuildWorld(autopilotSeconds: 5f);
            Root.StartAutopilot(CapsuleLocation.MotherShip);
            yield return WaitSeconds(0.5f);
            Root.StartNewGame();
            yield return null;
            yield return null;
            Assert.That(Root.IsTraveling, Is.False);
            Assert.That(Root.Player.IsSeated, Is.False);
            Assert.That(Root.Session.CapsuleLocation, Is.EqualTo(CapsuleLocation.DebrisField));
            Assert.That(Vector3.Distance(Root.Capsule.transform.position, Root.FieldDock.position), Is.LessThan(0.01f));
            Assert.That(Root.PlayerInCapsule, Is.True);
        }

        [UnityTest]
        public IEnumerator Pause_FreezesTheAutopilot()
        {
            yield return BuildWorld(autopilotSeconds: 2f);
            Root.StartAutopilot(CapsuleLocation.MotherShip);
            yield return WaitSeconds(0.3f);
            Root.SetPaused(true);
            float progress = Root.TravelProgress;
            Vector3 pos = Root.Capsule.transform.position;
            float end = Time.realtimeSinceStartup + 0.5f;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
            }

            Assert.That(Root.TravelProgress, Is.EqualTo(progress));
            Assert.That(Vector3.Distance(Root.Capsule.transform.position, pos), Is.LessThan(1e-4f));
            Assert.That(Root.StartAutopilot(CapsuleLocation.DebrisField), Is.False);
            Root.SetPaused(false);
        }
    }
}
