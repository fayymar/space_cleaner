using System;
using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>What the display manager needs from the engine (the real one, or a fake in tests).</summary>
    public interface IScreenBackend
    {
        /// <summary>Modes of the monitor the window is on (Unity <c>Screen.resolutions</c>).</summary>
        DisplayModeInfo[] ReadModes();

        /// <summary>The desktop as the system reports it now. False while exclusive fullscreen hides it.</summary>
        bool TryReadDesktop(out int width, out int height, out uint refreshNum, out uint refreshDen, out string monitor);

        /// <summary>What is on screen now (render size, window mode, monitor refresh rate).</summary>
        DisplayChoice ReadCurrent();

        void Apply(DisplayChoice choice);

        void SetFrameLimit(FrameLimit limit);

        /// <summary>Puts a window in the middle of the desktop work area (no-op for fullscreen modes).</summary>
        void CenterWindow(int width, int height);
    }

    /// <summary>Where confirmed display settings live: next to the other player settings, never in the save file.</summary>
    public interface IDisplayStore
    {
        bool HasChoice { get; }
        DisplayChoice LoadChoice();
        void SaveChoice(DisplayChoice choice);
        int FpsCap { get; set; }
        bool VSync { get; set; }
        string Monitor { get; set; }
        void Clear();
    }

    /// <summary>
    /// Display & graphics settings (resolution, window mode, refresh rate, FPS cap, VSync) for the Windows player.
    /// Changes to the screen itself are applied at once but stay provisional for <see cref="DisplayRules.ConfirmSeconds"/>:
    /// unless the player keeps them, the last working setup comes back (protection from black screens and unsupported modes).
    /// Only confirmed setups are stored, in PlayerPrefs, separate from the save. At start the stored setup is checked against
    /// the current monitor and replaced by a safe one if the monitor no longer supports it.
    /// In the Editor and in the QA capture / perf modes nothing is applied to the screen or the frame pacing.
    /// </summary>
    public sealed class DisplayManager : MonoBehaviour
    {
        public static DisplayManager Instance { get; private set; }

        /// <summary>Raised when the screen setup, the frame pacing or the pending confirmation changes.</summary>
        public event Action Changed;

        private IScreenBackend _backend;
        private IDisplayStore _store;
        private bool _applyToScreen;
        private bool _applyFrameLimit;
        private DisplayModeInfo[] _modes = Array.Empty<DisplayModeInfo>();
        private int _desktopW, _desktopH;
        private uint _desktopNum, _desktopDen = 1;
        private string _monitor = string.Empty;
        private double _lastTick;
        private float _nextPoll;
        private int _centerInFrames = -1;
        private double _appliedRefresh = -1;
        private string _notice;

        public DisplayConfirmation Confirmation { get; } = new DisplayConfirmation();

        /// <summary>The last setup the player kept (or the safe one restored at start).</summary>
        public DisplayChoice Confirmed { get; private set; }

        public bool Pending => Confirmation.Pending;
        public int FpsCap => _store != null ? DisplayRules.SanitizeCap(_store.FpsCap) : DisplayRules.DefaultFpsCap;
        public bool VSync => _store != null && _store.VSync;
        public IReadOnlyList<DisplayModeInfo> Modes => _modes;
        public int DesktopWidth => _desktopW;
        public int DesktopHeight => _desktopH;
        public double DesktopHz => _desktopDen == 0 ? 0 : (double)_desktopNum / _desktopDen;
        public string MonitorName => _monitor;

        /// <summary>True when changes reach the real screen (Windows player); false in the Editor and QA capture runs.</summary>
        public bool AppliesToScreen => _applyToScreen;

        /// <summary>What the screen shows right now (may differ from <see cref="Confirmed"/> while a change waits for confirmation).</summary>
        public DisplayChoice Current => _backend != null ? _backend.ReadCurrent() : Confirmed;

        /// <summary>The frame pacing in effect (refresh rate of the monitor now).</summary>
        public FrameLimit Limit => DisplayRules.Compute(VSync, FpsCap, CurrentHz());

        // ------------------------------------------------------------------ start-up

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null)
            {
                return;
            }

            bool qaCapture = HasArg("-sc-capture") || HasArg("-sc-perf");
            bool cliScreen = HasArg("-screen-width") || HasArg("-screen-height") || HasArg("-screen-fullscreen");
            string prefix = Arg("-sc-display-prefix");
            if (string.IsNullOrEmpty(prefix) && HasArg("-sc-display"))
            {
                prefix = "space_cleaner.display_qa."; // the QA run never touches the player's own display settings
            }

            IDisplayStore store = qaCapture
                ? (IDisplayStore)new MemoryDisplayStore()
                : new PlayerPrefsDisplayStore(string.IsNullOrEmpty(prefix) ? PlayerPrefsDisplayStore.DefaultPrefix : prefix);
            bool real = !Application.isEditor && !qaCapture;
            Create(new UnityScreenBackend(), store, applyToScreen: real, applyFrameLimit: real, restoreStored: real && !cliScreen);
        }

        /// <summary>Creates the manager (tests pass a fake backend and an in-memory store).</summary>
        public static DisplayManager Create(IScreenBackend backend, IDisplayStore store, bool applyToScreen, bool applyFrameLimit, bool restoreStored)
        {
            if (Instance != null)
            {
                Destroy(Instance.gameObject);
                Instance = null;
            }

            var go = new GameObject("DisplayManager");
            DontDestroyOnLoad(go);
            var m = go.AddComponent<DisplayManager>();
            Instance = m;
            m._backend = backend;
            m._store = store;
            m._applyToScreen = applyToScreen;
            m._applyFrameLimit = applyFrameLimit;
            m.Init(restoreStored);
            return m;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Init(bool restoreStored)
        {
            RefreshSystemInfo(force: true);
            var current = _backend.ReadCurrent();
            if (!_store.HasChoice)
            {
                // first launch: the desktop resolution, borderless
                Confirmed = DisplayRules.Default(_desktopW, _desktopH, _desktopNum, _desktopDen);
                _store.SaveChoice(Confirmed);
                _store.Monitor = _monitor;
                if (restoreStored && !Confirmed.Equals(current))
                {
                    ApplyToScreen(Confirmed);
                }
            }
            else
            {
                var stored = _store.LoadChoice();
                bool changed = DisplayRules.Sanitize(stored, _modes, _desktopW, _desktopH, _desktopNum, _desktopDen, out var safe, out string reason);
                Confirmed = safe;
                if (changed)
                {
                    _store.SaveChoice(safe);
                    _notice = reason == "refresh" ? UiText.DisplayNoticeRefresh(safe) : UiText.DisplayNoticeSafe(safe);
                    Debug.Log("[Display] stored " + stored + " is not supported by '" + _monitor + "' (" + reason + "); using " + safe);
                }

                _store.Monitor = _monitor;
                if (restoreStored && !safe.Equals(current))
                {
                    // e.g. the game was closed while a change waited for confirmation: Unity restored the unconfirmed mode
                    ApplyToScreen(safe);
                }
            }

            _lastTick = Time.realtimeSinceStartupAsDouble;
            ApplyFrameLimit(force: true);
        }

        // ------------------------------------------------------------------ queries for the settings screen

        public List<(int Width, int Height)> SizesFor(DisplayWindowMode mode) => DisplayRules.AllowedSizes(_modes, mode, _desktopW, _desktopH);

        public List<DisplayModeInfo> RatesFor(int width, int height) => DisplayRules.RefreshRates(_modes, width, height);

        /// <summary>Notice for the player (e.g. "the monitor changed, safe settings restored"); returned once.</summary>
        public string TakeNotice()
        {
            string n = _notice;
            _notice = null;
            return n;
        }

        // ------------------------------------------------------------------ changes

        /// <summary>
        /// Applies a new screen setup at once and opens the confirmation (unless it is what is already on screen).
        /// The refresh rate is taken from the system list: for exclusive fullscreen the closest available rate, otherwise
        /// the desktop rate.
        /// </summary>
        public bool RequestApply(DisplayChoice candidate)
        {
            if (Pending || !candidate.IsValid)
            {
                return false;
            }

            candidate = Normalize(candidate);
            if (candidate.Equals(Confirmed) && candidate.Equals(_backend.ReadCurrent()))
            {
                return false;
            }

            Confirmation.Begin(Confirmed, candidate);
            _lastTick = Time.realtimeSinceStartupAsDouble;
            ApplyToScreen(candidate);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Keeps the new setup (dialog "Save").</summary>
        public void Keep()
        {
            if (!Confirmation.Keep())
            {
                return;
            }

            Confirmed = Confirmation.Candidate;
            _notice = UiText.DisplayKept;
            if (_applyToScreen)
            {
                // the system may refuse a mode (e.g. exclusive fullscreen while another window has the focus: Unity falls back to
                // borderless). Store what is really on screen, not what was asked for.
                var actual = _backend.ReadCurrent();
                if (actual.IsValid && (actual.Mode != Confirmed.Mode || actual.Width != Confirmed.Width || actual.Height != Confirmed.Height))
                {
                    Debug.Log("[Display] asked for " + Confirmed + ", the system shows " + actual + ": keeping what is on screen");
                    _notice = UiText.DisplayFellBack(Confirmed, actual);
                    Confirmed = actual;
                }
            }

            _store.SaveChoice(Confirmed);
            _store.Monitor = _monitor;
            ApplyFrameLimit(force: true);
            Changed?.Invoke();
        }

        /// <summary>Restores the last working setup (dialog "Cancel", Esc, or the countdown ran out).</summary>
        public void Revert()
        {
            if (!Confirmation.Cancel())
            {
                return;
            }

            RestorePrevious();
        }

        private void RestorePrevious()
        {
            ApplyToScreen(Confirmation.Previous);
            Confirmed = Confirmation.Previous;
            _notice = UiText.DisplayReverted;
            Changed?.Invoke();
        }

        public void SetFpsCap(int cap)
        {
            cap = DisplayRules.SanitizeCap(cap);
            if (_store.FpsCap == cap)
            {
                return;
            }

            _store.FpsCap = cap;
            ApplyFrameLimit(force: true);
            Changed?.Invoke();
        }

        public void SetVSync(bool on)
        {
            if (_store.VSync == on)
            {
                return;
            }

            _store.VSync = on;
            ApplyFrameLimit(force: true);
            Changed?.Invoke();
        }

        /// <summary>Graphics defaults: FPS cap 60, VSync off, the High preset and borderless at the desktop resolution
        /// (the screen change itself still asks for confirmation).</summary>
        public void ResetToDefaults()
        {
            _store.FpsCap = DisplayRules.DefaultFpsCap;
            _store.VSync = DisplayRules.DefaultVSync;
            GameSettings.Graphics = GraphicsQuality.High;
            ApplyFrameLimit(force: true);
            RefreshSystemInfo(force: true);
            RequestApply(DisplayRules.Default(_desktopW, _desktopH, _desktopNum, _desktopDen));
            Changed?.Invoke();
        }

        private DisplayChoice Normalize(DisplayChoice c)
        {
            if (c.Mode == DisplayWindowMode.ExclusiveFullscreen)
            {
                if (DisplayRules.TryPickRefresh(_modes, c.Width, c.Height, c.Hz, out var rate))
                {
                    c.RefreshNumerator = rate.RefreshNumerator;
                    c.RefreshDenominator = rate.RefreshDenominator;
                }
            }
            else
            {
                c.RefreshNumerator = _desktopNum;
                c.RefreshDenominator = _desktopDen == 0 ? 1u : _desktopDen;
            }

            return c;
        }

        private void ApplyToScreen(DisplayChoice c)
        {
            // Editor and QA capture runs: the choice is only recorded (the dialog can still be shown and tested)
            if (_applyToScreen)
            {
                Debug.Log("[Display] apply " + c);
                _backend.Apply(c);
                _centerInFrames = c.Mode == DisplayWindowMode.Windowed ? 3 : -1;
            }

            _appliedRefresh = -1; // re-apply the frame pacing once the monitor reports its new rate
        }

        // ------------------------------------------------------------------ per frame

        private void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            double dt = now - _lastTick;
            _lastTick = now;
            if (Confirmation.Tick(dt))
            {
                Debug.Log("[Display] not confirmed in " + DisplayRules.ConfirmSeconds + " s: rolling back to " + Confirmation.Previous);
                RestorePrevious();
            }

            if (_centerInFrames >= 0 && --_centerInFrames < 0)
            {
                var cur = _backend.ReadCurrent();
                if (cur.Mode == DisplayWindowMode.Windowed)
                {
                    _backend.CenterWindow(cur.Width, cur.Height);
                }
            }

            if (Time.unscaledTime >= _nextPoll)
            {
                _nextPoll = Time.unscaledTime + 1f;
                RefreshSystemInfo(force: false);
                ApplyFrameLimit(force: false);
            }
        }

        private void RefreshSystemInfo(bool force)
        {
            if (force || _modes.Length == 0)
            {
                _modes = _backend.ReadModes() ?? Array.Empty<DisplayModeInfo>();
            }

            if (_backend.TryReadDesktop(out int w, out int h, out uint num, out uint den, out string monitor))
            {
                bool monitorChanged = !string.IsNullOrEmpty(_monitor) && monitor != _monitor;
                _desktopW = w;
                _desktopH = h;
                _desktopNum = num;
                _desktopDen = den == 0 ? 1u : den;
                _monitor = monitor ?? string.Empty;
                if (monitorChanged)
                {
                    _modes = _backend.ReadModes() ?? Array.Empty<DisplayModeInfo>(); // the window moved to another monitor
                }
            }
            else if (_desktopW == 0)
            {
                // exclusive fullscreen at start: the largest reported size stands in for the desktop
                var sizes = DisplayRules.Sizes(_modes);
                if (sizes.Count > 0)
                {
                    _desktopW = sizes[0].Width;
                    _desktopH = sizes[0].Height;
                    if (DisplayRules.TryPickRefresh(_modes, _desktopW, _desktopH, 0, out var r))
                    {
                        _desktopNum = r.RefreshNumerator;
                        _desktopDen = r.RefreshDenominator;
                    }
                }
            }
        }

        private double CurrentHz()
        {
            double hz = _backend != null ? _backend.ReadCurrent().Hz : 0;
            return hz > 1 ? hz : DesktopHz;
        }

        private void ApplyFrameLimit(bool force)
        {
            double hz = CurrentHz();
            if (!force && Math.Abs(hz - _appliedRefresh) < 0.5)
            {
                return;
            }

            _appliedRefresh = hz;
            var limit = DisplayRules.Compute(VSync, FpsCap, hz);
            if (_applyFrameLimit)
            {
                _backend.SetFrameLimit(limit);
            }
        }

        // ------------------------------------------------------------------ command line

        private static string[] _args;

        private static bool HasArg(string name) => Array.IndexOf(_args ??= Environment.GetCommandLineArgs(), name) >= 0;

        private static string Arg(string name)
        {
            var args = _args ??= Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i < args.Length - 1 ? args[i + 1] : null;
        }
    }

    // ---------------------------------------------------------------------- the real engine

    /// <summary>Unity's Screen / QualitySettings / Application APIs.</summary>
    public sealed class UnityScreenBackend : IScreenBackend
    {
        public DisplayModeInfo[] ReadModes()
        {
            var res = Screen.resolutions;
            var list = new DisplayModeInfo[res.Length];
            for (int i = 0; i < res.Length; i++)
            {
                var r = res[i];
                list[i] = new DisplayModeInfo(r.width, r.height, r.refreshRateRatio.numerator, r.refreshRateRatio.denominator);
            }

            return list;
        }

        public bool TryReadDesktop(out int width, out int height, out uint refreshNum, out uint refreshDen, out string monitor)
        {
            width = height = 0;
            refreshNum = 0;
            refreshDen = 1;
            monitor = string.Empty;
            if (Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen)
            {
                return false; // the monitor runs the game's mode, not the desktop's
            }

            var info = Screen.mainWindowDisplayInfo;
            var cur = Screen.currentResolution;
            width = info.width > 0 ? info.width : cur.width;
            height = info.height > 0 ? info.height : cur.height;
            var rate = info.refreshRate.denominator != 0 && info.refreshRate.numerator != 0 ? info.refreshRate : cur.refreshRateRatio;
            refreshNum = rate.numerator;
            refreshDen = rate.denominator == 0 ? 1u : rate.denominator;
            monitor = info.name ?? string.Empty;
            return width > 0 && height > 0;
        }

        public DisplayChoice ReadCurrent()
        {
            DisplayWindowMode mode;
            switch (Screen.fullScreenMode)
            {
                case FullScreenMode.ExclusiveFullScreen:
                    mode = DisplayWindowMode.ExclusiveFullscreen;
                    break;
                case FullScreenMode.FullScreenWindow:
                    mode = DisplayWindowMode.Borderless;
                    break;
                default:
                    mode = DisplayWindowMode.Windowed;
                    break;
            }

            var rate = Screen.currentResolution.refreshRateRatio;
            return new DisplayChoice(Screen.width, Screen.height, mode, rate.numerator, rate.denominator == 0 ? 1u : rate.denominator);
        }

        public void Apply(DisplayChoice c)
        {
            if (Application.isEditor)
            {
                return; // the Game view decides its own size
            }

            FullScreenMode mode = c.Mode == DisplayWindowMode.ExclusiveFullscreen ? FullScreenMode.ExclusiveFullScreen
                : c.Mode == DisplayWindowMode.Borderless ? FullScreenMode.FullScreenWindow
                : FullScreenMode.Windowed;
            var rate = new RefreshRate { numerator = c.RefreshNumerator, denominator = c.RefreshDenominator == 0 ? 1u : c.RefreshDenominator };
            if (c.Mode == DisplayWindowMode.ExclusiveFullscreen && c.RefreshNumerator > 0)
            {
                Screen.SetResolution(c.Width, c.Height, mode, rate);
            }
            else
            {
                Screen.SetResolution(c.Width, c.Height, mode);
            }
        }

        public void SetFrameLimit(FrameLimit limit)
        {
            QualitySettings.vSyncCount = limit.VSyncCount;
            Application.targetFrameRate = limit.TargetFrameRate;
        }

        public void CenterWindow(int width, int height)
        {
            if (Application.isEditor || Screen.fullScreenMode != FullScreenMode.Windowed)
            {
                return;
            }

            var info = Screen.mainWindowDisplayInfo;
            var area = info.workArea;
            if (area.width <= 0 || area.height <= 0)
            {
                return;
            }

            // the window frame adds a few pixels; keep the title bar on screen
            int x = area.x + Mathf.Max(0, (area.width - width) / 2);
            int y = area.y + Mathf.Max(0, (area.height - height) / 2);
            Screen.MoveMainWindowTo(info, new Vector2Int(x, y));
        }
    }

    // ---------------------------------------------------------------------- storage

    /// <summary>PlayerPrefs (registry on Windows), next to the other player settings; the save file never holds them.</summary>
    public sealed class PlayerPrefsDisplayStore : IDisplayStore
    {
        public const string DefaultPrefix = "space_cleaner.display.";
        private readonly string _p;

        public PlayerPrefsDisplayStore(string prefix) => _p = prefix;

        public bool HasChoice => PlayerPrefs.HasKey(_p + "width") && PlayerPrefs.HasKey(_p + "height") && PlayerPrefs.HasKey(_p + "mode");

        public DisplayChoice LoadChoice()
        {
            int mode = PlayerPrefs.GetInt(_p + "mode", (int)DisplayRules.DefaultMode);
            uint num = (uint)Mathf.Max(0, PlayerPrefs.GetInt(_p + "refresh_num", 0));
            uint den = (uint)Mathf.Max(1, PlayerPrefs.GetInt(_p + "refresh_den", 1));
            return new DisplayChoice(PlayerPrefs.GetInt(_p + "width", 0), PlayerPrefs.GetInt(_p + "height", 0),
                Enum.IsDefined(typeof(DisplayWindowMode), mode) ? (DisplayWindowMode)mode : (DisplayWindowMode)(-1), num, den);
        }

        public void SaveChoice(DisplayChoice c)
        {
            PlayerPrefs.SetInt(_p + "width", c.Width);
            PlayerPrefs.SetInt(_p + "height", c.Height);
            PlayerPrefs.SetInt(_p + "mode", (int)c.Mode);
            PlayerPrefs.SetInt(_p + "refresh_num", (int)Math.Min(int.MaxValue, c.RefreshNumerator));
            PlayerPrefs.SetInt(_p + "refresh_den", (int)Math.Min(int.MaxValue, Math.Max(1u, c.RefreshDenominator)));
            PlayerPrefs.Save();
        }

        public int FpsCap
        {
            get => DisplayRules.SanitizeCap(PlayerPrefs.GetInt(_p + "fps_cap", DisplayRules.DefaultFpsCap));
            set
            {
                PlayerPrefs.SetInt(_p + "fps_cap", DisplayRules.SanitizeCap(value));
                PlayerPrefs.Save();
            }
        }

        public bool VSync
        {
            get => PlayerPrefs.GetInt(_p + "vsync", DisplayRules.DefaultVSync ? 1 : 0) != 0;
            set
            {
                PlayerPrefs.SetInt(_p + "vsync", value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public string Monitor
        {
            get => PlayerPrefs.GetString(_p + "monitor", string.Empty);
            set
            {
                PlayerPrefs.SetString(_p + "monitor", value ?? string.Empty);
                PlayerPrefs.Save();
            }
        }

        public void Clear()
        {
            foreach (string k in new[] { "width", "height", "mode", "refresh_num", "refresh_den", "fps_cap", "vsync", "monitor" })
            {
                PlayerPrefs.DeleteKey(_p + k);
            }

            PlayerPrefs.Save();
        }
    }

    /// <summary>Tests and QA capture runs: nothing reaches the player's settings.</summary>
    public sealed class MemoryDisplayStore : IDisplayStore
    {
        private DisplayChoice? _choice;

        public bool HasChoice => _choice.HasValue;
        public DisplayChoice LoadChoice() => _choice ?? default;
        public void SaveChoice(DisplayChoice choice) => _choice = choice;
        public int FpsCap { get; set; } = DisplayRules.DefaultFpsCap;
        public bool VSync { get; set; } = DisplayRules.DefaultVSync;
        public string Monitor { get; set; } = string.Empty;

        public void Clear()
        {
            _choice = null;
            FpsCap = DisplayRules.DefaultFpsCap;
            VSync = DisplayRules.DefaultVSync;
            Monitor = string.Empty;
        }
    }
}
