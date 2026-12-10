using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M10: the platform used when no store SDK is present (now always). Achievements are only remembered
    /// on this computer (PlayerPrefs) and written to the log, so they can be tested without Steam.
    /// </summary>
    public sealed class OfflinePlatformServices : IPlatformServices
    {
        private const string Key = "space_cleaner.achievements";

        private readonly HashSet<string> _unlocked = new HashSet<string>();
        private readonly bool _persist;

        /// <param name="persist">False in tests: nothing is read from or written to PlayerPrefs.</param>
        public OfflinePlatformServices(bool persist = true)
        {
            _persist = persist;
            if (_persist)
            {
                foreach (string id in PlayerPrefs.GetString(Key, string.Empty).Split(','))
                {
                    if (id.Length > 0)
                    {
                        _unlocked.Add(id);
                    }
                }
            }
        }

        public string Name => "Offline";

        public bool IsAvailable => true;

        public bool SyncsSaveFolder => false;

        public IReadOnlyCollection<string> UnlockedAchievements => _unlocked;

        public void UnlockAchievement(string id)
        {
            if (string.IsNullOrEmpty(id) || !_unlocked.Add(id))
            {
                return;
            }

            Debug.Log("[SpaceCleaner] Achievement unlocked: " + id);
            if (_persist)
            {
                PlayerPrefs.SetString(Key, string.Join(",", _unlocked));
                PlayerPrefs.Save();
            }
        }

        public bool IsAchievementUnlocked(string id) => _unlocked.Contains(id);

        public void Tick()
        {
        }

        public void Shutdown()
        {
        }
    }
}
