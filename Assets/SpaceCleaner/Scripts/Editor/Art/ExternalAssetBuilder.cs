using System.Collections.Generic;
using System.IO;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEngine;

namespace SpaceCleaner.EditorTools.Art
{
    /// <summary>
    /// External Assets First: turns what Tools/ExternalAssets/ea_prepare.py wrote into Art/External/&lt;slug&gt;/ (FBX, repacked
    /// PBR PNGs and a &lt;slug&gt;.ea.json side file) into URP Lit materials, prefabs and the ExternalPilotSet the pilot capture
    /// reads. Idempotent. Texture packing: Metallic R / Smoothness A, AO in G, OpenGL normals (what URP Lit expects).
    /// Run: Space Cleaner/Art/External Assets/Build Pilot, or -executeMethod SpaceCleaner.EditorTools.Art.ExternalAssetBuilder.BuildBatch
    /// </summary>
    public static class ExternalAssetBuilder
    {
        public const string Root = "Assets/SpaceCleaner/Art/External";
        public const string ResourcesFolder = Root + "/Resources";

        // what each pilot prop would replace in the current game (same role, same scale class)
        private static readonly Dictionary<string, (string oldRole, string label)> Mapping = new Dictionary<string, (string, string)>
        {
            { "nasa_cubesat_1ru", ("debrisv:board:Debris_ElecModule", "CubeSat 1RU (NASA)") },
            { "nasa_acrimsat", ("wreck_body:0", "AcrimSAT (NASA)") },
            { "nasa_agena", ("wreck_body:2", "Agena target vehicle (NASA)") },
            { "portable_generator", ("equip:compactor", "Portable generator (Poly Haven)") },
            { "utility_box_02", ("gear:cargo", "Utility box 02 (Poly Haven)") },
            { "power_box_01", ("debris:3", "Power box 01 (Poly Haven)") },
            { "modular_industrial_pipes_01", ("debrisv:wire:Debris_MechPipe", "Industrial pipes 01 (Poly Haven)") },
            { "korean_fire_extinguisher_01", ("debrisv:tank:Debris_HwOxygenBottle", "Fire extinguisher 01 (Poly Haven)") },
            { "pliers", ("debrisv:bolt:Debris_CrewWrench", "Pliers (Poly Haven)") },
            { "metal_toolbox", ("debrisv:tank:Debris_CrewStorageBox", "Metal toolbox (Poly Haven)") },
        };

        [System.Serializable]
        private sealed class MatRec
        {
            public string name, @base, normal, metal_smooth, occlusion;
            public bool blend, double_sided;
            public float[] color;
            public float metallic, smoothness;
        }

        [System.Serializable]
        private sealed class ModelRec
        {
            public string id, slug, fbx, pivot, kind;
            public int triangles;
            public float[] size_unity_xyz;
            public MatRec[] materials;
        }

        [System.Serializable]
        private sealed class SurfaceRec
        {
            public string id, slug, @base, normal, metal_smooth, occlusion;
            public float tiling;
        }

        [MenuItem("Space Cleaner/Art/External Assets/Build Pilot")]
        public static void BuildBatch()
        {
            Build();
        }

