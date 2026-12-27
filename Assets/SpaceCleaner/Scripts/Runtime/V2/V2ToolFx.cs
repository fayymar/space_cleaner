using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// One effect per tool, different in shape and not only in colour: threads (gravity collector), an opening and closing mesh
    /// (impulse net), a funnel (Graviton), a see-through dome (phase net), a beam with outlines and an answer at the recycler
    /// (quantum relay). Everything is thin additive lines in ONE mesh and one draw call, rebuilt only while something shows; the
    /// cost depends on the tool, not on the size of the catch. Straight lines, no smoke: there is no air outside. Visual only.
    /// </summary>
    public sealed class V2ToolFx : MonoBehaviour
    {
        /// <summary>Quads at most in one frame (the largest relay group with everything else running fits).</summary>
        public const int MaxQuads = 1200;

        private static readonly Color Thread = new Color(0.35f, 0.85f, 1f);
        private static readonly Color Web = new Color(0.75f, 0.95f, 1f);
        private static readonly Color Funnel = new Color(0.25f, 0.55f, 1f);
        private static readonly Color Dome = new Color(0.3f, 0.9f, 1f);
        private static readonly Color Beam = new Color(0.8f, 0.97f, 1f);

        private const float NetSeconds = 0.75f, RelaySeconds = 1.15f;
        /// <summary>The recycler answers this long after the relay's shot.</summary>
        private const float AnswerDelay = 0.3f;

        private V2Root _root;
        private ToolViewModel _hands;
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<Color> _colors = new List<Color>();
        private readonly List<int> _indices = new List<int>();
        private Vector3 _eye;

        private int _netShots, _relayShots;
        private float _netAge = 99f, _relayAge = 99f, _funnel, _netLife;
        private Vector3 _netCentre, _netFrom;

        /// <summary>Quads drawn in the last frame (tests and QA).</summary>
        public int Quads => _vertices.Count / 4;

        /// <summary>QA: draws or hides the effects (their cost is measured with both).</summary>
        public void Show(bool on)
        {
            enabled = on;
            _renderer.enabled = on && _renderer.enabled;
        }

        public static V2ToolFx Create(Transform parent, V2Root root, ToolViewModel hands)
        {
            var art = ArtLibrary.Active;
            if (art == null || art.FxGlow == null)
            {
                return null;
            }

            var go = new GameObject("V2ToolFx");
            go.transform.SetParent(parent, false);
            var fx = go.AddComponent<V2ToolFx>();
            fx._root = root;
            fx._hands = hands;
            fx._mesh = new Mesh { name = "V2ToolFx" };
            fx._mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = fx._mesh;
            fx._renderer = go.AddComponent<MeshRenderer>();
            fx._renderer.sharedMaterial = art.FxGlow;
            fx._renderer.shadowCastingMode = ShadowCastingMode.Off;
            fx._renderer.receiveShadows = false;
            fx._renderer.lightProbeUsage = LightProbeUsage.Off;
            fx._renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            fx._renderer.enabled = false;
            root.Emitter = fx.EmitterPoint;
            return fx;
        }

        private void OnDestroy()
        {
            if (_mesh != null)
            {
                Destroy(_mesh);
            }
        }

        /// <summary>The emitter of the tool in hand where the player sees it, or a point in front of the right shoulder.</summary>
        public Vector3 EmitterPoint()
        {
            var muzzle = _hands != null ? _hands.Muzzle : null;
            if (muzzle != null)
            {
                return _hands.ToMain(muzzle.position);
            }

            var head = _root.Player.Head;
            return head.position + head.right * 0.25f - head.up * 0.25f + head.forward * 0.4f;
        }

        private void LateUpdate()
        {
            if (_root == null || _root.Game == null || _root.Player == null || _root.ViewCamera == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            _netAge += dt;
            _relayAge += dt;
            if (_root.NetShots != _netShots)
            {
                _netShots = _root.NetShots;
                _netAge = 0f;
                _netCentre = _root.LastNetPoint;
                _netFrom = EmitterPoint();
                _netLife = NetSeconds;
            }

            if (_root.RelayShots != _relayShots)
            {
                _relayShots = _root.RelayShots;
                _relayAge = 0f;
            }

            _funnel = Mathf.MoveTowards(_funnel, _root.GravitonRunning ? 1f : 0f, dt * 3f);
            _vertices.Clear();
            _uvs.Clear();
            _colors.Clear();
            _indices.Clear();
            _eye = _root.ViewCamera.transform.position;

            DrawThreads();
            if (_funnel > 0f)
            {
                DrawFunnel();
            }

            if (_netAge < _netLife)
            {
                if (_root.LastNetTool == V2Tool.Phase)
                {
                    DrawDome();
                }
                else
                {
                    DrawNet();
                }
            }

            if (_relayAge < RelaySeconds)
            {
                DrawRelay();
            }

            bool any = _vertices.Count > 0;
            if (any)
            {
                _mesh.Clear();
                _mesh.SetVertices(_vertices);
                _mesh.SetUVs(0, _uvs);
                _mesh.SetColors(_colors);
                _mesh.SetTriangles(_indices, 0, false);
                _mesh.bounds = new Bounds(transform.InverseTransformPoint(_eye), Vector3.one * 400f);
            }

            _renderer.enabled = any;
        }

        // ------------------------------------------------------------------ the five shapes

        /// <summary>Gravity collector: a thin thread from the emitter to every object on its way.</summary>
        private void DrawThreads()
        {
            int n = _root.PullCount;
            Vector3 from = default;
            bool ready = false;
            for (int i = 0; i < n; i++)
            {
                _root.PullAt(i, out var tool, out var at, out float k);
                if (tool != V2Tool.Gravity)
                {
                    continue;
                }

                if (!ready)
                {
                    from = EmitterPoint();
                    ready = true;
                }

                float a = 0.5f * Mathf.Clamp01(k * 8f);
                Line(from, at, 0.008f, 0.022f, Fade(Thread, a * 0.6f), Fade(Thread, a));
            }
        }

        /// <summary>Impulse net: a web that flies out, opens to the capture zone and closes around the group; a miss only opens and fades.</summary>
        private void DrawNet()
        {
            const int spokes = 10, rings = 4;
            const float fly = 0.12f, open = 0.26f;
            float t = _netAge, zone = _root.LastNetSpread;
            bool caught = _root.LastNetHits > 0;
            if (caught && t > open)
            {
                Follow();
            }

            float close = Mathf.SmoothStep(0f, 1f, (t - open) / (NetSeconds - open));
            float radius = zone * Mathf.SmoothStep(0.05f, 1f, t / open) * (caught ? 1f - 0.8f * close : 1f);
            float alpha = caught ? 0.8f * (1f - close * close) : 0.45f * (1f - close);
            var centre = Vector3.Lerp(_netFrom, _netCentre, t / fly);
            var forward = (_root.LastNetPoint - _netFrom).normalized;
            Basis(forward, out var x, out var y);
            var color = Fade(Web, alpha);
            for (int r = 1; r <= rings; r++)
            {
                for (int s = 0; s < spokes; s++)
                {
                    // the middle runs ahead, the rim lags behind and folds over the group while the web closes
                    var a = WebPoint(centre, x, y, forward, radius, zone, close, s, r, spokes, rings, caught);
                    var b = WebPoint(centre, x, y, forward, radius, zone, close, s + 1, r, spokes, rings, caught);
                    var inner = r == 1 ? centre + forward * (0.18f * radius) : WebPoint(centre, x, y, forward, radius, zone, close, s, r - 1, spokes, rings, caught);
                    Line(a, b, 0.03f, 0.03f, color, color);
                    Line(inner, a, 0.03f, 0.03f, color, color);
                }
            }
        }

        private static Vector3 WebPoint(Vector3 centre, Vector3 x, Vector3 y, Vector3 forward, float radius, float zone, float close, int s, int r, int spokes, int rings, bool caught)
        {
            float share = (float)r / rings, angle = s * Mathf.PI * 2f / spokes;
            float depth = 0.18f * radius * (1f - share * share) + (caught ? zone * 0.7f * close * share * share : 0f);
            return centre + (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)) * (radius * share) + forward * depth;
        }

        /// <summary>The closing web travels with the group it caught.</summary>
        private void Follow()
        {
            var sum = Vector3.zero;
            int n = 0;
            for (int i = 0; i < _root.PullCount; i++)
            {
                _root.PullAt(i, out var tool, out var at, out _);
                if (tool == V2Tool.Net)
                {
                    sum += at;
                    n++;
                }
            }

            if (n > 0)
            {
                _netCentre = sum / n;
            }
        }

        /// <summary>Graviton: turning spirals that narrow into the bell; faint far away so that the crosshair and finds stay clear.</summary>
        private void DrawFunnel()
        {
            const int arms = 5, steps = 14;
            const float length = 4.5f, mouth = 1.5f;
            var tip = EmitterPoint();
            var head = _root.Player.Head;
            var forward = (head.position + head.forward * 14f - tip).normalized;
            Basis(forward, out var x, out var y);
            for (int a = 0; a < arms; a++)
            {
                var before = Vector3.zero;
                for (int i = 0; i <= steps; i++)
                {
                    float s = (float)i / steps;
                    float angle = a * Mathf.PI * 2f / arms + s * 4.2f + Time.time * 5f;
                    float radius = Mathf.Lerp(0.035f, mouth, s * s);
                    var p = tip + forward * (length * s) + (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)) * radius;
                    if (i > 0)
                    {
                        float near = _funnel * 0.55f * (1f - s), far = _funnel * 0.55f * (1f - (s - 1f / steps));
                        Line(before, p, 0.006f + 0.02f * s, 0.006f + 0.022f * s, Fade(Funnel, far), Fade(Funnel, near));
                    }

                    before = p;
                }
            }
        }

        /// <summary>Phase net: a dome over the zone, clear in the middle and bright at the rim.</summary>
        private void DrawDome()
        {
            const int around = 36, up = 18; // fewer, and its edge shows corners
            float zone = _root.LastNetSpread;
            float t = _netAge - V2Root.PhaseChargeSeconds;
            if (t < 0f)
            {
                return;
            }

            float grow = Mathf.SmoothStep(0.15f, 1f, t / 0.16f), radius = zone * grow;
            float alpha = Mathf.Clamp01((_netLife - _netAge) / 0.35f) * (_root.LastNetHits > 0 ? 1f : 0.5f);
            var centre = _root.LastNetPoint;
            for (int j = 0; j < up; j++)
            {
                for (int i = 0; i < around; i++)
                {
                    int first = _vertices.Count;
                    if (first / 4 >= MaxQuads)
                    {
                        return;
                    }

                    DomeVertex(centre, radius, alpha, i, j, around, up);
                    DomeVertex(centre, radius, alpha, i + 1, j, around, up);
                    DomeVertex(centre, radius, alpha, i + 1, j + 1, around, up);
                    DomeVertex(centre, radius, alpha, i, j + 1, around, up);
                    Quad(first);
                }
            }
        }

        private void DomeVertex(Vector3 centre, float radius, float alpha, int i, int j, int around, int up)
        {
            float a = i * Mathf.PI * 2f / around, b = j * Mathf.PI / up;
            var n = new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a));
            var p = centre + n * radius;
            float rim = 1f - Mathf.Abs(Vector3.Dot(n, (_eye - p).normalized));
            Add(p, new Vector2(0.5f, 0.5f), Fade(Dome, alpha * (0.012f + 0.16f * rim * rim * rim)));
        }

        /// <summary>Relay: outlines gather on every object, one beam, then the recycler answers.</summary>
        private void DrawRelay()
        {
            float shot = _relayAge - V2Root.RelayChargeSeconds;
            float calm = GameSettings.ReducedFlashes ? 0.5f : 1f;
            float outline = shot < 0f ? 0.5f * Mathf.Clamp01(_relayAge / V2Root.RelayChargeSeconds) : Mathf.Clamp01(1f - shot / 0.3f);
            if (outline > 0f)
            {
                foreach (var m in _root.RelayMarks)
                {
                    Hexagon(new Vector3(m.x, m.y, m.z), Mathf.Max(0.18f, m.w * 1.25f), 0.03f, Fade(Beam, outline * calm));
                }
            }

            if (shot >= 0f && shot < 0.22f)
            {
                var from = EmitterPoint();
                float a = (1f - shot / 0.22f) * calm;
                Line(from, _root.LastRelayPoint, 0.03f, 0.10f, Fade(Beam, a), Fade(Beam, a));
                Line(from, _root.LastRelayPoint, 0.10f, 0.45f, Fade(Dome, a * 0.25f), Fade(Dome, a * 0.25f));
            }

            float answer = (shot - AnswerDelay) / (RelaySeconds - V2Root.RelayChargeSeconds - AnswerDelay);
            if (answer > 0f && answer < 1f && _root.Furnace != null)
            {
                float size = 0.6f + Mathf.Log(1f + _root.LastRelayCount, 2f) * 0.3f; // 65 objects are still one flash
                Hexagon(_root.Furnace.IntakePoint, size * (0.5f + answer), 0.07f, Fade(Dome, (1f - answer) * calm));
            }
        }

        // ------------------------------------------------------------------ geometry

        private static Color Fade(Color c, float a) => new Color(c.r, c.g, c.b, Mathf.Clamp01(a));

        private static void Basis(Vector3 forward, out Vector3 x, out Vector3 y)
        {
            x = Vector3.Cross(Mathf.Abs(forward.y) < 0.95f ? Vector3.up : Vector3.right, forward).normalized;
            y = Vector3.Cross(forward, x);
        }

        private void Hexagon(Vector3 centre, float radius, float width, Color color)
        {
            Basis((centre - _eye).normalized, out var x, out var y);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f, b = a + Mathf.PI / 3f;
                Line(centre + (x * Mathf.Cos(a) + y * Mathf.Sin(a)) * radius, centre + (x * Mathf.Cos(b) + y * Mathf.Sin(b)) * radius, width, width, color, color);
            }
        }

        /// <summary>A soft line that always faces the eye (the profile comes from the glow texture's middle row).</summary>
        private void Line(Vector3 a, Vector3 b, float widthA, float widthB, Color colorA, Color colorB)
        {
            int first = _vertices.Count;
            if (first / 4 >= MaxQuads)
            {
                return;
            }

            var side = Vector3.Cross(b - a, _eye - (a + b) * 0.5f).normalized;
            Add(a - side * widthA, new Vector2(0f, 0.5f), colorA);
            Add(a + side * widthA, new Vector2(1f, 0.5f), colorA);
            Add(b + side * widthB, new Vector2(1f, 0.5f), colorB);
            Add(b - side * widthB, new Vector2(0f, 0.5f), colorB);
            Quad(first);
        }

        private void Add(Vector3 world, Vector2 uv, Color color)
        {
            _vertices.Add(transform.InverseTransformPoint(world));
            _uvs.Add(uv);
            _colors.Add(color);
        }

        private void Quad(int first)
        {
            _indices.Add(first);
            _indices.Add(first + 1);
            _indices.Add(first + 2);
            _indices.Add(first);
            _indices.Add(first + 2);
            _indices.Add(first + 3);
        }
    }
}
