using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Builds the visuals of the large wrecks from the session's deterministic layout when the game
    /// starts: a body, the parts still attached, and a glowing attachment point per part. It keeps
    /// them in sync with the cut masks. The parts that are cut off are ordinary debris pieces owned
    /// by <see cref="DebrisField"/>; this class only hides the attached copy and plays the effect.
    /// The scene stores this component and shared assets, not the wrecks themselves.
    /// </summary>
    public sealed class WreckField : MonoBehaviour
    {
        /// <summary>Radius of the cutter target around an attachment point, metres.</summary>
        public const float PointTargetRadius = 0.45f;

        /// <summary>Size of the glowing marker, metres.</summary>
        public const float PointVisualSize = 0.32f;

        [SerializeField] private Mesh[] bodyMeshes = new Mesh[0];
        [SerializeField] private Material bodyMaterial;
        [SerializeField] private Material glowMaterial;
        [SerializeField] private Material sparkMaterial;
        [SerializeField] private DebrisField debrisField;

        private readonly List<WreckView> _views = new List<WreckView>();
        private ParticleSystem _sparks;

        private sealed class WreckView
        {
            public GameObject Root;
            public GameObject[] Parts;
            public WreckAttachmentPoint[] Points;
            public Transform[] PointVisuals;
        }

        public int Count => _views.Count;

        /// <summary>Wrecks not yet fallen apart.</summary>
        public int VisibleCount
        {
            get
            {
                int n = 0;
                foreach (var v in _views)
                {
                    if (v.Root != null && v.Root.activeSelf)
                    {
                        n++;
                    }
                }

                return n;
            }
        }

        public void Setup(Mesh[] bodies, Material body, Material glow, Material sparks, DebrisField field)
        {
            bodyMeshes = bodies ?? new Mesh[0];
            bodyMaterial = body;
            glowMaterial = glow;
            sparkMaterial = sparks;
            debrisField = field;
        }

        public Transform GetWreck(int wreckId) => wreckId >= 0 && wreckId < _views.Count ? _views[wreckId].Root.transform : null;

        /// <summary>A12: number of attachment points / parts of a wreck view.</summary>
        public int PartCount(int wreckId) => wreckId >= 0 && wreckId < _views.Count ? _views[wreckId].Parts.Length : 0;

        public WreckAttachmentPoint GetPoint(int wreckId, int point)
        {
            if (wreckId < 0 || wreckId >= _views.Count)
            {
                return null;
            }

            var points = _views[wreckId].Points;
            return point >= 0 && point < points.Length ? points[point] : null;
        }

        /// <summary>The attached copy of a part (null when the wreck has no such part).</summary>
        public GameObject GetAttachedPart(int wreckId, int point)
        {
            if (wreckId < 0 || wreckId >= _views.Count)
            {
                return null;
            }

            var parts = _views[wreckId].Parts;
            return point >= 0 && point < parts.Length ? parts[point] : null;
        }

        public void Spawn(GameSession session)
        {
            Clear();
            if (_sparks == null)
            {
                _sparks = EffectFactory.CreateSparks("WreckSparks", transform, sparkMaterial, new Color(1f, 0.75f, 0.3f));
            }

            _session = session;
            var wrecks = session.Wrecks;
            for (int w = 0; w < wrecks.Count; w++)
            {
                _views.Add(BuildWreck(session, wrecks[w]));
            }

            Refresh(session);
        }

        /// <summary>Shows exactly the parts and points that are still attached.</summary>
        public void Refresh(GameSession session)
        {
            for (int w = 0; w < _views.Count; w++)
            {
                var view = _views[w];
                view.Root.SetActive(!session.IsWreckDestroyed(w));
                for (int p = 0; p < view.Parts.Length; p++)
                {
                    bool attached = !session.IsPointCut(w, p);
                    view.Parts[p].SetActive(attached);
                    view.Points[p].gameObject.SetActive(attached);
                }
            }
        }

        /// <summary>A point was cut: hide the attached copy, sparks; if it was the last, the wreck falls apart.</summary>
        public void OnPartCut(WreckCutResult result)
        {
            if (result.WreckId < 0 || result.WreckId >= _views.Count)
            {
                return;
            }

            var view = _views[result.WreckId];
            if (result.PointIndex >= 0 && result.PointIndex < view.Parts.Length)
            {
                var point = view.Points[result.PointIndex];
                EffectFactory.Burst(_sparks, point.transform.position, ArtFx.Instance != null ? 0 : 45);
                if (ArtFx.Instance != null)
                {
                    // A7: the part breaks free - hot flash, ring and a spray of sparks outwards.
                    Vector3 pos = point.transform.position;
                    Vector3 outward = (pos - view.Root.transform.position).normalized;
                    ArtFx.Instance.Flash(pos, ArtFx.Orange, 1.2f, 0.25f);
                    ArtFx.Instance.Ring(pos, ArtFx.Amber, 1.4f, 0.4f);
                    ArtFx.Instance.Sparks(pos, outward, 45, ArtFx.Amber, 7f);
                }
                view.Parts[result.PointIndex].SetActive(false);
                point.gameObject.SetActive(false);
            }

            if (result.WreckDestroyed)
            {
                EffectFactory.Burst(_sparks, view.Root.transform.position, ArtFx.Instance != null ? 0 : 160);
                if (ArtFx.Instance != null)
                {
                    Vector3 c = view.Root.transform.position;
                    ArtFx.Instance.Flash(c, ArtFx.Orange, 4f, 0.4f);
                    ArtFx.Instance.Ring(c, ArtFx.Amber, 5f, 0.7f);
                    ArtFx.Instance.Sparks(c, Vector3.up, 120, ArtFx.Amber, 9f);
                    for (int i = 0; i < 14; i++)
                    {
                        ArtFx.Instance.Puff(c + Random.insideUnitSphere, Random.onUnitSphere * 1.5f, new Color(0.45f, 0.42f, 0.4f), 1.2f, 2f);
                    }
                }
                view.Root.SetActive(false);
            }
        }

        public void Clear()
        {
            foreach (var v in _views)
            {
                if (v.Root != null)
                {
                    Destroy(v.Root);
                }
            }

            _views.Clear();
        }

        private WreckView BuildWreck(GameSession session, WreckSpawn wreck)
        {
            var type = session.Balance.WreckTypes[wreck.TypeIndex];
            var root = new GameObject("Wreck_" + wreck.Id.ToString("D2") + "_" + type.Id);
            root.layer = gameObject.layer;
            var rt = root.transform;
            rt.SetParent(transform, false);
            rt.localPosition = wreck.Position.ToVector3();
            rt.localRotation = Quaternion.Euler(0f, wreck.YawDegrees, 0f);

            // Body: visual mesh plus a solid vertical capsule inside the ring of attachment points.
            var body = new GameObject("Body");
            body.layer = root.layer;
            body.transform.SetParent(rt, false);
            body.transform.localScale = Vector3.one * type.Radius;
            var art = ArtLibrary.Active;
            var artBody = art != null ? art.MeshFor(ArtLibrary.WreckBodyRole(wreck.TypeIndex), wreck.Id) : null;
            if (artBody != null)
            {
                // Art pass: the factory body (same unit-radius convention), with LODs for the distance.
                AddLodGroup(body, art, ArtLibrary.WreckBodyRole(wreck.TypeIndex), wreck.Id);
            }
            else
            {
                body.AddComponent<MeshFilter>().sharedMesh = BodyMesh(wreck.TypeIndex);
                body.AddComponent<MeshRenderer>().sharedMaterial = bodyMaterial != null ? bodyMaterial : RuntimeMaterials.Debris(6);
            }
            var col = body.AddComponent<CapsuleCollider>();
            col.direction = 1;
            col.radius = ProceduralMeshes.WreckColliderRadius;
            col.height = Mathf.Max(2f * ProceduralMeshes.WreckColliderRadius, 2f * ProceduralMeshes.WreckBodyHalfHeight(wreck.TypeIndex));
            body.AddComponent<WreckTarget>().Setup(wreck.Id, -1); // A12: the crosshair explains what a wreck needs

            var view = new WreckView
            {
                Root = root,
                Parts = new GameObject[wreck.PointCount],
                Points = new WreckAttachmentPoint[wreck.PointCount],
                PointVisuals = new Transform[wreck.PointCount],
            };

            for (int p = 0; p < wreck.PointCount; p++)
            {
                var chunk = session.GetSpawn(wreck.PartChunkId(p));
                float angle = WreckFieldGenerator.PointAngle(p, wreck.PointCount);

                var part = new GameObject("Part_" + p);
                part.layer = root.layer;
                part.transform.SetParent(rt, false);
                part.transform.localPosition = WreckFieldGenerator.AttachedPartLocal(type, p, chunk.Scale).ToVector3();
                part.transform.localRotation = Quaternion.Euler(0f, angle, 0f);
                part.transform.localScale = Vector3.one * chunk.Scale;
                // The attached copy looks exactly like the piece that will float away when it is cut (same id → same variant).
                var partMesh = debrisField != null ? debrisField.MeshFor(chunk.TypeIndex, chunk.Id) : ProceduralMeshes.Fallback(chunk.TypeIndex);
                part.AddComponent<MeshFilter>().sharedMesh = partMesh;
                part.AddComponent<MeshRenderer>().sharedMaterials = debrisField != null
                    ? debrisField.MaterialsFor(chunk.TypeIndex, partMesh)
                    : new[] { RuntimeMaterials.Debris(chunk.TypeIndex) };
                // A12: attached parts look like debris, so aiming at one must explain it (and the cutter can take it):
                // a trigger sphere over the part, tagged with its mount.
                var partCol = part.AddComponent<SphereCollider>();
                partCol.isTrigger = true;
                DebrisCluster.FitCollider(partCol, partMesh, false);
                part.AddComponent<WreckTarget>().Setup(wreck.Id, p);
                view.Parts[p] = part;

                var point = new GameObject("AttachmentPoint_" + p);
                point.layer = root.layer;
                point.transform.SetParent(rt, false);
                point.transform.localPosition = WreckFieldGenerator.AttachmentLocal(type, p).ToVector3();
                var trigger = point.AddComponent<SphereCollider>();
                trigger.isTrigger = true;
                trigger.radius = PointTargetRadius;
                var marker = point.AddComponent<WreckAttachmentPoint>();
                marker.Setup(wreck.Id, p);
                view.Points[p] = marker;

                if (art != null && art.FxGlow != null && art.FxRing != null)
                {
                    view.PointVisuals[p] = CreateMarker(point.transform, art, root.layer);
                }
                else
                {
                    var glow = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    glow.name = "Glow";
                    glow.layer = root.layer;
                    DestroyImmediate(glow.GetComponent<Collider>());
                    glow.transform.SetParent(point.transform, false);
                    glow.transform.localScale = Vector3.one * PointVisualSize;
                    var r = glow.GetComponent<MeshRenderer>();
                    r.sharedMaterial = glowMaterial != null ? glowMaterial : RuntimeMaterials.Debris(4);
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    view.PointVisuals[p] = glow.transform;
                }
            }

            return view;
        }

        /// <summary>
        /// Renderers for each LOD of an art mesh under <paramref name="target"/> plus a LODGroup. The LOD0
        /// renderer sits on the target itself (so code that looks for a MeshFilter on it keeps working).
        /// </summary>
        public static void AddLodGroup(GameObject target, ArtLibrary art, string role, int id)
        {
            var family = art.Find(role);
            var variant = family.Variants[ArtLibrary.VariantIndex(id, family.Variants.Length)];
            int count = variant.Lods.Length;
            var lods = new LOD[count];
            float[] heights = { 0.25f, 0.08f, 0.015f, 0.005f };
            for (int i = 0; i < count; i++)
            {
                GameObject holder = target;
                if (i > 0)
                {
                    holder = new GameObject("LOD" + i);
                    holder.layer = target.layer;
                    holder.transform.SetParent(target.transform, false);
                }

                holder.AddComponent<MeshFilter>().sharedMesh = variant.Lods[i];
                var r = holder.AddComponent<MeshRenderer>();
                r.sharedMaterials = art.MaterialsFor(variant.Lods[i]);
                if (i == count - 1)
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                lods[i] = new LOD(heights[Mathf.Min(i, heights.Length - 1)], new Renderer[] { r });
            }

            var group = target.AddComponent<LODGroup>();
            group.SetLODs(lods);
            group.RecalculateBounds();
        }

        private Mesh BodyMesh(int typeIndex)
        {
            if (bodyMeshes != null && bodyMeshes.Length > 0)
            {
                var m = bodyMeshes[Mathf.Clamp(typeIndex, 0, bodyMeshes.Length - 1)];
                if (m != null)
                {
                    return m;
                }
            }

            return ProceduralMeshes.FallbackWreckBody(typeIndex);
        }

        // ---------------------------------------------------------------- art pass A7: cut markers

        private GameSession _session;
        private MaterialPropertyBlock _block;
        private static readonly int TintId = Shader.PropertyToID("_TintColor");
        private static readonly Color MarkerCold = new Color(1f, 0.5f, 0.12f);
        private static readonly Color MarkerHot = new Color(1f, 0.95f, 0.8f);

        /// <summary>Billboard marker: glowing core + targeting ring (faces the camera, see Update).</summary>
        private static Transform CreateMarker(Transform parent, ArtLibrary art, int layer)
        {
            var root = new GameObject("Glow");
            root.layer = layer;
            root.transform.SetParent(parent, false);
            Quad("Core", root.transform, art.FxGlow, 0.55f, layer);
            Quad("Ring", root.transform, art.FxRing, 1.0f, layer);
            return root.transform;
        }

        private static void Quad(string name, Transform parent, Material mat, float size, int layer)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            q.layer = layer;
            DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent, false);
            q.transform.localScale = Vector3.one * size;
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private void Update()
        {
            // Attachment points pulse so they read as "cut here" from a distance.
            float pulse = PointVisualSize * (1f + 0.25f * Mathf.Sin(Time.time * 5f));
            var scale = Vector3.one * pulse;
            var cam = Camera.main;
            for (int w = 0; w < _views.Count; w++)
            {
                var v = _views[w];
                if (v.Root == null || !v.Root.activeSelf)
                {
                    continue;
                }

                for (int p = 0; p < v.PointVisuals.Length; p++)
                {
                    var t = v.PointVisuals[p];
                    if (t == null || !t.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    if (t.childCount == 0)
                    {
                        t.localScale = scale; // prototype sphere
                        continue;
                    }

                    // Art marker: faces the camera; the ring closes in and heats up with the cut progress.
                    float progress = _session != null ? (float)_session.GetCutProgress(w, p) : 0f;
                    if (cam != null)
                    {
                        t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, cam.transform.up);
                    }

                    float breathe = 1f + 0.12f * Mathf.Sin(Time.time * 4f + p);
                    t.localScale = Vector3.one * (0.75f + 0.25f * (1f - progress)) * breathe;
                    var ring = t.GetChild(1);
                    ring.localRotation = Quaternion.Euler(0f, 0f, Time.time * (40f + 400f * progress));
                    _block ??= new MaterialPropertyBlock();
                    var c = Color.Lerp(MarkerCold, MarkerHot, progress) * (1f + 1.5f * progress);
                    _block.SetColor(TintId, c);
                    t.GetChild(0).GetComponent<MeshRenderer>().SetPropertyBlock(_block);
                    t.GetChild(1).GetComponent<MeshRenderer>().SetPropertyBlock(_block);
                }
            }
        }
    }
}
