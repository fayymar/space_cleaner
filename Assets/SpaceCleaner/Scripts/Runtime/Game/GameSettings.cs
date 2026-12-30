using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    public enum GameLanguage
    {
        Russian = 0,
        English = 1,
    }

    public enum GraphicsQuality
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Ultra = 3,
    }

    /// <summary>
    /// M8: player settings (not part of the save: they belong to the computer, not to the run).
    /// Stored in PlayerPrefs. Values are clamped on read, so a hand-edited registry cannot break the game.
    /// </summary>
    public static class GameSettings
    {
        public const string Prefix = "space_cleaner.";

        public const float MinMouseScale = 0.25f;
        public const float MaxMouseScale = 3f;
        public const float MinFov = 55f;
        public const float MaxFov = 100f;
        public const float DefaultFov = 70f;

        /// <summary>Raised after any value changes (the game applies volume, FOV and language).</summary>
        public static event System.Action Changed;

        public static float MasterVolume
        {
            get => Clamp01(GetFloat("master_volume", 0.8f));
            set => SetFloat("master_volume", Clamp01(value));
        }

        public static float MusicVolume
        {
            get => Clamp01(GetFloat("music_volume", 0.45f));
            set => SetFloat("music_volume", Clamp01(value));
        }

        public static float EffectsVolume
        {
            get => Clamp01(GetFloat("sfx_volume", 1f));
            set => SetFloat("sfx_volume", Clamp01(value));
        }

        /// <summary>M17: space ambience, ship hum, ventilation.</summary>
        public static float AmbienceVolume
        {
            get => Clamp01(GetFloat("ambience_volume", 0.8f));
            set => SetFloat("ambience_volume", Clamp01(value));
        }

        /// <summary>M17: VEGA, radio and recorded voices.</summary>
        public static float VoiceVolume
        {
            get => Clamp01(GetFloat("voice_volume", 1f));
            set => SetFloat("voice_volume", Clamp01(value));
        }

        /// <summary>M17: interface clicks and the PDA.</summary>
        public static float UiVolume
        {
            get => Clamp01(GetFloat("ui_volume", 0.8f));
            set => SetFloat("ui_volume", Clamp01(value));
        }

        /// <summary>Multiplier on the config's mouse sensitivity.</summary>
        public static float MouseScale
        {
            get => ClampOr(GetFloat("mouse_scale", 1f), MinMouseScale, MaxMouseScale, 1f);
            set => SetFloat("mouse_scale", ClampOr(value, MinMouseScale, MaxMouseScale, 1f));
        }

        public static bool InvertY
        {
            get => GetInt("invert_y", 0) != 0;
            set => SetInt("invert_y", value ? 1 : 0);
        }

        public static float FieldOfView
        {
            get => ClampOr(GetFloat("fov", DefaultFov), MinFov, MaxFov, DefaultFov);
            set => SetFloat("fov", ClampOr(value, MinFov, MaxFov, DefaultFov));
        }

        /// <summary>A9: graphics preset (render scale, MSAA, shadows, LOD, far debris drawing, post effects).</summary>
        public static GraphicsQuality Graphics
        {
            get => (GraphicsQuality)Mathf.Clamp(GetInt("graphics_quality", (int)GraphicsQuality.High), 0, 3);
            set => SetInt("graphics_quality", Mathf.Clamp((int)value, 0, 3));
        }

        public static GameLanguage Language
        {
            get
            {
                int v = GetInt("language", (int)DefaultLanguage());
                return v == (int)GameLanguage.English ? GameLanguage.English : GameLanguage.Russian;
            }
            set => SetInt("language", (int)value);
        }

        /// <summary>Russian unless the system language is something else and not Russian-speaking.</summary>
        public static GameLanguage DefaultLanguage()
        {
            var system = Application.systemLanguage;
            return system == SystemLanguage.Russian || system == SystemLanguage.Ukrainian || system == SystemLanguage.Belarusian || system == SystemLanguage.Unknown
                ? GameLanguage.Russian
                : GameLanguage.English;
        }

        // ---------------------------------------------------------------- A12: helmet HUD and debris highlight

        public const float MinHudScale = 0.75f;
        public const float MaxHudScale = 1.3f;
        public const float MinHudOpacity = 0.35f;
        public const float MinHighlightRange = 30f;
        public const float MaxHighlightRange = 160f;
        public const float DefaultHighlightRange = 110f;
        public const float DefaultHighlightIntensity = 0.55f;

        /// <summary>Size multiplier of the helmet HUD (1 = authored size).</summary>
        public static float HudScale
        {
            get => ClampOr(GetFloat("hud_scale", 1f), MinHudScale, MaxHudScale, 1f);
            set => SetFloat("hud_scale", ClampOr(value, MinHudScale, MaxHudScale, 1f));
        }

        /// <summary>Opacity of the whole HUD (critical warnings stay readable: they are drawn at least at 0.85).</summary>
        public static float HudOpacity
        {
            get => ClampOr(GetFloat("hud_opacity", 1f), MinHudOpacity, 1f, 1f);
            set => SetFloat("hud_opacity", ClampOr(value, MinHudOpacity, 1f, 1f));
        }

        /// <summary>Strength of the HUD's local glow (0 = flat lines).</summary>
        public static float HudGlow
        {
            get => ClampOr(GetFloat("hud_glow", 0.6f), 0f, 1f, 0.6f);
            set => SetFloat("hud_glow", ClampOr(value, 0f, 1f, 0.6f));
        }

        public static bool HudAnimations
        {
            get => GetInt("hud_animations", 1) != 0;
            set => SetInt("hud_animations", value ? 1 : 0);
        }

        /// <summary>Context hints and the tutorial. Off: critical warnings (oxygen, full hold, hazards) still show.</summary>
        public static bool HudHints
        {
            get => GetInt("hud_hints", 1) != 0;
            set => SetInt("hud_hints", value ? 1 : 0);
        }

        /// <summary>Screenshot mode: the HUD is hidden (F2 toggles it).</summary>
        public static bool HudHidden
        {
            get => GetInt("hud_hidden", 0) != 0;
            set => SetInt("hud_hidden", value ? 1 : 0);
        }

        public static bool DebrisHighlight
        {
            get => GetInt("highlight_on", 1) != 0;
            set => SetInt("highlight_on", value ? 1 : 0);
        }

        public static float DebrisHighlightIntensity
        {
            get => ClampOr(GetFloat("highlight_intensity", DefaultHighlightIntensity), 0f, 1f, DefaultHighlightIntensity);
            set => SetFloat("highlight_intensity", ClampOr(value, 0f, 1f, DefaultHighlightIntensity));
        }

        /// <summary>Metres; the highlighter also clamps it to its configured detection range.</summary>
        public static float DebrisHighlightRange
        {
            get => ClampOr(GetFloat("highlight_range", DefaultHighlightRange), MinHighlightRange, MaxHighlightRange, DefaultHighlightRange);
            set => SetFloat("highlight_range", ClampOr(value, MinHighlightRange, MaxHighlightRange, DefaultHighlightRange));
        }

        // ---------------------------------------------------------------- M14.1: Orbital Compass

        public const float MinCompassRange = 100f;
        public const float MaxCompassRange = 2000f;
        public const float DefaultCompassRange = 600f;

        public static bool CompassEnabled
        {
            get => GetInt("compass_on", 1) != 0;
            set => SetInt("compass_on", value ? 1 : 0);
        }

        /// <summary>Size of the compass on top of the HUD scale (0.75–1.3).</summary>
        public static float CompassScale
        {
            get => ClampOr(GetFloat("compass_scale", 1f), MinHudScale, MaxHudScale, 1f);
            set => SetFloat("compass_scale", ClampOr(value, MinHudScale, MaxHudScale, 1f));
        }

        public static float CompassOpacity
        {
            get => ClampOr(GetFloat("compass_opacity", 1f), MinHudOpacity, 1f, 1f);
            set => SetFloat("compass_opacity", ClampOr(value, MinHudOpacity, 1f, 1f));
        }

        /// <summary>Metres within which ordinary markers are shown (the capsule, the ship and the selected target always are).</summary>
        public static float CompassRange
        {
            get => ClampOr(GetFloat("compass_range", DefaultCompassRange), MinCompassRange, MaxCompassRange, DefaultCompassRange);
            set => SetFloat("compass_range", ClampOr(value, MinCompassRange, MaxCompassRange, DefaultCompassRange));
        }

        public static bool CompassClusters
        {
            get => GetInt("compass_clusters", 1) != 0;
            set => SetInt("compass_clusters", value ? 1 : 0);
        }

        public static bool CompassEquipment
        {
            get => GetInt("compass_equipment", 1) != 0;
            set => SetInt("compass_equipment", value ? 1 : 0);
        }

        public static bool CompassDistances
        {
            get => GetInt("compass_distances", 1) != 0;
            set => SetInt("compass_distances", value ? 1 : 0);
        }

        // ---------------------------------------------------------------- M12: scanner and the F key

        public const float MinLongPress = 0.25f;
        public const float MaxLongPress = 1.2f;
        public const float DefaultLongPress = 0.45f;

        /// <summary>Holding F this long toggles the flashlight; a shorter press fires the scanner.</summary>
        public static float LongPressSeconds
        {
            get => ClampOr(GetFloat("long_press", DefaultLongPress), MinLongPress, MaxLongPress, DefaultLongPress);
            set => SetFloat("long_press", ClampOr(value, MinLongPress, MaxLongPress, DefaultLongPress));
        }

        /// <summary>Strength of the scanner pulse effect (0 = only the markers).</summary>
        public static float ScanEffectIntensity
        {
            get => ClampOr(GetFloat("scan_fx", 1f), 0f, 1f, 1f);
            set => SetFloat("scan_fx", ClampOr(value, 0f, 1f, 1f));
        }

        /// <summary>Scanner sounds, on top of the effects volume.</summary>
        public static float ScannerVolume
        {
            get => ClampOr(GetFloat("scan_volume", 0.8f), 0f, 1f, 0.8f);
            set => SetFloat("scan_volume", ClampOr(value, 0f, 1f, 0.8f));
        }

        /// <summary>The pulse also outlines ordinary debris (cyan) and large wrecks (orange), not only valuable finds.</summary>
        public static bool ScanDebrisMarkers
        {
            get => GetInt("scan_debris", 1) != 0;
            set => SetInt("scan_debris", value ? 1 : 0);
        }

        /// <summary>For players sensitive to flashes: a softer, slower pulse without the bright front.</summary>
        public static bool ReducedFlashes
        {
            get => GetInt("reduced_flashes", 0) != 0;
            set => SetInt("reduced_flashes", value ? 1 : 0);
        }

        // ---------------------------------------------------------------- dual hands

        /// <summary>The small "+1" beside the crosshair when objects are picked up.</summary>
        public static bool PickupNumbers
        {
            get => GetInt("pickup_numbers", 1) != 0;
            set => SetInt("pickup_numbers", value ? 1 : 0);
        }

        /// <summary>
        /// Decorative hand motion: 0 off, 1 low (default), 2 medium, 3 high. Affects idle sway, flight inertia and camera
        /// lag of the first-person hands and the recoil of the V2 tools only; grabbing, tools, the wrist scanner and buttons always animate.
        /// </summary>
        public static int HandMotion
        {
            get => Mathf.Clamp(GetInt("hand_motion", 1), 0, 3);
            set => SetInt("hand_motion", Mathf.Clamp(value, 0, 3));
        }

        /// <summary>Multiplier of the decorative hand motion for the current setting (0, 0.55, 1, 1.5).</summary>
        public static float HandMotionScale
        {
            get
            {
                switch (HandMotion)
                {
                    case 0: return 0f;
                    case 1: return 0.55f;
                    case 3: return 1.5f;
                    default: return 1f;
                }
            }
        }

        /// <summary>Which first-time tutorial steps were completed (bit mask; per computer, not in the save).</summary>
        public static int TutorialDone
        {
            get => Mathf.Max(0, GetInt("tutorial_done", 0));
            set => SetInt("tutorial_done", Mathf.Max(0, value));
        }

        private static readonly string[] AllKeys =
        {
            "master_volume", "music_volume", "sfx_volume", "ambience_volume", "voice_volume", "ui_volume", "mouse_scale", "invert_y", "fov", "language", "graphics_quality",
            "hud_scale", "hud_opacity", "hud_glow", "hud_animations", "hud_hints", "hud_hidden",
            "highlight_on", "highlight_intensity", "highlight_range",
            "long_press", "scan_fx", "scan_volume", "scan_debris", "reduced_flashes", "hand_motion", "pickup_numbers",
        };

        /// <summary>Every stored key (without <see cref="Prefix"/>); tests snapshot and restore them.</summary>
        public static System.Collections.Generic.IReadOnlyList<string> StoredKeys => AllKeys;

        /// <summary>Restores every value to its default (the tutorial progress is kept).</summary>
        public static void ResetAll()
        {
            if (!_inMemory)
            {
                foreach (string key in AllKeys)
                {
                    PlayerPrefs.DeleteKey(Prefix + key);
                }

                PlayerPrefs.Save();
            }

            int tutorial = TutorialDone;
            Floats.Clear();
            Ints.Clear();
            if (tutorial != 0)
            {
                Ints["tutorial_done"] = tutorial;
            }

            Changed?.Invoke();
        }

        public static void Save()
        {
            if (!_inMemory)
            {
                PlayerPrefs.Save();
            }
        }

        private static bool _inMemory;

        /// <summary>Tests and the stress/capture runs: nothing is read from or written to PlayerPrefs.</summary>
        public static bool InMemory => _inMemory;

        /// <summary>Tests: ignore the player's stored settings and never write them (defaults, kept in memory only).</summary>
        public static void UseInMemoryDefaults(bool on)
        {
            _inMemory = on;
            Floats.Clear();
            Ints.Clear();
        }

        private static float Clamp01(float v) => float.IsNaN(v) ? 1f : Mathf.Clamp01(v);

        /// <summary>M11: Mathf.Clamp(NaN) is NaN; a hand-edited NaN FOV or mouse scale must not break the camera.</summary>
        private static float ClampOr(float v, float min, float max, float fallback) => float.IsNaN(v) ? fallback : Mathf.Clamp(v, min, max);

        // PlayerPrefs is read once per key: the mouse scale is needed every frame.
        private static readonly System.Collections.Generic.Dictionary<string, float> Floats = new System.Collections.Generic.Dictionary<string, float>();
        private static readonly System.Collections.Generic.Dictionary<string, int> Ints = new System.Collections.Generic.Dictionary<string, int>();

        private static float GetFloat(string key, float fallback)
        {
            if (!Floats.TryGetValue(key, out float v))
            {
                v = !_inMemory && PlayerPrefs.HasKey(Prefix + key) ? PlayerPrefs.GetFloat(Prefix + key, fallback) : fallback;
                Floats[key] = v;
            }

            return v;
        }

        private static int GetInt(string key, int fallback)
        {
            if (!Ints.TryGetValue(key, out int v))
            {
                v = !_inMemory && PlayerPrefs.HasKey(Prefix + key) ? PlayerPrefs.GetInt(Prefix + key, fallback) : fallback;
                Ints[key] = v;
            }

            return v;
        }

        private static void SetFloat(string key, float value)
        {
            if (!Floats.TryGetValue(key, out float old) || !Mathf.Approximately(old, value))
            {
                Floats[key] = value;
                if (!_inMemory)
                {
                    PlayerPrefs.SetFloat(Prefix + key, value);
                }

                Changed?.Invoke();
            }
        }

        private static void SetInt(string key, int value)
        {
            if (!Ints.TryGetValue(key, out int old) || old != value)
            {
                Ints[key] = value;
                if (!_inMemory)
                {
                    PlayerPrefs.SetInt(Prefix + key, value);
                }

                Changed?.Invoke();
            }
        }
    }
}
