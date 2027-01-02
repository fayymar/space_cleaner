using System;
using System.IO;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.2 audit fix (P1): the ONE gate of every QA feature (benchmark, autoplay, captures, smaller worlds, fixed seeds). A QA
    /// driver starts only with an explicit QA mode: <c>-sc-qa &lt;folder&gt;</c>. The folder must be outside the player's real profile
    /// (Application.persistentDataPath); a fresh, uniquely named profile folder is created inside it, so a QA run never reads or
    /// writes the owner's saves and nothing is ever deleted. Without the gate, a stray QA argument (e.g. only <c>-sc-v2-count</c>)
    /// is ignored and the normal game is unchanged.
    /// </summary>
    public static class V2QaMode
    {
        public const string Flag = "-sc-qa";

        private static bool _parsed;
        private static string _root;

        public static bool Enabled { get; private set; }

        /// <summary>The isolated V2 profile of this QA run (null outside QA).</summary>
        public static string Profile { get; private set; }

        /// <summary>The QA output folder given after the flag (null outside QA).</summary>
        public static string Folder => _root;

        /// <summary>Why QA was refused (logged once), or null.</summary>
        public static string Refusal { get; private set; }

        public static string[] Args => Environment.GetCommandLineArgs();

        public static bool Has(string arg)
        {
            foreach (var a in Args)
            {
                if (a == arg)
                {
                    return true;
                }
            }

            return false;
        }

        public static string Value(string arg)
        {
            var a = Args;
            for (int i = 0; i < a.Length - 1; i++)
            {
                if (a[i] == arg)
                {
                    return a[i + 1];
                }
            }

            return null;
        }

        /// <summary>
        /// Enters QA mode for <paramref name="driver"/> (idempotent). True only with <c>-sc-qa &lt;folder&gt;</c> pointing outside the real
        /// profile; then the V2 profile, the title skip and (optionally) the seed are redirected for this process only.
        /// </summary>
        public static bool TryEnter(string driver)
        {
            if (!_parsed)
            {
                _parsed = true;
                Parse();
            }

            if (!Enabled)
            {
                if (Refusal != null)
                {
                    Debug.LogWarning("[V2QA] " + driver + " not started: " + Refusal);
                }

                return false;
            }

            // V2.3: QA drivers change settings (language, FOV) for their frames; the player's settings live in PlayerPrefs,
            // which no QA folder isolates. Keep every setting in memory for the whole QA run: read defaults, write nothing.
            GameSettings.UseInMemoryDefaults(true);
            V2Root.HoldLetters = true; // letters come only when a driver asks for one
            return true;
        }

        /// <summary>True when the path is the player's real profile folder or inside it.</summary>
        public static bool IsInsideRealProfile(string fullPath)
        {
            string real, p;
            try
            {
                real = Path.GetFullPath(Application.persistentDataPath).TrimEnd('\\', '/');
                p = Path.GetFullPath(fullPath).TrimEnd('\\', '/');
            }
            catch (Exception)
            {
                return true; // cannot tell: refuse
            }

            return p.Equals(real, StringComparison.OrdinalIgnoreCase) || p.StartsWith(real + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                   || p.StartsWith(real + "/", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>V2.4: <c>-sc-v2-import &lt;folder&gt;</c> puts COPIES of saves into the fresh QA profile (never read from the real profile itself).</summary>
        private static void Import(string profile)
        {
            string from = Value("-sc-v2-import");
            if (from == null || IsInsideRealProfile(from) || !Directory.Exists(from))
            {
                return;
            }

            foreach (string file in Directory.GetFiles(from, "space_cleaner_v2_*.sav"))
            {
                File.WriteAllBytes(Path.Combine(profile, Path.GetFileName(file)), File.ReadAllBytes(file)); // drops a read-only flag
            }
        }

        private static void Parse()
        {
            string dir = Value(Flag);
            if (dir == null)
            {
                Refusal = Has(Flag) ? "the " + Flag + " flag needs a folder" : null;
                if (Refusal == null && (Has("-sc-v2-bench") || Has("-sc-v2-autoplay") || Has("-sc-v2-capture") || Has("-sc-v2-count") || Has("-sc-v2-seed")))
                {
                    Refusal = "QA arguments without " + Flag + " <folder> are ignored (normal game)";
                }

                return;
            }

            string full;
            try
            {
                full = Path.GetFullPath(dir);
            }
            catch (Exception e)
            {
                Refusal = "bad QA folder: " + e.Message;
                return;
            }

            if (IsInsideRealProfile(full))
            {
                Refusal = "the QA folder is inside the player's profile (" + Application.persistentDataPath + "): refused";
                return;
            }

            try
            {
                Directory.CreateDirectory(full);
                string profile = Path.Combine(full, "qa_profile_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + "_" + System.Diagnostics.Process.GetCurrentProcess().Id);
                Directory.CreateDirectory(profile); // always new: no old QA save is reused and nothing is deleted
                _root = full;
                Profile = profile;
                Import(profile);
                Enabled = true;
                V2Root.SaveDirectoryOverride = profile;
                V2Root.SkipTitle = true;

                // Unity stops the player while its window has no focus: an unattended benchmark then recorded the whole pause as one
                // frame. QA keeps running (this process only) and logs every focus change; the normal game still pauses.
                Application.runInBackground = true;
                Application.focusChanged += focus => Debug.Log("[V2QA] window focus=" + focus + " at " + Time.realtimeSinceStartup.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s");
                if (ulong.TryParse(Value("-sc-v2-seed"), out ulong seed))
                {
                    V2Root.SeedOverride = seed;
                }

                if (int.TryParse(Value("-sc-v2-count"), out int n) && n >= 1000 && n <= 100000)
                {
                    V2Root.QaTotalCount = n;
                }

                // V2.3 studies: -sc-v2-layers A|B|C (size-layer variant of a new run) or V2.2 (the old layout 1)
                string layers = Value("-sc-v2-layers");
                if (layers == "A" || layers == "B" || layers == "C" || layers == "V2.2")
                {
                    V2Root.QaLayerVariant = layers;
                }

                Debug.Log("[V2QA] QA mode: profile " + profile);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Refusal = "cannot create the QA profile: " + e.Message;
            }
        }
    }
}
