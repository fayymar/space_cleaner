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
            m.isReadable = false;
            m.meshCompression = ModelImporterMeshCompression.Off;
            m.meshOptimizationFlags = MeshOptimizationFlags.Everything;
            m.importNormals = ModelImporterNormals.Import;
            m.importTangents = ModelImporterTangents.CalculateMikk;
            m.generateSecondaryUV = false;
            m.weldVertices = true;
            if (assetPath.Contains("/Models/Rigged/"))
            {
                // A11: skinned EVA gloves. Bones are driven from code (ToolViewModel), no clips, no Animator.
                m.animationType = ModelImporterAnimationType.Generic;
                m.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                m.optimizeGameObjects = false;
                m.importAnimation = false;
                m.skinWeights = ModelImporterSkinWeights.Standard;
            }
        }

        private void OnPreprocessTexture()
        {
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
