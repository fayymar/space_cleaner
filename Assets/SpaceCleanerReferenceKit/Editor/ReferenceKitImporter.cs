using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SpaceCleaner.ReferenceKit.Editor {
    public static class ReferenceKitImporter {
        const string Root = "Assets/SpaceCleanerReferenceKit";
        const string Out = Root + "/Generated";
        static string[] Palette = { "Ivory", "Orange", "Charcoal", "Steel", "Yellow", "Blue", "Cyan", "Amber", "Red", "Glass", "Rubber" };
        [MenuItem("Tools/Space Cleaner Reference Kit/Prepare Materials Sprites and Preview Prefabs")]
        public static void Prepare() {
            // Explicit, repeatable operation. Does not modify any existing game scene or runtime system.
            Directory.CreateDirectory(Out + "/Materials");
            Directory.CreateDirectory(Out + "/Prefabs");
            AssetDatabase.Refresh();
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) { Debug.LogError("Reference Kit needs URP/Lit; no prefabs created."); return; }
            var materials = new Dictionary<string, Material>();
            foreach (var key in Palette) {
                var texRoot = Root + "/Textures/" + key;
                ConfigureTexture(texRoot + "/BaseColor.png", false, true);
                ConfigureTexture(texRoot + "/MetallicSmoothness.png", false, false);
                ConfigureTexture(texRoot + "/Normal.png", true, false);
                var path = Out + "/Materials/SC_" + key + ".mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
                material.shader = shader;
                material.SetColor("_BaseColor", Color.white);
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texRoot + "/BaseColor.png"));
                material.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texRoot + "/MetallicSmoothness.png"));
                material.SetFloat("_Metallic", 1f); material.SetFloat("_Smoothness", 1f);
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
                material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texRoot + "/Normal.png"));
                material.EnableKeyword("_NORMALMAP");
                material.SetFloat("_BumpScale", .3f);
                if (key == "Cyan" || key == "Amber" || key == "Red") {
                    Color color; ColorUtility.TryParseHtmlString(key == "Cyan" ? "#38DDEB" : key == "Amber" ? "#FFBA63" : "#E74D4D", out color);
                    material.SetColor("_EmissionColor", color * 1.2f); material.EnableKeyword("_EMISSION");
                }
                EditorUtility.SetDirty(material); materials.Add("SC_" + key, material);
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new [] { Root + "/UI" })) {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(p) as TextureImporter;
                if (importer == null) continue;
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true; importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.wrapMode = TextureWrapMode.Clamp;
                if (Path.GetFileName(p).StartsWith("panel_")) importer.spriteBorder = new Vector4(12,12,12,12);
                importer.SaveAndReimport();
            }
            int count = 0, unresolved = 0;
            foreach (var path0 in Directory.GetFiles(Root + "/Models", "*.obj", SearchOption.AllDirectories)) {
                string path = path0.Replace('\\', '/');
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer != null) { importer.globalScale = 1; importer.importNormals = ModelImporterNormals.Calculate; importer.normalSmoothingAngle = 35; importer.SaveAndReimport(); }
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null) { Debug.LogWarning("Cannot load " + path); continue; }
                var instance = UnityEngine.Object.Instantiate(model); instance.name = Path.GetFileNameWithoutExtension(path);
                try {
                    foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true)) {
                        var slots = renderer.sharedMaterials;
                        for (int i = 0; i < slots.Length; ++i) {
                            Material target; string name = slots[i] == null ? "" : slots[i].name;
                            if (!materials.TryGetValue(name, out target)) {
                                target = null;
                                foreach (var pair in materials) if (renderer.gameObject.name == pair.Key || name.Contains(pair.Key)) { target = pair.Value; break; }
                            }
                            if (target != null) slots[i] = target;
                            else { unresolved++; Debug.LogWarning("Unmapped material: " + path + " / " + renderer.name + " / " + name); }
                        }
                        renderer.sharedMaterials = slots;
                    }
                    // No automatic colliders: large exterior proxies and doorway geometry need authored collision.
                    PrefabUtility.SaveAsPrefabAsset(instance, Out + "/Prefabs/" + instance.name + ".prefab"); count++;
                } finally { UnityEngine.Object.DestroyImmediate(instance); }
            }
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log("Reference Kit: " + count + " preview prefabs; " + unresolved + " unmapped material slots. Inspect the result before integration.");
        }
        static void ConfigureTexture(string path, bool normal, bool srgb) {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = srgb; importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true; importer.SaveAndReimport();
        }
    }
}
