using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M14: cluster mode of a sector layout. The sector is a set of clusters (clouds, streams, clumps, rings, junkyards,
    /// halos around wrecks, a sparse fine field). Each cluster is tiled with cubic cells ("chunks") of the sector's
    /// PiecesPerChunk pieces; a denser cluster has smaller cells, a core has its own, heavier recipe. Chunks are numbered
    /// cluster after cluster (core first), so ids stay "chunk × PiecesPerChunk + slot" and the ledger needs one segment per
    /// cluster part. A spatial hash answers "chunks near a point". The M4 even grid stays available (Clusters disabled).
    /// </summary>
    public sealed partial class SectorLayout
    {
        private const float HashCell = 24f;
        private const int MaxClusterCells = 400_000;

        private DebrisClusterInfo[] _clusters = new DebrisClusterInfo[0];
        private Float3[] _cCenter;
        private float[] _cSize;
        private int[] _cCluster;
        private bool[] _cCore;
        private Dictionary<long, List<int>> _hash;
        private float _maxCellSize;
        private float _extent;

        /// <summary>True when the sector is made of clusters (M14), false for the M4 even grid.</summary>
        public bool IsClustered { get; private set; }

        public IReadOnlyList<DebrisClusterInfo> Clusters => _clusters;

        /// <summary>Cluster of a chunk (-1 in the even grid).</summary>
        public int ClusterOfChunk(int chunk) => IsClustered && chunk >= 0 && chunk < _cCluster.Length ? _cCluster[chunk] : -1;

        public int ClusterOfId(int id) => IsSmallId(id) ? ClusterOfChunk(ChunkOfId(id)) : -1;

        /// <summary>Edge of a chunk's cube (the sector chunk size in the even grid).</summary>
        public float ChunkEdge(int chunk) => IsClustered ? _cSize[chunk] : ChunkSize;

        /// <summary>Largest cell edge (for streaming margins).</summary>
        public float MaxChunkEdge => IsClustered ? _maxCellSize : ChunkSize;

        private static long HashKey(int x, int y, int z) => ((long)(x + 32768) << 34) | ((long)(y + 32768) << 17) | (long)(z + 32768);

        /// <summary>Builds the clusters and their cells. Wrecks must be placed already (halos sit on them).</summary>
        private void BuildClusters(GameBalance balance, SectorClusterSettings settings, List<Float3> wreckPositions)
        {
            IsClustered = true;
            var def = Definition;
            var rng = DeterministicRandom.Derive(_seed, 0x434C5553UL); // "CLUS"
            int p = Math.Max(1, def.PiecesPerChunk);
            var clusters = new List<DebrisClusterInfo>();
            float r = def.RadiusMeters, h = Math.Max(1f, def.HalfHeightMeters);
            float clear = Math.Max(settings.RouteClearance, def.SafeRadiusMeters);

            // 1. place the clusters (deterministic), kind by kind in config order
            foreach (var kind in settings.Kinds ?? new List<ClusterKindSpec>())
            {
                if (kind == null || !(kind.Density > 0))
                {
                    continue;
                }

                int count = kind.Shape == ClusterShape.WreckHalo ? wreckPositions.Count : kind.Shape == ClusterShape.FineField ? 1 : Math.Max(0, kind.Count);
                for (int i = 0; i < count; i++)
                {
                    var c = new DebrisClusterInfo
                    {
                        Index = clusters.Count,
                        Id = "c" + clusters.Count.ToString("00", System.Globalization.CultureInfo.InvariantCulture),
                        Shape = kind.Shape,
                        Density = kind.Density,
                        Hazard = kind.Hazard,
                        Radius = kind.RadiusMin + (kind.RadiusMax - kind.RadiusMin) * (float)rng.NextDouble(),
                        Axis = Normalize(rng.OnUnitSphere()),
                    };
                    c.Stretch = kind.Shape == ClusterShape.Stream ? 3f + 2f * (float)rng.NextDouble() : 1f;
                    if (kind.Shape == ClusterShape.Ring)
                    {
                        // a ring lies roughly in the sector's plane
                        c.Axis = Normalize(new Float3(rng.Range(-0.25f, 0.25f), 1f, rng.Range(-0.25f, 0.25f)));
                    }

                    c.Extent = kind.Shape == ClusterShape.Stream ? c.Radius * c.Stretch : kind.Shape == ClusterShape.Ring ? c.Radius * 1.2f : c.Radius;
                    if (kind.Shape == ClusterShape.FineField)
                    {
                        c.Center = Center;
                        c.Radius = r;
                        c.Extent = Math.Max(r, h);
                    }
                    else if (kind.Shape == ClusterShape.WreckHalo)
                    {
                        c.Center = wreckPositions[i];
                        c.WreckId = i; // local wreck index, resolved to the global id after the wrecks are built
                    }
                    else
                    {
                        c.Center = PlaceCluster(rng, c.Extent, clear, clusters, r, h);
                    }

                    c.CoreRadius = kind.CoreFraction > 0 ? c.Radius * Math.Min(0.9f, kind.CoreFraction) : 0f;
                    var mix = kind.Mix != null && kind.Mix.Count > 0 ? kind.Mix : null;
                    var coreMix = kind.CoreMix != null && kind.CoreMix.Count > 0 ? kind.CoreMix : mix;
                    (c.Types, c.Units) = Recipe(balance, def, mix, p);
                    (c.CoreTypes, c.CoreUnits) = Recipe(balance, def, coreMix, p);
                    c.CellSize = (float)Math.Pow(p * 1000.0 / kind.Density, 1.0 / 3.0);
                    clusters.Add(c);
                }
            }

            // 2. tile every cluster with cells (core cells first), skipping the capsule's safe zone
            var centers = new List<Float3>();
            var sizes = new List<float>();
            var owner = new List<int>();
            var core = new List<bool>();
            foreach (var c in clusters)
            {
                c.FirstChunk = centers.Count;
                for (int pass = 0; pass < 2; pass++)
                {
                    bool corePass = pass == 0;
                    if (corePass && c.CoreRadius <= 0f)
                    {
                        continue;
                    }

                    float s = corePass ? c.CellSize * 0.8f : c.CellSize; // the core is denser
                    int n = (int)Math.Ceiling(c.Extent / s) + 1;
                    if ((long)(2 * n + 1) * (2 * n + 1) * (2 * n + 1) > MaxClusterCells * 8L)
                    {
                        throw new ArgumentException($"Sector '{def.Id}': cluster {c.Id} is too fine (cells {s:0.0} m for {c.Extent:0} m).");
                    }

                    for (int iy = -n; iy <= n; iy++)
                    {
                        for (int iz = -n; iz <= n; iz++)
                        {
                            for (int ix = -n; ix <= n; ix++)
                            {
                                var local = new Float3(ix * s, iy * s, iz * s);
                                var world = c.Center + local;
                                float d = local.Magnitude;
                                bool inCore = c.CoreRadius > 0f && d <= c.CoreRadius;
                                if (corePass != inCore || !Inside(c, local) || !InsideSector(world, r, h)
                                    || (world - Center).Magnitude < def.SafeRadiusMeters + s * 0.5f
                                    || (c.Shape == ClusterShape.WreckHalo && d < 3.5f)) // keep the wreck body itself clear
                                {
                                    continue;
                                }

                                centers.Add(world);
                                sizes.Add(s);
                                owner.Add(c.Index);
                                core.Add(corePass);
                                if (corePass)
                                {
                                    c.CoreChunkCount++;
                                }
                            }
                        }
                    }
                }

                c.ChunkCount = centers.Count - c.FirstChunk;
                if (centers.Count > MaxClusterCells)
                {
                    throw new ArgumentException($"Sector '{def.Id}' has too many debris cells ({centers.Count}).");
                }

                long units = 0;
                foreach (long u in c.CoreUnits)
                {
                    units = checked(units + u * c.CoreChunkCount);
                }

                foreach (long u in c.Units)
                {
                    units = checked(units + u * (c.ChunkCount - c.CoreChunkCount));
                }

                c.InitialUnits = units;
                c.InitialPieces = c.ChunkCount * p;
            }

            _clusters = clusters.ToArray();
            _cCenter = centers.ToArray();
            _cSize = sizes.ToArray();
            _cCluster = owner.ToArray();
            _cCore = core.ToArray();
            _hash = new Dictionary<long, List<int>>();
            _maxCellSize = 1f;
            _extent = 0f;
            for (int k = 0; k < _cCenter.Length; k++)
            {
                var q = _cCenter[k] - Center;
                long key = HashKey((int)Math.Floor(q.X / HashCell), (int)Math.Floor(q.Y / HashCell), (int)Math.Floor(q.Z / HashCell));
                if (!_hash.TryGetValue(key, out var list))
                {
                    _hash[key] = list = new List<int>();
                }

                list.Add(k);
                _maxCellSize = Math.Max(_maxCellSize, _cSize[k]);
                _extent = Math.Max(_extent, q.Magnitude);
            }
        }

        private static Float3 Normalize(Float3 v)
        {
            float m = v.Magnitude;
            return m > 1e-6f ? v * (1f / m) : Float3.Up;
        }

        private Float3 PlaceCluster(DeterministicRandom rng, float extent, float clear, List<DebrisClusterInfo> placed, float r, float h)
        {
            Float3 best = Center + new Float3(0f, 0f, r * 0.6f);
            float bestScore = float.MinValue;
            for (int attempt = 0; attempt < 48; attempt++)
            {
                var dir = rng.OnUnitSphere();
                float k = (float)Math.Pow(rng.NextDouble(), 1.0 / 3.0) * 0.82f;
                var pos = Center + new Float3(dir.X * r * k, dir.Y * h * k, dir.Z * r * k);
                float fromCapsule = (pos - Center).Magnitude - extent - clear;
                float gap = float.MaxValue;
                foreach (var o in placed)
                {
                    if (o.Shape == ClusterShape.FineField || o.Shape == ClusterShape.WreckHalo)
                    {
                        continue;
                    }

                    gap = Math.Min(gap, (o.Center - pos).Magnitude - (o.Extent + extent) * 0.7f);
                }

                float score = Math.Min(fromCapsule, gap);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = pos;
                }

                if (fromCapsule >= 0f && gap >= 0f)
                {
                    return pos;
                }
            }

            return best;
        }

        /// <summary>Inside the sector's ellipsoid (with a small margin): no cluster spills far out of its sector.</summary>
        private bool InsideSector(Float3 world, float r, float h)
        {
            var q = world - Center;
            return (q.X * q.X + q.Z * q.Z) / (r * r) + q.Y * q.Y / (h * h) <= 1.1f;
        }

        /// <summary>Is a point (relative to the cluster centre) inside the cluster's shape?</summary>
        private static bool Inside(DebrisClusterInfo c, Float3 local)
        {
            switch (c.Shape)
            {
                case ClusterShape.Stream:
                {
                    float along = Float3.Dot(local, c.Axis);
                    Float3 across = local - c.Axis * along;
                    float a = along / (c.Radius * c.Stretch);
                    float b = across.Magnitude / c.Radius;
                    return a * a + b * b <= 1f;
                }

                case ClusterShape.Ring:
                {
                    float along = Float3.Dot(local, c.Axis);
                    Float3 inPlane = local - c.Axis * along;
                    float fromRing = inPlane.Magnitude - c.Radius;
                    float tube = c.Radius * 0.18f + 3f;
                    return fromRing * fromRing + along * along <= tube * tube;
                }

                case ClusterShape.FineField:
                    return true;

                default:
                    return local.SqrMagnitude <= c.Radius * c.Radius;
            }
        }

        private static (int[] types, long[] units) Recipe(GameBalance balance, SectorDefinition def, List<ClusterMixEntry> mix, int pieces)
        {
            if (mix == null || mix.Count == 0)
            {
                var own = new SectorDefinition { Debris = def.Debris, PiecesPerChunk = pieces, UnitMultiplier = def.UnitMultiplier };
                return BuildRecipe(balance, own);
            }

            var tmp = new SectorDefinition { PiecesPerChunk = pieces, UnitMultiplier = def.UnitMultiplier, Debris = new List<SectorDebrisEntry>() };
            foreach (var m in mix)
            {
                if (m != null)
                {
                    tmp.Debris.Add(new SectorDebrisEntry { TypeId = m.TypeId, Weight = m.Weight });
                }
            }

            return BuildRecipe(balance, tmp);
        }

        // ------------------------------------------------------------------ cluster-mode queries

        private Float3 ClusteredChunkCenter(int chunk) => _cCenter[chunk];

        private int ClusteredChunkAt(Float3 world)
        {
            var q = world - Center;
            int hx = (int)Math.Floor(q.X / HashCell), hy = (int)Math.Floor(q.Y / HashCell), hz = (int)Math.Floor(q.Z / HashCell);
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!_hash.TryGetValue(HashKey(hx + dx, hy + dy, hz + dz), out var list))
                        {
                            continue;
                        }

                        foreach (int k in list)
                        {
                            var d = world - _cCenter[k];
                            float half = _cSize[k] * 0.5f;
                            if (Math.Abs(d.X) <= half && Math.Abs(d.Y) <= half && Math.Abs(d.Z) <= half)
                            {
                                return k;
                            }
                        }
                    }
                }
            }

            return -1;
        }

        private void ClusteredChunksWithin(Float3 world, float radius, List<int> result)
        {
            var q = world - Center;
            float reach = radius + _maxCellSize * 0.8660254f;
            int x0 = (int)Math.Floor((q.X - reach) / HashCell), x1 = (int)Math.Floor((q.X + reach) / HashCell);
            int y0 = (int)Math.Floor((q.Y - reach) / HashCell), y1 = (int)Math.Floor((q.Y + reach) / HashCell);
            int z0 = (int)Math.Floor((q.Z - reach) / HashCell), z1 = (int)Math.Floor((q.Z + reach) / HashCell);
            if ((long)(x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1) > _hash.Count * 2L)
            {
                // a huge radius: walk every chunk once instead of the (mostly empty) hash cells
                for (int k = 0; k < _cCenter.Length; k++)
                {
                    float rr = radius + _cSize[k] * 0.8660254f;
                    if ((_cCenter[k] - world).SqrMagnitude <= rr * rr)
                    {
                        result.Add(k);
                    }
                }

                return;
            }

            for (int x = x0; x <= x1; x++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    for (int z = z0; z <= z1; z++)
                    {
                        if (!_hash.TryGetValue(HashKey(x, y, z), out var list))
                        {
                            continue;
                        }

                        foreach (int k in list)
                        {
                            float rr = radius + _cSize[k] * 0.8660254f;
                            if ((_cCenter[k] - world).SqrMagnitude <= rr * rr)
                            {
                                result.Add(k);
                            }
                        }
                    }
                }
            }
        }

        private DebrisSpawn[] ClusteredGenerateChunk(int chunk)
        {
            var result = new DebrisSpawn[PiecesPerChunk];
            var rng = DeterministicRandom.Derive(_seed, (ulong)chunk + 1UL);
            var c = _clusters[_cCluster[chunk]];
            bool core = _cCore[chunk];
            int[] types = core ? c.CoreTypes : c.Types;
            long[] units = core ? c.CoreUnits : c.Units;
            Float3 center = _cCenter[chunk];
            float half = _cSize[chunk] * 0.5f;
            for (int slot = 0; slot < PiecesPerChunk; slot++)
            {
                int typeIndex = types[slot];
                var type = Types[typeIndex];
                var offset = new Float3(rng.Range(-half, half), rng.Range(-half, half), rng.Range(-half, half));
                var euler = new Float3(rng.Range(0f, 360f), rng.Range(0f, 360f), rng.Range(0f, 360f));
                var spin = rng.OnUnitSphere() * rng.Range(3f, 18f);
                float scale = rng.Range(type.MinScale, type.MaxScale) * PieceScale;
                result[slot] = new DebrisSpawn(IdOf(chunk, slot), typeIndex, center + offset, euler, spin, scale, units[slot]);
            }

            return result;
        }

        /// <summary>Units of a small piece by its local id (0 = first piece of the sector).</summary>
        public long UnitsOfLocal(int local)
        {
            int chunk = local / PiecesPerChunk, slot = local % PiecesPerChunk;
            if (!IsClustered)
            {
                return SlotUnits[slot];
            }

            var c = _clusters[_cCluster[chunk]];
            return (_cCore[chunk] ? c.CoreUnits : c.Units)[slot];
        }

        /// <summary>Type index of a piece by its local id.</summary>
        public int TypeIndexOfLocal(int local) => TypeIndexOf(FirstId + local);

        private int ClusteredTypeOfSlot(int chunk, int slot)
        {
            var c = _clusters[_cCluster[chunk]];
            return (_cCore[chunk] ? c.CoreTypes : c.Types)[slot];
        }

        /// <summary>
        /// Ledger segments of the small debris, in id order: one per cluster part (core, shell), each with its own recipe.
        /// The even grid has one segment (the sector recipe).
        /// </summary>
        public List<(int count, long[] pattern)> SmallSegments()
        {
            var list = new List<(int, long[])>();
            foreach (var (count, pattern, _) in SmallSegmentsWithClusters())
            {
                list.Add((count, pattern));
            }

            return list;
        }

        /// <summary>The same segments with the cluster each belongs to (-1 in the even grid).</summary>
        public List<(int count, long[] pattern, int cluster)> SmallSegmentsWithClusters()
        {
            var list = new List<(int, long[], int)>();
            if (!IsClustered)
            {
                list.Add((SmallCount, SmallUnitPattern(), -1));
                return list;
            }

            foreach (var c in _clusters)
            {
                if (c.CoreChunkCount > 0)
                {
                    list.Add((c.CoreChunkCount * PiecesPerChunk, (long[])c.CoreUnits.Clone(), c.Index));
                }

                int shell = c.ChunkCount - c.CoreChunkCount;
                if (shell > 0)
                {
                    list.Add((shell * PiecesPerChunk, (long[])c.Units.Clone(), c.Index));
                }
            }

            return list;
        }

        /// <summary>How many small pieces of each unit size the sector holds (exact; for the economy check).</summary>
        public Dictionary<long, long> SmallUnitHistogram()
        {
            var h = new Dictionary<long, long>();
            foreach (var (count, pattern) in SmallSegments())
            {
                long reps = count / Math.Max(1, pattern.Length);
                foreach (long u in pattern)
                {
                    h[u] = (h.TryGetValue(u, out long n) ? n : 0) + reps;
                }
            }

            return h;
        }

        private string ClusterFingerprintPart()
        {
            var sb = new System.Text.StringBuilder("clusters:");
            foreach (var c in _clusters)
            {
                sb.Append((int)c.Shape).Append(',').Append(c.ChunkCount).Append(',').Append(c.CoreChunkCount).Append(',')
                    .Append(Math.Round(c.Center.X, 1)).Append(',').Append(Math.Round(c.Center.Y, 1)).Append(',').Append(Math.Round(c.Center.Z, 1)).Append(',')
                    .Append(c.CellSize.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                    .Append(string.Join(".", Array.ConvertAll(c.Units, u => u.ToString(System.Globalization.CultureInfo.InvariantCulture)))).Append('/')
                    .Append(string.Join(".", Array.ConvertAll(c.CoreUnits, u => u.ToString(System.Globalization.CultureInfo.InvariantCulture)))).Append(';');
            }

            return sb.ToString();
        }
    }
}
