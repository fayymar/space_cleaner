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

        /// <summary>Names of the debris meshes, in the order of the prototype debris types.</summary>
        public static readonly string[] DebrisMeshNames = { "Debris_Bolt", "Debris_Wire", "Debris_Board", "Debris_Panel", "Debris_Tank" };

        public static Mesh CreateDebris(int typeIndex)
        {
            switch (((typeIndex % 5) + 5) % 5)
            {
                case 0: return CreateBolt();
                case 1: return CreateWire();
                case 2: return CreateBoard();
                case 3: return CreatePanel();
                default: return CreateTankFragment();
            }
        }

        /// <summary>Cached runtime mesh for a debris type, used when no asset was assigned.</summary>
        public static Mesh Fallback(int typeIndex)
        {
            int key = ((typeIndex % 5) + 5) % 5;
            if (!FallbackCache.TryGetValue(key, out var mesh) || mesh == null)
            {
                mesh = CreateDebris(key);
                FallbackCache[key] = mesh;
            }

            return mesh;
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
