using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art pass A11: micro-debris haze around the camera (flakes and bits a few centimetres big) that gives
    /// parallax and the feeling of a polluted orbit. It is a visual aggregate of the logical debris still in
    /// the current sector: its density is proportional to the sector's share of units still in the world, so
    /// it thins out while the player cleans and is gone when the sector is clean. No colliders, nothing saved,
    /// hidden inside the vessels. Instanced (one draw per fragment mesh).
    /// </summary>
    public sealed class OrbitalDust : MonoBehaviour
    {
        public const int MaxSpecks = 700;
        private const float Cell = 36f; // wrapped cube around the camera

        private GameRoot _root;
        private Camera _camera;
        private ArtLighting _lighting;
        private Mesh[] _meshes = new Mesh[0];
        private Material _material;
        private Vector3[] _seed;
        private Quaternion[] _rot;
        private float[] _scale;
        private Vector3[] _spin;
        private Matrix4x4[][] _matrices;
        private int[] _counts;
        private float _density;

        public int VisibleSpecks { get; private set; }

        public void Setup(GameRoot root, Camera camera, ArtLighting lighting, DebrisField field)
        {
            _root = root;
            _camera = camera;
            _lighting = lighting;
            var art = ArtLibrary.Active;
            if (art == null || field == null)
            {
                return;
            }

            _material = art.Atlas;
            int[] types = { 0, 1, 3, 6 };
            _meshes = new Mesh[types.Length];
            for (int i = 0; i < types.Length; i++)
            {
                _meshes[i] = field.VariantMesh(types[i], 0, 2);
            }

            var rng = new DeterministicRandom(9001);
            _seed = new Vector3[MaxSpecks];
            _rot = new Quaternion[MaxSpecks];
            _scale = new float[MaxSpecks];
            _spin = new Vector3[MaxSpecks];
            for (int i = 0; i < MaxSpecks; i++)
            {
                _seed[i] = new Vector3(rng.Range(0f, Cell), rng.Range(0f, Cell), rng.Range(0f, Cell));
                _rot[i] = Quaternion.Euler(rng.Range(0f, 360f), rng.Range(0f, 360f), rng.Range(0f, 360f));
                _scale[i] = rng.Range(0.03f, 0.09f);
                _spin[i] = new Vector3(rng.Range(-40f, 40f), rng.Range(-40f, 40f), rng.Range(-40f, 40f));
            }

            _matrices = new Matrix4x4[_meshes.Length][];
            _counts = new int[_meshes.Length];
            for (int i = 0; i < _meshes.Length; i++)
            {
                _matrices[i] = new Matrix4x4[MaxSpecks];
            }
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

        private void LateUpdate()
        {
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

            Vector3 cam = _camera.transform.position;
            Vector3 origin = new Vector3(Mathf.Floor(cam.x / Cell) * Cell, Mathf.Floor(cam.y / Cell) * Cell, Mathf.Floor(cam.z / Cell) * Cell);
            float half = Cell * 0.5f;
            float time = Time.time;
            System.Array.Clear(_counts, 0, _counts.Length);
            for (int i = 0; i < n; i++)
            {
                // wrap each speck into the cube centred on the camera, so the haze never runs out
                Vector3 p = origin + _seed[i];
                p.x += p.x - cam.x > half ? -Cell : p.x - cam.x < -half ? Cell : 0f;
                p.y += p.y - cam.y > half ? -Cell : p.y - cam.y < -half ? Cell : 0f;
                p.z += p.z - cam.z > half ? -Cell : p.z - cam.z < -half ? Cell : 0f;
                if ((p - cam).sqrMagnitude < 1.2f)
                {
                    continue; // never in the player's face
                }

                int m = i % _meshes.Length;
                var rot = _rot[i] * Quaternion.Euler(_spin[i] * time);
                _matrices[m][_counts[m]++] = Matrix4x4.TRS(p, rot, Vector3.one * _scale[i]);
            }

            var rp = new RenderParams(_material)
            {
                worldBounds = new Bounds(cam, Vector3.one * (Cell * 2f)),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                layer = gameObject.layer,
            };
            for (int m = 0; m < _meshes.Length; m++)
            {
                if (_counts[m] > 0 && _meshes[m] != null)
                {
                    Graphics.RenderMeshInstanced(rp, _meshes[m], 0, _matrices[m], _counts[m]);
                    VisibleSpecks += _counts[m];
                }
            }
        }
    }
}
