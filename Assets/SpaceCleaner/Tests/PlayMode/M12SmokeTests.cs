using System.Collections;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>M12 in a running world: F key, scanner, containers, strategic table, lab, research timers, saves.</summary>
    public class M12SmokeTests : PrototypeWorldFixture
    {
        private IEnumerator FlyToShip()
        {
            Root.Player.Teleport(Root.SpawnPoint.position, Root.Capsule.transform.eulerAngles.y, 0f);
            Assert.That(Root.StartAutopilotTo(GameRoot.ShipDestination), Is.True);
            yield return WaitUntil(() => !Root.IsTraveling, 30f, "arrival at the ship");
        }

        // ------------------------------------------------------------------ F key and scanner

        [UnityTest]
        public IEnumerator ShortF_FiresTheScanner_WithoutTheLamp_LongF_TogglesOnlyTheLamp()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Assert.That(Root.Scanner, Is.Not.Null);
            Assert.That(s.ScannerReady, Is.True);
            InputScript.Held = new PlayerInputFrame { FlashlightHeld = true };
            yield return null;
            yield return null;
            InputScript.Held = default;
            yield return null;
            yield return null;
            Assert.That(Root.Scanner.Pulses, Is.EqualTo(1), "A tap fires one pulse.");
            Assert.That(Root.Flashlight.IsOn, Is.False, "A tap never toggles the lamp.");
            Assert.That(s.ScannerReady, Is.False, "Recharging.");
            Assert.That(s.ScannerCooldown, Is.GreaterThan(s.ScannerCooldownSeconds - 1f));

            InputScript.Held = new PlayerInputFrame { FlashlightHeld = true };
            yield return WaitSeconds(GameSettings.LongPressSeconds + 0.3f);
            Assert.That(Root.Flashlight.IsOn, Is.True, "The lamp switches while F is still held.");
            InputScript.Held = default;
            yield return null;
            yield return null;
            Assert.That(Root.Scanner.Pulses, Is.EqualTo(1), "A hold never also scans.");
        }

        [UnityTest]
        public IEnumerator Pulse_MarksTheContainerInRange_AndTheMarkerGoesWhenItIsOpened()
        {
            yield return BuildWorld();
            var s = Root.Session;
            var c = s.ComponentSources.First(x => x.IsContainer && x.Sector == 0);
            Vector3 pos = new Vector3(c.Position.X, c.Position.Y, c.Position.Z);
            PlaceAndLookAt(pos + new Vector3(0f, 0f, -2.2f), pos);
            s.Oxygen.FillToMax();
            yield return null;
            Assert.That(Root.Scanner.Pulse(), Is.True);
            yield return WaitSeconds(0.5f);
            Assert.That(Root.Scanner.Markers.Any(m => m.Source == c.Index), Is.True, "The container is marked.");
            Assert.That(Root.Scanner.Markers.All(m => m.Kind != ScanTargetKind.Hazard || s.GetSectorHazards(0) != null), Is.True, "No invented hazards.");

            var view = Root.Components.Views.First(v => v.SourceIndex == c.Index);
            Assert.That(Root.Interactor.Target, Is.SameAs(view), "The crosshair finds the container.");
            Press(new PlayerInputFrame { InteractPressed = true });
            yield return null;
            yield return null;
            Assert.That(s.IsSourceTaken(c.Index), Is.True);
            Assert.That(s.TotalResearchComponents, Is.EqualTo(c.Components.Length));
            Assert.That(Root.Scanner.Markers.Any(m => m.Source == c.Index), Is.False, "The marker disappears at once.");
            yield return WaitSeconds(1f);
            Assert.That(Root.Components.Views.Any(v => v != null && v.SourceIndex == c.Index), Is.False, "The container object is gone.");
        }

        [UnityTest]
        public IEnumerator Pulse_NeverReachesBeyondItsRadius()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Root.Player.Teleport(new Vector3(0f, 0f, 0f), 0f, 0f);
            yield return null;
            Root.Scanner.Pulse();
            yield return WaitSeconds(1f);
            Vector3 origin = Camera.main.transform.position;
            foreach (var m in Root.Scanner.Markers)
            {
                Assert.That(Vector3.Distance(m.Position, origin), Is.LessThanOrEqualTo(s.ScannerRadius + 0.01f));
            }
        }

        // ------------------------------------------------------------------ ship: table and lab

        [UnityTest]
        public IEnumerator Ship_HasTheTableAndTheLab_TheTableSetsTheDestination()
        {
            yield return BuildWorld(1f);
            yield return FlyToShip();
            var f = Root.Facilities;
            Assert.That(f, Is.Not.Null);
            Assert.That(f.Table, Is.Not.Null);
            Assert.That(f.Terminal, Is.Not.Null);

            PlaceAndLookAt(f.Table.transform.position + new Vector3(2.4f, 0.9f, 0f), f.Table.transform.position + Vector3.up * 0.8f);
            yield return null;
            yield return null;
            Assert.That(Root.Interactor.Target, Is.InstanceOf<HoloTableConsole>());
            Press(new PlayerInputFrame { InteractPressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.MapOpen, Is.True);
            Assert.That(Root.Input.GameplayEnabled, Is.False, "The map takes the controls.");
            yield return null;
            Assert.That(Root.Facilities.Map.MapCamera.enabled, Is.True);
            Assert.That(Root.SetDestination(1), Is.EqualTo(DestinationOutcome.SectorLocked), "Closed sectors cannot be chosen.");
            Root.DebugUnlockAllSectors();
            Assert.That(Root.SetDestination(2), Is.EqualTo(DestinationOutcome.Set));
            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.MapOpen, Is.False, "Esc closes the map.");
            Assert.That(Root.IsPaused, Is.False);
            Assert.That(Root.Facilities.Map.MapCamera.enabled, Is.False);
            Assert.That(Root.Session.NextFlightTarget, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator Lab_StartsAResearch_ThatGoesOnDuringAFlight_AndSurvivesARestart()
        {
            yield return BuildWorld(1f);
            yield return FlyToShip();
            var s = Root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 1000);
            foreach (var id in new[] { "capacity_1", "capacity_2", "capacity_3" })
            {
                Assert.That(s.TryPurchaseUpgrade(id), Is.EqualTo(PurchaseOutcome.Purchased));
            }

            var term = Root.Facilities.Terminal.transform.GetComponent<BoxCollider>();
            Vector3 front = Root.Facilities.Terminal.transform.TransformPoint(term.center) + Vector3.left * 1.8f;
            PlaceAndLookAt(front + Vector3.down * 0.2f, Root.Facilities.Terminal.transform.TransformPoint(term.center));
            yield return null;
            yield return null;
            Assert.That(Root.Interactor.Target, Is.InstanceOf<LabTerminal>());
            Press(new PlayerInputFrame { InteractPressed = true });
            yield return null;
            Assert.That(Root.ResearchOpen, Is.True);
            Assert.That(Root.StartResearch("t_cargo_4"), Is.EqualTo(ResearchOutcome.MissingComponents));
            s.DebugAddComponents("satellite_cpu", 1);
            s.DebugAddComponents("magnetic_coil", 1);
            Assert.That(Root.StartResearch("t_cargo_4"), Is.EqualTo(ResearchOutcome.Started));
            Root.SetResearchOpen(false);
            double left = s.FindJob("t_cargo_4").Remaining;

            // the research goes on while the capsule flies to the landing zone
            Root.Player.Teleport(Root.SpawnPoint.position, Root.Capsule.transform.eulerAngles.y, 0f);
            Assert.That(Root.StartAutopilotTo(0), Is.True);
            yield return WaitUntil(() => !Root.IsTraveling, 30f, "arrival at the landing zone");
            Assert.That(s.FindJob("t_cargo_4").Remaining, Is.LessThan(left - 0.5));

            // a restart keeps the timer and the paid components
            Root.SaveNow();
            double saved = s.FindJob("t_cargo_4").Remaining;
            DestroyWorld();
            yield return null;
            yield return BuildWorld(1f);
            var r = Root.Session;
            Assert.That(r.FindJob("t_cargo_4"), Is.Not.Null);
            Assert.That(r.FindJob("t_cargo_4").Remaining, Is.EqualTo(saved).Within(1.0));
            Assert.That(r.GetComponentCount("satellite_cpu"), Is.Zero);
            r.Tick(saved + 1, insideCapsule: true);
            Assert.That(r.IsTechResearched("t_cargo_4"), Is.True);
            Assert.That(r.TryPurchaseUpgrade("capacity_4"), Is.EqualTo(PurchaseOutcome.Purchased));
        }

        [UnityTest]
        public IEnumerator ScreensOpen_AndHideTheHud()
        {
            yield return BuildWorld(1f);
            yield return FlyToShip();
            var hud = Object.FindFirstObjectByType<HudCanvas>();
            Assert.That(hud.ContentVisible, Is.True);
            Root.SetResearchOpen(true);
            yield return null;
            yield return null;
            Assert.That(hud.ContentVisible, Is.False);
            var tree = Object.FindFirstObjectByType<TechTreeScreen>();
            Assert.That(tree, Is.Not.Null);
            tree.SetBranch(TechBranch.ScanningDefense);
            yield return null;
            Assert.That(tree.Branch, Is.EqualTo(TechBranch.ScanningDefense));
            Root.SetResearchOpen(false);
            Root.SetMapOpen(true);
            yield return null;
            var map = Object.FindFirstObjectByType<StrategicMapScreen>();
            map.Select(0);
            Assert.That(map.Selected, Is.EqualTo(0));
            Root.SetMapOpen(false);
            yield return null;
            yield return null;
            Assert.That(hud.ContentVisible, Is.True);
        }
    }
}
