using UnityEditor;
using UnityEngine;

namespace SpaceCleaner.EditorTools.Art
{
    /// <summary>
    /// Import settings for everything the Asset Factory writes under Assets/SpaceCleaner/Art:
    /// FBX models (axis conversion baked so objects import with identity rotation and scale 1,
    /// no embedded materials, no colliders, normals as authored, MikkTSpace tangents) and the atlas
    /// textures (normal map type, linear data maps, BC7, mipmaps). Applied automatically on import.
    /// </summary>
    public sealed class ArtImportSettings : AssetPostprocessor
    {
        public const string ArtRoot = "Assets/SpaceCleaner/Art/";

        /// <summary>Bumped when the rules change so Unity re-imports the models (2: Read/Write for collider meshes).</summary>
        public override uint GetVersion() => 2;

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ArtRoot))
            {
                return;
            }

            var m = (ModelImporter)assetImporter;
            m.globalScale = 1f;
            m.useFileScale = true;
            m.bakeAxisConversion = true;
            m.importCameras = false;
            m.importLights = false;
            m.importVisibility = false;
            m.importBlendShapes = false;
            m.importAnimation = false;
            m.animationType = ModelImporterAnimationType.None;
            m.materialImportMode = ModelImporterMaterialImportMode.None;
            m.addCollider = false;
            // full pass D: meshes that become MeshColliders at runtime must keep their CPU copy in players, otherwise
            // PhysX cannot bake them ("CollisionMeshData couldn't be created ... non-accessible") and the object has no
            // collision in the build while every Editor test passes: the research lab, the recycling station, the
            // salvage vessel and every ready-made model of the external overlay (hull colliders, bounds queries).
            m.isReadable = IsColliderSource(assetPath);
            m.meshCompression = ModelImporterMeshCompression.Off;
            m.meshOptimizationFlags = MeshOptimizationFlags.Everything;
            m.importNormals = ModelImporterNormals.Import;
            m.importTangents = ModelImporterTangents.CalculateMikk;
            m.generateSecondaryUV = false;
            m.weldVertices = true;
            if (assetPath.Contains("/Models/Rigged/") || assetPath.Contains("/Art/External/Hands/"))
            {
                // A11: skinned EVA gloves. Bones are driven from code (ToolViewModel), no clips, no Animator.
                m.animationType = ModelImporterAnimationType.Generic;
                m.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                m.optimizeGameObjects = false;
                m.importAnimation = false;
                m.skinWeights = ModelImporterSkinWeights.Standard;
            }

            if (assetPath == ArtLibraryBuilder.DroneRigPath)
            {
                // V2.4: the ready-made drone brings its own looping hover clip, played by a plain Animation component
                m.animationType = ModelImporterAnimationType.Legacy;
                m.generateAnimations = ModelImporterGenerateAnimations.GenerateAnimations;
                m.importAnimation = true;
                m.animationWrapMode = WrapMode.Loop;
            }
        }

        /// <summary>Models whose meshes are used by runtime MeshColliders (ShipFacilities lab, IndustryView station and
        /// vessel, ArtDressing hull colliders) or read on the CPU: imported Read/Write enabled.</summary>
        public static bool IsColliderSource(string path) =>
            path.Contains("/Art/External/") || path.EndsWith("/Ship_Lab.fbx") || path.EndsWith("/Station_Recycler.fbx") || path.EndsWith("/Vessel_Salvage.fbx");

        /// <summary>
        /// Hero materials only: their committed (approved) state has the glow on. The shared atlas has rendered without
        /// emission since A1 (same URP rule) and is deliberately left alone: enabling it is an owner decision.
        /// </summary>
        public const string MaterialRoot = ArtRoot + "Materials/Hero/";

        /// <summary>
        /// Art V1 preflight: URP 17 re-derives _EMISSION from the GI flags whenever it validates a material
        /// (BaseShaderGUI.SetMaterialKeywords, MaterialPostprocessor V10): only AnyEmissive keeps it. The factory used to
        /// write GlobalIlluminationFlags.None, so test runs and inspector views silently switched off the glow of 15 hero
        /// materials. After any import of a factory material the flags and keyword are made consistent with its own
        /// data (emission map present, colour not black). Idempotent.
        /// </summary>
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (string path in imported)
            {
                if (path.StartsWith(MaterialRoot) && path.EndsWith(".mat"))
                {
                    var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (m != null && FixEmission(m))
                    {
                        EditorUtility.SetDirty(m);
                    }
                }
            }
        }

        /// <summary>Every factory material at once (menu / command line). Returns how many changed.</summary>
        [MenuItem("Space Cleaner/Art/Fix Emission Flags")]
        public static int FixAllEmission()
        {
            int changed = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { MaterialRoot.TrimEnd('/') }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m != null && FixEmission(m))
                {
                    EditorUtility.SetDirty(m);
                    changed++;
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[SpaceCleaner] emission flags fixed on " + changed + " material(s)");
            return changed;
        }

        public static void FixAllEmissionFromCommandLine()
        {
            FixAllEmission();
            EditorApplication.Exit(0);
        }

        /// <summary>
        /// True when the material had to change. Lit-style materials only (an _EmissionMap slot); emission is wanted when
        /// the colour is not black (a map is optional), the same rule URP uses.
        /// </summary>
        public static bool FixEmission(Material m)
        {
            if (!m.HasProperty("_EmissionMap") || !m.HasProperty("_EmissionColor"))
            {
                return false;
            }

            bool want = m.GetColor("_EmissionColor").maxColorComponent > 0f;
            var flags = m.globalIlluminationFlags;
            bool flagsOk = want ? (flags & MaterialGlobalIlluminationFlags.AnyEmissive) != 0 : true;
            if (m.IsKeywordEnabled("_EMISSION") == want && flagsOk)
            {
                return false;
            }

            if (want)
            {
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                m.EnableKeyword("_EMISSION");
            }
            else
            {
                m.DisableKeyword("_EMISSION");
            }

            return true;
        }

        /// <summary>Art V1 wave B: white line icons tinted by the IMGUI (Tools/AssetFactory/ui/make_pda_icons.ps1).</summary>
        public const string UiIconRoot = "Assets/SpaceCleaner/Resources/UI/Icons/";

        private void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(UiIconRoot))
            {
                var ui = (TextureImporter)assetImporter;
                ui.textureType = TextureImporterType.Default;
                ui.sRGBTexture = true;
                ui.alphaSource = TextureImporterAlphaSource.FromInput;
                ui.alphaIsTransparency = true;
                ui.mipmapEnabled = true; // drawn at 24-40 px from a 128 px source
                ui.wrapMode = TextureWrapMode.Clamp;
                ui.filterMode = FilterMode.Trilinear;
                ui.textureCompression = TextureImporterCompression.Uncompressed; // 7 × 64 KB, crisp edges
                return;
            }

            if (!assetPath.StartsWith(ArtRoot))
            {
                return;
            }

            var t = (TextureImporter)assetImporter;
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            bool normal = file.EndsWith("_Normal");
            bool data = normal || file.EndsWith("_MetallicSmoothness") || file.EndsWith("_Mask") || file.EndsWith("_Height") || file.EndsWith("_Occlusion");
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            t.sRGBTexture = !data;
            t.mipmapEnabled = true;
            t.streamingMipmaps = true;
            t.wrapMode = file.StartsWith("SC_Atlas") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            t.anisoLevel = 4;
            t.filterMode = FilterMode.Trilinear;
            t.alphaSource = file.EndsWith("_MetallicSmoothness") ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            if (file.StartsWith("SC_Sky"))
            {
                // equirectangular sky, clamp vertically. A11: mips ON - the 8K NASA star map is slightly minified
                // on a 1080p screen and sparkles into grey noise without them (the wrap seam is a 1 px line at most).
                t.wrapModeU = TextureWrapMode.Repeat;
                t.wrapModeV = TextureWrapMode.Clamp;
                t.mipmapEnabled = true;
                t.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
                t.streamingMipmaps = false;
            }
            else if (file.StartsWith("SC_Earth"))
            {
                t.wrapModeU = TextureWrapMode.Repeat;
                t.wrapModeV = TextureWrapMode.Clamp;
                t.streamingMipmaps = false;
            }
            else if (file.StartsWith("SC_FX"))
            {
                t.wrapMode = file.Contains("Beam") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                t.streamingMipmaps = false;
            }

            bool hero = assetPath.Contains("/Textures/Hero/");
            if (hero)
            {
                t.wrapMode = TextureWrapMode.Clamp; // unique UV layouts (A11)
            }

            var ps = t.GetDefaultPlatformTextureSettings();
            // A11: the NASA star map is 8K (≈23 px per degree, matching a 1080p screen at 70° FOV); everything else ≤ 4K;
            // hero emission maps are small soft masks, 1K is plenty.
            ps.maxTextureSize = file.StartsWith("SC_Sky") ? 8192 : hero && file.EndsWith("_Emission") ? 1024 : 4096;
            // single-channel masks → BC4; the night-lights map has no alpha and soft content → BC1 (half of BC7)
            var pcFormat = (hero && file.EndsWith("_Occlusion")) || file == "SC_Earth_Clouds" ? TextureImporterFormat.BC4
                : file == "SC_Earth_Night" ? TextureImporterFormat.DXT1 : TextureImporterFormat.Automatic;
            ps.format = TextureImporterFormat.Automatic; // M13: explicit formats are not valid on the default platform (import error)
            ps.textureCompression = TextureImporterCompression.CompressedHQ; // BC7 / BC5 on PC
            ps.crunchedCompression = false;
            t.SetPlatformTextureSettings(ps);

            // the PC build gets the explicit formats as a Standalone override
            var pc = t.GetPlatformTextureSettings("Standalone");
            pc.overridden = pcFormat != TextureImporterFormat.Automatic;
            pc.maxTextureSize = ps.maxTextureSize;
            pc.format = pcFormat;
            pc.textureCompression = ps.textureCompression;
            t.SetPlatformTextureSettings(pc);
        }
    }
}
