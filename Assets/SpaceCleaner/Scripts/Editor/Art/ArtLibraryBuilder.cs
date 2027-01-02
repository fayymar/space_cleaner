using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.EditorTools.Art
{
    /// <summary>
    /// Builds Resources/SpaceCleanerArt.asset (ArtLibrary) from the Asset Factory output:
    /// reads Art/art_roles.txt, finds the meshes "&lt;Family&gt;_V&lt;i&gt;_LOD&lt;k&gt;" in each FBX and creates the
    /// shared materials. Idempotent: materials that already exist are kept (designer tweaks survive)
    /// unless <c>forceMaterials</c>; the library itself is generated data and is rewritten every time.
    ///
    /// Menu: Space Cleaner → Art → Rebuild Art Library. Command line:
    /// <c>Unity -batchmode -quit -projectPath . -executeMethod SpaceCleaner.EditorTools.Art.ArtLibraryBuilder.BuildFromCommandLine</c>
    /// </summary>
    public static class ArtLibraryBuilder
    {
        public const string ArtRoot = "Assets/SpaceCleaner/Art";
        public const string RolesFile = ArtRoot + "/art_roles.txt";
        /// <summary>V2.4: approved ready-made models (Tools/V2/build_v24_models.py); the factory rewrites art_roles.txt, not this list.</summary>
        public const string ReadyMadeRolesFile = ArtRoot + "/art_roles_v24.txt";
        public const string DroneRigPath = ArtRoot + "/Models/Rigged/Drone_Mech.fbx";
        public const string RoboHandPath = ArtRoot + "/Models/Rigged/RoboHandRight.fbx";
        public const string MaterialsFolder = ArtRoot + "/Materials";
        public const string LibraryPath = "Assets/SpaceCleaner/Resources/SpaceCleanerArt.asset";
        public const string AtlasMaterialPath = MaterialsFolder + "/SC_Atlas.mat";
        public const string GlassMaterialPath = MaterialsFolder + "/SC_Glass.mat";

        private static readonly Regex MeshName = new Regex(@"^(?<fam>.+)_V(?<v>\d+)_LOD(?<l>\d+)$");

        [MenuItem("Space Cleaner/Art/Rebuild Art Library")]
        public static void BuildMenu()
        {
            var report = Build(false);
            Debug.Log(report);
            EditorUtility.DisplayDialog("Space Cleaner", "Библиотека арта обновлена.\n\n" + Short(report), "OK");
        }

        [MenuItem("Space Cleaner/Art/Rebuild Art Library (reset materials)")]
        public static void BuildMenuForce()
        {
            Debug.Log(Build(true));
        }

        public static void BuildFromCommandLine()
        {
            try
            {
                bool force = Environment.GetCommandLineArgs().Contains("-forceMaterials");
                Debug.Log(Build(force));
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// V2.4: adds newly committed families (the V2.4 tools and ready-made models) to the library. Does nothing when the library already has
        /// them, so a normal scene generation or build never rewrites it.
        /// </summary>
        public static void EnsureRoles(params string[] roles)
        {
            var lib = AssetDatabase.LoadAssetAtPath<ArtLibrary>(LibraryPath);
            if (lib == null || roles.Concat(ReadyMadeRoles()).Any(r => lib.Find(r) == null) || (lib.DroneRig == null && File.Exists(DroneRigPath))
                || AssetDatabase.GetAssetPath(lib.HandRightRig) != RoboHandPath || lib.HandMaterial == null || lib.SleeveMaterial == null)
            {
                Debug.Log(Build(false));
            }
        }

        /// <summary>Roles of the committed ready-made models (art_roles_v24.txt; a 4th column names a texture set shared by several families).</summary>
        public static string[] ReadyMadeRoles() => !File.Exists(ReadyMadeRolesFile) ? new string[0] : File.ReadAllLines(ReadyMadeRolesFile)
            .Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).Select(l => l.Split('|')[1]).ToArray();

        private static string Short(string report)
        {
            var lines = report.Split('\n');
            return string.Join("\n", lines.Take(12));
        }

        public static string Build(bool forceMaterials)
        {
            var sb = new StringBuilder("[SpaceCleaner] Art library build\n");
            AssetDatabase.Refresh();
            PrototypeSceneGenerator.EnsureFolder(MaterialsFolder);
            PrototypeSceneGenerator.EnsureFolder("Assets/SpaceCleaner/Resources");

            var atlas = GetOrCreateAtlasMaterial(forceMaterials, sb);
            var glass = GetOrCreateGlassMaterial(forceMaterials, sb);

            var lib = AssetDatabase.LoadAssetAtPath<ArtLibrary>(LibraryPath);
            bool created = lib == null;
            if (created)
            {
                lib = ScriptableObject.CreateInstance<ArtLibrary>();
            }

            lib.Atlas = atlas;
            lib.Glass = glass;
            lib.Families = new List<ArtLibrary.Family>();

            if (!File.Exists(RolesFile))
            {
                sb.AppendLine("  WARNING: " + RolesFile + " not found - run Tools/AssetFactory/generate_all.py");
            }
            else
            {
                foreach (string raw in File.ReadAllLines(RolesFile).Concat(File.Exists(ReadyMadeRolesFile) ? File.ReadAllLines(ReadyMadeRolesFile) : new string[0]))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#"))
                    {
                        continue;
                    }

                    var parts = line.Split('|');
                    if (parts.Length < 3)
                    {
                        continue;
                    }

                    var family = LoadFamily(parts[0], parts[1], parts[2], parts.Length > 3 ? parts[3] : null, sb);
                    if (family != null)
                    {
                        lib.Families.Add(family);
                    }
                }
            }

            lib.InvalidateCache();
            if (created)
            {
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }

            lib.HandRightRig = AssetDatabase.LoadAssetAtPath<GameObject>(RoboHandPath);
            lib.HandLeftRig = AssetDatabase.LoadAssetAtPath<GameObject>(ArtRoot + "/Models/Rigged/RoboHandLeft.fbx");
            sb.AppendLine("  rigged gloves: " + (lib.HandRightRig != null ? "right " : "") + (lib.HandLeftRig != null ? "left" : ""));
            // owner's choice of 02.01.2027: the Robo Hand; the suit glove's cloth stays for the sleeve behind it
            lib.HandMaterial = ArtHeroMaterials.For("Gear_RoboHand", 0, sb);
            lib.SleeveMaterial = ArtHeroMaterials.For("Gear_Hand", 0, sb);
            // V2.4: the approved collector drone keeps its skeleton and its hover clip
            lib.DroneRig = AssetDatabase.LoadAssetAtPath<GameObject>(DroneRigPath);
            lib.DroneMaterial = lib.DroneRig != null ? ArtHeroMaterials.For("Drone_Mech", 0, sb) : null;
            ArtEnvironmentBuilder.Build(lib, forceMaterials, sb);
            EditorUtility.SetDirty(lib);

            AssetDatabase.SaveAssets();
            ArtLibrary.ResetActive();
            sb.AppendLine("  Families: " + lib.Families.Count + ", meshes: " + lib.Families.Sum(f => f.Variants.Sum(v => v.Lods.Length)));
            return sb.ToString();
        }

        private static ArtLibrary.Family LoadFamily(string name, string role, string fbxPath, string textures, StringBuilder sb)
        {
            if (string.IsNullOrEmpty(fbxPath) || !File.Exists(fbxPath))
            {
                sb.AppendLine("  WARNING: " + name + ": FBX missing (" + fbxPath + ")");
                return null;
            }

            AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceSynchronousImport);
            var meshes = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Mesh>().ToList();
            var variants = new SortedDictionary<int, SortedDictionary<int, Mesh>>();
            foreach (var mesh in meshes)
            {
                var m = MeshName.Match(mesh.name);
                if (!m.Success || m.Groups["fam"].Value != name)
                {
                    continue;
                }

                int v = int.Parse(m.Groups["v"].Value);
                int l = int.Parse(m.Groups["l"].Value);
                if (!variants.TryGetValue(v, out var lods))
                {
                    variants[v] = lods = new SortedDictionary<int, Mesh>();
                }

                lods[l] = mesh;
            }

            if (variants.Count == 0)
            {
                sb.AppendLine("  WARNING: " + name + ": no meshes named " + name + "_V*_LOD* in " + fbxPath);
                return null;
            }

            var family = new ArtLibrary.Family
            {
                Name = name,
                Role = role,
                Variants = variants.Select(kv => new ArtLibrary.Variant { Lods = kv.Value.Values.ToArray(), Hero = textures != null ? ArtHeroMaterials.For(textures, 0, sb) : ArtHeroMaterials.For(name, kv.Key, sb) }).ToArray(),
            };
            sb.AppendLine("  + " + name + " (" + role + "): " + family.Variants.Length + " variant(s), " + family.Variants[0].Lods.Length + " LOD(s), LOD0 tris " + TriCount(family.Variants[0].Lods[0]));
            return family;
        }

        private static int TriCount(Mesh m)
        {
            int n = 0;
            for (int i = 0; i < m.subMeshCount; i++)
            {
                n += (int)m.GetIndexCount(i) / 3;
            }

            return n;
        }

        private static Texture2D Tex(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot + "/Textures/" + file);

        private static Material GetOrCreateAtlasMaterial(bool force, StringBuilder sb)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(AtlasMaterialPath);
            if (mat != null && !force)
            {
                sb.AppendLine("  kept " + AtlasMaterialPath);
                return mat;
            }

            bool create = mat == null;
            if (create)
            {
                mat = new Material(Shader.Find(RuntimeMaterials.LitShaderName)) { name = "SC_Atlas" };
            }

            ConfigureAtlas(mat);
            if (create)
            {
                AssetDatabase.CreateAsset(mat, AtlasMaterialPath);
            }

            EditorUtility.SetDirty(mat);
            sb.AppendLine((create ? "  + " : "  ~ ") + AtlasMaterialPath);
            return mat;
        }

        /// <summary>URP Lit with the factory atlas: base, normal, metallic(R)/smoothness(A), emission.</summary>
        public static void ConfigureAtlas(Material mat)
        {
            mat.shader = Shader.Find(RuntimeMaterials.LitShaderName);
            mat.enableInstancing = true;
            mat.SetTexture("_BaseMap", Tex("SC_Atlas_BaseColor.png"));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BumpMap", Tex("SC_Atlas_Normal.png"));
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", Tex("SC_Atlas_MetallicSmoothness.png"));
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.SetTexture("_EmissionMap", Tex("SC_Atlas_Emission.png"));
            mat.SetColor("_EmissionColor", new Color(3.2f, 3.2f, 3.2f, 1f));
            mat.EnableKeyword("_EMISSION");
            // NOTE (Art V1): with GI flags None, URP validation drops _EMISSION, so the shared atlas has rendered WITHOUT its
            // emission map since A1 and every approved screenshot shows it that way. Turning it on would change the
            // approved look; left as is until the owner decides (docs/art/ART_V1_INTEGRATION.md, open questions).
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            mat.SetFloat("_EnvironmentReflections", 1f);
            mat.SetFloat("_SpecularHighlights", 1f);
        }

        private static Material GetOrCreateGlassMaterial(bool force, StringBuilder sb)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(GlassMaterialPath);
            if (mat != null && !force)
            {
                sb.AppendLine("  kept " + GlassMaterialPath);
                return mat;
            }

            bool create = mat == null;
            if (create)
            {
                mat = new Material(Shader.Find(RuntimeMaterials.LitShaderName)) { name = "SC_Glass" };
            }

            ConfigureGlass(mat);
            if (create)
            {
                AssetDatabase.CreateAsset(mat, GlassMaterialPath);
            }

            EditorUtility.SetDirty(mat);
            sb.AppendLine((create ? "  + " : "  ~ ") + GlassMaterialPath);
            return mat;
        }

        /// <summary>Transparent URP Lit glass: readable view through, controlled reflections.</summary>
        public static void ConfigureGlass(Material mat)
        {
            mat.shader = Shader.Find(RuntimeMaterials.LitShaderName);
            mat.enableInstancing = true;
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", (float)CullMode.Back);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetColor("_BaseColor", new Color(0.55f, 0.75f, 0.85f, 0.18f));
            mat.SetFloat("_Smoothness", 0.96f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetShaderPassEnabled("DepthOnly", false);
            mat.SetShaderPassEnabled("ShadowCaster", false);
        }
    }
}
