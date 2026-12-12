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
        private const string Prefix = "space_cleaner.";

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

        /// <summary>Restores every value to its default.</summary>
        public static void ResetAll()
        {
            if (!_inMemory)
            {
                foreach (string key in new[] { "master_volume", "music_volume", "sfx_volume", "mouse_scale", "invert_y", "fov", "language", "graphics_quality" })
                {
                    PlayerPrefs.DeleteKey(Prefix + key);
                }

                PlayerPrefs.Save();
            }

            Floats.Clear();
            Ints.Clear();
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
