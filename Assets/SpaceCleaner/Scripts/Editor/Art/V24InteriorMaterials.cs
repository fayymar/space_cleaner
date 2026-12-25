using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEngine;

namespace SpaceCleaner.EditorTools.Art
{
    /// <summary>
    /// The four approved V2.4 interior materials (FLOOR-01 B, WALL-01 A, CEILING-01 A, CEILING-01 C) from the textures that
    /// Tools/V2/build_v24_textures.py prepared. Idempotent: an existing material keeps its GUID and only gets the texture slots and
    /// packing keywords set again; its tint and any other value changed by hand stays. They live in Resources, so the player
    /// build contains exactly the shader variants they use. Batch: -executeMethod SpaceCleaner.EditorTools.Art.V24InteriorMaterials.BuildFromCommandLine
    /// </summary>
    public static class V24InteriorMaterials
    {
        public const string TextureRoot = "Assets/SpaceCleaner/Art/Textures/V24/";
        public const string MaterialRoot = "Assets/SpaceCleaner/Resources/V24";

        [MenuItem("Space Cleaner/V2/Build V2.4 interior materials")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(MaterialRoot))
            {
                AssetDatabase.CreateFolder("Assets/SpaceCleaner/Resources", "V24");
            }

            int ready = 0;
            foreach (string surface in V24HallArt.Surfaces)
            {
                ready += BuildOne(surface) ? 1 : 0;
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[V24] interior materials ready: " + ready + " / " + V24HallArt.Surfaces.Length);
        }

        public static void BuildFromCommandLine()
        {
            Build();
            EditorApplication.Exit(V24HallArt.MaterialsReady ? 0 : 1);
        }

        private static bool BuildOne(string surface)
        {
            var baseMap = Load(surface, "BaseColor");
            var normal = Load(surface, "Normal");
            var packed = Load(surface, "MetallicSmoothness");
            var occlusion = Load(surface, "Occlusion"); // the wall set has none
            if (baseMap == null || normal == null || packed == null)
            {
                Debug.LogError("[V24] textures of " + surface + " are missing: run Tools/V2/build_v24_textures.py");
                return false;
            }

            string path = MaterialRoot + "/" + V24HallArt.MaterialName(surface) + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find(RuntimeMaterials.LitShaderName)) { name = V24HallArt.MaterialName(surface), enableInstancing = true };
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetTexture("_BaseMap", baseMap);
            mat.SetTexture("_BumpMap", normal);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", packed);
            mat.SetFloat("_Smoothness", 1f); // the alpha already is 1 - roughness
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetTexture("_OcclusionMap", occlusion);
            if (occlusion != null)
            {
                mat.EnableKeyword("_OCCLUSIONMAP");
            }
            else
            {
                mat.DisableKeyword("_OCCLUSIONMAP");
            }

            EditorUtility.SetDirty(mat);
            return true;
        }

        private static Texture2D Load(string surface, string map)
        {
            string stem = TextureRoot + "SC_V24_" + surface + "_" + map;
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(stem + ".png");
            return t != null ? t : AssetDatabase.LoadAssetAtPath<Texture2D>(stem + ".jpg");
        }
    }
}
