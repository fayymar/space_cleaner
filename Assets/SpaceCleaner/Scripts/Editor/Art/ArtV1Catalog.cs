using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.EditorTools.Art
{
    /// <summary>
    /// Art Delivery V1 QA: renders real Unity contact sheets of (a) the candidate prefabs of the delivered pack
    /// (Assets/SpaceCleanerArtV1, local staging, git-ignored) and (b) the art the game uses today (ArtLibrary),
    /// under the same neutral studio light, so the "keep the existing model if it is better" decisions are made on
    /// Unity renders, not on Blender previews. Also writes a CSV with triangle counts and pink-material checks.
    /// Read-only for the game: it never edits the library, scenes or prefabs of the game.
    ///
    /// <c>Unity -batchmode -projectPath . -executeMethod SpaceCleaner.EditorTools.Art.ArtV1Catalog.Run -sc-out &lt;dir&gt; [-sc-prepare]</c>
    /// (no -nographics: it renders.)
    /// </summary>
    public static class ArtV1Catalog
    {
        private const string CandidateRoot = "Assets/SpaceCleanerArtV1/Generated/Prefabs";
        private const int Cell = 256;

        public static void Run()
        {
            int code = 0;
            try
            {
                string outDir = Arg("-sc-out") ?? "Temp/ArtV1Catalog";
                Directory.CreateDirectory(outDir);
                if (Environment.GetCommandLineArgs().Contains("-sc-prepare"))
                {
                    var t = Type.GetType("SpaceCleaner.ArtPack.Editor.ArtPackImporter, Assembly-CSharp-Editor");
                    if (t == null)
                    {
                        throw new InvalidOperationException("ArtPackImporter not compiled: copy Assets/SpaceCleanerArtV1 first");
                    }

                    t.GetMethod("Prepare").Invoke(null, null);
                }

                Debug.Log(Render(outDir));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }

            EditorApplication.Exit(code);
        }

        private static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
            {
                if (a[i] == name)
                {
                    return a[i + 1];
                }
            }

            return null;
        }

        private sealed class Item
        {
            public string Name;
            public Mesh[] Meshes;
            public Material[][] Materials;
            public Matrix4x4[] Locals;
        }

        public static string Render(string outDir)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sb = new StringBuilder("[ArtV1Catalog]\n");
            var csv = new StringBuilder("sheet,index,name,triangles,submeshes,materials,pink\n");

            // candidates, one sheet per group
            if (AssetDatabase.IsValidFolder(CandidateRoot))
            {
                foreach (var dir in Directory.GetDirectories(CandidateRoot).OrderBy(s => s))
                {
                    string group = Path.GetFileName(dir);
                    var items = new List<Item>();
                    foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { dir.Replace('\\', '/') }).OrderBy(g => AssetDatabase.GUIDToAssetPath(g)))
                    {
                        var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                        var lod = go.GetComponent<LODGroup>();
                        var rs = lod != null ? lod.GetLODs()[0].renderers : go.GetComponentsInChildren<Renderer>();
                        items.Add(FromRenderers(go.name, go.transform, rs));
                    }

                    Sheet(outDir, "candidate_" + group, items, csv, sb);
                }
            }
            else
            {
                sb.AppendLine("  no candidate prefabs (run with -sc-prepare)");
            }

            // the game's current art, grouped by role prefix
            var lib = AssetDatabase.LoadAssetAtPath<ArtLibrary>(ArtLibraryBuilder.LibraryPath);
            if (lib != null)
            {
                foreach (var g in lib.Families.Where(f => f?.Variants != null && f.Variants.Length > 0)
                             .GroupBy(f => Prefix(f.Role)).OrderBy(g => g.Key))
                {
                    var items = new List<Item>();
                    foreach (var f in g)
                    {
                        var m = f.Variants[0].Lod(0);
                        if (m != null)
                        {
                            items.Add(new Item { Name = f.Name, Meshes = new[] { m }, Materials = new[] { lib.MaterialsFor(m) }, Locals = new[] { Matrix4x4.identity } });
                        }
                    }

                    Sheet(outDir, "current_" + g.Key, items, csv, sb);
                }
            }

            File.WriteAllText(Path.Combine(outDir, "catalog.csv"), csv.ToString());
            return sb.ToString();
        }

        private static string Prefix(string role)
        {
            int i = role.IndexOf(':');
            string p = i < 0 ? role : role.Substring(0, i);
            return p == "debrisv" ? "debris" : p;
        }

        private static Item FromRenderers(string name, Transform root, Renderer[] rs)
        {
            var meshes = new List<Mesh>();
            var mats = new List<Material[]>();
            var locals = new List<Matrix4x4>();
            foreach (var r in rs)
            {
                var mf = r != null ? r.GetComponent<MeshFilter>() : null;
                if (mf == null || mf.sharedMesh == null)
                {
                    continue;
                }

                meshes.Add(mf.sharedMesh);
                mats.Add(r.sharedMaterials);
                locals.Add(root.worldToLocalMatrix * r.transform.localToWorldMatrix);
            }

            return new Item { Name = name, Meshes = meshes.ToArray(), Materials = mats.ToArray(), Locals = locals.ToArray() };
        }

        private static void Sheet(string outDir, string sheet, List<Item> items, StringBuilder csv, StringBuilder sb)
        {
            if (items.Count == 0)
            {
                return;
            }

            int cols = Mathf.Min(8, items.Count);
            int rows = (items.Count + cols - 1) / cols;
            var tex = new Texture2D(cols * Cell, rows * Cell, TextureFormat.RGB24, false);
            var rt = new RenderTexture(Cell, Cell, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var camGo = new GameObject("CatalogCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.078f, 0.094f, 0.13f);
            cam.fieldOfView = 30f;
            cam.targetTexture = rt;
            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.4f;
            key.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.45f;
            fill.color = new Color(0.7f, 0.8f, 1f);
            fill.transform.rotation = Quaternion.Euler(-20f, 150f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.34f, 0.38f);

            var list = new StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var holder = new GameObject(it.Name);
                var b = new Bounds();
                bool first = true;
                int tris = 0, subs = 0, pink = 0;
                var matNames = new HashSet<string>();
                for (int k = 0; k < it.Meshes.Length; k++)
                {
                    var child = new GameObject("m" + k);
                    child.transform.SetParent(holder.transform, false);
                    var mtx = it.Locals[k];
                    child.transform.localPosition = mtx.GetColumn(3);
                    child.transform.localRotation = mtx.rotation;
                    child.transform.localScale = mtx.lossyScale;
                    child.AddComponent<MeshFilter>().sharedMesh = it.Meshes[k];
                    var mr = child.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = it.Materials[k];
                    foreach (var m in it.Materials[k])
                    {
                        if (m == null || m.shader == null || !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader")
                        {
                            pink++;
                        }
                        else
                        {
                            matNames.Add(m.name);
                        }
                    }

                    subs += it.Meshes[k].subMeshCount;
                    for (int s = 0; s < it.Meshes[k].subMeshCount; s++)
                    {
                        tris += (int)it.Meshes[k].GetIndexCount(s) / 3;
                    }

                    if (first)
                    {
                        b = mr.bounds;
                        first = false;
                    }
                    else
                    {
                        b.Encapsulate(mr.bounds);
                    }
                }

                float radius = Mathf.Max(0.01f, b.extents.magnitude);
                var dirv = new Vector3(0.75f, 0.55f, -1f).normalized;
                cam.transform.position = b.center + dirv * (radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f);
                cam.transform.LookAt(b.center);
                cam.nearClipPlane = radius * 0.05f;
                cam.farClipPlane = radius * 10f;
                cam.Render();
                RenderTexture.active = rt;
                int cx = (i % cols) * Cell;
                int cy = (rows - 1 - i / cols) * Cell;
                tex.ReadPixels(new Rect(0, 0, Cell, Cell), cx, cy);
                RenderTexture.active = null;
                UnityEngine.Object.DestroyImmediate(holder);

                csv.AppendLine(string.Join(",", sheet, i, it.Name, tris, subs, "\"" + string.Join(";", matNames) + "\"", pink));
                list.AppendLine(i + ": " + it.Name + " (" + tris + " tris" + (pink > 0 ? ", PINK " + pink : "") + ", " + b.size.x.ToString("0.00") + "x" + b.size.y.ToString("0.00") + "x" + b.size.z.ToString("0.00") + " m)");
            }

            tex.Apply();
            File.WriteAllBytes(Path.Combine(outDir, sheet + ".png"), tex.EncodeToPNG());
            File.WriteAllText(Path.Combine(outDir, sheet + ".txt"), list.ToString());
            sb.AppendLine("  " + sheet + ": " + items.Count + " items");
            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(key.gameObject);
            UnityEngine.Object.DestroyImmediate(fill.gameObject);
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
