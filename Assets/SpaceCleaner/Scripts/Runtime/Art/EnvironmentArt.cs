using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art pass A6: space look. Star sky, ambient/reflection light, sun tuning and a sun glow, the Earth
    /// (day/night shader on a smooth sphere + atmosphere shell), post-processing (bloom, ACES tonemapping,
    /// grading, vignette) and one grading profile per sector blended by the player's distance to it,
    /// plus distant decor wrecks for scale. Purely visual: sector bounds, lighting of gameplay objects'
    /// colliders and all game rules are unchanged. Created at runtime by <see cref="GameRoot"/>; does
    /// nothing without an <see cref="ArtLibrary"/> (prototype look stays).
    /// </summary>
    public sealed class EnvironmentArt : MonoBehaviour
    {
        private GameRoot _root;
        private ArtLibrary _art;
        private Volume[] _sectorVolumes = new Volume[0];
        private Transform _sunGlow;
        private Light _sun;
        private Camera _camera;
        private bool _applied;
        private GameSession _decorSession;
        private Transform _decorRoot;

        /// <summary>
        /// The original sphere is wound inwards: the game shows the inner side of the planet's far half, which also hides the
        /// atmosphere over the disc. <paramref name="outward"/> gives the correct one, with the map the right way round.
        /// </summary>
        public static Mesh SphereMesh(int lon = 128, int lat = 64, bool outward = false)
        {
            float east = outward ? -1f : 1f;
            var verts = new Vector3[(lon + 1) * (lat + 1)];
            var normals = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];
            int k = 0;
            for (int j = 0; j <= lat; j++)
            {
                float la = Mathf.PI * (j / (float)lat - 0.5f);
                for (int i = 0; i <= lon; i++)
                {
                    float lo = east * 2f * Mathf.PI * (i / (float)lon - 0.5f);
                    var d = new Vector3(Mathf.Cos(la) * Mathf.Sin(lo), Mathf.Sin(la), Mathf.Cos(la) * Mathf.Cos(lo));
                    verts[k] = d;
                    normals[k] = d;
                    uvs[k] = new Vector2(i / (float)lon, j / (float)lat);
                    k++;
                }
            }

            var tris = new int[lon * lat * 6];
            int t = 0;
            for (int j = 0; j < lat; j++)
            {
                for (int i = 0; i < lon; i++)
                {
                    int a = j * (lon + 1) + i, b = a + 1, c = a + lon + 1, d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            }

            var mesh = new Mesh { name = "SC_EarthSphere" };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Bind(GameRoot root)
        {
            _root = root;
            _art = ArtLibrary.Active;
            if (_art == null || _applied)
            {
                return;
            }

            _applied = true;
            ApplySkyAndLight();
            UpgradeEarth();
            SetupCamera();
            SetupVolumes();
            Lighting = gameObject.AddComponent<ArtLighting>();
            Lighting.Setup(_sun, _camera, _art.InteriorProfile);
            Dust = gameObject.AddComponent<OrbitalDust>();
            Dust.Setup(_root, _camera, Lighting, _root != null ? _root.Field : null);
        }

        public OrbitalDust Dust { get; private set; }

        /// <summary>The camera that draws the sky.</summary>
        public Camera Camera => _camera;

        public ArtLighting Lighting { get; private set; }

        private void ApplySkyAndLight()
        {
            if (_art.Skybox != null)
            {
                // a copy: each sector of V2 turns it to another part of the sky
                _sky = new Material(_art.Skybox) { name = _art.Skybox.name + "_Runtime", hideFlags = HideFlags.DontSave };
                RenderSettings.skybox = _sky;
                var stars = GameObject.Find(PrototypeWorldBuilder.RootName + "/Environment/StarField");
                if (stars != null && stars.TryGetComponent(out MeshRenderer sr))
                {
                    sr.enabled = false; // the sky texture has the stars now
                }
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            // A11: deeper, colder space; readability now comes from the rim + Earth-bounce lights (ArtLighting)
            // instead of a flat bright ambient that washed shapes out.
            RenderSettings.ambientSkyColor = new Color(0.15f, 0.18f, 0.27f);
            RenderSettings.ambientEquatorColor = new Color(0.07f, 0.08f, 0.12f);
            RenderSettings.ambientGroundColor = new Color(0.07f, 0.11f, 0.19f); // Earth below: bluish bounce
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1f;
            DynamicGI.UpdateEnvironment();

            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional && l.name == "Sun")
                {
                    _sun = l;
                    break;
                }
            }

            if (_sun != null)
            {
                _sun.color = new Color(1f, 0.93f, 0.84f);
                _sun.intensity = 2.6f;
                _sun.shadows = LightShadows.Soft;
                _sun.shadowStrength = 0.92f;
                if (_art.SunGlow != null)
                {
                    var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    quad.name = "SunGlow";
                    Destroy(quad.GetComponent<Collider>());
                    quad.transform.SetParent(transform, false);
                    var r = quad.GetComponent<MeshRenderer>();
                    r.sharedMaterial = _art.SunGlow;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    _sunGlow = quad.transform;
                }
            }
        }

        private void UpgradeEarth()
        {
            var earth = GameObject.Find(PrototypeWorldBuilder.RootName + "/Environment/Earth");
            if (earth == null || _art.Earth == null)
            {
                return;
            }

            var sphere = SphereMesh();
            earth.GetComponent<MeshFilter>().sharedMesh = sphere;
            earth.GetComponent<MeshRenderer>().sharedMaterials = new[] { _art.Earth };
            if (_art.Atmosphere != null && earth.transform.Find("Atmosphere") == null)
            {
                var atmo = new GameObject("Atmosphere");
                atmo.transform.SetParent(earth.transform, false);
                atmo.transform.localScale = Vector3.one * 1.035f;
                atmo.AddComponent<MeshFilter>().sharedMesh = sphere;
                var r = atmo.AddComponent<MeshRenderer>();
                r.sharedMaterial = _art.Atmosphere;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        private void SetupCamera()
        {
            _camera = _root != null && _root.Player != null ? _root.Player.GetComponentInChildren<Camera>() : Camera.main;
            if (_camera == null)
            {
                return;
            }

            if (_art.Skybox != null)
            {
                _camera.clearFlags = CameraClearFlags.Skybox;
            }

            var data = _camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.renderShadows = true;
            _camera.allowHDR = true;
        }

        private void SetupVolumes()
        {
            if (_art.PostProfile != null)
            {
                var global = new GameObject("PostProcess_Global").AddComponent<Volume>();
                global.transform.SetParent(transform, false);
                global.isGlobal = true;
                global.priority = 0;
                global.sharedProfile = _art.PostProfile;
            }

            int n = _art.SectorProfiles != null ? _art.SectorProfiles.Length : 0;
            _sectorVolumes = new Volume[n];
            for (int i = 0; i < n; i++)
            {
                if (_art.SectorProfiles[i] == null)
                {
                    continue;
                }

                var v = new GameObject("PostProcess_Sector" + i).AddComponent<Volume>();
                v.transform.SetParent(transform, false);
                v.isGlobal = true;
                v.priority = 1 + i;
                v.sharedProfile = _art.SectorProfiles[i];
                v.weight = i == 0 ? 1f : 0f;
                _sectorVolumes[i] = v;
            }
        }

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.EnvironmentArt.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            if (!_applied)
            {
                return;
            }

            if (_camera == null)
            {
                _camera = Camera.main;
            }

            if (_sunGlow != null && _sun != null && _camera != null)
            {
                // A billboard "at infinity": fixed distance from the camera along the light direction.
                Vector3 dir = -_sun.transform.forward;
                _sunGlow.position = _camera.transform.position + dir * 5000f;
                _sunGlow.rotation = Quaternion.LookRotation(-dir, _camera.transform.up) * Quaternion.Euler(0f, 180f, 0f);
                _sunGlow.localScale = Vector3.one * 1100f;
            }

            var s = _root != null ? _root.Session : null;
            if (s == null)
            {
                ApplyV2Sector();
                return;
            }

            if (_decorSession != s)
            {
                BuildDecor(s);
            }

            UpdateSectorWeights(s);
        }

        /// <summary>V2: the ship flies and the camera stays at the origin, so the sector comes from the run, not from the position.</summary>
        public System.Func<int> SectorOf { get; set; }

        /// <summary>Degrees the sky is turned in a sector: another part of it lies ahead. The sun and the Earth stay.</summary>
        private const float SkyTurn = 115f;
        private static readonly int RotationId = Shader.PropertyToID("_Rotation");
        private Material _sky;
        private int _v2Sector;

        /// <summary>
        /// The colour mood of the first version's sectors (neutral, warm graveyard, cold belt). Changes at once: the picture is dark
        /// during the flight. Inside the ship the light stays as it is.
        /// </summary>
        private void ApplyV2Sector()
        {
            if (SectorOf == null)
            {
                return;
            }

            int sector = SectorOf();
            if (sector != _v2Sector)
            {
                _v2Sector = sector;
                if (_sky != null && _sky.HasProperty(RotationId))
                {
                    _sky.SetFloat(RotationId, Mathf.Repeat(_art.Skybox.GetFloat(RotationId) + sector * SkyTurn, 360f));
                }
            }

            float outside = 1f - (Lighting != null ? Lighting.InteriorWeight : 0f);
            for (int k = 0; k < _sectorVolumes.Length; k++)
            {
                if (_sectorVolumes[k] != null)
                {
                    _sectorVolumes[k].weight = sector == 0 ? (k == 0 ? 1f : 0f) : k == sector ? outside : k == 0 ? 1f - outside : 0f;
                }
            }
        }

        private void OnDestroy()
        {
            if (_sky != null)
            {
                Destroy(_sky);
            }
        }

        private void UpdateSectorWeights(GameSession s)
        {
            if (_sectorVolumes.Length == 0 || _camera == null)
            {
                return;
            }

            Float3 pos = _camera.transform.position.ToFloat3();
            float others = 0f;
            for (int k = 1; k < s.SectorCount && k < _sectorVolumes.Length; k++)
            {
                var layout = s.GetSectorLayout(k);
                float w = layout != null ? 1f - Mathf.Clamp01(layout.DistanceToBounds(pos) / 180f) : 0f;
                w = w * w * (3f - 2f * w);
                if (_sectorVolumes[k] != null)
                {
                    _sectorVolumes[k].weight = Mathf.MoveTowards(_sectorVolumes[k].weight, w, Time.deltaTime * 0.6f);
                }

                others = Mathf.Max(others, w);
            }

            if (_sectorVolumes[0] != null)
            {
                _sectorVolumes[0].weight = 1f - others;
            }
        }

        /// <summary>Distant wreck set pieces around each sector for scale (no colliders, never saved).</summary>
        private void BuildDecor(GameSession s)
        {
            _decorSession = s;
            if (_decorRoot != null)
            {
                Destroy(_decorRoot.gameObject);
            }

            _decorRoot = new GameObject("SectorDecor").transform;
            _decorRoot.SetParent(transform, false);
            var rng = new DeterministicRandom(4242);
            string[] roles = { "decor:station_module", "decor:docking_ring", "decor:antenna" };
            for (int k = 0; k < s.SectorCount; k++)
            {
                Vector3 center;
                float reach;
                if (k == 0)
                {
                    center = Vector3.zero;
                    reach = 140f;
                }
                else
                {
                    var layout = s.GetSectorLayout(k);
                    if (layout == null)
                    {
                        continue;
                    }

                    center = layout.Center.ToVector3();
                    reach = layout.Definition.HalfHeightMeters + 160f;
                }

                for (int i = 0; i < 3; i++)
                {
                    string role = roles[(k + i) % roles.Length];
                    if (_art.Find(role) == null)
                    {
                        continue;
                    }

                    var d = rng.OnUnitSphere();
                    var dir = new Vector3(d.X, d.Y * 0.4f, d.Z).normalized;
                    var go = new GameObject("Decor_" + k + "_" + i);
                    go.transform.SetParent(_decorRoot, false);
                    go.transform.position = center + dir * (reach + rng.Range(40f, 160f));
                    go.transform.rotation = Quaternion.Euler(rng.Range(0f, 360f), rng.Range(0f, 360f), rng.Range(0f, 360f));
                    go.transform.localScale = Vector3.one * rng.Range(1.6f, 3.2f);
                    WreckField.AddLodGroup(go, _art, role, i + k);
                    go.AddComponent<Spinner>().Setup(new Vector3(rng.Range(-1f, 1f), rng.Range(-1.5f, 1.5f), rng.Range(-1f, 1f)));
                }
            }
        }
    }
}
