using System.IO;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SpaceCleaner.EditorTools
{
    /// <summary>Top menu "Space Cleaner" for the project owner.</summary>
    public static class SpaceCleanerMenu
    {
        private const string Menu = "Space Cleaner/";

        [MenuItem(Menu + "1. Generate or Update Prototype", priority = 1)]
        public static void GenerateAndOpen()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            var report = PrototypeSceneGenerator.Generate(new GeneratorOptions());
            Debug.Log(report.ToString());
            EditorSceneManager.OpenScene(report.ScenePath);
            EditorUtility.DisplayDialog("Space Cleaner",
                report.SceneWritten
                    ? "Сцена прототипа создана. Нажмите Play (▶), чтобы играть."
                    : "Сцена уже существует и сохранена без изменений. Нажмите Play (▶).\nЧтобы пересоздать её, используйте пункт «Regenerate Scene».",
                "OK");
        }

        [MenuItem(Menu + "2. Open Prototype Scene", priority = 2)]
        public static void OpenScene()
        {
            string path = PrototypeSceneGenerator.ScenePathFor(PrototypeSceneGenerator.DefaultRootFolder);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
            {
                GenerateAndOpen();
                return;
            }

            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(path);
            }
        }

        [MenuItem(Menu + "Regenerate Scene (overwrite)", priority = 20)]
        public static void RegenerateScene()
        {
            if (!EditorUtility.DisplayDialog("Space Cleaner",
                    "Сцена " + PrototypeSceneGenerator.SceneName + " будет создана заново. Ручные изменения в этой сцене пропадут.\nВаши настройки (Config), материалы и сохранения игры сохраняются.",
                    "Пересоздать", "Отмена"))
            {
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            var report = PrototypeSceneGenerator.Generate(new GeneratorOptions { OverwriteScene = true });
            Debug.Log(report.ToString());
            EditorSceneManager.OpenScene(report.ScenePath);
        }

        [MenuItem(Menu + "Select Balance Config", priority = 30)]
        public static void SelectConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<SpaceCleanerConfig>(PrototypeSceneGenerator.ConfigPathFor(PrototypeSceneGenerator.DefaultRootFolder));
            if (config == null)
            {
                EditorUtility.DisplayDialog("Space Cleaner", "Сначала выполните «1. Generate or Update Prototype».", "OK");
                return;
            }

            Selection.activeObject = config;
            EditorGUIUtility.PingObject(config);
        }

        [MenuItem(Menu + "Delete Local Save", priority = 40)]
        public static void DeleteSave()
        {
            string path = Path.Combine(Application.persistentDataPath, GameRoot.SaveFileName);
            if (!EditorUtility.DisplayDialog("Space Cleaner", "Удалить сохранение игры?\n" + path, "Удалить", "Отмена"))
            {
                return;
            }

            new Core.SaveFileStore(path).DeleteAll();
            Debug.Log("[SpaceCleaner] Save deleted: " + path);
        }

        [MenuItem(Menu + "Build Windows x64", priority = 50)]
        public static void BuildWindows() => BuildScript.BuildWindows64();
    }
}
