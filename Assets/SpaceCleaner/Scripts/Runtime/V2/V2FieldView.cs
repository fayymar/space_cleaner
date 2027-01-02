using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>Marks a near-tier GameObject as one ledger piece (aiming, tools).</summary>
    public sealed class V2PieceTag : MonoBehaviour
    {
        public int Piece = -1;
    }

    /// <summary>
    /// Presentation of the 100,000-ID junk field. Authoritative state stays in the ledger; this class only draws it.
    /// Near tier (within <see cref="NearRadius"/>): pooled GameObjects with a trigger collider so the hand and tools can aim at them.
    /// Everything else: per-chunk cached instance matrices drawn with RenderMeshInstanced at three LODs, frustum-culled per 20 m chunk.
    /// No GameObject, Rigidbody or Update per far piece.
    /// </summary>
    public sealed class V2FieldView : MonoBehaviour
    {
        /// <summary>LOD 0-2: the art model's own LODs; LOD 3: a 12-triangle proxy fitted to the model (far field).</summary>
        public const int LodCount = 4;
        public const float NearRadius = 30f;
        public static float Lod1Distance = 22f;
        public static float Lod2Distance = 55f;
        public static float ProxyDistance = 95f;
        private const int MaxNearSpawnsPerRefresh = 120; // spread spawning over frames: a 500-object burst cost one ~50 ms frame in flight
        private const float NearRefreshSeconds = 0.1f;
        private const int Batch = 1023;

        // Legacy debris type indices (GameBalance default list), reused for their models: bolt, wire, board, panel, tank, solar panel, hull section, engine block.
        public static readonly string[] LegacyTypeIds = { "bolt", "wire", "board", "panel", "tank", "solar_panel", "hull_section", "engine_block" };

        private static readonly Color[] RareGlow =
        {
            Color.black,
            new Color(1f, 0.78f, 0.25f),  // valuables container: gold
            new Color(1f, 0.42f, 0.12f),  // flight recorder: signal orange
            new Color(0.25f, 0.85f, 1f),  // compute module: cyan
            new Color(1f, 0.35f, 0.95f),  // precious component: magenta
        };

        private sealed class Group
        {
            public readonly Mesh[] Lod = new Mesh[LodCount];
            public readonly Material[][] Mats = new Material[LodCount][]; // what is drawn now: Original, or its copies of the graphics pass
            public readonly Material[][] Original = new Material[LodCount][];
            public LookSurface Surface;

            public void ApplyLook()
            {
                for (int l = 0; l < LodCount; l++)
                {
                    // wear fades out before the third level, which needs only the light and the distance
                    Mats[l] = LookMaterials.For(Original[l], Surface == LookSurface.LargeJunk && l >= 2 ? LookSurface.Junk : Surface);
                }
            }
            public float ScaleFactor;
            public readonly Matrix4x4[][] Buf = new Matrix4x4[LodCount][];
            public readonly int[] Count = new int[LodCount];
            public readonly long[] Tris = new long[LodCount];
        }

        private sealed class Chunk
        {
            public Bounds Bounds;
            public bool Dirty = true;
            public bool Built;
            public int[] Members;
            public int SegN;
            public int[] SegGroup = new int[8];
            public int[] SegStart = new int[8];
            public int[] SegCount = new int[8];
            public Matrix4x4[] Mats = new Matrix4x4[0];
            public int MatN;
            public int[] Ids = new int[0];
        }

        private sealed class NearItem
        {
            public GameObject Go;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public V2PieceTag Tag;
            public float Radius;
            public Vector3 BaseScale;
            public bool Lit;
        }

        // ------------------------------------------------------------------ V2.3 highlight (hover and scanner)

        /// <summary>Scanner: objects the current tool can take (near tier, tinted while the scan shows).</summary>
        public static readonly Color ScanTint = new Color(0.45f, 2.1f, 2.8f, 1f); // V2.3: strong enough on the dark debris textures (measured on frames)
        /// <summary>Hover: the object under the crosshair that the current tool can take (a softer tint).</summary>
        public static readonly Color HoverTint = new Color(1.0f, 1.6f, 1.9f, 1f);
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private readonly HashSet<int> _scanLit = new HashSet<int>();
        private int _hoverLit = -1;
        private MaterialPropertyBlock _hl;

        /// <summary>Near-tier objects tinted right now (tests and QA; walks the near set, never the field).</summary>
        public int LitCount
        {
            get
            {
                int n = 0;
                foreach (var kv in _active)
                {
                    if (kv.Value.Lit)
                    {
                        n++;
                    }
                }

                return n;
            }
        }

        public bool IsLit(int piece) => _active.TryGetValue(piece, out var it) && it.Lit;

        /// <summary>
        /// Scanner highlight: the given objects are tinted while they are in the near tier (pooled renderers, one
        /// MaterialPropertyBlock each; rare finds keep their own glow and are never tinted). Replaces the previous set.
        /// </summary>
        public void SetScanHighlight(IEnumerable<int> pieces)
        {
            var old = new List<int>(_scanLit);
            _scanLit.Clear();
            foreach (int p in pieces)
            {
                _scanLit.Add(p);
            }

            foreach (int p in old)
            {
                Retint(p);
            }

            foreach (int p in _scanLit)
            {
                Retint(p);
            }
        }

        public void ClearScanHighlight() => SetScanHighlight(System.Array.Empty<int>());

        /// <summary>Hover highlight (-1 = none).</summary>
        public void SetHover(int piece)
        {
            if (piece == _hoverLit)
            {
                return;
            }

            int old = _hoverLit;
            _hoverLit = piece;
            Retint(old);
            Retint(piece);
        }

        private void Retint(int piece)
        {
            if (piece >= 0 && _active.TryGetValue(piece, out var it))
            {
                ApplyTint(it, piece);
            }
        }

        private void ApplyTint(NearItem it, int piece)
        {
            bool rare = _ledger != null && _ledger.RareOf(piece) != V2Rare.None;
            bool hover = piece == _hoverLit;
            bool scan = _scanLit.Contains(piece) && !rare;
            if (!hover && !scan)
            {
                if (it.Lit)
                {
                    it.Renderer.SetPropertyBlock(null);
                    it.Lit = false;
                }

                return;
            }

            _hl ??= new MaterialPropertyBlock();
            _hl.Clear();
            _hl.SetColor(BaseColorId, hover ? HoverTint : ScanTint);
            it.Renderer.SetPropertyBlock(_hl);
            it.Lit = true;
        }

        /// <summary>
        /// Nearest near-tier piece hit by a ray (bounding sphere + aim assist), or -1. Pure math over the near set
        /// (at most a couple of thousand spheres), so the field needs no physics colliders at all.
        /// </summary>
        public int RaycastPieces(Vector3 origin, Vector3 dir, float maxDistance, float assist, out float distance)
        {
            int best = -1;
            distance = maxDistance;
            foreach (var kv in _active)
            {
                var p = kv.Value.Go.transform.position;
                float r = kv.Value.Radius + assist;
                var oc = p - origin;
                float t = Vector3.Dot(oc, dir);
                if (t < -r || t - r > distance)
                {
                    continue;
                }

                float d2 = oc.sqrMagnitude - t * t;
                if (d2 > r * r)
                {
                    continue;
                }

                float hit = Mathf.Max(0f, t - Mathf.Sqrt(r * r - d2));
                if (hit < distance)
                {
                    distance = hit;
                    best = kv.Key;
                }
            }

            return best;
        }

        private DebrisField _art;
        private V2Root _root;
        private V2FieldLayout _field;
        private V2Ledger _ledger;
        private readonly List<Group> _groups = new List<Group>();
        private readonly Dictionary<int, int> _groupByKey = new Dictionary<int, int>();
        private int[] _groupOf;
        private Matrix4x4[] _matrix;
        private bool[] _near;
        private Chunk[] _chunks;
        private int[] _cellOf;
        private const int CellSpan = 2;
        private const int MaxCellRebuildsPerFrame = 3;
        private readonly Plane[] _planes = new Plane[6];
        private int[] _sortKeys = new int[512];
        private int[] _sortIds = new int[512];

        private readonly Dictionary<int, NearItem> _active = new Dictionary<int, NearItem>();
        private readonly Stack<NearItem> _pool = new Stack<NearItem>();
        private readonly HashSet<int> _want = new HashSet<int>();
        private readonly List<int> _release = new List<int>();
        private System.Action<int> _collectWant;
        private float _nearTimer;
        private Transform _nearRoot;

        public int ActiveNearCount => _active.Count;
        public int DrawnInstances { get; private set; }
        public int DrawCalls { get; private set; }
        public long DrawnTriangles { get; private set; }

        /// <summary>Main-thread milliseconds spent in the far-tier pass last frame (cull, gather, submit).</summary>
        public float LastCpuMs { get; private set; }
        private readonly System.Diagnostics.Stopwatch _watch = new System.Diagnostics.Stopwatch();
        /// <summary>The nearest-detail model a piece is drawn with (tests and QA pictures).</summary>
        public Mesh ModelOf(int piece) => _groups[_groupOf[piece]].Lod[0];

        public bool IsNear(int piece) => _active.ContainsKey(piece);

        public void Setup(DebrisField art)
        {
            _art = art;
        }

        /// <summary>Binds a (new or restored) run. Rebuilds all caches; cheap enough to call on new game.</summary>
        public void Bind(V2Root root)
        {
            _root = root;
            _field = root.Field;
            _ledger = root.Game.Ledger;
            ReleaseAllNear();
            int n = _field.Count;
            _groupOf = new int[n];
            _matrix = new Matrix4x4[n];
            _near = new bool[n];
            var specs = root.Game.Specs;
            var sectors = root.Game.Sectors;
            for (int id = 0; id < n; id++)
            {
                int g = GroupFor(specs[id].Category, specs[id].Rare, id, sectors != null ? sectors.SectorOf[id] : -1);
                _groupOf[id] = g;
                _matrix[id] = MatrixFor(id, V2Space.ToWorld(_field.X[id], _field.Y[id], _field.Z[id]), _field.Radius[id], g);
            }

            _ship = null;
            _airlock = transform.root.GetComponentInChildren<V24AirlockDoor>(true);
            if (_airlock != null && V24HallArt.IsBuilt(_airlock.transform.parent))
            {
                _ship = _airlock.transform.parent;
                _shipLayout = ShipLayout.Of(_ship);
            }

            BuildCells();
            BuildGpuProxies();
        }

        /// <summary>Puts the near objects back while the grid they came from is still the current one (before the layout switches).</summary>
        public void LeaveSector() => ReleaseAllNear();

        /// <summary>The layout has switched to another sector: same pieces, other grid.</summary>
        public void EnterSector() => BuildCells();

        private void BuildCells()
        {
            // Render cells group CellSpan^3 field chunks: long instance runs per group keep the per-frame gather cheap.
            int cx = (_field.ChunksX + CellSpan - 1) / CellSpan, cy = (_field.ChunksY + CellSpan - 1) / CellSpan, cz = (_field.ChunksZ + CellSpan - 1) / CellSpan;
            _chunks = new Chunk[cx * cy * cz];
            _cellOf = new int[_field.ChunkCount];
            var members = new List<int>[_chunks.Length];
            for (int c = 0; c < _field.ChunkCount; c++)
            {
                int ix = c % _field.ChunksX, iy = c / _field.ChunksX % _field.ChunksY, iz = c / (_field.ChunksX * _field.ChunksY);
                int cell = (iz / CellSpan * cy + iy / CellSpan) * cx + ix / CellSpan;
                _cellOf[c] = cell;
                _field.ChunkBounds(c, out float x, out float y, out float z, out float s);
                var a = V2Space.ToWorld(x, y, z);
                var b = V2Space.ToWorld(x + s, y + s, z + s);
                var bounds = new Bounds((a + b) * 0.5f, new Vector3(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y), Mathf.Abs(b.z - a.z)));
                bounds.Expand(4f); // the biggest objects (r ~ 1.7 m) may poke out of their cell
                if (_chunks[cell] == null)
                {
                    _chunks[cell] = new Chunk { Bounds = bounds };
                    members[cell] = new List<int>();
                }
                else
                {
                    _chunks[cell].Bounds.Encapsulate(bounds);
                }

                members[cell].Add(c);
            }

            for (int i = 0; i < _chunks.Length; i++)
            {
                _chunks[i].Members = members[i] != null ? members[i].ToArray() : new int[0];
            }

            _nearTimer = 0f;
        }

        private static readonly string[] NoRoles = new string[0];
        private static readonly string[][] RareLooks =
        {
            NoRoles,
            new[] { "component:cargo_crate", "component:scifi_container" }, // RARE-01 A+B
            new[] { "component:flight_recorder", "component:data_block" },  // RARE-02 A+B
            new[] { "component:quantum_module" },                             // RARE-03 B
            new[] { "component:energy_core" },                                // RARE-04 B
        };

        /// <summary>
        /// V2.4: the approved models of a rare type. A find keeps one of them for good (chosen by its id); a role the library lacks
        /// falls back to the category model with the rare glow.
        /// </summary>
        public static IReadOnlyList<string> RareRoles(V2Rare r) => (int)r >= 0 && (int)r < RareLooks.Length ? RareLooks[(int)r] : NoRoles;

        public static int LegacyTypeOf(V2Category c, int id)
        {
            switch (c)
            {
                case V2Category.SmallDebris: return (id & 1) == 0 ? 0 : 1;
                case V2Category.IndustrialScrap: return (id & 1) == 0 ? 3 : 4;
                case V2Category.Electronics: return 2;
                case V2Category.TechModules: return 5;
                case V2Category.LargeWreckage: return 6;
                default: return 7;
            }
        }

        private int GroupFor(V2Category category, V2Rare rare, int id, int sector)
        {
            // Junk of its own in every sector; a rare find looks the same everywhere, and so does a run on the old single field.
            var pool = rare == V2Rare.None ? V2SectorLook.PoolOf(ArtLibrary.Active, sector, category) : System.Array.Empty<V2SectorLook.Model>();
            if (pool.Length > 0)
            {
                int pick = ArtLibrary.VariantIndex(id, pool.Length);
                int own = (1 << 28) | (sector << 20) | ((int)category << 16) | pick;
                if (!_groupByKey.TryGetValue(own, out int known))
                {
                    known = AddGroup(own, category, rare, pool[pick].Type, pick, pool[pick].Role, pool[pick].Variant, V2SectorLook.FarTint[sector]);
                }

                return known;
            }

            int type = LegacyTypeOf(category, id);
            int variants = _art != null ? _art.VariantCount(type) : 1;
            int variant = ArtLibrary.VariantIndex(id, variants);
            var looks = RareRoles(rare);
            int look = looks.Count > 1 ? ArtLibrary.VariantIndex(id, looks.Count) : 0;
            int key = (((int)rare * 4 + look) * 64 + type) * 256 + variant;
            if (_groupByKey.TryGetValue(key, out int g))
            {
                return g;
            }

            // Rare finds get their own existing factory model where one exists (readable at a glance), plus the glow.
            return AddGroup(key, category, rare, type, variant, looks.Count > 0 ? looks[look] : null, 0, Color.white);
        }

        /// <param name="role">The model's own role; null or unknown = the variant of the debris type.</param>
        private int AddGroup(int key, V2Category category, V2Rare rare, int type, int variant, string role, int roleVariant, Color farTint)
        {
            var grp = new Group();
            Mesh prev = null;
            var art = ArtLibrary.Active;
            bool ownModel = art != null && role != null && art.Find(role) != null;
            for (int l = 0; l < LodCount; l++)
            {
                Mesh m = art == null ? null : (ownModel ? art.VariantMesh(role, roleVariant, l) : art.VariantMesh(ArtLibrary.DebrisRole(type), variant, l));
                if (m == null)
                {
                    m = prev != null ? prev : (_art != null ? _art.MeshFor(type) : ProceduralMeshes.Fallback(type));
                }

                grp.Lod[l] = m;
                prev = m;
                long tris = 0;
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    tris += (long)m.GetIndexCount(sm) / 3;
                }

                grp.Tris[l] = tris;
                var mats = ownModel ? art.MaterialsFor(m) : (_art != null ? _art.MaterialsFor(type, m) : new[] { new Material(Shader.Find("Universal Render Pipeline/Lit")) });
                grp.Original[l] = rare == V2Rare.None ? mats : GlowCopies(mats, RareGlow[(int)rare]);
                grp.Buf[l] = new Matrix4x4[256];
            }

            grp.Lod[3] = BuildProxy(grp.Lod[0]);
            grp.Tris[3] = 12;
            grp.Original[3] = new[] { ProxyMaterial(type, variant, rare, farTint) };
            grp.Surface = rare != V2Rare.None ? LookSurface.Rare : category == V2Category.LargeWreckage || (role == null && type >= 6) ? LookSurface.LargeJunk : LookSurface.Junk;
            grp.ApplyLook();
            var size = grp.Lod[0].bounds.size;
            float maxDim = Mathf.Max(0.01f, Mathf.Max(size.x, Mathf.Max(size.y, size.z)));
            grp.ScaleFactor = 2.4f / maxDim;
            int g = _groups.Count;
            _groups.Add(grp);
            _groupByKey[key] = g;
            return g;
        }

        // Typical albedo of each legacy debris type (bolt, wire, board, panel, tank, solar panel, hull section, engine block):
        // the far proxies keep the field's colour mix without reading the (GPU-only) art meshes.
        private static readonly Color[] TypeTint =
        {
            new Color(0.56f, 0.56f, 0.58f), new Color(0.55f, 0.38f, 0.28f), new Color(0.24f, 0.4f, 0.3f), new Color(0.72f, 0.72f, 0.74f),
            new Color(0.74f, 0.7f, 0.62f), new Color(0.2f, 0.26f, 0.46f), new Color(0.8f, 0.8f, 0.78f), new Color(0.36f, 0.36f, 0.4f),
        };

        private static Material ProxyMaterial(int type, int variant, V2Rare rare, Color tint)
        {
            var c = TypeTint[Mathf.Clamp(type, 0, TypeTint.Length - 1)] * (0.5f + 0.2f * V2Space.Hash01(variant * 31 + type, 5)); // darker than albedo: a flat box reads brighter than the real model
            c *= tint;
            c.a = 1f;
            var glow = rare == V2Rare.None ? Color.black : RareGlow[(int)rare] * 0.9f;
            var m = RuntimeMaterials.CreateLit("V2Proxy_" + type + "_" + variant + "_" + (int)rare, c, glow, 0.35f);
            m.enableInstancing = true;
            return m;
        }

        /// <summary>
        /// Far-field proxy: a box fitted to the model's bounds (12 triangles, flat normals), so a distant piece keeps its
        /// size and shape class (thin panel, long tank, chunky block). Built from the bounds only: art meshes are GPU-only.
        /// </summary>
        private static Mesh BuildProxy(Mesh source)
        {
            var b = source.bounds;
            var mn = b.min;
            var mx = b.max;
            var corners = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                corners[i] = new Vector3((i & 1) == 0 ? mn.x : mx.x, (i & 2) == 0 ? mn.y : mx.y, (i & 4) == 0 ? mn.z : mx.z);
            }

            int[][] faces =
            {
                new[] { 0, 2, 6, 4 }, new[] { 1, 5, 7, 3 }, // -x, +x
                new[] { 0, 4, 5, 1 }, new[] { 2, 3, 7, 6 }, // -y, +y
                new[] { 0, 1, 3, 2 }, new[] { 4, 6, 7, 5 }, // -z, +z
            };
            Vector3[] normals = { Vector3.left, Vector3.right, Vector3.down, Vector3.up, Vector3.back, Vector3.forward };
            var v = new Vector3[24];
            var nrm = new Vector3[24];
            var uv = new Vector2[24];
            var idx = new int[36];
            for (int f = 0; f < 6; f++)
            {
                var face = new Vector2(0.5f, 0.5f);
                for (int k = 0; k < 4; k++)
                {
                    v[f * 4 + k] = corners[faces[f][k]];
                    nrm[f * 4 + k] = normals[f];
                    uv[f * 4 + k] = face;
                }

                idx[f * 6 + 0] = f * 4;
                idx[f * 6 + 1] = f * 4 + 1;
                idx[f * 6 + 2] = f * 4 + 2;
                idx[f * 6 + 3] = f * 4;
                idx[f * 6 + 4] = f * 4 + 2;
                idx[f * 6 + 5] = f * 4 + 3;
            }

            var m = new Mesh { name = source.name + "_Proxy" };
            m.vertices = v;
            m.normals = nrm;
            m.uv = uv;
            m.triangles = idx;
            m.RecalculateBounds();
            return m;
        }

        private static Material[] GlowCopies(Material[] src, Color glow)
        {
            var r = new Material[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                var m = new Material(src[i]) { name = src[i].name + "_Rare", enableInstancing = true };
                m.EnableKeyword("_EMISSION");
                // without a glow map the whole model would shine: a faint tint keeps its own look readable
                m.SetColor("_EmissionColor", glow * (m.HasProperty("_EmissionMap") && m.GetTexture("_EmissionMap") != null ? 0.9f : 0.08f));
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                r[i] = m;
            }

            return r;
        }

        private Matrix4x4 MatrixFor(int id, Vector3 pos, float radius, int group)
        {
            var rot = Quaternion.Euler(V2Space.Hash01(id, 1) * 360f, V2Space.Hash01(id, 2) * 360f, V2Space.Hash01(id, 3) * 360f);
            float s = Mathf.Max(0.05f, radius) * _groups[group].ScaleFactor;
            return Matrix4x4.TRS(pos, rot, new Vector3(s, s, s));
        }

        /// <summary>Called by the root when a piece entered or left the visible states (picked up, dropped, cut, restored).</summary>
        public void OnPieceChanged(int piece)
        {
            if (_chunks == null)
            {
                return;
            }

            if (piece < _field.Count)
            {
                MarkChunk(piece);
            }

            if (!_root.IsVisible(piece) && _active.TryGetValue(piece, out var item))
            {
                ReleaseNear(piece, item);
            }
        }

        public void MarkAllDirty()
        {
            if (_chunks == null)
            {
                return;
            }

            foreach (var c in _chunks)
            {
                c.Dirty = true;
            }

            ReleaseAllNear();
        }

        private void RebuildChunk(int c)
        {
            var ch = _chunks[c];
            ch.Dirty = false;
            ch.Built = true;
            int count = 0;
            foreach (int fc in ch.Members)
            {
                count += _field.ChunkSize(fc);
            }

            if (_sortKeys.Length < count)
            {
                _sortKeys = new int[count * 2];
                _sortIds = new int[count * 2];
            }

            int n = 0;
            foreach (int fc in ch.Members)
            {
                int start = _field.ChunkStart(fc), size = _field.ChunkSize(fc);
                for (int k = 0; k < size; k++)
                {
                    int id = _field.ChunkItem(start + k);
                    if (!_near[id] && _root.IsVisible(id))
                    {
                        _sortKeys[n] = _groupOf[id];
                        _sortIds[n] = id;
                        n++;
                    }
                }
            }

            System.Array.Sort(_sortKeys, _sortIds, 0, n);
            if (ch.Mats.Length < n)
            {
                ch.Mats = new Matrix4x4[Mathf.NextPowerOfTwo(n)];
            }

            ch.SegN = 0;
            for (int i = 0; i < n; i++)
            {
                ch.Mats[i] = _matrix[_sortIds[i]];
                if (i == 0 || _sortKeys[i] != _sortKeys[i - 1])
                {
                    if (ch.SegN == ch.SegGroup.Length)
                    {
                        System.Array.Resize(ref ch.SegGroup, ch.SegN * 2);
                        System.Array.Resize(ref ch.SegStart, ch.SegN * 2);
                        System.Array.Resize(ref ch.SegCount, ch.SegN * 2);
                    }

                    ch.SegGroup[ch.SegN] = _sortKeys[i];
                    ch.SegStart[ch.SegN] = i;
                    ch.SegCount[ch.SegN] = 0;
                    ch.SegN++;
                }

                ch.SegCount[ch.SegN - 1]++;
            }

            ch.MatN = n;
            if (ch.Ids.Length < n)
            {
                ch.Ids = new int[ch.Mats.Length];
            }

            System.Array.Copy(_sortIds, ch.Ids, n);
        }

        // ------------------------------------------------------------------ far proxies: one draw call for every far cell

        private GraphicsBuffer _gMatrices, _gAlbedo, _gGlow, _gVisible;
        private int[] _visibleSlots;
        private int _visibleCount;
        private Material _proxyMaterial;
        private Mesh _unitCube;
        private bool _gpuProxies;

        /// <summary>Uploads the static proxy transform and colour of every original ID once per run (slot = ID).</summary>
        private void BuildGpuProxies()
        {
            ReleaseGpuProxies();
            var shader = Resources.Load<Shader>("V2/V2FarProxy");
            _gpuProxies = shader != null && shader.isSupported && SystemInfo.supportsInstancing && SystemInfo.supportsComputeShaders;
            if (!_gpuProxies)
            {
                return;
            }

            int n = _field.Count;
            var mats = new Matrix4x4[n];
            var albedo = new Vector4[n];
            var glow = new Vector4[n];
            var specs = _root.Game.Specs;
            for (int id = 0; id < n; id++)
            {
                var grp = _groups[_groupOf[id]];
                var b = grp.Lod[0].bounds;
                mats[id] = _matrix[id] * Matrix4x4.TRS(b.center, Quaternion.identity, b.size);
                var tint = grp.Original[3][0].color;
                albedo[id] = new Vector4(tint.r, tint.g, tint.b, 1f);
                var rare = specs[id].Rare;
                var g = rare == V2Rare.None ? Color.black : RareGlow[(int)rare] * 0.9f;
                glow[id] = new Vector4(g.r, g.g, g.b, 0f);
            }

            _gMatrices = new GraphicsBuffer(GraphicsBuffer.Target.Structured, n, 64);
            _gAlbedo = new GraphicsBuffer(GraphicsBuffer.Target.Structured, n, 16);
            _gGlow = new GraphicsBuffer(GraphicsBuffer.Target.Structured, n, 16);
            _gVisible = new GraphicsBuffer(GraphicsBuffer.Target.Structured, n, 4);
            _gMatrices.SetData(mats);
            _gAlbedo.SetData(albedo);
            _gGlow.SetData(glow);
            _visibleSlots = new int[n];
            _proxyMaterial = new Material(shader) { name = "V2FarProxy" };
            _proxyMaterial.SetBuffer("_V2Matrices", _gMatrices);
            _proxyMaterial.SetBuffer("_V2Albedo", _gAlbedo);
            _proxyMaterial.SetBuffer("_V2Glow", _gGlow);
            _proxyMaterial.SetBuffer("_V2Visible", _gVisible);
            if (_unitCube == null)
            {
                _unitCube = BuildProxy(UnitCubeSource());
            }
        }

        private static Mesh _unitSource;

        private static Mesh UnitCubeSource()
        {
            if (_unitSource == null)
            {
                _unitSource = new Mesh { name = "V2UnitBounds", bounds = new Bounds(Vector3.zero, Vector3.one) };
            }

            return _unitSource;
        }

        private void ReleaseGpuProxies()
        {
            _gMatrices?.Release();
            _gAlbedo?.Release();
            _gGlow?.Release();
            _gVisible?.Release();
            _gMatrices = _gAlbedo = _gGlow = _gVisible = null;
            _gpuProxies = false;
        }

        private void OnEnable() => LookSettings.Changed += OnLookChanged;

        private void OnDisable() => LookSettings.Changed -= OnLookChanged;

        private void OnDestroy() => ReleaseGpuProxies();

        /// <summary>The graphics pass was switched: other materials and shadows, the same pieces.</summary>
        private void OnLookChanged()
        {
            foreach (var g in _groups)
            {
                g.ApplyLook();
            }

            foreach (var kv in _active)
            {
                Dress(kv.Value, _groups[_groupOf[_ledger.RootOf(kv.Key)]]);
            }
        }

        /// <summary>Radius from which a near piece casts a sun shadow while effect 4 is on; small junk never does.</summary>
        public const float ShadowRadius = 0.7f;

        private static void Dress(NearItem item, Group grp)
        {
            if (item.Renderer == null)
            {
                return; // the world is being torn down
            }

            item.Renderer.sharedMaterials = grp.Mats[0];
            var shadows = item.Radius >= ShadowRadius && LookSettings.IsOn(LookEffects.Vacuum) ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (item.Renderer.shadowCastingMode != shadows)
            {
                item.Renderer.shadowCastingMode = shadows;
            }
        }

        private void DrawGpuProxies()
        {
            if (!_gpuProxies || _visibleCount == 0)
            {
                return;
            }

            _gVisible.SetData(_visibleSlots, 0, 0, _visibleCount);
            var rp = new RenderParams(_proxyMaterial)
            {
                worldBounds = new Bounds(V2Space.FieldOrigin, new Vector3(2000f, 2000f, 2000f)),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                layer = gameObject.layer,
            };
            Graphics.RenderMeshPrimitives(rp, _unitCube, 0, _visibleCount);
            DrawCalls++;
            DrawnInstances += _visibleCount;
            DrawnTriangles += _visibleCount * 12L;
        }

        private void Update()
        {
            if (_root == null || _root.Game == null)
            {
                return;
            }

            _nearTimer -= Time.unscaledDeltaTime;
            if (_nearTimer <= 0f)
            {
                _nearTimer = NearRefreshSeconds;
                RefreshNear();
            }
        }

        // ------------------------------------------------------------------ near tier

        private void RefreshNear()
        {
            var cam = _root.ViewCamera;
            if (cam == null)
            {
                return;
            }

            var p = cam.transform.position;
            V2Space.ToField(p, out float fx, out float fy, out float fz);
            _want.Clear();
            _collectWant ??= id =>
            {
                if (_root.IsVisible(id))
                {
                    _want.Add(id);
                }
            };
            _field.QuerySphere(fx, fy, fz, NearRadius, _collectWant);
            float r2 = NearRadius * NearRadius;
            foreach (int loose in _root.LooseVisible)
            {
                if ((_root.PositionOf(loose) - p).sqrMagnitude <= r2)
                {
                    _want.Add(loose);
                }
            }

            _release.Clear();
            foreach (var kv in _active)
            {
                if (!_want.Contains(kv.Key) && !_root.IsPulling(kv.Key))
                {
                    _release.Add(kv.Key);
                }
            }

            foreach (int id in _release)
            {
                ReleaseNear(id, _active[id]);
            }

            int budget = MaxNearSpawnsPerRefresh;
            foreach (int id in _want)
            {
                if (budget <= 0)
                {
                    break;
                }

                if (!_active.ContainsKey(id))
                {
                    SpawnNear(id);
                    budget--;
                }
            }
        }

        /// <summary>Gives a piece a GameObject even beyond the near radius (a tool is pulling it).</summary>
        public void EnsureNear(int piece)
        {
            if (!_active.ContainsKey(piece) && _root.IsVisible(piece))
            {
                SpawnNear(piece);
            }
        }

        /// <summary>Moves and scales the near GameObject of a piece being pulled by a tool (presentation only; 1 = its own size).</summary>
        public void SetNearPose(int piece, Vector3 position, float scale)
        {
            if (_active.TryGetValue(piece, out var item))
            {
                item.Go.transform.position = position;
                item.Go.transform.localScale = item.BaseScale * scale;
            }
        }

        private void SpawnNear(int piece)
        {
            if (_nearRoot == null)
            {
                _nearRoot = new GameObject("V2NearPieces").transform;
                _nearRoot.SetParent(transform, false);
            }

            var item = _pool.Count > 0 ? _pool.Pop() : CreateNearItem();
            int root = _ledger.RootOf(piece);
            int g = _groupOf[root];
            var grp = _groups[g];
            Matrix4x4 m;
            float radius;
            if (piece < _field.Count)
            {
                m = _matrix[piece];
                radius = _field.Radius[piece];
            }
            else
            {
                radius = Mathf.Max(0.08f, V2FieldLayout.RadiusFromLiters(_ledger.VolumeLitersOf(piece)));
                m = MatrixFor(piece, _root.PositionOf(piece), radius, g);
            }

            var t = item.Go.transform;
            t.SetPositionAndRotation(m.GetPosition(), m.rotation);
            t.localScale = item.BaseScale = m.lossyScale;
            item.Filter.sharedMesh = grp.Lod[0];
            item.Radius = Mathf.Max(radius, 0.2f);
            Dress(item, grp);
            item.Tag.Piece = piece;
            item.Go.SetActive(true);
            _active[piece] = item;
            if (item.Lit || piece == _hoverLit || _scanLit.Contains(piece))
            {
                ApplyTint(item, piece); // V2.3: a pooled renderer never keeps an old tint; a highlighted piece gets its tint on entry
            }
            if (piece < _field.Count)
            {
                _near[piece] = true;
                MarkChunk(piece);
            }
        }

        private NearItem CreateNearItem()
        {
            var go = new GameObject("Piece");
            go.transform.SetParent(_nearRoot, false);
            var item = new NearItem
            {
                Go = go,
                Filter = go.AddComponent<MeshFilter>(),
                Renderer = go.AddComponent<MeshRenderer>(),
                Tag = go.AddComponent<V2PieceTag>(),
            };
            item.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            item.Renderer.lightProbeUsage = LightProbeUsage.Off;
            item.Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return item;
        }

        private void ReleaseNear(int piece, NearItem item)
        {
            _active.Remove(piece);
            if (item.Lit)
            {
                item.Renderer.SetPropertyBlock(null); // pooled: the next piece must not inherit the tint
                item.Lit = false;
            }

            item.Go.SetActive(false);
            item.Tag.Piece = -1;
            _pool.Push(item);
            if (piece < _field.Count && _near[piece])
            {
                _near[piece] = false;
                MarkChunk(piece);
            }
        }

        private void ReleaseAllNear()
        {
            _release.Clear();
            _release.AddRange(_active.Keys);
            foreach (int id in _release)
            {
                ReleaseNear(id, _active[id]);
            }
        }

        private void MarkChunk(int id)
        {
            if (_field.InCurrentSector(id)) // a piece of another sector has no cell here
            {
                _chunks[_cellOf[_field.ChunkIndex(_field.X[id], _field.Y[id], _field.Z[id])]].Dirty = true;
            }
        }

        // ------------------------------------------------------------------ far tiers

        /// <summary>From inside the windowless hall draw only what shows through the airlock (off only in tests and QA comparisons).</summary>
        public static bool DoorwayCulling = true;

        private Transform _ship;
        private ShipLayout _shipLayout;
        private V24AirlockDoor _airlock;

        /// <summary>What the ship's walls leave visible; <paramref name="shut"/>: nothing, the camera is inside and the airlock is closed.</summary>
        private V2DoorwaySight Sight(Vector3 camPos, out Vector3 shipPos, out bool shut)
        {
            shut = false;
            shipPos = Vector3.zero;
            // the cells are boxes along the world's axes: a turned ship (only in the final cutscene) is left alone
            if (!DoorwayCulling || _ship == null || !_ship.gameObject.activeInHierarchy || Quaternion.Angle(_ship.rotation, Quaternion.identity) > 0.1f)
            {
                return default;
            }

            shipPos = _ship.position;
            var p = camPos - shipPos;
            var sight = new V2DoorwaySight(p.x, p.y, p.z, _shipLayout.HalfWidth, _shipLayout.Height, _shipLayout.Length,
                PrototypeWorldBuilder.CorridorHalfWidth, PrototypeWorldBuilder.CorridorHeight, PrototypeWorldBuilder.CorridorLength);
            shut = sight.Limited && _airlock.isActiveAndEnabled && _airlock.Opening <= 0f;
            return sight;
        }

        private void LateUpdate()
        {
            if (_root == null || _chunks == null)
            {
                return;
            }

            var cam = _root.ViewCamera;
            if (cam == null || !_root.FieldVisible)
            {
                return;
            }

            _watch.Restart();
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            var camPos = cam.transform.position;
            float l1 = Lod1Distance * Lod1Distance, l2 = Lod2Distance * Lod2Distance, l3 = ProxyDistance * ProxyDistance;
            // Dirty cells are rebuilt nearest first within a small per-frame budget (a picked piece may stay drawn far away for
            // a frame or two); a cell that was never built is always built at once.
            int budget = MaxCellRebuildsPerFrame;
            for (int pass = 0; pass < 2 && budget > 0; pass++)
            {
                for (int c = 0; c < _chunks.Length && budget > 0; c++)
                {
                    var dc = _chunks[c];
                    if (dc.Dirty && dc.Built && (pass == 1 || dc.Bounds.SqrDistance(camPos) < l2))
                    {
                        RebuildChunk(c);
                        budget--;
                    }
                }
            }

            var sight = Sight(camPos, out var shipPos, out bool shut);
            for (int c = 0; c < _chunks.Length; c++)
            {
                var ch = _chunks[c];
                if (!ch.Built)
                {
                    RebuildChunk(c);
                }

                if (ch.MatN == 0 || !GeometryUtility.TestPlanesAABB(_planes, ch.Bounds))
                {
                    continue;
                }

                if (sight.Limited)
                {
                    Vector3 lo = ch.Bounds.min - shipPos, hi = ch.Bounds.max - shipPos;
                    if (shut || !sight.MayShow(lo.x, lo.y, lo.z, hi.x, hi.y, hi.z))
                    {
                        continue;
                    }
                }

                float d2 = ch.Bounds.SqrDistance(camPos);
                int lod = d2 < l1 ? 0 : (d2 < l2 ? 1 : (d2 < l3 ? 2 : 3));
                if (lod == 3 && _gpuProxies)
                {
                    System.Array.Copy(ch.Ids, 0, _visibleSlots, _visibleCount, ch.MatN);
                    _visibleCount += ch.MatN;
                    continue;
                }

                for (int s = 0; s < ch.SegN; s++)
                {
                    Append(_groups[ch.SegGroup[s]], lod, ch.Mats, ch.SegStart[s], ch.SegCount[s]);
                }
            }

            foreach (int loose in _root.LooseVisible)
            {
                if (_active.ContainsKey(loose))
                {
                    continue;
                }

                var pos = _root.PositionOf(loose);
                float d2 = (pos - camPos).sqrMagnitude;
                int lod = d2 < l1 ? 0 : (d2 < l2 ? 1 : (d2 < l3 ? 2 : 3));
                int g = _groupOf[_ledger.RootOf(loose)];
                var m = MatrixFor(loose, pos, Mathf.Max(0.08f, V2FieldLayout.RadiusFromLiters(_ledger.VolumeLitersOf(loose))), g);
                _one[0] = m;
                Append(_groups[g], lod, _one, 0, 1);
            }

            Flush();
            DrawGpuProxies();
            _visibleCount = 0;
            LastCpuMs = (float)_watch.Elapsed.TotalMilliseconds;
        }

        private readonly Matrix4x4[] _one = new Matrix4x4[1];

        private static void Append(Group g, int lod, Matrix4x4[] src, int start, int count)
        {
            int n = g.Count[lod];
            if (g.Buf[lod].Length < n + count)
            {
                var bigger = new Matrix4x4[Mathf.NextPowerOfTwo(n + count)];
                System.Array.Copy(g.Buf[lod], bigger, n);
                g.Buf[lod] = bigger;
            }

            System.Array.Copy(src, start, g.Buf[lod], n, count);
            g.Count[lod] = n + count;
        }

        private void Flush()
        {
            int drawn = 0, calls = 0;
            long triangles = 0;
            foreach (var g in _groups)
            {
                for (int lod = 0; lod < LodCount; lod++)
                {
                    int n = g.Count[lod];
                    if (n == 0)
                    {
                        continue;
                    }

                    var mesh = g.Lod[lod];
                    var mats = g.Mats[lod];
                    int subs = Mathf.Min(mesh.subMeshCount, mats.Length);
                    for (int sub = 0; sub < subs; sub++)
                    {
                        var rp = new RenderParams(mats[sub])
                        {
                            shadowCastingMode = ShadowCastingMode.Off,
                            receiveShadows = lod == 0,
                            layer = gameObject.layer,
                        };
                        for (int start = 0; start < n; start += Batch)
                        {
                            Graphics.RenderMeshInstanced(rp, mesh, sub, g.Buf[lod], Mathf.Min(Batch, n - start), start);
                            calls++;
                        }
                    }

                    drawn += n;
                    triangles += n * g.Tris[lod];
                    g.Count[lod] = 0;
                }
            }

            DrawnInstances = drawn;
            DrawCalls = calls;
            DrawnTriangles = triangles;
        }
    }
}
