using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// Art pass A10: the real build scene with the art library must render without pink (error / unsupported)
    /// shaders, empty material slots, missing scripts or missing atlas textures, and the vessels must be dressed
    /// (prototype boxes hidden, colliders kept).
    /// </summary>
    public class ArtIntegrityTests
    {
        private string _saveDir;
        private Scene _loaded;

        [SetUp]
        public void SetUp()
        {
            _saveDir = Path.Combine(Path.GetTempPath(), "space_cleaner_art_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_saveDir);
            GameRoot.SaveDirectoryOverride = _saveDir;
            GameSettings.UseInMemoryDefaults(true);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_loaded.IsValid() && _loaded.isLoaded)
            {
                var empty = SceneManager.CreateScene("after_art_" + Guid.NewGuid().ToString("N"));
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
        public IEnumerator BuildScene_WithArt_HasNoBrokenMaterialsOrScripts()
        {
            var art = ArtLibrary.Active;
            Assert.That(art, Is.Not.Null, "Resources/SpaceCleanerArt.asset exists (Space Cleaner в†’ Art в†’ Rebuild Art Library).");
            Assert.That(art.Atlas, Is.Not.Null);
            foreach (string prop in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_EmissionMap" })
            {
                Assert.That(art.Atlas.GetTexture(prop), Is.Not.Null, "atlas texture " + prop);
            }

            SceneManager.LoadScene("M4_Prototype", LoadSceneMode.Single); // V2: the V2 scene is first in the build, the legacy prototype follows
            yield return null;
            yield return null;
            _loaded = SceneManager.GetActiveScene();
            for (int i = 0; i < 20; i++)
            {
                yield return null;
            }

            var problems = new List<string>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy)
                {
                    continue;
                }

                var mats = r.sharedMaterials;
                if (mats.Length == 0)
                {
                    problems.Add(HierarchyPath(r.transform) + ": no material");
                }

                foreach (var m in mats)
                {
                    if (m == null)
                    {
                        problems.Add(HierarchyPath(r.transform) + ": empty material slot");
                    }
                    else if (m.shader == null || !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader")
                    {
                        problems.Add(HierarchyPath(r.transform) + ": pink material " + m.name + " (" + (m.shader != null ? m.shader.name : "no shader") + ")");
                    }
                }
            }

            foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
            {
                foreach (var c in go.GetComponents<Component>())
                {
                    if (c == null)
                    {
                        problems.Add(HierarchyPath(go.transform) + ": missing script");
                    }
                }
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));

            var root = Object.FindFirstObjectByType<GameRoot>();
            Assert.That(ArtDressing.IsDressed(root.Capsule.transform), Is.True, "capsule dressed with art");
            Assert.That(ArtDressing.IsDressed(root.Ship.transform), Is.True, "ship dressed with art");
            var wall = root.Capsule.transform.Find("Shell/WallLeft");
            Assert.That(wall, Is.Not.Null);
            Assert.That(wall.GetComponent<Collider>(), Is.Not.Null, "gameplay collider kept");
            Assert.That(wall.GetComponent<MeshRenderer>().enabled, Is.False, "prototype box hidden under the art");
        }

        private static string HierarchyPath(Transform t) => t.parent == null ? t.name : HierarchyPath(t.parent) + "/" + t.name;
    }
}
