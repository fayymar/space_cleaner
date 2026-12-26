using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.EditorTools
{
    public sealed class GeneratorOptions
    {
        /// <summary>Folder owned by the generator. Nothing outside it is created or changed (except project settings below).</summary>
        public string RootFolder = PrototypeSceneGenerator.DefaultRootFolder;

        /// <summary>Recreate the scene even if it exists (loses manual edits made in that scene).</summary>
        public bool OverwriteScene;

        /// <summary>Rebuild mesh assets in place (GUIDs are kept, so references stay valid).</summary>
        public bool RegenerateMeshes;

        /// <summary>Put the scene first in File → Build Profiles scene list.</summary>
        public bool UpdateBuildSettings = true;

        /// <summary>Assign the URP asset if none is set and make sure the Input System is the active input handler.</summary>
        public bool ConfigureProject = true;
    }

    public sealed class GeneratorReport
    {
        public readonly List<string> Created = new List<string>();
        public readonly List<string> Kept = new List<string>();
        public readonly List<string> Updated = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public string ScenePath;
        public bool SceneWritten;

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.AppendLine("[SpaceCleaner] Prototype generator report");
            sb.AppendLine("  Scene: " + ScenePath + (SceneWritten ? " (written)" : " (kept existing)"));
            sb.AppendLine("  Created: " + Created.Count + "  Updated: " + Updated.Count + "  Kept: " + Kept.Count);
            foreach (string c in Created)
            {
                sb.AppendLine("    + " + c);
            }

            foreach (string u in Updated)
            {
                sb.AppendLine("    ~ " + u);
            }

            foreach (string w in Warnings)
            {
                sb.AppendLine("  WARNING: " + w);
            }

            return sb.ToString();
        }
    }

    /// <summary>
    /// Idempotent generator for the prototype (M4): config, meshes, materials and the scene, all inside
    /// <see cref="GeneratorOptions.RootFolder"/>. Running it again never overwrites assets you edited:
    /// existing assets are kept; the scene is only rewritten when explicitly requested. A config
    /// saved by an older version is migrated in place: values you changed are kept, new upgrades
    /// and new default values are added (see <see cref="SpaceCleaner.Core.BalanceMigration"/>).
    ///
    /// Menu: Space Cleaner → ... . Command line:
    /// <c>Unity -batchmode -nographics -projectPath . -executeMethod SpaceCleaner.EditorTools.PrototypeSceneGenerator.GenerateFromCommandLine -logFile -</c>
    /// (add <c>-overwriteScene</c> or <c>-regenerateMeshes</c> when needed).
    /// </summary>
    public static class PrototypeSceneGenerator
    {
        public const string DefaultRootFolder = "Assets/SpaceCleaner/Generated";
        public const string SceneName = "M4_Prototype";

        /// <summary>
        /// Scenes of earlier milestones; removed from the build list when the current scene is added.
        /// Their files are not deleted (you may have edited them); delete them by hand when no longer needed.
        /// </summary>
        public static readonly string[] LegacySceneNames = { "M1_Prototype", "M2_Prototype", "M3_Prototype" };
        public const string UrpAssetPath = "Assets/Settings/PC_RPAsset.asset";

        public static string ScenePathFor(string rootFolder) => rootFolder + "/Scenes/" + SceneName + ".unity";
        public static string ConfigPathFor(string rootFolder) => rootFolder + "/Config/SpaceCleanerConfig.asset";

        public static GeneratorReport Generate(GeneratorOptions options)
        {
            options = options ?? new GeneratorOptions();
            var report = new GeneratorReport();
            string root = options.RootFolder.TrimEnd('/');
            if (!root.StartsWith("Assets/", StringComparison.Ordinal))
            {
                throw new ArgumentException("RootFolder must be inside Assets/.", nameof(options));
            }

            EnsureFolder(root + "/Config");
            EnsureFolder(root + "/Meshes");
            EnsureFolder(root + "/Materials");
            EnsureFolder(root + "/Scenes");

            if (options.ConfigureProject)
            {
                ConfigureProject(report);
            }

            var assets = new PrototypeAssets
            {
                Config = GetOrCreateConfig(ConfigPathFor(root), report),
            };

            int debrisCount = ProceduralMeshes.DebrisMeshNames.Length;
            assets.DebrisMeshes = new Mesh[debrisCount];
            assets.DebrisMaterials = new Material[debrisCount];
            for (int i = 0; i < debrisCount; i++)
            {
                int index = i;
                string name = ProceduralMeshes.DebrisMeshNames[i];
                assets.DebrisMeshes[i] = GetOrCreateMesh(root + "/Meshes/" + name + ".asset", () => ProceduralMeshes.CreateDebris(index), options.RegenerateMeshes, report);
                assets.DebrisMaterials[i] = GetOrCreateMaterial(root + "/Materials/" + name + ".mat", () => PrototypeAssets.CreateDebrisMaterial(index), report);
            }

            assets.EarthMesh = GetOrCreateMesh(root + "/Meshes/Earth_LowPoly.asset", () => ProceduralMeshes.CreateEarth(), options.RegenerateMeshes, report);
            var earthDefaults = new[] { "Earth_Ocean", "Earth_Land", "Earth_Ice" };
            assets.EarthMaterials = new Material[3];
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                assets.EarthMaterials[i] = GetOrCreateMaterial(root + "/Materials/" + earthDefaults[i] + ".mat", () => PrototypeAssets.CreateEarthMaterials()[index], report);
            }

            assets.StarMesh = GetOrCreateMesh(root + "/Meshes/StarField.asset", () => ProceduralMeshes.CreateStarField(), options.RegenerateMeshes, report);
            assets.StarMaterial = GetOrCreateMaterial(root + "/Materials/Stars.mat", PrototypeAssets.CreateStarMaterial, report);
            assets.Hull = GetOrCreateMaterial(root + "/Materials/Capsule_Hull.mat", PrototypeAssets.CreateHull, report);
            assets.HullDark = GetOrCreateMaterial(root + "/Materials/Capsule_HullDark.mat", PrototypeAssets.CreateHullDark, report);
            assets.Incinerator = GetOrCreateMaterial(root + "/Materials/Incinerator_Glow.mat", PrototypeAssets.CreateIncinerator, report);
            assets.TerminalScreen = GetOrCreateMaterial(root + "/Materials/Terminal_Screen.mat", PrototypeAssets.CreateTerminalScreen, report);
            assets.Beacon = GetOrCreateMaterial(root + "/Materials/Beacon.mat", PrototypeAssets.CreateBeacon, report);
            assets.CapsuleInterior = GetOrCreateMaterial(root + "/Materials/Capsule_Interior.mat", PrototypeAssets.CreateCapsuleInterior, report);
            assets.ShipHull = GetOrCreateMaterial(root + "/Materials/Ship_Hull.mat", PrototypeAssets.CreateShipHull, report);
            assets.ShipFloor = GetOrCreateMaterial(root + "/Materials/Ship_Floor.mat", PrototypeAssets.CreateShipFloor, report);
            assets.ShipLight = GetOrCreateMaterial(root + "/Materials/Ship_Light.mat", PrototypeAssets.CreateShipLight, report);

            int wreckKinds = ProceduralMeshes.WreckBodyMeshNames.Length;
            assets.WreckBodyMeshes = new Mesh[wreckKinds];
            for (int i = 0; i < wreckKinds; i++)
            {
                int index = i;
                assets.WreckBodyMeshes[i] = GetOrCreateMesh(root + "/Meshes/" + ProceduralMeshes.WreckBodyMeshNames[i] + ".asset", () => ProceduralMeshes.CreateWreckBody(index), options.RegenerateMeshes, report);
            }

            assets.WreckHull = GetOrCreateMaterial(root + "/Materials/Wreck_Hull.mat", PrototypeAssets.CreateWreckHull, report);
            assets.WreckGlow = GetOrCreateMaterial(root + "/Materials/Wreck_AttachmentGlow.mat", PrototypeAssets.CreateWreckGlow, report);
            assets.CutterBeam = GetOrCreateMaterial(root + "/Materials/Tool_CutterBeam.mat", PrototypeAssets.CreateCutterBeam, report);
            assets.MagnetBeam = GetOrCreateMaterial(root + "/Materials/Tool_MagnetBeam.mat", PrototypeAssets.CreateMagnetBeam, report);
            assets.Sparks = GetOrCreateMaterial(root + "/Materials/Tool_Sparks.mat", PrototypeAssets.CreateSparks, report);

            AssetDatabase.SaveAssets();

            string scenePath = ScenePathFor(root);
            report.ScenePath = scenePath;
            bool sceneExists = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) != null;
            if (!sceneExists || options.OverwriteScene)
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                PrototypeWorldBuilder.Build(assets, applyRenderSettings: true);
                if (!EditorSceneManager.SaveScene(scene, scenePath))
                {
                    throw new InvalidOperationException("Could not save scene " + scenePath);
                }

                report.SceneWritten = true;
                (sceneExists ? report.Updated : report.Created).Add(scenePath);
            }
            else
            {
                report.Kept.Add(scenePath);
            }

            if (options.UpdateBuildSettings)
            {
                EnsureSceneInBuildSettings(scenePath, root, report);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return report;
        }

        /// <summary>Batch-mode entry point. Exits Unity with code 0 on success and 1 on failure.</summary>
        public static void GenerateFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                var report = Generate(new GeneratorOptions
                {
                    OverwriteScene = args.Contains("-overwriteScene"),
                    RegenerateMeshes = args.Contains("-regenerateMeshes"),
                });
                Debug.Log(report.ToString());
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static void ConfigureProject(GeneratorReport report)
        {
            if (GraphicsSettings.defaultRenderPipeline == null)
            {
                var urp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(UrpAssetPath);
                if (urp != null)
                {
                    GraphicsSettings.defaultRenderPipeline = urp;
                    report.Updated.Add("GraphicsSettings.defaultRenderPipeline = " + UrpAssetPath);
                }
                else
                {
                    report.Warnings.Add("No render pipeline assigned and " + UrpAssetPath + " not found: materials may render pink.");
                }
            }

            var playerSettings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (playerSettings != null && playerSettings.Length > 0)
            {
                var so = new SerializedObject(playerSettings[0]);
                var prop = so.FindProperty("activeInputHandler");
                if (prop != null && prop.intValue == 0)
                {
                    prop.intValue = 1;
                    so.ApplyModifiedProperties();
                    report.Warnings.Add("Active Input Handling switched to 'Input System Package'. Restart the Editor for it to take effect.");
                }
            }
        }

        private static SpaceCleanerConfig GetOrCreateConfig(string path, GeneratorReport report)
        {
            var config = AssetDatabase.LoadAssetAtPath<SpaceCleanerConfig>(path);
            if (config != null)
            {
                if (config.DataVersion < BalanceMigration.CurrentVersion)
                {
                    MigrateConfig(config, path, report);
                }
                else
                {
                    report.Kept.Add(path);
                }

                return config;
            }

            config = ScriptableObject.CreateInstance<SpaceCleanerConfig>();
            config.MarkCurrentDataVersion();
            AssetDatabase.CreateAsset(config, path);
            report.Created.Add(path);
            return config;
        }

        /// <summary>
        /// Upgrades a config from an older version in place. The designer's edits are kept; if the
        /// result would be invalid the asset is left untouched (the game then logs an error and
        /// plays with defaults) so nothing is lost.
        /// </summary>
        public static void MigrateConfig(SpaceCleanerConfig config, string path, GeneratorReport report)
        {
            var notes = new List<string>();
            var migrated = BalanceMigration.Migrate(config.Balance, config.DataVersion, notes);
            var errors = migrated.Validate();
            if (errors.Count > 0)
            {
                report.Warnings.Add("Config " + path + " could not be migrated automatically and was left unchanged: "
                                    + string.Join(" ", errors) + " Fix the values in the Inspector or delete the asset to get the defaults.");
                return;
            }

            Undo.RecordObject(config, "Migrate Space Cleaner config");
            config.SetBalance(migrated);
            config.MarkCurrentDataVersion();
            EditorUtility.SetDirty(config);
            report.Updated.Add(path + " (migrated to data version " + BalanceMigration.CurrentVersion + ")");
            foreach (string note in notes)
            {
                report.Updated.Add("    " + note);
            }
        }

        private static Mesh GetOrCreateMesh(string path, Func<Mesh> factory, bool regenerate, GeneratorReport report)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                var mesh = factory();
                AssetDatabase.CreateAsset(mesh, path);
                report.Created.Add(path);
                return mesh;
            }

            if (regenerate)
            {
                var fresh = factory();
                fresh.name = existing.name;
                EditorUtility.CopySerialized(fresh, existing); // keeps the asset's GUID
                UnityEngine.Object.DestroyImmediate(fresh);
                EditorUtility.SetDirty(existing);
                report.Updated.Add(path);
            }
            else
            {
                report.Kept.Add(path);
            }

            return existing;
        }

        private static Material GetOrCreateMaterial(string path, Func<Material> factory, GeneratorReport report)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                report.Kept.Add(path);
                return existing;
            }

            var mat = factory();
            AssetDatabase.CreateAsset(mat, path);
            report.Created.Add(path);
            return mat;
        }

        private static void EnsureSceneInBuildSettings(string scenePath, string rootFolder, GeneratorReport report)
        {
            var scenes = EditorBuildSettings.scenes.ToList();

            // Old milestone scenes of this generator and entries whose file no longer exists.
            var legacy = new HashSet<string>(LegacySceneNames.Select(n => rootFolder + "/Scenes/" + n + ".unity"));
            int removed = scenes.RemoveAll(s => legacy.Contains(s.path) || (s.path != scenePath && !System.IO.File.Exists(s.path)));
            if (removed > 0)
            {
                report.Updated.Add("Build scene list: removed " + removed + " old or missing scene(s)");
                EditorBuildSettings.scenes = scenes.ToArray();
            }

            // V2: the V2 scene is the game's first scene; the legacy prototype goes right after it.
            int target = scenes.Count > 0 && scenes[0].path == V2SceneGenerator.ScenePath ? 1 : 0;
            int index = scenes.FindIndex(s => s.path == scenePath);
            if (index == target && scenes[target].enabled)
            {
                return;
            }

            if (index >= 0)
            {
                scenes.RemoveAt(index);
            }

            scenes.Insert(target, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            report.Updated.Add("Build scene list: " + scenePath + " is at index " + target);
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }
    }
}
