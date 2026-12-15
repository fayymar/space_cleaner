using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// Deterministic layout of one M4 sector, cut into cubic chunks. Nothing per piece is stored:
    /// a chunk's pieces are generated on demand from (seed, sector, chunk), and every chunk holds the
    /// same mix of debris types (the "recipe"), so the sector's total volume is a closed formula —
    /// chunks × units per chunk — however many billions of units that is.
    ///
    /// Ids: the sector owns the global ids [<see cref="FirstId"/>, <see cref="FirstId"/> + <see cref="IdCount"/>).
    /// Small piece <c>slot</c> of chunk <c>c</c> has local id <c>c × PiecesPerChunk + slot</c>; the wreck
    /// parts follow the small debris.
    /// </summary>
    public sealed partial class SectorLayout
    {
        private readonly int[] _cellToChunk; // index into the bounding box of cells, -1 = outside the sector
        private readonly int[] _chunkCells;  // chunk → index into the bounding box
        private readonly ulong _seed;

        private SectorLayout(int sectorIndex, SectorDefinition definition, int firstId, ulong seed,
            int[] slotTypes, long[] slotUnits, IReadOnlyList<DebrisTypeDefinition> types,
            int nx, int ny, int nz, int[] cellToChunk, int[] chunkCells)
        {
            SectorIndex = sectorIndex;
            Definition = definition;
            FirstId = firstId;
            _seed = seed;
            SlotTypes = slotTypes;
            SlotUnits = slotUnits;
            Types = types;
            HalfCellsX = nx;
            HalfCellsY = ny;
            HalfCellsZ = nz;
            _cellToChunk = cellToChunk;
            _chunkCells = chunkCells;
            Center = definition.Center;
            ChunkSize = definition.ChunkSizeMeters;
            PiecesPerChunk = slotTypes.Length;
            long perChunk = 0;
            foreach (long u in slotUnits)
            {
                perChunk = checked(perChunk + u);
            }

            UnitsPerChunk = perChunk;
            SmallUnits = checked(perChunk * ChunkCount);
            Wrecks = new WreckSpawn[0];
            WreckParts = new DebrisSpawn[0];
        }

        /// <summary>Index of the sector in the session (1 = first sector after the landing zone).</summary>
        public int SectorIndex { get; }

        public SectorDefinition Definition { get; }
        public Float3 Center { get; }
        public float ChunkSize { get; }
        public int FirstId { get; }

        public int HalfCellsX { get; }
        public int HalfCellsY { get; }
        public int HalfCellsZ { get; }

        public int ChunkCount => IsClustered ? _cCenter.Length : _chunkCells.Length;
        public int PiecesPerChunk { get; }

        /// <summary>M9: size multiplier of this sector's small debris (<see cref="SectorDefinition.PieceScale"/>, 0 = 1).</summary>
        public float PieceScale => Definition.PieceScale > 0f ? Definition.PieceScale : 1f;

        /// <summary>Debris type index of each slot of a chunk.</summary>
        public int[] SlotTypes { get; }

        /// <summary>Units of each slot of a chunk (type units × the sector multiplier).</summary>
        public long[] SlotUnits { get; }

        public IReadOnlyList<DebrisTypeDefinition> Types { get; }

        /// <summary>Units of one chunk (M14 clusters: the average over the sector's chunks).</summary>
        public long UnitsPerChunk { get; private set; }
        public int SmallCount => ChunkCount * PiecesPerChunk;
        public long SmallUnits { get; private set; }

        public WreckSpawn[] Wrecks { get; private set; }

        /// <summary>Spawn records of every wreck part, in id order.</summary>
        public DebrisSpawn[] WreckParts { get; private set; }

        public long WreckUnits { get; private set; }
        public int FirstWreckPartId => FirstId + SmallCount;
        public int IdCount => SmallCount + WreckParts.Length;
        public long TotalUnits => checked(SmallUnits + WreckUnits);

        public bool OwnsId(int id) => id >= FirstId && id - FirstId < IdCount;
        public bool IsSmallId(int id) => id >= FirstId && id - FirstId < SmallCount;
        public int ChunkOfId(int id) => (id - FirstId) / PiecesPerChunk;

        /// <summary>Global id of a slot of a chunk.</summary>
        public int IdOf(int chunk, int slot) => FirstId + chunk * PiecesPerChunk + slot;

        /// <summary>
        /// Builds the layout (chunk grid, recipe and wrecks). <paramref name="firstWreckId"/> is the
        /// global id of this sector's first wreck.
        /// </summary>
        public static SectorLayout Build(GameBalance balance, int sectorIndex, int firstId, int firstWreckId)
        {
            if (balance == null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            var def = balance.Sectors[sectorIndex - 1];
            var (slotTypes, slotUnits) = BuildRecipe(balance, def);

            float r = def.RadiusMeters, h = def.HalfHeightMeters, size = def.ChunkSizeMeters;
            int nx = Math.Max(1, (int)Math.Ceiling(r / size));
            int ny = Math.Max(0, (int)Math.Ceiling(h / size));
            int nz = nx;
            long boxCells = (long)(2 * nx + 1) * (2 * ny + 1) * (2 * nz + 1);
            if (boxCells > MaxBoxCells)
            {
                throw new ArgumentException($"Sector '{def.Id}' has too many chunks ({boxCells} cells in its box).");
            }

            var cellToChunk = new int[boxCells];
            var chunkCells = new List<int>();
            float safe = def.SafeRadiusMeters;
            int cell = 0;
            for (int iy = -ny; iy <= ny; iy++)
            {
                for (int iz = -nz; iz <= nz; iz++)
                {
                    for (int ix = -nx; ix <= nx; ix++, cell++)
                    {
                        double dx = ix * (double)size, dy = iy * (double)size, dz = iz * (double)size;
                        double e = dx * dx / (r * (double)r) + dz * dz / (r * (double)r) + (h > 0 ? dy * dy / (h * (double)h) : (iy == 0 ? 0 : 2));
                        bool inside = e <= 1.0 && dx * dx + dy * dy + dz * dz >= safe * (double)safe;
                        if (inside)
                        {
                            cellToChunk[cell] = chunkCells.Count;
                            chunkCells.Add(cell);
                        }
                        else
                        {
                            cellToChunk[cell] = -1;
                        }
                    }
                }
            }

            ulong seed = balance.WorldSeed ^ (StableHash(def.Id) * 0xD6E8FEB86659FD93UL);
            if (def.Clusters != null && def.Clusters.Enabled)
            {
                return BuildClustered(balance, sectorIndex, firstId, firstWreckId, def, seed, slotTypes, slotUnits);
            }

            var layout = new SectorLayout(sectorIndex, def, firstId, seed, slotTypes, slotUnits, balance.DebrisTypes,
                nx, ny, nz, cellToChunk, chunkCells.ToArray());
            layout.PlaceWrecks(balance, firstWreckId);
            return layout;
        }

        /// <summary>The M4 even-grid layout of a sector, whatever its cluster settings (to read saves made before M14).</summary>
        public static SectorLayout BuildLegacy(GameBalance balance, int sectorIndex, int firstId, int firstWreckId)
        {
            var copy = balance.Clone();
            copy.Sectors[sectorIndex - 1].Clusters = null;
            return Build(copy, sectorIndex, firstId, firstWreckId);
        }

        private static SectorLayout BuildClustered(GameBalance balance, int sectorIndex, int firstId, int firstWreckId, SectorDefinition def, ulong seed,
            int[] slotTypes, long[] slotUnits)
        {
            var layout = new SectorLayout(sectorIndex, def, firstId, seed, slotTypes, slotUnits, balance.DebrisTypes, 0, 0, 0, new int[1], new int[0]);

            // the wrecks keep the M4 positions (same random stream): a dry run gives them, the halos sit on them
            layout.PlaceWrecks(balance, firstWreckId);
            var positions = new List<Float3>();
            foreach (var w in layout.Wrecks)
            {
                positions.Add(w.Position);
            }

            layout.BuildClusters(balance, def.Clusters, positions);
            long small = 0;
            foreach (var c in layout._clusters)
            {
                small = checked(small + c.InitialUnits);
            }

            layout.SmallUnits = small;
            layout.UnitsPerChunk = layout.ChunkCount > 0 ? small / layout.ChunkCount : 0;
            layout.PlaceWrecks(balance, firstWreckId); // now with the real part ids (after the small debris)
            foreach (var c in layout._clusters)
            {
                if (c.WreckId >= 0 && c.WreckId < layout.Wrecks.Length)
                {
                    c.WreckId = layout.Wrecks[c.WreckId].Id;
                }
            }

            return layout;
        }

        /// <summary>Upper bound of the chunk box (validation reports bigger sectors).</summary>
        public const long MaxBoxCells = 8_000_000;

        /// <summary>Number of chunks of a sector without building it (for validation and economy).</summary>
        public static long CountChunks(SectorDefinition def)
        {
            float r = def.RadiusMeters, h = def.HalfHeightMeters, size = def.ChunkSizeMeters;
            int nx = Math.Max(1, (int)Math.Ceiling(r / size));
            int ny = Math.Max(0, (int)Math.Ceiling(h / size));
            long count = 0;
            for (int iy = -ny; iy <= ny; iy++)
            {
                for (int iz = -nx; iz <= nx; iz++)
                {
                    for (int ix = -nx; ix <= nx; ix++)
                    {
                        double dx = ix * (double)size, dy = iy * (double)size, dz = iz * (double)size;
                        double e = dx * dx / (r * (double)r) + dz * dz / (r * (double)r) + (h > 0 ? dy * dy / (h * (double)h) : (iy == 0 ? 0 : 2));
                        if (e <= 1.0 && dx * dx + dy * dy + dz * dz >= def.SafeRadiusMeters * (double)def.SafeRadiusMeters)
                        {
                            count++;
                        }
                    }
                }
            }

            return count;
        }

        /// <summary>
        /// The mix of one chunk: <see cref="SectorDefinition.PiecesPerChunk"/> slots shared out between the
        /// sector's debris types by weight (largest remainder, ties to the earlier entry). Unknown types
        /// and zero weights are skipped.
        /// </summary>
        public static (int[] types, long[] units) BuildRecipe(GameBalance balance, SectorDefinition def)
        {
            var entries = new List<(int type, double weight)>();
            double total = 0;
            foreach (var e in def.Debris ?? new List<SectorDebrisEntry>())
            {
                if (e == null || !(e.Weight > 0) || double.IsInfinity(e.Weight))
                {
                    continue;
                }

                int t = balance.FindDebrisTypeIndex(e.TypeId);
                if (t < 0)
                {
                    continue;
                }

                entries.Add((t, e.Weight));
                total += e.Weight;
            }

            int n = Math.Max(0, def.PiecesPerChunk);
            var counts = new int[entries.Count];
            if (entries.Count > 0 && n > 0)
            {
                var remainders = new double[entries.Count];
                int used = 0;
                for (int i = 0; i < entries.Count; i++)
                {
                    double exact = n * entries[i].weight / total;
                    counts[i] = (int)Math.Floor(exact);
                    remainders[i] = exact - counts[i];
                    used += counts[i];
                }

                while (used < n)
                {
                    int best = 0;
                    for (int i = 1; i < entries.Count; i++)
                    {
                        if (remainders[i] > remainders[best] + 1e-12)
                        {
                            best = i;
                        }
                    }

                    counts[best]++;
                    remainders[best] = -1;
                    used++;
                }
            }

            var types = new List<int>();
            var units = new List<long>();
            long multiplier = Math.Max(1, def.UnitMultiplier);
            for (int i = 0; i < entries.Count; i++)
            {
                for (int k = 0; k < counts[i]; k++)
                {
                    types.Add(entries[i].type);
                    units.Add(checked(balance.DebrisTypes[entries[i].type].Units * multiplier));
                }
            }

            return (types.ToArray(), units.ToArray());
        }

        // ------------------------------------------------------------------ chunks

        /// <summary>Centre of a chunk in world space.</summary>
        public Float3 ChunkCenter(int chunk)
        {
            if (IsClustered)
            {
                return ClusteredChunkCenter(chunk);
            }

            int cell = _chunkCells[chunk];
            int w = 2 * HalfCellsX + 1;
            int d = 2 * HalfCellsZ + 1;
            int ix = cell % w - HalfCellsX;
            int iz = (cell / w) % d - HalfCellsZ;
            int iy = cell / (w * d) - HalfCellsY;
            return Center + new Float3(ix * ChunkSize, iy * ChunkSize, iz * ChunkSize);
        }

        /// <summary>Chunk containing a world position, or -1.</summary>
        public int ChunkAt(Float3 world)
        {
            if (IsClustered)
            {
                return ClusteredChunkAt(world);
            }

            Float3 local = world - Center;
            int ix = (int)Math.Floor(local.X / ChunkSize + 0.5f);
            int iy = (int)Math.Floor(local.Y / ChunkSize + 0.5f);
            int iz = (int)Math.Floor(local.Z / ChunkSize + 0.5f);
            return CellChunk(ix, iy, iz);
        }

        /// <summary>Adds every chunk whose cube comes within <paramref name="radius"/> of a world position.</summary>
        public void ChunksWithin(Float3 world, float radius, List<int> result)
        {
            if (IsClustered)
            {
                ClusteredChunksWithin(world, radius, result);
                return;
            }

            Float3 local = world - Center;
            float reach = radius + ChunkSize * 0.8660254f; // cube half-diagonal
            int x0 = (int)Math.Floor((local.X - reach) / ChunkSize + 0.5f), x1 = (int)Math.Floor((local.X + reach) / ChunkSize + 0.5f);
            int y0 = (int)Math.Floor((local.Y - reach) / ChunkSize + 0.5f), y1 = (int)Math.Floor((local.Y + reach) / ChunkSize + 0.5f);
            int z0 = (int)Math.Floor((local.Z - reach) / ChunkSize + 0.5f), z1 = (int)Math.Floor((local.Z + reach) / ChunkSize + 0.5f);
            x0 = Math.Max(x0, -HalfCellsX); x1 = Math.Min(x1, HalfCellsX);
            y0 = Math.Max(y0, -HalfCellsY); y1 = Math.Min(y1, HalfCellsY);
            z0 = Math.Max(z0, -HalfCellsZ); z1 = Math.Min(z1, HalfCellsZ);
            float reach2 = reach * reach;
            for (int iy = y0; iy <= y1; iy++)
            {
                for (int iz = z0; iz <= z1; iz++)
                {
                    for (int ix = x0; ix <= x1; ix++)
                    {
                        int chunk = CellChunk(ix, iy, iz);
                        if (chunk < 0)
                        {
                            continue;
                        }

                        float dx = ix * ChunkSize - local.X, dy = iy * ChunkSize - local.Y, dz = iz * ChunkSize - local.Z;
                        if (dx * dx + dy * dy + dz * dz <= reach2)
                        {
                            result.Add(chunk);
                        }
                    }
                }
            }
        }

        /// <summary>Distance from a world position to the sector ellipsoid's bounding sphere surface (0 inside).</summary>
        public float DistanceToBounds(Float3 world)
        {
            float extent = IsClustered ? Math.Max(_extent, Math.Max(Definition.RadiusMeters, Definition.HalfHeightMeters)) : Math.Max(Definition.RadiusMeters, Definition.HalfHeightMeters);
            float d = (world - Center).Magnitude - extent - MaxChunkEdge;
            return Math.Max(0f, d);
        }

        /// <summary>Generates the pieces of one chunk (same result every time).</summary>
        public DebrisSpawn[] GenerateChunk(int chunk)
        {
            if (chunk < 0 || chunk >= ChunkCount)
            {
                throw new ArgumentOutOfRangeException(nameof(chunk));
            }

            if (IsClustered)
            {
                return ClusteredGenerateChunk(chunk);
            }

            var result = new DebrisSpawn[PiecesPerChunk];
            var rng = DeterministicRandom.Derive(_seed, (ulong)chunk + 1UL);
            Float3 center = ChunkCenter(chunk);
            float half = ChunkSize * 0.45f;
            float safe = Definition.SafeRadiusMeters;
            for (int slot = 0; slot < PiecesPerChunk; slot++)
            {
                int typeIndex = SlotTypes[slot];
                var type = Types[typeIndex];
                var offset = new Float3(rng.Range(-half, half), rng.Range(-half, half), rng.Range(-half, half));
                Float3 position = center + offset;
                Float3 fromCenter = position - Center;
                float distance = fromCenter.Magnitude;
                if (distance < safe)
                {
                    position = Center + (distance > 1e-4f ? fromCenter / distance : Float3.Forward) * safe;
                }

                var euler = new Float3(rng.Range(0f, 360f), rng.Range(0f, 360f), rng.Range(0f, 360f));
                var spin = rng.OnUnitSphere() * rng.Range(3f, 18f);
                float scale = rng.Range(type.MinScale, type.MaxScale) * PieceScale;
                result[slot] = new DebrisSpawn(IdOf(chunk, slot), typeIndex, position, euler, spin, scale, SlotUnits[slot]);
            }

            return result;
        }

        /// <summary>Spawn record of any id this sector owns (small piece or wreck part).</summary>
        public DebrisSpawn GetSpawn(int id)
        {
            if (!OwnsId(id))
            {
                throw new ArgumentOutOfRangeException(nameof(id));
            }

            int local = id - FirstId;
            if (local >= SmallCount)
            {
                return WreckParts[local - SmallCount];
            }

            return GenerateChunk(local / PiecesPerChunk)[local % PiecesPerChunk];
        }

        /// <summary>Debris type of an id without generating positions.</summary>
        public int TypeIndexOf(int id)
        {
            int local = id - FirstId;
            if (local >= SmallCount)
            {
                return WreckParts[local - SmallCount].TypeIndex;
            }

            return IsClustered ? ClusteredTypeOfSlot(local / PiecesPerChunk, local % PiecesPerChunk) : SlotTypes[local % PiecesPerChunk];
        }

        /// <summary>Units of every id of the sector as a repeating pattern for the ledger: the chunk recipe.</summary>
        public long[] SmallUnitPattern() => (long[])SlotUnits.Clone();

        /// <summary>Stable fingerprint: changes whenever a save's ids would mean other pieces.</summary>
        public ulong Fingerprint()
        {
            // M14.1: cached — the full string of every slot was rebuilt on each call (per stored piece on every save),
            // which allocated hundreds of KB per call and made autosaves of a late game take 0.2–1.5 s in the player.
            // The layout is immutable once built; the cache is keyed on the arrays it hashes in case they are replaced.
            if (_fingerprintValid && ReferenceEquals(_fpWrecks, Wrecks) && ReferenceEquals(_fpClusters, _clusters))
            {
                return _fingerprint;
            }

            _fingerprint = ComputeFingerprint();
            _fpWrecks = Wrecks;
            _fpClusters = _clusters;
            _fingerprintValid = true;
            return _fingerprint;
        }

        private ulong _fingerprint;
        private bool _fingerprintValid;
        private object _fpWrecks, _fpClusters;

        private ulong ComputeFingerprint()
        {
            var parts = new List<string>
            {
                _seed.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ChunkCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                PiecesPerChunk.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Definition.RadiusMeters.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                Definition.HalfHeightMeters.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                Definition.ChunkSizeMeters.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                Definition.SafeRadiusMeters.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                Definition.CenterX.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                Definition.CenterY.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                Definition.CenterZ.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                string.Join(",", Array.ConvertAll(SlotTypes, t => t.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                string.Join(",", Array.ConvertAll(SlotUnits, u => u.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            };
            foreach (var w in Wrecks)
            {
                parts.Add(w.TypeIndex + ":" + w.PointCount + ":" + w.Units);
            }

            if (IsClustered)
            {
                parts.Add(ClusterFingerprintPart()); // M14: an even-grid save never matches a clustered layout
            }

            return StableHash(string.Join("|", parts));
        }

        /// <summary>FNV-1a 64 of a string (stable across runtimes, unlike string.GetHashCode).</summary>
        public static ulong StableHash(string text)
        {
            ulong hash = 14695981039346656037UL;
            foreach (char c in text ?? string.Empty)
            {
                unchecked
                {
                    hash ^= c;
                    hash *= 1099511628211UL;
                }
            }

            return hash;
        }

        private int CellChunk(int ix, int iy, int iz)
        {
            if (ix < -HalfCellsX || ix > HalfCellsX || iy < -HalfCellsY || iy > HalfCellsY || iz < -HalfCellsZ || iz > HalfCellsZ)
            {
                return -1;
            }

            int w = 2 * HalfCellsX + 1;
            int d = 2 * HalfCellsZ + 1;
            int cell = (iy + HalfCellsY) * w * d + (iz + HalfCellsZ) * w + (ix + HalfCellsX);
            return _cellToChunk[cell];
        }

        private void PlaceWrecks(GameBalance balance, int firstWreckId)
        {
            var def = Definition;
            var kinds = new List<int>();
            foreach (string id in def.WreckTypeIds ?? new List<string>())
            {
                for (int t = 0; t < (balance.WreckTypes?.Count ?? 0); t++)
                {
                    if (balance.WreckTypes[t] != null && balance.WreckTypes[t].Id == id)
                    {
                        kinds.Add(t);
                        break;
                    }
                }
            }

            int count = kinds.Count == 0 ? 0 : Math.Max(0, def.WreckCount);
            var wrecks = new WreckSpawn[count];
            var parts = new List<DebrisSpawn>();
            var rng = DeterministicRandom.Derive(_seed, 0x5752454BUL); // "WREK"
            int nextId = FirstWreckPartId;
            long units = 0;
            float clear = def.SafeRadiusMeters + 8f;
            for (int w = 0; w < count; w++)
            {
                Float3 best = Center + new Float3(0f, 0f, def.RadiusMeters * 0.7f);
                for (int attempt = 0; attempt < 40; attempt++)
                {
                    var dir = rng.OnUnitSphere();
                    float k = (float)Math.Pow(rng.NextDouble(), 1.0 / 3.0) * 0.85f;
                    var p = Center + new Float3(dir.X * def.RadiusMeters * k, dir.Y * def.HalfHeightMeters * k, dir.Z * def.RadiusMeters * k);
                    best = p;
                    if ((p - Center).Magnitude < clear)
                    {
                        continue;
                    }

                    bool tooClose = false;
                    for (int o = 0; o < w && !tooClose; o++)
                    {
                        tooClose = (wrecks[o].Position - p).Magnitude < def.WreckMinSpacingMeters;
                    }

                    if (!tooClose)
                    {
                        break;
                    }
                }

                float yaw = rng.Range(0f, 360f);
                wrecks[w] = WreckFieldGenerator.BuildWreck(balance, rng, firstWreckId + w, kinds[w % kinds.Count], best, yaw,
                    ref nextId, parts, Math.Max(1, def.UnitMultiplier), SectorIndex);
                units = checked(units + wrecks[w].Units);
            }

            Wrecks = wrecks;
            WreckParts = parts.ToArray();
            WreckUnits = units;
        }
    }
}
