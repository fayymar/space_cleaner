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
        public int LoadedChunkCount => _loaded.Count;
        public int ActivePieceCount { get; private set; }
        public int FarInstanceCount { get; private set; }
        public int PooledCount => _pool.Count;

        private sealed class FarBatch
        {
            public Mesh Mesh;
            public Material Material;
            public Matrix4x4[] Matrices = new Matrix4x4[256];
            public int Count;
        }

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
            _farDirty = true;
        }

        /// <summary>Starts streaming for a (new or loaded) session; everything from the previous one is dropped.</summary>
        public void Bind(GameSession session)
        {
            UnloadAll();
            _chunkCache.Clear();
            _session = session;
            _farDirty = true;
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
            Stream(int.MaxValue);
        }

        private void LateUpdate()
        {
            if (_session == null || viewer == null)
            {
                return;
            }

            Stream(chunksPerFrame);
            SpinPieces(Time.deltaTime);
            UpdateBeacons();
            DrawFar();
        }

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

        private void Stream(int budget)
        {
            if (_session == null || viewer == null)
            {
                return;
            }

            Float3 pos = viewer.position.ToFloat3();
            _wanted.Clear();
            _keep.Clear();
            for (int k = 1; k < _session.SectorCount; k++)
            {
                if (!_session.IsSectorUnlocked(k))
                {
                    continue;
                }

                var layout = _session.GetSectorLayout(k);
                if (layout.DistanceToBounds(pos) > nearRadius + layout.ChunkSize)
                {
                    continue;
                }

                _tmpChunks.Clear();
                layout.ChunksWithin(pos, nearRadius + layout.ChunkSize * 0.5f, _tmpChunks);
                foreach (int c in _tmpChunks)
                {
                    _keep.Add(Key(k, c));
                }

                _tmpChunks.Clear();
                layout.ChunksWithin(pos, nearRadius, _tmpChunks);
                foreach (int c in _tmpChunks)
                {
                    long key = Key(k, c);
                    if (!_loaded.ContainsKey(key))
                    {
                        _wanted.Add(key);
                    }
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

            if (_wanted.Count > budget)
            {
                _wanted.Sort((a, b) => DistanceTo(a, pos).CompareTo(DistanceTo(b, pos)));
            }

            int n = Mathf.Min(budget, _wanted.Count);
            for (int i = 0; i < n; i++)
            {
                Load(SectorOf(_wanted[i]), ChunkOf(_wanted[i]));
            }

            if (_toUnload.Count > 0 || n > 0)
            {
                _farDirty = true;
            }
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
            foreach (var pieces in _loaded.Values)
            {
                foreach (var p in pieces)
                {
                    if (p != null && p.gameObject.activeSelf)
                    {
                        p.Spin(dt);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ far: instancing only

        private void DrawFar()
        {
            Vector3 pos = viewer.position;
            int unlocked = _session.UnlockedSectorCount;
            if (_farDirty || unlocked != _farUnlocked || (pos - _farBuiltAt).sqrMagnitude > 100f)
            {
                RebuildFar(pos);
                _farUnlocked = unlocked;
                _farBuiltAt = pos;
                _farDirty = false;
            }

            if (FarInstanceCount == 0)
            {
                return;
            }

            var bounds = new Bounds(pos, Vector3.one * (farRadius * 2f + 400f));
            foreach (var batch in _far.Values)
            {
                if (batch.Count == 0 || batch.Mesh == null || batch.Material == null)
                {
                    continue;
                }

                var rp = new RenderParams(batch.Material)
                {
                    worldBounds = bounds,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = false,
                    layer = gameObject.layer,
                };
                for (int start = 0; start < batch.Count; start += InstanceBatch)
                {
                    Graphics.RenderMeshInstanced(rp, batch.Mesh, 0, batch.Matrices, Mathf.Min(InstanceBatch, batch.Count - start), start);
                }
            }
        }

        private void RebuildFar(Vector3 viewerPos)
        {
            foreach (var batch in _far.Values)
            {
                batch.Count = 0;
            }

            FarInstanceCount = 0;
            _farNearby.Clear();
            float hlRadius = HighlightRadius > 0f ? HighlightRadius + 15f : 0f; // the ring is rebuilt every 10 m of travel
            float hlSqr = hlRadius * hlRadius;
            Float3 pos = viewerPos.ToFloat3();
            for (int k = 1; k < _session.SectorCount && FarInstanceCount < maxFarInstances; k++)
            {
                if (!_session.IsSectorUnlocked(k))
                {
                    continue;
                }

                var layout = _session.GetSectorLayout(k);
                if (layout.DistanceToBounds(pos) > farRadius)
                {
                    continue;
                }

                _tmpChunks.Clear();
                layout.ChunksWithin(pos, farRadius, _tmpChunks);
                _tmpChunks.Sort((a, b) => (layout.ChunkCenter(a) - pos).SqrMagnitude.CompareTo((layout.ChunkCenter(b) - pos).SqrMagnitude));
                foreach (int c in _tmpChunks)
                {
                    if (FarInstanceCount >= maxFarInstances)
                    {
                        break;
                    }

                    if (_loaded.ContainsKey(Key(k, c)))
                    {
                        continue; // real objects there
                    }

                    foreach (var s in Spawns(k, c))
                    {
                        if (_session.Ledger.GetLocation(s.Id) != DebrisLocation.World)
                        {
                            continue;
                        }

                        var batch = Batch(k, s.TypeIndex, ArtLibrary.VariantIndex(s.Id, VariantCount(s.TypeIndex)));
                        if (batch.Count == batch.Matrices.Length)
                        {
                            System.Array.Resize(ref batch.Matrices, batch.Matrices.Length * 2);
                        }

                        Vector3 piecePos = s.Position.ToVector3();
                        var m = Matrix4x4.TRS(piecePos, Quaternion.Euler(s.EulerDegrees.ToVector3()), Vector3.one * s.Scale);
                        batch.Matrices[batch.Count++] = m;
                        FarInstanceCount++;
                        if (hlRadius > 0f && (piecePos - viewerPos).sqrMagnitude <= hlSqr)
                        {
                            float r = DebrisCluster.MeshRadius(batch.Mesh) * s.Scale;
                            _farNearby.Add(new FarPiece { Id = s.Id, Position = piecePos, Radius = r });
                        }
                        if (ArtLibrary.Active != null && field != null)
                        {
                            // A11: the piece's visual aggregate (tiny fragments), LOD2, same logical object.
                            int n = DebrisCluster.Count(s.Id);
                            float pieceRadius = DebrisCluster.MeshRadius(field.MeshFor(s.TypeIndex, s.Id));
                            for (int i = 0; i < n; i++)
                            {
                                var frag = DebrisCluster.Get(s.Id, i, field.VariantCount, pieceRadius);
                                var fb = Batch(k, frag.Type, frag.Variant, FarLod + 1);
                                if (fb.Count == fb.Matrices.Length)
                                {
                                    System.Array.Resize(ref fb.Matrices, fb.Matrices.Length * 2);
                                }

                                fb.Matrices[fb.Count++] = m * Matrix4x4.TRS(frag.Offset, frag.Rotation, Vector3.one * frag.Scale);
                            }
                        }
                    }
                }
            }
        }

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
