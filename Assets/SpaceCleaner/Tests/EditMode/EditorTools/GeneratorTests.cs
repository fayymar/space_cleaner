using System.Linq;
using NUnit.Framework;
using SpaceCleaner.EditorTools;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// The scene generator must be idempotent and must not destroy user changes. Runs into a
    /// temporary folder and does not touch the real Generated folder or the build scene list.
    /// </summary>
    public class GeneratorTests
    {
        private const string TempRoot = "Assets/SpaceCleanerGeneratorTest_Temp";

        private static GeneratorOptions TempOptions(bool overwrite = false) => new GeneratorOptions
        {
            RootFolder = TempRoot,
            OverwriteScene = overwrite,
            UpdateBuildSettings = false,
            ConfigureProject = false,
        };

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(TempRoot);
        }

        [Test]
        public void Generate_CreatesSceneConfigMeshesAndMaterials()
        {
            var report = PrototypeSceneGenerator.Generate(TempOptions());
            Assert.That(report.SceneWritten, Is.True);
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(PrototypeSceneGenerator.ScenePathFor(TempRoot)), Is.Not.Null);
            Assert.That(AssetDatabase.LoadAssetAtPath<SpaceCleanerConfig>(PrototypeSceneGenerator.ConfigPathFor(TempRoot)), Is.Not.Null);
            Assert.That(AssetDatabase.FindAssets("t:Mesh", new[] { TempRoot + "/Meshes" }).Length, Is.EqualTo(7));
            Assert.That(AssetDatabase.FindAssets("t:Material", new[] { TempRoot + "/Materials" }).Length, Is.EqualTo(14));
        }

        [Test]
        public void GeneratedScene_ContainsTheWiredPrototype()
        {
            var report = PrototypeSceneGenerator.Generate(TempOptions());
            EditorSceneManager.OpenScene(report.ScenePath);

            var root = Object.FindAnyObjectByType<GameRoot>();
            Assert.That(root, Is.Not.Null, "GameRoot missing");
            Assert.That(root.Config, Is.Not.Null, "Config not assigned");
            Assert.That(AssetDatabase.GetAssetPath(root.Config), Is.EqualTo(PrototypeSceneGenerator.ConfigPathFor(TempRoot)));
            Assert.That(root.Player, Is.Not.Null);
            Assert.That(root.Field, Is.Not.Null);
            Assert.That(root.OxygenZone, Is.Not.Null);
            Assert.That(root.SpawnPoint, Is.Not.Null);
            Assert.That(root.Flashlight, Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<IncineratorStation>(), Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<UpgradeTerminal>(), Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<HudView>(), Is.Not.Null);
            Assert.That(root.Player.GetComponentInChildren<Camera>(), Is.Not.Null);
            Assert.That(root.Config.Balance.DebrisCount, Is.EqualTo(300));
            Assert.That(root.OxygenZone.Contains(root.SpawnPoint.position), Is.True, "Player must spawn with oxygen refill.");

            // No missing materials anywhere in the scene.
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                Assert.That(r.sharedMaterials.All(m => m != null), Is.True, r.name + " has a missing material");
            }
        }

        [Test]
        public void SecondRun_KeepsAssetsAndGuids_AndUserEdits()
        {
            PrototypeSceneGenerator.Generate(TempOptions());
            string configPath = PrototypeSceneGenerator.ConfigPathFor(TempRoot);
            string scenePath = PrototypeSceneGenerator.ScenePathFor(TempRoot);
            string configGuid = AssetDatabase.AssetPathToGUID(configPath);
            string sceneGuid = AssetDatabase.AssetPathToGUID(scenePath);
            string meshGuid = AssetDatabase.AssetPathToGUID(TempRoot + "/Meshes/Debris_Bolt.asset");

            // The designer tweaks the balance.
            var config = AssetDatabase.LoadAssetAtPath<SpaceCleanerConfig>(configPath);
            config.Balance.OxygenCapacitySeconds = 77;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();

            var second = PrototypeSceneGenerator.Generate(TempOptions());
            Assert.That(second.SceneWritten, Is.False, "Existing scene must not be overwritten by default.");
            Assert.That(second.Created, Is.Empty, "Nothing new should be created on a second run.");
            Assert.That(AssetDatabase.AssetPathToGUID(configPath), Is.EqualTo(configGuid));
            Assert.That(AssetDatabase.AssetPathToGUID(scenePath), Is.EqualTo(sceneGuid));
            Assert.That(AssetDatabase.AssetPathToGUID(TempRoot + "/Meshes/Debris_Bolt.asset"), Is.EqualTo(meshGuid));
            Assert.That(AssetDatabase.LoadAssetAtPath<SpaceCleanerConfig>(configPath).Balance.OxygenCapacitySeconds, Is.EqualTo(77));

            var regen = PrototypeSceneGenerator.Generate(new GeneratorOptions
            {
                RootFolder = TempRoot, OverwriteScene = true, RegenerateMeshes = true, UpdateBuildSettings = false, ConfigureProject = false,
            });
            Assert.That(regen.SceneWritten, Is.True);
            Assert.That(AssetDatabase.AssetPathToGUID(scenePath), Is.EqualTo(sceneGuid), "Overwriting keeps the scene GUID.");
            Assert.That(AssetDatabase.AssetPathToGUID(TempRoot + "/Meshes/Debris_Bolt.asset"), Is.EqualTo(meshGuid), "Regenerated meshes keep their GUID.");
            Assert.That(AssetDatabase.LoadAssetAtPath<SpaceCleanerConfig>(configPath).Balance.OxygenCapacitySeconds, Is.EqualTo(77), "Config is never overwritten.");
        }

        [Test]
        public void Generator_RefusesFoldersOutsideAssets()
        {
            Assert.Throws<System.ArgumentException>(() => PrototypeSceneGenerator.Generate(new GeneratorOptions { RootFolder = "Packages/foo" }));
        }
    }

    public class ProceduralMeshTests
    {
        [Test]
        public void DebrisMeshes_FaceOutward_AndAreSmall()
        {
            for (int i = 0; i < ProceduralMeshes.DebrisMeshNames.Length; i++)
            {
                var mesh = ProceduralMeshes.CreateDebris(i);
                Assert.That(mesh.vertexCount, Is.GreaterThan(0));
                Assert.That(mesh.bounds.size.magnitude, Is.InRange(0.3f, 3f), mesh.name);
                Assert.That(SignedVolume(mesh, 0), Is.GreaterThan(0f), mesh.name + " is inside-out (would be invisible from outside)");
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Earth_HasThreeSubmeshes_FacingOutward()
        {
            var mesh = ProceduralMeshes.CreateEarth();
            Assert.That(mesh.subMeshCount, Is.EqualTo(3));
            float volume = 0f;
            for (int s = 0; s < 3; s++)
            {
                Assert.That(mesh.GetTriangles(s).Length, Is.GreaterThan(0), "Submesh " + s + " is empty");
                volume += SignedVolume(mesh, s);
            }

            // A unit sphere has volume 4/3·π ≈ 4.19; the low-poly one is slightly smaller.
            Assert.That(volume, Is.InRange(3.5f, 4.3f));
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void StarField_FacesInward()
        {
            var mesh = ProceduralMeshes.CreateStarField(200);
            var v = mesh.vertices;
            var n = mesh.normals;
            for (int i = 0; i < v.Length; i++)
            {
                Assert.That(Vector3.Dot(n[i], v[i]), Is.LessThan(0f));
            }

            Object.DestroyImmediate(mesh);
        }

        /// <summary>
        /// Signed volume of a closed mesh. Positive when triangles are wound so that Unity's front
        /// faces point outward; negative for an inside-out mesh.
        /// </summary>
        private static float SignedVolume(Mesh mesh, int submesh)
        {
            var v = mesh.vertices;
            var t = mesh.GetTriangles(submesh);
            float volume = 0f;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                volume += Vector3.Dot(a, Vector3.Cross(b, c)) / 6f;
            }

            return volume;
        }
    }

    public class ProjectSetupTests
    {
        [Test]
        public void UrpIsTheActiveRenderPipeline()
        {
            Assert.That(UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline, Is.Not.Null, "Project Settings → Graphics has no render pipeline.");
            Assert.That(UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline.GetType().Name, Is.EqualTo("UniversalRenderPipelineAsset"));
        }

        [Test]
        public void InputSystemIsActive()
        {
            var ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            var prop = new SerializedObject(ps[0]).FindProperty("activeInputHandler");
            Assert.That(prop, Is.Not.Null);
            Assert.That(prop.intValue, Is.EqualTo(1), "Active Input Handling must be 'Input System Package (New)'.");
        }

        [Test]
        public void DefaultConfigAsset_IsValid_WhenGenerated()
        {
            var config = AssetDatabase.LoadAssetAtPath<SpaceCleanerConfig>(PrototypeSceneGenerator.ConfigPathFor(PrototypeSceneGenerator.DefaultRootFolder));
            if (config == null)
            {
                Assert.Ignore("Prototype not generated yet (run Space Cleaner → Generate Prototype).");
            }

            Assert.That(config.Balance.Validate(), Is.Empty);
        }
    }
}
