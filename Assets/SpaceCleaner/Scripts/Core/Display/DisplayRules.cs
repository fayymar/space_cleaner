using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>How the game window is shown (Windows player).</summary>
    public enum DisplayWindowMode
    {
        /// <summary>Exclusive fullscreen: the monitor switches to the chosen resolution and refresh rate.</summary>
        ExclusiveFullscreen = 0,

        /// <summary>Borderless fullscreen window: covers the desktop, runs at the desktop refresh rate.</summary>
        Borderless = 1,

        /// <summary>A normal window with a frame; it must fit the desktop.</summary>
        Windowed = 2,
    }

    /// <summary>One display mode reported by the system (Unity <c>Screen.resolutions</c>).</summary>
    public readonly struct DisplayModeInfo
    {
        public readonly int Width;
        public readonly int Height;
        public readonly uint RefreshNumerator;
        public readonly uint RefreshDenominator;

        public DisplayModeInfo(int width, int height, uint refreshNumerator, uint refreshDenominator)
        {
            Width = width;
            Height = height;
            RefreshNumerator = refreshNumerator;
            RefreshDenominator = refreshDenominator == 0 ? 1u : refreshDenominator;
        }

        public double Hz => RefreshDenominator == 0 ? 0 : (double)RefreshNumerator / RefreshDenominator;

        public override string ToString() => Width + "x" + Height + "@" + Hz.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>A screen setup the player chose (or the game restored): size, window mode and refresh rate.</summary>
    public struct DisplayChoice : IEquatable<DisplayChoice>
    {
        public int Width;
        public int Height;
        public DisplayWindowMode Mode;

        /// <summary>Only meaningful in exclusive fullscreen; the other modes run at the desktop rate.</summary>
        public uint RefreshNumerator;

        public uint RefreshDenominator;

        public DisplayChoice(int width, int height, DisplayWindowMode mode, uint refreshNumerator = 0, uint refreshDenominator = 1)
        {
            Width = width;
            Height = height;
            Mode = mode;
            RefreshNumerator = refreshNumerator;
            RefreshDenominator = refreshDenominator == 0 ? 1u : refreshDenominator;
        }

        public double Hz => RefreshDenominator == 0 ? 0 : (double)RefreshNumerator / RefreshDenominator;

        public bool IsValid => Width > 0 && Height > 0 && Enum.IsDefined(typeof(DisplayWindowMode), Mode);

        /// <summary>Same picture on screen: size and mode, and the refresh rate where it can be chosen (1 Hz tolerance).</summary>
        public bool Equals(DisplayChoice other)
        {
            if (Width != other.Width || Height != other.Height || Mode != other.Mode)
            {
                return false;
            }

            return Mode != DisplayWindowMode.ExclusiveFullscreen || Math.Abs(Hz - other.Hz) < 1.0;
        }

        public override bool Equals(object obj) => obj is DisplayChoice other && Equals(other);

        public override int GetHashCode() => (Width * 397) ^ Height ^ ((int)Mode << 28);

        public override string ToString() => Width + "x" + Height + " " + Mode + (Mode == DisplayWindowMode.ExclusiveFullscreen
            ? " @" + Hz.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "Hz"
            : string.Empty);
    }

    /// <summary>The engine's frame pacing for a VSync / FPS cap combination.</summary>
    public readonly struct FrameLimit
    {
        /// <summary>Unity <c>QualitySettings.vSyncCount</c>: 0 = off, N = wait for every N-th refresh.</summary>
        public readonly int VSyncCount;

        /// <summary>Unity <c>Application.targetFrameRate</c>: -1 = unlimited (also ignored by Unity while VSync is on).</summary>
        public readonly int TargetFrameRate;

        /// <summary>The highest frame rate the player can expect (0 = unlimited).</summary>
        public readonly double ExpectedMaxFps;

        public FrameLimit(int vSyncCount, int targetFrameRate, double expectedMaxFps)
        {
            VSyncCount = vSyncCount;
            TargetFrameRate = targetFrameRate;
            ExpectedMaxFps = expectedMaxFps;
        }
    }

    /// <summary>
    /// Display & graphics rules (pure logic, no engine calls): which resolutions and refresh rates are offered in each window
    /// mode, how a stored choice is checked against the current monitor, and how VSync and the FPS cap combine.
    /// The lists always come from the system (<c>Screen.resolutions</c>); nothing here is a hard-coded resolution list.
    /// </summary>
    public static class DisplayRules
    {
        /// <summary>Seconds the player has to confirm a new screen setup before it is rolled back.</summary>
        public const float ConfirmSeconds = 15f;

        /// <summary>FPS cap choices; 0 means "no limit".</summary>
        public static readonly int[] FpsCaps = { 30, 60, 90, 120, 144, 165, 240, 0 };

        public const int DefaultFpsCap = 60;
        public const bool DefaultVSync = false;
        public const DisplayWindowMode DefaultMode = DisplayWindowMode.Borderless;

        /// <summary>Below 720 lines the interface text gets too small to read; such modes are not offered.</summary>
        public const int MinHeight = 720;

        public const int MinWidth = 1024;

        /// <summary>Vertical pixels a window needs beyond its client area: title bar, frame and the taskbar.</summary>
        public const int WindowChrome = 80;

        /// <summary>Narrower than 5:4 the 1920×1080-authored windows would not fit; portrait modes are not offered.</summary>
        public const double MinAspect = 1.249;

        /// <summary>The highest VSync divider Unity honours on desktop.</summary>
        public const int MaxVSyncCount = 4;

        public static bool IsSupportedSize(int width, int height)
            => width >= MinWidth && height >= MinHeight && (double)width / height >= MinAspect;

        public static bool IsValidCap(int cap) => Array.IndexOf(FpsCaps, cap) >= 0;

        public static int SanitizeCap(int cap) => IsValidCap(cap) ? cap : DefaultFpsCap;

        /// <summary>Only exclusive fullscreen can change the monitor's refresh rate; the others use the desktop rate.</summary>
        public static bool RefreshSelectable(DisplayWindowMode mode) => mode == DisplayWindowMode.ExclusiveFullscreen;

        // ------------------------------------------------------------------ resolutions

        /// <summary>Distinct sizes the monitor reports, largest first (by area, then width).</summary>
        public static List<(int Width, int Height)> Sizes(IEnumerable<DisplayModeInfo> modes)
        {
            var seen = new HashSet<long>();
            var list = new List<(int, int)>();
            foreach (var m in modes)
            {
                if (!IsSupportedSize(m.Width, m.Height))
                {
                    continue;
                }

                if (seen.Add(((long)m.Width << 32) | (uint)m.Height))
                {
                    list.Add((m.Width, m.Height));
                }
            }

            SortSizes(list);
            return list;
        }

        private static void SortSizes(List<(int Width, int Height)> list)
        {
            list.Sort((a, b) =>
            {
                long aa = (long)a.Width * a.Height, bb = (long)b.Width * b.Height;
                return aa != bb ? bb.CompareTo(aa) : b.Width.CompareTo(a.Width);
            });
        }

        /// <summary>
        /// Sizes offered in a window mode. Exclusive fullscreen: every reported size. Borderless: sizes up to the desktop
        /// (the window always covers the desktop; a smaller size is rendered and scaled up). Windowed: sizes whose window,
        /// with its title bar, fits on the desktop. The desktop size itself is offered for the fullscreen modes even if the
        /// driver does not list it.
        /// </summary>
        public static List<(int Width, int Height)> AllowedSizes(IEnumerable<DisplayModeInfo> modes, DisplayWindowMode mode, int desktopWidth, int desktopHeight)
        {
            var all = Sizes(modes);
            if (mode == DisplayWindowMode.Windowed && desktopWidth > 0 && desktopHeight > 0)
            {
                // the frame, the title bar and the taskbar must fit too
                var fitting = all.FindAll(s => s.Width <= desktopWidth && s.Height <= desktopHeight - WindowChrome);
                if (fitting.Count == 0 && all.Count > 0)
                {
                    fitting.Add(all[all.Count - 1]); // tiny desktop: at least the smallest mode
                }

                return fitting;
            }

            if (mode != DisplayWindowMode.ExclusiveFullscreen)
            {
                all.RemoveAll(s => s.Width > desktopWidth || s.Height > desktopHeight);
            }

            if (desktopWidth > 0 && desktopHeight > 0 && !all.Contains((desktopWidth, desktopHeight)))
            {
                all.Add((desktopWidth, desktopHeight));
                SortSizes(all);
            }

            return all;
        }

        /// <summary>Refresh rates reported for a size, highest first; rates within 0.5 Hz of each other count once.</summary>
        public static List<DisplayModeInfo> RefreshRates(IEnumerable<DisplayModeInfo> modes, int width, int height)
        {
            var list = new List<DisplayModeInfo>();
            foreach (var m in modes)
            {
                if (m.Width != width || m.Height != height || m.Hz <= 0)
                {
                    continue;
                }

                int same = list.FindIndex(x => Math.Abs(x.Hz - m.Hz) < 0.5);
                if (same < 0)
                {
                    list.Add(m);
                }
                else if (m.Hz > list[same].Hz)
                {
                    list[same] = m; // 59.94 and 60: offer 60
                }
            }

            list.Sort((a, b) => b.Hz.CompareTo(a.Hz));
            return list;
        }

        /// <summary>The reported rate closest to a wanted one (not above it when possible), or the highest one.</summary>
        public static bool TryPickRefresh(IEnumerable<DisplayModeInfo> modes, int width, int height, double wantedHz, out DisplayModeInfo pick)
        {
            var rates = RefreshRates(modes, width, height);
            pick = default;
            if (rates.Count == 0)
            {
                return false;
            }

            pick = rates[0];
            if (wantedHz <= 0)
            {
                return true;
            }

            foreach (var r in rates)
            {
                if (Math.Abs(r.Hz - wantedHz) < 1.0)
                {
                    pick = r;
                    return true;
                }
            }

            foreach (var r in rates)
            {
                if (r.Hz <= wantedHz)
                {
                    pick = r;
                    return true;
                }
            }

            return true;
        }

        // ------------------------------------------------------------------ labels

        /// <summary>"16:9", "21:9", "32:9", "16:10", "4:3", "5:4", or the reduced ratio for anything else.</summary>
        public static string AspectLabel(int width, int height)
        {
            if (width <= 0 || height <= 0)
            {
                return "?";
            }

            double a = (double)width / height;
            if (Near(a, 16.0 / 9.0, 0.02))
            {
                return "16:9";
            }

            if (Near(a, 16.0 / 10.0, 0.02))
            {
                return "16:10";
            }

            if (Near(a, 4.0 / 3.0, 0.02))
            {
                return "4:3";
            }

            if (Near(a, 5.0 / 4.0, 0.02))
            {
                return "5:4";
            }

            if (Near(a, 3.0 / 2.0, 0.02))
            {
                return "3:2";
            }

            // marketing "21:9" covers 2560×1080 (2.37), 3440×1440 (2.39) and 3840×1600 (2.4)
            if (a >= 2.3 && a <= 2.45)
            {
                return "21:9";
            }

            if (a >= 3.4 && a <= 3.65)
            {
                return "32:9";
            }

            if (a >= 3.65 && a <= 3.9)
            {
                return "32:9"; // 3840×1080 is also sold as 32:9
            }

            int g = Gcd(width, height);
            return width / g + ":" + height / g;
        }

        /// <summary>Common names: HD, HD+, Full HD, QHD, UWQHD, 4K… (empty when there is none).</summary>
        public static string SizeName(int width, int height)
        {
            switch (width * 100000L + height)
            {
                case 1280 * 100000L + 720: return "HD";
                case 1366 * 100000L + 768: return "HD";
                case 1600 * 100000L + 900: return "HD+";
                case 1920 * 100000L + 1080: return "Full HD";
                case 1920 * 100000L + 1200: return "WUXGA";
                case 2560 * 100000L + 1080: return "UW-FHD";
                case 2560 * 100000L + 1440: return "QHD";
                case 2560 * 100000L + 1600: return "WQXGA";
                case 3440 * 100000L + 1440: return "UWQHD";
                case 3840 * 100000L + 1080: return "DFHD";
                case 3840 * 100000L + 1600: return "UW4K";
                case 3840 * 100000L + 2160: return "4K";
                case 5120 * 100000L + 1440: return "DQHD";
                case 5120 * 100000L + 2160: return "5K2K";
                case 7680 * 100000L + 2160: return "DUHD";
                case 7680 * 100000L + 4320: return "8K";
                default: return string.Empty;
            }
        }

        /// <summary>"3440 × 1440 · 21:9 · UWQHD".</summary>
        public static string SizeLabel(int width, int height)
        {
            string name = SizeName(width, height);
            return width + " × " + height + " · " + AspectLabel(width, height) + (name.Length > 0 ? " · " + name : string.Empty);
        }

        /// <summary>"144 Гц" / "59.94 Hz": whole numbers unless the rate is fractional (NTSC-style 59.94).</summary>
        public static string HzLabel(double hz, string unit)
        {
            double rounded = Math.Round(hz);
            string n = Math.Abs(hz - rounded) < 0.05
                ? rounded.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                : hz.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            return n + " " + unit;
        }

        // ------------------------------------------------------------------ defaults and safety

        /// <summary>First launch: borderless at the desktop resolution (the desktop refresh rate).</summary>
        public static DisplayChoice Default(int desktopWidth, int desktopHeight, uint desktopRefreshNum, uint desktopRefreshDen)
            => new DisplayChoice(desktopWidth, desktopHeight, DefaultMode, desktopRefreshNum, desktopRefreshDen);

        /// <summary>
        /// Checks a stored choice against the current monitor (it may have changed since). An unsupported size or mode falls
        /// back to the safe default (borderless at the desktop size); an exclusive mode with a refresh rate the monitor no
        /// longer has keeps its size with the closest available rate. Returns whether anything had to change.
        /// </summary>
        public static bool Sanitize(DisplayChoice stored, IReadOnlyCollection<DisplayModeInfo> modes, int desktopWidth, int desktopHeight,
            uint desktopRefreshNum, uint desktopRefreshDen, out DisplayChoice safe, out string reason)
        {
            var fallback = Default(desktopWidth, desktopHeight, desktopRefreshNum, desktopRefreshDen);
            reason = null;
            if (!stored.IsValid)
            {
                safe = fallback;
                reason = "invalid";
                return true;
            }

            var allowed = AllowedSizes(modes, stored.Mode, desktopWidth, desktopHeight);
            if (!allowed.Contains((stored.Width, stored.Height)))
            {
                safe = fallback;
                reason = "size";
                return true;
            }

            if (stored.Mode != DisplayWindowMode.ExclusiveFullscreen)
            {
                safe = stored;
                // the refresh rate is not ours to choose here: keep the desktop rate on record
                safe.RefreshNumerator = desktopRefreshNum;
                safe.RefreshDenominator = desktopRefreshDen == 0 ? 1u : desktopRefreshDen;
                return false;
            }

            if (!TryPickRefresh(modes, stored.Width, stored.Height, stored.Hz, out var rate))
            {
                // an exclusive size without any reported rate (e.g. the desktop size the driver did not list)
                safe = fallback;
                reason = "refresh";
                return true;
            }

            safe = stored;
            safe.RefreshNumerator = rate.RefreshNumerator;
            safe.RefreshDenominator = rate.RefreshDenominator;
            if (Math.Abs(rate.Hz - stored.Hz) >= 1.0)
            {
                reason = "refresh";
                return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ frame pacing

        /// <summary>
        /// Combines VSync and the FPS cap. VSync off: the cap is Unity's target frame rate (0 = unlimited).
        /// VSync on: Unity ignores the target frame rate, so a cap below the refresh rate is reached by waiting for every
        /// N-th refresh (144 Hz with a 60 cap → every 2nd refresh = 72 FPS; never below the cap when it can be avoided).
        /// </summary>
        public static FrameLimit Compute(bool vsync, int cap, double refreshHz)
        {
            cap = SanitizeCap(cap);
            if (!vsync)
            {
                return new FrameLimit(0, cap > 0 ? cap : -1, cap);
            }

            if (refreshHz <= 1)
            {
                return new FrameLimit(1, -1, 0); // unknown refresh: plain VSync
            }

            int n = 1;
            if (cap > 0 && cap < refreshHz - 0.5)
            {
                // the largest divider that still gives at least the cap (within 1 %: monitors report 180 Hz as 179.96,
                // and 179.96 / 3 = 59.99 is the 60 FPS the player asked for)
                n = (int)Math.Floor(refreshHz / cap + 0.01);
                n = Math.Max(1, Math.Min(MaxVSyncCount, n));
            }

            return new FrameLimit(n, -1, refreshHz / n);
        }

        private static bool Near(double a, double b, double tolerance) => Math.Abs(a - b) <= tolerance;

        private static int Gcd(int a, int b)
        {
            while (b != 0)
            {
                int t = a % b;
                a = b;
                b = t;
            }

            return Math.Max(1, a);
        }
    }

    /// <summary>
    /// The 15-second "keep these screen settings?" window. Begin() stores the last working setup; if the player neither
    /// keeps nor cancels before the time runs out, Tick() reports a rollback. Runs on real (unscaled) time: the game is
    /// usually paused while the settings are open.
    /// </summary>
    public sealed class DisplayConfirmation
    {
        public bool Pending { get; private set; }
        public DisplayChoice Previous { get; private set; }
        public DisplayChoice Candidate { get; private set; }
        public double SecondsLeft { get; private set; }

        public void Begin(DisplayChoice previous, DisplayChoice candidate, double seconds = DisplayRules.ConfirmSeconds)
        {
            Previous = previous;
            Candidate = candidate;
            SecondsLeft = seconds;
            Pending = true;
        }

        /// <summary>Returns true exactly once, when the time ran out (the caller restores <see cref="Previous"/>).</summary>
        public bool Tick(double dt)
        {
            if (!Pending)
            {
                return false;
            }

            SecondsLeft -= Math.Max(0, dt);
            if (SecondsLeft > 0)
            {
                return false;
            }

            SecondsLeft = 0;
            Pending = false;
            return true;
        }

        /// <summary>The player kept the new setup.</summary>
        public bool Keep()
        {
            bool was = Pending;
            Pending = false;
            return was;
        }

        /// <summary>The player cancelled (button or Esc): the caller restores <see cref="Previous"/>.</summary>
        public bool Cancel()
        {
            bool was = Pending;
            Pending = false;
            return was;
        }

        /// <summary>Whole seconds shown in the dialog (15, 14 … 1).</summary>
        public int ShownSeconds => (int)Math.Ceiling(Math.Max(0, SecondsLeft));
    }
}
