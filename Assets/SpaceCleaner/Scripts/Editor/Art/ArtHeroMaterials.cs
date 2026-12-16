using System.IO;
using System.Text;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEngine;

namespace SpaceCleaner.EditorTools.Art
{
    /// <summary>
    /// A11: unique PBR materials for hero models (capsule, ship, tools, large wrecks...). The Asset Factory bakes
    /// per-model textures into Art/Textures/Hero/&lt;Family&gt;[_v&lt;variant&gt;]_BaseColor/_Normal/_MetallicSmoothness/
    /// _Occlusion/_Emission.png; this creates/updates Art/Materials/Hero/SC_Hero_&lt;Family&gt;_&lt;variant&gt;.mat (URP Lit,
    /// plus a tiling micro-scratch detail normal for close-ups). Families without baked textures keep the atlas.
    /// </summary>
    public static class ArtHeroMaterials
    {
        public const string HeroTextures = ArtLibraryBuilder.ArtRoot + "/Textures/Hero/";
        public const string HeroMaterialsFolder = ArtLibraryBuilder.MaterialsFolder + "/Hero";
        public const string DetailFolder = ArtLibraryBuilder.ArtRoot + "/Textures/Detail/";

        public static Material For(string family, int variant, StringBuilder sb)
        {
            string prefix = FindPrefix(family, variant);
            if (prefix == null)
            {
                return null;
            }

            PrototypeSceneGenerator.EnsureFolder(HeroMaterialsFolder);
            string path = HeroMaterialsFolder + "/SC_Hero_" + family + "_" + variant + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool create = mat == null;
            if (create)
            {
                mat = new Material(Shader.Find(RuntimeMaterials.LitShaderName)) { name = "SC_Hero_" + family + "_" + variant };
            }

            mat.shader = Shader.Find(RuntimeMaterials.LitShaderName);
            mat.enableInstancing = true;
            mat.SetTexture("_BaseMap", Tex(prefix + "_BaseColor.png"));
            mat.SetColor("_BaseColor", Color.white);
            var normal = Tex(prefix + "_Normal.png");
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 1f);
            Keyword(mat, "_NORMALMAP", normal != null);
            var ms = Tex(prefix + "_MetallicSmoothness.png");
            mat.SetTexture("_MetallicGlossMap", ms);
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            Keyword(mat, "_METALLICSPECGLOSSMAP", ms != null);
            var ao = Tex(prefix + "_Occlusion.png");
            mat.SetTexture("_OcclusionMap", ao);
            mat.SetFloat("_OcclusionStrength", 0.85f);
            Keyword(mat, "_OCCLUSIONMAP", ao != null);
            var em = Tex(prefix + "_Emission.png");
            mat.SetTexture("_EmissionMap", em);
            mat.SetColor("_EmissionColor", em != null ? new Color(3.2f, 3.2f, 3.2f, 1f) : Color.black);
            Keyword(mat, "_EMISSION", em != null);
            // URP 17 keeps _EMISSION only while the GI flags say "emissive" (BaseShaderGUI.SetMaterialKeywords, material
            // upgrader V10); with None every validation switched the glow off. Baked only matters for lightmaps (none here).
            mat.globalIlluminationFlags = em != null ? MaterialGlobalIlluminationFlags.BakedEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            mat.SetFloat("_EnvironmentReflections", 1f);
            mat.SetFloat("_SpecularHighlights", 1f);

            // Close-up micro detail (fine scratches + grain), ~0.5 m tiles over the unique UVs. Tiling from the
            // bake's texel density: ≈47 for 4K hulls, ≈16 for 2K wrecks/tools, ≈5 for 1K props (hero_bake.py).
            var detailNormal = AssetDatabase.LoadAssetAtPath<Texture2D>(DetailFolder + "SC_Detail_Scratches_Normal.png");
            var detailAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>(DetailFolder + "SC_Detail_Grain_Albedo.png");
            if (detailNormal != null || detailAlbedo != null)
            {
                var baseTex = mat.GetTexture("_BaseMap");
                int size = baseTex != null ? baseTex.width : 2048;
                float density = Density(System.IO.Path.GetFileName(prefix));
                float tiling = density > 0f ? Mathf.Max(1f, size / density / 0.5f) : size >= 4096 ? 47f : size >= 2048 ? 16f : 5f;
                mat.SetTexture("_DetailNormalMap", detailNormal);
                mat.SetFloat("_DetailNormalMapScale", 0.4f);
                mat.SetTexture("_DetailAlbedoMap", detailAlbedo);
                mat.SetFloat("_DetailAlbedoMapScale", 1f);
                mat.SetTextureScale("_DetailAlbedoMap", new Vector2(tiling, tiling));
                mat.EnableKeyword("_DETAIL_MULX2");
            }

            if (create)
            {
                AssetDatabase.CreateAsset(mat, path);
            }

            EditorUtility.SetDirty(mat);
            sb.AppendLine((create ? "    + " : "    ~ ") + path);
            return mat;
        }

        private static string FindPrefix(string family, int variant)
        {
            foreach (string p in new[] { family + "_v" + variant, family + "_V" + variant, variant == 0 ? family : null })
            {
                if (p != null && File.Exists(HeroTextures + p + "_BaseColor.png"))
                {
                    return HeroTextures + p;
                }
            }

            return null;
        }

        /// <summary>Texel density (px per metre) the bake reported for a texture set, from art_manifest.json; 0 if unknown.</summary>
        private static float Density(string prefix)
        {
            string manifest = ArtLibraryBuilder.ArtRoot + "/art_manifest.json";
            if (!File.Exists(manifest))
            {
                return 0f;
            }

            var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(manifest),
                "\"density_px_per_m\":\\s*([0-9.]+)(?:[^{}]|\\{[^{}]*\\})*?\"prefix\":\\s*\"" + System.Text.RegularExpressions.Regex.Escape(prefix) + "\"");
            return m.Success && float.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float d) ? d : 0f;
        }

        private static Texture2D Tex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        private static void Keyword(Material m, string k, bool on)
        {
            if (on)
            {
                m.EnableKeyword(k);
            }
            else
            {
                m.DisableKeyword(k);
            }
        }
    }
}
