using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Shows the small debris of the far sectors (M4) without one GameObject per piece:
    /// <list type="bullet">
    /// <item>near the player (<see cref="NearRadius"/>) chunks are filled with pooled <see cref="DebrisPiece"/> objects
    /// that can be grabbed and pulled by the magnet like the landing-zone debris;</item>
    /// <item>further out (up to <see cref="FarRadius"/>) the remaining pieces are drawn with GPU instancing only,
    /// no objects and no colliders;</item>
    /// <item>every sector has a beacon visible from afar, dim while the sector is closed.</item>
    /// </list>
    /// Only open sectors are streamed. Everything here is created at runtime and never saved into the scene;
    /// which pieces exist is always read from the <see cref="GameSession"/> ledger.
    /// </summary>
    public sealed class SectorStreamer : MonoBehaviour
    {
        private const int InstanceBatch = 1023;

        [SerializeField] private DebrisField field;
        [SerializeField, Tooltip("Usually the player's head (camera).")] private Transform viewer;

        [Tooltip("Metres around the player where debris becomes real, grabbable objects.")]
        [SerializeField, Range(20f, 200f)] private float nearRadius = 70f;

        [Tooltip("Metres around the player where the rest is drawn (instanced, not interactive).")]
        [SerializeField, Range(50f, 3000f)] private float farRadius = 400f;

        [Tooltip("Chunks turned into objects per frame (spreads the cost when flying in).")]
        [SerializeField, Range(1, 64)] private int chunksPerFrame = 6;

        [Tooltip("Upper limit of instanced far pieces (closest chunks first).")]
        [SerializeField, Range(1000, 200000)] private int maxFarInstances = 40000;

        [Tooltip("M14: at most this many streamed pieces are real objects (dense clusters shrink the interactive radius).")]
        [SerializeField, Range(200, 10000)] private int maxActivePieces = 1200; // M14 measured: ~7 ms CPU per 1000 objects with their fragments

        [Tooltip("M14: beyond the far ring, up to this distance every fourth piece is drawn with the coarsest mesh.")]
        [SerializeField, Range(100f, 5000f)] private float outerRadius = 1200f;

        [Tooltip("M14: upper limit of the thinned outer instances.")]
        [SerializeField, Range(1000, 100000)] private int maxOuterInstances = 25000;

        [Tooltip("How strongly each sector's colour tints its debris.")]
        [SerializeField, Range(0f, 1f)] private float tintStrength = 0.4f;

        private readonly Dictionary<long, List<DebrisPiece>> _loaded = new Dictionary<long, List<DebrisPiece>>();
        private readonly Dictionary<int, DebrisPiece> _byId = new Dictionary<int, DebrisPiece>();
        private readonly Stack<DebrisPiece> _pool = new Stack<DebrisPiece>();
        private readonly Dictionary<long, Material> _materials = new Dictionary<long, Material>();
        private readonly Dictionary<long, DebrisSpawn[]> _chunkCache = new Dictionary<long, DebrisSpawn[]>();
        private readonly Dictionary<long, FarBatch> _far = new Dictionary<long, FarBatch>();
        private readonly List<int> _tmpChunks = new List<int>();
        private readonly List<long> _wanted = new List<long>();
        private readonly HashSet<long> _keep = new HashSet<long>();
        private readonly List<long> _toUnload = new List<long>();
        private readonly List<GameObject> _beacons = new List<GameObject>();
        private readonly List<Material> _beaconMaterials = new List<Material>();
        private readonly HashSet<long> _reloadScratch = new HashSet<long>();

        private GameSession _session;
        private bool _farDirty = true;
        private Vector3 _farBuiltAt = new Vector3(float.MaxValue, 0f, 0f);
        private int _farUnlocked = -1;

        public float NearRadius => nearRadius;
        public float FarRadius => farRadius;
        public float OuterRadius => outerRadius;
        public int LoadedChunkCount => _loaded.Count;
        public int ActivePieceCount { get; private set; }

        /// <summary>Instanced pieces of the far ring (LOD1, full detail).</summary>
        public int FarInstanceCount { get; private set; }

        /// <summary>M14: thinned instances of the outer ring (LOD2, every fourth piece).</summary>
        public int OuterInstanceCount { get; private set; }

        /// <summary>M14: instances standing for whole distant clusters.</summary>
        public int AggregateInstanceCount { get; private set; }

        /// <summary>M14: radius searched for the interactive tier after the piece budget (≤ <see cref="NearRadius"/>).</summary>
        public float EffectiveNearRadius => _nearEffective;

        /// <summary>
        /// M14: every chunk whose centre is closer than this to the viewer is made of real, grabbable objects (no far-only
        /// "ghosts" next to the player): a piece at distance d in a chunk of edge e is an object when d + 0.87·e &lt; reach.
        /// It follows the piece budget: smaller in dense clusters, up to the near radius in sparse space.
        /// </summary>
        public float InteractiveReach { get; private set; }

        /// <summary>M14: instanced draw calls issued last frame (all tiers).</summary>
        public int LastDrawCalls { get; private set; }

        /// <summary>M14: milliseconds of the last ring rebuild (far + outer).</summary>
        public float LastRebuildMs { get; private set; }

        /// <summary>M14.1 (measured): at most this many pieces of the far ring get LOD1 and the A11 fragments (nearest first).</summary>
        public const int MaxDetailPieces = 4000;

        /// <summary>M14.1 diagnostics: chunks per ring tier in the last rebuild (0 = detail, 1 = far, 2 = outer).</summary>
        public readonly int[] TierChunks = new int[3];

        /// <summary>M14.1: milliseconds the interactive tier spent this frame (planning + loading chunks).</summary>
        public float LastStreamMs { get; private set; }

        public int PooledCount => _pool.Count;
        public int MaxActivePieces => maxActivePieces;

        private sealed class FarBatch
        {
            public Mesh Mesh;
            public Material Material;
            public Matrix4x4[] Matrices = new Matrix4x4[256];
            public int Count;

            public void Add(in Matrix4x4 m)
            {
                if (Count == Matrices.Length)
                {
                    System.Array.Resize(ref Matrices, Matrices.Length * 2);
                }

                Matrices[Count++] = m;
            }

            /// <summary>M14.1: appends a run of matrices with one block copy (no per-instance call).</summary>
            public void AddRange(Matrix4x4[] source, int start, int length)
            {
                if (Count + length > Matrices.Length)
                {
                    int size = Matrices.Length;
                    while (size < Count + length)
                    {
                        size *= 2;
                    }

                    System.Array.Resize(ref Matrices, size);
                }

                System.Array.Copy(source, start, Matrices, Count, length);
                Count += length;
            }
        }

        /// <summary>
        /// M14: what one chunk adds to the instanced rings, kept until the chunk's ledger page changes. M14.1: the matrices
        /// are grouped by batch into one array (segments), so a ring rebuild appends whole runs with block copies.
        /// </summary>
        private sealed class ChunkDraw
        {
            public long Stamp;
            public readonly List<FarBatch> Batches = new List<FarBatch>();   // build-time: batch of each item
            public readonly List<Matrix4x4> Matrices = new List<Matrix4x4>(); // build-time: matrix of each item
            public readonly List<int> Ids = new List<int>(); // per far piece (not fragments), for the highlight
            public readonly List<Vector3> PiecePos = new List<Vector3>();
            public readonly List<float> Radii = new List<float>();
            public int Pieces;

            // packed form used by the rebuild
            public Matrix4x4[] Packed = new Matrix4x4[0];
            public readonly List<FarBatch> SegBatch = new List<FarBatch>();
            public readonly List<int> SegStart = new List<int>();
            public readonly List<int> SegLength = new List<int>();

            public void Pack()
            {
                SegBatch.Clear();
                SegStart.Clear();
                SegLength.Clear();
                if (Packed.Length < Matrices.Count)
                {
                    Packed = new Matrix4x4[Matrices.Count];
                }

                int n = 0;
                for (int i = 0; i < Batches.Count; i++)
                {
                    var b = Batches[i];
                    if (SegBatch.Contains(b))
                    {
                        continue;
                    }

                    int start = n;
                    for (int j = i; j < Batches.Count; j++)
                    {
                        if (Batches[j] == b)
                        {
                            Packed[n++] = Matrices[j];
                        }
                    }

                    SegBatch.Add(b);
                    SegStart.Add(start);
                    SegLength.Add(n - start);
                }

                Batches.Clear();
                Matrices.Clear();
            }
        }

        /// <summary>M14.1: chunks of the rings, nearest first, cached until the viewer moved (loads only re-filter it).</summary>
        private struct RingEntry
        {
            public int Sector;
            public int Chunk;
            public float DistanceSqr;
        }

        private readonly List<RingEntry> _ring = new List<RingEntry>();
        private Vector3 _ringBuiltAt = new Vector3(float.MaxValue, 0f, 0f);
        private int _ringUnlocked = -1;
        private static readonly IComparer<RingEntry> ByRingDistance = Comparer<RingEntry>.Create((a, b) => a.DistanceSqr.CompareTo(b.DistanceSqr));

        /// <summary>M14.1: milliseconds of chunk loading allowed per frame in the interactive tier (at least one chunk).</summary>
        public const float LoadBudgetMs = 2f;

        private readonly Dictionary<long, ChunkDraw> _farChunks = new Dictionary<long, ChunkDraw>();
        private readonly Dictionary<long, ChunkDraw> _midChunks = new Dictionary<long, ChunkDraw>();
        private readonly Dictionary<long, ChunkDraw> _outerChunks = new Dictionary<long, ChunkDraw>();

        /// <summary>M14 (measured): inside this distance the far ring keeps LOD1 meshes and the A11 fragments; beyond it LOD2, no fragments.</summary>
        public const float FarDetailRadius = 110f;

        /// <summary>M14 (measured): chunk contributions built per ring rebuild at most; the rest follows next frames (no 100 ms hitches).</summary>
        public const int ChunkBuildsPerRebuild = 160;

        private int _buildsLeft;
        private float _nearEffective = 70f;
        private float _streamTimer;
        private Vector3 _streamedAt = new Vector3(float.MaxValue, 0f, 0f);
        private long _farVersion = -1;
        private float _farAge;
        private long _aggVersion = -1;
        private Vector3 _aggBuiltAt = new Vector3(float.MaxValue, 0f, 0f);
        private readonly List<FarBatch> _aggBatches = new List<FarBatch>();
        private readonly Dictionary<long, FarBatch> _agg = new Dictionary<long, FarBatch>();

        public void Setup(DebrisField debrisField, Transform viewerTransform)
        {
            field = debrisField;
            viewer = viewerTransform;
        }

        /// <summary>A9 graphics presets: how far / how many non-interactive far pieces are drawn (near radius untouched).</summary>
        public void SetFarDrawing(float far, int maxInstances)
        {
            farRadius = Mathf.Max(nearRadius, far);
            maxFarInstances = Mathf.Max(1000, maxInstances);
            _farDirty = true;
        }

        public void SetRadii(float near, float far)
        {
            nearRadius = Mathf.Max(1f, near);
            farRadius = Mathf.Max(nearRadius, far);
            _nearEffective = nearRadius;
            _farDirty = true;
        }

        /// <summary>M14: piece budget of the interactive tier and the outer ring (graphics presets, stress tests).</summary>
        public void SetBudgets(int activePieces, float outer, int outerInstances)
        {
            maxActivePieces = Mathf.Max(100, activePieces);
            outerRadius = Mathf.Max(farRadius, outer);
            maxOuterInstances = Mathf.Max(0, outerInstances);
            _farDirty = true;
        }

        /// <summary>Starts streaming for a (new or loaded) session; everything from the previous one is dropped.</summary>
        public void Bind(GameSession session)
        {
            UnloadAll();
            _chunkCache.Clear();
            _farChunks.Clear();
            _midChunks.Clear();
            _outerChunks.Clear();
            _session = session;
            _farDirty = true;
            _aggVersion = -1;
            _nearEffective = nearRadius;
            _streamedAt = new Vector3(float.MaxValue, 0f, 0f);
            BuildBeacons();
        }

        /// <summary>A streamed piece near the player, or null.</summary>
        public DebrisPiece Get(int id) => _byId.TryGetValue(id, out var piece) ? piece : null;

        /// <summary>A12: the streamed pieces that are real objects now (no allocation when enumerated).</summary>
        public Dictionary<int, DebrisPiece>.ValueCollection ActivePieces => _byId.Values;

        /// <summary>A12: a far (instanced, not yet streamed-in) piece near enough for the debris highlight.</summary>
        public struct FarPiece
        {
            public int Id;
            public Vector3 Position;
            public float Radius;
        }

        private readonly List<FarPiece> _farNearby = new List<FarPiece>();

        /// <summary>A12: far pieces within <see cref="HighlightRadius"/> (+ margin) of where the far ring was last rebuilt.</summary>
        public IReadOnlyList<FarPiece> FarNearby => _farNearby;

        /// <summary>A12: set by the debris highlighter; 0 = do not collect far pieces.</summary>
        public float HighlightRadius { get; set; }

        /// <summary>Something changed what floats in space (death, unlock, debug): redraw the far ring.</summary>
        public void MarkFarDirty() => _farDirty = true;

        /// <summary>Pieces returned to space (death): reload their chunks so they reappear where they were.</summary>
        public void OnReturned(IReadOnlyList<int> ids)
        {
            if (_session == null)
            {
                return;
            }

            // M11: each loaded chunk is reloaded once, not once per returned piece (30 pieces of one chunk
            // used to rebuild that chunk 30 times in the frame of the death).
            _reloadScratch.Clear();
            foreach (int id in ids)
            {
                int sector = _session.SectorOf(id);
                var layout = _session.GetSectorLayout(sector);
                if (layout == null || !layout.IsSmallId(id))
                {
                    continue;
                }

                int chunk = layout.ChunkOfId(id);
                long key = Key(sector, chunk);
                if (_loaded.ContainsKey(key) && _reloadScratch.Add(key))
                {
                    Unload(key);
                    Load(sector, chunk);
                }
            }

            _reloadScratch.Clear();
            _farDirty = true;
        }

        /// <summary>Loads every chunk around the viewer at once (tests, teleports).</summary>
        public void StreamNow()
        {
            // the effective radius settles within a few plans (from the same start, so the same place gives the same set)
            _nearEffective = nearRadius;
            for (int i = 0; i < 8; i++)
            {
                Stream(int.MaxValue);
            }

            _streamedAt = viewer != null ? viewer.position : _streamedAt;
        }

        private void LateUpdate()
        {
            if (_session == null || viewer == null)
            {
                return;
            }

            // M14: the interactive tier is re-planned 10 times a second or after 2 m of travel (dense clusters hold
            // thousands of cells within the near radius; asking the spatial hash every frame is wasted work)
            _streamTimer -= Time.deltaTime;
            if (_streamTimer <= 0f || (viewer.position - _streamedAt).sqrMagnitude > 4f)
            {
                _streamedAt = viewer.position;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                using (PmStream.Auto())
                {
                    _streamTimer = Stream(chunksPerFrame) ? 0f : 0.1f; // more to load: keep going next frame
                }

                LastStreamMs = (float)sw.Elapsed.TotalMilliseconds;
            }
            else
            {
                LastStreamMs = 0f;
            }

            using (PmSpin.Auto())
            {
                SpinPieces(Time.deltaTime);
            }

            using (PmBeacons.Auto())
            {
                UpdateBeacons();
            }

            using (PmFar.Auto())
            {
                DrawFar();
            }
        }

        // full pass D: profiler markers (development players only; no cost in release builds)
        private static readonly Unity.Profiling.ProfilerMarker PmStream = new Unity.Profiling.ProfilerMarker("SC.Streamer.Stream");
        private static readonly Unity.Profiling.ProfilerMarker PmSpin = new Unity.Profiling.ProfilerMarker("SC.Streamer.SpinPieces");
        private static readonly Unity.Profiling.ProfilerMarker PmBeacons = new Unity.Profiling.ProfilerMarker("SC.Streamer.Beacons");
        private static readonly Unity.Profiling.ProfilerMarker PmFar = new Unity.Profiling.ProfilerMarker("SC.Streamer.DrawFar");
        private static readonly Unity.Profiling.ProfilerMarker PmRebuildFar = new Unity.Profiling.ProfilerMarker("SC.Streamer.RebuildFar");
        private static readonly Unity.Profiling.ProfilerMarker PmAggregates = new Unity.Profiling.ProfilerMarker("SC.Streamer.RebuildAggregates");

        private void OnDestroy()
        {
            UnloadAll();
            foreach (var m in _materials.Values)
            {
                Destroy(m);
            }

            foreach (var m in _beaconMaterials)
            {
                Destroy(m);
            }

            _materials.Clear();
            _beaconMaterials.Clear();
        }

        // ------------------------------------------------------------------ near: pooled objects

        private readonly List<(long key, float dist)> _candidates = new List<(long key, float dist)>();

        /// <summary>
        /// Interactive tier. Chunks within the (effective) near radius become objects, nearest first, until the piece
        /// budget is spent; the rest stays instanced. In dense clusters the effective radius shrinks so the hash query
        /// stays small, in sparse space it grows back to <see cref="NearRadius"/>. Returns true when chunks are still
        /// waiting to be loaded.
        /// </summary>
        private bool Stream(int budget)
        {
            if (_session == null || viewer == null)
            {
                return false;
            }

            Float3 pos = viewer.position.ToFloat3();
            _candidates.Clear();
            int candidatePieces = 0;
            for (int k = 1; k < _session.SectorCount; k++)
            {
                if (!_session.IsSectorUnlocked(k))
                {
                    continue;
                }

                var layout = _session.GetSectorLayout(k);
                if (layout.DistanceToBounds(pos) > _nearEffective + layout.MaxChunkEdge)
                {
                    continue;
                }

                _tmpChunks.Clear();
                layout.ChunksWithin(pos, _nearEffective, _tmpChunks);
                foreach (int c in _tmpChunks)
                {
                    _candidates.Add((Key(k, c), (layout.ChunkCenter(c) - pos).SqrMagnitude));
                }

                candidatePieces += _tmpChunks.Count * layout.PiecesPerChunk;
            }

            // adapt the radius to the budget for the next plan (hysteresis: shrink fast, grow slowly)
            if (candidatePieces > maxActivePieces * 2)
            {
                _nearEffective = Mathf.Max(12f, _nearEffective * 0.8f);
            }
            else if (candidatePieces < maxActivePieces && _nearEffective < nearRadius)
            {
                _nearEffective = Mathf.Min(nearRadius, _nearEffective * 1.1f + 1f);
            }

            _candidates.Sort((a, b) => a.dist.CompareTo(b.dist));
            _keep.Clear();
            _wanted.Clear();
            int pieces = 0;
            float reach = _nearEffective; // the first chunk left out (by budget) bounds the guaranteed radius
            foreach (var (key, dist) in _candidates)
            {
                var layout = _session.GetSectorLayout(SectorOf(key));
                int n = _loaded.TryGetValue(key, out var list) ? list.Count : layout.PiecesPerChunk;
                if (pieces + n > maxActivePieces && pieces > 0)
                {
                    reach = Mathf.Min(reach, Mathf.Sqrt(dist));
                    break;
                }

                pieces += n;
                _keep.Add(key);
                if (list == null)
                {
                    _wanted.Add(key);
                }
            }

            _toUnload.Clear();
            foreach (long key in _loaded.Keys)
            {
                if (!_keep.Contains(key))
                {
                    _toUnload.Add(key);
                }
            }

            foreach (long key in _toUnload)
            {
                Unload(key);
            }

            // M14.1: chunks are made into objects nearest first within a time budget per frame (at least one), not a
            // fixed count: a dense cell of 20 pieces with fragments costs much more than a sparse one
            int count = 0;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            bool unlimited = budget == int.MaxValue;
            while (count < _wanted.Count && (unlimited || count == 0 || watch.Elapsed.TotalMilliseconds < LoadBudgetMs))
            {
                Load(SectorOf(_wanted[count]), ChunkOf(_wanted[count]));
                count++;
            }

            InteractiveReach = count == _wanted.Count ? reach : 0f;

            if (_toUnload.Count > 0 || count > 0)
            {
                _farDirty = true;
            }

            return _wanted.Count > count;
        }
        private float DistanceTo(long key, Float3 pos)
        {
            var layout = _session.GetSectorLayout(SectorOf(key));
            return (layout.ChunkCenter(ChunkOf(key)) - pos).SqrMagnitude;
        }

        private void Load(int sector, int chunk)
        {
            var layout = _session.GetSectorLayout(sector);
            var pieces = new List<DebrisPiece>(layout.PiecesPerChunk);
            foreach (var s in Spawns(sector, chunk))
            {
                if (_session.Ledger.GetLocation(s.Id) != DebrisLocation.World)
                {
                    continue;
                }

                var piece = TakePiece();
                var t = piece.transform;
                t.localPosition = s.Position.ToVector3();
                t.localRotation = Quaternion.Euler(s.EulerDegrees.ToVector3());
                t.localScale = Vector3.one * s.Scale;
                var mesh = field != null ? field.MeshFor(s.TypeIndex, s.Id) : ProceduralMeshes.Fallback(s.TypeIndex);
                piece.GetComponent<MeshFilter>().sharedMesh = mesh;
                piece.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(sector, s.TypeIndex);
                bool dressed = DebrisCluster.Dress(t, s.Id, field, MaterialFor(sector, s.TypeIndex));
                // A12: pooled colliders are refitted to the model they show now (a pooled bolt can become a tank).
                DebrisCluster.FitCollider(piece.GetComponent<SphereCollider>(), mesh, dressed, field != null ? field.FragmentModelRadius : 0.5f);
                piece.name = "Streamed_" + s.Id;
                piece.Setup(s.Id, s.SpinDegreesPerSecond.ToVector3());
                piece.ResetDetail(); // M15.3: the detail LOD of this pooled object starts over
                piece.gameObject.SetActive(true);
                pieces.Add(piece);
                _byId[s.Id] = piece;
            }

            _loaded[Key(sector, chunk)] = pieces;
            ActivePieceCount += pieces.Count;
        }

        private void Unload(long key)
        {
            if (!_loaded.TryGetValue(key, out var pieces))
            {
                return;
            }

            foreach (var piece in pieces)
            {
                if (piece == null)
                {
                    continue;
                }

                _byId.Remove(piece.DebrisId);
                piece.gameObject.SetActive(false);
                _pool.Push(piece);
            }

            ActivePieceCount -= pieces.Count;
            _loaded.Remove(key);
        }

        private void UnloadAll()
        {
            var keys = new List<long>(_loaded.Keys);
            foreach (long key in keys)
            {
                Unload(key);
            }

            _byId.Clear();
            ActivePieceCount = 0;
        }

        private DebrisPiece TakePiece()
        {
            while (_pool.Count > 0)
            {
                var pooled = _pool.Pop();
                if (pooled != null)
                {
                    return pooled;
                }
            }

            var go = new GameObject("Streamed");
            go.layer = gameObject.layer;
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>();
            var col = go.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 0.75f;
            return go.AddComponent<DebrisPiece>();
        }

        private void SpinPieces(float dt)
        {
            // M15.3: the same pass sets the near-tier detail LOD by projected size (no extra iteration)
            var cam = _camera != null ? _camera : (_camera = viewer != null ? viewer.GetComponent<Camera>() : null);
            float pixelsPerMetreAtOneMetre = cam != null ? Screen.height / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) : 1000f;
            Vector3 eye = viewer != null ? viewer.position : Vector3.zero;
            bool lodOn = NearDetailLod;
            foreach (var pieces in _loaded.Values)
            {
                foreach (var p in pieces)
                {
                    if (p != null && p.gameObject.activeSelf)
                    {
                        p.Spin(dt);
                        if (!lodOn)
                        {
                            p.SetDetail(2);
                            continue;
                        }

                        float d = Mathf.Max(0.5f, (p.transform.position - eye).magnitude);
                        float px = p.transform.lossyScale.x * PieceRadiusMetres * pixelsPerMetreAtOneMetre / d;
                        p.SetDetail(DetailFor(px, p.DetailLevel));
                    }
                }
            }
        }

        private Camera _camera;

        /// <summary>M15.3: on (default) — fragments and shadows of the near tier follow the projected size.</summary>
        public static bool NearDetailLod = true;

        /// <summary>Nominal piece radius at scale 1 (metres); the meshes are about a metre across.</summary>
        public const float PieceRadiusMetres = 0.5f;

        /// <summary>Projected radius (pixels) above which the tiny fragments are drawn; below, they would be 1–3 px.</summary>
        public const float FragmentsPx = 40f;

        /// <summary>Projected radius (pixels) above which the piece casts a shadow.</summary>
        public const float ShadowPx = 14f;

        /// <summary>Hysteresis: a level changes only after the size passed its threshold by this factor (no flicker).</summary>
        public const float Hysteresis = 1.15f;

        /// <summary>The level for a projected radius, with hysteresis around the current level.</summary>
        public static int DetailFor(float px, int current)
        {
            int raw = px >= FragmentsPx ? 2 : px >= ShadowPx ? 1 : 0;
            if (current < 0 || raw == current)
            {
                return raw;
            }

            // going up needs the size to be clearly above the threshold, going down clearly below
            float up = current == 0 ? ShadowPx : FragmentsPx;
            float down = current == 2 ? FragmentsPx : ShadowPx;
            if (raw > current)
            {
                return px >= up * Hysteresis ? raw : current;
            }

            return px <= down / Hysteresis ? raw : current;
        }

        /// <summary>Tests and the stress probe: pieces at each detail level now.</summary>
        public void CountDetail(int[] into)
        {
            into[0] = into[1] = into[2] = 0;
            foreach (var pieces in _loaded.Values)
            {
                foreach (var p in pieces)
                {
                    if (p != null && p.gameObject.activeSelf && p.DetailLevel >= 0)
                    {
                        into[p.DetailLevel]++;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ far: instancing only

        private void DrawFar()
        {
            Vector3 pos = viewer.position;
            int unlocked = _session.UnlockedSectorCount;
            _farAge += Time.deltaTime;

            // far pieces change without the player too (drones, beacons, the vessel): look again twice a second
            bool ledgerMoved = _session.Ledger.Version != _farVersion && _farAge > 0.5f;
            if (_farDirty || ledgerMoved || unlocked != _farUnlocked || (pos - _farBuiltAt).sqrMagnitude > 100f)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                using (PmRebuildFar.Auto())
                {
                    RebuildFar(pos);
                }

                LastRebuildMs = (float)watch.Elapsed.TotalMilliseconds;
                _farUnlocked = unlocked;
                _farBuiltAt = pos;
                _farDirty = false;
                _farVersion = _session.Ledger.Version;
                _farAge = 0f;
            }

            if (_session.Ledger.Version != _aggVersion && _farAge < 0.01f || (pos - _aggBuiltAt).sqrMagnitude > 2500f || _aggVersion < 0)
            {
                using (PmAggregates.Auto())
                {
                    RebuildAggregates(pos);
                }

                _aggVersion = _session.Ledger.Version;
                _aggBuiltAt = pos;
            }

            int calls = 0;
            var bounds = new Bounds(pos, Vector3.one * (outerRadius * 2f + 2000f));
            foreach (var batch in _far.Values)
            {
                calls += Draw(batch, bounds);
            }

            foreach (var batch in _aggBatches)
            {
                calls += Draw(batch, bounds);
            }

            LastDrawCalls = calls;
        }

        private int Draw(FarBatch batch, Bounds bounds)
        {
            if (batch.Count == 0 || batch.Mesh == null || batch.Material == null)
            {
                return 0;
            }

            var rp = new RenderParams(batch.Material)
            {
                worldBounds = bounds,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                layer = gameObject.layer,
            };
            int calls = 0;
            for (int start = 0; start < batch.Count; start += InstanceBatch)
            {
                Graphics.RenderMeshInstanced(rp, batch.Mesh, 0, batch.Matrices, Mathf.Min(InstanceBatch, batch.Count - start), start);
                calls++;
            }

            return calls;
        }

        /// <summary>
        /// Far ring (LOD1, every piece, with the A11 fragment aggregates) and outer ring (LOD2, every fourth piece a bit
        /// bigger). Each chunk's contribution is cached and rebuilt only when its ledger page changed, so moving through a
        /// dense sector costs a copy of matrices, not a regeneration of every piece.
        /// </summary>
        private void RebuildFar(Vector3 viewerPos)
        {
            foreach (var batch in _far.Values)
            {
                batch.Count = 0;
            }

            FarInstanceCount = 0;
            OuterInstanceCount = 0;
            _farNearby.Clear();
            float hlRadius = HighlightRadius > 0f ? HighlightRadius + 15f : 0f; // the ring is rebuilt every 10 m of travel
            float hlSqr = hlRadius * hlRadius;
            Float3 pos = viewerPos.ToFloat3();
            if (_farChunks.Count > 30000)
            {
                _farChunks.Clear();
            }

            if (_outerChunks.Count > 30000)
            {
                _outerChunks.Clear();
            }

            if (_midChunks.Count > 30000)
            {
                _midChunks.Clear();
            }

            _buildsLeft = ChunkBuildsPerRebuild;
            float detailSqr = FarDetailRadius * FarDetailRadius;
            TierChunks[0] = TierChunks[1] = TierChunks[2] = 0;
            int detailPieces = 0;

            // M14.1: the sorted chunk list is rebuilt only after 10 m of travel (or an unlock); loads, unloads and ledger
            // changes re-use it, so those rebuilds are just block copies of cached chunk contributions
            int unlocked = _session.UnlockedSectorCount;
            if ((viewerPos - _ringBuiltAt).sqrMagnitude > 100f || unlocked != _ringUnlocked)
            {
                _ringBuiltAt = viewerPos;
                _ringUnlocked = unlocked;
                _ring.Clear();
                for (int k = 1; k < _session.SectorCount; k++)
                {
                    if (!_session.IsSectorUnlocked(k))
                    {
                        continue;
                    }

                    var layout = _session.GetSectorLayout(k);
                    if (layout.DistanceToBounds(pos) > outerRadius)
                    {
                        continue;
                    }

                    _tmpChunks.Clear();
                    layout.ChunksWithin(pos, outerRadius, _tmpChunks);
                    foreach (int c in _tmpChunks)
                    {
                        _ring.Add(new RingEntry { Sector = k, Chunk = c, DistanceSqr = (layout.ChunkCenter(c) - pos).SqrMagnitude });
                    }
                }

                _ring.Sort(ByRingDistance);
            }

            float farSqr = farRadius * farRadius;
            for (int i = 0; i < _ring.Count; i++)
            {
                var e = _ring[i];
                long key = Key(e.Sector, e.Chunk);
                if (_loaded.ContainsKey(key))
                {
                    continue; // real objects there
                }

                bool far = e.DistanceSqr <= farSqr && FarInstanceCount < maxFarInstances;
                if (!far && OuterInstanceCount >= maxOuterInstances)
                {
                    break; // sorted by distance: everything after is further
                }

                // the detail tier (LOD1 + fragments) is a budget of the nearest pieces, not a radius: in a dense junkyard
                // the 110 m ball alone holds ~20 000 pieces, which would cost ~40 M triangles
                int tier = !far ? 2 : e.DistanceSqr <= detailSqr && detailPieces < MaxDetailPieces ? 0 : 1;
                TierChunks[tier]++;
                var draw = ChunkFor(e.Sector, e.Chunk, tier);
                if (draw == null)
                {
                    _farDirty = true; // build budget spent: this chunk comes in a following frame
                    continue;
                }

                for (int sgm = 0; sgm < draw.SegBatch.Count; sgm++)
                {
                    draw.SegBatch[sgm].AddRange(draw.Packed, draw.SegStart[sgm], draw.SegLength[sgm]);
                }

                if (tier == 0)
                {
                    detailPieces += draw.Pieces;
                }

                if (far)
                {
                    FarInstanceCount += draw.Pieces;
                    if (hlRadius > 0f)
                    {
                        for (int p = 0; p < draw.Ids.Count; p++)
                        {
                            // M14: chunks come nearest first; beyond the cap the highlighter would drop them anyway
                            Vector3 pp = draw.PiecePos[p];
                            if (_farNearby.Count < MaxFarNearby && (pp - viewerPos).sqrMagnitude <= hlSqr)
                            {
                                _farNearby.Add(new FarPiece { Id = draw.Ids[p], Position = pp, Radius = draw.Radii[p] });
                            }
                        }
                    }
                }
                else
                {
                    OuterInstanceCount += draw.Pieces;
                }
            }
        }
        /// <summary>Far variants: a spread subset (instanced batches are per mesh, 170+ looks would cost a draw call each).</summary>
        private static int SubsetVariant(int variant, int count, int subset)
            => count <= subset ? variant : (variant % subset) * count / subset;

        /// <summary>tier 0 = far ring up close (LOD1 + fragments), 1 = far ring (LOD2), 2 = outer ring (LOD2, every fourth piece).</summary>
        private ChunkDraw ChunkFor(int sector, int chunk, int tier)
        {
            bool far = tier < 2;
            var cache = tier == 0 ? _farChunks : tier == 1 ? _midChunks : _outerChunks;
            long key = Key(sector, chunk);
            var layout = _session.GetSectorLayout(sector);
            long stamp = _session.Ledger.PageStamp(layout.IdOf(chunk, 0));
            if (cache.TryGetValue(key, out var draw) && draw.Stamp == stamp)
            {
                return draw;
            }

            if (_buildsLeft <= 0)
            {
                return draw; // stale is better than a hole; null when never built
            }

            _buildsLeft--;
            draw = draw ?? new ChunkDraw();
            draw.Stamp = stamp;
            draw.Batches.Clear();
            draw.Matrices.Clear();
            draw.Ids.Clear();
            draw.PiecePos.Clear();
            draw.Radii.Clear();
            draw.Batches.Clear();
            draw.Matrices.Clear();
            draw.Pieces = 0;
            foreach (var s in Spawns(sector, chunk))
            {
                if (_session.Ledger.GetLocation(s.Id) != DebrisLocation.World)
                {
                    continue;
                }

                int slot = s.Id - layout.IdOf(chunk, 0);
                if (!far && (slot & 3) != 0)
                {
                    continue; // outer ring: every fourth piece stands for its neighbours
                }

                int count = VariantCount(s.TypeIndex);
                int variant = ArtLibrary.VariantIndex(s.Id, count);
                var batch = tier == 0 ? Batch(sector, s.TypeIndex, SubsetVariant(variant, count, 12))
                    : Batch(sector, s.TypeIndex, SubsetVariant(variant, count, 6), FarLod + 1);
                float scale = far ? s.Scale : s.Scale * 1.6f;
                var m = Matrix4x4.TRS(s.Position.ToVector3(), Quaternion.Euler(s.EulerDegrees.ToVector3()), Vector3.one * scale);
                draw.Batches.Add(batch);
                draw.Matrices.Add(m);
                draw.Pieces++;
                if (!far)
                {
                    continue;
                }

                draw.Ids.Add(s.Id);
                draw.PiecePos.Add(s.Position.ToVector3());
                draw.Radii.Add(DebrisCluster.MeshRadius(batch.Mesh) * s.Scale);
                if (tier == 0 && ArtLibrary.Active != null && field != null)
                {
                    // A11: the piece's visual aggregate (tiny fragments), LOD2, same logical object; only up close
                    int n = DebrisCluster.Count(s.Id);
                    float pieceRadius = DebrisCluster.MeshRadius(field.MeshFor(s.TypeIndex, s.Id));
                    for (int i = 0; i < n; i++)
                    {
                        var frag = DebrisCluster.Get(s.Id, i, field.VariantCount, pieceRadius);
                        draw.Batches.Add(Batch(sector, frag.Type, SubsetVariant(frag.Variant, VariantCount(frag.Type), 4), FarLod + 1));
                        draw.Matrices.Add(m * Matrix4x4.TRS(frag.Offset, frag.Rotation, Vector3.one * frag.Scale));
                    }
                }
            }

            draw.Pack();
            cache[key] = draw;
            return draw;
        }

        /// <summary>
        /// M14 tier 4: a whole cluster beyond the outer ring is drawn as a sparse cloud of big coarse pieces whose number
        /// follows the cluster's remaining debris (a cleaned cluster fades out). Wreck halos and the fine field are left
        /// to the beacons and the wrecks themselves.
        /// </summary>
        private void RebuildAggregates(Vector3 viewerPos)
        {
            foreach (var b in _aggBatches)
            {
                b.Count = 0;
            }

            AggregateInstanceCount = 0;
            Float3 pos = viewerPos.ToFloat3();
            for (int k = 1; k < _session.SectorCount; k++)
            {
                var layout = _session.GetSectorLayout(k);
                if (!_session.IsSectorUnlocked(k) || !layout.IsClustered)
                {
                    continue;
                }

                foreach (var c in layout.Clusters)
                {
                    if (c.Shape == ClusterShape.FineField || c.ChunkCount == 0 || (c.Center - pos).Magnitude - c.Extent < outerRadius)
                    {
                        continue;
                    }

                    double remaining = _session.ClusterRemainingFraction(k, c.Index);
                    int n = Mathf.RoundToInt((float)(Mathf.Clamp(c.InitialPieces / 150, 12, 160) * remaining));
                    float size = Mathf.Clamp(c.CellSize * 0.45f, 1.2f, 6f);
                    for (int i = 0; i < n; i++)
                    {
                        uint h = Hash((uint)(k * 7919 + c.Index * 104729 + i * 31));
                        int chunk = c.FirstChunk + (int)(h % (uint)c.ChunkCount);
                        float edge = layout.ChunkEdge(chunk);
                        var p = layout.ChunkCenter(chunk).ToVector3()
                                + new Vector3(Frac(h >> 8) - 0.5f, Frac(h >> 14) - 0.5f, Frac(h >> 20) - 0.5f) * edge;
                        int type = layout.TypeIndexOf(layout.IdOf(chunk, (int)(h >> 3) % layout.PiecesPerChunk));
                        var batch = AggBatch(k, type, (int)((h >> 11) % (uint)Mathf.Clamp(VariantCount(type), 1, 3)));
                        batch.Add(Matrix4x4.TRS(p, Quaternion.Euler(h % 360, (h >> 9) % 360, (h >> 18) % 360), Vector3.one * size));
                        AggregateInstanceCount++;
                    }
                }
            }
        }

        private FarBatch AggBatch(int sector, int type, int variant)
        {
            long key = Key(sector, type * 64 + variant);
            if (!_agg.TryGetValue(key, out var batch))
            {
                var mesh = field != null ? field.VariantMesh(type, variant, FarLod + 1) : ProceduralMeshes.Fallback(type);
                batch = new FarBatch { Mesh = mesh, Material = MaterialFor(sector, type) };
                _agg[key] = batch;
                _aggBatches.Add(batch);
            }

            return batch;
        }

        private static uint Hash(uint x)
        {
            x ^= x >> 16;
            x *= 0x7feb352d;
            x ^= x >> 15;
            x *= 0x846ca68b;
            x ^= x >> 16;
            return x;
        }

        private static float Frac(uint h) => (h & 0x3FF) / 1023f;
        /// <summary>
        /// One instanced batch per sector, type and visual variant. Far pieces use the variant's LOD1 mesh
        /// (they are at least <see cref="NearRadius"/> away), which roughly halves the far triangle count.
        /// </summary>
        private FarBatch Batch(int sector, int type, int variant, int lod = FarLod)
        {
            long key = Key(sector, lod * 4096 + type * 64 + variant);
            if (!_far.TryGetValue(key, out var batch))
            {
                var mesh = field != null ? field.VariantMesh(type, variant, lod) : ProceduralMeshes.Fallback(type);
                batch = new FarBatch { Mesh = mesh, Material = MaterialFor(sector, type) };
                _far[key] = batch;
            }

            return batch;
        }

        /// <summary>M14: far pieces handed to the highlighter at most (it outlines a few hundred anyway).</summary>
        public const int MaxFarNearby = 3000;

        /// <summary>LOD level of the meshes drawn in the far ring.</summary>
        public const int FarLod = 1;

        private int VariantCount(int type) => field != null ? field.VariantCount(type) : 1;

        private DebrisSpawn[] Spawns(int sector, int chunk)
        {
            long key = Key(sector, chunk);
            if (!_chunkCache.TryGetValue(key, out var spawns))
            {
                if (_chunkCache.Count > 8192)
                {
                    _chunkCache.Clear();
                }

                spawns = _session.GetSectorLayout(sector).GenerateChunk(chunk);
                _chunkCache[key] = spawns;
            }

            return spawns;
        }

        // ------------------------------------------------------------------ look

        /// <summary>Runtime copy of the debris material, tinted with the sector colour and set up for instancing.</summary>
        private Material MaterialFor(int sector, int type)
        {
            var source = field != null ? field.MaterialFor(type) : RuntimeMaterials.Debris(type);
            // A9: with the shared art atlas every type uses the same source material, so one tinted copy per
            // sector is enough (fewer materials, better SRP batching); prototype materials stay per type.
            var art = ArtLibrary.Active;
            long key = art != null && source == art.Atlas ? Key(sector, int.MaxValue) : Key(sector, type);
            if (_materials.TryGetValue(key, out var mat) && mat != null)
            {
                return mat;
            }

            mat = new Material(source) { name = source.name + "_" + sector, enableInstancing = true, hideFlags = HideFlags.DontSave };
            var tint = SectorColor(sector);
            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", Color.Lerp(mat.GetColor("_BaseColor"), tint, tintStrength));
            }
            else if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", Color.Lerp(mat.GetColor("_Color"), tint, tintStrength));
            }

            _materials[key] = mat;
            return mat;
        }

        private Color SectorColor(int sector)
        {
            var def = _session.GetSectorLayout(sector).Definition;
            return new Color(def.TintR, def.TintG, def.TintB);
        }

        private void BuildBeacons()
        {
            foreach (var b in _beacons)
            {
                if (b != null)
                {
                    Destroy(b);
                }
            }

            _beacons.Clear();

            // M11: the materials of the previous session go too. They used to stay in the list, so after
            // "New game" UpdateBeacons coloured the old materials (index i) and the new beacons kept the
            // "open" colour forever; every new game also leaked one material per sector.
            foreach (var m in _beaconMaterials)
            {
                if (m != null)
                {
                    Destroy(m);
                }
            }

            _beaconMaterials.Clear();
            for (int k = 1; k < _session.SectorCount; k++)
            {
                var layout = _session.GetSectorLayout(k);
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "SectorBeacon_" + layout.Definition.Id;
                DestroyImmediate(go.GetComponent<Collider>());
                go.layer = gameObject.layer;
                go.transform.SetParent(transform, false);
                go.transform.position = (layout.Center + new Float3(0f, layout.Definition.HalfHeightMeters + 12f, 0f)).ToVector3();
                go.transform.localScale = Vector3.one * 6f;
                var mat = RuntimeMaterials.CreateUnlit("Beacon_" + layout.Definition.Id, SectorColor(k));
                mat.hideFlags = HideFlags.DontSave;
                _beaconMaterials.Add(mat);
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                _beacons.Add(go);
            }

            UpdateBeacons();
        }

        private void UpdateBeacons()
        {
            for (int i = 0; i < _beacons.Count; i++)
            {
                int k = i + 1;
                var go = _beacons[i];
                if (go == null)
                {
                    continue;
                }

                bool open = _session.IsSectorUnlocked(k);
                float pulse = open ? 1f : 0.55f + 0.15f * Mathf.Sin(Time.time * 2f);
                var c = open ? SectorColor(k) : new Color(0.35f, 0.35f, 0.4f);
                var mat = _beaconMaterials[i];
                if (mat.HasProperty("_BaseColor"))
                {
                    mat.SetColor("_BaseColor", c * pulse);
                }
                else if (mat.HasProperty("_Color"))
                {
                    mat.SetColor("_Color", c * pulse);
                }
            }
        }

        private static long Key(int a, int b) => ((long)a << 32) | (uint)b;

        private static int SectorOf(long key) => (int)(key >> 32);

        private static int ChunkOf(long key) => (int)(key & 0xFFFFFFFF);
    }
}
