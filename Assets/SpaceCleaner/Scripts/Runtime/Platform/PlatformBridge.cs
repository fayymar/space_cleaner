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

        private GameRoot _root;
        private float _timer;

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

            _timer = 0f;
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

            int added = 0;
            foreach (string id in AchievementCatalog.Evaluate(_root.Session))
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
