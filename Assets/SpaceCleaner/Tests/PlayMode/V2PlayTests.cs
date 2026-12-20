using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Gameplay;
using SpaceCleaner.Gameplay.V2;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// V2 in the real Unity runtime (built by V2WorldBuilder, the code path of the V2 scene): the single 100k field,
    /// the hand → furnace → credits + fuel loop, the slow path for big junk, oxygen loss, the V2 save profile and the
    /// two-condition ending with a new run. Saves go to a temporary folder; the legacy save is never involved.
    /// </summary>
    public sealed class V2PlayTests
    {
        private string _dir;
        private V2Root _root;
        private ScriptedInputSource _input;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "space_cleaner_v2_play_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            V2Root.SaveDirectoryOverride = _dir;
            V2Root.SkipTitle = true;
            V2Root.SeedOverride = 11UL;
            GameSettings.UseInMemoryDefaults(true);
            GameSettings.Language = GameLanguage.Russian;
        }

        [TearDown]
        public void TearDown()
        {
            Destroy();
            V2Root.SaveDirectoryOverride = null;
            V2Root.SkipTitle = false;
            V2Root.SeedOverride = null;
            GameSettings.UseInMemoryDefaults(false);
            Time.timeScale = 1f;
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }

        private IEnumerator Build()
        {
            _root = V2WorldBuilder.Build(PrototypeAssets.CreateRuntime(SpaceCleanerConfig.CreateDefault()));
            _input = new ScriptedInputSource();
            _root.Input.SetSource(_input);
            yield return null;
            yield return new WaitForFixedUpdate();
            yield return null;
        }

        private void Destroy()
        {
            if (_root != null)
            {
                Object.DestroyImmediate(_root.transform.root.gameObject);
                _root = null;
            }
        }

        /// <summary>Places the eyes <paramref name="distance"/> m from a world point, looking at it.</summary>
        private void LookAt(Vector3 target, float distance, Vector3 from)
        {
            var dir = (target - from).normalized;
            var eye = target - dir * distance;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Asin(dir.y) * Mathf.Rad2Deg;
            _root.Player.Teleport(eye - new Vector3(0f, PlayerController.EyeOffset, 0f), yaw, pitch);
            if (!_root.Player.Body.isKinematic)
            {
                _root.Player.Body.linearVelocity = Vector3.zero;
            }
        }

        private int NearestPiece(Func<int, bool> accept)
        {
            return _root.Field.Nearest(25f, 0f, 0f, 120f, id => _root.IsVisible(id) && accept(id));
        }

        private static IEnumerator Until(Func<bool> condition, float realSeconds, string what)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > end)
                {
                    Assert.Fail("Timed out waiting for: " + what);
                }

                yield return null;
            }
        }

        private static readonly Vector3[] Approaches =
        {
            V2Space.AirlockPosition, new Vector3(0f, 60f, -60f), new Vector3(0f, -60f, -60f), new Vector3(80f, 0f, -60f), new Vector3(-80f, 0f, -60f),
            new Vector3(0f, 0f, -400f), new Vector3(60f, 60f, -200f), new Vector3(-60f, -60f, -200f),
        };

        /// <summary>
        /// Approaches the piece from a direction where no other piece is in front of it (the aim honestly picks the nearest
        /// piece along the ray), then holds the hand on it until <paramref name="done"/>.
        /// </summary>
        private IEnumerator HoldOnPiece(int piece, Func<bool> done, float realSeconds)
        {
            var p = _root.PositionOf(piece);
            float end = Time.realtimeSinceStartup + realSeconds;
            int approach = 0;
            for (; approach < Approaches.Length; approach++)
            {
                // the near tier refreshes every 0.2 s (real time): give it time to spawn the pieces around the new position
                float settle = Time.realtimeSinceStartup + 0.35f;
                while (Time.realtimeSinceStartup < settle)
                {
                    LookAt(p, 1.2f + _root.RadiusOf(piece), Approaches[approach]);
                    yield return null;
                }

                if (_root.AimPiece == piece)
                {
                    break;
                }
            }

            Assert.Less(approach, Approaches.Length, "piece " + piece + " could not be aimed at from any side");
            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
            while (!done())
            {
                LookAt(p, 1.2f + _root.RadiusOf(piece), Approaches[approach]);
                if (Time.realtimeSinceStartup > end)
                {
                    _input.Held = default;
                    Assert.Fail("The hand did not finish on piece " + piece + " (aim " + _root.AimPiece + ", work " + _root.WorkProgress + "/" + _root.WorkNeeded + ")");
                }

                yield return null;
            }

            _input.Held = default;
        }

        [UnityTest]
        public IEnumerator World_IsOneField_OfExactly100000Ids_WithoutCapsuleOrLegacyRoot()
        {
            yield return Build();
            Assert.AreEqual(100000, _root.Game.Ledger.OriginalCount);
            Assert.AreEqual(100000, _root.Field.Count);
            Assert.IsNull(Object.FindAnyObjectByType<GameRoot>(), "V2 never creates the legacy root");
            Assert.IsNull(Object.FindAnyObjectByType<CapsuleVessel>(), "no capsule in V2");
            Assert.IsNotNull(Object.FindAnyObjectByType<V2ShopTerminal>(), "shop terminal inside the ship");
            Assert.IsNotNull(OxygenZone.FindContaining(_root.Player.Head.position), "the run starts inside the ship's air");
            Assert.IsNull(OxygenZone.FindContaining(_root.Furnace.transform.position + Vector3.back * 3f), "the furnace intake is outside");
            Assert.Greater(_root.FieldView.DrawnInstances, 10000, "the field is drawn (instanced far tiers)");
        }

        [UnityTest]
        public IEnumerator CoreLoop_HandToFurnace_PaysCreditsAndFuelOnce_ThenShopPurchaseApplies()
        {
            yield return Build();
            int piece = NearestPiece(id => _root.Game.Specs[id].Category == V2Category.SmallDebris);
            Assert.GreaterOrEqual(piece, 0);
            yield return HoldOnPiece(piece, () => _root.CargoCount > 0, 30f);
            Assert.AreEqual(V2PieceState.Carried, _root.Game.Ledger.StateOf(piece));
            Assert.AreEqual(0, _root.Game.Wallet.TotalEarnedCents, "taking junk pays nothing");

            var intake = _root.Furnace.transform;
            LookAt(intake.position, 2.4f, intake.position + Vector3.back * 6f);
            yield return null;
            yield return null;
            Assert.IsNotNull(_root.AimInteractable, "the furnace intake is aimable");
            _input.Press(new PlayerInputFrame { InteractPressed = true });
            yield return Until(() => _root.CargoCount == 0, 10f, "unloading into the furnace");
            yield return Until(() => _root.Game.Ledger.BurnedOriginals == 1, 30f, "the burn");
            long earned = _root.Game.Wallet.TotalEarnedCents;
            Assert.AreEqual(_root.Game.Ledger.BaseCreditsOf(piece), earned, "base credits at yield 1.0");
            Assert.AreEqual(_root.Game.Ledger.BaseFuelOf(piece), _root.Game.Tank.TotalProducedMilli);
            for (int i = 0; i < 30; i++)
            {
                yield return null;
            }

            Assert.AreEqual(earned, _root.Game.Wallet.TotalEarnedCents, "paid exactly once");

            // purchases go through the same atomic Core path; an affordable one applies immediately
            Assert.IsFalse(_root.TryBuy("magnet"), "not affordable yet");
            Assert.IsTrue(_root.Game.Wallet.TryAdd(100000 * V2Units.CreditCentsPerCredit));
            Assert.IsTrue(_root.TryBuy("magnet"));
            Assert.IsTrue(_root.Owns(V2Tool.Magnet));
            Assert.AreEqual(1, _root.Game.Shop.LevelOf("magnet"));
        }

        [UnityTest]
        public IEnumerator HandSlowPath_BreaksASuitSizedLoadOffBigJunk_AndLeavesTheRestInTheField()
        {
            yield return Build();
            Time.timeScale = 6f;
            int big = NearestPiece(id => _root.Game.Specs[id].Category == V2Category.LargeWreckage);
            Assert.GreaterOrEqual(big, 0);
            int liters = _root.Game.Ledger.VolumeLitersOf(big);
            Assert.Greater(liters, _root.CarryCapacityLiters, "large wreckage is bigger than the starting suit volume");
            yield return HoldOnPiece(big, () => _root.Game.Ledger.StateOf(big) == V2PieceState.Split, 60f);
            Time.timeScale = 1f;
            Assert.AreEqual(V2PieceState.Split, _root.Game.Ledger.StateOf(big));
            Assert.AreEqual(_root.CarryCapacityLiters, _root.CargoLiters, "exactly the free suit volume");
            Assert.AreEqual(1, _root.LooseVisible.Count, "the rest floats where the piece was");
            foreach (int rest in _root.LooseVisible)
            {
                Assert.AreEqual(liters - _root.CarryCapacityLiters, _root.Game.Ledger.VolumeLitersOf(rest));
            }
        }

        [UnityTest]
        public IEnumerator OxygenLoss_DropsTheCargoBackIntoTheField_AndWakesThePlayerInTheShip()
        {
            yield return Build();
            int piece = NearestPiece(id => _root.Game.Specs[id].Category == V2Category.SmallDebris);
            yield return HoldOnPiece(piece, () => _root.CargoCount > 0, 30f);
            _root.Oxygen.SetCurrent(0.001);
            yield return null;
            yield return null;
            Assert.AreEqual(0, _root.CargoCount);
            Assert.AreEqual(V2PieceState.InWorld, _root.Game.Ledger.StateOf(piece), "nothing is lost");
            Assert.AreEqual(0, _root.Game.Wallet.TotalEarnedCents, "nothing is paid");
            Assert.IsNotNull(OxygenZone.FindContaining(_root.Player.Head.position), "respawned inside the ship");
        }

        [UnityTest]
        public IEnumerator Save_UsesTheV2ProfileOnly_AndRestoresTheRun()
        {
            yield return Build();
            int piece = NearestPiece(id => _root.Game.Specs[id].Category == V2Category.SmallDebris);
            Assert.IsTrue(_root.Game.Ledger.TryPickUp(piece, 99));
            Assert.IsTrue(_root.Game.Furnace.TryEnqueue(piece, 99));
            yield return Until(() => _root.Game.Ledger.BurnedOriginals == 1, 30f, "burn");
            long credits = _root.Game.Wallet.CreditsCents;
            ulong seed = _root.Game.World.Seed;
            Assert.IsTrue(_root.Save());
            Assert.IsTrue(File.Exists(Path.Combine(_dir, V2SaveStore.DefaultFileName)));
            Assert.IsFalse(File.Exists(Path.Combine(_dir, "space_cleaner_slot0.sav")), "the legacy save name is never written");
            Destroy();
            yield return null;
            V2Root.SeedOverride = 999UL; // must be ignored: the save wins
            yield return Build();
            Assert.AreEqual(seed, _root.Game.World.Seed);
            Assert.AreEqual(1, _root.Game.Ledger.BurnedOriginals);
            Assert.AreEqual(credits, _root.Game.Wallet.CreditsCents);
            Assert.AreEqual(V2PieceState.Burned, _root.Game.Ledger.StateOf(piece));
        }

        [UnityTest]
        public IEnumerator Ending_NeedsEveryIdAndAFullTank_PlaysOnce_ThenANewRunUsesANewSeed()
        {
            yield return Build();
            var g = _root.Game;
            g.Furnace.Stats.LitersPerSecond = 1e9;
            g.Furnace.Stats.SecondsPerPiece = 0;
            g.Furnace.Stats.QueueCapacityLiters = int.MaxValue / 2;
            int last = g.Ledger.OriginalCount - 1;
            for (int id = 0; id < last; id++)
            {
                Assert.IsTrue(g.Ledger.TryPickUp(id, 77));
                Assert.IsTrue(g.Furnace.TryEnqueue(id, 77));
            }

            yield return Until(() => g.Ledger.BurnedOriginals == last, 60f, "burning 99 999 ids");
            Assert.IsTrue(g.Tank.IsFull, "the tank fills without fuel upgrades");
            Assert.AreEqual(V2EndState.NotReady, g.Endgame.State, "99 999 + full tank is not the end");
            Assert.IsFalse(_root.TryLaunchHome());
            Assert.IsTrue(g.Ledger.TryPickUp(last, 77));
            Assert.IsTrue(g.Furnace.TryEnqueue(last, 77));
            yield return Until(() => g.Endgame.State == V2EndState.Ready, 30f, "ready to launch");
            Assert.IsTrue(_root.TryLaunchHome());
            Assert.IsFalse(_root.TryLaunchHome(), "the launch happens once");
            Assert.IsTrue(_root.CutsceneRunning);
            yield return Until(() => _root.ResultOpen, 40f, "the cutscene and the result screen");
            Assert.AreEqual(100000, _root.Result.IdsBurned);
            Assert.IsTrue(Directory.GetFiles(_dir, "space_cleaner_v2_completed_*.txt").Length == 1, "the finished run is kept as a record");
            ulong oldSeed = g.World.Seed;
            _root.StartNextRun();
            Assert.AreNotEqual(oldSeed, _root.Game.World.Seed, "a new junkyard");
            Assert.AreEqual(0, _root.Game.Ledger.BurnedOriginals);
            Assert.AreEqual(0, _root.Game.Wallet.CreditsCents, "no prestige carry-over");
            Assert.AreEqual(0, _root.Game.Shop.TotalPurchases);
        }
    }
}
