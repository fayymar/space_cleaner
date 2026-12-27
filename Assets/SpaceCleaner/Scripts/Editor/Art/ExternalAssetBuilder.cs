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
            public string id, family, label, role, source_id, source_title, fbx;
            public bool hide_from_inside;
            public bool extra;
            public bool collider;
            public float dock_face_x, hull_side_x;
            public float ref_longest_m;
            public FamObject[] objects;
            public MatRec[] materials;
        }

        private static Dictionary<string, Mesh> LoadMeshes(string fbx)
        {
            var meshes = new Dictionary<string, Mesh>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbx))
            {
                if (o is Mesh m)
                {
                    meshes[m.name] = m;
                }
            }

            return meshes;
        }

        private static float Longest(Mesh m) => Mathf.Max(m.bounds.size.x, Mathf.Max(m.bounds.size.y, m.bounds.size.z));

        /// <summary>Hulls are fitted by hand to doors, docks and the hall (full pass C verdicts): never rescaled automatically.</summary>
        private static bool IsFittedHull(string role) => role != null && (role.Contains("exterior") || role.Contains("capsule") || role.Contains("stage"));

        /// <summary>Longest side of the current art for a role, with the overlay off (0 when the role has no model).</summary>
        private static float ReplacedFootprint(string role)
        {
            var lib = Resources.Load<ArtLibrary>(ArtLibrary.ResourcePath);
            if (lib == null || lib.Find(role) == null)
            {
                return 0f;
            }

            ExternalArtOverlay.SetEnabled(false);
            ArtLibrary.OverrideActive(lib);
            lib.InvalidateCache();
            var mesh = lib.VariantMesh(role, 0, 0);
            ExternalArtOverlay.SetEnabled(true);
            ArtLibrary.ResetActive();
            return mesh != null ? Longest(mesh) : 0f;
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
            var extras = new List<ExternalArtOverlay.Entry>();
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

                if (imp.globalScale != 1f)
                {
                    // V2.3: the V2.2 R6 attempt set the FBX scale factor, which only scales the imported root transform, never the
                    // mesh the overlay draws: it changed nothing. The size is fixed where the mesh is made (ea_family size_factor).
                    imp.globalScale = 1f;
                    imp.SaveAndReimport();
                }

                var meshes = LoadMeshes(fbx);
                var first = System.Array.Find(rec.objects, ob => ob.variant == 0 && ob.lod == 0) ?? (rec.objects.Length > 0 ? rec.objects[0] : null);
                if (!IsFittedHull(rec.role) && first != null && meshes.TryGetValue(first.name, out var lod0))
                {
                    float ratio = ReplacedFootprint(rec.role) / Mathf.Max(1e-6f, Longest(lod0));
                    if (ratio > 0f && Mathf.Abs(1f - ratio) > OverlayContract.FootprintTolerance)
                    {
                        log.AppendLine("SIZE " + rec.family + " (" + rec.role + "): longest side x" + ratio.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                       + " off the replaced model; fix it with size_factor in its wave spec (Tools/ExternalAssets)");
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

                (rec.extra ? extras : entries).Add(new ExternalArtOverlay.Entry
                {
                    registryId = rec.id, role = rec.role, sourceId = rec.source_id, label = string.IsNullOrEmpty(rec.label) ? rec.family : rec.label, variants = variants,
                    hideFromInside = rec.hide_from_inside, dockFaceX = rec.dock_face_x, hullSideX = rec.hull_side_x, collider = rec.collider,
                });
                log.AppendLine("overlay " + rec.family + " <- " + rec.source_id + ": " + variantCount + " variants, " + rec.objects.Length + " meshes");
            }

            overlay.entries = entries.ToArray();
            overlay.extras = extras.ToArray();
            overlay.hands = BuildHands(log);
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

        public const string HandsFolder = Root + "/Hands";

        [System.Serializable]
        private sealed class HandMatRec
        {
            public string name, @base, base_original, normal, metal_smooth, emission;
        }

        [System.Serializable]
        private sealed class HandsRec
        {
            public string source_id, fbx_right, fbx_left;
            public float[] flex_axes_right_flat;
            public float[] thumb_twist_axis_right;
            public HandMatRec material;
        }

        /// <summary>
        /// Ready-made first-person hands (Tools/ExternalAssets/ea_robohand.py -> Art/External/Hands/Hands.rig.json): two
        /// skinned FBX with the EvaHandRig bone names, one URP Lit material, and the flex axes measured on the model.
        /// </summary>
        private static ExternalArtOverlay.HandRigRec BuildHands(System.Text.StringBuilder log)
        {
            string json = HandsFolder + "/Hands.rig.json";
            if (!File.Exists(json))
            {
                return null;
            }

            var rec = JsonUtility.FromJson<HandsRec>(File.ReadAllText(json));
            var right = AssetDatabase.LoadAssetAtPath<GameObject>(HandsFolder + "/" + rec.fbx_right);
            var left = AssetDatabase.LoadAssetAtPath<GameObject>(HandsFolder + "/" + rec.fbx_left);
            if (right == null || left == null)
            {
                log.AppendLine("hands: MISSING FBX in " + HandsFolder);
                return null;
            }

            foreach (string t in new[] { rec.material.@base, rec.material.normal, rec.material.metal_smooth, rec.material.emission })
            {
                // first-person, centimetres from the camera: keep 2048 (ConfigureTexture caps overlay props at 1024)
                if (AssetImporter.GetAtPath(HandsFolder + "/" + t) is TextureImporter ti && ti.maxTextureSize != 2048)
                {
                    ti.maxTextureSize = 2048;
                    ti.SaveAndReimport();
                }
            }

            string matPath = HandsFolder + "/RoboHand.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            bool create = mat == null;
            if (create)
            {
                mat = new Material(Shader.Find(RuntimeMaterials.LitShaderName));
            }

            mat.name = "RoboHand";
            Fill(mat, Tex(HandsFolder, rec.material.@base), Tex(HandsFolder, rec.material.normal), Tex(HandsFolder, rec.material.metal_smooth), null, Vector2.one);
            var em = Tex(HandsFolder, rec.material.emission);
            if (em != null)
            {
                // the cyan strips of the pack glow faintly: Orbitex functional lighting
                mat.SetTexture("_EmissionMap", em);
                mat.SetColor("_EmissionColor", Color.white * 0.45f); // c1 in-game check: 1.6 bloomed the whole glove
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }

            if (create)
            {
                AssetDatabase.CreateAsset(mat, matPath);
            }

            EditorUtility.SetDirty(mat);
            var axes = new Vector3[0];
            if (rec.flex_axes_right_flat != null && rec.flex_axes_right_flat.Length == 15)
            {
                axes = new Vector3[5];
                for (int i = 0; i < 5; i++)
                {
                    axes[i] = new Vector3(rec.flex_axes_right_flat[i * 3], rec.flex_axes_right_flat[i * 3 + 1], rec.flex_axes_right_flat[i * 3 + 2]);
                }
            }

            var tw = rec.thumb_twist_axis_right != null && rec.thumb_twist_axis_right.Length == 3
                ? new Vector3(rec.thumb_twist_axis_right[0], rec.thumb_twist_axis_right[1], rec.thumb_twist_axis_right[2]) : Vector3.zero;
            log.AppendLine("hands <- " + rec.source_id + ": " + rec.fbx_right + ", " + rec.fbx_left + ", axes " + axes.Length);
            return new ExternalArtOverlay.HandRigRec
            {
                sourceId = rec.source_id, right = right, left = left, material = mat, flexAxesRight = axes, thumbTwistAxisRight = tw,
            };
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

