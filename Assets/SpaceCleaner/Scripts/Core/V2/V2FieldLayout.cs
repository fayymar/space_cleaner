using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>Geometry of the single continuous junk field. The mother ship sits at the origin; the field extends along +X.</summary>
    public sealed class V2FieldConfig
    {
        /// <summary>Depth of the field away from the ship (x from 0 to LengthM).</summary>
        public float LengthM = 300f;
        public float WidthM = 160f;
        public float HeightM = 160f;
        /// <summary>Spatial hash chunk edge (used for neighbour queries, drone search and render streaming).</summary>
        public float ChunkM = 20f;
        /// <summary>Bounding-sphere radius is clamped to this share of half a cell so neighbours can never overlap.</summary>
        public float MinClearanceM = 0.15f;

        public float Volume => LengthM * WidthM * HeightM;

        public static V2FieldConfig Default() => new V2FieldConfig();

        /// <summary>
        /// Upper bound of the distance from the ship (the origin) to any point of the field, for ANY seed:
        /// placement never leaves the box [0, L] x [-W/2, W/2] x [-H/2, H/2]. The largest drone radius must reach it.
        /// </summary>
        public double MaxDistanceFromShipM => Math.Sqrt((double)LengthM * LengthM + WidthM * WidthM / 4.0 + HeightM * HeightM / 4.0);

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

            return e;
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

        public readonly V2FieldConfig Config;
        public readonly int Count;
        public readonly float CellEdge;
        public readonly int Nx, Ny, Nz;
        public readonly float[] X, Y, Z;
        /// <summary>Bounding-sphere radius per ID (metres), derived from the volume in litres.</summary>
        public readonly float[] Radius;

        private readonly int _cx, _cy, _cz;
        private readonly int[] _chunkStart;
        private readonly int[] _chunkItems;

        private V2FieldLayout(V2FieldConfig cfg, int count, float edge, int nx, int ny, int nz, float[] x, float[] y, float[] z, float[] r)
        {
            Config = cfg;
            Count = count;
            CellEdge = edge;
            Nx = nx;
            Ny = ny;
            Nz = nz;
            X = x;
            Y = y;
            Z = z;
            Radius = r;
            _cx = Math.Max(1, (int)Math.Ceiling(cfg.LengthM / cfg.ChunkM));
            _cy = Math.Max(1, (int)Math.Ceiling(cfg.WidthM / cfg.ChunkM));
            _cz = Math.Max(1, (int)Math.Ceiling(cfg.HeightM / cfg.ChunkM));
            var counts = new int[_cx * _cy * _cz + 1];
            for (int i = 0; i < count; i++)
            {
                counts[ChunkIndex(x[i], y[i], z[i]) + 1]++;
            }

            for (int i = 1; i < counts.Length; i++)
            {
                counts[i] += counts[i - 1];
            }

            _chunkStart = counts;
            _chunkItems = new int[count];
            var fill = new int[_cx * _cy * _cz];
            for (int i = 0; i < count; i++)
            {
                int c = ChunkIndex(x[i], y[i], z[i]);
                _chunkItems[_chunkStart[c] + fill[c]++] = i;
            }
        }

        public int ChunkCount => _cx * _cy * _cz;

        public static V2FieldLayout Build(V2WorldConfig world, V2DebrisSpec[] specs, V2FieldConfig cfg)
        {
            int n = specs.Length;
            var errs = cfg.Validate(n);
            if (errs.Count > 0)
            {
                throw new ArgumentException("Invalid field config: " + string.Join("; ", errs));
            }

            // Cell grid with at least n cells, each cell as close to cubic as possible.
            double edge = Math.Pow(cfg.Volume / n, 1.0 / 3.0);
            int nx = Math.Max(1, (int)Math.Floor(cfg.LengthM / edge));
            int ny = Math.Max(1, (int)Math.Floor(cfg.WidthM / edge));
            int nz = Math.Max(1, (int)Math.Floor(cfg.HeightM / edge));
            while ((long)nx * ny * nz < n)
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
            long cells = (long)nx * ny * nz;

            // Choose n distinct cells without bias, then assign them to IDs in shuffled order
            // (the assignment order is independent from category/rarity, so everything is mixed).
            var order = new int[cells];
            for (int i = 0; i < cells; i++)
            {
                order[i] = i;
            }

            var rng = DeterministicRandom.Derive(world.Seed, CellSalt);
            for (int i = 0; i < n; i++)
            {
                int j = i + rng.Range(0, (int)(cells - i));
                int t = order[i];
                order[i] = order[j];
                order[j] = t;
            }

            var xs = new float[n];
            var ys = new float[n];
            var zs = new float[n];
            var rs = new float[n];
            float minHalf = Math.Min(cex, Math.Min(cey, cez)) * 0.5f;
            for (int id = 0; id < n; id++)
            {
                int cell = order[id];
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
                xs[id] = Place(ix, cex, r, (float)j.NextDouble());
                ys[id] = Place(iy, cey, r, (float)j.NextDouble()) - cfg.WidthM * 0.5f;
                zs[id] = Place(iz, cez, r, (float)j.NextDouble()) - cfg.HeightM * 0.5f;
                rs[id] = r;
            }

            return new V2FieldLayout(cfg, n, (float)Math.Pow((double)cex * cey * cez, 1.0 / 3.0), nx, ny, nz, xs, ys, zs, rs);
        }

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
            int ix = Clamp((int)(x / Config.ChunkM), _cx);
            int iy = Clamp((int)((y + Config.WidthM * 0.5f) / Config.ChunkM), _cy);
            int iz = Clamp((int)((z + Config.HeightM * 0.5f) / Config.ChunkM), _cz);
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
            minX = ix * size;
            minY = iy * size - Config.WidthM * 0.5f;
            minZ = iz * size - Config.HeightM * 0.5f;
        }

        /// <summary>Calls <paramref name="visit"/> for every ID whose centre lies within <paramref name="radius"/> of the point.</summary>
        public void QuerySphere(float px, float py, float pz, float radius, Action<int> visit)
        {
            float cm = Config.ChunkM;
            int x0 = Clamp((int)((px - radius) / cm), _cx), x1 = Clamp((int)((px + radius) / cm), _cx);
            int y0 = Clamp((int)((py - radius + Config.WidthM * 0.5f) / cm), _cy), y1 = Clamp((int)((py + radius + Config.WidthM * 0.5f) / cm), _cy);
            int z0 = Clamp((int)((pz - radius + Config.HeightM * 0.5f) / cm), _cz), z1 = Clamp((int)((pz + radius + Config.HeightM * 0.5f) / cm), _cz);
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

        /// <summary>Nearest ID to a point among those accepted by <paramref name="accept"/> (-1 if none within maxRadius).</summary>
        public int Nearest(float px, float py, float pz, float maxRadius, Func<int, bool> accept)
        {
            // V2.1 (M8): inlined chunk walk, no per-call closure allocation (drones and buoys call this often)
            int best = -1;
            float bestD = maxRadius * maxRadius;
            float cm = Config.ChunkM;
            int x0 = Clamp((int)((px - maxRadius) / cm), _cx), x1 = Clamp((int)((px + maxRadius) / cm), _cx);
            int y0 = Clamp((int)((py - maxRadius + Config.WidthM * 0.5f) / cm), _cy), y1 = Clamp((int)((py + maxRadius + Config.WidthM * 0.5f) / cm), _cy);
            int z0 = Clamp((int)((pz - maxRadius + Config.HeightM * 0.5f) / cm), _cz), z1 = Clamp((int)((pz + maxRadius + Config.HeightM * 0.5f) / cm), _cz);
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

            // chunk occupancy (only chunks that intersect the field volume, all chunks here)
            int cc = f.ChunkCount;
            var occ = new double[cc];
            for (int c = 0; c < cc; c++)
            {
                occ[c] = f.ChunkSize(c);
            }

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