        public static string Build()
        {
            var log = new System.Text.StringBuilder();
            if (!Directory.Exists(Root))
            {
                return "no " + Root;
            }

            ConfigureAllTextures();

            var set = ScriptableObject.CreateInstance<ExternalPilotSet>();
            var entries = new List<ExternalPilotSet.Entry>();
            var mats = new List<ExternalPilotSet.MaterialEntry>();

            foreach (string json in Directory.GetFiles(Root, "*.ea.json", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(json);
                string dir = Path.GetDirectoryName(json).Replace('\\', '/');
                if (text.Contains("\"kind\": \"material\""))
                {
                    var s = JsonUtility.FromJson<SurfaceRec>(text);
                    var m = SurfaceMaterial(dir, s);
                    mats.Add(new ExternalPilotSet.MaterialEntry { id = s.id, slug = s.slug, material = m });
                    log.AppendLine("material " + s.slug);
                    continue;
                }

                var rec = JsonUtility.FromJson<ModelRec>(text);
                string fbx = dir + "/" + rec.fbx;
                var imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
                if (imp == null)
                {
                    log.AppendLine("MISSING FBX " + fbx);
                    continue;
                }

                imp.materialImportMode = ModelImporterMaterialImportMode.None;
                imp.importCameras = false;
                imp.importLights = false;
                imp.isReadable = false;
                imp.meshCompression = ModelImporterMeshCompression.Off;
                imp.SaveAndReimport();

                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                var slotMaterials = new List<Material>();
                foreach (var mr in rec.materials)
                {
                    slotMaterials.Add(PropMaterial(dir, rec.slug, mr));
                }

                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                foreach (var r in inst.GetComponentsInChildren<MeshRenderer>())
                {
                    int n = r.sharedMaterials.Length;
                    var arr = new Material[n];
                    for (int i = 0; i < n; i++)
                    {
                        arr[i] = slotMaterials[Mathf.Min(i, slotMaterials.Count - 1)];
                    }

                    r.sharedMaterials = arr;
                }

                string prefabPath = dir + "/" + rec.slug + ".prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(inst, prefabPath);
                Object.DestroyImmediate(inst);

                var map = Mapping.TryGetValue(rec.slug, out var mp) ? mp : (null, rec.slug);
                entries.Add(new ExternalPilotSet.Entry
                {
                    id = rec.id, slug = rec.slug, label = map.Item2, prefab = prefab, oldRole = map.Item1, triangles = rec.triangles,
                    size = new Vector3(rec.size_unity_xyz[0], rec.size_unity_xyz[1], rec.size_unity_xyz[2]),
                });
                log.AppendLine("prefab " + prefabPath + " tris " + rec.triangles);
            }

            entries.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            mats.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            set.entries = entries.ToArray();
            set.materials = mats.ToArray();
            PrototypeSceneGenerator.EnsureFolder(ResourcesFolder);
            string setPath = ResourcesFolder + "/" + ExternalPilotSet.ResourceName + ".asset";
            if (File.Exists(setPath))
            {
                AssetDatabase.DeleteAsset(setPath);
            }

            AssetDatabase.CreateAsset(set, setPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            log.AppendLine("pilot set: " + entries.Count + " models, " + mats.Count + " materials -> " + setPath);
            Debug.Log("[ExternalAssetBuilder]\n" + log);
            return log.ToString();
        }

        /// <summary>Texture import settings for every PNG under Art/External (idempotent).</summary>
        private static void ConfigureAllTextures()
        {
            var pngs = new List<string>();
            foreach (string f in Directory.GetFiles(Root, "*.png", SearchOption.AllDirectories))
            {
                pngs.Add(f.Replace('\\', '/'));
            }

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string p in pngs)
                {
                    ConfigureTexture(p);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.Refresh();
        }

        [System.Serializable]
        private sealed class FamObject
        {
            public string name;
            public int variant, lod, triangles;
            public string[] materials;
        }

        [System.Serializable]
        private sealed class FamRec
        {
            public string id, family, role, source_id, source_title, fbx;
            public float ref_longest_m;
            public FamObject[] objects;
            public MatRec[] materials;
        }

        [MenuItem("Space Cleaner/Art/External Assets/Build Overlay (replaced families)")]
        public static void BuildOverlayBatch()
        {
            BuildOverlay();
        }

        public static void BuildAllBatch()
        {
            Build();
            BuildOverlay();
        }

        /// <summary>
        /// Selected External Assets: every Art/External/**/&lt;Family&gt;.fam.json (written by Tools/ExternalAssets/ea_family.py) becomes
        /// an entry of the ExternalArtOverlay: the family's variants (LOD0..n meshes) plus the pack's own URP Lit materials.
        /// </summary>
        public static string BuildOverlay()
        {
            var log = new System.Text.StringBuilder();
            if (!Directory.Exists(Root))
            {
                return "no " + Root;
            }

            ConfigureAllTextures();
            var overlay = ScriptableObject.CreateInstance<ExternalArtOverlay>();
            var entries = new List<ExternalArtOverlay.Entry>();
            var files = Directory.GetFiles(Root, "*.fam.json", SearchOption.AllDirectories);
            System.Array.Sort(files, string.CompareOrdinal);
            foreach (string json in files)
            {
                var rec = JsonUtility.FromJson<FamRec>(File.ReadAllText(json));
                string dir = Path.GetDirectoryName(json).Replace('\\', '/');
                string fbx = dir + "/" + rec.fbx;
                var imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
                if (imp == null)
                {
                    log.AppendLine("MISSING FBX " + fbx);
                    continue;
                }

                imp.materialImportMode = ModelImporterMaterialImportMode.None;
                imp.importCameras = false;
                imp.importLights = false;
                imp.isReadable = true; // a handful of small meshes: keeps mesh colliders / bounds queries working in players
                imp.meshCompression = ModelImporterMeshCompression.Off;
                imp.SaveAndReimport();

                var meshes = new Dictionary<string, Mesh>();
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbx))
                {
                    if (o is Mesh m)
                    {
                        meshes[m.name] = m;
                    }
                }

                var mats = new Dictionary<string, Material>();
                foreach (var mr in rec.materials)
                {
                    mats[mr.name] = PropMaterial(dir, rec.family, mr);
                }

                int variantCount = 0;
                foreach (var ob in rec.objects)
                {
                    variantCount = Mathf.Max(variantCount, ob.variant + 1);
                }

                var variants = new ExternalArtOverlay.VariantRec[variantCount];
                for (int v = 0; v < variantCount; v++)
                {
                    var lods = new List<(int lod, Mesh mesh, string[] mats)>();
                    foreach (var ob in rec.objects)
                    {
                        if (ob.variant != v)
                        {
                            continue;
                        }

                        if (!meshes.TryGetValue(ob.name, out var mesh))
                        {
                            log.AppendLine("MISSING MESH " + ob.name + " in " + fbx);
                            continue;
                        }

                        lods.Add((ob.lod, mesh, ob.materials));
                    }

                    lods.Sort((a, b) => a.lod.CompareTo(b.lod));
                    var vr = new ExternalArtOverlay.VariantRec { lods = new Mesh[lods.Count] };
                    for (int i = 0; i < lods.Count; i++)
                    {
                        vr.lods[i] = lods[i].mesh;
                    }

                    if (lods.Count > 0)
                    {
                        var names = lods[0].mats;
                        vr.materials = new Material[names.Length];
                        for (int i = 0; i < names.Length; i++)
                        {
                            vr.materials[i] = mats[names[i]];
                        }
                    }

                    variants[v] = vr;
                }

                entries.Add(new ExternalArtOverlay.Entry
                {
                    registryId = rec.id, role = rec.role, sourceId = rec.source_id, label = rec.family, variants = variants,
                });
                log.AppendLine("overlay " + rec.family + " <- " + rec.source_id + ": " + variantCount + " variants, " + rec.objects.Length + " meshes");
            }

            overlay.entries = entries.ToArray();
            PrototypeSceneGenerator.EnsureFolder(ResourcesFolder);
            string path = ResourcesFolder + "/" + ExternalArtOverlay.ResourceName + ".asset";
            if (File.Exists(path))
            {
                AssetDatabase.DeleteAsset(path);
            }

            AssetDatabase.CreateAsset(overlay, path);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ExternalArtOverlay.ResetActive();
            log.AppendLine("overlay: " + entries.Count + " families -> " + path);
            Debug.Log("[ExternalAssetBuilder]\n" + log);
            return log.ToString();
        }

