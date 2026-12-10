using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Original low-poly meshes built from code: debris shapes, the Earth and the star field.
    /// Faces are flat-shaded (no shared vertices) for the low-poly look. The editor generator saves
    /// these as assets; at runtime they serve as a fallback if an asset is missing.
    /// </summary>
    public static class ProceduralMeshes
    {
        public const int EarthOceanSubmesh = 0;
        public const int EarthLandSubmesh = 1;
        public const int EarthIceSubmesh = 2;

        private static readonly Dictionary<int, Mesh> FallbackCache = new Dictionary<int, Mesh>();

        /// <summary>
        /// Names of the debris meshes, in the order of the prototype debris types: five small kinds,
        /// then the three wreck parts (solar panel, hull section, engine block). Wreck parts are long
        /// along local +Z so they point away from the wreck they are attached to.
        /// </summary>
        public static readonly string[] DebrisMeshNames =
        {
            "Debris_Bolt", "Debris_Wire", "Debris_Board", "Debris_Panel", "Debris_Tank",
            "Debris_SolarPanel", "Debris_HullSection", "Debris_EngineBlock",
        };

        /// <summary>Bodies of the large wrecks, in the order of the prototype wreck types.</summary>
        public static readonly string[] WreckBodyMeshNames = { "Wreck_Satellite", "Wreck_FuelTank", "Wreck_RocketStage" };

        /// <summary>
        /// Half height of each wreck body (unit radius: attachment points sit at distance 1 from the
        /// vertical axis). The solid collider is a vertical capsule of radius <see cref="WreckColliderRadius"/>.
        /// </summary>
        public static readonly float[] WreckBodyHalfHeights = { 0.85f, 1.5f, 1.8f };

        public const float WreckColliderRadius = 0.85f;

        private static int Wrap(int index, int length) => ((index % length) + length) % length;

        public static Mesh CreateDebris(int typeIndex)
        {
            switch (Wrap(typeIndex, DebrisMeshNames.Length))
            {
                case 0: return CreateBolt();
                case 1: return CreateWire();
                case 2: return CreateBoard();
                case 3: return CreatePanel();
                case 4: return CreateTankFragment();
                case 5: return CreateSolarPanel();
                case 6: return CreateHullSection();
                default: return CreateEngineBlock();
            }
        }

        public static Mesh CreateWreckBody(int kind)
        {
            switch (Wrap(kind, WreckBodyMeshNames.Length))
            {
                case 0: return CreateSatelliteBody();
                case 1: return CreateFuelTankBody();
                default: return CreateRocketStageBody();
            }
        }

        public static float WreckBodyHalfHeight(int kind) => WreckBodyHalfHeights[Wrap(kind, WreckBodyHalfHeights.Length)];

        /// <summary>Cached runtime mesh for a debris type, used when no asset was assigned.</summary>
        public static Mesh Fallback(int typeIndex)
        {
            int key = Wrap(typeIndex, DebrisMeshNames.Length);
            if (!FallbackCache.TryGetValue(key, out var mesh) || mesh == null)
            {
                mesh = CreateDebris(key);
                FallbackCache[key] = mesh;
            }

            return mesh;
        }

        /// <summary>Cached runtime wreck body, used when no asset was assigned.</summary>
        public static Mesh FallbackWreckBody(int kind)
        {
            int key = 1000 + Wrap(kind, WreckBodyMeshNames.Length);
            if (!FallbackCache.TryGetValue(key, out var mesh) || mesh == null)
            {
                mesh = CreateWreckBody(key - 1000);
                FallbackCache[key] = mesh;
            }

            return mesh;
        }

        /// <summary>M5 collector drone: a flat body, four rotor rings on arms and a grabber below (original design).</summary>
        public static Mesh CreateDrone()
        {
            var b = new FlatMeshBuilder("Drone_Collector");
            b.AddBox(Vector3.zero, new Vector3(0.5f, 0.16f, 0.5f), Quaternion.identity);
            b.AddPrism(new Vector3(0f, 0.12f, 0.05f), Vector3.up, 0.14f, 0.1f, 6); // sensor dome
            for (int i = 0; i < 4; i++)
            {
                var dir = Quaternion.Euler(0f, 45f + 90f * i, 0f) * Vector3.forward;
                b.AddBox(dir * 0.32f, new Vector3(0.06f, 0.05f, 0.34f), Quaternion.LookRotation(dir));
                b.AddPrism(dir * 0.5f + Vector3.up * 0.04f, Vector3.up, 0.17f, 0.03f, 8); // rotor disc
            }

            b.AddFrustum(new Vector3(0f, -0.16f, 0f), Vector3.down, 0.12f, 0.05f, 0.16f, 6); // grabber
            return b.Build();
        }

        /// <summary>M7 flight recorder ("black box"): a rugged case with corner guards and a handle (original design).</summary>
        public static Mesh CreateBlackBox()
        {
            var b = new FlatMeshBuilder("Story_BlackBox");
            b.AddBox(Vector3.zero, new Vector3(0.9f, 0.6f, 0.6f), Quaternion.identity);
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? -0.42f : 0.42f;
                float z = (i & 2) == 0 ? -0.27f : 0.27f;
                b.AddBox(new Vector3(x, 0f, z), new Vector3(0.12f, 0.66f, 0.12f), Quaternion.identity); // corner guard
            }

            b.AddBox(new Vector3(0f, 0.36f, 0f), new Vector3(0.5f, 0.06f, 0.08f), Quaternion.identity); // handle
            b.AddBox(new Vector3(-0.22f, 0.33f, 0f), new Vector3(0.06f, 0.08f, 0.08f), Quaternion.identity);
            b.AddBox(new Vector3(0.22f, 0.33f, 0f), new Vector3(0.06f, 0.08f, 0.08f), Quaternion.identity);
            return b.Build();
        }

        /// <summary>Small blinking lamp of the black box (a hexagonal cap).</summary>
        public static Mesh CreateBeaconLamp()
        {
            var b = new FlatMeshBuilder("Story_BlackBoxLamp");
            b.AddPrism(Vector3.zero, Vector3.up, 0.5f, 0.6f, 6);
            return b.Build();
        }

        public static Mesh CreateBolt()
        {
            var b = new FlatMeshBuilder("Debris_Bolt");
            b.AddPrism(new Vector3(0f, 0.35f, 0f), Vector3.up, 0.42f, 0.28f, 6); // hex head
            b.AddPrism(new Vector3(0f, -0.2f, 0f), Vector3.up, 0.16f, 0.85f, 6); // shaft
            b.AddPrism(new Vector3(0f, -0.25f, 0f), Vector3.up, 0.3f, 0.12f, 6); // nut
            return b.Build();
        }

        public static Mesh CreateWire()
        {
            var b = new FlatMeshBuilder("Debris_Wire");
            var points = new[]
            {
                new Vector3(-0.9f, -0.1f, 0f), new Vector3(-0.5f, 0.25f, 0.1f), new Vector3(-0.1f, 0.1f, -0.2f),
                new Vector3(0.3f, -0.25f, 0.05f), new Vector3(0.7f, 0f, 0.3f), new Vector3(0.95f, 0.3f, 0.1f),
            };
            for (int i = 0; i < points.Length - 1; i++)
            {
                Vector3 mid = (points[i] + points[i + 1]) * 0.5f;
                Vector3 dir = points[i + 1] - points[i];
                b.AddPrism(mid, dir.normalized, 0.07f, dir.magnitude + 0.08f, 4);
            }

            b.AddBox(points[points.Length - 1], new Vector3(0.18f, 0.18f, 0.25f), Quaternion.Euler(10f, 40f, 0f)); // connector
            return b.Build();
        }

        public static Mesh CreateBoard()
        {
            var b = new FlatMeshBuilder("Debris_Board");
            b.AddBox(Vector3.zero, new Vector3(1.2f, 0.07f, 0.8f), Quaternion.identity);
            b.AddBox(new Vector3(-0.25f, 0.08f, 0.1f), new Vector3(0.35f, 0.09f, 0.3f), Quaternion.identity);
            b.AddBox(new Vector3(0.3f, 0.07f, -0.15f), new Vector3(0.2f, 0.07f, 0.2f), Quaternion.identity);
            b.AddBox(new Vector3(0.35f, 0.06f, 0.25f), new Vector3(0.3f, 0.05f, 0.08f), Quaternion.identity);
            return b.Build();
        }

        public static Mesh CreatePanel()
        {
            var b = new FlatMeshBuilder("Debris_Panel");
            // Two hull plates bent along a crease, plus a stiffener rib.
            b.AddBox(new Vector3(-0.35f, 0f, 0f), new Vector3(0.75f, 0.05f, 1.1f), Quaternion.Euler(0f, 0f, 12f));
            b.AddBox(new Vector3(0.38f, 0.1f, 0.05f), new Vector3(0.75f, 0.05f, 0.95f), Quaternion.Euler(0f, 6f, -18f));
            b.AddBox(new Vector3(-0.1f, 0.06f, 0f), new Vector3(0.08f, 0.1f, 1.05f), Quaternion.Euler(0f, 0f, 5f));
            return b.Build();
        }

        public static Mesh CreateTankFragment()
        {
            var b = new FlatMeshBuilder("Debris_Tank");
            b.AddPrism(Vector3.zero, Vector3.up, 0.5f, 1.0f, 8);
            b.AddPrism(new Vector3(0f, 0.55f, 0f), Vector3.up, 0.32f, 0.12f, 8); // cap
            b.AddPrism(new Vector3(0f, 0.68f, 0f), Vector3.up, 0.1f, 0.2f, 6); // valve
            return b.Build();
        }

        // ---- wreck parts (long along +Z, centred on the origin, about one unit long)

        public static Mesh CreateSolarPanel()
        {
            var b = new FlatMeshBuilder("Debris_SolarPanel");
            b.AddPrism(new Vector3(0f, 0f, -0.42f), Vector3.forward, 0.05f, 0.22f, 6); // boom
            b.AddBox(new Vector3(0f, 0f, 0.1f), new Vector3(0.85f, 0.03f, 0.84f), Quaternion.identity); // cells
            b.AddBox(new Vector3(0f, 0.02f, 0.1f), new Vector3(0.05f, 0.04f, 0.86f), Quaternion.identity); // spine
            b.AddBox(new Vector3(0f, 0.02f, -0.3f), new Vector3(0.88f, 0.04f, 0.04f), Quaternion.identity); // frame
            b.AddBox(new Vector3(0f, 0.02f, 0.5f), new Vector3(0.88f, 0.04f, 0.04f), Quaternion.identity);
            return b.Build();
        }

        public static Mesh CreateHullSection()
        {
            var b = new FlatMeshBuilder("Debris_HullSection");
            // A curved plate (three facets) with two ribs and a bracket at the inner end.
            b.AddBox(new Vector3(-0.3f, 0.04f, 0.05f), new Vector3(0.32f, 0.05f, 0.9f), Quaternion.Euler(0f, 0f, 14f));
            b.AddBox(new Vector3(0f, 0f, 0.05f), new Vector3(0.32f, 0.05f, 0.9f), Quaternion.identity);
            b.AddBox(new Vector3(0.3f, 0.04f, 0.05f), new Vector3(0.32f, 0.05f, 0.9f), Quaternion.Euler(0f, 0f, -14f));
            b.AddBox(new Vector3(0f, -0.06f, 0.3f), new Vector3(0.8f, 0.08f, 0.06f), Quaternion.identity);
            b.AddBox(new Vector3(0f, -0.06f, -0.2f), new Vector3(0.8f, 0.08f, 0.06f), Quaternion.identity);
            b.AddBox(new Vector3(0f, -0.05f, -0.45f), new Vector3(0.22f, 0.16f, 0.14f), Quaternion.identity);
            return b.Build();
        }

        public static Mesh CreateEngineBlock()
        {
            var b = new FlatMeshBuilder("Debris_EngineBlock");
            b.AddPrism(new Vector3(0f, 0.25f, 0f), Vector3.up, 0.28f, 0.4f, 8); // combustion chamber
            b.AddFrustum(new Vector3(0f, -0.2f, 0f), Vector3.up, 0.45f, 0.2f, 0.5f, 10); // nozzle bell
            b.AddBox(new Vector3(0f, 0.5f, 0f), new Vector3(0.7f, 0.1f, 0.7f), Quaternion.identity); // mount plate
            b.AddPrism(new Vector3(0.28f, 0.3f, 0.1f), Vector3.up, 0.07f, 0.35f, 6); // pumps
            b.AddPrism(new Vector3(-0.26f, 0.3f, -0.12f), Vector3.up, 0.07f, 0.35f, 6);
            return b.Build();
        }

        // ---- wreck bodies (unit radius: attachment points are at distance 1 from the vertical axis)

        public static Mesh CreateSatelliteBody()
        {
            var b = new FlatMeshBuilder("Wreck_Satellite");
            b.AddBox(Vector3.zero, new Vector3(1.5f, 1.3f, 1.5f), Quaternion.identity); // bus: faces towards the four panels
            b.AddPrism(new Vector3(0f, 0.75f, 0f), Vector3.up, 0.12f, 0.3f, 6); // dish mast
            b.AddFrustum(new Vector3(0f, 1.0f, 0f), Vector3.up, 0.15f, 0.65f, 0.25f, 10); // dish
            b.AddFrustum(new Vector3(0f, -0.8f, 0f), Vector3.up, 0.3f, 0.15f, 0.3f, 8); // thruster
            b.AddPrism(new Vector3(0.6f, 0.2f, 0f), Vector3.up, 0.15f, 0.9f, 8); // propellant tank
            return b.Build();
        }

        public static Mesh CreateFuelTankBody()
        {
            var b = new FlatMeshBuilder("Wreck_FuelTank");
            b.AddPrism(Vector3.zero, Vector3.up, 0.9f, 2.4f, 12);
            b.AddFrustum(new Vector3(0f, 1.35f, 0f), Vector3.up, 0.9f, 0.45f, 0.3f, 12); // domes
            b.AddFrustum(new Vector3(0f, -1.35f, 0f), Vector3.up, 0.45f, 0.9f, 0.3f, 12);
            b.AddPrism(new Vector3(0f, 0.6f, 0f), Vector3.up, 0.93f, 0.1f, 12); // bands
            b.AddPrism(new Vector3(0f, -0.6f, 0f), Vector3.up, 0.93f, 0.1f, 12);
            b.AddPrism(new Vector3(0f, -1.6f, 0f), Vector3.up, 0.15f, 0.25f, 6); // outlet
            return b.Build();
        }

        public static Mesh CreateRocketStageBody()
        {
            var b = new FlatMeshBuilder("Wreck_RocketStage");
            b.AddPrism(new Vector3(0f, 0.3f, 0f), Vector3.up, 0.9f, 2.6f, 12); // stage tank
            b.AddFrustum(new Vector3(0f, 1.75f, 0f), Vector3.up, 0.9f, 0.75f, 0.3f, 12); // interstage
            b.AddPrism(new Vector3(0f, -1.1f, 0f), Vector3.up, 0.7f, 0.25f, 12); // thrust frame
            b.AddFrustum(new Vector3(0f, -1.55f, 0f), Vector3.up, 0.7f, 0.25f, 0.6f, 12); // engine bay (bell removed: it is the core)
            b.AddPrism(new Vector3(0f, 0.9f, 0f), Vector3.up, 0.93f, 0.12f, 12);
            return b.Build();
        }

        /// <summary>
        /// Low-poly planet (unit radius) with three sub-meshes: ocean, land and polar ice, chosen by
        /// a deterministic noise function so every build looks the same.
        /// </summary>
        public static Mesh CreateEarth(int subdivisions = 3)
        {
            var vertices = new List<Vector3>();
            var faces = new List<int>();
            BuildIcosphere(subdivisions, vertices, faces);

            var outVerts = new List<Vector3>();
            var submeshes = new[] { new List<int>(), new List<int>(), new List<int>() };
            for (int f = 0; f < faces.Count; f += 3)
            {
                Vector3 a = vertices[faces[f]];
                Vector3 b = vertices[faces[f + 1]];
                Vector3 c = vertices[faces[f + 2]];
                Vector3 centroid = ((a + b + c) / 3f).normalized;

                int sub;
                if (Mathf.Abs(centroid.y) > 0.86f)
                {
                    sub = EarthIceSubmesh;
                }
                else
                {
                    float n = FractalNoise(centroid * 2.2f);
                    sub = n > 0.56f ? EarthLandSubmesh : EarthOceanSubmesh;
                }

                // Land is raised slightly for a faceted relief.
                float lift = sub == EarthLandSubmesh ? 1.012f : 1f;
                int start = outVerts.Count;
                outVerts.Add(a * lift);
                outVerts.Add(b * lift);
                outVerts.Add(c * lift);
                submeshes[sub].Add(start);
                submeshes[sub].Add(start + 1);
                submeshes[sub].Add(start + 2);
            }

            var mesh = new Mesh { name = "Earth_LowPoly" };
            mesh.SetVertices(outVerts);
            mesh.subMeshCount = 3;
            for (int i = 0; i < 3; i++)
            {
                mesh.SetTriangles(submeshes[i], i);
            }

            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Tiny triangles scattered over a unit sphere, facing inward. Scale the object up.</summary>
        public static Mesh CreateStarField(int count = 1400, ulong seed = 7)
        {
            var rng = new Core.DeterministicRandom(seed);
            var verts = new List<Vector3>(count * 3);
            var colors = new List<Color>(count * 3);
            var tris = new List<int>(count * 3);
            for (int i = 0; i < count; i++)
            {
                var d = rng.OnUnitSphere();
                Vector3 dir = new Vector3(d.X, d.Y, d.Z);
                Vector3 tangent = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 bitangent = Vector3.Cross(dir, tangent);
                float size = rng.Range(0.0012f, 0.0035f);
                int s = verts.Count;
                verts.Add(dir + tangent * size);
                verts.Add(dir - tangent * size * 0.5f + bitangent * size * 0.87f);
                verts.Add(dir - tangent * size * 0.5f - bitangent * size * 0.87f);
                float warm = rng.Range(0.75f, 1f);
                var color = new Color(warm, warm, 1f);
                colors.Add(color);
                colors.Add(color);
                colors.Add(color);
                // Wind so the front face points to the centre (where the camera is).
                tris.Add(s);
                tris.Add(s + 2);
                tris.Add(s + 1);
            }

            var mesh = new Mesh { name = "StarField" };
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.2f);
            return mesh;
        }

        private static void BuildIcosphere(int subdivisions, List<Vector3> vertices, List<int> faces)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < v.Count; i++)
            {
                v[i] = v[i].normalized;
            }

            var f = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };

            for (int s = 0; s < subdivisions; s++)
            {
                var cache = new Dictionary<long, int>();
                var next = new List<int>(f.Count * 4);
                for (int i = 0; i < f.Count; i += 3)
                {
                    int a = f[i], b = f[i + 1], c = f[i + 2];
                    int ab = Midpoint(a, b, v, cache);
                    int bc = Midpoint(b, c, v, cache);
                    int ca = Midpoint(c, a, v, cache);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }

                f = next;
            }

            vertices.AddRange(v);
            faces.AddRange(f);
        }

        private static int Midpoint(int a, int b, List<Vector3> v, Dictionary<long, int> cache)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (cache.TryGetValue(key, out int index))
            {
                return index;
            }

            v.Add(((v[a] + v[b]) * 0.5f).normalized);
            index = v.Count - 1;
            cache[key] = index;
            return index;
        }

        private static float FractalNoise(Vector3 p)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < 4; o++)
            {
                sum += ValueNoise(p) * amp;
                norm += amp;
                p *= 2.03f;
                amp *= 0.5f;
            }

            return sum / norm;
        }

        private static float ValueNoise(Vector3 p)
        {
            int xi = Mathf.FloorToInt(p.x), yi = Mathf.FloorToInt(p.y), zi = Mathf.FloorToInt(p.z);
            float xf = p.x - xi, yf = p.y - yi, zf = p.z - zi;
            float u = xf * xf * (3 - 2 * xf), w = yf * yf * (3 - 2 * yf), s = zf * zf * (3 - 2 * zf);
            float Lerp(float a, float b, float k) => a + (b - a) * k;
            float x00 = Lerp(Hash(xi, yi, zi), Hash(xi + 1, yi, zi), u);
            float x10 = Lerp(Hash(xi, yi + 1, zi), Hash(xi + 1, yi + 1, zi), u);
            float x01 = Lerp(Hash(xi, yi, zi + 1), Hash(xi + 1, yi, zi + 1), u);
            float x11 = Lerp(Hash(xi, yi + 1, zi + 1), Hash(xi + 1, yi + 1, zi + 1), u);
            return Lerp(Lerp(x00, x10, w), Lerp(x01, x11, w), s);
        }

        private static float Hash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        /// <summary>Accumulates flat-shaded geometry.</summary>
        private sealed class FlatMeshBuilder
        {
            private readonly string _name;
            private readonly List<Vector3> _verts = new List<Vector3>();
            private readonly List<int> _tris = new List<int>();

            public FlatMeshBuilder(string name) => _name = name;

            public void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
            {
                int s = _verts.Count;
                _verts.Add(a);
                _verts.Add(b);
                _verts.Add(c);
                _tris.Add(s);
                _tris.Add(s + 1);
                _tris.Add(s + 2);
            }

            public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                AddTriangle(a, b, c);
                AddTriangle(a, c, d);
            }

            public void AddBox(Vector3 center, Vector3 size, Quaternion rotation)
            {
                Vector3 h = size * 0.5f;
                Vector3 P(float x, float y, float z) => center + rotation * new Vector3(x * h.x, y * h.y, z * h.z);
                Vector3 p000 = P(-1, -1, -1), p100 = P(1, -1, -1), p010 = P(-1, 1, -1), p110 = P(1, 1, -1);
                Vector3 p001 = P(-1, -1, 1), p101 = P(1, -1, 1), p011 = P(-1, 1, 1), p111 = P(1, 1, 1);
                AddQuad(p000, p010, p110, p100); // -Z
                AddQuad(p101, p111, p011, p001); // +Z
                AddQuad(p001, p011, p010, p000); // -X
                AddQuad(p100, p110, p111, p101); // +X
                AddQuad(p010, p011, p111, p110); // +Y
                AddQuad(p001, p000, p100, p101); // -Y
            }

            /// <summary>Closed n-sided prism centred on <paramref name="center"/> along <paramref name="axis"/>.</summary>
            public void AddPrism(Vector3 center, Vector3 axis, float radius, float length, int sides)
            {
                axis = axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector3.up;
                Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
                Vector3 side2 = Vector3.Cross(side, axis); // ring order gives outward-facing (clockwise) triangles
                Vector3 top = center + axis * (length * 0.5f);
                Vector3 bottom = center - axis * (length * 0.5f);
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float ang = i * Mathf.PI * 2f / sides;
                    ring[i] = (side * Mathf.Cos(ang) + side2 * Mathf.Sin(ang)) * radius;
                }

                for (int i = 0; i < sides; i++)
                {
                    Vector3 r0 = ring[i], r1 = ring[(i + 1) % sides];
                    AddQuad(bottom + r0, top + r0, top + r1, bottom + r1);
                    AddTriangle(top, top + r1, top + r0);
                    AddTriangle(bottom, bottom + r0, bottom + r1);
                }
            }

            /// <summary>Closed truncated cone: radius <paramref name="bottomRadius"/> at the start of the axis, <paramref name="topRadius"/> at its end.</summary>
            public void AddFrustum(Vector3 center, Vector3 axis, float bottomRadius, float topRadius, float length, int sides)
            {
                axis = axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector3.up;
                Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
                Vector3 side2 = Vector3.Cross(side, axis);
                Vector3 top = center + axis * (length * 0.5f);
                Vector3 bottom = center - axis * (length * 0.5f);
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                    Vector3 d0 = side * Mathf.Cos(a0) + side2 * Mathf.Sin(a0);
                    Vector3 d1 = side * Mathf.Cos(a1) + side2 * Mathf.Sin(a1);
                    AddQuad(bottom + d0 * bottomRadius, top + d0 * topRadius, top + d1 * topRadius, bottom + d1 * bottomRadius);
                    AddTriangle(top, top + d1 * topRadius, top + d0 * topRadius);
                    AddTriangle(bottom, bottom + d0 * bottomRadius, bottom + d1 * bottomRadius);
                }
            }

            public Mesh Build()
            {
                var mesh = new Mesh { name = _name };
                mesh.SetVertices(_verts);
                mesh.SetTriangles(_tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }

    /// <summary>Colours of the prototype and runtime creation of URP materials.</summary>
    public static class RuntimeMaterials
    {
        public const string LitShaderName = "Universal Render Pipeline/Lit";
        public const string UnlitShaderName = "Universal Render Pipeline/Unlit";

        public static readonly Color[] DebrisColors =
        {
            new Color(0.62f, 0.64f, 0.68f), // bolt: steel
            new Color(0.85f, 0.35f, 0.18f), // wire: copper / red insulation
            new Color(0.18f, 0.55f, 0.32f), // board: PCB green
            new Color(0.82f, 0.82f, 0.78f), // panel: white hull
            new Color(0.9f, 0.62f, 0.2f),   // tank: orange insulation foam
            new Color(0.16f, 0.24f, 0.55f), // solar panel: blue cells
            new Color(0.78f, 0.78f, 0.74f), // hull section: white hull
            new Color(0.32f, 0.3f, 0.3f),   // engine block: burnt steel
        };

        private static readonly Dictionary<int, Material> DebrisCache = new Dictionary<int, Material>();

        public static Material Debris(int typeIndex)
        {
            int key = ((typeIndex % DebrisColors.Length) + DebrisColors.Length) % DebrisColors.Length;
            if (!DebrisCache.TryGetValue(key, out var mat) || mat == null)
            {
                mat = CreateLit("Debris_" + key, DebrisColors[key], Color.black, 0.35f);
                DebrisCache[key] = mat;
            }

            return mat;
        }

        public static Material CreateLit(string name, Color baseColor, Color emission, float smoothness)
        {
            var shader = Shader.Find(LitShaderName);
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            var mat = new Material(shader) { name = name, enableInstancing = true };
            SetColor(mat, baseColor);
            if (mat.HasProperty("_Smoothness"))
            {
                mat.SetFloat("_Smoothness", smoothness);
            }

            if (emission.maxColorComponent > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }

            return mat;
        }

        public static Material CreateUnlit(string name, Color color)
        {
            var shader = Shader.Find(UnlitShaderName);
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Color");
            }

            var mat = new Material(shader) { name = name };
            SetColor(mat, color);
            return mat;
        }

        private static void SetColor(Material mat, Color color)
        {
            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", color);
            }

            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", color);
            }
        }
    }
}
