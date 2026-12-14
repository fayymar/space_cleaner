using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests.EditMode
{
    /// <summary>A12: debris reachability, side hatch state machine, helmet HUD logic, dialog layout, settings.</summary>
    public class A12Tests
    {
        [TearDown]
        public void TearDown() => GameSettings.UseInMemoryDefaults(false);

        // ------------------------------------------------------------------ debris reachability

        [Test]
        public void ClusterFragments_StayInsideTheGrabRadius()
        {
            foreach (float pieceRadius in new[] { 0.3f, 0.6f, 1.0f, 1.7f })
            {
                const float fragmentModelRadius = 0.8f;
                float grab = DebrisCluster.BoundingRadius(pieceRadius, fragmentModelRadius);
                for (int id = 0; id < 400; id++)
                {
                    for (int i = 0; i < DebrisCluster.Count(id); i++)
                    {
                        var f = DebrisCluster.Get(id, i, t => 3, pieceRadius);
                        float reach = f.Offset.magnitude + f.Scale * fragmentModelRadius;
                        Assert.That(reach, Is.LessThanOrEqualTo(grab + 1e-4f), $"id {id} fragment {i} sticks out of the grab sphere");
                        Assert.That(f.Offset.magnitude, Is.LessThanOrEqualTo(pieceRadius * DebrisCluster.MaxOffset + 1e-4f), "fragments hug their piece");
                    }
                }
            }
        }

        [Test]
        public void FitCollider_CoversTheWholeModel()
        {
            var mesh = new Mesh { vertices = new[] { new Vector3(-1.2f, 0f, 0f), new Vector3(1.4f, 0.3f, 0f), new Vector3(0f, 0f, 0.9f) }, triangles = new[] { 0, 1, 2 } };
            mesh.RecalculateBounds();
            var go = new GameObject("piece");
            var col = go.AddComponent<SphereCollider>();
            float r = DebrisCluster.FitCollider(col, mesh, false);
            foreach (var v in mesh.vertices)
            {
                Assert.That(v.magnitude, Is.LessThanOrEqualTo(col.radius + 1e-4f));
            }

            Assert.That(r, Is.GreaterThan(0.75f), "the old fixed 0.75 m sphere was too small for this model");
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void OrbitalDust_NeverUsesDebrisModels()
        {
            var go = new GameObject("dust");
            var dust = go.AddComponent<OrbitalDust>();
            Assert.That(dust.UsesDebrisMeshes, Is.False);
            Object.DestroyImmediate(go);
        }

        [Test]
        public void AimAdvisor_SplitsKeyPrompts()
        {
            AimAdvisor.SplitPrompt("[E] Сжечь груз (3 ед.)", out string key, out string action);
            Assert.That(key, Is.EqualTo("E"));
            Assert.That(action, Is.EqualTo("Сжечь груз (3 ед.)"));
            AimAdvisor.SplitPrompt("Камера сжигания: груз пуст", out key, out action);
            Assert.That(key, Is.Null);
            Assert.That(action, Is.EqualTo("Камера сжигания: груз пуст"));
        }

        // ------------------------------------------------------------------ side hatch

        [Test]
        public void Hatch_OpensClosesAndLocks()
        {
            var fsm = new HatchStateMachine();
            int started = 0, locked = 0;
            fsm.Started += () => started++;
            fsm.Locked += () => locked++;
            Assert.That(fsm.State, Is.EqualTo(HatchState.Closed));
            Assert.That(fsm.Toggle(false), Is.True);
            Assert.That(fsm.State, Is.EqualTo(HatchState.Opening));
            Run(fsm, HatchStateMachine.OpenSeconds + 0.1f, false);
            Assert.That(fsm.State, Is.EqualTo(HatchState.Open));
            Assert.That(fsm.Openness, Is.EqualTo(1f));
            Assert.That(fsm.Toggle(false), Is.True);
            Run(fsm, HatchStateMachine.CloseSeconds + 0.1f, false);
            Assert.That(fsm.State, Is.EqualTo(HatchState.Closed));
            Assert.That(started, Is.EqualTo(2));
            Assert.That(locked, Is.EqualTo(1));
        }

        [Test]
        public void Hatch_NeverClosesOntoThePlayer()
        {
            var fsm = new HatchStateMachine();
            fsm.Toggle(false);
            Run(fsm, 2f, false);
            Assert.That(fsm.Toggle(blocked: true), Is.False, "a manual close is refused while the doorway is occupied");
            Assert.That(fsm.State, Is.EqualTo(HatchState.Open));
            fsm.Toggle(false);
            fsm.Tick(0.3f, false);
            Assert.That(fsm.State, Is.EqualTo(HatchState.Closing));
            fsm.Tick(0.05f, blocked: true);
            Assert.That(fsm.State, Is.EqualTo(HatchState.Opening), "closing onto the player reverses");
        }

        [Test]
        public void Hatch_AutoClosesAfterThePlayerPassed_ButWaitsForAClearDoorway()
        {
            var fsm = new HatchStateMachine();
            fsm.Toggle(false);
            Run(fsm, 2f, false);
            fsm.PlayerPassed();
            Run(fsm, HatchStateMachine.AutoCloseDelay + 5f, blocked: true);
            Assert.That(fsm.State, Is.EqualTo(HatchState.Open), "someone stands in the doorway");
            Run(fsm, HatchStateMachine.AutoCloseDelay + HatchStateMachine.CloseSeconds + 0.5f, false);
            Assert.That(fsm.State, Is.EqualTo(HatchState.Closed));
        }

        [Test]
        public void Hatch_DoorZone_CoversTheDoorwayOnly()
        {
            Assert.That(CapsuleHatch.IsInDoorZone(new Vector3(1.7f, -0.2f, CapsuleHatch.DoorZCenter)), Is.True);
            Assert.That(CapsuleHatch.IsInDoorZone(new Vector3(2.3f, -0.2f, CapsuleHatch.DoorZCenter)), Is.True, "just outside, in the swing of the leaf");
            Assert.That(CapsuleHatch.IsInDoorZone(new Vector3(0f, -0.25f, -0.6f)), Is.False, "the cabin spawn point");
            Assert.That(CapsuleHatch.IsInDoorZone(new Vector3(-1.4f, 0f, -1.6f)), Is.False, "the incinerator");
            Assert.That(CapsuleHatch.IsInDoorZone(new Vector3(8f, 0f, 0f)), Is.False);
            Assert.That(CapsuleHatch.InsideCabin(new Vector3(0f, -0.25f, -0.6f)), Is.True);
            Assert.That(CapsuleHatch.InsideCabin(new Vector3(0f, 0f, -3.6f)), Is.False);
        }

        [Test]
        public void Hatch_SwingCurve_StartsWithTheUnlock()
        {
            Assert.That(HatchStateMachine.SwingCurve(0f), Is.EqualTo(0f));
            Assert.That(HatchStateMachine.SwingCurve(0.1f), Is.EqualTo(0f), "bolts retract before the leaf moves");
            Assert.That(HatchStateMachine.SwingCurve(1f), Is.EqualTo(1f));
            Assert.That(HatchStateMachine.SwingCurve(0.6f), Is.InRange(0.2f, 0.9f));
        }

        private static void Run(HatchStateMachine fsm, float seconds, bool blocked)
        {
            for (float t = 0f; t < seconds; t += 0.02f)
            {
                fsm.Tick(0.02f, blocked);
            }
        }

        // ------------------------------------------------------------------ helmet HUD

        [Test]
        public void PercentAdaptive_NeverShowsAStuckZero()
        {
            GameSettings.UseInMemoryDefaults(true);
            GameSettings.Language = GameLanguage.English;
            // Typography: English has no space before "%", Russian has one ("2.4%" / "2,4 %").
            Assert.That(UiText.PercentAdaptive(0), Is.EqualTo("0%"));
            Assert.That(UiText.PercentAdaptive(0.24), Is.EqualTo("24%"));
            Assert.That(UiText.PercentAdaptive(0.024), Is.EqualTo("2.4%"));
            Assert.That(UiText.PercentAdaptive(0.0024), Is.EqualTo("0.24%"));
            Assert.That(UiText.PercentAdaptive(0.000032), Is.EqualTo("0.0032%"));
            Assert.That(UiText.PercentAdaptive(1e-9), Does.Not.StartWith("0%"));
            Assert.That(UiText.PercentAdaptive(0.99996), Is.EqualTo("99.9%"), "not finished yet");
            Assert.That(UiText.PercentAdaptive(1.0), Is.EqualTo("100%"));
            GameSettings.Language = GameLanguage.Russian;
            Assert.That(UiText.PercentAdaptive(0.000032), Is.EqualTo("0,0032 %"));
            Assert.That(UiText.PercentAdaptive(0), Is.EqualTo("0 %"));
        }

        [Test]
        public void SegmentedGauge_LightsTheLastSegmentWhileAnythingIsLeft()
        {
            Assert.That(SegmentedArcGauge.LitSegments(0f, 30), Is.EqualTo(0));
            Assert.That(SegmentedArcGauge.LitSegments(0.001f, 30), Is.EqualTo(1));
            Assert.That(SegmentedArcGauge.LitSegments(0.5f, 30), Is.EqualTo(15));
            Assert.That(SegmentedArcGauge.LitSegments(1f, 30), Is.EqualTo(30));
        }

        [Test]
        public void Tutorial_AdvancesStepByStep_AndRemembersProgress()
        {
            var t = new TutorialTracker(0);
            Assert.That(t.Current, Is.EqualTo(TutorialStep.Look));
            t.Update(new TutorialTracker.Signals { LookDegrees = 40f });
            Assert.That(t.Current, Is.EqualTo(TutorialStep.ExitCapsule));
            t.Update(new TutorialTracker.Signals { OutsideVessels = true, FlownMetres = 10f });
            Assert.That(t.Current, Is.EqualTo(TutorialStep.Collect));
            t.Update(new TutorialTracker.Signals { Collected = true, Recycled = true });
            Assert.That(t.Current, Is.EqualTo(TutorialStep.Done));
            Assert.That(new TutorialTracker(t.DoneMask).Current, Is.EqualTo(TutorialStep.Done));
        }

        [Test]
        public void HudSettings_AreClampedAndKept()
        {
            GameSettings.UseInMemoryDefaults(true);
            Assert.That(GameSettings.HudScale, Is.EqualTo(1f));
            Assert.That(GameSettings.HudOpacity, Is.EqualTo(1f));
            Assert.That(GameSettings.HudAnimations, Is.True);
            Assert.That(GameSettings.HudHints, Is.True);
            Assert.That(GameSettings.HudHidden, Is.False);
            Assert.That(GameSettings.DebrisHighlight, Is.True, "the highlight is on by default");
            Assert.That(GameSettings.DebrisHighlightIntensity, Is.EqualTo(GameSettings.DefaultHighlightIntensity), "moderate by default");
            GameSettings.HudScale = 9f;
            GameSettings.HudOpacity = 0f;
            GameSettings.DebrisHighlightRange = 5000f;
            GameSettings.HudGlow = float.NaN;
            Assert.That(GameSettings.HudScale, Is.EqualTo(GameSettings.MaxHudScale));
            Assert.That(GameSettings.HudOpacity, Is.EqualTo(GameSettings.MinHudOpacity));
            Assert.That(GameSettings.DebrisHighlightRange, Is.EqualTo(GameSettings.MaxHighlightRange));
            Assert.That(float.IsNaN(GameSettings.HudGlow), Is.False);
            GameSettings.TutorialDone = 5;
            GameSettings.ResetAll();
            Assert.That(GameSettings.HudScale, Is.EqualTo(1f));
            Assert.That(GameSettings.TutorialDone, Is.EqualTo(5), "resetting the settings keeps the tutorial progress");
        }

        // ------------------------------------------------------------------ new game dialog

        [TestCase(1280, 720)]
        [TestCase(1920, 1080)]
        [TestCase(2560, 1440)]
        [TestCase(2560, 1080)]
        [TestCase(3440, 1440)]
        [TestCase(3840, 2160)]
        public void NewGameDialog_FitsTheScreen(int w, int h)
        {
            // HudView works in a 1080-high reference space scaled to the screen height
            float width = w / (h / 1080f);
            foreach (float bodyH in new[] { 60f, 140f, 400f })
            {
                var l = HudView.LayoutDialog(width, 1080f, 40f, bodyH, 180f, 280f);
                Assert.That(l.Rect.xMin, Is.GreaterThanOrEqualTo(0f));
                Assert.That(l.Rect.xMax, Is.LessThanOrEqualTo(width));
                Assert.That(l.Rect.yMin, Is.GreaterThanOrEqualTo(0f));
                Assert.That(l.Rect.yMax, Is.LessThanOrEqualTo(1080f));
                Assert.That(l.Rect.center.x, Is.EqualTo(width * 0.5f).Within(0.5f), "centred");
                Assert.That(l.SideBySide, Is.True, "two short buttons sit side by side");
            }

            var wide = HudView.LayoutDialog(width, 1080f, 40f, 100f, 600f, 600f);
            Assert.That(wide.SideBySide, Is.False, "long button labels stack instead of overflowing");
        }

        [Test]
        public void NewGameDialog_HasBothLanguages()
        {
            GameSettings.UseInMemoryDefaults(true);
            GameSettings.Language = GameLanguage.Russian;
            Assert.That(UiText.NewGameDialogTitle, Is.EqualTo("Начать новую игру?"));
            Assert.That(UiText.DialogCancel, Is.EqualTo("Отмена"));
            Assert.That(UiText.DialogConfirmNewGame, Is.EqualTo("Начать новую игру"));
            GameSettings.Language = GameLanguage.English;
            Assert.That(UiText.NewGameDialogTitle, Is.EqualTo("Start a new game?"));
            Assert.That(UiText.NewGameDialogBody, Does.Contain("overwrite"));
        }

        // ------------------------------------------------------------------ debris highlight

        [Test]
        public void Highlight_FadesNearAndFar_AndIsOffOutOfRange()
        {
            var cfg = ScriptableObject.CreateInstance<DebrisHighlightConfig>();
            Assert.That(cfg.RimWeight(cfg.MinRange * 0.5f), Is.EqualTo(0f), "close up the real model is seen");
            Assert.That(cfg.RimWeight((cfg.RimFadeInEnd + cfg.RimFullUntil) * 0.5f), Is.EqualTo(1f));
            Assert.That(cfg.RimWeight(cfg.RimFadeOutEnd + 1f), Is.EqualTo(0f));
            float range = 110f;
            Assert.That(cfg.HaloWeight(10f, range), Is.EqualTo(0f));
            Assert.That(cfg.HaloWeight(60f, range), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(cfg.HaloWeight(range + 1f, range), Is.EqualTo(0f), "nothing beyond the detection range");
            // smooth: no jump between neighbouring distances (the steepest fade, 3 → 7 m, changes < 12 % per 25 cm)
            for (float d = 0f; d < range; d += 0.25f)
            {
                Assert.That(Mathf.Abs(cfg.RimWeight(d + 0.25f) - cfg.RimWeight(d)), Is.LessThan(0.12f));
                Assert.That(Mathf.Abs(cfg.HaloWeight(d + 0.25f, range) - cfg.HaloWeight(d, range)), Is.LessThan(0.12f));
            }

            Object.DestroyImmediate(cfg);
        }
    }
}
