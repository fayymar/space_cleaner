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
    /// V2.2 in the real Unity runtime (built by V2WorldBuilder, the code path of the V2 scene): the ship in the centre of the
    /// 100k field, the Robo Hands and the V1 HUD, one-click pickup, five tools, the furnace interaction, drones,
    /// buoys, containers, saves with cargo and the ending. Saves go to a temporary folder; the legacy and V2.1 saves are never
    /// involved. These are INTEGRATION tests (they may place the player and call game methods); the realistic run is the autoplayer.
    /// </summary>
    public sealed partial class V2PlayTests
    {
        private string _dir;
        private V2Root _root;
        private ScriptedInputSource _input;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "space_cleaner_v22_play_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            V2Root.SaveDirectoryOverride = _dir;
            V2Root.SkipTitle = true;
            V2Root.HoldLetters = true; // a letter would lift the left arm in the middle of another test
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
            V2Root.HoldLetters = false;
            V2Root.SeedOverride = null;
            GameSettings.UseInMemoryDefaults(false);
            Time.timeScale = 1f;
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true); // the test's own temporary folder only
            }
        }

        private IEnumerator Build()
        {
            _root = V2WorldBuilder.Build(PrototypeAssets.CreateRuntime(SpaceCleanerConfig.CreateDefault()));
            _input = new ScriptedInputSource();
            _root.Input.SetSource(_input);
            yield return null;
            if (Time.timeScale > 0f)
            {
                yield return new WaitForFixedUpdate(); // never comes while the title holds the clock
            }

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

        private void Place(Vector3 eye, Vector3 lookAt)
        {
            var dir = (lookAt - eye).normalized;
            _root.Player.Teleport(eye - new Vector3(0f, PlayerController.EyeOffset, 0f), Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, -Mathf.Asin(dir.y) * Mathf.Rad2Deg);
            if (!_root.Player.Body.isKinematic)
            {
                _root.Player.Body.linearVelocity = Vector3.zero;
            }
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

        private int Nearest(Func<int, bool> accept)
        {
            V2Space.ToField(V2Space.AirlockPosition, out float fx, out float fy, out float fz);
            return _root.Field.Nearest(fx, fy, fz, 200f, id => _root.IsVisible(id) && accept(id));
        }

        /// <summary>Stands <paramref name="distance"/> m from the piece (on the ship side of it) until the crosshair is on it.</summary>
        private IEnumerator AimAt(int piece, float distance)
        {
            var p = _root.PositionOf(piece);
            var sides = new[] { (p - V2Space.FieldOrigin).normalized, Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            foreach (var s in sides)
            {
                var eye = p - s * (distance + _root.RadiusOf(piece));
                float settle = Time.realtimeSinceStartup + 0.35f;
                while (Time.realtimeSinceStartup < settle)
                {
                    Place(eye, p);
                    yield return null;
                }

                if (_root.AimPiece == piece)
                {
                    yield break;
                }
            }

            Assert.Fail("piece " + piece + " could not be aimed at from any side (aim " + _root.AimPiece + ")");
        }

        // ------------------------------------------------------------------ 1–4, 32, 40: start, hands, HUD, compass, centre, no litres

        [UnityTest]
        public IEnumerator NewGame_StartsInTheShipInTheCentre_WithRoboHands_TheV1Hud_TheCompass_AndNoLitres()
        {
            yield return Build();
            Assert.AreEqual(100000, _root.Game.Ledger.OriginalCount);
            Assert.IsNull(Object.FindAnyObjectByType<GameRoot>(), "V2 never creates the legacy root");
            Assert.IsNull(Object.FindAnyObjectByType<CapsuleVessel>(), "no capsule in V2");
            Assert.IsNotNull(OxygenZone.FindContaining(_root.Player.Head.position), "the run starts inside the ship's air");

            // the original first-person gloves (ToolViewModel + EvaHandRig), visible in normal play
            var vm = Object.FindAnyObjectByType<ToolViewModel>();
            Assert.IsNotNull(vm, "the first-person view model exists");
            Assert.IsNotNull(vm.RightRig, "the hands are in the art library");
            Assert.IsTrue(vm.RightRig.IsRobo && vm.LeftRig.IsRobo, "the Robo Hand (owner, 02.01.2027), not the V1 suit gloves");
            foreach (var rig in new[] { vm.RightRig, vm.LeftRig })
            {
                string side = rig == vm.RightRig ? "_R" : "_L";
                foreach (string bone in new[] { "hand", "forearm", "thumb_03", "index_03", "middle_03", "ring_03", "pinky_03" })
                {
                    Assert.IsNotNull(rig.Find(bone + side), bone + side);
                }
            }

            Assert.IsNotNull(vm.LeftRig.Find("wrist_screen_L"), "the place of the wrist display");
            Assert.IsNotNull(ArtLibrary.Active.Find(V2ViewModelHost.GravitonRole), "the Graviton model is in the art library");
            Assert.IsNotNull(ArtLibrary.Active.Find(V2ViewModelHost.PhaseRole), "the Phase net model is in the art library");
            Assert.IsNotNull(ArtLibrary.Active.Find(V2ViewModelHost.RelayRole), "the Quantum relay model is in the art library");
            Assert.IsNotNull(ArtLibrary.Active.DroneRig, "the rigged collector drone is in the art library");
            Assert.IsNotNull(ArtLibrary.Active.DroneMaterial, "the collector drone has its material");
            Assert.IsNotNull(ArtLibrary.Active.DroneRig.GetComponentInChildren<Animation>()?.clip, "the collector drone brings its hover clip");
            Assert.IsNotNull(ArtLibrary.Active.Find(V2ContainerView.ModelRole), "the tow container model is in the art library");
            Place(V2Space.AirlockPosition + new Vector3(0f, 0f, -10f), V2Space.AirlockPosition + new Vector3(0f, 0f, -30f));
            for (int i = 0; i < 40; i++)
            {
                yield return null;
            }

            if (vm.RightRig != null)
            {
                Assert.IsTrue(vm.RightRig.Root.gameObject.activeInHierarchy, "the right glove is shown outside");
            }

            // the approved V1 HUD with the 88 % compass; no minimap
            var hud = Object.FindAnyObjectByType<V2HudCanvas>();
            Assert.IsNotNull(hud);
            Assert.IsTrue(hud.ContentVisible);
            Assert.IsNotNull(hud.Compass);
            Assert.AreEqual(0.88f, OrbitalCompass.DefaultSize, 1e-4f);
            StringAssert.Contains("шт.", hud.BackpackValue.text, "the backpack counts pieces");
            StringAssert.Contains("100 000", hud.ProgressValue.text.Replace('\u00A0', ' ').Replace('\u202F', ' '));
            foreach (var t in hud.GetComponentsInChildren<UnityEngine.UI.Text>(true))
            {
                Assert.IsFalse(t.text.Contains(" л") || t.text.Contains(" L ") || t.text.EndsWith(" L") || t.text.ToLowerInvariant().Contains("литр"), "no litres: " + t.text);
            }

            // the ship sits in the centre of the field, a clear zone around it
            V2Space.ToField(_root.Player.Head.position, out float fx, out float fy, out float fz);
            var cfg = _root.Field.Config;
            Assert.Less(Math.Abs(cfg.MinX + cfg.LengthM * 0.5f), 0.01f);
            int nearest = _root.Field.Nearest(0f, 0f, 0f, 200f, null);
            Assert.GreaterOrEqual(_root.Field.DistanceFromShip(nearest), cfg.ClearRadiusM);
        }

        // ------------------------------------------------------------------ 6, 7, 12: one click, backpack overflow, too big

        [UnityTest]
        public IEnumerator Hand_OneClickTakesASmallObjectInstantly_BigOnesGiveAHint_FullBackpackRefuses()
        {
            yield return Build();
            int small = Nearest(id => _root.Game.Ledger.SizeOf(id) == V2SizeClass.Small);
            yield return AimAt(small, 2.2f);
            _input.Press(new PlayerInputFrame { PrimaryPressed = true });
            yield return null;
            Assert.AreEqual(V2PieceState.Carried, _root.Game.Ledger.StateOf(small), "one click, no hold");
            Assert.AreEqual(1, _root.BackpackCount, "one object = one unit");
            Assert.AreEqual(0, _root.Game.Wallet.TotalEarnedCents, "credits only at the furnace");

            int big = Nearest(id => _root.Game.Ledger.SizeOf(id) >= V2SizeClass.Medium);
            yield return AimAt(big, 2.0f);
            Assert.IsFalse(_root.HandClick(), "too big for the hands");
            Assert.AreEqual(V2PieceState.InWorld, _root.Game.Ledger.StateOf(big), "never cut, never taken");
            Assert.AreEqual(100000, _root.Game.Ledger.PieceCount, "no pieces created (nothing is ever cut)");

            // fill the backpack: the next click is refused, nothing is lost
            for (int i = 0; i < 200 && _root.BackpackFree > 0; i++)
            {
                int p = Nearest(id => _root.Game.Ledger.SizeOf(id) == V2SizeClass.Small);
                yield return AimAt(p, 2.2f);
                yield return new WaitForSeconds(0.2f);
                _root.HandClick();
            }

            Assert.AreEqual(_root.BackpackCapacity, _root.BackpackCount);
            int extra = Nearest(id => _root.Game.Ledger.SizeOf(id) == V2SizeClass.Small);
            yield return AimAt(extra, 2.2f);
            yield return new WaitForSeconds(0.2f);
            Assert.IsFalse(_root.HandClick(), "the full backpack refuses");
            Assert.AreEqual(V2PieceState.InWorld, _root.Game.Ledger.StateOf(extra));
        }

        // ------------------------------------------------------------------ 8–11, 13: the five devices

        [UnityTest]
        public IEnumerator Tools_Gravity_Net_Graviton_Phase_Relay_EachTakesWhatItCan()
        {
            yield return Build();
            var g = _root.Game;
            Assert.IsTrue(g.Wallet.TryAdd(50_000_000 * V2Units.CreditCentsPerCredit));
            foreach (var id in new[] { "backpack", "backpack", "backpack", "gravity", "net", "graviton", "graviton_power", "phase", "relay" })
            {
                Assert.IsTrue(_root.TryBuy(id), id);
            }

            // impulse net: one shot, a group
            _root.SelectTool(V2Tool.Net);
            int netTarget = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Small && g.Ledger.StateOf(id) == V2PieceState.InWorld);
            yield return AimAt(netTarget, 6f);
            int before = _root.BackpackCount;
            Assert.Greater(_root.FireNet(), 0, "the net caught something");
            yield return Until(() => _root.BackpackCount > before && _root.PullCount == 0, 10f, "the net reeling in");

            // gravity collector: hold, small and medium objects fly into the backpack like with the V1 magnet
            _root.SelectTool(V2Tool.Gravity);
            int gt = Nearest(id => g.Ledger.SizeOf(id) <= V2SizeClass.Medium && g.Ledger.StateOf(id) == V2PieceState.InWorld);
            yield return AimAt(gt, 4f);
            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
            before = _root.BackpackCount;
            yield return Until(() => _root.BackpackCount >= before + 3 || _root.PickupRoom == 0, 15f, "the gravity collector filling the backpack");
            Assert.Greater(_root.BackpackCount, before);
            Assert.AreEqual(0, _root.GravityCount, "no container of its own any more");
            _input.Held = default;

            // Graviton with the power upgrade: also large objects, whole, into its own container
            _root.SelectTool(V2Tool.Graviton);
            int large = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Large && g.Ledger.StateOf(id) == V2PieceState.InWorld);
            yield return AimAt(large, 5f);
            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
            yield return Until(() => g.Ledger.StateOf(large) == V2PieceState.InContainer, 30f, "the Graviton taking a large object whole");
            _input.Held = default;
            Assert.Greater(_root.GravitonCount, 0);
            Assert.AreEqual(100000, g.Ledger.PieceCount, "whole: no parts were created");

            // phase net: a group, into the backpack
            _root.SelectTool(V2Tool.Phase);
            int phaseTarget = Nearest(id => g.Ledger.SizeOf(id) <= V2SizeClass.Medium && g.Ledger.StateOf(id) == V2PieceState.InWorld);
            yield return AimAt(phaseTarget, 8f);
            before = _root.BackpackCount;
            Assert.Greater(_root.FireNet(V2Tool.Phase), 0, "the phase net caught something");
            yield return Until(() => _root.BackpackCount > before && _root.PullCount == 0, 10f, "the phase net reeling in");

            // quantum relay: straight into the recycler, past the backpack; the second press only finds the recharge
            _root.SelectTool(V2Tool.Relay);
            int relayTarget = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Small && g.Ledger.StateOf(id) == V2PieceState.InWorld);
            yield return AimAt(relayTarget, 8f);
            before = _root.BackpackCount;
            int burned = g.Ledger.BurnedOriginals;
            int sent = _root.FireRelay();
            Assert.Greater(sent, 0, "the relay sent a group");
            Assert.AreEqual(burned + sent, g.Ledger.BurnedOriginals);
            Assert.AreEqual(before, _root.BackpackCount, "not through the backpack");
            Assert.AreEqual(0, _root.FireRelay(), "recharging");
            Assert.AreEqual(burned + sent, g.Ledger.BurnedOriginals);
        }

        [UnityTest]
        public IEnumerator InteractKey_TakesASmallObjectByHand_WithAnyToolSelected()
        {
            yield return Build();
            var g = _root.Game;
            Assert.IsTrue(g.Wallet.TryAdd(50_000_000 * V2Units.CreditCentsPerCredit));
            Assert.IsTrue(_root.TryBuy("gravity"));
            Assert.IsTrue(_root.TryBuy("net"));
            int count = 0;
            foreach (var tool in new[] { V2Tool.Hands, V2Tool.Net })
            {
                _root.SelectTool(tool);
                int piece = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Small && g.Ledger.StateOf(id) == V2PieceState.InWorld);
                yield return AimAt(piece, 2.2f);
                Assert.IsNull(_root.AimInteractable, "nothing else to use here");
                int aimed = _root.AimPiece;
                _input.Press(new PlayerInputFrame { InteractPressed = true });
                yield return null;
                yield return null;
                Assert.AreEqual(++count, _root.BackpackCount, tool.ToString());
                Assert.AreEqual(V2PieceState.Carried, g.Ledger.StateOf(aimed));
                yield return new WaitForSeconds(0.3f);
            }
        }

        // ------------------------------------------------------------------ 14–17, P1: the furnace interaction

        [UnityTest]
        public IEnumerator Furnace_FromItsZone_WithDebrisAround_PaysCreditsAndFuelOnce_NeverThroughTheHull()
        {
            yield return Build();
            var g = _root.Game;
            int piece = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Small);
            yield return AimAt(piece, 2.2f);
            Assert.IsTrue(_root.HandClick());
            Assert.AreEqual(V2PieceState.Carried, g.Ledger.StateOf(piece));

            // through the hull: from inside the hall the furnace is never the target
            Place(V2WorldBuilder.SpawnLocal + new Vector3(2f, 0.5f, 0f), _root.Furnace.IntakePoint);
            yield return null;
            yield return null;
            Assert.IsFalse(_root.FurnaceTargeted, "no interaction through walls");

            // in the zone, looking at nearby debris (not at the furnace): E still unloads (debris never blocks the furnace)
            var intake = _root.Furnace.IntakePoint;
            Place(intake + new Vector3(-2f, 0.5f, -3.5f), intake + new Vector3(-12f, 0f, -20f));
            yield return null;
            yield return null;
            Assert.IsTrue(_root.FurnaceTargeted, "the furnace has priority in its zone while carrying junk");
            Assert.IsTrue(_root.Furnace.Highlighted, "and is highlighted");
            _input.Press(new PlayerInputFrame { InteractPressed = true });
            yield return null;
            yield return null;
            Assert.AreEqual(0, _root.BackpackCount);
            Assert.AreEqual(1, g.Ledger.BurnedOriginals, "processed in the same frame (no queue)");
            Assert.AreEqual(g.Ledger.BaseCreditsOf(piece), g.Wallet.TotalEarnedCents, "base credits at yield 1.0");
            Assert.AreEqual(g.Ledger.BaseFuelOf(piece), g.Tank.TotalProducedMilli, "fuel produced");
            for (int i = 0; i < 20; i++)
            {
                yield return null;
            }

            Assert.AreEqual(1, g.Ledger.BurnedOriginals, "paid exactly once");
            Assert.AreEqual(1, g.ManualOriginalsBurned);

            // too far: no interaction
            Place(intake + new Vector3(0f, 0f, -V2Root.FurnaceUseRadius - 6f), intake);
            yield return null;
            yield return null;
            Assert.IsFalse(_root.FurnaceInReach(out _));
        }

        // ------------------------------------------------------------------ 20–22, 25–28: drones

        [UnityTest]
        public IEnumerator Drones_RunTheFullCycle_AndAreDrawn()
        {
            yield return Build();
            var g = _root.Game;
            Assert.IsTrue(g.Wallet.TryAdd(50_000_000 * V2Units.CreditCentsPerCredit));
            foreach (var id in new[] { "collector_count", "collector_count", "container_count" })
            {
                Assert.IsTrue(_root.TryBuy(id), id);
            }

            var c = _root.Containers.Find(1);
            _root.Containers.SetPosition(c, -45f, 0f, 0f);
            _root.Containers.SetMode(c, V2ContainerMode.Anchored);
            Time.timeScale = 20f;
            int burned = g.Ledger.BurnedOriginals;
            yield return Until(() => _root.Fleet.PiecesDelivered >= 10 && _root.Fleet.Captured[(int)V2DroneKind.Collector] >= 10, 120f, "collectors delivering");
            Time.timeScale = 1f;
            Assert.Greater(g.Ledger.BurnedOriginals, burned);
            Assert.Greater(_root.AutomatedOriginalsBurned, 0, "counted as automation");
            Assert.AreEqual(0, _root.ManualOriginalsBurned);
            Assert.AreEqual(100000, g.Ledger.PieceCount, "drones never cut");
            int visuals = 0;
            foreach (var tr in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (tr.name.StartsWith("V2Drone_") && tr.gameObject.activeInHierarchy)
                {
                    visuals++;
                }
            }

            Assert.AreEqual(2, visuals, "every bought drone is drawn");
        }

        /// <summary>v2.4.5: an idle player's drone stops, the HUD and one notice say so, and the player's tool starts it again.</summary>
        [UnityTest]
        public IEnumerator DroneCharge_RunsOut_TheHudSaysSo_AndAToolStartsTheDroneAgain()
        {
            yield return Build();
            var g = _root.Game;
            Assert.IsTrue(g.Wallet.TryAdd(50_000_000 * V2Units.CreditCentsPerCredit));
            foreach (var id in new[] { "collector_count", "collector_speed", "collector_speed", "collector_speed", "collector_speed", "collector_speed" })
            {
                Assert.IsTrue(_root.TryBuy(id), id);
            }

            Assert.IsTrue(g.DronesCharged, "the first drone comes charged");
            yield return null;
            yield return null;
            Assert.IsTrue(HudShows(V2Text.DroneChargeName), "the charge is on the HUD");
            Time.timeScale = 20f;
            yield return Until(() => !g.DronesCharged && _root.Fleet.Collectors[0].Load.Count == 0, 120f, "the charge running out");
            Time.timeScale = 1f;
            yield return null;
            yield return null;
            Assert.IsTrue(HudShows(V2Text.DroneChargeLine(0, g.DroneChargeCapacity)), "the HUD says the drones wait");
            long delivered = _root.Fleet.PiecesDelivered;
            Time.timeScale = 20f;
            yield return new WaitForSeconds(60f);
            Time.timeScale = 1f;
            Assert.AreEqual(delivered, _root.Fleet.PiecesDelivered, "a minute without the player adds nothing");

            int small = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Small && g.Ledger.StateOf(id) == V2PieceState.InWorld);
            yield return AimAt(small, 2.2f);
            Assert.IsTrue(_root.HandClick());
            Assert.Greater(g.DroneCharge, 0, "the hand gives charge");
            Time.timeScale = 20f;
            yield return Until(() => _root.Fleet.PiecesDelivered > delivered, 60f, "the drone back at work");
            Time.timeScale = 1f;
        }

        private static bool HudShows(string text)
        {
            foreach (var t in Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsSortMode.None))
            {
                if (t.isActiveAndEnabled && t.text.Contains(text))
                {
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------ 24: container (E)

        [UnityTest]
        public IEnumerator Container_TakesTheBackpack_IsTowedAndAnchoredWithE()
        {
            yield return Build();
            var g = _root.Game;
            Assert.IsTrue(g.Wallet.TryAdd(1_000_000 * V2Units.CreditCentsPerCredit));
            Assert.IsTrue(_root.TryBuy("container_count"));
            int piece = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Small);
            yield return AimAt(piece, 2.2f);
            Assert.IsTrue(_root.HandClick());
            Assert.AreEqual(1, _root.BackpackCount);

            // the container waits parked at the furnace: E tows it, E again anchors it
            var c = _root.Containers.Find(1);
            Assert.AreEqual(V2ContainerMode.Parked, c.Mode);
            bool hadCargo = _root.BackpackCount > 0;
            var first = _root.UseContainer(c);
            Assert.AreEqual(hadCargo ? V2ContainerAction.Unloaded : V2ContainerAction.Towed, first, "with a backpack E unloads into the container first");
            if (hadCargo)
            {
                Assert.AreEqual(0, _root.BackpackCount, "the backpack went into the container");
                Assert.Greater(c.Count, 0);
                Assert.AreEqual(V2ContainerAction.Towed, _root.UseContainer(c), "then E tows it");
            }

            Assert.AreEqual(V2ContainerMode.Towed, c.Mode);
            Assert.AreEqual(V2ContainerAction.Anchored, _root.UseContainer(c));
            Assert.AreEqual(V2ContainerMode.Anchored, c.Mode);
        }

        [UnityTest]
        public IEnumerator Container_OnTheTowLine_LeavesTheAirlockFree_WhileThePlayerIsInside()
        {
            yield return Build();
            Assert.IsTrue(_root.Game.Wallet.TryAdd(1_000_000 * V2Units.CreditCentsPerCredit));
            Assert.IsTrue(_root.TryBuy("container_count"));
            yield return null;
            yield return null;
            Assert.IsTrue(_root.PlayerInAir, "the player starts inside the ship");
            var c = _root.Containers.Find(1);
            Assert.AreEqual(V2ContainerAction.Towed, _root.UseContainer(c));

            // right behind the returning player: in the mouth of the airlock
            var crate = GameObject.Find("V2Container_1");
            Assert.IsNotNull(crate);
            crate.transform.position = V2Space.AirlockPosition + new Vector3(0f, 0f, -1.7f);
            yield return null;
            Assert.IsTrue(V2ContainerField.InTheAirlockWay(c.X, c.Y, c.Z), "the container stands in the way");
            for (float t = 0f; t < 4f; t += Time.deltaTime)
            {
                yield return null;
            }

            Assert.AreEqual(V2ContainerMode.Towed, c.Mode, "still on the tow line");
            Assert.IsFalse(V2ContainerField.InTheAirlockWay(c.X, c.Y, c.Z), "the way out is free");
        }

        // ------------------------------------------------------------------ 29–31: save with cargo, load, no duplicates

        [UnityTest]
        public IEnumerator Save_WithCargoInTheBackpack_RestoresItWhereItWas_NothingDuplicated()
        {
            yield return Build();
            var g = _root.Game;
            int piece = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Small);
            yield return AimAt(piece, 2.2f);
            Assert.IsTrue(_root.HandClick());
            var pos = _root.Player.transform.position;
            ulong seed = g.World.Seed;
            Assert.IsTrue(_root.Save());
            Assert.IsTrue(File.Exists(Path.Combine(_dir, V2SaveStore.DefaultFileName)));
            Assert.IsFalse(File.Exists(Path.Combine(_dir, "space_cleaner_slot0.sav")), "the legacy save name is never written");
            Assert.IsFalse(File.Exists(Path.Combine(_dir, V2SaveStore.V21FileName)), "the V2.1 save name is never written");
            Destroy();
            yield return null;
            V2Root.SeedOverride = 999UL; // must be ignored: the save wins
            yield return Build();
            Assert.AreEqual(seed, _root.Game.World.Seed);
            Assert.AreEqual(V2PieceState.Carried, _root.Game.Ledger.StateOf(piece), "the piece is still carried, not back in the field");
            Assert.AreEqual(1, _root.BackpackCount);
            Assert.AreEqual(piece, _root.Backpack[0]);
            Assert.Less(Vector3.Distance(_root.Player.transform.position, pos), 0.5f, "the player is where they saved");
            Assert.IsFalse(_root.IsVisible(piece), "not drawn in the field twice");
        }

        // ------------------------------------------------------------------ 33–39: last objects, ending, statistics, new seed

        [UnityTest]
        public IEnumerator LastObjects_MarkersAfter95_Ending_Statistics_AndANewSeed()
        {
            yield return Build();
            var g = _root.Game;
            int keep = 0;
            for (int id = 0; id < g.Ledger.OriginalCount; id++)
            {
                if (id % 50 == 0 && keep < 40 && _root.Field.InCurrentSector(id))
                {
                    keep++;
                    continue; // 40 objects stay in the field
                }

                Assert.IsTrue(g.Ledger.TryPickUp(id, 77));
                Assert.IsTrue(g.Deliver(id, 77));
            }

            yield return Until(() => _root.Remaining.Active && _root.Remaining.Groups.Count > 0, 10f, "markers of the last objects");
            Assert.LessOrEqual(_root.Remaining.Groups.Count, V2Remaining.MaxGroups + V2Remaining.MaxSingles, "never thousands of markers");
            Assert.AreEqual(40, _root.Remaining.InField);
            Assert.IsFalse(_root.TryLaunchHome(), "objects left: no launch");
            for (int id = 0; id < g.Ledger.OriginalCount; id++)
            {
                if (g.Ledger.StateOf(id) == V2PieceState.InWorld)
                {
                    Assert.IsTrue(g.Ledger.TryPickUp(id, 77));
                    Assert.IsTrue(g.Deliver(id, 77));
                }
            }

            yield return Until(() => g.Endgame.State == V2EndState.Ready, 30f, "ready to launch");
            Assert.IsTrue(g.Tank.IsFull, "the tank fills without fuel upgrades");
            Assert.IsTrue(_root.TryLaunchHome());
            Assert.IsFalse(_root.TryLaunchHome(), "the launch happens once");
            yield return Until(() => _root.ResultOpen, 40f, "the cutscene and the result screen");
            Assert.AreEqual(100000, _root.Result.IdsBurned);
            Assert.AreEqual(750, _root.Result.RareCount);
            Assert.Greater(_root.Result.OverflowCreditsCents, 0, "surplus fuel was converted");
            Assert.AreEqual(100000, _root.Result.ManualOriginals + _root.Result.AutomatedOriginals);
            ulong oldSeed = g.World.Seed;
            _root.StartNextRun();
            Assert.AreNotEqual(oldSeed, _root.Game.World.Seed, "a new junkyard");
            Assert.AreEqual(0, _root.Game.Ledger.BurnedOriginals);
            Assert.AreEqual(0, _root.Game.Wallet.CreditsCents, "no carry-over");
        }

        // ------------------------------------------------------------------ visual pipeline (Unity Agent Plugin, urp-postprocessing pre-flight checks)

        [UnityTest]
        public IEnumerator PostProcessing_TheV1VolumeAndCameraStack_AreActive()
        {
            yield return Build();
            for (int i = 0; i < 5; i++)
            {
                yield return null;
            }

            var cam = _root.ViewCamera;
            var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
            Assert.AreEqual(UnityEngine.Rendering.Universal.CameraRenderType.Base, data.renderType);
            var vm = Object.FindAnyObjectByType<ToolViewModel>();
            Assert.IsNotNull(vm.ViewCamera, "the hands are drawn by the V1 overlay camera");
            Assert.Contains(vm.ViewCamera, data.cameraStack, "the overlay camera is stacked on the player camera");
            var last = data.cameraStack[data.cameraStack.Count - 1];
            var lastData = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(last);
            Assert.IsTrue(data.renderPostProcessing || lastData.renderPostProcessing, "post-processing runs on the stack (V1: on its last camera)");
            int active = 0;
            foreach (var vol in Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None))
            {
                var profile = vol.sharedProfile != null ? vol.sharedProfile : vol.profile;
                if (vol.enabled && vol.isGlobal && profile != null && profile.components.Count > 0 && (lastData.volumeLayerMask & (1 << vol.gameObject.layer)) != 0)
                {
                    active++;
                }
            }

            Assert.Greater(active, 0, "a global volume with overrides is seen by the camera (tonemapping, bloom of the V1 look)");
        }

        // ------------------------------------------------------------------ 42: QA isolation

        [Test]
        public void QaMode_IsOffWithoutTheExplicitFlag_AndRefusesTheRealProfile()
        {
            Assert.IsFalse(V2QaMode.Enabled, "the test runner has no -sc-qa flag: QA features stay off");
            Assert.IsFalse(V2QaMode.TryEnter("test"));
            Assert.IsTrue(V2QaMode.IsInsideRealProfile(Path.Combine(Application.persistentDataPath, "V2")));
            Assert.IsFalse(V2QaMode.IsInsideRealProfile(Path.Combine(Path.GetTempPath(), "sc_qa_elsewhere")));
        }

        [UnityTest]
        public IEnumerator OldV21Save_IsNeverTouched_AndV22StartsItsOwnProfile()
        {
            string old = Path.Combine(_dir, V2SaveStore.V21FileName);
            File.WriteAllBytes(old, new byte[] { 1, 2, 3, 4, 5 });
            yield return Build();
            Assert.AreEqual(0, _root.Game.Ledger.BurnedOriginals, "a new run");
            Assert.IsTrue(_root.OldProfileKept);
            Assert.IsTrue(_root.Save());
            Assert.AreEqual(new byte[] { 1, 2, 3, 4, 5 }, File.ReadAllBytes(old), "the V2.1 file is untouched");
        }
    }
}
