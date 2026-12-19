using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M12: the strategic holo table and the research lab in the mother ship's hall. Installed at runtime (like the
    /// A12 hatch), so scenes generated before M12 get them too; idempotent. Art from the Asset Factory
    /// ("ship:holotable", "ship:lab"), simple boxes as a fallback.
    /// Layout (ship local, see tools/AssetFactory/generators/m12_research.py): table at (-4.2, 0, 8) with its panel
    /// towards the walkway (+X); lab x 4.3..7.95, z 8.3..15.3, terminal box centre (7.35, 1.0, 11.8).
    /// </summary>
    public sealed class ShipFacilities : MonoBehaviour
    {
        public static readonly Vector3 TableLocal = new Vector3(-4.2f, 0f, 8f);
        public static readonly Vector3 TerminalCentre = new Vector3(7.35f, 1.0f, 11.8f);
        public static readonly Vector3 TerminalSize = new Vector3(1.1f, 2.0f, 1.82f);

        /// <summary>Lab holo emitters (ship local): wall frame above the terminal, bench puck, pedestal, analyser.</summary>
        public static readonly Vector3 WallFrame = new Vector3(7.835f, 2.40f, 11.80f);
        public static readonly Vector3 BenchPuck = new Vector3(7.22f, 1.005f, 13.45f);
        public static readonly Vector3 Pedestal = new Vector3(5.00f, 1.12f, 9.20f);
        public static readonly Vector3 AnalyserPuck = new Vector3(6.50f, 1.735f, 9.35f);

        /// <summary>Layer the hologram lives on: the main camera sees it, the map camera sees only it.</summary>
        public const int HoloLayer = 30;

        private GameRoot _root;

        public HoloTableConsole Table { get; private set; }
        public HoloMapView Map { get; private set; }
        public LabTerminal Terminal { get; private set; }
        public LabHolograms LabHolo { get; private set; }

        /// <summary>M13: equipment and automation terminal on the hall's left wall, facing the walkway.</summary>
        public EquipmentTerminal Equipment { get; private set; }

        public static readonly Vector3 EquipmentTerminalLocal = new Vector3(-7.35f, 0f, 4.2f);

        private void BuildEquipmentTerminal(ArtLibrary art)
        {
            var go = new GameObject("EquipmentTerminal");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = EquipmentTerminalLocal;
            go.transform.localRotation = Quaternion.Euler(0f, -90f, 0f); // screen towards +X (the walkway)
            var mesh = art != null ? art.MeshFor("ship:terminal", 1) : null;
            if (mesh != null)
            {
                // ship:terminal is authored in hall coordinates (at the shop): re-centre it on its own footprint
                var model = new GameObject("Model");
                model.transform.SetParent(go.transform, false);
                var c = mesh.bounds.center;
                model.transform.localPosition = new Vector3(-c.x, 0f, -c.z);
                model.AddComponent<MeshFilter>().sharedMesh = mesh;
                model.AddComponent<MeshRenderer>().sharedMaterials = art.MaterialsFor(mesh);
            }
            else
            {
                Fallback(go.transform, "Body", new Vector3(0f, 1.1f, 0f), new Vector3(2.0f, 2.2f, 0.5f), new Color(0.2f, 0.22f, 0.26f));
            }

            var col = go.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = new Vector3(0f, 1.15f, -0.25f);
            col.size = new Vector3(2.2f, 2.3f, 0.9f);
            Equipment = go.AddComponent<EquipmentTerminal>();
        }

        public static ShipFacilities Install(GameRoot root, MotherShip ship)
        {
            if (ship == null)
            {
                return null;
            }

            var existing = ship.GetComponentInChildren<ShipFacilities>(true);
            if (existing != null)
            {
                existing.Bind(root);
                return existing;
            }

            var go = new GameObject("M12_Facilities");
            go.transform.SetParent(ship.transform, false);
            var f = go.AddComponent<ShipFacilities>();
            f.Build(ship.transform);
            f.Bind(root);
            return f;
        }

        public void Bind(GameRoot root)
        {
            _root = root;
            if (Map != null)
            {
                Map.Bind(root);
            }

            if (LabHolo != null)
            {
                LabHolo.Bind(root);
            }
        }

        private void Build(Transform ship)
        {
            var art = ArtLibrary.Active;

            // ---- strategic table
            var table = new GameObject("HoloTable");
            table.transform.SetParent(transform, false);
            table.transform.localPosition = TableLocal;
            var tableMesh = art != null ? art.MeshFor("ship:holotable", 0) : null;
            if (tableMesh != null)
            {
                table.AddComponent<MeshFilter>().sharedMesh = tableMesh;
                var r = table.AddComponent<MeshRenderer>();
                r.sharedMaterials = art.MaterialsFor(tableMesh);
            }
            else
            {
                Fallback(table.transform, "TableBody", new Vector3(0f, 0.5f, 0f), new Vector3(2.6f, 1f, 2.6f), new Color(0.86f, 0.85f, 0.82f));
            }

            var tableCol = table.AddComponent<BoxCollider>();
            tableCol.center = new Vector3(0f, 0.52f, 0f);
            tableCol.size = new Vector3(2.7f, 1.04f, 2.7f);
            Table = table.AddComponent<HoloTableConsole>();

            var holo = new GameObject("Hologram");
            holo.transform.SetParent(table.transform, false);
            holo.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            Map = holo.AddComponent<HoloMapView>();

            // ---- research lab
            var lab = new GameObject("ResearchLab");
            lab.transform.SetParent(transform, false);
            var labMesh = art != null ? art.MeshFor("ship:lab", 0) : null;
            if (labMesh != null)
            {
                lab.AddComponent<MeshFilter>().sharedMesh = labMesh;
                var r = lab.AddComponent<MeshRenderer>();
                r.sharedMaterials = art.MaterialsFor(labMesh);
                var mc = lab.AddComponent<MeshCollider>();
                mc.sharedMesh = labMesh;
            }
            else
            {
                Fallback(lab.transform, "TerminalBody", TerminalCentre, TerminalSize, new Color(0.2f, 0.22f, 0.26f));
                Fallback(lab.transform, "Bench", new Vector3(7.3f, 0.47f, 14.075f), new Vector3(0.6f, 0.94f, 2.25f), new Color(0.86f, 0.85f, 0.82f));
            }

            BuildEquipmentTerminal(art);

            var term = new GameObject("ResearchTerminal");
            term.transform.SetParent(lab.transform, false);
            var tc = term.AddComponent<BoxCollider>();
            tc.isTrigger = true; // in front of the lab's mesh collider, so the crosshair finds the terminal first
            tc.center = TerminalCentre + new Vector3(-0.08f, 0.05f, 0f);
            tc.size = TerminalSize + new Vector3(0.25f, 0.1f, 0.12f);
            Terminal = term.AddComponent<LabTerminal>();

            var labHolo = new GameObject("LabHolograms");
            labHolo.transform.SetParent(lab.transform, false);
            LabHolo = labHolo.AddComponent<LabHolograms>();

            // soft cyan accent light over the lab (one light, no shadows)
            var lightGo = new GameObject("LabLight");
            lightGo.transform.SetParent(lab.transform, false);
            lightGo.transform.localPosition = new Vector3(6.2f, 2.6f, 11.6f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.55f, 0.9f, 1f);
            light.range = 5.5f;
            light.intensity = 1.2f;
            light.shadows = LightShadows.None;
        }

        private static void Fallback(Transform parent, string name, Vector3 pos, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = RuntimeMaterials.CreateLit("M12_" + name, color, Color.black, 0.4f);
        }
    }

    /// <summary>The strategic table: E opens the interactive orbital map.</summary>
    public sealed class HoloTableConsole : MonoBehaviour, IInteractable, IInteractableTitle
    {
        public bool CanInteract(GameRoot root) => root != null && root.Session != null && !root.IsTraveling;
        public string GetPrompt(GameRoot root) => UiText.TablePrompt;
        public string GetTitle(GameRoot root) => UiText.TableTitle;
        public void Interact(GameRoot root) => root.SetMapOpen(true);
    }

    /// <summary>The research terminal: E opens the technology tree.</summary>
    public sealed class LabTerminal : MonoBehaviour, IInteractable, IInteractableTitle
    {
        public bool CanInteract(GameRoot root) => root != null && root.Session != null && root.Session.HasTechTree;
        public string GetPrompt(GameRoot root) => UiText.LabPrompt;
        public string GetTitle(GameRoot root) => UiText.LabTitle;
        public void Interact(GameRoot root) => root.SetResearchOpen(true);
    }

    /// <summary>Shared procedural meshes and the hologram material instances of M12 (created once).</summary>
    public static class HoloMeshes
    {
        private static Mesh _ring, _sphere, _quad, _diamond, _beam;

        /// <summary>Open cone (the projector's light), bottom radius 1 at y = 0 to top radius 1 at y = 1 scaled by the caller; outward normals.</summary>
        public static Mesh Beam(float bottom, float top)
        {
            if (_beam == null)
            {
                const int n = 48;
                var v = new Vector3[n * 2];
                var nrm = new Vector3[n * 2];
                var t = new int[n * 6];
                for (int i = 0; i < n; i++)
                {
                    float a = i * Mathf.PI * 2f / n;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    v[i * 2] = d * bottom;
                    v[i * 2 + 1] = d * top + Vector3.up;
                    nrm[i * 2] = nrm[i * 2 + 1] = d;
                    int j = (i + 1) % n;
                    t[i * 6] = i * 2; t[i * 6 + 1] = i * 2 + 1; t[i * 6 + 2] = j * 2;
                    t[i * 6 + 3] = j * 2; t[i * 6 + 4] = i * 2 + 1; t[i * 6 + 5] = j * 2 + 1;
                }

                _beam = new Mesh { name = "HoloBeam", vertices = v, normals = nrm, triangles = t, hideFlags = HideFlags.DontSave };
                _beam.RecalculateBounds();
            }

            return _beam;
        }
        private static Material _holo, _earth;

        public static Material Holo
        {
            get
            {
                if (_holo == null)
                {
                    var art = ArtLibrary.Active;
                    _holo = art != null && art.Hologram != null ? art.Hologram : RuntimeMaterials.CreateLit("Holo_Fallback", new Color(0.2f, 0.8f, 0.9f), new Color(0.3f, 1.5f, 1.8f), 0.2f);
                }

                return _holo;
            }
        }

        public static Material Earth
        {
            get
            {
                if (_earth == null)
                {
                    var art = ArtLibrary.Active;
                    _earth = art != null && art.HologramEarth != null ? art.HologramEarth : Holo;
                }

                return _earth;
            }
        }

        public static Mesh Sphere
        {
            get
            {
                if (_sphere == null)
                {
                    var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    _sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
                    Object.Destroy(tmp);
                }

                return _sphere;
            }
        }

        /// <summary>Flat ring in the XZ plane, radius 1, given relative width; double-sided via the material's Cull Off.</summary>
        public static Mesh Ring
        {
            get
            {
                if (_ring == null)
                {
                    const int n = 96;
                    const float w = 0.02f;
                    var v = new Vector3[n * 2];
                    var nrm = new Vector3[n * 2];
                    var t = new int[n * 6];
                    for (int i = 0; i < n; i++)
                    {
                        float a = i * Mathf.PI * 2f / n;
                        var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        v[i * 2] = d * (1f - w);
                        v[i * 2 + 1] = d * (1f + w);
                        nrm[i * 2] = nrm[i * 2 + 1] = d; // radial: the hologram's rim makes the ring glow at grazing angles
                        int j = (i + 1) % n;
                        t[i * 6] = i * 2; t[i * 6 + 1] = j * 2; t[i * 6 + 2] = i * 2 + 1;
                        t[i * 6 + 3] = i * 2 + 1; t[i * 6 + 4] = j * 2; t[i * 6 + 5] = j * 2 + 1;
                    }

                    _ring = new Mesh { name = "HoloRing", vertices = v, normals = nrm, triangles = t, hideFlags = HideFlags.DontSave };
                    _ring.RecalculateBounds();
                }

                return _ring;
            }
        }

        public static Mesh Quad
        {
            get
            {
                if (_quad == null)
                {
                    _quad = new Mesh { name = "HoloQuad", hideFlags = HideFlags.DontSave };
                    _quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f) };
                    _quad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
                    _quad.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                    _quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                    _quad.RecalculateBounds();
                }

                return _quad;
            }
        }

        /// <summary>Octahedron (sector / ship marker), unit size.</summary>
        public static Mesh Diamond
        {
            get
            {
                if (_diamond == null)
                {
                    var p = new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
                    int[][] faces = { new[] { 0, 3, 4 }, new[] { 0, 4, 2 }, new[] { 0, 2, 5 }, new[] { 0, 5, 3 }, new[] { 1, 4, 3 }, new[] { 1, 2, 4 }, new[] { 1, 5, 2 }, new[] { 1, 3, 5 } };
                    var v = new List<Vector3>();
                    var n = new List<Vector3>();
                    var t = new List<int>();
                    foreach (var f in faces)
                    {
                        var normal = Vector3.Cross(p[f[1]] - p[f[0]], p[f[2]] - p[f[0]]).normalized;
                        foreach (int k in f)
                        {
                            t.Add(v.Count);
                            v.Add(p[k] * 0.5f);
                            n.Add(normal);
                        }
                    }

                    _diamond = new Mesh { name = "HoloDiamond", hideFlags = HideFlags.DontSave };
                    _diamond.SetVertices(v);
                    _diamond.SetNormals(n);
                    _diamond.SetTriangles(t, 0);
                    _diamond.RecalculateBounds();
                }

                return _diamond;
            }
        }

        public static MeshRenderer Part(string name, Transform parent, Mesh mesh, Material mat, int layer)
        {
            var go = new GameObject(name);
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        public static void Tint(Renderer r, MaterialPropertyBlock block, Color c)
        {
            block.SetColor("_Color", c);
            r.SetPropertyBlock(block);
        }
    }

    /// <summary>
    /// The hologram above the strategic table: Earth (continents from the real Earth map), one orbit ring per sector
    /// with its marker placed by the sector's real direction from the landing zone, the mother ship, the destination
    /// (orange, pulsing) and where the capsule is. Real game data, refreshed a few times per second. The map screen
    /// renders it with its own camera (layer <see cref="ShipFacilities.HoloLayer"/>) and picks sectors on it.
    /// </summary>
    public sealed class HoloMapView : MonoBehaviour
    {
        public sealed class SectorNode
        {
            public int Sector;
            public Transform Marker;
            public MeshRenderer MarkerRenderer;
            public MeshRenderer RingRenderer;
            public MeshRenderer Halo;
        }

        public const float EarthRadius = 0.3f;

        private GameRoot _root;
        private Transform _spin;
        private Transform _earth;
        private Transform _ship;
        private MeshRenderer _shipRenderer;
        private readonly List<SectorNode> _nodes = new List<SectorNode>();
        private MaterialPropertyBlock _block;
        private float _refresh;
        private Camera _cam;

        public IReadOnlyList<SectorNode> Nodes => _nodes;
        public Transform ShipMarker => _ship;

        /// <summary>The hologram turns slowly on the table; the map screen stops it while open.</summary>
        public bool AutoSpin { get; set; } = true;

        public Camera MapCamera
        {
            get
            {
                if (_cam == null)
                {
                    var go = new GameObject("MapCamera");
                    go.transform.SetParent(transform, false);
                    _cam = go.AddComponent<Camera>();
                    _cam.enabled = false;
                    _cam.cullingMask = 1 << ShipFacilities.HoloLayer;
                    _cam.clearFlags = CameraClearFlags.SolidColor;
                    _cam.backgroundColor = new Color(0.02f, 0.035f, 0.06f, 1f);
                    _cam.nearClipPlane = 0.02f;
                    _cam.farClipPlane = 20f;
                    _cam.fieldOfView = 34f;
                }

                return _cam;
            }
        }

        public void Bind(GameRoot root)
        {
            _root = root;
            Rebuild();
        }

        private void Rebuild()
        {
            foreach (Transform c in transform)
            {
                if (_cam == null || c != _cam.transform)
                {
                    Destroy(c.gameObject);
                }
            }

            _nodes.Clear();
            _block ??= new MaterialPropertyBlock();
            var s = _root != null ? _root.Session : null;
            if (s == null)
            {
                return;
            }

            int layer = ShipFacilities.HoloLayer;
            _spin = new GameObject("Spin").transform;
            _spin.gameObject.layer = layer;
            _spin.SetParent(transform, false);

            var earth = HoloMeshes.Part("Earth", _spin, HoloMeshes.Sphere, HoloMeshes.Earth, layer);
            _earth = earth.transform;
            _earth.localScale = Vector3.one * EarthRadius * 2f;
            _earth.localRotation = Quaternion.Euler(-23f, 0f, 0f);

            // the projector's light from the table's emitter up to the globe (not part of the map camera's view)
            var beam = HoloMeshes.Part("Beam", transform, HoloMeshes.Beam(0.18f, 0.62f), HoloMeshes.Holo, 0);
            beam.transform.localPosition = new Vector3(0f, -0.6f, 0f);
            beam.transform.localScale = new Vector3(1f, 0.42f, 1f);
            HoloMeshes.Tint(beam, _block, new Color(0.22f, 0.87f, 0.92f, 0.16f));

            // equator grid ring
            var eq = HoloMeshes.Part("Equator", _spin, HoloMeshes.Ring, HoloMeshes.Holo, layer);
            eq.transform.localScale = Vector3.one * (EarthRadius * 1.18f);
            HoloMeshes.Tint(eq, _block, new Color(0.22f, 0.87f, 0.92f, 0.35f));

            // ship: just outside the first ring, towards where it really is from the landing zone
            Vector3 shipDir = Flat(PrototypeWorldBuilder.ShipPosition);
            _shipRenderer = HoloMeshes.Part("Ship", _spin, HoloMeshes.Diamond, HoloMeshes.Holo, layer);
            _ship = _shipRenderer.transform;
            _ship.localPosition = shipDir * RingRadius(0) * 0.86f + Vector3.up * 0.03f;
            _ship.localScale = new Vector3(0.05f, 0.03f, 0.08f);

            for (int k = 0; k < s.SectorCount; k++)
            {
                float radius = RingRadius(k);
                var tilt = Quaternion.Euler(k * 7f - 4f, k * 37f, k * 5f);
                var ringR = HoloMeshes.Part("Orbit" + k, _spin, HoloMeshes.Ring, HoloMeshes.Holo, layer);
                ringR.transform.localRotation = tilt;
                ringR.transform.localScale = Vector3.one * radius;

                Vector3 dir = k == 0 ? new Vector3(0.3f, 0f, -1f).normalized : Flat(s.GetSectorCenter(k).ToVector3());
                Vector3 local = tilt * (Quaternion.Inverse(tilt) * dir).normalized; // on the tilted ring, in the real direction
                Vector3 onRing = tilt * Vector3.ProjectOnPlane(Quaternion.Inverse(tilt) * dir, Vector3.up).normalized * radius;
                var marker = HoloMeshes.Part("Sector" + k, _spin, HoloMeshes.Diamond, HoloMeshes.Holo, layer);
                marker.transform.localPosition = onRing;
                marker.transform.localScale = Vector3.one * 0.07f;
                var halo = HoloMeshes.Part("SectorHalo" + k, marker.transform, HoloMeshes.Ring, HoloMeshes.Holo, layer);
                halo.transform.localScale = Vector3.one * 1.6f;
                halo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                _ = local;
                _nodes.Add(new SectorNode { Sector = k, Marker = marker.transform, MarkerRenderer = marker, RingRenderer = ringR, Halo = halo });
            }

            _refresh = 0f;
        }

        public static float RingRadius(int k) => 0.48f + k * 0.19f;

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.forward;
        }

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.ShipFacilities.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            var s = _root != null ? _root.Session : null;
            if (s == null || _spin == null)
            {
                return;
            }

            float t = Time.unscaledTime;
            if (AutoSpin)
            {
                _spin.localRotation = Quaternion.Euler(0f, t * 6f, 0f);
            }

            _earth.localRotation = Quaternion.Euler(-23f, -t * 9f, 0f);
            if ((_refresh -= Time.unscaledDeltaTime) > 0f)
            {
                PulseDestination(s, t);
                return;
            }

            _refresh = 0.25f;
            foreach (var n in _nodes)
            {
                bool open = s.IsSectorUnlocked(n.Sector);
                Color c = open ? new Color(0.22f, 0.87f, 0.92f, 1f) : new Color(0.5f, 0.55f, 0.6f, 0.45f);
                HoloMeshes.Tint(n.MarkerRenderer, _block, c);
                HoloMeshes.Tint(n.RingRenderer, _block, open ? new Color(0.22f, 0.87f, 0.92f, 0.85f) : new Color(0.5f, 0.55f, 0.6f, 0.3f));
                bool capsule = _root.CapsulePlace == n.Sector;
                HoloMeshes.Tint(n.Halo, _block, capsule ? new Color(0.87f, 0.86f, 0.83f, 0.9f) : new Color(0f, 0f, 0f, 0f));
            }

            HoloMeshes.Tint(_shipRenderer, _block, _root.CapsulePlace == GameRoot.ShipDestination ? new Color(1f, 0.73f, 0.39f, 1f) : new Color(0.87f, 0.86f, 0.83f, 0.85f));
            PulseDestination(s, t);
        }

        private void PulseDestination(GameSession s, float t)
        {
            foreach (var n in _nodes)
            {
                bool dest = s.DestinationSector == n.Sector;
                float scale = dest ? 0.1f + 0.018f * Mathf.Sin(t * 4f) : 0.085f;
                n.Marker.localScale = Vector3.one * scale;
                n.Marker.localRotation = Quaternion.Euler(0f, t * 40f, 0f);
                if (dest)
                {
                    HoloMeshes.Tint(n.MarkerRenderer, _block, new Color(0.96f, 0.47f, 0.13f, 1f));
                }
            }
        }

        /// <summary>Turns the hologram for the map screen (yaw in degrees).</summary>
        public void SetYaw(float yaw)
        {
            if (_spin != null)
            {
                _spin.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }
        }

        public float CurrentYaw => _spin != null ? _spin.localEulerAngles.y : 0f;
    }

    /// <summary>
    /// Animated research indicators of the lab: the wall frame shows one bar per lab slot (progress of each running
    /// research), the analyser and the bench pucks spin a ring while something is researched, the pedestal shows the
    /// slots as stacked rings. Idle: dim and slow. Driven by the session's real research jobs.
    /// </summary>
    public sealed class LabHolograms : MonoBehaviour
    {
        private GameRoot _root;
        private readonly List<MeshRenderer> _bars = new List<MeshRenderer>();
        private readonly List<MeshRenderer> _barBacks = new List<MeshRenderer>();
        private MeshRenderer _analyser, _bench, _pedestal, _pedestalInner;
        private MaterialPropertyBlock _block;

        public void Bind(GameRoot root)
        {
            _root = root;
            if (_analyser != null)
            {
                return;
            }

            _block = new MaterialPropertyBlock();
            int layer = 0;
            for (int i = 0; i < 3; i++)
            {
                var back = HoloMeshes.Part("SlotBack" + i, transform, HoloMeshes.Quad, HoloMeshes.Holo, layer);
                back.transform.localPosition = ShipFacilities.WallFrame + new Vector3(-0.01f, 0.13f - i * 0.13f, 0f);
                back.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                back.transform.localScale = new Vector3(1.0f, 0.075f, 1f);
                _barBacks.Add(back);
                var bar = HoloMeshes.Part("SlotBar" + i, transform, HoloMeshes.Quad, HoloMeshes.Holo, layer);
                bar.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                _bars.Add(bar);
            }

            _analyser = HoloMeshes.Part("AnalyserRing", transform, HoloMeshes.Ring, HoloMeshes.Holo, layer);
            _analyser.transform.localPosition = ShipFacilities.AnalyserPuck + Vector3.up * 0.12f;
            _analyser.transform.localScale = Vector3.one * 0.22f;
            _bench = HoloMeshes.Part("BenchRing", transform, HoloMeshes.Ring, HoloMeshes.Holo, layer);
            _bench.transform.localPosition = ShipFacilities.BenchPuck + Vector3.up * 0.1f;
            _bench.transform.localScale = Vector3.one * 0.14f;
            _pedestal = HoloMeshes.Part("PedestalCore", transform, HoloMeshes.Diamond, HoloMeshes.Holo, layer);
            _pedestal.transform.localPosition = ShipFacilities.Pedestal + Vector3.up * 0.35f;
            _pedestal.transform.localScale = Vector3.one * 0.22f;
            _pedestalInner = HoloMeshes.Part("PedestalRing", transform, HoloMeshes.Ring, HoloMeshes.Holo, layer);
            _pedestalInner.transform.localPosition = ShipFacilities.Pedestal + Vector3.up * 0.35f;
            _pedestalInner.transform.localScale = Vector3.one * 0.3f;
        }

        private void LateUpdate()
        {
            var s = _root != null ? _root.Session : null;
            if (s == null || _analyser == null)
            {
                return;
            }

            float t = Time.time;
            var jobs = s.ActiveResearch;
            bool active = jobs.Count > 0;
            var cyan = new Color(0.22f, 0.87f, 0.92f, 1f);
            var dim = new Color(0.22f, 0.87f, 0.92f, 0.3f);
            for (int i = 0; i < _bars.Count; i++)
            {
                bool slot = i < s.LabSlots;
                _barBacks[i].enabled = slot;
                bool running = i < jobs.Count;
                _bars[i].enabled = slot && running;
                HoloMeshes.Tint(_barBacks[i], _block, running ? new Color(0.22f, 0.87f, 0.92f, 0.22f) : new Color(0.87f, 0.86f, 0.83f, 0.12f));
                if (running)
                {
                    float p = (float)jobs[i].Progress;
                    var tr = _bars[i].transform;
                    tr.localScale = new Vector3(Mathf.Max(0.01f, p), 0.06f, 1f);
                    tr.localPosition = ShipFacilities.WallFrame + new Vector3(-0.02f, 0.13f - i * 0.13f, 0.5f - p * 0.5f);
                    HoloMeshes.Tint(_bars[i], _block, new Color(0.96f, 0.47f, 0.13f, 0.9f + 0.1f * Mathf.Sin(t * 5f)));
                }
            }

            float speed = active ? 90f : 12f;
            _analyser.transform.localRotation = Quaternion.Euler(Mathf.Sin(t) * 12f, t * speed, 0f);
            _bench.transform.localRotation = Quaternion.Euler(0f, -t * speed * 0.7f, 0f);
            _pedestal.transform.localRotation = Quaternion.Euler(0f, t * (active ? 60f : 15f), 0f);
            _pedestal.transform.localPosition = ShipFacilities.Pedestal + Vector3.up * (0.35f + 0.03f * Mathf.Sin(t * 1.4f));
            _pedestalInner.transform.localRotation = Quaternion.Euler(70f, t * 25f, 0f);
            HoloMeshes.Tint(_analyser, _block, active ? cyan : dim);
            HoloMeshes.Tint(_bench, _block, active ? cyan : dim);
            HoloMeshes.Tint(_pedestal, _block, active ? new Color(0.96f, 0.47f, 0.13f, 0.85f) : dim);
            HoloMeshes.Tint(_pedestalInner, _block, active ? cyan : dim);
        }
    }
}
