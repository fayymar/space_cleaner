using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Runs the switchable graphics pass in the V2 world: shader globals, the bloom threshold, the sun and the ambient light, the
    /// hall lamps with their cones, corner shading. Everything it touches is remembered and put back when an effect is switched
    /// off or the world is destroyed.
    /// Keys: F7 all effects on or off; Shift+F7 one effect at a time (1 to 8, then all); F8 the next hall brightness; Shift+F8 the planet mostly in daylight or mostly at night (effect 6);
    /// F10 the sky: stars, no stars, no stars and no dust (debug view).
    /// </summary>
    public sealed class LookController : MonoBehaviour
    {
        /// <summary>The bloom threshold with effect 1 (it was 0.9 outside and 0.85 in the hall).</summary>
        public const float BloomThreshold = 1.2f;
        public const int HallProbeResolution = 256;

        private static readonly int DepthId = Shader.PropertyToID("_ScDepth"), SunCapId = Shader.PropertyToID("_ScSunCap"),
            VacuumId = Shader.PropertyToID("_ScVacuum"), RareId = Shader.PropertyToID("_ScRare"), EarthId = Shader.PropertyToID("_ScEarth");

        private static readonly Color VacuumSky = new Color(0.034f, 0.044f, 0.074f), VacuumEquator = new Color(0.02f, 0.027f, 0.046f),
            VacuumGround = new Color(0.07f, 0.125f, 0.23f); // the Earth below still sends blue light up

        /// <summary>Warm light bounced between the hall's walls at the middle level (the approved ambient there is nearly black).</summary>
        private static readonly Color RoomSky = new Color(0.36f, 0.33f, 0.3f), RoomEquator = new Color(0.3f, 0.265f, 0.23f), RoomGround = new Color(0.27f, 0.225f, 0.18f);

        private struct Lamp
        {
            public Color Color;
            public Light Light;
            public float Intensity;
        }

        private EnvironmentArt _env;
        private Transform _ship;
        private Light _sun;
        private LightShadows _sunShadows;
        private float _sunShadowStrength;
        private Color _sky, _equator, _ground;
        private Volume _bloom;
        private VolumeProfile _bloomProfile;
        private readonly List<Lamp> _hall = new List<Lamp>();
        private GameObject _cones;
        private Mesh _coneMesh;
        private readonly List<Material> _coneMaterials = new List<Material>();
        private object _ssao;
        private FieldInfo _ssaoIntensity, _ssaoRadius, _ssaoDirect;
        private Vector3 _ssaoBase;
        private bool _ready;
        private int _single; // Shift+F7: 0 = all, 1-8 = one effect

        /// <summary>The text of the last switch made by a key (the V2 world shows it as an ordinary message).</summary>
        public System.Action<string> Notify;

        public void Setup(EnvironmentArt env, Transform ship)
        {
            _env = env;
            _ship = ship;
            _sun = RenderSettings.sun;
            _sky = RenderSettings.ambientSkyColor;
            _equator = RenderSettings.ambientEquatorColor;
            _ground = RenderSettings.ambientGroundColor;
            if (_sun != null)
            {
                _sunShadows = _sun.shadows;
                _sunShadowStrength = _sun.shadowStrength;
            }

            _bloomProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _bloomProfile.hideFlags = HideFlags.DontSave;
            var bloom = _bloomProfile.Add<Bloom>();
            bloom.threshold.Override(BloomThreshold);
            _bloom = new GameObject("PostProcess_LookBloom").AddComponent<Volume>();
            _bloom.transform.SetParent(transform, false);
            _bloom.isGlobal = true;
            _bloom.priority = 100f; // above the sector and interior volumes: only the threshold is overridden
            _bloom.sharedProfile = _bloomProfile;

            _roomProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _roomProfile.hideFlags = HideFlags.DontSave;
            _exposure = _roomProfile.Add<ColorAdjustments>();
            var interior = ArtLibrary.Active != null ? ArtLibrary.Active.InteriorProfile : null;
            _roomExposure = interior != null && interior.TryGet(out ColorAdjustments grading) ? grading.postExposure.value : 0f;
            _white = _roomProfile.Add<WhiteBalance>();
            // the grading made for space tints every dark tone blue and presses it to black: in the lit room that painted the walls blue.
            // The last number adds light to black itself: near -0.02 (its value outside) the shadows stay deep, at 0 they turn to brown haze
            _roomProfile.Add<ShadowsMidtonesHighlights>().shadows.Override(new Vector4(1.01f, 1f, 0.98f, 0f));
            _roomProfile.Add<LiftGammaGain>().lift.Override(new Vector4(1f, 1f, 0.995f, -0.014f));
            _roomTemperature = interior != null && interior.TryGet(out WhiteBalance balance) ? balance.temperature.value : 0f;
            _room = new GameObject("PostProcess_LookRoom").AddComponent<Volume>();
            _room.transform.SetParent(transform, false);
            _room.isGlobal = true;
            _room.priority = 101f;
            _room.sharedProfile = _roomProfile;
            _room.enabled = false;

            FindHall();
            FindSsao();
            RegisterShip();
            LookSettings.Live = false;
            LookSettings.ReadCommandLine(System.Environment.GetCommandLineArgs());
            _ready = true;
            LookSettings.Changed += Apply;
            LookSettings.Live = true; // raises Changed: applies everything
        }

        private void FindHall()
        {
            var hall = _ship != null ? _ship.Find("Hall") : null;
            if (hall == null || !V24HallArt.IsBuilt(_ship))
            {
                return;
            }

            foreach (var l in hall.GetComponentsInChildren<Light>(true))
            {
                if (l.name.StartsWith("HallLight", System.StringComparison.Ordinal) || l.name.StartsWith("HallFill", System.StringComparison.Ordinal)
                    || l.name.StartsWith("HallWash", System.StringComparison.Ordinal) || l.name == "HallAccent_Windows")
                {
                    _hall.Add(new Lamp { Light = l, Intensity = l.intensity, Color = l.color });
                }
            }

            BuildCones(hall);
            // light bounced from the floor and the walls: reaches under the console and behind the pipes
            foreach (var at in new[] { new Vector3(0f, 1.1f, 2.2f), new Vector3(0f, 1.1f, 6.2f), new Vector3(0f, 0.9f, 5.8f) })
            {
                var go = new GameObject("LookBounce");
                go.transform.SetParent(hall, false);
                go.transform.localPosition = at;
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = HallWarm;
                l.range = 7f;
                l.shadows = LightShadows.None;
                l.GetUniversalAdditionalLightData().renderingLayers = ArtLighting.InteriorLayer;
                l.enabled = false;
                _fill.Add(l);
            }
        }

        private static readonly Color HallWarm = new Color(1f, 0.84f, 0.66f);
        private const float FillIntensity = 1.3f;
        private readonly List<Light> _fill = new List<Light>();
        private Volume _room;
        private VolumeProfile _roomProfile;
        private ColorAdjustments _exposure;
        private float _roomExposure, _roomTemperature;
        private WhiteBalance _white;

        private void RegisterShip()
        {
            if (_ship == null)
            {
                return;
            }

            var art = _ship.Find(ArtDressing.ArtChildName);
            var hull = art != null ? art.Find("ship_exterior") : null;
            if (hull != null)
            {
                LookMaterials.RegisterAll(hull.gameObject, LookSurface.Hull);
                var first = hull.GetComponentInChildren<MeshRenderer>(true);
                var engines = _ship.Find("V2Engines");
                if (first != null && engines != null)
                {
                    var soot = new List<Vector4>();
                    foreach (Transform t in engines)
                    {
                        if (t.name.StartsWith("Glow", System.StringComparison.Ordinal) && soot.Count < 4)
                        {
                            Vector3 p = first.transform.InverseTransformPoint(t.position);
                            soot.Add(new Vector4(p.x, p.y, p.z, 3.4f / Mathf.Max(1e-3f, first.transform.lossyScale.x)));
                        }
                    }

                    LookMaterials.SetSoot(soot);
                }
            }

            // lamps, screens and other parts that already glow; walls and hull without a glow keep their materials
            foreach (var r in _ship.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (hull != null && r.transform.IsChildOf(hull))
                {
                    continue;
                }

                foreach (var m in r.sharedMaterials)
                {
                    if (m != null && m.IsKeywordEnabled("_EMISSION") && LookMaterials.CanCopy(m))
                    {
                        LookMaterials.Register(r, LookSurface.Emitter);
                        break;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ switching

        private void Apply()
        {
            if (!_ready)
            {
                return;
            }

            ShowSky(LookSettings.Live ? LookSettings.SkyMode : 0);

            bool bloom = LookSettings.IsOn(LookEffects.Bloom), depth = LookSettings.IsOn(LookEffects.Depth);
            bool hall = LookSettings.IsOn(LookEffects.Hall), vacuum = LookSettings.IsOn(LookEffects.Vacuum);
            Shader.SetGlobalVector(SunCapId, bloom ? new Vector4(1f, 0.7f, 1.15f, 0f) : Vector4.zero);
            Shader.SetGlobalVector(RareId, bloom ? new Vector4(2.5f, 0f, 0f, 0f) : Vector4.zero);
            Shader.SetGlobalVector(DepthId, depth ? new Vector4(40f, 110f, 260f, 1f) : Vector4.zero);
            Shader.SetGlobalVector(VacuumId, vacuum ? new Vector4(0.45f, 0f, 0f, 0f) : Vector4.zero);
            Shader.SetGlobalVector(EarthId, LookSettings.IsOn(LookEffects.Earth) ? new Vector4(1f, LookSettings.NightEarth ? 0f : 1f, 0f, 0f) : Vector4.zero);
            TurnEarthOut(LookSettings.IsOn(LookEffects.Earth));
            _bloom.enabled = bloom;
            if (_sun != null)
            {
                _sun.shadows = vacuum ? LightShadows.Hard : _sunShadows;
                _sun.shadowStrength = vacuum ? 1f : _sunShadowStrength;
            }

            foreach (var l in _hall)
            {
                if (l.Light != null)
                {
                    // the lamps by the airlock were blue, which made the brighter room colder instead of cosier
                    l.Light.color = hall && LookSettings.HallBoost > 0f ? Color.Lerp(l.Color, HallWarm, 0.75f) : l.Color;
                }
            }

            foreach (var l in _fill)
            {
                l.enabled = hall && LookSettings.HallBoost > 0f;
                l.intensity = FillIntensity * LookSettings.HallBoost / 0.25f;
            }

            if (_fill.Count > 2)
            {
                _fill[2].intensity *= 0.6f; // close to the floor before the console: a full lamp there hid the item marker
            }

            // the level itself: the picture of the hall is brighter by about the chosen part, a quarter of it from the bounce lights
            _exposure.postExposure.Override(_roomExposure + 0.75f * Mathf.Log(1f + LookSettings.HallBoost, 2f));
            _white.temperature.Override(_roomTemperature + 22f * Mathf.Min(1f, LookSettings.HallBoost / 0.25f));

            LookMaterials.Refresh();
            var lighting = _env != null ? _env.Lighting : null;
            if (lighting != null)
            {
                lighting.RimScale = vacuum ? 0.3f : 1f;
                lighting.BounceScale = vacuum ? 1.4f : 1f;
                lighting.SetHallProbeResolution(hall ? HallProbeResolution : 128);
                lighting.RefreshProbes(); // only here: the light of the hall changes only with a switch
            }

            Blend();
        }

        private bool _skyHidden;
        private CameraClearFlags _skyFlags;
        private Color _skyBackground;

        /// <summary>Only the camera's background changes: reflections and ambient light keep the real sky, so nothing else looks different.</summary>
        private void ShowSky(int mode)
        {
            if (_env == null)
            {
                return;
            }

            var cam = _env.Camera;
            if (cam != null && _skyHidden != mode > 0)
            {
                _skyHidden = mode > 0;
                if (_skyHidden)
                {
                    _skyFlags = cam.clearFlags;
                    _skyBackground = cam.backgroundColor;
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = Color.black;
                }
                else
                {
                    cam.clearFlags = _skyFlags;
                    cam.backgroundColor = _skyBackground;
                }
            }

            if (_env.Dust != null)
            {
                _env.Dust.enabled = mode < 2;
            }
        }

        private readonly List<MeshFilter> _planet = new List<MeshFilter>();
        private Mesh _planetInward, _planetOutward;

        /// <summary>Effect 6 draws the planet and its air with the correctly wound sphere (see EnvironmentArt.SphereMesh).</summary>
        private void TurnEarthOut(bool on)
        {
            if (_planetOutward == null)
            {
                var earth = GameObject.Find(PrototypeWorldBuilder.RootName + "/Environment/Earth");
                var air = earth != null ? earth.transform.Find("Atmosphere") : null;
                if (!on || air == null)
                {
                    return;
                }

                _planet.Add(earth.GetComponent<MeshFilter>());
                _planet.Add(air.GetComponent<MeshFilter>());
                _planetInward = _planet[0].sharedMesh;
                _planetOutward = EnvironmentArt.SphereMesh(outward: true);
            }

            foreach (var f in _planet)
            {
                if (f != null)
                {
                    f.sharedMesh = on ? _planetOutward : _planetInward;
                }
            }
        }

        /// <summary>The parts that depend on where the camera is: open space or a room.</summary>
        private void Blend()
        {
            float inside = _env != null && _env.Lighting != null ? _env.Lighting.InteriorWeight : 0f;
            bool vacuum = LookSettings.IsOn(LookEffects.Vacuum), hall = LookSettings.IsOn(LookEffects.Hall);
            // the lamps alone barely change the picture after tone mapping: the shadows are lifted by the bounced light (level 0 = as before)
            float room = hall ? LookSettings.HallBoost / 0.25f : 0f;
            SetAmbient(Color.Lerp(vacuum ? VacuumSky : _sky, Room(_sky, RoomSky, room), inside), Color.Lerp(vacuum ? VacuumEquator : _equator, Room(_equator, RoomEquator, room), inside),
                Color.Lerp(vacuum ? VacuumGround : _ground, Room(_ground, RoomGround, room), inside));
            _room.enabled = hall && inside > 0f && LookSettings.HallBoost > 0f;
            _room.weight = inside;
            if (_cones != null && _cones.activeSelf != (hall && inside > 0f))
            {
                _cones.SetActive(hall && inside > 0f); // never seen through the hull from space
            }

            if (_ssao != null)
            {
                float k = hall ? inside * Mathf.Min(1f, LookSettings.HallBoost / 0.25f) : 0f; // level 0 is the hall as it was
                _ssaoIntensity.SetValue(_ssao, Mathf.Lerp(_ssaoBase.x, _ssaoBase.x * 1.35f, k));
                _ssaoRadius.SetValue(_ssao, Mathf.Lerp(_ssaoBase.y, _ssaoBase.y * 1.35f, k)); // small enough to leave no dirty halos
                _ssaoDirect.SetValue(_ssao, Mathf.Lerp(_ssaoBase.z, Mathf.Min(1f, _ssaoBase.z + 0.15f), k));
            }
        }

        private static Color Room(Color before, Color middle, float level) =>
            level <= 1f ? Color.Lerp(before, middle, level) : middle * (1f + 0.6f * (level - 1f));

        private static void SetAmbient(Color sky, Color equator, Color ground)
        {
            if (RenderSettings.ambientSkyColor != sky)
            {
                RenderSettings.ambientSkyColor = sky;
            }

            if (RenderSettings.ambientEquatorColor != equator)
            {
                RenderSettings.ambientEquatorColor = equator;
            }

            if (RenderSettings.ambientGroundColor != ground)
            {
                RenderSettings.ambientGroundColor = ground;
            }
        }

        private void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || !_ready)
            {
                return;
            }

            if (kb.f7Key.wasPressedThisFrame)
            {
                if (kb.shiftKey.isPressed)
                {
                    _single = (_single + 1) % 9;
                    LookSettings.Effects = _single == 0 ? LookEffects.All : (LookEffects)(1 << (_single - 1));
                }
                else
                {
                    _single = 0;
                    LookSettings.Effects = LookSettings.Effects == LookEffects.None ? LookEffects.All : LookEffects.None;
                }

                Notify?.Invoke(Describe(_single));
            }

            if (kb.f10Key.wasPressedThisFrame)
            {
                LookSettings.SkyMode = (LookSettings.SkyMode + 1) % 3;
                Notify?.Invoke((GameSettings.Language == GameLanguage.English ? SkyEn : SkyRu)[LookSettings.SkyMode]);
            }

            if (kb.f8Key.wasPressedThisFrame && kb.shiftKey.isPressed)
            {
                LookSettings.NightEarth = !LookSettings.NightEarth;
                bool en = GameSettings.Language == GameLanguage.English;
                Notify?.Invoke(LookSettings.NightEarth ? (en ? "Earth: night side" : "Земля: ночная") : (en ? "Earth: day side" : "Земля: дневная"));
            }
            else if (kb.f8Key.wasPressedThisFrame)
            {
                LookSettings.HallBoost = LookSettings.NextHallLevel(LookSettings.HallBoost);
                int percent = Mathf.RoundToInt(LookSettings.HallBoost * 100f);
                Notify?.Invoke(GameSettings.Language == GameLanguage.English ? "Hall brightness: +" + percent + " %" : "Яркость зала: +" + percent + " %");
            }
        }

        private static readonly string[] SkyRu = { "Небо: звёзды", "Небо: без звёзд", "Небо: без звёзд и пыли" };
        private static readonly string[] SkyEn = { "Sky: stars", "Sky: no stars", "Sky: no stars, no dust" };
        private static readonly string[] NamesRu = { "свечение", "глубина поля", "зал", "свет вакуума", "износ", "Земля", "лак и иней", "переработчик" };
        private static readonly string[] NamesEn = { "glow", "field depth", "hall", "vacuum light", "wear", "Earth", "lacquer and frost", "recycler" };

        private static string Describe(int single)
        {
            bool en = GameSettings.Language == GameLanguage.English;
            if (single > 0)
            {
                return (en ? "Graphics: only " : "Графика: только ") + single + ", " + (en ? NamesEn : NamesRu)[single - 1];
            }

            bool on = LookSettings.Effects != LookEffects.None;
            return en ? "Graphics: new effects " + (on ? "on" : "off") : "Графика: новые эффекты " + (on ? "включены" : "выключены");
        }

        private void LateUpdate()
        {
            if (_ready)
            {
                Blend();
            }
        }

        private void OnDestroy()
        {
            if (!_ready)
            {
                return;
            }

            LookSettings.AtlasGlow = false;
            LookSettings.Live = false; // Apply puts every value back
            Blend();
            LookSettings.Changed -= Apply;
            _ready = false;
            if (_ssao != null)
            {
                _ssaoIntensity.SetValue(_ssao, _ssaoBase.x);
                _ssaoRadius.SetValue(_ssao, _ssaoBase.y);
                _ssaoDirect.SetValue(_ssao, _ssaoBase.z);
            }

            SetAmbient(_sky, _equator, _ground);
            LookMaterials.Clear();
            Destroy(_bloomProfile);
            Destroy(_roomProfile);
            Destroy(_coneMesh);
            Destroy(_planetOutward);
            foreach (var m in _coneMaterials)
            {
                Destroy(m);
            }
        }

        // ------------------------------------------------------------------ corner shading

        /// <summary>
        /// The renderer's own ambient occlusion pass has no public settings, so its three numbers are reached by reflection. The
        /// pass reads them every frame. When a URP update renames them, the corners simply keep their earlier shading.
        /// </summary>
        private void FindSsao()
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp))
            {
                return;
            }

            foreach (var data in urp.rendererDataList)
            {
                if (data == null)
                {
                    continue;
                }

                foreach (var f in data.rendererFeatures)
                {
                    if (f == null || f.GetType().Name != "ScreenSpaceAmbientOcclusion")
                    {
                        continue;
                    }

                    const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                    object s = f.GetType().GetField("m_Settings", any)?.GetValue(f);
                    var i = s?.GetType().GetField("Intensity", any);
                    var r = s?.GetType().GetField("Radius", any);
                    var d = s?.GetType().GetField("DirectLightingStrength", any);
                    if (i != null && r != null && d != null)
                    {
                        _ssao = s;
                        _ssaoIntensity = i;
                        _ssaoRadius = r;
                        _ssaoDirect = d;
                        _ssaoBase = new Vector3((float)i.GetValue(s), (float)r.GetValue(s), (float)d.GetValue(s));
                        return;
                    }
                }
            }

            Debug.LogWarning("[Look] ambient occlusion settings not found: corner shading stays as it was");
        }

        // ------------------------------------------------------------------ lamp cones

        private void BuildCones(Transform hall)
        {
            var shader = Resources.Load<Shader>("Look/LampCone");
            if (shader == null)
            {
                return;
            }

            _cones = new GameObject("LookLampCones");
            _cones.transform.SetParent(hall, false);
            _coneMesh = ConeMesh(0.16f, 1.05f, 2.5f, 32);
            var warm = new Material(shader) { name = "LookCone_Warm", hideFlags = HideFlags.DontSave };
            warm.SetColor("_Color", new Color(1f, 0.8f, 0.58f));
            var cold = new Material(shader) { name = "LookCone_Cold", hideFlags = HideFlags.DontSave };
            cold.SetColor("_Color", new Color(0.66f, 0.82f, 1f));
            _coneMaterials.Add(warm);
            _coneMaterials.Add(cold);
            foreach (float z in V24HallArt.LampZ)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    var go = new GameObject("Cone");
                    go.transform.SetParent(_cones.transform, false);
                    go.transform.localPosition = new Vector3(side * V24HallArt.LampX, V24HallArt.Ceiling - 0.22f, z);
                    go.AddComponent<MeshFilter>().sharedMesh = _coneMesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = z > ShipLayout.CompactLength * 0.5f ? warm : cold; // the colours of the lamps themselves
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.lightProbeUsage = LightProbeUsage.Off;
                    r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
            }
        }

        /// <summary>An open cone hanging from its origin; vertex alpha fades from the lamp to the open end.</summary>
        public static Mesh ConeMesh(float top, float bottom, float height, int sides)
        {
            const int rings = 4;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var c = new List<Color>();
            var t = new List<int>();
            float slope = (bottom - top) / height;
            for (int r = 0; r <= rings; r++)
            {
                float k = r / (float)rings, radius = Mathf.Lerp(top, bottom, k);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    v.Add(d * radius + Vector3.down * (height * k));
                    n.Add((d + Vector3.up * slope).normalized);
                    c.Add(new Color(1f, 1f, 1f, 1f - k));
                    if (r < rings && s < sides)
                    {
                        int i = r * (sides + 1) + s, j = i + sides + 1;
                        t.AddRange(new[] { i, i + 1, j, i + 1, j + 1, j });
                    }
                }
            }

            var m = new Mesh { name = "LookLampCone", hideFlags = HideFlags.DontSave };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetColors(c);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
