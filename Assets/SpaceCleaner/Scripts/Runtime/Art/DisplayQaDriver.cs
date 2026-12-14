using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// QA run of the display settings on the real Windows player (not used in normal play). Started with
    /// <c>-sc-display &lt;folder&gt; -sc-display-phase 1|2|3</c>. It uses a throw-away save folder and its own PlayerPrefs keys
    /// (<c>space_cleaner.display_qa.*</c>), so the player's save and display settings are never touched.
    /// Phase 1: real switches between windowed / borderless / exclusive fullscreen, resolutions and refresh rates, the
    /// 15-second rollback, cancel, FPS caps and VSync measured on real frames, and the run's progress before / after.
    /// Phase 2 (a new process): the confirmed setup came back after the restart. Phase 3: a stored mode the monitor does not
    /// have (as after a monitor change) is replaced by safe settings; then the QA keys are removed.
    /// Each phase appends to <c>display_report.md</c> and quits with code 0 (all checks passed) or 3.
    /// </summary>
    public sealed class DisplayQaDriver : MonoBehaviour
    {
        private string _dir;
        private int _phase;
        private readonly StringBuilder _report = new StringBuilder();
        private int _failed;
        private int _passed;

        private const string Prefix = "space_cleaner.display_qa.";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            string dir = Arg("-sc-display");
            if (string.IsNullOrEmpty(dir))
            {
                return;
            }

            Directory.CreateDirectory(dir);
            string save = Path.Combine(dir, "save_sandbox");
            Directory.CreateDirectory(save);
            GameRoot.SaveDirectoryOverride = save;
            GameSettings.UseInMemoryDefaults(true);
            GameRoot.ForceTitleScreen = true;
            GameSettings.Language = Arg("-sc-lang") == "en" ? GameLanguage.English : GameLanguage.Russian;
            int.TryParse(Arg("-sc-display-phase") ?? "1", out int phase);

            if (phase == 3)
            {
                // as if the settings were saved on another monitor: a mode this one does not have
                PlayerPrefs.SetInt(Prefix + "width", 7680);
                PlayerPrefs.SetInt(Prefix + "height", 4320);
                PlayerPrefs.SetInt(Prefix + "mode", (int)DisplayWindowMode.ExclusiveFullscreen);
                PlayerPrefs.SetInt(Prefix + "refresh_num", 240);
                PlayerPrefs.SetInt(Prefix + "refresh_den", 1);
                PlayerPrefs.Save();
            }
            else if (phase <= 1)
            {
                new PlayerPrefsDisplayStore(Prefix).Clear(); // a clean "first launch"
            }

            var go = new GameObject("DisplayQaDriver");
            DontDestroyOnLoad(go);
            var d = go.AddComponent<DisplayQaDriver>();
            d._dir = dir;
            d._phase = Mathf.Clamp(phase, 1, 3);
        }

        private static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name)
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        private void Check(bool ok, string what, string detail = null)
        {
            if (ok)
            {
                _passed++;
            }
            else
            {
                _failed++;
            }

            string line = "| " + (ok ? "PASS" : "**FAIL**") + " | " + what + " | " + (detail ?? string.Empty) + " |";
            _report.AppendLine(line);
            Debug.Log("[DisplayQA] " + line);
        }

        private static string Now()
        {
            var r = Screen.currentResolution.refreshRateRatio;
            return Screen.width + "x" + Screen.height + " " + Screen.fullScreenMode + " @" + r.value.ToString("0.##") + "Hz";
        }

        private IEnumerator Start()
        {
            yield return Frames(60);
            var root = FindFirstObjectByType<GameRoot>();
            var dm = DisplayManager.Instance;
            var view = FindFirstObjectByType<HudView>();
            _report.AppendLine();
            _report.AppendLine("## Phase " + _phase + " — " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            _report.AppendLine();
            if (root == null || dm == null)
            {
                _report.AppendLine("**FAIL**: no GameRoot / DisplayManager");
                Finish(3);
                yield break;
            }

            _report.AppendLine("- GPU: " + SystemInfo.graphicsDeviceName + ", API " + SystemInfo.graphicsDeviceType);
            _report.AppendLine("- Monitor: '" + dm.MonitorName + "', desktop " + dm.DesktopWidth + "x" + dm.DesktopHeight + " @" + dm.DesktopHz.ToString("0.##") + " Hz");
            _report.AppendLine("- Screen now: " + Now());
            _report.AppendLine("- Applies to screen: " + dm.AppliesToScreen);
            _report.AppendLine();
            _report.AppendLine("| Result | Check | Detail |");
            _report.AppendLine("|---|---|---|");

            switch (_phase)
            {
                case 1:
                    yield return Phase1(root, dm, view);
                    break;
                case 2:
                    yield return Phase2(root, dm);
                    break;
                default:
                    yield return Phase3(root, dm);
                    break;
            }

            Finish(_failed == 0 ? 0 : 3);
        }

        private void Finish(int code)
        {
            _report.AppendLine();
            _report.AppendLine("Phase " + _phase + ": " + _passed + " passed, " + _failed + " failed.");
            File.AppendAllText(Path.Combine(_dir, "display_report.md"), _report.ToString());
            Debug.Log("[DisplayQA] done, exit " + code);
            Application.Quit(code);
        }

        // ------------------------------------------------------------------ phase 1: switching for real

        private IEnumerator Phase1(GameRoot root, DisplayManager dm, HudView view)
        {
            // the run's progress must not change with the screen
            var s = root.Session;
            s.Wallet.TryAdd(Core.ResourceKind.Credits, 4321);
            long credits = s.Wallet.Credits;
            long world = s.Ledger.WorldUnits;
            int upgrades = s.Upgrades.Owned.Count;

            var modes = dm.Modes;
            var sb = new StringBuilder();
            foreach (var size in DisplayRules.Sizes(modes))
            {
                var sizeRates = DisplayRules.RefreshRates(modes, size.Width, size.Height);
                sb.Append(size.Width + "x" + size.Height + " (");
                for (int i = 0; i < sizeRates.Count; i++)
                {
                    sb.Append((i > 0 ? "/" : string.Empty) + sizeRates[i].Hz.ToString("0.##"));
                }

                sb.Append(") ");
            }

            Check(modes.Count > 0, "Screen.resolutions reports the monitor's modes", modes.Count + " modes: " + sb);
            Check(dm.Confirmed.Width == dm.DesktopWidth && dm.Confirmed.Height == dm.DesktopHeight && dm.Confirmed.Mode == DisplayWindowMode.Borderless,
                "first launch: the desktop resolution, borderless", dm.Confirmed.ToString());
            yield return WaitStable(dm.Confirmed);
            Check(Screen.width == dm.DesktopWidth && Screen.height == dm.DesktopHeight && Screen.fullScreenMode == FullScreenMode.FullScreenWindow,
                "first launch applied", Now());

            root.SetSettingsOpen(true);
            if (view != null)
            {
                view.SettingsTab = HudView.GraphicsTab;
            }

            yield return Shot("display_01_graphics_tab");
            if (view != null)
            {
                view.OpenGraphicsDropdown(1);
                yield return Shot("display_02_resolution_list");
                Check(view.DropdownItems.Count == dm.SizesFor(DisplayWindowMode.Borderless).Count, "resolution list = system list (borderless)", view.DropdownItems.Count + " items");
                view.OpenGraphicsDropdown(3);
                yield return Shot("display_03_fps_list");
                RequestClose(view);
            }

            // windowed sizes (must fit the desktop with the title bar)
            var windowed = dm.SizesFor(DisplayWindowMode.Windowed);
            var picks = new List<(int, int)>();
            foreach (var want in new[] { (1280, 720), (1920, 1080), (2560, 1080) })
            {
                if (windowed.Contains(want))
                {
                    picks.Add(want);
                }
            }

            if (picks.Count == 0 && windowed.Count > 0)
            {
                picks.Add(windowed[windowed.Count - 1]);
            }

            bool shotDialog = false;
            foreach (var (w, h) in picks)
            {
                var c = new DisplayChoice(w, h, DisplayWindowMode.Windowed);
                yield return ApplyAndKeep(dm, c, shotDialog ? null : "display_04_confirm_dialog");
                shotDialog = true;
                Check(Screen.width == w && Screen.height == h && Screen.fullScreenMode == FullScreenMode.Windowed, "windowed " + w + "x" + h + " without restart", Now());
            }

            yield return Shot("display_05_windowed");

            // borderless: desktop size, then a smaller render size
            yield return ApplyAndKeep(dm, new DisplayChoice(dm.DesktopWidth, dm.DesktopHeight, DisplayWindowMode.Borderless), null);
            Check(Screen.width == dm.DesktopWidth && Screen.fullScreenMode == FullScreenMode.FullScreenWindow, "borderless at the desktop size", Now());
            var bl = dm.SizesFor(DisplayWindowMode.Borderless);
            if (bl.Contains((1920, 1080)))
            {
                yield return ApplyAndKeep(dm, new DisplayChoice(1920, 1080, DisplayWindowMode.Borderless), null);
                Check(Screen.width == 1920 && Screen.height == 1080 && Screen.fullScreenMode == FullScreenMode.FullScreenWindow, "borderless 1920x1080 (scaled to the desktop)", Now());
            }

            // exclusive fullscreen: every refresh rate the monitor has at the desktop size (up to 3), and one other size
            var rates = dm.RatesFor(dm.DesktopWidth, dm.DesktopHeight);
            int tested = 0;
            foreach (var r in rates)
            {
                if (tested++ >= 3)
                {
                    break;
                }

                var c = new DisplayChoice(dm.DesktopWidth, dm.DesktopHeight, DisplayWindowMode.ExclusiveFullscreen, r.RefreshNumerator, r.RefreshDenominator);
                yield return ApplyAndKeep(dm, c, tested == 2 ? "display_06_exclusive_dialog" : null);
                double hz = Screen.currentResolution.refreshRateRatio.value;
                Check(Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen && Screen.width == c.Width && System.Math.Abs(hz - r.Hz) < 1.0,
                    "exclusive " + c.Width + "x" + c.Height + " @" + r.Hz.ToString("0.##") + " Hz", Now() + ", focused " + Application.isFocused + ", foreground " + IsForeground());
            }

            var other = dm.SizesFor(DisplayWindowMode.ExclusiveFullscreen).Find(x => x.Width == 2560 && x.Height == 1440);
            if (other.Width == 0)
            {
                other = dm.SizesFor(DisplayWindowMode.ExclusiveFullscreen).Find(x => x.Width == 1920 && x.Height == 1080);
            }

            if (other.Width > 0 && DisplayRules.TryPickRefresh(modes, other.Width, other.Height, 0, out var top))
            {
                var c = new DisplayChoice(other.Width, other.Height, DisplayWindowMode.ExclusiveFullscreen, top.RefreshNumerator, top.RefreshDenominator);
                yield return ApplyAndKeep(dm, c, null);
                Check(Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen && Screen.width == other.Width && Screen.height == other.Height,
                    "exclusive " + other.Width + "x" + other.Height + " @" + top.Hz.ToString("0.##") + " Hz", Now());
                yield return Shot("display_07_exclusive_other_size");
            }

            // VSync and the FPS limit at a high refresh rate (exclusive 1920x1080: the desktop itself runs at its own rate)
            if (DisplayRules.TryPickRefresh(modes, 1920, 1080, 0, out var fast) && fast.Hz >= 100)
            {
                var c = new DisplayChoice(1920, 1080, DisplayWindowMode.ExclusiveFullscreen, fast.RefreshNumerator, fast.RefreshDenominator);
                yield return ApplyAndKeep(dm, c, null);
                double hzNow = Screen.currentResolution.refreshRateRatio.value;
                if (Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen && hzNow > 99)
                {
                    dm.SetVSync(false);
                    dm.SetFpsCap(0);
                    float free = 0f;
                    yield return MeasureFps(v => free = v);
                    dm.SetVSync(true);
                    foreach (int cap in new[] { 0, 60 })
                    {
                        dm.SetFpsCap(cap);
                        var expect = DisplayRules.Compute(true, cap, hzNow);
                        float fps = 0f;
                        yield return MeasureFps(v => fps = v);
                        // VSync never goes above refresh / N; when the card cannot keep up with the refresh rate, VSync rounds the frame rate down
                        // (180 Hz with a card that draws 140 → 120 = every 1–2 refreshes), so the lower bound is half of what the card draws.
                        Check(fps >= Mathf.Min((float)expect.ExpectedMaxFps * 0.88f, free * 0.5f) && fps <= expect.ExpectedMaxFps * 1.04f,
                            "VSync on, limit " + UiText.FpsCapName(cap) + " at " + hzNow.ToString("0.##") + " Hz → vSyncCount " + expect.VSyncCount,
                            fps.ToString("0.0") + " FPS, expected ≈" + expect.ExpectedMaxFps.ToString("0.#") + " (without VSync " + free.ToString("0") + "), vSyncCount " + QualitySettings.vSyncCount);
                    }

                    yield return Shot("display_08b_vsync_exclusive");
                    dm.SetVSync(false);
                    dm.SetFpsCap(60);
                }
                else
                {
                    Check(false, "exclusive 1920x1080 @" + fast.Hz.ToString("0.##") + " Hz for the VSync check", Now() + ", focused " + Application.isFocused + ", foreground " + IsForeground());
                }
            }
            // the 15-second rollback (nobody presses anything)
            var working = dm.Confirmed;
            var bad = new DisplayChoice(1280, 720, DisplayWindowMode.Windowed);
            dm.RequestApply(bad);
            yield return WaitStable(bad);
            Check(dm.Pending && Screen.width == 1280 && Screen.fullScreenMode == FullScreenMode.Windowed, "unconfirmed change is on screen", Now());
            float t0 = Time.realtimeSinceStartup;
            while (dm.Pending && Time.realtimeSinceStartup - t0 < 25f)
            {
                yield return null;
            }

            float waited = Time.realtimeSinceStartup - t0;
            yield return WaitStable(working);
            Check(!dm.Pending && waited >= 13.5f && waited <= 16.5f, "rolled back after ~15 s without confirmation", waited.ToString("0.0") + " s (some of the 15 s passed while switching)");
            Check(SameAsScreen(working), "the previous working setup is back", Now() + " (expected " + working + ")");

            // cancel
            dm.RequestApply(new DisplayChoice(1920, 1080, DisplayWindowMode.Windowed));
            yield return WaitStable(new DisplayChoice(1920, 1080, DisplayWindowMode.Windowed));
            dm.Revert();
            yield return WaitStable(working);
            Check(!dm.Pending && SameAsScreen(working), "Cancel restores the previous setup", Now());

            // frame pacing on real frames (borderless desktop, settings open over the paused title world)
            yield return ApplyAndKeep(dm, new DisplayChoice(dm.DesktopWidth, dm.DesktopHeight, DisplayWindowMode.Borderless), null);
            double refresh = Screen.currentResolution.refreshRateRatio.value;
            dm.SetVSync(false);
            float unlimited = 0f;
            foreach (int cap in new[] { 0, 30, 60, 120 })
            {
                dm.SetFpsCap(cap);
                float fps = 0f;
                yield return MeasureFps(v => fps = v);
                if (cap == 0)
                {
                    unlimited = fps;
                }

                // a cap the card cannot reach here is not a failure of the limiter: then it must simply not slow the game down
                bool ok = cap > 0 ? fps <= cap * 1.06f && fps >= Mathf.Min(cap * 0.9f, unlimited * 0.9f) : fps > 66f;
                Check(ok, "FPS limit " + UiText.FpsCapName(cap) + " (VSync off)", fps.ToString("0.0") + " FPS, vSyncCount " + QualitySettings.vSyncCount + ", target " + Application.targetFrameRate);
            }

            dm.SetVSync(true);
            dm.SetFpsCap(0);
            {
                float fps = 0f;
                yield return MeasureFps(v => fps = v);
                Check(fps >= Mathf.Min((float)refresh * 0.88f, unlimited * 0.9f) && fps <= refresh * 1.04f, "VSync on, no limit → the monitor rate", fps.ToString("0.0") + " FPS at " + refresh.ToString("0.##") + " Hz, vSyncCount " + QualitySettings.vSyncCount);
            }

            dm.SetFpsCap(60);
            {
                var expect = DisplayRules.Compute(true, 60, refresh);
                float fps = 0f;
                yield return MeasureFps(v => fps = v);
                Check(fps >= Mathf.Min((float)expect.ExpectedMaxFps * 0.88f, unlimited * 0.9f) && fps <= expect.ExpectedMaxFps * 1.04f, "VSync on + 60 limit → every " + expect.VSyncCount + ". refresh",
                    fps.ToString("0.0") + " FPS, expected ≈" + expect.ExpectedMaxFps.ToString("0.#") + ", vSyncCount " + QualitySettings.vSyncCount);
            }

            yield return Shot("display_08_vsync_summary");

            // progress
            Check(root.Session == s && s.Wallet.Credits == credits && s.Ledger.WorldUnits == world && s.Upgrades.Owned.Count == upgrades,
                "game progress untouched by all the switches", "credits " + s.Wallet.Credits + ", world units " + s.Ledger.WorldUnits);

            // what phase 2 must find after the restart
            dm.SetVSync(false);
            dm.SetFpsCap(120);
            var final = picks.Count > 0 ? new DisplayChoice(picks[picks.Count - 1].Item1, picks[picks.Count - 1].Item2, DisplayWindowMode.Windowed)
                : new DisplayChoice(dm.DesktopWidth, dm.DesktopHeight, DisplayWindowMode.Borderless);
            yield return ApplyAndKeep(dm, final, null);
            File.WriteAllText(Path.Combine(_dir, "display_expected.txt"), final.Width + " " + final.Height + " " + (int)final.Mode + " 120 0");
            Check(SameAsScreen(final), "final setup for the restart check", Now());
        }

        private static void RequestClose(HudView view) => HudView.RequestClosePopup();

        // ------------------------------------------------------------------ phase 2: after a restart

        private IEnumerator Phase2(GameRoot root, DisplayManager dm)
        {
            string path = Path.Combine(_dir, "display_expected.txt");
            if (!File.Exists(path))
            {
                Check(false, "phase 1 result file", "missing");
                yield break;
            }

            var p = File.ReadAllText(path).Split(' ');
            var expected = new DisplayChoice(int.Parse(p[0]), int.Parse(p[1]), (DisplayWindowMode)int.Parse(p[2]));
            yield return WaitStable(expected);
            Check(dm.Confirmed.Equals(expected), "the confirmed setup was stored (separately from the save)", dm.Confirmed.ToString());
            Check(SameAsScreen(expected), "…and is on screen after the restart", Now());
            Check(dm.FpsCap == int.Parse(p[3]) && dm.VSync == (p[4] == "1"), "FPS limit and VSync came back", dm.FpsCap + " / VSync " + dm.VSync);
            Check(Application.targetFrameRate == dm.FpsCap && QualitySettings.vSyncCount == 0, "…and are applied", "target " + Application.targetFrameRate + ", vSyncCount " + QualitySettings.vSyncCount);
            root.SetSettingsOpen(true);
            var view = FindFirstObjectByType<HudView>();
            if (view != null)
            {
                view.SettingsTab = HudView.GraphicsTab;
            }

            yield return Shot("display_09_after_restart");
        }

        // ------------------------------------------------------------------ phase 3: unsupported stored mode

        private IEnumerator Phase3(GameRoot root, DisplayManager dm)
        {
            var safe = new DisplayChoice(dm.DesktopWidth, dm.DesktopHeight, DisplayWindowMode.Borderless);
            yield return WaitStable(safe);
            Check(dm.Confirmed.Equals(safe), "a stored 7680x4320 exclusive mode → safe borderless desktop", dm.Confirmed.ToString());
            Check(SameAsScreen(safe), "…on screen", Now());
            Check(PlayerPrefs.GetInt(Prefix + "width") == dm.DesktopWidth, "the safe setup replaced the stored one", PlayerPrefs.GetInt(Prefix + "width") + "x" + PlayerPrefs.GetInt(Prefix + "height"));
            yield return Frames(30);
            yield return Shot("display_10_safe_mode_notice");
            new PlayerPrefsDisplayStore(Prefix).Clear();
        }

        // ------------------------------------------------------------------ helpers

        private IEnumerator ApplyAndKeep(DisplayManager dm, DisplayChoice c, string dialogShot)
        {
            if (c.Mode == DisplayWindowMode.ExclusiveFullscreen)
            {
                // DXGI refuses exclusive fullscreen (0x887A0022) to a window without the focus; the QA process is started
                // from a background console, so its window may not be the active one. A player clicking "Apply" always is.
                BringToFront();
                yield return Frames(30);
            }

            bool started = dm.RequestApply(c);
            yield return WaitStable(c);
            if (dialogShot != null && started)
            {
                yield return Shot(dialogShot);
            }

            if (dm.Pending)
            {
                dm.Keep();
            }

            yield return Frames(10);
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern System.IntPtr GetActiveWindow();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(System.IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern System.IntPtr GetForegroundWindow();

        /// <summary>Whether Windows itself considers the game window the foreground one (DXGI's condition).</summary>
        public static bool IsForeground()
        {
            var h = GetActiveWindow();
            return h != System.IntPtr.Zero && GetForegroundWindow() == h;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern void keybd_event(byte vk, byte scan, uint flags, System.UIntPtr extra);

        private static void BringToFront()
        {
            var h = GetActiveWindow();
            if (h == System.IntPtr.Zero)
            {
                h = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
            }

            // Windows lets a process take the foreground right after a key event; a tap of Alt is the usual way
            keybd_event(0x12, 0, 0, System.UIntPtr.Zero);
            bool ok = SetForegroundWindow(h);
            keybd_event(0x12, 0, 2, System.UIntPtr.Zero);
            Debug.Log("[DisplayQA] bring to front: " + ok + ", foreground now " + (GetForegroundWindow() == h));
        }
#else
        private static void BringToFront()
        {
        }

        public static bool IsForeground() => Application.isFocused;
#endif

        private static bool SameAsScreen(DisplayChoice c)
        {
            var mode = Screen.fullScreenMode;
            bool modeOk = c.Mode == DisplayWindowMode.ExclusiveFullscreen ? mode == FullScreenMode.ExclusiveFullScreen
                : c.Mode == DisplayWindowMode.Borderless ? mode == FullScreenMode.FullScreenWindow
                : mode == FullScreenMode.Windowed;
            bool hzOk = c.Mode != DisplayWindowMode.ExclusiveFullscreen || c.Hz < 1 || System.Math.Abs(Screen.currentResolution.refreshRateRatio.value - c.Hz) < 1.0;
            return modeOk && hzOk && Screen.width == c.Width && Screen.height == c.Height;
        }

        /// <summary>Waits until the screen shows the setup (or 6 s), then a few more frames for the swap chain to settle.</summary>
        private static IEnumerator WaitStable(DisplayChoice c)
        {
            float end = Time.realtimeSinceStartup + 6f;
            while (!SameAsScreen(c) && Time.realtimeSinceStartup < end)
            {
                yield return null;
            }

            yield return Frames(20);
        }

        private static IEnumerator MeasureFps(System.Action<float> result)
        {
            yield return Frames(30); // settle
            float t0 = Time.realtimeSinceStartup;
            int frames = 0;
            while (Time.realtimeSinceStartup - t0 < 3f)
            {
                frames++;
                yield return null;
            }

            result(frames / (Time.realtimeSinceStartup - t0));
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
            {
                yield return null;
            }
        }

        private IEnumerator Shot(string name)
        {
            yield return Frames(12);
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(_dir, name + "_" + Screen.width + "x" + Screen.height + ".png");
            ScreenCapture.CaptureScreenshot(path);
            yield return Frames(4);
        }
    }
}
