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
    /// End-to-end smoke tests of the M1 loop in a running game world. The world is built by the
    /// same <see cref="PrototypeWorldBuilder"/> the scene generator uses; input is scripted.
    /// Saves go to a temporary folder, never to the player's real save.
    /// </summary>
    public class PrototypeSmokeTests
    {
        private string _saveDir;
        private GameRoot _root;
        private ScriptedInputSource _input;

        [SetUp]
        public void SetUp()
        {
            _saveDir = Path.Combine(Path.GetTempPath(), "space_cleaner_playmode_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_saveDir);
            GameRoot.SaveDirectoryOverride = _saveDir;
        }

        [TearDown]
        public void TearDown()
        {
            DestroyWorld();
            GameRoot.SaveDirectoryOverride = null;
            Time.timeScale = 1f;
            if (Directory.Exists(_saveDir))
            {
                Directory.Delete(_saveDir, true);
            }
        }

        private IEnumerator BuildWorld()
        {
            _root = PrototypeWorldBuilder.Build(PrototypeAssets.CreateRuntime());
            _input = new ScriptedInputSource();
            _root.Input.SetSource(_input);
            yield return null;
            yield return new WaitForFixedUpdate();
        }

        private void DestroyWorld()
        {
            if (_root != null)
            {
                Object.DestroyImmediate(_root.transform.root.gameObject);
                _root = null;
            }
        }

        private static IEnumerator WaitSeconds(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end)
            {
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator World_StartsWith300Debris_AndAllCoreObjects()
        {
            yield return BuildWorld();
            Assert.That(_root.Session, Is.Not.Null);
            Assert.That(_root.Field.Pieces.Count, Is.EqualTo(300));
            Assert.That(_root.Field.VisibleCount, Is.EqualTo(300));
            Assert.That(_root.Player, Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<IncineratorStation>(), Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<UpgradeTerminal>(), Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<HudView>(), Is.Not.Null);
            Assert.That(Camera.main, Is.Not.Null);
            Assert.That(_root.PlayerInCapsule, Is.True, "The player starts inside the oxygen zone.");
        }

        [UnityTest]
        public IEnumerator W_FlyesAlongLookDirection_ThenStabilizesWhenReleased()
        {
            yield return BuildWorld();
            var player = _root.Player;
            player.Teleport(new Vector3(0f, 30f, -30f), 180f, -40f); // look away from the capsule and upward
            Vector3 start = player.transform.position;

            _input.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f) };
            yield return WaitSeconds(1.2f);
            Vector3 moved = player.transform.position - start;
            Assert.That(moved.magnitude, Is.GreaterThan(2f), "W should accelerate the player.");
            Assert.That(moved.y, Is.GreaterThan(0.5f), "Looking up, W should climb.");
            Assert.That(moved.z, Is.LessThan(-0.5f), "Yaw 180 faces -Z.");

            _input.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f), Boost = true };
            yield return WaitSeconds(1.5f);
            float boosted = player.Velocity.magnitude;
            Assert.That(boosted, Is.GreaterThan(_root.Config.Flight.MaxSpeed * 1.2f), "Shift boosts above cruise speed.");

            _input.Held = default;
            yield return WaitSeconds(4f);
            Assert.That(player.Velocity.magnitude, Is.LessThan(0.05f), "Releasing keys brakes to a stop.");
        }

        [UnityTest]
        public IEnumerator MouseLook_ChangesYawAndPitch_WithoutRoll()
        {
            yield return BuildWorld();
            var before = _root.Player.Look;
            _input.Press(new PlayerInputFrame { LookDelta = new Vector2(100f, 50f) });
            yield return null;
            yield return null;
            var after = _root.Player.Look;
            Assert.That(after.Yaw, Is.Not.EqualTo(before.Yaw));
            Assert.That(after.Pitch, Is.LessThan(before.Pitch), "Mouse up looks up (negative pitch).");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(_root.Player.Head.eulerAngles.z, 0f)), Is.LessThan(0.01f), "No roll.");
        }

        [UnityTest]
        public IEnumerator SpaceAndCtrl_MoveVertically()
        {
            yield return BuildWorld();
            var player = _root.Player;
            player.Teleport(new Vector3(0f, 20f, -20f), 0f, 0f);
            float y0 = player.transform.position.y;
            _input.Held = new PlayerInputFrame { Vertical = 1f };
            yield return WaitSeconds(1f);
            Assert.That(player.transform.position.y, Is.GreaterThan(y0 + 1f));
            _input.Held = new PlayerInputFrame { Vertical = -1f };
            yield return WaitSeconds(2.5f);
            Assert.That(player.Velocity.y, Is.LessThan(-1f));
        }

        [UnityTest]
        public IEnumerator Flashlight_TogglesWithF()
        {
            yield return BuildWorld();
            Assert.That(_root.Flashlight.IsOn, Is.False);
            _input.Press(new PlayerInputFrame { FlashlightPressed = true });
            yield return null;
            yield return null;
            Assert.That(_root.Flashlight.IsOn, Is.True);
            _input.Press(new PlayerInputFrame { FlashlightPressed = true });
            yield return null;
            yield return null;
            Assert.That(_root.Flashlight.IsOn, Is.False);
        }

        [UnityTest]
        public IEnumerator LookingAtDebris_AndPressingE_CollectsIt()
        {
            yield return BuildWorld();
            Vector3 target = _root.Field.Get(42).transform.position;
            _root.Player.Teleport(target + new Vector3(0f, 0f, -2.5f), 0f, 0f); // facing +Z, straight at piece 42
            yield return new WaitForFixedUpdate();
            yield return null;
            yield return null;

            // Usually piece 42 itself; in a dense cluster a nearer piece on the same line may win.
            var aimed = _root.Interactor.Target as DebrisPiece;
            Assert.That(aimed, Is.Not.Null, "The crosshair should find debris.");
            _input.Press(new PlayerInputFrame { InteractPressed = true });
            yield return null;
            yield return null;
            Assert.That(_root.Session.Ledger.GetLocation(aimed.DebrisId), Is.EqualTo(DebrisLocation.Carried));
            Assert.That(_root.Session.Inventory.Count, Is.EqualTo(1));
            yield return WaitSeconds(_root.Config.CollectFlightSeconds + 0.2f);
            Assert.That(aimed.gameObject.activeSelf, Is.False, "Collected debris flies into the suit and disappears.");
            Assert.That(_root.Field.VisibleCount, Is.EqualTo(299));
        }

        [UnityTest]
        public IEnumerator FullLoop_CollectToLimit_Recycle_BuyUpgrade()
        {
            yield return BuildWorld();
            var s = _root.Session;
            int id = 0;
            for (int trip = 0; trip < 2; trip++)
            {
                while (_root.TryCollectDebris(id) == CollectOutcome.Collected)
                {
                    id++;
                }

                Assert.That(s.Inventory.IsFull, Is.True);
                Assert.That(_root.TryCollectDebris(id), Is.EqualTo(CollectOutcome.InventoryFull), "Limit reached.");
                var result = _root.RecycleCarried();
                Assert.That(result.Success, Is.True);
                Assert.That(result.Credits, Is.EqualTo(10));
            }

            yield return WaitSeconds(0.6f);
            Assert.That(s.Wallet.Credits, Is.EqualTo(20));
            Assert.That(s.Wallet.Fuel, Is.EqualTo(20));
            Assert.That(_root.Field.VisibleCount, Is.EqualTo(280));
            Assert.That(_root.TryBuyNextUpgrade(), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.Inventory.CapacityUnits, Is.EqualTo(20));
            Assert.That(s.Wallet.Credits, Is.EqualTo(0));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        [UnityTest]
        public IEnumerator UsingTheIncineratorStation_WithE_RecyclesCargo()
        {
            yield return BuildWorld();
            _root.TryCollectDebris(1);
            _root.TryCollectDebris(2);
            var station = Object.FindAnyObjectByType<IncineratorStation>();
            Vector3 front = station.transform.position - station.transform.forward * 1.8f;
            _root.Player.Teleport(front, 0f, 0f);
            yield return new WaitForFixedUpdate();
            yield return null;
            yield return null;
            Assert.That(_root.Interactor.Target, Is.SameAs(station));
            _input.Press(new PlayerInputFrame { InteractPressed = true });
            yield return null;
            yield return null;
            Assert.That(_root.Session.Wallet.Credits, Is.EqualTo(2));
            Assert.That(_root.Session.Inventory.IsEmpty, Is.True);
        }

        [UnityTest]
        public IEnumerator OxygenRunsOut_PlayerRespawnsInCapsule_CarriedDebrisReturns()
        {
            yield return BuildWorld();
            var s = _root.Session;
            _root.TryCollectDebris(5);
            _root.TryCollectDebris(6);
            yield return WaitSeconds(_root.Config.CollectFlightSeconds + 0.2f);
            Assert.That(_root.Field.Get(5).gameObject.activeSelf, Is.False);

            _root.Player.Teleport(new Vector3(0f, 40f, -40f), 0f, 0f); // far outside the capsule
            s.Oxygen.SetCurrent(0.3);
            yield return WaitSeconds(0.8f);

            Assert.That(s.Deaths, Is.EqualTo(1));
            Assert.That(s.Inventory.IsEmpty, Is.True);
            Assert.That(s.Ledger.GetLocation(5), Is.EqualTo(DebrisLocation.World));
            Assert.That(_root.Field.Get(5).gameObject.activeSelf, Is.True, "Returned debris is visible again.");
            Assert.That(Vector3.Distance(_root.Player.transform.position, _root.SpawnPoint.position), Is.LessThan(0.5f));
            Assert.That(s.Oxygen.Current, Is.GreaterThan(s.Oxygen.Capacity * 0.9));
        }

        [UnityTest]
        public IEnumerator Oxygen_DrainsOutside_AndRefillsInCapsule()
        {
            yield return BuildWorld();
            var s = _root.Session;
            _root.Player.Teleport(new Vector3(0f, 30f, -30f), 0f, 0f);
            yield return WaitSeconds(1f);
            Assert.That(_root.PlayerInCapsule, Is.False);
            Assert.That(s.Oxygen.Current, Is.LessThan(s.Oxygen.Capacity - 0.5));
            _root.Player.Teleport(_root.SpawnPoint.position, 0f, 0f);
            yield return WaitSeconds(0.5f);
            Assert.That(_root.PlayerInCapsule, Is.True);
            Assert.That(s.Oxygen.Current, Is.EqualTo(s.Oxygen.Capacity).Within(1e-6));
        }

        [UnityTest]
        public IEnumerator SaveAndRestart_RestoresProgress_WithoutRegeneratingCleanedDebris()
        {
            yield return BuildWorld();
            for (int id = 0; id < 10; id++)
            {
                _root.TryCollectDebris(id);
            }

            _root.RecycleCarried();
            _root.TryCollectDebris(50);
            _root.Player.Teleport(new Vector3(3f, 4f, -5f), 90f, 10f);
            Assert.That(_root.SaveNow(), Is.True);
            Assert.That(File.Exists(Path.Combine(_saveDir, GameRoot.SaveFileName)), Is.True);

            DestroyWorld();
            yield return null;
            yield return BuildWorld();

            var s = _root.Session;
            Assert.That(s.Wallet.Credits, Is.EqualTo(10));
            Assert.That(s.Ledger.RecycledUnits, Is.EqualTo(10));
            Assert.That(s.Inventory.Items, Is.EqualTo(new[] { 50 }));
            Assert.That(_root.Field.Get(3).gameObject.activeSelf, Is.False, "Recycled debris must stay gone after loading.");
            Assert.That(_root.Field.Get(50).gameObject.activeSelf, Is.False, "Carried debris is not floating in space.");
            Assert.That(_root.Field.VisibleCount, Is.EqualTo(289));
            Assert.That(Vector3.Distance(_root.Player.transform.position, new Vector3(3f, 4f, -5f)), Is.LessThan(0.1f));
            Assert.That(_root.Player.Look.Yaw, Is.EqualTo(90f).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator NewGame_FromPauseMenu_ResetsEverything()
        {
            yield return BuildWorld();
            _root.TryCollectDebris(0);
            _root.RecycleCarried();
            _root.SetPaused(true);
            Assert.That(Time.timeScale, Is.EqualTo(0f));
            _root.StartNewGame();
            yield return null;
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(_root.Session.Wallet.Credits, Is.EqualTo(0));
            Assert.That(_root.Session.Ledger.RecycledUnits, Is.EqualTo(0));
            yield return null;
            Assert.That(_root.Field.VisibleCount, Is.EqualTo(300));
        }

        [UnityTest]
        public IEnumerator Pause_StopsOxygenAndMovement()
        {
            yield return BuildWorld();
            _root.Player.Teleport(new Vector3(0f, 30f, -30f), 0f, 0f);
            yield return null;
            _input.Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(_root.IsPaused, Is.True);
            double oxygen = _root.Session.Oxygen.Current;
            _input.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f) };
            Vector3 pos = _root.Player.transform.position;
            float end = Time.realtimeSinceStartup + 0.5f;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
            }

            Assert.That(_root.Session.Oxygen.Current, Is.EqualTo(oxygen));
            Assert.That(Vector3.Distance(pos, _root.Player.transform.position), Is.LessThan(0.01f));
            _input.Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(_root.IsPaused, Is.False);
        }
    }
}
