using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// Display & graphics settings with a fake screen (the Editor cannot switch the real one; the Windows build is checked by
    /// the <c>-sc-display</c> QA run): apply → 15 s confirmation → keep / cancel / rollback, storage across restarts,
    /// monitor change, FPS cap and VSync reaching the engine, the Graphics tab and its lists, Esc, and the game progress.
    /// </summary>
    public class DisplaySettingsTests : PrototypeWorldFixture
    {
        private sealed class FakeScreen : IScreenBackend
        {
            public List<DisplayModeInfo> List = new List<DisplayModeInfo>
            {
                new DisplayModeInfo(1280, 720, 60, 1), new DisplayModeInfo(1920, 1080, 60, 1), new DisplayModeInfo(1920, 1080, 144, 1),
                new DisplayModeInfo(2560, 1080, 100, 1), new DisplayModeInfo(2560, 1440, 144, 1), new DisplayModeInfo(3440, 1440, 60, 1),
                new DisplayModeInfo(3440, 1440, 100, 1), new DisplayModeInfo(3440, 1440, 144, 1),
            };

            public int DesktopW = 3440, DesktopH = 1440;
            public uint DesktopHz = 144;
            public string Monitor = "FAKE-UW";
            public DisplayChoice Now = new DisplayChoice(3440, 1440, DisplayWindowMode.Borderless, 144, 1);
            public readonly List<DisplayChoice> Applied = new List<DisplayChoice>();
            public FrameLimit Limit;
            public int LimitCalls;

            public DisplayModeInfo[] ReadModes() => List.ToArray();

            public bool TryReadDesktop(out int width, out int height, out uint refreshNum, out uint refreshDen, out string monitor)
            {
                width = DesktopW;
                height = DesktopH;
                refreshNum = DesktopHz;
                refreshDen = 1;
                monitor = Monitor;
                return Now.Mode != DisplayWindowMode.ExclusiveFullscreen;
            }

            public DisplayChoice ReadCurrent() => Now;

            public bool RefuseExclusive;

            public void Apply(DisplayChoice choice)
            {
                Applied.Add(choice);
                Now = choice;
                if (RefuseExclusive && choice.Mode == DisplayWindowMode.ExclusiveFullscreen)
                {
                    Now = new DisplayChoice(DesktopW, DesktopH, DisplayWindowMode.Borderless, DesktopHz, 1);
                }

                if (choice.Mode != DisplayWindowMode.ExclusiveFullscreen)
                {
                    Now.RefreshNumerator = DesktopHz;
                    Now.RefreshDenominator = 1;
                }
            }

            public void SetFrameLimit(FrameLimit limit)
            {
                Limit = limit;
                LimitCalls++;
            }

            public void CenterWindow(int width, int height)
            {
            }
        }

        private FakeScreen _screen;
        private MemoryDisplayStore _store;

        private DisplayManager StartManager(bool restore = true)
        {
            _screen ??= new FakeScreen();
            _store ??= new MemoryDisplayStore();
            return DisplayManager.Create(_screen, _store, applyToScreen: true, applyFrameLimit: true, restoreStored: restore);
        }

        [TearDown]
        public void TearDownDisplay()
        {
            if (DisplayManager.Instance != null)
            {
                Object.DestroyImmediate(DisplayManager.Instance.gameObject);
            }

            _screen = null;
            _store = null;
        }

        private static IEnumerator WaitReal(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator FirstStart_StoresTheDesktopResolution_Borderless_With60FpsCap()
        {
            var dm = StartManager();
            yield return null;
            Assert.That(dm.Confirmed, Is.EqualTo(new DisplayChoice(3440, 1440, DisplayWindowMode.Borderless)));
            Assert.That(_store.HasChoice, Is.True);
            Assert.That(dm.FpsCap, Is.EqualTo(60));
            Assert.That(dm.VSync, Is.False);
            Assert.That(_screen.Limit.TargetFrameRate, Is.EqualTo(60));
            Assert.That(_screen.Limit.VSyncCount, Is.EqualTo(0));
            Assert.That(_screen.Applied, Is.Empty, "already on the desktop resolution: nothing to switch");
        }

        [UnityTest]
        public IEnumerator UnconfirmedChange_RollsBackAfter15Seconds()
        {
            var dm = StartManager();
            var before = dm.Confirmed;
            var next = new DisplayChoice(1920, 1080, DisplayWindowMode.ExclusiveFullscreen, 144, 1);
            Assert.That(dm.RequestApply(next), Is.True);
            Assert.That(dm.Pending, Is.True);
            Assert.That(_screen.Now, Is.EqualTo(next), "applied at once, without a restart");
            yield return WaitReal(14f);
            Assert.That(dm.Pending, Is.True, "still waiting at 14 s");
            yield return WaitReal(1.6f);
            Assert.That(dm.Pending, Is.False);
            Assert.That(_screen.Now, Is.EqualTo(before), "rolled back to the last working setup");
            Assert.That(dm.Confirmed, Is.EqualTo(before));
            Assert.That(_store.LoadChoice(), Is.EqualTo(before), "the unconfirmed setup was never stored");
            Assert.That(dm.TakeNotice(), Is.EqualTo(UiText.DisplayReverted));
        }

        [UnityTest]
        public IEnumerator KeptChange_IsStored_AndRestoredOnTheNextStart()
        {
            var dm = StartManager();
            var next = new DisplayChoice(2560, 1440, DisplayWindowMode.ExclusiveFullscreen, 144, 1);
            dm.RequestApply(next);
            yield return null;
            dm.Keep();
            Assert.That(dm.Pending, Is.False);
            Assert.That(_store.LoadChoice(), Is.EqualTo(next));
            dm.SetFpsCap(144);
            dm.SetVSync(true);

            // "restart": Unity comes back in some other mode; the stored one is applied again
            Object.DestroyImmediate(dm.gameObject);
            _screen.Now = new DisplayChoice(3440, 1440, DisplayWindowMode.Borderless, 144, 1);
            _screen.Applied.Clear();
            dm = StartManager();
            yield return null;
            Assert.That(dm.Confirmed, Is.EqualTo(next));
            Assert.That(_screen.Now, Is.EqualTo(next));
            Assert.That(dm.FpsCap, Is.EqualTo(144));
            Assert.That(dm.VSync, Is.True);
            Assert.That(_screen.Limit.VSyncCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator NewMonitor_WithoutTheStoredMode_GetsSafeSettings_AndANotice()
        {
            _store = new MemoryDisplayStore();
            _store.SaveChoice(new DisplayChoice(3440, 1440, DisplayWindowMode.ExclusiveFullscreen, 144, 1));
            _screen = new FakeScreen
            {
                List = new List<DisplayModeInfo> { new DisplayModeInfo(1280, 720, 60, 1), new DisplayModeInfo(1920, 1080, 60, 1) },
                DesktopW = 1920,
                DesktopH = 1080,
                DesktopHz = 60,
                Monitor = "FAKE-FHD",
                Now = new DisplayChoice(1920, 1080, DisplayWindowMode.Borderless, 60, 1),
            };
            var dm = StartManager();
            yield return null;
            Assert.That(dm.Confirmed, Is.EqualTo(new DisplayChoice(1920, 1080, DisplayWindowMode.Borderless)));
            Assert.That(_store.LoadChoice(), Is.EqualTo(dm.Confirmed));
            Assert.That(dm.TakeNotice(), Does.Contain("1920 × 1080"));
        }

        [UnityTest]
        public IEnumerator RefusedMode_StoresWhatIsReallyOnScreen()
        {
            var dm = StartManager();
            _screen.RefuseExclusive = true; // like DXGI refusing exclusive fullscreen: Unity stays borderless
            dm.RequestApply(new DisplayChoice(2560, 1440, DisplayWindowMode.ExclusiveFullscreen, 144, 1));
            yield return null;
            dm.Keep();
            Assert.That(dm.Confirmed.Mode, Is.EqualTo(DisplayWindowMode.Borderless));
            Assert.That(_store.LoadChoice().Mode, Is.EqualTo(DisplayWindowMode.Borderless));
            Assert.That(dm.TakeNotice(), Does.Contain("2560 × 1440"));
        }

        [UnityTest]
        public IEnumerator FpsCap_AndVSync_ReachTheEngine()
        {
            var dm = StartManager();
            foreach (int cap in DisplayRules.FpsCaps)
            {
                dm.SetFpsCap(cap);
                Assert.That(_screen.Limit.VSyncCount, Is.EqualTo(0));
                Assert.That(_screen.Limit.TargetFrameRate, Is.EqualTo(cap > 0 ? cap : -1));
            }

            dm.SetFpsCap(60);
            dm.SetVSync(true);
            Assert.That(_screen.Limit.VSyncCount, Is.EqualTo(2), "60 at 144 Hz → every 2nd refresh (72 FPS)");
            dm.SetFpsCap(0);
            Assert.That(_screen.Limit.VSyncCount, Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator GraphicsTab_ShowsTheSystemLists_AppliesWithConfirmation_EscCancels_ProgressUntouched()
        {
            var dm = StartManager();
            yield return BuildWorld();
            var s = Root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 1234);
            long credits = s.Wallet.Credits;
            Root.SetPaused(true);
            Root.SetSettingsOpen(true);
            var view = Object.FindFirstObjectByType<HudView>();
            Assert.That(view, Is.Not.Null);
            view.SettingsTab = HudView.GraphicsTab;
            yield return null;
            yield return null;

            view.OpenGraphicsDropdown(1);
            yield return null;
            var expected = DisplayRules.AllowedSizes(_screen.List, DisplayWindowMode.Borderless, 3440, 1440).Select(x => DisplayRules.SizeLabel(x.Width, x.Height));
            Assert.That(view.DropdownItems, Is.EqualTo(expected), "the resolution list is the system's, for borderless");
            view.OpenGraphicsDropdown(3);
            yield return null;
            Assert.That(view.DropdownItems.Count, Is.EqualTo(8));
            Assert.That(HudView.PopupOpen, Is.True);
            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(view.OpenDropdownId, Is.EqualTo(0), "Esc closes the list");
            Assert.That(Root.SettingsOpen, Is.True, "…and not the settings");

            // apply a windowed mode, then Esc = cancel
            dm.RequestApply(new DisplayChoice(1920, 1080, DisplayWindowMode.Windowed));
            yield return null;
            Assert.That(dm.Pending, Is.True);
            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(dm.Pending, Is.False);
            Assert.That(_screen.Now.Mode, Is.EqualTo(DisplayWindowMode.Borderless), "Esc restores the previous mode");
            Assert.That(Root.SettingsOpen, Is.True);

            // apply and keep
            dm.RequestApply(new DisplayChoice(2560, 1080, DisplayWindowMode.Windowed));
            yield return null;
            dm.Keep();
            yield return null;
            Assert.That(_store.LoadChoice(), Is.EqualTo(new DisplayChoice(2560, 1080, DisplayWindowMode.Windowed)));

            // closing the settings while a change waits = cancel
            dm.RequestApply(new DisplayChoice(1280, 720, DisplayWindowMode.Windowed));
            Root.SetSettingsOpen(false);
            Assert.That(dm.Pending, Is.False);
            Assert.That(_screen.Now, Is.EqualTo(new DisplayChoice(2560, 1080, DisplayWindowMode.Windowed)));

            Assert.That(Root.Session, Is.SameAs(s), "no reload: the run goes on");
            Assert.That(s.Wallet.Credits, Is.EqualTo(credits), "screen changes never touch the progress");
        }
    }
}
