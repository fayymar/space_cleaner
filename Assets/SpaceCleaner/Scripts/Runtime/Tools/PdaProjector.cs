using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// The PDA on the left forearm (owner, 02.01.2027: "hologram over the arm"): a flat projector strapped to the back of the
    /// sleeve. Own geometry, made from a few numbers and painted with the shared atlas. It hangs on the forearm bone, so it
    /// follows every motion of the arm. For the PDA the arm lies across the view and the glove model is too short for that:
    /// a plain continuation of the sleeve, in the glove's own cloth, covers the end.
    /// Units: glove model space (the hand root: fingers +Z, thumb +Y, back of the hand −X), metres.
    /// </summary>
    public sealed class PdaProjector
    {
        /// <summary>Distance of the projector behind the wrist.</summary>
        public const float BehindWrist = 0.19f;

        /// <summary>Height of the light line above the axis of the arm.</summary>
        public const float LineHeight = 0.0785f;

        // swatches of the atlas (column, row from the top; Tools/AssetFactory/materials/library.py)
        private static readonly Vector2Int White = new Vector2Int(0, 0), Orange = new Vector2Int(2, 0), Dark = new Vector2Int(3, 1);
        private static readonly Vector2Int CyanLight = new Vector2Int(0, 5), OrangeLight = new Vector2Int(4, 5);

        private const float SleeveTo = 0.95f;

        // the Robo Hand's forearm is thicker and ends at the elbow: the unit sits higher, a cuff and a suit sleeve close the end
        private const float RoboLift = 0.021f, RoboCuffRadius = 0.079f, RoboCuffBehindWrist = 0.271f, RoboCuffWidth = 0.042f;
        private const int SleeveSides = 40, SleeveRings = 14;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private readonly Transform _unit;
        private readonly MeshRenderer _cyan, _orange, _sleeve;
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly bool _robo;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();

        /// <summary>Middle of the light line, where the hologram comes from (world space of the view model).</summary>
        public Vector3 LightCentre => _unit.TransformPoint(new Vector3(-LineHeight - (_robo ? RoboLift : 0f), 0f, -BehindWrist));

        /// <summary>Half of the light line, along the arm towards the fingers (world space).</summary>
        public Vector3 LightHalf => _unit.TransformVector(new Vector3(0f, 0f, 0.046f));

        /// <summary>Out of the back of the arm (world space, unit length).</summary>
        public Vector3 Normal => _unit.TransformDirection(Vector3.left);

        public bool SleeveShown => _sleeve != null && _sleeve.enabled;

        public static PdaProjector Create(EvaHandRig rig, Material atlas, Material cloth)
            => rig == null || rig.Root == null || rig.Forearm == null || atlas == null ? null : new PdaProjector(rig, atlas, cloth);

        private PdaProjector(EvaHandRig rig, Material atlas, Material cloth)
        {
            _robo = rig.IsRobo;
            float lift = _robo ? RoboLift : 0f;
            var go = new GameObject("PdaProjector") { layer = rig.Root.gameObject.layer };
            _unit = go.transform;
            _unit.SetParent(rig.Root, false);

            var body = new Builder();
            if (_robo)
            {
                float x = BehindWrist - RoboCuffBehindWrist;
                body.Band(x, RoboCuffRadius, RoboCuffWidth, Dark);
                body.Band(x, RoboCuffRadius + 0.0012f, 0.005f, Orange);
            }
            else
            {
                foreach (float x in new[] { -0.055f, 0.055f })
                {
                    body.Band(x, 0.0565f, 0.020f, Dark);
                    body.Band(x, 0.0577f, 0.005f, Orange);
                }
            }

            body.Lift = lift;

            body.Plate(0.150f, 0.074f, 0.014f, 0.046f, 0.066f, 0.003f, 0f, Dark);
            body.Plate(0.144f, 0.068f, 0.014f, 0.058f, 0.074f, 0.0035f, 0f, White);
            body.Plate(0.110f, 0.036f, 0.008f, 0.0685f, 0.0765f, 0.002f, 0.004f, Dark);
            body.Plate(0.050f, 0.005f, 0.001f, 0.0735f, 0.0775f, 0.001f, -0.024f, Orange);
            Part("Body", body, rig, atlas);

            var cyan = new Builder { Lift = lift };
            cyan.Plate(0.094f, 0.006f, 0.001f, 0.0758f, 0.0778f, 0.0005f, 0.006f, CyanLight);
            for (int i = -1; i <= 1; i++)
            {
                cyan.Plate(0.010f, 0.010f, 0.003f, 0.0760f, LineHeight, 0.0005f, 0.006f, CyanLight, i * 0.034f);
            }

            _cyan = Part("Line", cyan, rig, atlas);

            var orange = new Builder { Lift = lift };
            orange.Plate(0.005f, 0.046f, 0.001f, 0.0715f, 0.0775f, 0.001f, 0f, OrangeLight, -0.064f);
            orange.Plate(0.005f, 0.046f, 0.001f, 0.0715f, 0.0775f, 0.001f, 0f, OrangeLight, 0.064f);
            _orange = Part("Lamps", orange, rig, atlas);

            if (cloth != null)
            {
                _sleeve = Part("Sleeve", _robo ? SleeveMesh(0.262f, 0.066f, 0.085f) : SleeveMesh(0.383f, 0.0604f, 0.078f), rig, cloth);
                _sleeve.enabled = _robo;
            }

            if (_robo)
            {
                WristCase(rig, atlas);
            }

            _unit.SetParent(rig.Forearm, true); // built in the rest pose, follows the sleeve from now on
        }

        /// <summary>The Robo Hand has no wrist computer of its own: a small case under the live display (34 × 22 mm).</summary>
        private void WristCase(EvaHandRig rig, Material atlas)
        {
            var screen = rig.Find("wrist_screen_L");
            if (screen == null)
            {
                return;
            }

            var b = new Builder();
            b.Plate(0.032f, 0.044f, 0.003f, -0.014f, -0.0008f, 0.001f, 0f, White);
            b.Plate(0.027f, 0.039f, 0.002f, -0.010f, -0.0002f, 0.0005f, 0f, Dark);
            var part = Part("WristCase", b, rig, atlas).transform;
            var turn = Quaternion.FromToRotation(Vector3.left, ToolViewModel.WristScreenNormal);
            part.localRotation = turn;
            part.localPosition = _unit.parent.InverseTransformPoint(screen.position) + turn * new Vector3(0f, 0f, BehindWrist); // Builder's origin is the projector
        }

        private MeshRenderer Part(string name, Builder mesh, EvaHandRig rig, Material material) => Part(name, mesh.Make("Pda" + name), rig, material);

        private MeshRenderer Part(string name, Mesh mesh, EvaHandRig rig, Material material)
        {
            _meshes.Add(mesh);
            var go = new GameObject(name) { layer = _unit.gameObject.layer };
            go.transform.SetParent(_unit, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            if (rig.Renderer != null)
            {
                r.reflectionProbeUsage = rig.Renderer.reflectionProbeUsage;
                r.renderingLayerMask = rig.Renderer.renderingLayerMask;
            }

            return r;
        }

        /// <summary>Brightness of the cyan line and of the two orange lamps.</summary>
        public void Animate(float line, float lamps, bool longSleeve)
        {
            Glow(_cyan, line);
            Glow(_orange, lamps);
            longSleeve |= _robo; // always: without it the forearm would end in the air
            if (_sleeve != null && _sleeve.enabled != longSleeve)
            {
                _sleeve.enabled = longSleeve;
            }
        }

        private void Glow(Renderer r, float glow)
        {
            _block.SetColor(EmissionColorId, new Color(glow, glow, glow, 1f));
            r.SetPropertyBlock(_block);
        }

        /// <summary>Generated meshes are not assets: free them with the view model.</summary>
        public void Dispose()
        {
            foreach (var m in _meshes)
            {
                if (m != null)
                {
                    Object.Destroy(m);
                }
            }

            _meshes.Clear();
        }

        /// <summary>A widening tube behind the glove's own sleeve. The glove's cloth runs on: its UVs are linear along and around the sleeve.</summary>
        private static Mesh SleeveMesh(float from, float radius, float endRadius)
        {
            int row = SleeveSides + 1;
            var v = new Vector3[row * (SleeveRings + 1)];
            var n = new Vector3[v.Length];
            var uv = new Vector2[v.Length];
            var t = new int[SleeveSides * SleeveRings * 6];
            for (int i = 0; i <= SleeveRings; i++)
            {
                float k = i / (float)SleeveRings, along = (SleeveTo - from) * k;
                float r = Mathf.Lerp(radius, endRadius, k);
                for (int j = 0; j < row; j++)
                {
                    float a = j / (float)SleeveSides, rad = (a * 360f - 70f) * Mathf.Deg2Rad;
                    var d = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f);
                    v[i * row + j] = d * r + Vector3.back * (from + along);
                    n[i * row + j] = d;
                    uv[i * row + j] = new Vector2(0.686f + Mathf.PingPong(along * 0.829f, 0.066f), 0.003f + a * 0.284f);
                }
            }

            int q = 0;
            for (int i = 0; i < SleeveRings; i++)
            {
                for (int j = 0; j < SleeveSides; j++)
                {
                    int a = i * row + j, b = a + row;
                    t[q++] = a; t[q++] = b; t[q++] = a + 1;
                    t[q++] = a + 1; t[q++] = b; t[q++] = b + 1;
                }
            }

            // clockwise seen from outside, whatever the order above gives
            if (Vector3.Dot(Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]), n[0]) < 0f)
            {
                System.Array.Reverse(t);
            }

            var mesh = new Mesh { name = "PdaSleeve", hideFlags = HideFlags.DontSave, vertices = v, normals = n, uv = uv, triangles = t };
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Convex parts with flat faces. Coordinates here: x along the arm towards the fingers, y across it (away from the thumb),
        /// z out of the back of the arm, 0 = the axis of the arm at the projector.
        /// </summary>
        private sealed class Builder
        {
            private readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
            private readonly List<Vector2> _uv = new List<Vector2>();
            private readonly List<int> _t = new List<int>();

            /// <summary>Moves the plates that follow away from the arm.</summary>
            public float Lift;

            private static Vector3 ToGlove(Vector3 p) => new Vector3(-p.z, -p.y, p.x - BehindWrist);

            private static Vector2 Uv(Vector3 p, Vector2Int tile)
                => new Vector2((tile.x + 0.5f) / 8f + p.x * 0.18f, 1f - (tile.y + 0.5f) / 8f + p.y * 0.18f);

            /// <summary>An eight-cornered plate from z0 to z1 with a bevelled upper edge.</summary>
            public void Plate(float w, float h, float chamfer, float z0, float z1, float bevel, float y, Vector2Int tile, float x = 0f)
            {
                z0 += Lift;
                z1 += Lift;
                var low = Ring(w, h, chamfer, x, y, z0);
                var mid = Ring(w, h, chamfer, x, y, z1 - bevel);
                var top = Ring(w - 2f * bevel, h - 2f * bevel, chamfer, x, y, z1);
                var centre = new Vector3(x, y, (z0 + z1) * 0.5f);
                for (int i = 0; i < 8; i++)
                {
                    int j = (i + 1) % 8;
                    Face(centre, tile, low[i], low[j], mid[j], mid[i]);
                    Face(centre, tile, mid[i], mid[j], top[j], top[i]);
                }

                Face(centre, tile, top);
            }

            private static Vector3[] Ring(float w, float h, float c, float x, float y, float z)
            {
                float a = w * 0.5f, b = h * 0.5f;
                return new[]
                {
                    new Vector3(x - a + c, y - b, z), new Vector3(x + a - c, y - b, z), new Vector3(x + a, y - b + c, z), new Vector3(x + a, y + b - c, z),
                    new Vector3(x + a - c, y + b, z), new Vector3(x - a + c, y + b, z), new Vector3(x - a, y + b - c, z), new Vector3(x - a, y - b + c, z),
                };
            }

            /// <summary>A strap around the sleeve.</summary>
            public void Band(float x, float radius, float width, Vector2Int tile)
            {
                const int sides = 40;
                for (int i = 0; i < sides; i++)
                {
                    Vector3 P(int k, float side)
                    {
                        float a = k * Mathf.PI * 2f / sides;
                        return new Vector3(x + side * width * 0.5f, Mathf.Cos(a) * radius, Mathf.Sin(a) * radius);
                    }

                    var centre = new Vector3(x, 0f, 0f);
                    Face(centre, tile, P(i, -1f), P(i + 1, -1f), P(i + 1, 1f), P(i, 1f));
                    Face(centre, tile, new Vector3(x - width * 0.5f, 0f, 0f), P(i, -1f), P(i + 1, -1f));
                    Face(centre, tile, new Vector3(x + width * 0.5f, 0f, 0f), P(i, 1f), P(i + 1, 1f));
                }
            }

            private void Face(Vector3 centre, Vector2Int tile, params Vector3[] p)
            {
                int first = _v.Count;
                var c = ToGlove(centre);
                var n = Vector3.Cross(ToGlove(p[1]) - ToGlove(p[0]), ToGlove(p[2]) - ToGlove(p[0])).normalized;
                bool flip = Vector3.Dot(n, ToGlove(p[0]) - c) < 0f;
                foreach (var q in p)
                {
                    _v.Add(ToGlove(q));
                    _n.Add(flip ? -n : n);
                    _uv.Add(Uv(q, tile));
                }

                for (int i = 1; i + 1 < p.Length; i++)
                {
                    _t.Add(first);
                    _t.Add(first + (flip ? i + 1 : i));
                    _t.Add(first + (flip ? i : i + 1));
                }
            }

            public Mesh Make(string name)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(_v);
                mesh.SetNormals(_n);
                mesh.SetUVs(0, _uv);
                mesh.SetTriangles(_t, 0);
                mesh.RecalculateTangents(); // the atlas has a normal map
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
