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
            // 8 debris (5 small + 3 wreck parts) + 3 wreck bodies + Earth + stars.
            Assert.That(AssetDatabase.FindAssets("t:Mesh", new[] { TempRoot + "/Meshes" }).Length, Is.EqualTo(13));
            // 18 from M2 + 3 wreck-part debris + wreck hull, attachment glow, cutter beam, magnet beam, sparks.
            Assert.That(AssetDatabase.FindAssets("t:Material", new[] { TempRoot + "/Materials" }).Length, Is.EqualTo(26));
            Assert.That(report.ScenePath, Does.EndWith("M4_Prototype.unity"));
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
            Assert.That(root.Capsule, Is.Not.Null, "Capsule missing");
            Assert.That(root.Ship, Is.Not.Null, "Mother ship missing");
            Assert.That(root.FieldDock, Is.Not.Null);
            Assert.That(root.OxygenZone, Is.Not.Null);
            Assert.That(root.SpawnPoint, Is.Not.Null);
            Assert.That(root.Capsule.Seat, Is.Not.Null);
            Assert.That(root.Ship.DockPoint, Is.Not.Null);
            Assert.That(root.Ship.Shop, Is.Not.Null);
            Assert.That(root.Flashlight, Is.Not.Null);
            Assert.That(root.Wrecks, Is.Not.Null, "WreckField missing");
            Assert.That(root.Tools, Is.Not.Null, "ToolController missing");
            Assert.That(root.Tools.gameObject, Is.SameAs(root.Player.gameObject), "Tools are on the player.");
            Assert.That(Object.FindAnyObjectByType<IncineratorStation>(), Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<PilotConsole>(), Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<ShopTerminal>(), Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<HudView>(), Is.Not.Null);
            Assert.That(root.Player.GetComponentInChildren<Camera>(), Is.Not.Null);
            Assert.That(root.Player.GetComponent<CapsuleCollider>(), Is.Not.Null, "The M2 body is a capsule.");
            Assert.That(root.Config.Balance.DebrisCount, Is.EqualTo(300));
            Assert.That(root.Config.DataVersion, Is.EqualTo(SpaceCleaner.Core.BalanceMigration.CurrentVersion));
            Assert.That(root.OxygenZone.Contains(root.SpawnPoint.position), Is.True, "Player must spawn with oxygen refill.");
            Assert.That(root.OxygenZone.Contains(root.Capsule.Seat.position), Is.True, "The pilot seat is inside the cabin air.");
            var gravity = Object.FindObjectsByType<GravityZone>(FindObjectsSortMode.None);
            Assert.That(gravity.Length, Is.EqualTo(2), "Corridor and hall have gravity.");
            Assert.That(gravity.Any(g => g.Contains(root.SpawnPoint.position)), Is.False, "The capsule cabin is zero-g.");
            Assert.That(gravity.Any(g => g.Contains(root.Ship.HallCenter.position)), Is.True);
            Assert.That(Object.FindObjectsByType<OxygenZone>(FindObjectsSortMode.None).Count(z => z.Contains(root.Ship.HallCenter.position)), Is.EqualTo(1),
                "The hall has air.");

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
        public void DockedCapsule_LinesUpWithTheAirlock()
        {
            var report = PrototypeSceneGenerator.Generate(TempOptions());
            EditorSceneManager.OpenScene(report.ScenePath);
            var root = Object.FindAnyObjectByType<GameRoot>();
            var ship = root.Ship.transform;
            var dock = root.Ship.DockPoint;

            // Where the capsule's floor and (A12) side hatch end up when it is docked, in ship space.
            Vector3 floor = ship.InverseTransformPoint(dock.TransformPoint(new Vector3(0f, PrototypeWorldBuilder.CabinFloorY, 0f)));
            Vector3 hatch = ship.InverseTransformPoint(dock.TransformPoint(new Vector3(PrototypeWorldBuilder.CapsuleHullOuterX, 0f, CapsuleHatch.DoorZCenter)));
            Assert.That(floor.y, Is.EqualTo(0f).Within(1e-4f), "Cabin floor is level with the corridor floor.");
            Assert.That(hatch.z, Is.EqualTo(-PrototypeWorldBuilder.CorridorLength).Within(1e-4f), "The side hatch touches the corridor end.");
            Assert.That(hatch.x, Is.EqualTo(0f).Within(1e-4f), "The doorway is centred on the corridor.");
            Assert.That(Vector3.Dot(dock.right, ship.forward), Is.GreaterThan(0.99f), "The side hatch faces the ship.");

            // The field is far enough from the ship and the capsule starts at the field.
            Assert.That(Vector3.Distance(root.Capsule.transform.position, root.FieldDock.position), Is.LessThan(1e-3f));
            Assert.That(Vector3.Distance(root.FieldDock.position, dock.position),
                Is.GreaterThan(root.Config.Balance.Field.OuterRadius + root.Config.Balance.Field.ClusterRadius + 50f));
        }

        [Test]
        public void OldM1Config_IsMigrated_KeepingDesignerEdits()
        {
            string configPath = PrototypeSceneGenerator.ConfigPathFor(TempRoot);
            PrototypeSceneGenerator.EnsureFolder(TempRoot + "/Config");
            var old = ScriptableObject.CreateInstance<SpaceCleanerConfig>();
            var m1 = SpaceCleaner.Core.BalanceMigration.M1Defaults();
            m1.OxygenCapacitySeconds = 77; // a designer edit made in M1
            old.SetBalance(m1);
            AssetDatabase.CreateAsset(old, configPath);
            var so = new SerializedObject(old);
            so.FindProperty("dataVersion").intValue = 0; // as saved by M1, before the field existed
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Assert.That(old.DataVersion, Is.EqualTo(0));

            var report = PrototypeSceneGenerator.Generate(TempOptions());
            var config = AssetDatabase.LoadAssetAtPath<SpaceCleanerConfig>(configPath);
            Assert.That(report.Updated, Has.Some.StartsWith(configPath));
            Assert.That(config.DataVersion, Is.EqualTo(SpaceCleaner.Core.BalanceMigration.CurrentVersion));
            Assert.That(config.Balance.OxygenCapacitySeconds, Is.EqualTo(77), "The designer's value is kept.");
            Assert.That(config.Balance.Upgrades.Count, Is.EqualTo(SpaceCleaner.Core.GameBalance.CreatePrototypeDefaults().Upgrades.Count), "The M2 shop, the M3 tools and the M4 cargo levels are added.");
            Assert.That(config.Balance.Sectors.Count, Is.EqualTo(2), "The M4 sectors are added.");
            Assert.That(config.Balance.WreckTypes.Count, Is.EqualTo(3));
            Assert.That(config.Balance.Validate(), Is.Empty);

            var again = PrototypeSceneGenerator.Generate(TempOptions());
            Assert.That(again.Updated, Has.None.StartsWith(configPath), "Migration runs once.");
            Assert.That(again.Kept, Has.Some.EqualTo(configPath));
        }

        [Test]
        public void OldM2Config_IsMigrated_KeepingDesignerEdits()
        {
            string configPath = PrototypeSceneGenerator.ConfigPathFor(TempRoot);
            PrototypeSceneGenerator.EnsureFolder(TempRoot + "/Config");
            var old = ScriptableObject.CreateInstance<SpaceCleanerConfig>();
            var m2 = SpaceCleaner.Core.BalanceMigration.M2Defaults();
            m2.FindUpgrade("jetpack_1").CostCredits = 18; // a designer edit made in M2
            old.SetBalance(m2);
            AssetDatabase.CreateAsset(old, configPath);
            var so = new SerializedObject(old);
            so.FindProperty("dataVersion").intValue = 2;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();

            var report = PrototypeSceneGenerator.Generate(TempOptions());
            var config = AssetDatabase.LoadAssetAtPath<SpaceCleanerConfig>(configPath);
            Assert.That(report.Updated, Has.Some.StartsWith(configPath));
            Assert.That(config.DataVersion, Is.EqualTo(SpaceCleaner.Core.BalanceMigration.CurrentVersion));
            Assert.That(config.Balance.FindUpgrade("jetpack_1").CostCredits, Is.EqualTo(18), "The designer's value is kept.");
            Assert.That(config.Balance.FindUpgrade("cutter_1"), Is.Not.Null, "The tools are added.");
            Assert.That(config.Balance.WreckTypes.Count, Is.EqualTo(3), "The wrecks are added.");
            Assert.That(config.Balance.Validate(), Is.Empty);
        }

        [Test]
        public void OldM3Config_GetsTheSectors_KeepingDesignerEdits()
        {
            string configPath = PrototypeSceneGenerator.ConfigPathFor(TempRoot);
            PrototypeSceneGenerator.EnsureFolder(TempRoot + "/Config");
            var old = ScriptableObject.CreateInstance<SpaceCleanerConfig>();
            var m3 = SpaceCleaner.Core.BalanceMigration.M3Defaults();
            m3.FindUpgrade("cutter_1").CostCredits = 120; // a designer edit made in M3
            old.SetBalance(m3);
            AssetDatabase.CreateAsset(old, configPath);
            var so = new SerializedObject(old);
            so.FindProperty("dataVersion").intValue = 3;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();

            var report = PrototypeSceneGenerator.Generate(TempOptions());
            var config = AssetDatabase.LoadAssetAtPath<SpaceCleanerConfig>(configPath);
            Assert.That(report.Updated, Has.Some.StartsWith(configPath));
            Assert.That(config.DataVersion, Is.EqualTo(SpaceCleaner.Core.BalanceMigration.CurrentVersion));
            Assert.That(config.Balance.FindUpgrade("cutter_1").CostCredits, Is.EqualTo(120), "The designer's value is kept.");
            Assert.That(config.Balance.Sectors.Count, Is.EqualTo(2));
            Assert.That(config.Balance.FindUpgrade("capacity_8"), Is.Not.Null);
            Assert.That(config.Balance.Validate(), Is.Empty);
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
        public void WreckBodies_FaceOutward_AndKeepTheAttachmentRingFree()
        {
            for (int i = 0; i < ProceduralMeshes.WreckBodyMeshNames.Length; i++)
            {
                var mesh = ProceduralMeshes.CreateWreckBody(i);
                Assert.That(SignedVolume(mesh, 0), Is.GreaterThan(0f), mesh.name + " is inside-out");
                Assert.That(ProceduralMeshes.WreckColliderRadius, Is.LessThan(1f), "Attachment points (radius 1) must be outside the solid collider.");
                Assert.That(mesh.bounds.extents.y, Is.InRange(0.5f, 2.5f), mesh.name);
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
