using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SpaceCleaner.ReferenceKit.Editor
{
    /// <summary>
    /// M15 asset-pack intake (Space Cleaner, not part of the owner's kit): prepares the kit with its own importer,
    /// builds a separate QA scene (never added to the build settings) with every kit model laid out by category next to
    /// the existing Asset Factory counterparts, renders art-review screenshots and writes a technical report
    /// (triangles, bounds vs the manifest, normals/UVs, unmapped materials, import log). It never touches game scenes,
    /// prefabs or runtime systems. Batch: -executeMethod SpaceCleaner.ReferenceKit.Editor.ReferenceKitQa.RunBatch
    /// -sc-out &lt;folder&gt;
    /// </summary>
    public static class ReferenceKitQa
    {
        private const string Root = "Assets/SpaceCleanerReferenceKit";
        private const string ScenePath = Root + "/QA/ReferenceKit_QA.unity";
        private static readonly CultureInfo C = CultureInfo.InvariantCulture;

        private static readonly (string category, string[] existing)[] Rows =
        {
            ("Capsule", new[] { "Vessels/Capsule_Exterior", "Vessels/Capsule_Interior", "Vessels/Capsule_Console", "Vessels/Capsule_HatchDoor", "Vessels/Capsule_Incinerator", "Vessels/Capsule_Seat" }),
            ("Mothership", new[] { "Vessels/Ship_Exterior", "Vessels/Ship_Interior", "Vessels/Ship_HoloTable", "Vessels/Ship_Terminal", "Vessels/Ship_Lab" }),
            ("Processing", new[] { "Stations/Station_Recycler", "Stations/Station_RecyclerRing", "Equipment/Equip_Compactor" }),
            ("InteriorKit", new string[0]),
            ("Exploration", new[] { "Wrecks/Wreck_FuelTank", "Wrecks/Wreck_RocketStage", "Wrecks/Wreck_Satellite", "Decor/Decor_StationModule" }),
            ("Endgame", new[] { "Vessels/Vessel_Salvage", "Equipment/Equip_MagBeacon" }),
            ("Components", new[] { "Components/Component_EnergyCore", "Components/Component_Gyroscope", "Components/Component_MagneticCoil", "Components/Component_QuantumModule" }),
            ("Props", new string[0]),
        };

        [MenuItem("Tools/Space Cleaner Reference Kit/Build QA Scene and Screenshots")]
        public static void RunMenu() => Run(Path.Combine(Directory.GetCurrentDirectory(), "docs", "art", "screenshots", "refkit"));

        public static void RunBatch()
        {
            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "docs", "art", "screenshots", "refkit");
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-sc-out")
                {
                    outDir = args[i + 1];
                }
            }

            int code = 0;
            try
            {
                code = Run(outDir) ? 0 : 1;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 2;
            }

            EditorApplication.Exit(code);
        }

        private static bool Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var log = new List<string>();
            int errors = 0, warnings = 0;
            Application.LogCallback hook = (msg, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                {
                    errors++;
                    log.Add("ERROR " + msg);
                }
                else if (type == LogType.Warning)
                {
                    warnings++;
                    log.Add("WARN " + msg);
                }
            };
            Application.logMessageReceived += hook;
            try
            {
                ReferenceKitImporter.Prepare();
            }
            finally
            {
                Application.logMessageReceived -= hook;
            }

            var report = new StringBuilder();
            report.AppendLine("# Reference Kit import — machine report");
            report.AppendLine();
            report.AppendLine($"Prepare(): {errors} errors, {warnings} warnings during the kit's own importer.");
            foreach (string l in log.Take(60))
            {
                report.AppendLine("- " + l.Replace('\n', ' '));
            }

            var manifest = LoadManifest(Path.Combine(Directory.GetCurrentDirectory(), Root, "..", "..", "docs", "art", "refkit_asset_manifest.json"));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildEnvironment();
            report.AppendLine();
            report.AppendLine("| Category | Model | Tris | Submeshes | Size, m (x×y×z) | Manifest size | Normals | UV | Unmapped slots |");
            report.AppendLine("|---|---|---|---|---|---|---|---|---|");
            float z = 0f;
            var groups = new List<(string name, GameObject row, Bounds kit, Bounds existing)>();
            int models = 0, badModels = 0;
            foreach (var (category, existing) in Rows)
            {
                var row = new GameObject("Row_" + category);
                float x = 0f;
                float depth = 2f;
                var prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { Root + "/Generated/Prefabs" })
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => File.Exists(Path.Combine(Root, "Models", category, Path.GetFileNameWithoutExtension(p) + ".obj")))
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .ToList();
                foreach (string path in prefabs)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    go.transform.SetParent(row.transform, false);
                    var b = Measure(go, out int tris, out int subs, out bool normals, out bool uv, out int unmapped);
                    models++;
                    string id = Path.GetFileNameWithoutExtension(path);
                    string ms = manifest.TryGetValue(id, out string sz) ? sz : "—";
                    if (!normals || !uv || unmapped > 0 || tris == 0)
                    {
                        badModels++;
                    }

                    report.AppendLine($"| {category} | {id} | {tris} | {subs} | {b.size.x.ToString("0.##", C)}×{b.size.y.ToString("0.##", C)}×{b.size.z.ToString("0.##", C)} | {ms} | {(normals ? "yes" : "NO")} | {(uv ? "yes" : "NO")} | {unmapped} |");
                    Place(go, ref x, z, b, id, new Color(0.22f, 0.87f, 0.92f));
                    depth = Mathf.Max(depth, b.size.z);
                }

                var kitBounds = Bounds(row);
                var existingRoot = new GameObject("Existing_" + category);
                existingRoot.transform.SetParent(row.transform, false);

                // the existing Asset Factory counterparts, in a second line behind (orange labels)
                float ex = 0f, ez = z + depth + 4f, edepth = 0f;
                foreach (string rel in existing)
                {
                    var fbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SpaceCleaner/Art/Models/" + rel + ".fbx");
                    if (fbx == null)
                    {
                        report.AppendLine($"| {category} | (existing) {rel} | missing | | | | | | |");
                        continue;
                    }

                    var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
                    go.transform.SetParent(existingRoot.transform, false);
                    var b = Measure(go, out _, out _, out _, out _, out _);
                    Place(go, ref ex, ez, b, "existing: " + Path.GetFileName(rel), new Color(0.96f, 0.47f, 0.13f));
                    edepth = Mathf.Max(edepth, b.size.z);
                }

                groups.Add((category, row, kitBounds, Bounds(existingRoot)));
                float rowSize = Mathf.Max(kitBounds.size.x, Bounds(existingRoot).size.x);
                z = (existing.Length > 0 ? ez + edepth : z + depth) + Mathf.Max(10f, rowSize * 0.35f);
            }

            report.AppendLine();
            report.AppendLine($"Models placed: {models}; with a problem (no normals/UVs, unmapped material, empty): {badModels}.");
            var sceneDir = Path.GetDirectoryName(ScenePath);
            Directory.CreateDirectory(sceneDir);
            EditorSceneManager.SaveScene(scene, ScenePath);
            bool inBuild = EditorBuildSettings.scenes.Any(s => s.path == ScenePath);
            report.AppendLine($"QA scene: {ScenePath}; in build settings: {inBuild}.");

            // screenshots: whole layout, then each category from a 3/4 view
            int shots = 0;
            // one category at a time (the others hidden), kit row and existing Asset Factory row framed separately
            int n = 1;
            foreach (var g in groups)
            {
                foreach (var other in groups)
                {
                    other.row.SetActive(other.row == g.row);
                }

                string stem = Path.Combine(outDir, $"refkit_{n:00}_{g.name.ToLowerInvariant()}");
                if (g.kit.size != Vector3.zero && Shot(stem + "_kit.png", g.kit, 1.0f))
                {
                    shots++;
                }

                if (g.existing.size != Vector3.zero && Shot(stem + "_existing.png", g.existing, 1.0f))
                {
                    shots++;
                }

                n++;
            }

            foreach (var g in groups)
            {
                g.row.SetActive(true);
            }

            EditorSceneManager.SaveScene(scene, ScenePath);

            report.AppendLine($"Screenshots written: {shots} → {outDir}");
            File.WriteAllText(Path.Combine(outDir, "refkit_import_report.md"), report.ToString());
            Debug.Log("[RefKitQA] models " + models + ", problems " + badModels + ", shots " + shots + ", prepare errors " + errors + ", warnings " + warnings);
            return true;
        }

        private static Dictionary<string, string> LoadManifest(string path)
        {
            var map = new Dictionary<string, string>();
            if (!File.Exists(path))
            {
                return map;
            }

            // tiny reader for {"id":"…", … "size_m":[x,y,z] …} entries; avoids a JSON dependency
            string text = File.ReadAllText(path);
            int i = 0;
            while ((i = text.IndexOf("\"id\"", i, StringComparison.Ordinal)) >= 0)
            {
                int a = text.IndexOf('"', text.IndexOf(':', i) + 1);
                int b = text.IndexOf('"', a + 1);
                string id = text.Substring(a + 1, b - a - 1);
                int s = text.IndexOf("\"size_m\"", b, StringComparison.Ordinal);
                int next = text.IndexOf("\"id\"", b, StringComparison.Ordinal);
                if (s > 0 && (next < 0 || s < next))
                {
                    int l = text.IndexOf('[', s), r = text.IndexOf(']', l);
                    map[id] = System.Text.RegularExpressions.Regex.Replace(text.Substring(l + 1, r - l - 1), @"\s+", string.Empty).Replace(",", "×");
                }

                i = b;
            }

            return map;
        }

        private static void BuildEnvironment()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.32f, 0.36f, 0.42f);
            RenderSettings.ambientEquatorColor = new Color(0.2f, 0.22f, 0.25f);
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.08f, 0.09f);
            var key = new GameObject("Key Light").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.6f;
            key.color = new Color(1f, 0.95f, 0.88f);
            key.shadows = LightShadows.Soft;
            key.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            var fill = new GameObject("Fill Light").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.45f;
            fill.color = new Color(0.55f, 0.75f, 1f);
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(20f, 150f, 0f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.localScale = new Vector3(60f, 1f, 60f);
            floor.transform.position = new Vector3(120f, -0.02f, 120f);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", new Color(0.1f, 0.11f, 0.13f));
            mat.SetFloat("_Smoothness", 0.2f);
            floor.GetComponent<Renderer>().sharedMaterial = mat;
            UnityEngine.Object.DestroyImmediate(floor.GetComponent<Collider>());
        }

        private static void Place(GameObject go, ref float x, float z, Bounds b, string label, Color color)
        {
            // sit on the floor, left edge at x
            var offset = new Vector3(x - b.min.x, -b.min.y, z - b.min.z);
            go.transform.position += offset;
            var t = new GameObject("Label " + label).AddComponent<TextMesh>();
            t.text = label;
            t.fontSize = 48;
            t.characterSize = Mathf.Clamp(b.size.x * 0.02f, 0.03f, 0.25f);
            t.anchor = TextAnchor.UpperCenter;
            t.color = color;
            t.transform.position = new Vector3(x + b.size.x * 0.5f, 0.02f, z - 0.4f);
            t.transform.rotation = Quaternion.Euler(70f, 0f, 0f);
            t.transform.SetParent(go.transform.parent, true);
            x += b.size.x + Mathf.Max(1.5f, b.size.x * 0.25f);
        }

        private static Bounds Measure(GameObject go, out int tris, out int subs, out bool normals, out bool uv, out int unmapped)
        {
            tris = 0;
            subs = 0;
            normals = true;
            uv = true;
            unmapped = 0;
            foreach (var f in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = f.sharedMesh;
                if (m == null)
                {
                    continue;
                }

                for (int s = 0; s < m.subMeshCount; s++)
                {
                    tris += (int)(m.GetIndexCount(s) / 3);
                }

                subs += m.subMeshCount;
                normals &= m.normals != null && m.normals.Length == m.vertexCount;
                uv &= m.uv != null && m.uv.Length == m.vertexCount;
            }

            // a kit model is mapped when every slot uses one of the kit's generated URP materials
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var mat in r.sharedMaterials)
                {
                    if (mat == null || !AssetDatabase.GetAssetPath(mat).StartsWith(Root + "/Generated/Materials", StringComparison.Ordinal))
                    {
                        unmapped++;
                    }
                }
            }

            return Bounds(go);
        }

        private static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0)
            {
                return new Bounds(go.transform.position, Vector3.zero);
            }

            var b = rs[0].bounds;
            foreach (var r in rs)
            {
                b.Encapsulate(r.bounds);
            }

            return b;
        }

        private static bool Shot(string file, Bounds b, float margin)
        {
            var camGo = new GameObject("QA Camera");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.035f, 0.045f, 0.06f);
                cam.fieldOfView = 35f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 5000f;
                var dir = Quaternion.Euler(28f, -32f, 0f) * Vector3.forward;
                float radius = Mathf.Max(0.5f, b.extents.magnitude) * margin;
                float dist = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.62f;
                cam.transform.position = b.center - dir * dist;
                cam.transform.rotation = Quaternion.LookRotation(dir);
                const int w = 1920, h = 1080;
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(file, tex.EncodeToPNG());
                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(tex);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[RefKitQA] screenshot failed: " + file + " — " + e.Message);
                return false;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(camGo);
            }
        }
    }
}
