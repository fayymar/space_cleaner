using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.EditorTools;
using UnityEditor;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>V2 scene contract: it is the first scene of the build, it only holds V2Boot with the shared config, and the legacy scene stays loadable by name.</summary>
    public sealed class V2SceneTests
    {
        [Test]
        public void V2Scene_IsFirstInTheBuild_AndTheLegacySceneFollows()
        {
            var scenes = EditorBuildSettings.scenes;
            Assert.Greater(scenes.Length, 0);
            Assert.AreEqual(V2SceneGenerator.ScenePath, scenes[0].path);
            Assert.IsTrue(scenes[0].enabled);
            string legacy = PrototypeSceneGenerator.DefaultRootFolder + "/Scenes/" + PrototypeSceneGenerator.SceneName + ".unity";
            Assert.IsTrue(scenes.Any(s => s.path == legacy && s.enabled), "the legacy prototype scene stays in the build (legacy tests load it by name)");
        }

        [Test]
        public void V2Scene_HoldsOnlyTheBootObject_WithTheSharedConfig()
        {
            Assert.IsTrue(File.Exists(V2SceneGenerator.ScenePath));
            string yaml = File.ReadAllText(V2SceneGenerator.ScenePath);
            string bootGuid = AssetDatabase.AssetPathToGUID("Assets/SpaceCleaner/Scripts/Runtime/V2/V2Boot.cs");
            string configGuid = AssetDatabase.AssetPathToGUID(PrototypeSceneGenerator.ConfigPathFor(PrototypeSceneGenerator.DefaultRootFolder));
            Assert.IsNotEmpty(bootGuid);
            Assert.IsNotEmpty(configGuid);
            StringAssert.Contains(bootGuid, yaml, "the scene references V2Boot");
            StringAssert.Contains(configGuid, yaml, "V2Boot points at the shared config asset");
            int gameObjects = yaml.Split('\n').Count(l => l.StartsWith("GameObject:"));
            Assert.AreEqual(1, gameObjects, "no generated geometry in the scene (the world is built from code)");
        }
    }
}
