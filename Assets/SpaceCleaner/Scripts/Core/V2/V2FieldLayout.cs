using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// Geometry of the single continuous junk field. V2.2: the mother ship sits at the CENTRE (the origin of field coordinates);
    /// the field is a box centred on it with a small clear sphere around the hull (free exit, furnace, camera, drones).
    /// </summary>
    public sealed class V2FieldConfig
    {
        /// <summary>Extent along x (from -LengthM/2 to +LengthM/2).</summary>
        public float LengthM = 230f;
        public float WidthM = 230f;
        public float HeightM = 145f;
        /// <summary>V2.2: no debris cell centre lies within this distance of the ship centre (the origin).</summary>
        public float ClearRadiusM = 30f;
        /// <summary>Radius of the hull itself around the origin: drones route around it, never through it.</summary>
        public float HullRadiusM = 19f;
        /// <summary>Furnace intake in field coordinates (outside the hull; drones deliver here).</summary>
        public float FurnaceX = 15.6f, FurnaceY = 11f, FurnaceZ = -1.2f;

        public float MinX => -LengthM * 0.5f;
        public float MinY => -WidthM * 0.5f;
        public float MinZ => -HeightM * 0.5f;
        /// <summary>Spatial hash chunk edge (used for neighbour queries, drone search and render streaming).</summary>
        public float ChunkM = 20f;
        /// <summary>Bounding-sphere radius is clamped to this share of half a cell so neighbours can never overlap.</summary>
        public float MinClearanceM = 0.15f;

        public float Volume => LengthM * WidthM * HeightM;

        /// <summary>
        /// Layout generator version. 1 (V2.2): every size class anywhere in the field. 2 (V2.3): size layers around the clear
        /// zone. A save keeps the version it was started with (schema 2003 = 1), so loading never moves remaining debris.
        /// </summary>
        /// 3: three sectors (<see cref="V2SectorMap"/>), each a smaller field of the same density with its own junk. A plain
        /// config stays the single field of layout 2; a run uses <see cref="For"/> with its own version.
        public int LayoutVersion = 2;
        public const int CurrentLayoutVersion = 3;

        /// <summary>
        /// V2.3 size layers (layout 2), from the inside out. Distances are measured from the EDGE of the clear zone
        /// (<see cref="ClearRadiusM"/>), not from the ship centre. The last layer is unbounded and takes everything left,
        /// so the global composition of the world never changes; inner layers only receive their allowed sizes.
        /// </summary>
        public V2SizeLayer[] Layers = V2SizeLayer.Standard();

        public static V2FieldConfig Default() => new V2FieldConfig();

        /// <summary>The field of a given layout version (old saves keep theirs).</summary>
        public static V2FieldConfig For(int layoutVersion) => new V2FieldConfig { LayoutVersion = layoutVersion };

        /// <summary>This field shrunk to hold <paramref name="part"/> of <paramref name="total"/> objects at the same density.</summary>
        public V2FieldConfig ForSector(int part, int total, bool easyStart)
        {
            var c = (V2FieldConfig)MemberwiseClone();
            double clear = Volume * Math.Min(0.9, ClearShare);
            float k = (float)Math.Pow(((Volume - clear) * part / total + clear) / Volume, 1.0 / 3.0);
            c.LengthM *= k;
            c.WidthM *= k;
            c.HeightM *= k;
            var mixed = new V2SizeLayer("all", float.MaxValue, 0, 0, 0, 0);
            // the small field keeps the first two layers; the outer ones would leave no room for its large pieces
            c.Layers = easyStart && Layers != null && Layers.Length > 2 ? new[] { Layers[0], Layers[1], mixed } : new[] { mixed };

            return c;
        }

        /// <summary>
        /// Upper bound of the distance from the ship (the origin) to any point of the field, for ANY seed:
        /// placement never leaves the centred box. The largest drone radius must reach it.
        /// </summary>
        public double MaxDistanceFromShipM => Math.Sqrt(LengthM * LengthM / 4.0 + WidthM * WidthM / 4.0 + HeightM * HeightM / 4.0);

        /// <summary>Share of the field volume kept free around the ship (the clear sphere).</summary>
        public double ClearShare => 4.0 / 3.0 * Math.PI * ClearRadiusM * ClearRadiusM * ClearRadiusM / Volume;

        public IReadOnlyList<string> Validate(int count)
        {
            var e = new List<string>();
            if (LengthM <= 0 || WidthM <= 0 || HeightM <= 0)
            {
                e.Add("field dimensions must be positive");
            }

            if (count <= 0)
            {
                e.Add("count must be positive");
            }
            else if (Volume > 0 && Math.Pow(Volume / count, 1.0 / 3.0) < 2.0)
            {
                e.Add("field too dense: cell edge below 2 m");
            }

            if (ChunkM < 2f)
            {
                e.Add("chunk size too small");
            }

            if (LayoutVersion < 1 || LayoutVersion > CurrentLayoutVersion)
            {
                e.Add("unknown layout version " + LayoutVersion);
            }

            if (LayoutVersion >= 2)
            {
                if (Layers == null || Layers.Length == 0)
                {
                    e.Add("layout 2 needs size layers");
                }
                else
                {
                    for (int i = 0; i < Layers.Length; i++)
                    {
                        var l = Layers[i];
                        double sum = 0;
                        for (int s = 0; s < 4; s++)
                        {
                            sum += l.Share[s];
                            if (l.Share[s] < 0)
                            {
                                e.Add("negative share in layer " + i);
                            }
                        }

                        if (i < Layers.Length - 1 && Math.Abs(sum - 1.0) > 1e-6)
                        {
                            e.Add("shares of layer " + i + " must add up to 1");
                        }

                        if (i > 0 && l.OuterM <= Layers[i - 1].OuterM && i < Layers.Length - 1)
                        {
                            e.Add("layers must grow outwards");
                        }
                    }
                }
            }

            return e;
        }
    }

    /// <summary>
    /// One spherical shell of the V2.3 layered field. <see cref="OuterM"/> is the outer edge measured from the edge of the
    /// clear zone (the last layer ignores it); <see cref="Share"/> is the wanted share of each size class (index =
    /// (int)V2SizeClass) among the objects placed in this shell. The last layer takes the remainder of every class.
    /// </summary>
    public sealed class V2SizeLayer
    {
        public string Name;
        public float OuterM;
        public double[] Share = new double[4];

        public V2SizeLayer(string name, float outerM, double small, double medium, double large, double huge)
        {
            Name = name;
            OuterM = outerM;
            Share = new[] { small, medium, large, huge };
        }

        /// <summary>
        /// The chosen V2.3 layers (variant B of docs/V23_DEBRIS_DISTRIBUTION.md): a small-only start right outside the clear
        /// zone, then small + medium, then the first large objects; huge ones only far out.
        /// </summary>
        public static V2SizeLayer[] Standard() => Variant("B");

        /// <summary>The three variants measured for docs/V23_DEBRIS_DISTRIBUTION.md (A = the owner's starting hypothesis).</summary>
        public static V2SizeLayer[] Variant(string id)
        {
            switch (id)
            {
                case "A":
                    return new[]
                    {
                        new V2SizeLayer("start", 15f, 1.00, 0.00, 0.00, 0.00),
                        new V2SizeLayer("second", 35f, 0.80, 0.20, 0.00, 0.00),
                        new V2SizeLayer("third", 65f, 0.60, 0.40, 0.00, 0.00),
                        new V2SizeLayer("fourth", 110f, 0.45, 0.52, 0.03, 0.00),
                        new V2SizeLayer("outer", float.MaxValue, 0, 0, 0, 0),
                    };
                case "C":
                    return new[]
                    {
                        new V2SizeLayer("start", 22f, 1.00, 0.00, 0.00, 0.00),
                        new V2SizeLayer("second", 45f, 0.80, 0.20, 0.00, 0.00),
                        new V2SizeLayer("third", 75f, 0.60, 0.40, 0.00, 0.00),
                        new V2SizeLayer("fourth", 110f, 0.57, 0.405, 0.025, 0.00),
                        new V2SizeLayer("outer", float.MaxValue, 0, 0, 0, 0),
                    };
                default: // "B"
                    return new[]
                    {
                        // shares calibrated on the real volumes so the outer shell ends near 30/63/5/1 (A leaves it with no medium)
                        new V2SizeLayer("start", 18f, 1.00, 0.00, 0.00, 0.00),
                        new V2SizeLayer("second", 38f, 0.80, 0.20, 0.00, 0.00),
                        new V2SizeLayer("third", 65f, 0.66, 0.34, 0.00, 0.00),
                        new V2SizeLayer("fourth", 100f, 0.62, 0.355, 0.025, 0.00),
                        new V2SizeLayer("outer", float.MaxValue, 0, 0, 0, 0),
                    };
            }
        }
    }

    /// <summary>
    /// Stratified, jittered placement of every original ID on a 3D cell grid (one object per cell, cells chosen without bias).
    /// Properties never influence the position (no distance tiers); bounding spheres never overlap by construction.
    /// Positions are stored as flat float arrays (12 bytes per ID) so 100,000 IDs cost about 1.2 MB.
    /// </summary>
    public sealed class V2FieldLayout
    {
        private const ulong CellSalt = 0xF1E1D5A17ACEUL;
        private const ulong JitterSalt = 0x71773E75A1UL;

        /// <summary>The field of the current sector (the whole field in runs without sectors).</summary>
        public V2FieldConfig Config { get; private set; }
        /// <summary>All originals, whatever their sector.</summary>
        public readonly int Count;
        public float CellEdge { get; private set; }
        public int Nx { get; private set; }
        public int Ny { get; private set; }
        public int Nz { get; private set; }
        public readonly float[] X, Y, Z;
        /// <summary>Bounding-sphere radius per ID (metres), derived from the volume in litres.</summary>
        public readonly float[] Radius;

        // Chunk grid of the current sector. Sectors overlap in space (the ship is the origin of each), so every query, chunk walk
        // and search must see one sector only: SelectSector swaps these fields.
        private int _cx, _cy, _cz;
        private int[] _chunkStart;
        private int[] _chunkItems;

        /// <summary>One sector: its geometry and its own chunk index.</summary>
        private sealed class Part
        {
            public V2FieldConfig Config;
            public float Edge;
            public int Nx, Ny, Nz;
            public int[] ChunkStart, ChunkItems;
            public int[] Alive;
        }

        private Part[] _parts;
        private byte[] _sectorOf;

        /// <summary>Number of sectors; 1 for a run that is a single field.</summary>
        public int SectorCount => _parts.Length;
        public int Sector { get; private set; }

        /// <summary>Sector of an original (0 in a single field).</summary>
        public int SectorOf(int id) => _sectorOf == null ? 0 : _sectorOf[id];

        public bool InCurrentSector(int id) => SectorOf(id) == Sector;

        /// <summary>From now on chunks, queries and counts cover this sector only. Positions of other sectors stay readable.</summary>
        public void SelectSector(int sector)
        {
            var p = _parts[sector];
            Sector = sector;
            Config = p.Config;
            CellEdge = p.Edge;
            Nx = p.Nx;
            Ny = p.Ny;
            Nz = p.Nz;
            SetChunkGrid(p.Config);
            _chunkStart = p.ChunkStart;
            _chunkItems = p.ChunkItems;
            _alive = p.Alive;
        }

        private void SetChunkGrid(V2FieldConfig cfg)
        {
            Config = cfg;
            _cx = Math.Max(1, (int)Math.Ceiling(cfg.LengthM / cfg.ChunkM));
            _cy = Math.Max(1, (int)Math.Ceiling(cfg.WidthM / cfg.ChunkM));
            _cz = Math.Max(1, (int)Math.Ceiling(cfg.HeightM / cfg.ChunkM));
        }

        private V2FieldLayout(int count)
        {
            Count = count;
            X = new float[count];
            Y = new float[count];
            Z = new float[count];
            Radius = new float[count];
        }

        private void IndexChunks(Part part, int[] ids)
        {
            SetChunkGrid(part.Config);
            var counts = new int[_cx * _cy * _cz + 1];
            foreach (int i in ids)
            {
                counts[ChunkIndex(X[i], Y[i], Z[i]) + 1]++;
            }

            for (int i = 1; i < counts.Length; i++)
            {
                counts[i] += counts[i - 1];
            }

            part.ChunkStart = counts;
            part.ChunkItems = new int[ids.Length];
            var fill = new int[_cx * _cy * _cz];
            foreach (int i in ids)
            {
                int c = ChunkIndex(X[i], Y[i], Z[i]);
                part.ChunkItems[counts[c] + fill[c]++] = i;
            }
        }

        public int ChunkCount => _cx * _cy * _cz;

        public static V2FieldLayout Build(V2WorldConfig world, V2DebrisSpec[] specs, V2FieldConfig cfg)
        {
            int total = specs.Length;
            var errs = cfg.Validate(total);
            if (errs.Count > 0)
            {
                throw new ArgumentException("Invalid field config: " + string.Join("; ", errs));
            }

            var f = new V2FieldLayout(total);
            var map = cfg.LayoutVersion >= V2SectorMap.FirstLayoutVersion ? V2SectorMap.Build(world, specs) : null;
            int sectors = map == null ? 1 : V2SectorMap.Count;
            f._sectorOf = map?.SectorOf;
            f._parts = new Part[sectors];
            f.LayerOf = cfg.LayoutVersion >= 2 ? new byte[total] : null;
            for (int s = 0; s < sectors; s++)
            {
                var ids = new int[map == null ? total : map.Size[s]];
                for (int id = 0, k = 0; id < total; id++)
                {
                    if (map == null || map.SectorOf[id] == s)
                    {
                        ids[k++] = id;
                    }
                }

                f.PlaceSector(s, ids, world, specs, map == null ? cfg : cfg.ForSector(ids.Length, total, V2SectorMap.Defs[s].EasyStart));
            }

            f.SelectSector(0);
            return f;
        }

        /// <summary>Places the given IDs in a field of their own around the ship.</summary>
        private void PlaceSector(int sector, int[] ids, V2WorldConfig world, V2DebrisSpec[] specs, V2FieldConfig cfg)
        {
            int n = ids.Length;
            ulong salt = (ulong)sector * 0x9E3779B97F4A7C15UL; // 0 for a single field: old runs stay bit for bit

            // Cell grid with at least n FREE cells (outside the clear sphere around the ship), each cell as close to cubic as possible.
            double edge = Math.Pow(cfg.Volume * (1.0 - Math.Min(0.9, cfg.ClearShare)) / n, 1.0 / 3.0);
            int nx = Math.Max(1, (int)Math.Floor(cfg.LengthM / edge));
            int ny = Math.Max(1, (int)Math.Floor(cfg.WidthM / edge));
            int nz = Math.Max(1, (int)Math.Floor(cfg.HeightM / edge));
            while (FreeCells(cfg, nx, ny, nz) < n)
            {
                // grow the axis whose cell is currently the biggest
                float ex = cfg.LengthM / nx, ey = cfg.WidthM / ny, ez = cfg.HeightM / nz;
                if (ex >= ey && ex >= ez)
                {
                    nx++;
                }
                else if (ey >= ez)
                {
                    ny++;
                }
                else
                {
                    nz++;
                }
            }

            float cex = cfg.LengthM / nx, cey = cfg.WidthM / ny, cez = cfg.HeightM / nz;

            // Choose n distinct free cells without bias, then assign them to IDs in shuffled order
            // (the assignment order is independent from category/rarity, so everything is mixed).
            var free = new List<int>(n + n / 8);
            long all = (long)nx * ny * nz;
            for (int c = 0; c < all; c++)
            {
                if (!CellCleared(cfg, nx, ny, nz, c))
                {
                    free.Add(c);
                }
            }

            int cells = free.Count;
            var order = free.ToArray();
            var rng = DeterministicRandom.Derive(world.Seed, unchecked(CellSalt + salt));
            for (int i = 0; i < n; i++)
            {
                int j = i + rng.Range(0, (int)(cells - i));
                int t = order[i];
                order[i] = order[j];
                order[j] = t;
            }

            // V2.3 (layout 2): the same n cells, but which ID gets which cell follows the size layers. Layout 1 keeps the
            // V2.2 assignment (cell = order[id]) bit for bit, so V2.2 saves load with their debris exactly where it was.
            int violations = 0;
            int[] cellOf = cfg.LayoutVersion >= 2 ? AssignLayers(world.Seed, unchecked(LayerSalt + salt), ids, specs, cfg, order, nx, ny, nz, LayerOf, out violations) : null;
            LayerViolations += violations;
            float minHalf = Math.Min(cex, Math.Min(cey, cez)) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                int id = ids[i];
                int cell = cellOf != null ? cellOf[id] : order[i];
                int ix = cell % nx;
                int iy = cell / nx % ny;
                int iz = cell / (nx * ny);
                float r = RadiusFromLiters(specs[id].VolumeLiters);
                // Keep the sphere inside its cell with a clearance margin so neighbours never overlap.
                r = Math.Min(r, minHalf - cfg.MinClearanceM);
                if (r < 0.05f)
                {
                    r = 0.05f;
                }

                var j = DeterministicRandom.Derive(world.Seed, JitterSalt + (ulong)id);
                X[id] = Place(ix, cex, r, (float)j.NextDouble()) + cfg.MinX;
                Y[id] = Place(iy, cey, r, (float)j.NextDouble()) + cfg.MinY;
                Z[id] = Place(iz, cez, r, (float)j.NextDouble()) + cfg.MinZ;
                Radius[id] = r;
            }

            var part = new Part { Config = cfg, Edge = (float)Math.Pow((double)cex * cey * cez, 1.0 / 3.0), Nx = nx, Ny = ny, Nz = nz };
            IndexChunks(part, ids);
            _parts[sector] = part;
        }

        private const ulong LayerSalt = 0x1A7E5C0DE5UL;

        /// <summary>Layout 2: the size layer of every ID (index into <see cref="V2FieldConfig.Layers"/>); null for layout 1.</summary>
        public byte[] LayerOf { get; private set; }

        /// <summary>
        /// Layout 2: inner-layer cells that could not get an allowed size because the world ran out of it (they then take any
        /// remaining ID). Always 0 for the standard 100,000-ID world (tested); only tiny test worlds can hit it.
        /// </summary>
        public int LayerViolations { get; private set; }

        /// <summary>Distance of a cell centre from the ship centre (the field origin).</summary>
        private static double CellCentreDistance(V2FieldConfig cfg, int nx, int ny, int nz, long cell)
        {
            long ix = cell % nx, iy = cell / nx % ny, iz = cell / ((long)nx * ny);
            double cx = cfg.MinX + (ix + 0.5) * cfg.LengthM / nx;
            double cy = cfg.MinY + (iy + 0.5) * cfg.WidthM / ny;
            double cz = cfg.MinZ + (iz + 0.5) * cfg.HeightM / nz;
            return Math.Sqrt(cx * cx + cy * cy + cz * cz);
        }

        /// <summary>
        /// Layout 2: assigns the n chosen cells to IDs by size layer. Inner layers get their shares (largest-remainder quotas)
        /// from shuffled per-size pools; the outer layer takes everything left, so the global count of every size class, every
        /// category and every rare is unchanged. Deterministic per seed.
        /// </summary>
        private static int[] AssignLayers(ulong seed, ulong salt, int[] ids, V2DebrisSpec[] specs, V2FieldConfig cfg, int[] order, int nx, int ny, int nz,
            byte[] layerOf, out int violations)
        {
            int n = ids.Length;
            var layers = cfg.Layers;
            int last = layers.Length - 1;
            var slots = new List<int>[layers.Length];
            for (int k = 0; k <= last; k++)
            {
                slots[k] = new List<int>();
            }

            for (int i = 0; i < n; i++)
            {
                int cell = order[i];
                double d = CellCentreDistance(cfg, nx, ny, nz, cell) - cfg.ClearRadiusM;
                int k = 0;
                while (k < last && d >= layers[k].OuterM)
                {
                    k++;
                }

                slots[k].Add(cell);
            }

            var rng = DeterministicRandom.Derive(seed, salt);
            var pools = new List<int>[4];
            for (int s = 0; s < 4; s++)
            {
                pools[s] = new List<int>();
            }

            foreach (int id in ids)
            {
                pools[(int)specs[id].LayoutSize].Add(id); // the class it was generated with: legacy runs never move
            }

            for (int s = 0; s < 4; s++)
            {
                Shuffle(pools[s], rng);
                // the 8 precious components (15,000 credits each) are taken last: they lie in the outer layer, never in the
                // small-only start, where one early find would skip the whole early game (docs/V23_DEBRIS_DISTRIBUTION.md)
                var precious = pools[s].FindAll(id => specs[id].Rare == V2Rare.PreciousComponent);
                if (precious.Count > 0)
                {
                    pools[s].RemoveAll(id => specs[id].Rare == V2Rare.PreciousComponent);
                    pools[s].AddRange(precious);
                }
            }

            var take = new int[4];
            var cellOf = new int[specs.Length];
            violations = 0;
            var rest = new List<int>();
            for (int k = 0; k < last; k++)
            {
                var s = slots[k];
                Shuffle(s, rng);
                int[] q = Quotas(s.Count, layers[k].Share);
                int pos = 0;
                for (int size = 0; size < 4; size++)
                {
                    for (int j = 0; j < q[size] && take[size] < pools[size].Count; j++)
                    {
                        int id = pools[size][take[size]++];
                        cellOf[id] = s[pos++];
                        layerOf[id] = (byte)k;
                    }
                }

                // a class ran out: fill with any other allowed class (smallest first), else hand the cell to the outer layer
                while (pos < s.Count)
                {
                    int size = 0;
                    while (size < 4 && (layers[k].Share[size] <= 0 || take[size] >= pools[size].Count))
                    {
                        size++;
                    }

                    if (size == 4)
                    {
                        rest.Add(s[pos++]);
                        violations++;
                        continue;
                    }

                    int id = pools[size][take[size]++];
                    cellOf[id] = s[pos++];
                    layerOf[id] = (byte)k;
                }
            }

            rest.AddRange(slots[last]);
            Shuffle(rest, rng);
            var left = new List<int>(rest.Count);
            for (int size = 0; size < 4; size++)
            {
                for (int t = take[size]; t < pools[size].Count; t++)
                {
                    left.Add(pools[size][t]);
                }
            }

            for (int i = 0; i < left.Count; i++)
            {
                cellOf[left[i]] = rest[i];
                layerOf[left[i]] = (byte)last;
            }

            return cellOf;
        }

        /// <summary>Largest-remainder rounding of count × shares (the parts add up to exactly count when the shares add up to 1).</summary>
        private static int[] Quotas(int count, double[] share)
        {
            var q = new int[4];
            var frac = new double[4];
            double sum = 0;
            for (int s = 0; s < 4; s++)
            {
                sum += share[s];
            }

            if (sum <= 0)
            {
                return q;
            }

            int used = 0;
            for (int s = 0; s < 4; s++)
            {
                double exact = count * share[s] / sum;
                q[s] = (int)Math.Floor(exact);
                frac[s] = exact - q[s];
                used += q[s];
            }

            while (used < count)
            {
                int best = 0;
                for (int s = 1; s < 4; s++)
                {
                    if (frac[s] > frac[best])
                    {
                        best = s;
                    }
                }

                q[best]++;
                frac[best] = -1;
                used++;
            }

            return q;
        }

        private static void Shuffle(List<int> list, DeterministicRandom rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Range(0, i + 1);
                int t = list[i];
                list[i] = list[j];
                list[j] = t;
            }
        }

        /// <summary>True when the cell centre lies inside the clear sphere around the ship (no debris there).</summary>
        private static bool CellCleared(V2FieldConfig cfg, int nx, int ny, int nz, long cell)
        {
            long ix = cell % nx, iy = cell / nx % ny, iz = cell / ((long)nx * ny);
            double cx = cfg.MinX + (ix + 0.5) * cfg.LengthM / nx;
            double cy = cfg.MinY + (iy + 0.5) * cfg.WidthM / ny;
            double cz = cfg.MinZ + (iz + 0.5) * cfg.HeightM / nz;
            // the cell's own half diagonal keeps whole cells (and so every object) outside the sphere
            double half = 0.5 * Math.Sqrt(Math.Pow(cfg.LengthM / nx, 2) + Math.Pow(cfg.WidthM / ny, 2) + Math.Pow(cfg.HeightM / nz, 2));
            double r = cfg.ClearRadiusM + half;
            return cx * cx + cy * cy + cz * cz < r * r;
        }

        private static long FreeCells(V2FieldConfig cfg, int nx, int ny, int nz)
        {
            long all = (long)nx * ny * nz, cleared = 0;
            for (long c = 0; c < all; c++)
            {
                if (CellCleared(cfg, nx, ny, nz, c))
                {
                    cleared++;
                }
            }

            return all - cleared;
        }

        /// <summary>Distance from the ship centre (the origin of field coordinates).</summary>
        public float DistanceFromShip(int id) => (float)Math.Sqrt((double)X[id] * X[id] + (double)Y[id] * Y[id] + (double)Z[id] * Z[id]);

        public static float RadiusFromLiters(int liters)
        {
            double m3 = liters / 1000.0;
            return (float)Math.Pow(3.0 * m3 / (4.0 * Math.PI), 1.0 / 3.0);
        }

        private static float Place(int index, float cell, float r, float u)
        {
            float lo = index * cell + r;
            float hi = (index + 1) * cell - r;
            return hi <= lo ? (index + 0.5f) * cell : lo + (hi - lo) * u;
        }

        public int ChunkIndex(float x, float y, float z)
        {
            int ix = Clamp((int)((x - Config.MinX) / Config.ChunkM), _cx);
            int iy = Clamp((int)((y - Config.MinY) / Config.ChunkM), _cy);
            int iz = Clamp((int)((z - Config.MinZ) / Config.ChunkM), _cz);
            return (iz * _cy + iy) * _cx + ix;
        }

        private static int Clamp(int v, int n) => v < 0 ? 0 : (v >= n ? n - 1 : v);

        public int ChunkSize(int chunk) => _chunkStart[chunk + 1] - _chunkStart[chunk];

        /// <summary>Chunk grid dimensions along length (x), width (y) and height (z).</summary>
        public int ChunksX => _cx;
        public int ChunksY => _cy;
        public int ChunksZ => _cz;

        /// <summary>Index of the first entry of a chunk in the flat item list (see <see cref="ChunkItem"/>).</summary>
        public int ChunkStart(int chunk) => _chunkStart[chunk];

        /// <summary>ID stored at a flat position; chunk c owns positions [ChunkStart(c), ChunkStart(c) + ChunkSize(c)).</summary>
        public int ChunkItem(int index) => _chunkItems[index];

        /// <summary>Axis-aligned bounds of a chunk in field coordinates.</summary>
        public void ChunkBounds(int chunk, out float minX, out float minY, out float minZ, out float size)
        {
            int ix = chunk % _cx;
            int iy = chunk / _cx % _cy;
            int iz = chunk / (_cx * _cy);
            size = Config.ChunkM;
            minX = ix * size + Config.MinX;
            minY = iy * size + Config.MinY;
            minZ = iz * size + Config.MinZ;
        }

        /// <summary>Calls <paramref name="visit"/> for every ID whose centre lies within <paramref name="radius"/> of the point.</summary>
        public void QuerySphere(float px, float py, float pz, float radius, Action<int> visit)
        {
            float cm = Config.ChunkM;
            float ox = Config.MinX, oy = Config.MinY, oz = Config.MinZ;
            int x0 = Clamp((int)Math.Floor((px - radius - ox) / cm), _cx), x1 = Clamp((int)Math.Floor((px + radius - ox) / cm), _cx);
            int y0 = Clamp((int)Math.Floor((py - radius - oy) / cm), _cy), y1 = Clamp((int)Math.Floor((py + radius - oy) / cm), _cy);
            int z0 = Clamp((int)Math.Floor((pz - radius - oz) / cm), _cz), z1 = Clamp((int)Math.Floor((pz + radius - oz) / cm), _cz);
            float r2 = radius * radius;
            for (int z = z0; z <= z1; z++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        int c = (z * _cy + y) * _cx + x;
                        for (int k = _chunkStart[c]; k < _chunkStart[c + 1]; k++)
                        {
                            int id = _chunkItems[k];
                            float dx = X[id] - px, dy = Y[id] - py, dz = Z[id] - pz;
                            if (dx * dx + dy * dy + dz * dz <= r2)
                            {
                                visit(id);
                            }
                        }
                    }
                }
            }
        }

        // ---- V2.2 live index: free (InWorld) originals per chunk and size class, kept by the ledger's presence hook ----

        private int[] _alive;
        private int[] _chunkOf;
        private V2Ledger _ledger;

        /// <summary>
        /// Binds the per-chunk count of free originals to a ledger (rebuilt from its current states; call again after a load).
        /// Searches then skip chunks that hold nothing free, which keeps late-game drone searches cheap.
        /// </summary>
        public void BindLedger(V2Ledger ledger)
        {
            if (_ledger != null)
            {
                _ledger.FieldPresenceChanged -= OnPresence;
            }

            _ledger = ledger;
            if (ledger == null)
            {
                _alive = null;
                foreach (var part in _parts)
                {
                    part.Alive = null;
                }

                return;
            }

            if (_chunkOf == null)
            {
                _chunkOf = new int[Count];
                foreach (var part in _parts)
                {
                    for (int c = 0; c + 1 < part.ChunkStart.Length; c++)
                    {
                        for (int k = part.ChunkStart[c]; k < part.ChunkStart[c + 1]; k++)
                        {
                            _chunkOf[part.ChunkItems[k]] = c;
                        }
                    }
                }
            }

            foreach (var part in _parts)
            {
                part.Alive = new int[(part.ChunkStart.Length - 1) * 4];
            }

            _alive = _parts[Sector].Alive;
            for (int i = 0; i < Count && i < ledger.OriginalCount; i++)
            {
                if (ledger.StateOf(i) == V2PieceState.InWorld)
                {
                    _parts[SectorOf(i)].Alive[_chunkOf[i] * 4 + (int)ledger.SizeOf(i)]++;
                }
            }

            ledger.FieldPresenceChanged += OnPresence;
        }

        private void OnPresence(int piece, bool free)
        {
            if (_alive != null && piece < Count)
            {
                _parts[SectorOf(piece)].Alive[_chunkOf[piece] * 4 + (int)_ledger.SizeOf(piece)] += free ? 1 : -1;
            }
        }

        /// <summary>Free originals of the size range in a chunk (-1 when no ledger is bound).</summary>
        public int AliveIn(int chunk, V2SizeClass min = V2SizeClass.Small, V2SizeClass max = V2SizeClass.Huge)
        {
            if (_alive == null)
            {
                return -1;
            }

            int n = 0;
            for (int s = (int)min; s <= (int)max; s++)
            {
                n += _alive[chunk * 4 + s];
            }

            return n;
        }

        /// <summary>Free originals left in the current sector per size class (index = (int)V2SizeClass); null when unbound.</summary>
        public int[] AliveBySize()
        {
            if (_alive == null)
            {
                return null;
            }

            var r = new int[4];
            for (int i = 0; i < _alive.Length; i++)
            {
                r[i & 3] += _alive[i];
            }

            return r;
        }

        /// <summary>Nearest ID to a point among those accepted by <paramref name="accept"/> (-1 if none within maxRadius).</summary>
        public int Nearest(float px, float py, float pz, float maxRadius, Func<int, bool> accept) =>
            Nearest(px, py, pz, maxRadius, accept, V2SizeClass.Small, V2SizeClass.Huge);

        /// <summary>
        /// Nearest ID within <paramref name="maxRadius"/> accepted by <paramref name="accept"/>. With a bound ledger, chunks holding no
        /// free original of the size range [min, max] are skipped without looking at their items.
        /// </summary>
        public int Nearest(float px, float py, float pz, float maxRadius, Func<int, bool> accept, V2SizeClass min, V2SizeClass max)
        {
            // V2.1 (M8): inlined chunk walk, no per-call closure allocation (drones and buoys call this often)
            int best = -1;
            float bestD = maxRadius * maxRadius;
            float cm = Config.ChunkM;
            float ox = Config.MinX, oy = Config.MinY, oz = Config.MinZ;
            int x0 = Clamp((int)Math.Floor((px - maxRadius - ox) / cm), _cx), x1 = Clamp((int)Math.Floor((px + maxRadius - ox) / cm), _cx);
            int y0 = Clamp((int)Math.Floor((py - maxRadius - oy) / cm), _cy), y1 = Clamp((int)Math.Floor((py + maxRadius - oy) / cm), _cy);
            int z0 = Clamp((int)Math.Floor((pz - maxRadius - oz) / cm), _cz), z1 = Clamp((int)Math.Floor((pz + maxRadius - oz) / cm), _cz);
            for (int z = z0; z <= z1; z++)
            {
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        int c = (z * _cy + y) * _cx + x;
                        if (_alive != null && AliveIn(c, min, max) == 0)
                        {
                            continue; // nothing free of that size here
                        }

                        // the chunk's closest point is farther than the best hit: skip it
                        float cx0 = ox + x * cm, cy0 = oy + y * cm, cz0 = oz + z * cm;
                        float qx = px < cx0 ? cx0 - px : px > cx0 + cm ? px - cx0 - cm : 0f;
                        float qy = py < cy0 ? cy0 - py : py > cy0 + cm ? py - cy0 - cm : 0f;
                        float qz = pz < cz0 ? cz0 - pz : pz > cz0 + cm ? pz - cz0 - cm : 0f;
                        if (qx * qx + qy * qy + qz * qz > bestD)
                        {
                            continue;
                        }

                        for (int k = _chunkStart[c]; k < _chunkStart[c + 1]; k++)
                        {
                            int id = _chunkItems[k];
                            float dx = X[id] - px, dy = Y[id] - py, dz = Z[id] - pz;
                            float d = dx * dx + dy * dy + dz * dz;
                            if (d <= bestD && (accept == null || accept(id)))
                            {
                                bestD = d;
                                best = id;
                            }
                        }
                    }
                }
            }

            return best;
        }
    }

    /// <summary>Quality metrics of a layout, reported in docs/V2_WORLD_DENSITY.md.</summary>
    public sealed class V2DensityReport
    {
        public int Count;
        public float CellEdgeM;
        public double MeanNnM, NnP05M, NnP50M, NnP95M;
        public double ChunkMean, ChunkP10, ChunkP90, ChunkMin, ChunkMax;
        public double MaxDistanceFromShipM;
        public double RoundTripBoostSec, RoundTripWalkSec;
        public double Within60mShare, Within120mShare, Within200mShare;
        public int OverlapPairs;
        public double ScreenCoveragePercent;
        public int VisibleObjects60m;
        public double SpecialShareNearShip, SpecialShareFar;
    }

    public static class V2DensityMetrics
    {
        public static V2DensityReport Measure(V2FieldLayout f, V2DebrisSpec[] specs, float boostSpeed = 13.2f, float walkSpeed = 6f)
        {
            int n = f.Count;
            var rep = new V2DensityReport { Count = n, CellEdgeM = f.CellEdge };

            // nearest neighbours + overlap check through the chunk grid
            var nn = new double[n];
            for (int i = 0; i < n; i++)
            {
                float best = float.MaxValue;
                int ii = i;
                f.QuerySphere(f.X[i], f.Y[i], f.Z[i], f.CellEdge * 2.2f, j =>
                {
                    if (j == ii)
                    {
                        return;
                    }

                    float dx = f.X[ii] - f.X[j], dy = f.Y[ii] - f.Y[j], dz = f.Z[ii] - f.Z[j];
                    float d = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (d < best)
                    {
                        best = d;
                    }

                    if (j > ii && d < f.Radius[ii] + f.Radius[j])
                    {
                        rep.OverlapPairs++;
                    }
                });
                nn[i] = best;
            }

            Array.Sort(nn);
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                sum += nn[i];
            }

            rep.MeanNnM = sum / n;
            rep.NnP05M = nn[(int)(0.05 * (n - 1))];
            rep.NnP50M = nn[(int)(0.50 * (n - 1))];
            rep.NnP95M = nn[(int)(0.95 * (n - 1))];

            // chunk occupancy over the interior chunks: fully inside the box and fully outside the clear zone (edge chunks and the
            // chunks around the ship are partial by construction, they say nothing about how even the field is)
            var interior = new List<double>();
            var cfg = f.Config;
            for (int c = 0; c < f.ChunkCount; c++)
            {
                f.ChunkBounds(c, out float x0, out float y0, out float z0, out float s);
                bool inside = x0 + s <= cfg.MinX + cfg.LengthM + 1e-3f && y0 + s <= cfg.MinY + cfg.WidthM + 1e-3f && z0 + s <= cfg.MinZ + cfg.HeightM + 1e-3f;
                float qx = Math.Max(0, Math.Max(x0, -(x0 + s))), qy = Math.Max(0, Math.Max(y0, -(y0 + s))), qz = Math.Max(0, Math.Max(z0, -(z0 + s)));
                bool clearOfShip = Math.Sqrt(qx * qx + qy * qy + qz * qz) > cfg.ClearRadiusM + f.CellEdge;
                if (inside && clearOfShip)
                {
                    interior.Add(f.ChunkSize(c));
                }
            }

            var occ = interior.Count > 0 ? interior.ToArray() : new double[] { 0 };
            int cc = occ.Length;
            Array.Sort(occ);
            double s2 = 0;
            for (int c = 0; c < cc; c++)
            {
                s2 += occ[c];
            }

            rep.ChunkMean = s2 / cc;
            rep.ChunkP10 = occ[(int)(0.10 * (cc - 1))];
            rep.ChunkP90 = occ[(int)(0.90 * (cc - 1))];
            rep.ChunkMin = occ[0];
            rep.ChunkMax = occ[cc - 1];

            // oxygen reach (ship at origin)
            double maxD = 0;
            int w60 = 0, w120 = 0, w200 = 0;
            for (int i = 0; i < n; i++)
            {
                double d = Math.Sqrt((double)f.X[i] * f.X[i] + (double)f.Y[i] * f.Y[i] + (double)f.Z[i] * f.Z[i]);
                if (d > maxD)
                {
                    maxD = d;
                }

                if (d <= 60)
                {
                    w60++;
                }

                if (d <= 120)
                {
                    w120++;
                }

                if (d <= 200)
                {
                    w200++;
                }
            }

            rep.MaxDistanceFromShipM = maxD;
            rep.RoundTripBoostSec = 2 * maxD / boostSpeed;
            rep.RoundTripWalkSec = 2 * maxD / walkSpeed;
            rep.Within60mShare = (double)w60 / n;
            rep.Within120mShare = (double)w120 / n;
            rep.Within200mShare = (double)w200 / n;

            // screen coverage: camera at the ship looking along +X (90 deg vertical FOV, 16:9), objects within 60 m
            var vis = new List<int>();
            f.QuerySphere(0, 0, 0, 60f, id => vis.Add(id));
            double tanV = Math.Tan(45.0 * Math.PI / 180.0);
            double tanH = tanV * 16.0 / 9.0;
            double covered = 0;
            int visible = 0;
            foreach (int id in vis)
            {
                double depth = f.X[id];
                if (depth < 1.0)
                {
                    continue;
                }

                if (Math.Abs(f.Y[id]) > depth * tanH || Math.Abs(f.Z[id]) > depth * tanV)
                {
                    continue;
                }

                visible++;
                double ang = f.Radius[id] / depth; // radius in tangent units
                double area = Math.PI * ang * ang;
                covered += area / (4.0 * tanH * tanV);
            }

            rep.VisibleObjects60m = visible;
            rep.ScreenCoveragePercent = Math.Min(100.0, covered * 100.0); // overlap not subtracted: an upper bound

            // mixing: share of the 1,000 most valuable IDs within 60 m vs the field average (should be ~equal)
            int special = 0;
            for (int i = 0; i < n; i++)
            {
                if (specs[i].Category == V2Category.HighValueLarge || specs[i].Category == V2Category.LargeWreckage)
                {
                    special++;
                }
            }

            int nearSpecial = 0, nearAll = 0;
            for (int i = 0; i < n; i++)
            {
                double d = Math.Sqrt((double)f.X[i] * f.X[i] + (double)f.Y[i] * f.Y[i] + (double)f.Z[i] * f.Z[i]);
                if (d <= 100)
                {
                    nearAll++;
                    if (specs[i].Category == V2Category.HighValueLarge || specs[i].Category == V2Category.LargeWreckage)
                    {
                        nearSpecial++;
                    }
                }
            }

            rep.SpecialShareFar = (double)special / n;
            rep.SpecialShareNearShip = nearAll == 0 ? 0 : (double)nearSpecial / nearAll;
            return rep;
        }
    }
}
