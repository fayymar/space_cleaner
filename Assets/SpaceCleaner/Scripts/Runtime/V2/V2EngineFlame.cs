using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Flames at the two side nozzles of the approved V2.3 hull, for the opening cutscene only: soft additive ribbons that face
    /// the camera, in one small mesh under the ship. Nothing is drawn at zero power or when the art library is missing.
    /// </summary>
    public sealed class V2EngineFlame : MonoBehaviour
    {
        /// <summary>Centre of the left nozzle's opening, ship-local (measured on pictures of the build; the right one mirrors it).</summary>
        private static readonly Vector3 Nozzle = new Vector3(-7.1f, 1.25f, 0f);

        private static readonly Color Core = new Color(0.8f, 0.95f, 1f);
        private static readonly Color Outer = new Color(0.25f, 0.6f, 1f);

        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<Color> _colors = new List<Color>();
        private readonly List<int> _indices = new List<int>();
        private Mesh _mesh;
        private MeshRenderer _renderer;

        public bool Burning => _renderer != null && _renderer.enabled;

        public static V2EngineFlame Create(Transform ship)
        {
            var art = ArtLibrary.Active;
            if (ship == null || art == null || art.FxGlow == null)
            {
                return null;
            }

            var go = new GameObject("V2EngineFlame");
            go.transform.SetParent(ship, false);
            var f = go.AddComponent<V2EngineFlame>();
            f._mesh = new Mesh { name = "V2EngineFlame" };
            f._mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = f._mesh;
            f._renderer = go.AddComponent<MeshRenderer>();
            f._renderer.sharedMaterial = art.FxGlow;
            f._renderer.shadowCastingMode = ShadowCastingMode.Off;
            f._renderer.receiveShadows = false;
            f._renderer.lightProbeUsage = LightProbeUsage.Off;
            f._renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            f._renderer.enabled = false;
            return f;
        }

        private void OnDestroy()
        {
            if (_mesh != null)
            {
                Destroy(_mesh);
            }
        }

        public void Draw(float power, Vector3 eyeWorld, float time)
        {
            _renderer.enabled = power > 0.01f;
            if (!_renderer.enabled)
            {
                return;
            }

            _vertices.Clear();
            _uvs.Clear();
            _colors.Clear();
            _indices.Clear();
            var eye = transform.InverseTransformPoint(eyeWorld);
            float waver = 1f + 0.05f * Mathf.Sin(time * 31f) + 0.03f * Mathf.Sin(time * 53f);
            for (int side = 0; side < 2; side++)
            {
                var n = side == 0 ? Nozzle : new Vector3(-Nozzle.x, Nozzle.y, Nozzle.z);
                Ribbon(n, Mathf.Lerp(3f, 11f, power) * waver, 1.5f, 0.5f, Outer, 0.7f * power, eye);
                Ribbon(n, Mathf.Lerp(1.5f, 6f, power) * waver, 0.8f, 0.12f, Core, power, eye);
                Glow(n + new Vector3(0f, 0f, -0.2f), 1.9f, Outer, 0.8f * power, eye);
            }

            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_indices, 0);
        }

        /// <summary>From inside the nozzle straight back (-Z), fading out at its end.</summary>
        private void Ribbon(Vector3 nozzle, float length, float width, float endWidth, Color color, float alpha, Vector3 eye)
        {
            var a = nozzle + new Vector3(0f, 0f, 0.5f);
            var b = nozzle + new Vector3(0f, 0f, -length);
            var side = Vector3.Cross(b - a, eye - (a + b) * 0.5f).normalized;
            int first = _vertices.Count;
            Add(a - side * width, new Vector2(0f, 0.5f), color, alpha);
            Add(a + side * width, new Vector2(1f, 0.5f), color, alpha);
            Add(b + side * endWidth, new Vector2(1f, 0.5f), color, 0f);
            Add(b - side * endWidth, new Vector2(0f, 0.5f), color, 0f);
            Quad(first);
        }

        private void Glow(Vector3 centre, float radius, Color color, float alpha, Vector3 eye)
        {
            var to = (eye - centre).normalized;
            var x = Vector3.Cross(Vector3.up, to).normalized * radius;
            var y = Vector3.Cross(to, x);
            int first = _vertices.Count;
            Add(centre - x - y, new Vector2(0f, 0f), color, alpha);
            Add(centre + x - y, new Vector2(1f, 0f), color, alpha);
            Add(centre + x + y, new Vector2(1f, 1f), color, alpha);
            Add(centre - x + y, new Vector2(0f, 1f), color, alpha);
            Quad(first);
        }

        private void Add(Vector3 p, Vector2 uv, Color c, float alpha)
        {
            _vertices.Add(p);
            _uvs.Add(uv);
            _colors.Add(new Color(c.r, c.g, c.b, Mathf.Clamp01(alpha)));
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
