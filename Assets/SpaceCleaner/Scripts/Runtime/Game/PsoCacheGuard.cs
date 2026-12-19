using System;
using System.IO;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass B fix: Unity's Direct3D 12 player keeps compiled pipeline states in
    /// %TEMP%\&lt;company&gt;\&lt;product&gt;\dx12_pso_cache_lib.bin. A cache left by an OLDER build (different shaders) made this
    /// build crash on exit (0xC0000005 after the Input System shutdown) as soon as a new pipeline state was created; a
    /// fresh cache never did (reproduced 2026-12-19 with the itch build and this branch). So when the build changes, the
    /// old cache is removed before anything is drawn; Unity rebuilds it on its own. Never touches saves or settings.
    /// </summary>
    public static class PsoCacheGuard
    {
        public const string PrefKey = "sc_pso_build";
        public const string CacheFileName = "dx12_pso_cache_lib.bin";

        public static string CachePath =>
            Path.Combine(Path.GetTempPath(), Application.companyName, Application.productName, CacheFileName);

        /// <summary>The identity of this player build (a new build = a new id).</summary>
        public static string BuildId => Application.version + "|" + Application.buildGUID;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OnBoot()
        {
            if (Application.isEditor)
            {
                return;
            }

            try
            {
                Check(CachePath, BuildId, PlayerPrefs.GetString(PrefKey, string.Empty), id =>
                {
                    PlayerPrefs.SetString(PrefKey, id);
                    PlayerPrefs.Save();
                });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PsoCacheGuard] " + e.Message);
            }
        }

        /// <summary>Testable core: deletes <paramref name="cachePath"/> when <paramref name="lastId"/> differs from
        /// <paramref name="currentId"/>; returns true when it removed a file.</summary>
        public static bool Check(string cachePath, string currentId, string lastId, Action<string> remember)
        {
            if (lastId == currentId)
            {
                return false;
            }

            bool removed = false;
            if (File.Exists(cachePath))
            {
                File.Delete(cachePath);
                removed = true;
                Debug.Log("[PsoCacheGuard] new build: removed the old D3D12 pipeline cache " + cachePath);
            }

            remember?.Invoke(currentId);
            return removed;
        }
    }
}
