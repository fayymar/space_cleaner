using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art pass A11: fine dust haze around the camera that gives parallax and the feeling of a polluted orbit.
    /// It is a visual aggregate of the logical debris still in the current sector: its density is proportional
    /// to the sector's share of units still in the world, so it thins out while the player cleans and is gone
    /// when the sector is clean. No colliders, nothing saved, hidden inside the vessels.
    ///
    /// A12: the specks used to be scaled-down DEBRIS MODELS (bolts, wires, panels) — they looked exactly like
    /// collectable debris but could not be picked up. They are now soft, dim, camera-facing dust glints (the FX
    /// glow sprite), a few millimetres to 2 cm, fading with distance, so they never read as objects.
    /// One instanced draw.
    /// </summary>
    public sealed class OrbitalDust : MonoBehaviour
    {
        public const int MaxSpecks = 420;
        private const float Cell = 30f;          // wrapped cube around the camera
        private const float FadeStart = 6f;      // fully visible closer than this
        private const float FadeEnd = 14f;       // invisible beyond this

        private GameRoot _root;
        private Camera _camera;
        private ArtLighting _lighting;
        private Mesh _quad;
        private Material _material;
        private Vector3[] _seed;
        private float[] _size;
        private Matrix4x4[] _matrices;
        private float _density;

        public int VisibleSpecks { get; private set; }

        /// <summary>A12: true — the haze never uses debris models (tests check this).</summary>
        public bool UsesDebrisMeshes => false;

        public void Setup(GameRoot root, Camera camera, ArtLighting lighting, DebrisField field)
        {
            _root = root;
            _camera = camera;
            _lighting = lighting;
            var art = ArtLibrary.Active;
            if (art == null || art.FxGlow == null)
            {
                return;
            }

            _material = new Material(art.FxGlow) { name = "SC_FX_Dust", hideFlags = HideFlags.DontSave, enableInstancing = true };
            if (_material.HasProperty("_TintColor"))
            {
                _material.SetColor("_TintColor", new Color(0.75f, 0.82f, 0.92f));
            }

            if (_material.HasProperty("_Intensity"))
            {
                _material.SetFloat("_Intensity", 0.22f);
            }

            _quad = BuildQuad();
            var rng = new DeterministicRandom(9001);
            _seed = new Vector3[MaxSpecks];
            _size = new float[MaxSpecks];
            for (int i = 0; i < MaxSpecks; i++)
            {
                _seed[i] = new Vector3(rng.Range(0f, Cell), rng.Range(0f, Cell), rng.Range(0f, Cell));
                _size[i] = rng.Range(0.006f, 0.02f) * 3f; // the glow sprite's visible core is about a third of the quad
            }

            _matrices = new Matrix4x4[MaxSpecks];
        }

        private static Mesh BuildQuad()
        {
            var m = new Mesh { name = "DustQuad", hideFlags = HideFlags.DontSave };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        private float TargetDensity()
        {
            var s = _root != null ? _root.Session : null;
            if (s == null)
            {
                return 0f;
            }

            int sector = _root.CurrentSector;
            long total = s.GetSectorTotalUnits(sector);
            if (total <= 0)
            {
                return 0f;
            }

            long world = s.Ledger.GetGroupUnits(sector, DebrisLocation.World);
            return Mathf.Clamp01((float)((double)world / total));
        }

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.OrbitalDust.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            VisibleSpecks = 0;
            if (_material == null || _seed == null)
            {
                return;
            }

            if (_camera == null)
            {
                _camera = Camera.main;
                if (_camera == null)
                {
                    return;
                }
            }

            _density = Mathf.MoveTowards(_density, TargetDensity(), Time.deltaTime * 0.2f);
            float inside = _lighting != null ? _lighting.InteriorWeight : 0f;
            int n = Mathf.RoundToInt(MaxSpecks * _density * (1f - inside));
            if (n <= 0)
            {
                return;
            }

            var camT = _camera.transform;
            Vector3 cam = camT.position;
            Quaternion facing = camT.rotation;
            Vector3 fwd = camT.forward;
            Vector3 origin = new Vector3(Mathf.Floor(cam.x / Cell) * Cell, Mathf.Floor(cam.y / Cell) * Cell, Mathf.Floor(cam.z / Cell) * Cell);
            float half = Cell * 0.5f;
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                // wrap each speck into the cube centred on the camera, so the haze never runs out
                Vector3 p = origin + _seed[i];
                p.x += p.x - cam.x > half ? -Cell : p.x - cam.x < -half ? Cell : 0f;
                p.y += p.y - cam.y > half ? -Cell : p.y - cam.y < -half ? Cell : 0f;
                p.z += p.z - cam.z > half ? -Cell : p.z - cam.z < -half ? Cell : 0f;
                Vector3 d = p - cam;
                float dist = d.magnitude;
                if (dist < 0.8f || dist > FadeEnd || Vector3.Dot(d, fwd) < 0f)
                {
                    continue; // never in the player's face, never far (no "objects" in the distance)
                }

                float fade = 1f - Mathf.Clamp01((dist - FadeStart) / (FadeEnd - FadeStart));
                _matrices[count++] = Matrix4x4.TRS(p, facing, Vector3.one * (_size[i] * fade));
            }

            if (count == 0)
            {
                return;
            }

            var rp = new RenderParams(_material)
            {
                worldBounds = new Bounds(cam, Vector3.one * (Cell * 2f)),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                layer = gameObject.layer,
            };
            Graphics.RenderMeshInstanced(rp, _quad, 0, _matrices, count);
            VisibleSpecks = count;
        }

        private void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
            }

            if (_quad != null)
            {
                Destroy(_quad);
            }
        }
    }
}
