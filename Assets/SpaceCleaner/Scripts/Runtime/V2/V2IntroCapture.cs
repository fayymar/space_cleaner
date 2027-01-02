using System.Collections;
using System.IO;
using System.Text;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// QA pictures of the opening cutscene (QA mode only, isolated profile): <c>-sc-qa &lt;dir&gt; -sc-intro-capture &lt;dir&gt;</c>.
    /// The scene runs at its real speed from the title; two pictures of every shot, the opening eyes and the hall after it.
    /// </summary>
    public sealed class V2IntroCapture : MonoBehaviour
    {
        private static string _dir;
        private readonly StringBuilder _log = new StringBuilder();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            _dir = V2QaMode.Value("-sc-intro-capture");
            if (_dir == null || !V2QaMode.TryEnter("V2IntroCapture"))
            {
                _dir = null;
                return;
            }

            Directory.CreateDirectory(_dir);
            V2Root.SeedOverride ??= 1UL;
            V2Root.SkipTitle = false; // the scene starts from the title only
            var go = new GameObject("V2IntroCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<V2IntroCapture>();
        }

        private IEnumerator Start()
        {
            V2Root root = null;
            for (int i = 0; i < 1200 && root == null; i++)
            {
                root = V2Root.Active;
                yield return null;
            }

            var intro = root != null ? root.GetComponent<V2IntroCutscene>() : null;
            if (intro == null)
            {
                File.WriteAllText(Path.Combine(_dir, "error.txt"), "V2Root or the opening cutscene not found");
                Application.Quit(2);
                yield break;
            }

            GameSettings.Language = V2QaMode.Has("-sc-en") ? GameLanguage.English : GameLanguage.Russian; // in memory only
            root.Input.SetSource(new ScriptedInputSource());
            yield return new WaitForSecondsRealtime(3f);
            yield return Shot("00_title");
            root.CloseTitle();
            float worst = 0f, worstAt = 0f;
            for (int shot = 0; shot < V2IntroScript.ShotCount - 1; shot++)
            {
                float start = V2IntroScript.ShotStarts[shot], length = V2IntroScript.ShotEnd(shot) - start;
                for (int part = 0; part < 2; part++)
                {
                    float at = start + length * (part == 0 ? 0.35f : 0.8f);
                    while (intro.Running && !intro.Waking && intro.SceneTime < at)
                    {
                        yield return null;
                        if (Time.unscaledDeltaTime > worst)
                        {
                            worst = Time.unscaledDeltaTime;
                            worstAt = intro.SceneTime;
                        }
                    }

                    yield return Shot((shot + 1).ToString("00") + (part == 0 ? "a" : "b"));
                    yield return null; // the time of saving the picture is not in the worst frame
                }
            }

            while (intro.Running && !intro.Waking)
            {
                yield return null;
            }

            yield return new WaitForSecondsRealtime(1.9f);
            yield return Shot("07_eyes");
            while (intro.Running)
            {
                yield return null;
            }

            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("08_hall");
            _log.AppendLine("longest frame " + (worst * 1000f).ToString("0") + " ms at " + worstAt.ToString("0.0") + " s of the scene, player in the ship: " + root.PlayerInAir);
            File.WriteAllText(Path.Combine(_dir, "log.txt"), _log.ToString());
            Application.Quit(0);
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }
    }
}
