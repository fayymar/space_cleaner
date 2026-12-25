using System.Linq;
using SpaceCleaner.Gameplay;
using SpaceCleaner.Gameplay.V2;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpaceCleaner.EditorTools
{
    /// <summary>
    /// Writes the V2 scene (one V2Boot object with the shared config) and makes it the first scene of the build.
    /// Idempotent: the scene holds no generated geometry, so re-running it never loses anything. The legacy prototype
    /// scene stays in the build list after it (legacy tests load it by name).
    /// Batch: -executeMethod SpaceCleaner.EditorTools.V2SceneGenerator.GenerateFromCommandLine
    /// </summary>
    public static class V2SceneGenerator
    {
        public const string ScenePath = "Assets/SpaceCleaner/Generated/Scenes/V2_Game.unity";

        [MenuItem("Space Cleaner/V2/Generate V2 scene")]
        public static void Generate()
        {
            string root = PrototypeSceneGenerator.DefaultRootFolder;
            PrototypeSceneGenerator.EnsureFolder(root + "/Scenes");
            var config = AssetDatabase.LoadAssetAtPath<SpaceCleanerConfig>(PrototypeSceneGenerator.ConfigPathFor(root));
            if (config == null)
            {
                Debug.LogError("[V2] config asset missing: run 'Generate or Update Prototype' once first");
                return;
            }

            Art.V24InteriorMaterials.Build();
            Art.ArtLibraryBuilder.EnsureRoles(V2ViewModelHost.GravitonRole, V2ViewModelHost.PhaseRole);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("V2Boot");
            go.AddComponent<V2Boot>().SetConfig(config);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EnsureFirstInBuild();
            AssetDatabase.SaveAssets();
            Debug.Log("[V2] scene written: " + ScenePath);
        }

        public static void EnsureFirstInBuild()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        public static void GenerateFromCommandLine()
        {
            Generate();
            EditorApplication.Exit(System.IO.File.Exists(ScenePath) ? 0 : 1);
        }
    }
}
