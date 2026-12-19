using NUnit.Framework;
using SpaceCleaner.EditorTools.Art;
using UnityEditor;
using UnityEngine;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// Full pass D (found in the stress-test player log: "CollisionMeshData couldn't be created ... Ship_Lab_V0_LOD0"):
    /// every model whose mesh becomes a runtime MeshCollider is imported Read/Write enabled, otherwise the collider is
    /// silently missing in the Windows build while all Editor tests pass (meshes are always readable in the Editor).
    /// </summary>
    public class ColliderMeshImportTests
    {
        [TestCase("Assets/SpaceCleaner/Art/Models/Vessels/Ship_Lab.fbx")]
        [TestCase("Assets/SpaceCleaner/Art/Models/Stations/Station_Recycler.fbx")]
        [TestCase("Assets/SpaceCleaner/Art/Models/Vessels/Vessel_Salvage.fbx")]
        public void FactoryColliderModels_AreReadable(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            Assert.IsNotNull(imp, path);
            Assert.IsTrue(imp.isReadable, path + " is used by a MeshCollider at runtime");
        }

        [Test]
        public void ExternalOverlayModels_AreReadable()
        {
            var guids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/SpaceCleaner/Art/External" });
            if (guids.Length == 0)
            {
                Assert.Ignore("no local external payload");
            }

            foreach (var g in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                if (AssetImporter.GetAtPath(path) is ModelImporter imp && path.EndsWith(".fbx"))
                {
                    Assert.IsTrue(imp.isReadable, path + ": hull colliders and bounds queries need the mesh in players");
                }
            }
        }

        [Test]
        public void OtherFactoryModels_StayNonReadable()
        {
            // memory: plain props keep no CPU copy
            Assert.IsFalse(ArtImportSettings.IsColliderSource("Assets/SpaceCleaner/Art/Models/Vessels/Capsule_Seat.fbx"));
            Assert.IsTrue(ArtImportSettings.IsColliderSource("Assets/SpaceCleaner/Art/External/PassD/Capsule_Hull_PD/Capsule_Hull_PD.fbx"));
        }
    }
}