        private static void ConfigureTexture(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null)
            {
                return;
            }

            bool normal = path.EndsWith("_Normal.png");
            bool linear = normal || path.EndsWith("_MetalSmooth.png") || path.EndsWith("_Occlusion.png");
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !linear;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 8;
            ti.maxTextureSize = 1024;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.alphaSource = path.EndsWith("_MetalSmooth.png") ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = false;
            ti.wrapMode = TextureWrapMode.Repeat;
        }

        private static Texture2D Tex(string dir, string file) =>
            string.IsNullOrEmpty(file) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + file);

        private static Material PropMaterial(string dir, string slug, MatRec r)
        {
            string path = dir + "/" + slug + "_" + r.name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool create = mat == null;
            if (create)
            {
                mat = new Material(Shader.Find(RuntimeMaterials.LitShaderName));
            }

            mat.name = slug + "_" + r.name;
            Fill(mat, Tex(dir, r.@base), Tex(dir, r.normal), Tex(dir, r.metal_smooth), Tex(dir, r.occlusion), Vector2.one);
            var c = r.color != null && r.color.Length >= 4 ? new Color(r.color[0], r.color[1], r.color[2], r.color[3]) : Color.white;
            mat.SetColor("_BaseColor", c);
            if (string.IsNullOrEmpty(r.metal_smooth))
            {
                mat.SetFloat("_Metallic", r.metallic);
                mat.SetFloat("_Smoothness", r.smoothness);
            }

            if (r.blend)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", 5f);
                mat.SetFloat("_DstBlend", 10f);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = 3000;
            }

            mat.SetFloat("_Cull", r.double_sided ? 0f : 2f);
            if (create)
            {
                AssetDatabase.CreateAsset(mat, path);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material SurfaceMaterial(string dir, SurfaceRec s)
        {
            string path = dir + "/" + s.slug + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool create = mat == null;
            if (create)
            {
                mat = new Material(Shader.Find(RuntimeMaterials.LitShaderName));
            }

            mat.name = s.slug;
            float t = s.tiling > 0f ? s.tiling : 1f;
            Fill(mat, Tex(dir, s.@base), Tex(dir, s.normal), Tex(dir, s.metal_smooth), Tex(dir, s.occlusion), new Vector2(t, t));
            if (create)
            {
                AssetDatabase.CreateAsset(mat, path);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void Fill(Material mat, Texture2D baseMap, Texture2D normal, Texture2D ms, Texture2D ao, Vector2 tiling)
        {
            mat.shader = Shader.Find(RuntimeMaterials.LitShaderName);
            mat.enableInstancing = true;
            mat.SetTexture("_BaseMap", baseMap);
            mat.SetTextureScale("_BaseMap", tiling);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BumpMap", normal);
            mat.SetTextureScale("_BumpMap", tiling);
            mat.SetFloat("_BumpScale", 1f);
            Keyword(mat, "_NORMALMAP", normal != null);
            mat.SetTexture("_MetallicGlossMap", ms);
            mat.SetTextureScale("_MetallicGlossMap", tiling);
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            Keyword(mat, "_METALLICSPECGLOSSMAP", ms != null);
            mat.SetTexture("_OcclusionMap", ao);
            mat.SetTextureScale("_OcclusionMap", tiling);
            mat.SetFloat("_OcclusionStrength", 1f);
            Keyword(mat, "_OCCLUSIONMAP", ao != null);
            mat.SetColor("_EmissionColor", Color.black);
            mat.DisableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            mat.SetFloat("_EnvironmentReflections", 1f);
            mat.SetFloat("_SpecularHighlights", 1f);
        }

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

