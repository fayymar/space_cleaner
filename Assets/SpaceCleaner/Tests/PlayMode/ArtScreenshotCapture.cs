using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// Art pass tool, not a regular test: opens the real build scene, plays a few frames and renders the
    /// same fixed camera poses to PNG files, so "before" and "after" screenshots of the art pass are
    /// comparable. Real in-game frames (the game's own scene, lighting and post-processing), not renders
    /// from Blender. Explicit: runs only when asked for, e.g.
    /// <c>Unity -batchmode -projectPath . -runTests -testPlatform PlayMode -testFilter ArtScreenshotCapture</c>
    /// with the environment variables SC_CAPTURE_DIR (output folder) and SC_CAPTURE_TAG (file prefix).
    /// </summary>
    [Explicit("Art screenshots; run on demand")]
    [Category("ArtCapture")]
    public class ArtScreenshotCapture
    {
        private string _saveDir;
        private Scene _loaded;

        [SetUp]
        public void SetUp()
        {
            _saveDir = Path.Combine(Path.GetTempPath(), "space_cleaner_capture_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_saveDir);
            GameRoot.SaveDirectoryOverride = _saveDir;
            GameSettings.UseInMemoryDefaults(true);
            GameSettings.Language = GameLanguage.Russian;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_loaded.IsValid() && _loaded.isLoaded)
            {
                var empty = SceneManager.CreateScene("after_capture_" + Guid.NewGuid().ToString("N"));
                SceneManager.SetActiveScene(empty);
                yield return SceneManager.UnloadSceneAsync(_loaded);
            }

            GameRoot.SaveDirectoryOverride = null;
            GameSettings.UseInMemoryDefaults(false);
            if (Directory.Exists(_saveDir))
            {
                Directory.Delete(_saveDir, true);
            }
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator CaptureFixedViews()
        {
            string dir = Environment.GetEnvironmentVariable("SC_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir))
            {
                dir = Path.Combine(Application.dataPath, "..", "Temp", "ArtCapture");
            }

            string tag = Environment.GetEnvironmentVariable("SC_CAPTURE_TAG") ?? "shot";
            Directory.CreateDirectory(dir);

            SceneManager.LoadScene("M4_Prototype", LoadSceneMode.Single); // V2: the V2 scene is first in the build, the legacy prototype follows
            yield return null;
            yield return null;
            _loaded = SceneManager.GetActiveScene();
            var root = Object.FindFirstObjectByType<GameRoot>();
            Assert.That(root, Is.Not.Null);
            for (int i = 0; i < 30; i++)
            {
                yield return null; // streaming, spin, effects settle
            }

            var main = root.Player.GetComponentInChildren<Camera>();
            var camGo = new GameObject("CaptureCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.CopyFrom(main);
            var srcData = main.GetComponent<UniversalAdditionalCameraData>();
            var dstData = cam.GetUniversalAdditionalCameraData();
            if (srcData != null)
            {
                dstData.renderPostProcessing = srcData.renderPostProcessing;
                dstData.antialiasing = srcData.antialiasing;
            }

            cam.enabled = false;
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;

            Vector3 capsule = root.Capsule.transform.position;
            var wreck = root.Wrecks != null && root.Wrecks.Count > 0 ? root.Wrecks.GetWreck(0) : null;
            Vector3 wreckPos = wreck != null ? wreck.position : capsule + new Vector3(15f, 0f, 15f);
            Vector3 ship = root.Ship != null ? root.Ship.transform.position : new Vector3(0f, 20f, 400f);

            yield return Shot(cam, rt, dir, tag + "_1_debris_field", capsule + new Vector3(-2f, 1.2f, 6f), capsule + new Vector3(4f, -1f, 30f));
            yield return Shot(cam, rt, dir, tag + "_2_capsule", capsule + new Vector3(7f, 2.5f, 9f), capsule);
            yield return Shot(cam, rt, dir, tag + "_3_wreck", wreckPos + new Vector3(4.5f, 1.8f, -4.5f), wreckPos);
            yield return Shot(cam, rt, dir, tag + "_4_ship", ship + new Vector3(-28f, 10f, -45f), ship + new Vector3(0f, 2f, 6f));
            yield return Shot(cam, rt, dir, tag + "_5_cabin", root.Capsule.SpawnPoint.position + Vector3.up * 0.1f,
                root.Capsule.SpawnPoint.position + root.Capsule.transform.forward * 5f);

            // First-person view with the magnet in hand (outside the capsule, looking at the field).
            var s = root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 10_000_000);
            root.TryBuyBranch(UpgradeEffectKind.MagnetTier);
            root.SelectToolSlot(2);
            root.Player.transform.position = capsule + new Vector3(0f, 0.5f, 6.5f);
            for (int i = 0; i < 60; i++)
            {
                yield return null; // tool raise animation
            }

            yield return MainShot(main, rt, dir, tag + "_6_first_person");
            Object.Destroy(camGo);
            rt.Release();
        }

        private static IEnumerator Shot(Camera cam, RenderTexture rt, string dir, string name, Vector3 pos, Vector3 lookAt)
        {
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(lookAt - pos, Vector3.up);
            yield return null;
            cam.Render();
            Save(rt, Path.Combine(dir, name + ".png"));
        }

        private static IEnumerator MainShot(Camera main, RenderTexture rt, string dir, string name)
        {
            var old = main.targetTexture;
            main.targetTexture = rt;
            yield return null;
            main.Render();
            main.targetTexture = old;
            Save(rt, Path.Combine(dir, name + ".png"));
        }

        private static void Save(RenderTexture rt, string path)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            Debug.Log("[ArtCapture] " + path);
        }
    }
}
