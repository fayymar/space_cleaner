using System;
using System.Globalization;

namespace SpaceCleaner.Gameplay
{
    /// <summary>The eight switchable changes of the graphics pass (owner's prompts of 27.12.2026), numbered as in the prompts.</summary>
    [Flags]
    public enum LookEffects
    {
        None = 0,
        Bloom = 1 << 0,    // 1: only real emitters glow
        Depth = 1 << 1,    // 2: near, middle and far planes of the junk field
        Hall = 1 << 2,     // 3: brighter hall, lamp cones, stronger corners
        Vacuum = 1 << 3,   // 4: hard sunlight, nearly black shadow side, shadows of large debris
        Wear = 1 << 4,     // 5: faded paint, scratches, bare metal, soot
        Earth = 1 << 5,    // 6: thin air line, narrow terminator, aurora
        Lacquer = 1 << 6,  // 7: clear coat on the hull and the container, frost on pipes and O2 bottles
        Recycler = 1 << 7, // 8: one lighting flash per delivery, sparks and dust without air
        All = (1 << 8) - 1,
    }

    /// <summary>
    /// Switches of the graphics pass. Presentation only: no rule, number or save depends on them. With an effect off the game
    /// draws exactly what it drew before (original materials, lights and volumes). They act only while a <see cref="LookController"/>
    /// lives (the V2 world); the V1 scenes never change.
    /// Command line: <c>-sc-look off|all|1,4,6</c> and <c>-sc-look-hall 0|25|50</c>, <c>-sc-look-earth day|night</c>, <c>-sc-look-sky 0|1</c>. Keys: see <see cref="LookController"/>.
    /// </summary>
    public static class LookSettings
    {
        public const string Flag = "-sc-look", HallFlag = "-sc-look-hall", EarthFlag = "-sc-look-earth", SkyFlag = "-sc-look-sky";

        /// <summary>The three hall levels shown to the owner: as before, +25 % and +50 %.</summary>
        public static readonly float[] HallLevels = { 0f, 0.25f, 0.5f };

        private static LookEffects _effects = LookEffects.All;
        private static float _hallBoost = 0.25f;
        private static bool _live, _atlasGlow, _nightEarth;
        private static int _skyMode = 1;

        /// <summary>Raised after any change; the controller, the field and the registered materials follow it.</summary>
        public static event Action Changed;

        public static LookEffects Effects
        {
            get => _effects;
            set => Set(ref _effects, value & LookEffects.All);
        }

        /// <summary>Extra brightness of the hall lamps (0 = as before).</summary>
        public static float HallBoost
        {
            get => _hallBoost;
            set => Set(ref _hallBoost, Math.Max(0f, Math.Min(1f, value)));
        }

        /// <summary>
        /// Effect 6 only. False: the planet is mostly sunlit, as approved. True: it is lit by the real sun of the scene, which stands
        /// behind it, so most of the disc is night with city lights and the aurora. The owner chooses.
        /// </summary>
        public static bool NightEarth
        {
            get => _nightEarth;
            set => Set(ref _nightEarth, value);
        }

        /// <summary>The sky: 1 black without stars, the owner's choice of 28.12.2026; 0 the star map with the Milky Way, for comparison. Never saved.</summary>
        public static int SkyMode
        {
            get => _skyMode;
            set => Set(ref _skyMode, Math.Max(0, Math.Min(1, value)));
        }

        /// <summary>QA frames only: shows the glow map of the shared atlas, which the game has never drawn. Off unless a QA driver sets it.</summary>
        public static bool AtlasGlow
        {
            get => _atlasGlow;
            set => Set(ref _atlasGlow, value);
        }

        /// <summary>True while a world with a <see cref="LookController"/> is running.</summary>
        public static bool Live
        {
            get => _live;
            internal set => Set(ref _live, value);
        }

        public static bool IsOn(LookEffects effect) => _live && (_effects & effect) != 0;

        private static void Set<T>(ref T field, T value) where T : IEquatable<T>
        {
            if (!field.Equals(value))
            {
                field = value;
                Changed?.Invoke();
            }
        }

        private static void Set(ref LookEffects field, LookEffects value)
        {
            if (field != value)
            {
                field = value;
                Changed?.Invoke();
            }
        }

        /// <summary>"off", "all" or a list of effect numbers such as "1,4,6". False (and no effect) when the text is anything else.</summary>
        public static bool TryParse(string text, out LookEffects effects)
        {
            effects = LookEffects.None;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            string t = text.Trim().ToLowerInvariant();
            if (t == "off" || t == "0")
            {
                return true;
            }

            if (t == "all")
            {
                effects = LookEffects.All;
                return true;
            }

            foreach (string part in t.Split(','))
            {
                if (!int.TryParse(part.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < 1 || n > 8)
                {
                    effects = LookEffects.None;
                    return false;
                }

                effects |= (LookEffects)(1 << (n - 1));
            }

            return true;
        }

        public static bool TryParseHall(string text, out float boost)
        {
            boost = 0f;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int percent) || percent > 100)
            {
                return false;
            }

            boost = percent / 100f;
            return true;
        }

        /// <summary>The next of the three hall levels.</summary>
        public static float NextHallLevel(float current)
        {
            foreach (float level in HallLevels)
            {
                if (level > current + 0.01f)
                {
                    return level;
                }
            }

            return HallLevels[0];
        }

        internal static void ReadCommandLine(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == Flag && TryParse(args[i + 1], out var e))
                {
                    Effects = e;
                }
                else if (args[i] == HallFlag && TryParseHall(args[i + 1], out float b))
                {
                    HallBoost = b;
                }
                else if (args[i] == SkyFlag && int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int sky))
                {
                    SkyMode = sky;
                }
                else if (args[i] == EarthFlag)
                {
                    NightEarth = args[i + 1] == "night";
                }
            }
        }
    }
}
