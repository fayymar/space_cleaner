using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>Display & graphics settings: resolution lists, window-mode limits, monitor changes, VSync + FPS cap, confirmation.</summary>
    public class DisplayRulesTests
    {
        private static DisplayModeInfo M(int w, int h, double hz)
        {
            // fractional rates the way Windows reports them (59.94 = 60000/1001)
            return System.Math.Abs(hz - System.Math.Round(hz)) > 0.001
                ? new DisplayModeInfo(w, h, (uint)System.Math.Round(hz * 1001), 1001)
                : new DisplayModeInfo(w, h, (uint)hz, 1);
        }

        /// <summary>A 3440×1440 ultrawide monitor (like the owner's) with the usual driver list.</summary>
        private static List<DisplayModeInfo> Ultrawide() => new List<DisplayModeInfo>
        {
            M(640, 480, 60), M(800, 600, 60), M(1024, 768, 60), M(1280, 720, 60), M(1280, 1024, 60), M(1600, 900, 60),
            M(1920, 1080, 59.94), M(1920, 1080, 60), M(1920, 1080, 100), M(1920, 1080, 144),
            M(2560, 1080, 60), M(2560, 1080, 100), M(2560, 1440, 60), M(2560, 1440, 144),
            M(3440, 1440, 50), M(3440, 1440, 60), M(3440, 1440, 100), M(3440, 1440, 144),
        };

        private static List<DisplayModeInfo> SuperUltrawide() => new List<DisplayModeInfo>
        {
            M(1920, 1080, 60), M(2560, 1440, 60), M(3840, 1080, 120), M(5120, 1440, 60), M(5120, 1440, 120), M(5120, 1440, 240),
        };

        [Test]
        public void Sizes_AreDistinct_LargestFirst_AndSkipUnreadablyTinyModes()
        {
            var sizes = DisplayRules.Sizes(Ultrawide());
            Assert.That(sizes.First(), Is.EqualTo((3440, 1440)));
            Assert.That(sizes.Distinct().Count(), Is.EqualTo(sizes.Count));
            Assert.That(sizes, Has.No.Member((640, 480)).And.No.Member((800, 600)));
            Assert.That(sizes, Has.Member((1280, 720)).And.Member((1920, 1080)).And.Member((2560, 1440)).And.Member((2560, 1080)));
            for (int i = 1; i < sizes.Count; i++)
            {
                Assert.That((long)sizes[i - 1].Width * sizes[i - 1].Height, Is.GreaterThanOrEqualTo((long)sizes[i].Width * sizes[i].Height));
            }
        }

        [Test]
        public void Labels_NameTheCommonFormats()
        {
            Assert.That(DisplayRules.AspectLabel(1280, 720), Is.EqualTo("16:9"));
            Assert.That(DisplayRules.AspectLabel(1920, 1080), Is.EqualTo("16:9"));
            Assert.That(DisplayRules.AspectLabel(3840, 2160), Is.EqualTo("16:9"));
            Assert.That(DisplayRules.AspectLabel(2560, 1080), Is.EqualTo("21:9"));
            Assert.That(DisplayRules.AspectLabel(3440, 1440), Is.EqualTo("21:9"));
            Assert.That(DisplayRules.AspectLabel(5120, 1440), Is.EqualTo("32:9"));
            Assert.That(DisplayRules.AspectLabel(3840, 1080), Is.EqualTo("32:9"));
            Assert.That(DisplayRules.AspectLabel(1920, 1200), Is.EqualTo("16:10"));
            Assert.That(DisplayRules.AspectLabel(1280, 1024), Is.EqualTo("5:4"));
            Assert.That(DisplayRules.SizeLabel(1280, 720), Is.EqualTo("1280 × 720 · 16:9 · HD"));
            Assert.That(DisplayRules.SizeLabel(1920, 1080), Does.Contain("Full HD"));
            Assert.That(DisplayRules.SizeLabel(2560, 1440), Does.Contain("QHD"));
            Assert.That(DisplayRules.SizeLabel(3840, 2160), Does.Contain("4K"));
            Assert.That(DisplayRules.SizeLabel(1720, 1000), Is.EqualTo("1720 × 1000 · 43:25"));
            Assert.That(DisplayRules.HzLabel(144, "Гц"), Is.EqualTo("144 Гц"));
            Assert.That(DisplayRules.HzLabel(60000.0 / 1001, "Hz"), Is.EqualTo("59.94 Hz"));
        }

        [Test]
        public void RefreshRates_ComeFromTheSystemList_PerResolution()
        {
            var rates = DisplayRules.RefreshRates(Ultrawide(), 3440, 1440).Select(r => System.Math.Round(r.Hz)).ToList();
            Assert.That(rates, Is.EqualTo(new double[] { 144, 100, 60, 50 }));
            var fhd = DisplayRules.RefreshRates(Ultrawide(), 1920, 1080);
            Assert.That(fhd.Select(r => System.Math.Round(r.Hz, 2)), Is.EqualTo(new[] { 144.0, 100.0, 60.0 }), "59.94 and 60 count once");
            Assert.That(DisplayRules.RefreshRates(Ultrawide(), 1280, 1024).Count, Is.EqualTo(1));
            Assert.That(DisplayRules.RefreshRates(Ultrawide(), 5120, 1440), Is.Empty);
        }

        [Test]
        public void WindowModes_LimitTheOffer()
        {
            var modes = Ultrawide();
            var exclusive = DisplayRules.AllowedSizes(modes, DisplayWindowMode.ExclusiveFullscreen, 3440, 1440);
            var borderless = DisplayRules.AllowedSizes(modes, DisplayWindowMode.Borderless, 3440, 1440);
            var windowed = DisplayRules.AllowedSizes(modes, DisplayWindowMode.Windowed, 3440, 1440);
            Assert.That(exclusive, Has.Member((3440, 1440)));
            Assert.That(borderless, Has.Member((3440, 1440)));
            Assert.That(windowed, Has.No.Member((3440, 1440)), "a window as tall as the desktop would hide its title bar");
            Assert.That(windowed, Has.No.Member((2560, 1440)));
            Assert.That(windowed, Has.Member((2560, 1080)).And.Member((1920, 1080)).And.Member((1280, 720)));
            Assert.That(DisplayRules.RefreshSelectable(DisplayWindowMode.ExclusiveFullscreen), Is.True);
            Assert.That(DisplayRules.RefreshSelectable(DisplayWindowMode.Borderless), Is.False);
            Assert.That(DisplayRules.RefreshSelectable(DisplayWindowMode.Windowed), Is.False);

            // 32:9: every size of the monitor up to the desktop
            var su = DisplayRules.AllowedSizes(SuperUltrawide(), DisplayWindowMode.Borderless, 5120, 1440);
            Assert.That(su.First(), Is.EqualTo((5120, 1440)));
            Assert.That(su, Has.Member((3840, 1080)));
        }

        [Test]
        public void DesktopSize_IsOfferedEvenIfTheDriverOmitsIt()
        {
            var modes = new List<DisplayModeInfo> { M(1920, 1080, 60), M(1280, 720, 60) };
            var sizes = DisplayRules.AllowedSizes(modes, DisplayWindowMode.Borderless, 2560, 1600);
            Assert.That(sizes.First(), Is.EqualTo((2560, 1600)));
        }

        [Test]
        public void FirstLaunch_UsesTheDesktopResolution_Borderless()
        {
            var d = DisplayRules.Default(3440, 1440, 144, 1);
            Assert.That(d.Width, Is.EqualTo(3440));
            Assert.That(d.Height, Is.EqualTo(1440));
            Assert.That(d.Mode, Is.EqualTo(DisplayWindowMode.Borderless));
            Assert.That(DisplayRules.DefaultFpsCap, Is.EqualTo(60));
            Assert.That(DisplayRules.FpsCaps, Is.EqualTo(new[] { 30, 60, 90, 120, 144, 165, 240, 0 }));
        }

        [Test]
        public void Sanitize_KeepsASupportedChoice()
        {
            var stored = new DisplayChoice(2560, 1440, DisplayWindowMode.ExclusiveFullscreen, 144, 1);
            bool changed = DisplayRules.Sanitize(stored, Ultrawide(), 3440, 1440, 144, 1, out var safe, out _);
            Assert.That(changed, Is.False);
            Assert.That(safe, Is.EqualTo(stored));
        }

        [Test]
        public void Sanitize_AfterAMonitorChange_FallsBackToSafeBorderlessDesktop()
        {
            // saved on the 3440×1440 monitor, now started on a 1920×1080 one
            var fhdMonitor = new List<DisplayModeInfo> { M(1280, 720, 60), M(1920, 1080, 60), M(1600, 900, 60) };
            var stored = new DisplayChoice(3440, 1440, DisplayWindowMode.ExclusiveFullscreen, 144, 1);
            bool changed = DisplayRules.Sanitize(stored, fhdMonitor, 1920, 1080, 60, 1, out var safe, out string reason);
            Assert.That(changed, Is.True);
            Assert.That(reason, Is.EqualTo("size"));
            Assert.That(safe, Is.EqualTo(new DisplayChoice(1920, 1080, DisplayWindowMode.Borderless, 60, 1)));

            // a window that no longer fits the smaller desktop
            var win = new DisplayChoice(2560, 1080, DisplayWindowMode.Windowed);
            Assert.That(DisplayRules.Sanitize(win, fhdMonitor, 1920, 1080, 60, 1, out safe, out _), Is.True);
            Assert.That(safe.Mode, Is.EqualTo(DisplayWindowMode.Borderless));

            // garbage from a hand-edited registry
            Assert.That(DisplayRules.Sanitize(new DisplayChoice(0, -5, (DisplayWindowMode)9), fhdMonitor, 1920, 1080, 60, 1, out safe, out reason), Is.True);
            Assert.That(reason, Is.EqualTo("invalid"));
            Assert.That(safe.Width, Is.EqualTo(1920));
        }

        [Test]
        public void Sanitize_MissingRefreshRate_PicksTheClosestLowerOne()
        {
            // the 144 Hz mode is gone (other cable / monitor): keep the size, use 100 Hz
            var modes = new List<DisplayModeInfo> { M(2560, 1440, 60), M(2560, 1440, 100), M(3440, 1440, 100) };
            var stored = new DisplayChoice(2560, 1440, DisplayWindowMode.ExclusiveFullscreen, 144, 1);
            Assert.That(DisplayRules.Sanitize(stored, modes, 3440, 1440, 100, 1, out var safe, out string reason), Is.True);
            Assert.That(reason, Is.EqualTo("refresh"));
            Assert.That(safe.Width, Is.EqualTo(2560));
            Assert.That(safe.Hz, Is.EqualTo(100).Within(0.01));
        }

        [Test]
        public void VSyncOff_TheCapIsTheTargetFrameRate()
        {
            foreach (int cap in new[] { 30, 60, 90, 120, 144, 165, 240 })
            {
                var l = DisplayRules.Compute(false, cap, 144);
                Assert.That(l.VSyncCount, Is.EqualTo(0));
                Assert.That(l.TargetFrameRate, Is.EqualTo(cap));
            }

            var unlimited = DisplayRules.Compute(false, 0, 144);
            Assert.That(unlimited.TargetFrameRate, Is.EqualTo(-1));
            Assert.That(unlimited.VSyncCount, Is.EqualTo(0));
            Assert.That(DisplayRules.Compute(false, 77, 144).TargetFrameRate, Is.EqualTo(60), "an unknown cap falls back to the default");
        }

        [Test]
        public void VSyncOn_FollowsTheMonitor_AndHonoursALowerCapWithADivider()
        {
            var plain = DisplayRules.Compute(true, 0, 144);
            Assert.That(plain.VSyncCount, Is.EqualTo(1));
            Assert.That(plain.TargetFrameRate, Is.EqualTo(-1), "Unity ignores the target frame rate under VSync");
            Assert.That(plain.ExpectedMaxFps, Is.EqualTo(144).Within(0.01));

            Assert.That(DisplayRules.Compute(true, 240, 144).VSyncCount, Is.EqualTo(1), "a cap above the refresh rate changes nothing");
            Assert.That(DisplayRules.Compute(true, 60, 60).VSyncCount, Is.EqualTo(1));
            Assert.That(DisplayRules.Compute(true, 60, 59.94).VSyncCount, Is.EqualTo(1));

            var half = DisplayRules.Compute(true, 60, 144);
            Assert.That(half.VSyncCount, Is.EqualTo(2));
            Assert.That(half.ExpectedMaxFps, Is.EqualTo(72).Within(0.01), "never below the cap when it can be avoided");
            Assert.That(DisplayRules.Compute(true, 30, 60).VSyncCount, Is.EqualTo(2));
            Assert.That(DisplayRules.Compute(true, 60, 179.96).VSyncCount, Is.EqualTo(3), "found in the build: 180 Hz is reported as 179.96");
            Assert.That(DisplayRules.Compute(true, 30, 59.94).VSyncCount, Is.EqualTo(2));
            Assert.That(DisplayRules.Compute(true, 60, 165).VSyncCount, Is.EqualTo(2), "82.5 FPS: no divider gives 60 at 165 Hz without going below");
            Assert.That(DisplayRules.Compute(true, 60, 120).VSyncCount, Is.EqualTo(2));
            Assert.That(DisplayRules.Compute(true, 30, 240).VSyncCount, Is.EqualTo(DisplayRules.MaxVSyncCount));
            Assert.That(DisplayRules.Compute(true, 60, 0).VSyncCount, Is.EqualTo(1), "unknown refresh rate: plain VSync");
        }

        [Test]
        public void Confirmation_RollsBackAfter15Seconds_Once()
        {
            var c = new DisplayConfirmation();
            var prev = new DisplayChoice(3440, 1440, DisplayWindowMode.Borderless);
            var next = new DisplayChoice(1920, 1080, DisplayWindowMode.ExclusiveFullscreen, 144, 1);
            c.Begin(prev, next);
            Assert.That(DisplayRules.ConfirmSeconds, Is.EqualTo(15f));
            Assert.That(c.Pending, Is.True);
            Assert.That(c.ShownSeconds, Is.EqualTo(15));
            Assert.That(c.Tick(14.5), Is.False);
            Assert.That(c.ShownSeconds, Is.EqualTo(1));
            Assert.That(c.Tick(0.6), Is.True, "time is up: roll back");
            Assert.That(c.Pending, Is.False);
            Assert.That(c.Previous, Is.EqualTo(prev));
            Assert.That(c.Tick(10), Is.False, "the rollback is reported once");
        }

        [Test]
        public void Confirmation_KeepAndCancel_EndItWithoutARollback()
        {
            var c = new DisplayConfirmation();
            c.Begin(new DisplayChoice(1920, 1080, DisplayWindowMode.Borderless), new DisplayChoice(1280, 720, DisplayWindowMode.Windowed));
            Assert.That(c.Keep(), Is.True);
            Assert.That(c.Tick(100), Is.False);
            Assert.That(c.Keep(), Is.False);
            c.Begin(new DisplayChoice(1920, 1080, DisplayWindowMode.Borderless), new DisplayChoice(1280, 720, DisplayWindowMode.Windowed));
            Assert.That(c.Cancel(), Is.True);
            Assert.That(c.Pending, Is.False);
            Assert.That(c.Tick(100), Is.False);
        }

        [Test]
        public void Choice_Equality_IgnoresRefreshOutsideExclusiveFullscreen()
        {
            Assert.That(new DisplayChoice(1920, 1080, DisplayWindowMode.Borderless, 60, 1), Is.EqualTo(new DisplayChoice(1920, 1080, DisplayWindowMode.Borderless, 144, 1)));
            Assert.That(new DisplayChoice(1920, 1080, DisplayWindowMode.ExclusiveFullscreen, 60, 1), Is.Not.EqualTo(new DisplayChoice(1920, 1080, DisplayWindowMode.ExclusiveFullscreen, 144, 1)));
            Assert.That(new DisplayChoice(1920, 1080, DisplayWindowMode.ExclusiveFullscreen, 60000, 1001), Is.EqualTo(new DisplayChoice(1920, 1080, DisplayWindowMode.ExclusiveFullscreen, 60, 1)));
        }
    }
}
