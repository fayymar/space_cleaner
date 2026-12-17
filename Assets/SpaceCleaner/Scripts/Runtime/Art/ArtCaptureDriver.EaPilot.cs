using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// External Assets First, wave A pilot (-sc-scenario eapilot): every prepared third-party model next to the current
    /// model it would replace (same lights, same camera distance rule, same scale), a PBR material board, a row in the
    /// real working sector beside the capsule, and the frame cost of that row. Visual evidence only: the pilot objects
    /// exist only inside this scenario and are removed afterwards.
    /// </summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator EaPilot(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            yield return Frames(60);
            string report = System.IO.Path.Combine(_dir, "eapilot_report.txt");
            var set = ExternalPilotSet.Load();
            var art = ArtLibrary.Active;
            if (set == null || art == null)
            {
                System.IO.File.AppendAllText(report, "[EaPilot] " + tag + " pilot set missing: " + (set == null) + ", art library missing: " + (art == null) + System.Environment.NewLine);
                yield break;
            }

            var cap = root.Capsule.transform;
            var studio = new GameObject("EaStudio").transform;
            studio.position = cap.position + new Vector3(0f, 600f, 0f);

            // matte backdrop so silhouettes and PBR read the same for old and new
            var back = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyCollider(back);
            back.name = "EaBackdrop";
            back.transform.SetParent(studio, false);
            back.transform.localPosition = new Vector3(0f, 0f, 30f);
            back.transform.localScale = new Vector3(240f, 120f, 0.5f);
            var backMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.20f, 0.21f, 0.23f) };
            backMat.SetFloat("_Smoothness", 0.05f);
            back.GetComponent<Renderer>().sharedMaterial = backMat;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyCollider(ground);
            ground.name = "EaFloor";
            ground.transform.SetParent(studio, false);
            ground.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            ground.transform.localScale = new Vector3(240f, 0.1f, 120f);
            ground.GetComponent<Renderer>().sharedMaterial = backMat;

            int pair = 0;
            long newTris = 0, oldTris = 0;
            foreach (var e in set.entries)
            {
                pair++;
                var holder = new GameObject("pair_" + e.slug).transform;
                holder.SetParent(studio, false);
                // props/NASA debris stand on the floor; every pair is centred, old on the left, new on the right
                GameObject oldGo = null;
                var oldFamily = string.IsNullOrEmpty(e.oldRole) ? null : art.Find(e.oldRole);
                if (oldFamily != null)
                {
                    oldGo = ArtDressing.AddModel(holder, art, e.oldRole, Vector3.zero, Quaternion.Euler(0f, 32f, 0f), false);
                }

                var newGo = Object.Instantiate(e.prefab, holder);
                newGo.transform.localRotation = Quaternion.Euler(0f, 32f, 0f);

                Bounds ob = oldGo != null ? Measure(oldGo) : new Bounds(Vector3.zero, Vector3.zero);
                Bounds nb = Measure(newGo);
                float gap = 0.25f * Mathf.Max(nb.size.x, nb.size.z, ob.size.x, ob.size.z, 0.2f);
                float oldHalf = oldGo != null ? Mathf.Max(ob.extents.x, ob.extents.z) : 0f;
                float newHalf = Mathf.Max(nb.extents.x, nb.extents.z);
                float totalW = (oldGo != null ? oldHalf * 2f + gap : 0f) + newHalf * 2f;
                float x0 = -totalW * 0.5f;
                if (oldGo != null)
                {
                    PlaceOnFloor(oldGo, new Vector3(x0 + oldHalf, 0f, 0f), 0f);
                    x0 += oldHalf * 2f + gap;
                }

                PlaceOnFloor(newGo, new Vector3(x0 + newHalf, 0f, 0f), 0f);
                int tn = CountTris(newGo), to = oldGo != null ? CountTris(oldGo) : 0;
                newTris += tn;
                oldTris += to;
                System.IO.File.AppendAllText(report, "[EaPilot] " + tag + " " + e.id + " " + e.slug + " new tris " + tn + " size " + nb.size.ToString("F2") +
                                                     " | old " + (oldGo != null ? e.oldRole + " tris " + to + " size " + ob.size.ToString("F2") : "none") + System.Environment.NewLine);

                float height = Mathf.Max(nb.size.y, ob.size.y, 0.05f);
                float width = Mathf.Max(totalW, 0.1f);
                var cam = Camera.main;
                float vfov = (cam != null ? cam.fieldOfView : 70f) * Mathf.Deg2Rad;
                float aspect = 16f / 9f;
                float hfov = 2f * Mathf.Atan(Mathf.Tan(vfov * 0.5f) * aspect);
                float dist = Mathf.Max(width * 0.5f / Mathf.Tan(hfov * 0.5f), height * 0.5f / Mathf.Tan(vfov * 0.5f)) * 1.35f + Mathf.Max(nb.extents.z, 0.05f);
                dist = Mathf.Max(dist, 0.5f);
                Vector3 center = holder.position + new Vector3(0f, height * 0.5f, 0f);
                LookFrom(root, center + new Vector3(0f, height * 0.08f, -dist), center);
                backMat.color = new Color(0.20f, 0.21f, 0.23f);
                yield return Frames(20);
                yield return Shot("ea_pair_" + pair.ToString("00") + "_" + e.slug + "_" + tag);
                holder.gameObject.SetActive(false);
            }

            // material board: new PBR sheets on spheres + the current atlas material for reference
            var board = new GameObject("board").transform;
            board.SetParent(studio, false);
            var shown = new List<string>();
            int k = 0;
            foreach (var m in set.materials)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                DestroyCollider(s);
                s.transform.SetParent(board, false);
                s.transform.localPosition = new Vector3(k * 1.15f, 0.55f, 0f);
                s.transform.localScale = Vector3.one * 1.0f;
                s.GetComponent<Renderer>().sharedMaterial = m.material;
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyCollider(c);
                c.transform.SetParent(board, false);
                c.transform.localPosition = new Vector3(k * 1.15f, 1.6f, 0f);
                c.transform.localRotation = Quaternion.Euler(20f, 35f, 0f);
                c.transform.localScale = Vector3.one * 0.9f;
                c.GetComponent<Renderer>().sharedMaterial = m.material;
                shown.Add(m.slug);
                k++;
            }

            var oldMat = art.MaterialsFor(art.MeshFor("debris:3", 0));
            var oldS = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            DestroyCollider(oldS);
            oldS.transform.SetParent(board, false);
            oldS.transform.localPosition = new Vector3(k * 1.15f, 0.55f, 0f);
            oldS.GetComponent<Renderer>().sharedMaterial = oldMat[0];
            var oldC = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyCollider(oldC);
            oldC.transform.SetParent(board, false);
            oldC.transform.localPosition = new Vector3(k * 1.15f, 1.6f, 0f);
            oldC.transform.localRotation = Quaternion.Euler(20f, 35f, 0f);
            oldC.transform.localScale = Vector3.one * 0.9f;
            oldC.GetComponent<Renderer>().sharedMaterial = oldMat[0];
            System.IO.File.AppendAllText(report, "[EaPilot] " + tag + " material board: " + string.Join(",", shown) + " + current atlas material (rightmost)" + System.Environment.NewLine);
            Vector3 bc = board.position + new Vector3(k * 1.15f * 0.5f, 1.1f, 0f);
            LookFrom(root, bc + new Vector3(0f, 0.2f, -(k + 1) * 1.15f * 0.62f - 1.2f), bc);
            yield return Frames(20);
            yield return Shot("ea_materials_" + tag);
            board.gameObject.SetActive(false);
            foreach (var h in studio.GetComponentsInChildren<Transform>(true))
            {
                if (h != null && h.name.StartsWith("pair_"))
                {
                    h.gameObject.SetActive(false);
                }
            }

            Object.Destroy(studio.gameObject);

            // working sector: a row of the new props beside the capsule (real debris field, game lights)
            var sector = new GameObject("EaSector").transform;
            Vector3 origin = cap.position + cap.forward * 9f + Vector3.up * 0.2f;
            sector.position = origin;
            int n = 0;
            float spread = 0f;
            var row = new List<GameObject>();
            foreach (var e in set.entries)
            {
                var g = Object.Instantiate(e.prefab, sector);
                var b = Measure(g);
                g.transform.position += cap.right * (spread + b.extents.x - (b.center.x - origin.x)) + Vector3.up * (origin.y - b.min.y);
                g.transform.rotation = Quaternion.Euler(0f, 30f + n * 17f, 0f);
                spread += b.size.x + 0.7f;
                row.Add(g);
                n++;
            }

            // centre the row on the capsule forward axis
            sector.position -= cap.right * (spread * 0.5f);
            Vector3 mid = origin + Vector3.up * 0.5f;
            Vector3 eye = mid + cap.forward * 9.5f + Vector3.up * 2.3f;
            LookFrom(root, eye, mid);
            yield return Frames(30);
            yield return Shot("ea_sector_row_" + tag);
            LookFrom(root, mid + cap.forward * 4.2f - cap.right * 2f + Vector3.up * 1.1f, mid - cap.right * 2f);
            yield return Frames(20);
            yield return Shot("ea_sector_close_" + tag);

            // frame cost: same view with the row shown vs hidden, uncapped, 3 rounds
            int vsync = QualitySettings.vSyncCount, target = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var off = new FrameSample();
            var on = new FrameSample();
            LookFrom(root, eye, mid);
            for (int round = 0; round < 3; round++)
            {
                sector.gameObject.SetActive(false);
                yield return Frames(30);
                yield return off.Collect(300);
                sector.gameObject.SetActive(true);
                yield return Frames(30);
                yield return on.Collect(300);
            }

            QualitySettings.vSyncCount = vsync;
            Application.targetFrameRate = target;
            string line = "[EaPilotPerf] " + tag + " sector row hidden " + off + " | shown (" + set.entries.Length + " props, " + newTris + " tris) " + on;
            Debug.Log(line);
            System.IO.File.AppendAllText(System.IO.Path.Combine(_dir, "eapilot_perf.txt"), line + System.Environment.NewLine);
            System.IO.File.AppendAllText(report, "[EaPilot] " + tag + " totals: new " + newTris + " tris, old counterparts " + oldTris + " tris" + System.Environment.NewLine);
            Object.Destroy(sector.gameObject);
        }

        private static void DestroyCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null)
            {
                Object.Destroy(c);
            }
        }

        private static Bounds Measure(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0)
            {
                return new Bounds(go.transform.position, Vector3.zero);
            }

            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++)
            {
                b.Encapsulate(rs[i].bounds);
            }

            return b;
        }

        /// <summary>Move so the bounds' centre x/z sits at <paramref name="local"/> (studio-local) and the lowest point on the floor.</summary>
        private static void PlaceOnFloor(GameObject go, Vector3 local, float floorY)
        {
            var parent = go.transform.parent;
            Bounds b = Measure(go);
            Vector3 world = parent.TransformPoint(local);
            go.transform.position += new Vector3(world.x - b.center.x, parent.position.y + floorY - b.min.y, world.z - b.center.z);
        }

        private static int CountTris(GameObject go)
        {
            int t = 0;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null)
                {
                    continue;
                }

                // an LOD group draws LOD0 near; count the first renderer of each group only when no LOD group
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                {
                    t += (int)(mf.sharedMesh.GetIndexCount(s) / 3);
                }
            }

            return t;
        }
    }
}


