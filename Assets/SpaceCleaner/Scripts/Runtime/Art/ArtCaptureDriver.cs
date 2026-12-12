using System.Collections;
using System.IO;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// QA tool for the art pass (A8/A10): only active when the player is started with
    /// <c>-sc-capture &lt;folder&gt;</c>. It uses a throw-away save folder and in-memory settings (the real save
    /// and settings are never touched), opens every UI screen in turn, saves a real screenshot of each
    /// (ScreenCapture, i.e. the final frame with the HUD) and quits. Run it with different
    /// <c>-screen-width/-screen-height</c> to check UI scaling. Does nothing in normal play.
    /// </summary>
    public sealed class ArtCaptureDriver : MonoBehaviour
    {
        private string _dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            string dir = Arg("-sc-capture");
            if (string.IsNullOrEmpty(dir))
            {
                return;
            }

            Directory.CreateDirectory(dir);
            string save = Path.Combine(dir, "save_sandbox");
            Directory.CreateDirectory(save);
            GameRoot.SaveDirectoryOverride = save;
            GameSettings.UseInMemoryDefaults(true);
            GameRoot.ForceTitleScreen = true;
            GameSettings.Language = Arg("-sc-lang") == "en" ? GameLanguage.English : GameLanguage.Russian;

            var go = new GameObject("ArtCaptureDriver");
            DontDestroyOnLoad(go);
            go.AddComponent<ArtCaptureDriver>()._dir = dir;
        }

        private static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name)
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        private IEnumerator Start()
        {
            string tag = Screen.width + "x" + Screen.height + (GameSettings.Language == GameLanguage.English ? "_en" : "_ru");
            yield return Frames(90);
            var root = FindFirstObjectByType<GameRoot>();
            if (root == null)
            {
                Debug.LogError("[ArtCapture] no GameRoot");
                Application.Quit(2);
                yield break;
            }

            yield return Shot("ui_title_" + tag);
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            yield return Frames(60);
            yield return Shot("ui_hud_" + tag);
            root.SetInventoryOpen(true);
            yield return Shot("ui_inventory_" + tag);
            root.SetInventoryOpen(false);
            root.SetShopOpen(true);
            yield return Shot("ui_shop_" + tag);
            root.SetShopOpen(false);
            root.SetNavigationOpen(true);
            yield return Shot("ui_map_" + tag);
            root.SetNavigationOpen(false);
            root.SetJournalOpen(true);
            yield return Shot("ui_journal_" + tag);
            root.SetJournalOpen(false);
            root.SetPaused(true);
            yield return Shot("ui_pause_" + tag);
            root.SetSettingsOpen(true);
            yield return Shot("ui_settings_" + tag);
            root.SetSettingsOpen(false);
            root.SetPaused(false);
            yield return Frames(10);
            Debug.Log("[ArtCapture] done: " + _dir);
            Application.Quit(0);
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
            {
                yield return null;
            }
        }

        private IEnumerator Shot(string name)
        {
            yield return Frames(12);
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(_dir, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            yield return Frames(4);
            Debug.Log("[ArtCapture] " + path);
        }
    }
}
