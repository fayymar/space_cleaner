using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M10: checks the achievements of the running session every two seconds and reports new ones to the
    /// platform, with a short message on screen. Created at runtime by <see cref="GameRoot"/>.
    /// </summary>
    public sealed class PlatformBridge : MonoBehaviour
    {
        private const float CheckSeconds = 2f;

        private const string EndingHistoryKey = "space_cleaner.endings_seen";

        private readonly System.Collections.Generic.HashSet<string> _endingHistory = new System.Collections.Generic.HashSet<string>();
        private GameRoot _root;
        private float _timer;
        private bool _persistHistory;
        private bool _historyLoaded;

        /// <summary>The platform in use. Replace it before the first frame to plug in another implementation.</summary>
        public IPlatformServices Services { get; set; }

        /// <summary>
        /// Checks on a timer. Off in automated tests (their messages would push the ones a test looks for off the
        /// screen); tests call <see cref="CheckNow"/> themselves.
        /// </summary>
        public bool AutoCheck { get; set; } = true;

        public void Bind(GameRoot root)
        {
            _root = root;
            if (Services == null)
            {
                Services = new OfflinePlatformServices(persist: GameRoot.ShowTitleScreen);
                AutoCheck = GameRoot.ShowTitleScreen;
            }

            if (!_historyLoaded)
            {
                // M11: endings seen in earlier games on this computer (a new game clears the save's own list).
                _historyLoaded = true;
                _persistHistory = GameRoot.ShowTitleScreen; // off in tests, like the offline achievements
                if (_persistHistory)
                {
                    foreach (string id in PlayerPrefs.GetString(EndingHistoryKey, string.Empty).Split(','))
                    {
                        if (id.Length > 0)
                        {
                            _endingHistory.Add(id);
                        }
                    }
                }
            }

            _timer = 0f;
        }

        /// <summary>Endings seen in any game on this computer so far (this run included, after a check).</summary>
        public System.Collections.Generic.IReadOnlyCollection<string> EndingHistory => _endingHistory;

        private void RememberEndings()
        {
            bool changed = false;
            var database = _root.Story?.Database;
            foreach (string id in _root.Session.Story.EndingsSeen)
            {
                if (database != null && database.FindEnding(id) != null) // only real endings count towards "every ending"
                {
                    changed |= _endingHistory.Add(id);
                }
            }

            if (changed && _persistHistory)
            {
                PlayerPrefs.SetString(EndingHistoryKey, string.Join(",", _endingHistory));
                PlayerPrefs.Save();
            }
        }

        private void Update()
        {
            Services?.Tick();
            _timer -= Time.unscaledDeltaTime;
            if (!AutoCheck || _timer > 0f)
            {
                return;
            }

            _timer = CheckSeconds;
            CheckNow();
        }

        /// <summary>Unlocks everything the session has earned and not reported yet. Returns how many were new.</summary>
        public int CheckNow()
        {
            if (_root == null || _root.Session == null || Services == null || !Services.IsAvailable)
            {
                return 0;
            }

            RememberEndings();
            int added = 0;
            foreach (string id in AchievementCatalog.Evaluate(_root.Session, _endingHistory))
            {
                if (Services.IsAchievementUnlocked(id))
                {
                    continue;
                }

                Services.UnlockAchievement(id);
                var def = AchievementCatalog.Find(id);
                _root.PostMessage(UiText.AchievementUnlocked(UiText.En ? def.NameEn : def.NameRu), false, 5f);
                added++;
            }

            return added;
        }

        private void OnDestroy()
        {
            Services?.Shutdown();
        }
    }
}
