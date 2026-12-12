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
            bool data = normal || file.EndsWith("_MetallicSmoothness") || file.EndsWith("_Mask") || file.EndsWith("_Height");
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
                // equirectangular sky: no mips (a mip seam would show at the wrap), clamp vertically
                t.wrapModeU = TextureWrapMode.Repeat;
                t.wrapModeV = TextureWrapMode.Clamp;
                t.mipmapEnabled = false;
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

            var ps = t.GetDefaultPlatformTextureSettings();
            ps.maxTextureSize = 4096;
            ps.format = TextureImporterFormat.Automatic;
            ps.textureCompression = TextureImporterCompression.CompressedHQ; // BC7 / BC5 on PC
            ps.crunchedCompression = false;
            t.SetPlatformTextureSettings(ps);
        }
    }
}
