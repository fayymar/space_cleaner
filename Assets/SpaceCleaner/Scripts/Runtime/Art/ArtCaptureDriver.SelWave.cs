using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Selected External Assets, acceptance frames (-sc-scenario selwa): for every family the <see cref="ExternalArtOverlay"/>
    /// replaces, ALL current variants (left) next to ALL new variants (right) under the game's lights and camera rules, then a
    /// context frame in the working sector beside the capsule. Real Unity frames of the build; the studio exists only in this
    /// scenario. The old art is read with the overlay switched off, so both sides are exactly what the game shows.
    /// </summary>
    public sealed partial class ArtCaptureDriver
    {
        private sealed class SelSide
        {
            public string Label;
            public Mesh Mesh;
            public Material[] Materials;
        }

        private IEnumerator SelWave(GameRoot root, string tag) => SelWave(root, tag, null);

        /// <param name="only">null = every overlay family; otherwise only the families whose registry id it accepts.</param>
        private IEnumerator SelWave(GameRoot root, string tag, System.Func<string, bool> only)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            yield return Frames(60);
            string report = System.IO.Path.Combine(_dir, "selwa_report.txt");
            var art = ArtLibrary.Active;
            var overlay = ExternalArtOverlay.Active;
            if (art == null || overlay == null || overlay.entries == null || overlay.entries.Length == 0)
            {
                System.IO.File.AppendAllText(report, "[SelWave] " + tag + " overlay missing (library " + (art != null) + ", overlay " + (overlay != null) + ")" + System.Environment.NewLine);
                yield break;
            }

            var cap = root.Capsule.transform;
            var studio = new GameObject("SelStudio").transform;
            studio.position = cap.position + new Vector3(0f, 600f, 0f);
            var backMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.20f, 0.21f, 0.23f) };
            backMat.SetFloat("_Smoothness", 0.05f);
            foreach (var (nm, pos, scl) in new[] { ("back", new Vector3(0f, 0f, 30f), new Vector3(240f, 120f, 0.5f)), ("floor", new Vector3(0f, -0.05f, 0f), new Vector3(240f, 0.1f, 120f)) })
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyCollider(g);
                g.name = "Sel" + nm;
                g.transform.SetParent(studio, false);
                g.transform.localPosition = pos;
                g.transform.localScale = scl;
                g.GetComponent<Renderer>().sharedMaterial = backMat;
            }

            var contextOld = new List<SelSide>();
            var contextNew = new List<SelSide>();
            int idx = 0;
            long oldTotal = 0, newTotal = 0;
            foreach (var e in overlay.entries)
            {
                if (only != null && !only(e.registryId ?? string.Empty))
                {
                    continue;
                }

                idx++;
                // OLD: switch the overlay off so the library answers with the Asset Factory art, keep mesh + material refs
                var olds = new List<SelSide>();
                ExternalArtOverlay.SetEnabled(false);
                int oldCount = art.VariantCount(e.role);
                for (int v = 0; v < oldCount; v++)
                {
                    var m = art.VariantMesh(e.role, v, 0);
                    if (m != null)
                    {
                        olds.Add(new SelSide { Label = "old V" + v, Mesh = m, Materials = art.MaterialsFor(m) });
                    }
                }

                ExternalArtOverlay.SetEnabled(true);
                var news = new List<SelSide>();
                for (int v = 0; v < e.variants.Length; v++)
                {
                    var vr = e.variants[v];
                    if (vr != null && vr.lods != null && vr.lods.Length > 0)
                    {
                        news.Add(new SelSide { Label = "new V" + v, Mesh = vr.lods[0], Materials = vr.materials });
                    }
                }

                var holder = new GameObject("fam_" + e.label).transform;
                holder.SetParent(studio, false);
                var (oldRow, oldHalf) = BuildRow(holder, olds, Vector3.right, "old");
                var (newRow, newHalf) = BuildRow(holder, news, Vector3.right, "new");
                float gap = 0.3f * Mathf.Max(oldHalf, newHalf, 0.15f);
                oldRow.position += Vector3.right * (-(newHalf + gap * 0.5f));
                newRow.position += Vector3.right * (oldHalf + gap * 0.5f);
                long to = CountRowTris(olds), tn = CountRowTris(news);
                oldTotal += to;
                newTotal += tn;
                var all = Measure(oldRow.gameObject);
                all.Encapsulate(Measure(newRow.gameObject));
                System.IO.File.AppendAllText(report, "[SelWave] " + tag + " " + e.registryId + " " + e.label + " <- " + e.sourceId + ": old " + olds.Count + " variants LOD0 tris " + to +
                                                     " | new " + news.Count + " variants LOD0 tris " + tn + " | both rows " + all.size.ToString("F2") + System.Environment.NewLine);
                float height = Mathf.Max(all.size.y, 0.05f);
                float width = Mathf.Max(all.size.x, 0.1f);
                var cam = Camera.main;
                float vfov = (cam != null ? cam.fieldOfView : 70f) * Mathf.Deg2Rad;
                float hfov = 2f * Mathf.Atan(Mathf.Tan(vfov * 0.5f) * (16f / 9f));
                float dist = Mathf.Max(width * 0.5f / Mathf.Tan(hfov * 0.5f), height * 0.5f / Mathf.Tan(vfov * 0.5f)) * 1.3f + Mathf.Max(all.extents.z, 0.05f);
                LookFrom(root, all.center + new Vector3(0f, height * 0.08f, -dist), all.center);
                yield return Frames(20);
                yield return Shot("sel_a_" + idx.ToString("00") + "_" + e.label + "_" + tag);
                holder.gameObject.SetActive(false);
                if (olds.Count > 0)
                {
                    contextOld.Add(olds[0]);
                }

                if (news.Count > 0)
                {
                    contextNew.Add(news[0]);
                }
            }

            System.IO.File.AppendAllText(report, "[SelWave] " + tag + " totals LOD0 tris: old " + oldTotal + ", new " + newTotal + System.Environment.NewLine);
            Object.Destroy(studio.gameObject);

            // context: both sets as one row each in the working sector beside the capsule (real game lights, the real field behind)
            var sector = new GameObject("SelSector").transform;
            Vector3 right = Vector3.ProjectOnPlane(cap.right, Vector3.up).normalized;
            Vector3 fwd = Vector3.ProjectOnPlane(cap.forward, Vector3.up).normalized;
            Vector3 origin = cap.position + fwd * 9f + Vector3.up * 0.4f;
            sector.position = origin;
            var (oRow, oHalf) = BuildRow(sector, contextOld, right, "ctx_old");
            var (nRow, nHalf) = BuildRow(sector, contextNew, right, "ctx_new");
            oRow.position += right * (-(nHalf + 0.5f));
            nRow.position += right * (oHalf + 0.5f);
            Vector3 mid = origin + Vector3.up * 0.6f;
            LookFrom(root, mid - fwd * 10.5f + Vector3.up * 1.6f, mid);
            yield return Frames(30);
            yield return Shot("sel_a_context_" + tag);
            LookFrom(root, mid - fwd * 5.0f + Vector3.up * 0.9f, mid);
            yield return Frames(20);
            yield return Shot("sel_a_context_close_" + tag);
            Object.Destroy(sector.gameObject);
        }

        /// <summary>Lay the items in a row along <paramref name="axis"/> centred on the parent, resting on its height; returns the row and its half length.</summary>
        private static (Transform root, float half) BuildRow(Transform parent, List<SelSide> items, Vector3 axis, string name)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            var gos = new List<GameObject>();
            var halves = new List<float>();
            float total = 0f;
            foreach (var it in items)
            {
                var go = new GameObject(it.Label);
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = it.Mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = it.Materials;
                // lay the longest edge along the row (debris tumbles in play; here every item is shown at its best angle, old and new alike)
                Vector3 sz = it.Mesh.bounds.size;
                Quaternion lie = sz.y >= sz.x && sz.y >= sz.z && sz.y > 1.25f * Mathf.Max(sz.x, sz.z) ? Quaternion.Euler(0f, 0f, 90f)
                    : sz.z >= sz.x && sz.z >= sz.y && sz.z > 1.25f * sz.x ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
                go.transform.rotation = Quaternion.Euler(0f, 22f, 0f) * lie;
                var b = Measure(go);
                float h = Mathf.Abs(axis.x) * b.extents.x + Mathf.Abs(axis.z) * b.extents.z;
                gos.Add(go);
                halves.Add(h);
                total += 2f * h;
            }

            float gap = items.Count > 1 ? 0.2f * total / items.Count : 0f;
            total += gap * Mathf.Max(0, items.Count - 1);
            float cursor = -total * 0.5f;
            for (int i = 0; i < gos.Count; i++)
            {
                var b = Measure(gos[i]);
                Vector3 target = parent.position + axis * (cursor + halves[i]);
                gos[i].transform.position += new Vector3(target.x - b.center.x, parent.position.y - b.min.y, target.z - b.center.z);
                cursor += 2f * halves[i] + gap;
            }

            return (root, total * 0.5f);
        }

        private static long CountRowTris(List<SelSide> items)
        {
            long t = 0;
            foreach (var it in items)
            {
                for (int s = 0; s < it.Mesh.subMeshCount; s++)
                {
                    t += it.Mesh.GetIndexCount(s) / 3;
                }
            }

            return t;
        }
    }
}
