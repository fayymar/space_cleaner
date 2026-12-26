using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// V2.3 (owner decision 22.12.2026): the approved ready-made ship hull (Cargo Spaceship, blaice) and furnace
    /// (SCIFI GENERATOR, LordCinn), both CC BY 4.0, from the external overlay. Purely visual plus a collider that follows the
    /// visible hull: the game's layout, interactions and rules stay exactly as they were.
    /// </summary>
    public static class V23ShipArt
    {
        /// <summary>The bulkhead at the inner end of the airlock corridor, drawn only from outside.</summary>
        public const string InnerDoorName = "V23AirlockInnerDoor";

        public const string FurnaceRole = "v23:furnace";
        public const string HullColliderName = "HullColliderV23";

        /// <summary>An overlay entry as a model with LODs (LOD0 = the full model, as delivered).</summary>
        public static GameObject Model(Transform parent, ExternalArtOverlay.Entry e, string name, Vector3 pos, Quaternion rot, float lod0ScreenHeight = 0.18f)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            var v = e.variants[0];
            var lods = new List<LOD>();
            for (int i = 0; i < v.lods.Length; i++)
            {
                var child = new GameObject("LOD" + i);
                child.layer = go.layer;
                child.transform.SetParent(go.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = v.lods[i];
                var r = child.AddComponent<MeshRenderer>();
                r.sharedMaterials = v.materials;
                r.shadowCastingMode = ShadowCastingMode.On;
                float h = i == v.lods.Length - 1 ? 0.003f : lod0ScreenHeight / Mathf.Pow(3f, i);
                lods.Add(new LOD(h, new Renderer[] { r }));
            }

            if (lods.Count > 1)
            {
                go.AddComponent<LODGroup>().SetLODs(lods.ToArray());
            }

            return go;
        }

        /// <summary>
        /// A static collider that follows the visible hull: the hull's lowest LOD with every triangle that reaches into the
        /// interior volumes (hall, corridor; ship-local) removed, so the outside is solid and the inside stays walkable. The
        /// prototype's box colliders of the old exterior are switched off (they no longer match what is seen).
        /// </summary>
        public static MeshCollider AddCarvedHullCollider(Transform ship, GameObject hull, ExternalArtOverlay.Entry e, IList<Bounds> interior, float pad = 0.6f)
        {
            if (ship == null || hull == null || e == null || e.variants.Length == 0 || e.variants[0].lods.Length == 0)
            {
                return null;
            }

            var src = e.variants[0].lods[e.variants[0].lods.Length - 1];
            if (src == null || !src.isReadable)
            {
                return null;
            }

            var mesh = Carve(src, hull.transform, ship, interior, pad, out int removed);
            var go = new GameObject(HullColliderName);
            go.layer = hull.layer;
            go.transform.SetParent(hull.transform, false);
            var mc = go.AddComponent<MeshCollider>();
            mc.convex = false;
            mc.sharedMesh = mesh;
            var old = ship.Find("Exterior");
            if (old != null)
            {
                foreach (var c in old.GetComponentsInChildren<Collider>(true))
                {
                    c.enabled = false;
                }
            }

            Debug.Log("[V23] hull collider: " + mesh.triangles.Length / 3 + " triangles (" + removed + " removed inside the interior)");
            return mc;
        }

        /// <summary>
        /// The hall (its art, walls, crates, terminal) is drawn only while the camera is inside the ship; from outside the hull
        /// alone is seen. A closed door at the inner end of the airlock corridor (outside-only) keeps the view from the airlock
        /// from looking into the hull; inside the corridor the door is gone and the hall shows. The airlock corridor itself
        /// sticks out of the cargo door and is always drawn.
        /// </summary>
        public static void InteriorOnlyFromInside(Transform ship, Transform artRoot, GameObject hull, ExternalArtOverlay.Entry e)
        {
            var culling = ship.GetComponent<ExteriorCulling>();
            if (culling == null)
            {
                return;
            }

            var interior = new List<Renderer>();
            var hall = ship.Find("Hall");
            if (hall != null)
            {
                interior.AddRange(hall.GetComponentsInChildren<Renderer>(true));
            }

            foreach (Transform c in artRoot)
            {
                if (c.gameObject != hull)
                {
                    interior.AddRange(c.GetComponentsInChildren<Renderer>(true)); // hall art, terminal art
                }
            }

            var door = GameObject.CreatePrimitive(PrimitiveType.Cube);
            door.name = InnerDoorName;
            PrototypeWorldBuilder.RemoveCollider(door); // also safe in edit mode (the scene generator builds the ship there)
            door.transform.SetParent(ship, false);
            door.transform.localPosition = new Vector3(0f, PrototypeWorldBuilder.CorridorHeight * 0.5f, -0.12f);
            door.transform.localScale = new Vector3(PrototypeWorldBuilder.CorridorHalfWidth * 2f, PrototypeWorldBuilder.CorridorHeight, 0.08f);
            var mats = e.variants[0].materials;
            var dr = door.GetComponent<Renderer>();
            if (mats.Length > 0 && mats[0] != null)
            {
                dr.sharedMaterial = mats[0];
            }

            culling.SetInteriorOnly(interior, new[] { dr });
        }

        /// <summary>Destroy at runtime, DestroyImmediate in edit mode (the scene generator builds the V2 world in the editor).</summary>
        public static void SafeDestroy(Object o)
        {
            if (o == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(o);
            }
            else
            {
                Object.DestroyImmediate(o);
            }
        }

        /// <summary>True when the hall is dressed with the approved interior kit (Space Colony Modular Kit Bash, R-LAB).</summary>
        public static bool KitInterior
        {
            get
            {
                var e = ArtDressing.ExternalEntry("ship:interior");
                return e != null && e.label != null && e.label.StartsWith("Ship_Interior_V23", System.StringComparison.Ordinal);
            }
        }

        /// <summary>Kit ceiling height (the kit's own wall height); the hall's play volume stays 6 m high.</summary>
        public const float KitCeiling = 4.28f;

        /// <summary>
        /// With the kit interior: the hall lights hang under the kit ceiling (warm work light at the terminal, cool light over
        /// the walkway), the corridor gets two lamps, and the prototype corridor boxes are hidden (the kit dresses it).
        /// Layout, volumes and colliders are untouched.
        /// </summary>
        public static void AdaptInterior(Transform ship)
        {
            if (ship == null || !KitInterior)
            {
                return;
            }

            var hall = ship.Find("Hall");
            if (hall != null)
            {
                float hl = ShipLayout.Of(ship).Length;
                foreach (var l in hall.GetComponentsInChildren<Light>(true))
                {
                    if (l.type == LightType.Point && l.name.StartsWith("HallLight", System.StringComparison.Ordinal))
                    {
                        var p = l.transform.localPosition;
                        l.transform.localPosition = new Vector3(p.x, KitCeiling - 0.45f, p.z);
                        l.range = 11f;
                        l.intensity = 2.2f;
                        l.color = p.z > hl * 0.5f ? new Color(1f, 0.86f, 0.68f) : new Color(0.82f, 0.9f, 1f);
                    }
                }

                AddLamp(hall, "KitTerminalLight", new Vector3(0f, 3.4f, hl - 2.5f), new Color(1f, 0.8f, 0.55f), 2.6f, 8f);
                AddLamp(hall, "KitWindowLight", new Vector3(0f, 3.4f, 2.0f), new Color(0.7f, 0.85f, 1f), 1.6f, 9f);
            }

            var corridor = ship.Find("Corridor");
            if (corridor != null)
            {
                foreach (var r in corridor.GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = false;
                }

                AddLamp(corridor, "KitCorridorLampA", new Vector3(0f, 2.6f, -2.5f), new Color(0.85f, 0.92f, 1f), 1.4f, 5f);
                AddLamp(corridor, "KitCorridorLampB", new Vector3(0f, 2.6f, -6.0f), new Color(1f, 0.55f, 0.25f), 1.2f, 5f);
            }
        }

        private static void AddLamp(Transform parent, string name, Vector3 local, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        /// <summary>The mesh without the triangles whose bounds touch an interior volume (padded); pure geometry, for tests too.</summary>
        public static Mesh Carve(Mesh src, Transform meshSpace, Transform volumeSpace, IList<Bounds> interior, float pad, out int removed)
        {
            var verts = src.vertices;
            var tris = src.triangles;
            var keep = new List<int>(tris.Length);
            removed = 0;
            var local = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                local[i] = volumeSpace.InverseTransformPoint(meshSpace.TransformPoint(verts[i]));
            }

            var padded = new List<Bounds>();
            foreach (var b in interior)
            {
                var p = b;
                p.Expand(pad * 2f);
                padded.Add(p);
            }

            for (int t = 0; t < tris.Length; t += 3)
            {
                var tb = new Bounds(local[tris[t]], Vector3.zero);
                tb.Encapsulate(local[tris[t + 1]]);
                tb.Encapsulate(local[tris[t + 2]]);
                bool inside = false;
                foreach (var b in padded)
                {
                    if (b.Intersects(tb))
                    {
                        inside = true;
                        break;
                    }
                }

                if (inside)
                {
                    removed++;
                    continue;
                }

                keep.Add(tris[t]);
                keep.Add(tris[t + 1]);
                keep.Add(tris[t + 2]);
            }

            var m = new Mesh { name = src.name + "_Carved", indexFormat = verts.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.vertices = verts;
            m.triangles = keep.ToArray();
            m.RecalculateBounds();
            return m;
        }
    }
}
