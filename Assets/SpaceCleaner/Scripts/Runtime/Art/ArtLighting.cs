using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art pass A11: artistic lighting. Open space is cold, deep and contrasty, with a cool rim light opposite
    /// the sun and a blue bounce from the Earth so silhouettes of debris read against black space; the capsule
    /// and the ship hall are warm and cosy (warm practical lights, accent lights, box-projected reflection probes
    /// and an "interior" grading volume blended in by camera position); metals reflect the sky and the Earth via
    /// a realtime probe rendered once. Purely visual: no collider, trigger, zone or rule is touched.
    /// Created by <see cref="EnvironmentArt"/>.
    /// </summary>
    public sealed class ArtLighting : MonoBehaviour
    {
        public static readonly Color Warm = new Color(1f, 0.73f, 0.45f);
        public static readonly Color Cyan = new Color(0.22f, 0.86f, 0.92f);

        private Light _sun;
        private float _sunBaseIntensity = 1f;
        private Light _rim;
        private Light _bounce;
        private Camera _camera;
        private Transform _capsule;
        private Transform _ship;
        private Volume _interiorVolume;
        private ReflectionProbe _spaceProbe;
        private ReflectionProbe _capsuleProbe;
        private ReflectionProbe _shipProbe;
        private int _probeFrames;

        public const float RimIntensity = 0.38f;
        public const float BounceIntensity = 0.22f;

        public Light Rim => _rim;

        /// <summary>Switchable graphics pass (<see cref="LookController"/>): factors of the cold rim light and the Earth's bounce, 1 = as approved.</summary>
        public float RimScale { get; set; } = 1f;

        public float BounceScale { get; set; } = 1f;

        /// <summary>The hall's reflection cubemap; the caller refreshes the probes afterwards.</summary>
        public void SetHallProbeResolution(int size)
        {
            if (_shipProbe != null && _shipProbe.resolution != size)
            {
                _shipProbe.resolution = size;
            }
        }

        /// <summary>0 in open space, 1 inside the capsule cabin, ship hall or corridor.</summary>
        public float InteriorWeight { get; private set; }

        public void Setup(Light sun, Camera camera, VolumeProfile interiorProfile)
        {
            _sun = sun;
            _sunBaseIntensity = sun != null ? Mathf.Max(0.01f, sun.intensity) : 1f;
            _camera = camera;
            _capsule = GameObject.Find(PrototypeWorldBuilder.RootName + "/Capsule")?.transform;
            _ship = GameObject.Find(PrototypeWorldBuilder.RootName + "/MotherShip")?.transform;
            if (sun != null)
            {
                RenderSettings.sun = sun;
                CreateSpaceLights(sun);
            }

            _spaceProbe = CreateProbe("ReflectionProbe_Space", transform, Vector3.zero, new Vector3(20000f, 20000f, 20000f), 256, false);
            _spaceProbe.nearClipPlane = 250f; // sky + Earth only: nearby debris/vessels must not end up in the reflections
            _spaceProbe.importance = 0;
            _spaceProbe.blendDistance = 0f;

            if (_capsule != null)
            {
                LightCapsule(_capsule);
            }

            if (_ship != null)
            {
                LightShip(_ship);
            }

            if (interiorProfile != null)
            {
                _interiorVolume = new GameObject("PostProcess_Interior").AddComponent<Volume>();
                _interiorVolume.transform.SetParent(transform, false);
                _interiorVolume.isGlobal = true;
                _interiorVolume.priority = 10;
                _interiorVolume.sharedProfile = interiorProfile;
                _interiorVolume.weight = 0f;
            }

            ApplyLightLayers();
            _probeFrames = 3; // render the probes after dressing/lights settled
        }

        // Rendering layers: bit 0 = exterior (default), bit 1 = interior. The rim and Earth-bounce lights have
        // no shadows, so they would leak through the hull: they only light the exterior layer. Interior art is
        // moved to the interior layer; the sun (shadowed), vessel lights and the flashlight light both.
        public const uint ExteriorLayer = 1u;
        public const uint InteriorLayer = 2u;

        private static readonly string[] InteriorArt =
        {
            "capsule_interior", "capsule_console", "capsule_seat", "capsule_incinerator", "gear_jetpack", "gear_cargo",
            "ship_interior", "ship_terminal", V24HallArt.RootName, V24InnerDoor.ObjectName, V2.V2CourseTable.ObjectName,
        };

        /// <summary>Parts of the ship whose lamps light its rooms. The lamps of the hull (navigation, beacon, engines, furnace) have no
        /// shadows and would shine through the walls, so they light only the exterior.</summary>
        private static readonly string[] ShipRooms = { "Hall", "Corridor", "V2Airlock", V24HallArt.RootName };

        private void ApplyLightLayers()
        {
            SetLayers(_rim, ExteriorLayer);
            SetLayers(_bounce, ExteriorLayer);
            // the V2.4 hall has no windows: whatever sunlight reached its walls and floor had leaked through the shell
            SetLayers(_sun, V24HallArt.IsBuilt(_ship) ? ExteriorLayer : ExteriorLayer | InteriorLayer);
            foreach (var vessel in new[] { _capsule, _ship })
            {
                if (vessel == null)
                {
                    continue;
                }

                foreach (var l in vessel.GetComponentsInChildren<Light>(true))
                {
                    SetLayers(l, vessel == _ship && !IsRoomLamp(l.transform, vessel) ? ExteriorLayer : ExteriorLayer | InteriorLayer);
                }

                foreach (var r in vessel.GetComponentsInChildren<Renderer>(true))
                {
                    if (IsInteriorArt(r.transform, vessel))
                    {
                        r.renderingLayerMask = InteriorLayer;
                    }
                }
            }

            if (_camera != null)
            {
                foreach (var l in _camera.GetComponentsInChildren<Light>(true))
                {
                    // the gloves' fill light is directional and has no shadows: inside it would burn out the walls it points at
                    SetLayers(l, l.name == ToolViewModel.FillLightName ? ExteriorLayer : ExteriorLayer | InteriorLayer);
                }
            }
        }

        private static bool IsRoomLamp(Transform t, Transform ship)
        {
            while (t.parent != null && t.parent != ship)
            {
                t = t.parent;
            }

            return System.Array.IndexOf(ShipRooms, t.name) >= 0;
        }

        private static bool IsInteriorArt(Transform t, Transform vessel)
        {
            for (var p = t; p != null && p != vessel; p = p.parent)
            {
                if (System.Array.IndexOf(InteriorArt, p.name) >= 0)
                {
                    return true;
                }

                // crates in the ship hall: Hall/CrateN/Art
                if (p.name == ArtDressing.ArtChildName && p.parent != null && p.parent.name.StartsWith("Crate"))
                {
                    return true;
                }
            }

            return false;
        }

        private static void SetLayers(Light l, uint mask)
        {
            if (l != null)
            {
                l.GetUniversalAdditionalLightData().renderingLayers = mask;
            }
        }

        private void CreateSpaceLights(Light sun)
        {
            Vector3 sunDir = sun.transform.forward;
            // Rim: from behind the debris as seen from the sun's opposite side, cool blue, no shadows.
            // Kicker opposite the sun (slightly from above): lights exactly the faces the sun leaves dark, so
            // every silhouette gets a cool contour against black space.
            _rim = NewDirectional("RimLight", Quaternion.LookRotation((-sunDir + Vector3.down * 0.3f).normalized),
                new Color(0.58f, 0.7f, 1f), RimIntensity);
            // Earth bounce: from the Earth towards the play area, soft blue-teal.
            Vector3 fromEarth = (Vector3.zero - PrototypeWorldBuilder.EarthPosition).normalized;
            _bounce = NewDirectional("EarthBounce", Quaternion.LookRotation(fromEarth), new Color(0.36f, 0.55f, 0.85f), BounceIntensity);
        }

        private Light NewDirectional(string name, Quaternion rotation, Color color, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.rotation = rotation;
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = color;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            return l;
        }

        private void LightCapsule(Transform capsule)
        {
            float f = PrototypeWorldBuilder.CabinFloorY, top = PrototypeWorldBuilder.CabinCeilingY;
            float l = PrototypeWorldBuilder.CabinHalfLength, w = PrototypeWorldBuilder.CabinHalfWidth;
            var main = capsule.Find("CabinLight")?.GetComponent<Light>();
            if (main != null)
            {
                main.color = Warm;
                main.intensity = 2.6f;
                main.range = 6.5f;
                main.shadows = LightShadows.Soft;
                main.shadowStrength = 0.75f;
                main.shadowNearPlane = 0.1f;
                _cabinKey = main;
            }

            Point("CabinLight_Front", capsule, new Vector3(0f, top - 0.3f, l - 1.0f), Warm, 1.3f, 4.2f);
            Point("CabinLight_Back", capsule, new Vector3(0f, top - 0.3f, -l + 0.9f), Warm, 1.4f, 4.2f);
            Point("CabinAccent_Console", capsule, new Vector3(0f, f + 1.25f, l - 0.75f), Cyan, 0.9f, 2.2f);
            Point("CabinAccent_Floor", capsule, new Vector3(0f, f + 0.15f, 0f), new Color(1f, 0.6f, 0.3f), 0.45f, 3.2f);
            // Real lights at the model's emissive panels (Capsule_Exterior, see ART_DECISIONS A11).
            // A12: the entrance is the side hatch (right wall, doorway centre z = -0.45): floodlight above it outside
            // full pass D: a ready-made hull fitted around the cabin is wider: the outside practicals sit on ITS surface
            var hb = ExternalHullBounds("capsule:exterior");
            var hatchEntry = ArtDressing.ExternalEntry("capsule:exterior");
            float hatchX = hatchEntry != null && hatchEntry.dockFaceX > 0f ? hatchEntry.dockFaceX + 0.3f : 2.5f;
            float podX = hb.HasValue ? Mathf.Max(2.55f, Mathf.Min(-hb.Value.min.x, hb.Value.max.x) + 0.3f) : 2.55f;
            float noseZ = hb.HasValue ? Mathf.Max(3.75f, hb.Value.max.z + 0.3f) : 3.75f;
            Point("HatchLamp_Outside", capsule, new Vector3(hatchX, 1.25f, CapsuleHatch.DoorZCenter), Warm, 1.6f, 4.5f);
            Point("Headlight_L", capsule, new Vector3(-1.48f, -0.88f, noseZ), new Color(1f, 0.92f, 0.8f), 0.9f, 5f);
            Point("Headlight_R", capsule, new Vector3(1.48f, -0.88f, noseZ), new Color(1f, 0.92f, 0.8f), 0.9f, 5f);
            Point("PodGlow_L", capsule, new Vector3(-podX, -0.36f, 0f), Cyan, 0.6f, 3.2f);
            Point("PodGlow_R", capsule, new Vector3(podX, -0.36f, 0f), Cyan, 0.6f, 3.2f);
            _capsuleProbe = CreateProbe("ReflectionProbe_Cabin", capsule, new Vector3(0f, (f + top) * 0.5f, 0f), new Vector3(w * 2f, top - f, l * 2f), 128, true);
        }

        private void LightShip(Transform ship)
        {
            var layout = ShipLayout.Of(ship);
            float hh = layout.Height, hl = layout.Length, hw = layout.HalfWidth;
            _hallCenter = layout.HallCenter;
            _hallSize = layout.HallSize;
            var hall = ship.Find("Hall");
            if (hall != null)
            {
                for (int i = 0; i < 8; i++)
                {
                    var hl0 = hall.Find("HallLight" + i)?.GetComponent<Light>();
                    if (hl0 == null)
                    {
                        continue;
                    }

                    hl0.color = Warm;
                    hl0.intensity = 2.4f;
                    hl0.range = 11f;
                    hl0.shadows = i == 0 ? LightShadows.Soft : LightShadows.None;
                    if (i == 0)
                    {
                        _hallKey = hl0;
                    }
                }

                // Wall wash + terminal glow: warm, cosy, "technological".
                Point("HallWash_L", hall, new Vector3(-hw + 0.6f, 1.2f, hl * 0.5f), new Color(1f, 0.62f, 0.32f), 1.2f, 7f);
                Point("HallWash_R", hall, new Vector3(hw - 0.6f, 1.2f, hl * 0.5f), new Color(1f, 0.62f, 0.32f), 1.2f, 7f);
                Point("HallAccent_Terminal", hall, new Vector3(0f, 2.2f, hl - 1.4f), Cyan, 1.4f, 5f);
                Point("HallAccent_Windows", hall, new Vector3(0f, 3f, 1.2f), new Color(0.45f, 0.65f, 1f), 0.8f, 8f);
                if (V24HallArt.IsBuilt(ship))
                {
                    // both long walls are lit from the middle of the room, far enough away not to leave bright spots
                    Point("HallFill", hall, new Vector3(0f, 2.6f, hl * 0.5f), new Color(0.95f, 0.93f, 0.9f), 3f, 9f);
                }

                V24HallArt.Light(ship);
            }

            var corridor = ship.Find("Corridor");
            var cl = corridor != null ? corridor.Find("CorridorLight")?.GetComponent<Light>() : null;
            if (cl != null)
            {
                cl.color = Warm;
                cl.intensity = 2f;
            }

            // Exterior practicals of Ship_Exterior: nav lights (red port / cyan starboard), engines, collar.
            // full pass D: on a ready-made hull the nav lights sit at its sides and the drive glow at its stern face
            var sb = ExternalHullBounds("ship:exterior");
            float navX = sb.HasValue ? Mathf.Min(-sb.Value.min.x, sb.Value.max.x) + 0.4f : 16.9f;
            float sternZ = sb.HasValue ? sb.Value.max.z + 0.6f : 28.4f;
            Point("NavLight_Port", ship, new Vector3(-navX, 3f, -0.9f), new Color(1f, 0.2f, 0.15f), 2f, 9f);
            Point("NavLight_Starboard", ship, new Vector3(navX, 3f, -0.9f), Cyan, 2f, 9f);
            Point("EngineGlow_L", ship, new Vector3(-3.6f, 3f, sternZ), new Color(1f, 0.55f, 0.2f), 3f, 10f);
            Point("EngineGlow_R", ship, new Vector3(3.6f, 3f, sternZ), new Color(1f, 0.55f, 0.2f), 3f, 10f);
            Point("CollarLamp", ship, new Vector3(0f, 3.9f, -8.4f), Warm, 1.8f, 7f);
            _shipProbe = CreateProbe("ReflectionProbe_Hall", ship, new Vector3(0f, hh * 0.5f, hl * 0.5f), new Vector3(hw * 2f, hh, hl), 128, true);
        }

        private static void Point(string name, Transform parent, Vector3 localPos, Color color, float intensity, float range)
        {
            if (parent.Find(name) != null)
            {
                return;
            }

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            l.GetUniversalAdditionalLightData().renderingLayers = ExteriorLayer | InteriorLayer;
        }

        private static ReflectionProbe CreateProbe(string name, Transform parent, Vector3 localCenter, Vector3 size, int resolution, bool boxProjection)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localCenter;
            var p = go.AddComponent<ReflectionProbe>();
            p.mode = ReflectionProbeMode.Realtime;
            p.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            p.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            p.resolution = resolution;
            p.size = size;
            p.boxProjection = boxProjection;
            p.hdr = true;
            p.importance = 1;
            p.blendDistance = boxProjection ? 0.5f : 0f;
            p.clearFlags = ReflectionProbeClearFlags.Skybox;
            p.farClipPlane = 20000f;
            p.nearClipPlane = 0.1f;
            p.shadowDistance = 0f;
            return p;
        }

        /// <summary>Re-renders the probes (e.g. after the graphics preset changed). Cheap: a few cubemaps once.</summary>
        public void RefreshProbes() => _probeFrames = 2;

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.ArtLighting.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            if (_probeFrames > 0 && --_probeFrames == 0)
            {
                _spaceProbe?.RenderProbe();
                _capsuleProbe?.RenderProbe();
                _shipProbe?.RenderProbe();
            }

            if (_camera == null)
            {
                _camera = Camera.main;
            }

            // Rim/bounce follow the sun's dimming in the Earth's shadow (HazardView scales the sun).
            if (_sun != null)
            {
                float k = Mathf.Clamp01(_sun.intensity / _sunBaseIntensity);
                if (_rim != null)
                {
                    _rim.intensity = RimIntensity * RimScale * Mathf.Lerp(0.6f, 1f, k);
                }

                if (_bounce != null)
                {
                    _bounce.intensity = BounceIntensity * BounceScale * k;
                }
            }

            if (_camera != null)
            {
                // full pass D (GPU): a shadowed point light renders 6 cube-face shadow maps every frame it is in view.
                // The cabin's and the hall's key lights only matter in and around their rooms: shadows on when the
                // camera is within ShadowNearMetres of the room box, off out in the debris field.
                GateShadows(_cabinKey, _capsule, CabinCenter, CabinSize);
                GateShadows(_hallKey, _ship, _hallCenter, _hallSize);
                float target = Mathf.Max(Inside(_capsule, CabinCenter, CabinSize), Mathf.Max(Inside(_ship, _hallCenter, _hallSize), Inside(_ship, CorridorCenter, CorridorSize)));
                InteriorWeight = Mathf.MoveTowards(InteriorWeight, target, Time.unscaledDeltaTime * 2.5f); // also while the game is paused: the result screen opens right after the flight
                if (_interiorVolume != null)
                {
                    _interiorVolume.weight = InteriorWeight;
                }
            }
        }

        private static Vector3 CabinCenter => new Vector3(0f, (PrototypeWorldBuilder.CabinFloorY + PrototypeWorldBuilder.CabinCeilingY) * 0.5f, 0f);
        private static Vector3 CabinSize => new Vector3(PrototypeWorldBuilder.CabinHalfWidth * 2f, PrototypeWorldBuilder.CabinCeilingY - PrototypeWorldBuilder.CabinFloorY, PrototypeWorldBuilder.CabinHalfLength * 2f);
        private Vector3 _hallCenter, _hallSize; // from the ship's own layout (LightShip)
        private static Vector3 CorridorCenter => new Vector3(0f, PrototypeWorldBuilder.CorridorHeight * 0.5f, -PrototypeWorldBuilder.CorridorLength * 0.5f);
        private static Vector3 CorridorSize => new Vector3(PrototypeWorldBuilder.CorridorHalfWidth * 2f, PrototypeWorldBuilder.CorridorHeight, PrototypeWorldBuilder.CorridorLength);

        /// <summary>Distance from a room box within which its key light keeps its shadows (m).</summary>
        public const float ShadowNearMetres = 12f;

        private Light _cabinKey, _hallKey;

        /// <summary>Tests: the shadowed key lights (cabin, hall).</summary>
        public Light CabinKeyLight => _cabinKey;

        public Light HallKeyLight => _hallKey;

        /// <summary>Performance A/B in one build: -sc-perf-legacy turns the full pass D optimisations off.</summary>
        public static readonly bool LegacyPerf = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sc-perf-legacy") >= 0;

        private void GateShadows(Light key, Transform room, Vector3 center, Vector3 size)
        {
            if (key == null || room == null || LegacyPerf)
            {
                return;
            }

            Vector3 p = room.InverseTransformPoint(_camera.transform.position) - center;
            Vector3 d = new Vector3(Mathf.Abs(p.x) - size.x * 0.5f, Mathf.Abs(p.y) - size.y * 0.5f, Mathf.Abs(p.z) - size.z * 0.5f);
            bool near = Mathf.Max(d.x, Mathf.Max(d.y, d.z)) < ShadowNearMetres;
            var want = near ? LightShadows.Soft : LightShadows.None;
            if (key.shadows != want)
            {
                key.shadows = want;
            }
        }

        /// <summary>
        /// Full pass D: local-space bounds of the hull model the art overlay supplies for a role (null = the Asset
        /// Factory hull, whose practical-light positions are authored for it).
        /// </summary>
        public static Bounds? ExternalHullBounds(string role)
        {
            var e = ArtDressing.ExternalEntry(role);
            if (e == null || e.variants.Length == 0 || e.variants[0].lods.Length == 0 || e.variants[0].lods[0] == null)
            {
                return null;
            }

            return e.variants[0].lods[0].bounds;
        }

        /// <summary>1 when the camera is inside the local box, fading to 0 within 0.6 m outside it.</summary>
        private float Inside(Transform t, Vector3 center, Vector3 size)
        {
            if (t == null)
            {
                return 0f;
            }

            Vector3 p = t.InverseTransformPoint(_camera.transform.position) - center;
            Vector3 d = new Vector3(Mathf.Abs(p.x) - size.x * 0.5f, Mathf.Abs(p.y) - size.y * 0.5f, Mathf.Abs(p.z) - size.z * 0.5f);
            float outside = Mathf.Max(d.x, Mathf.Max(d.y, d.z));
            return 1f - Mathf.Clamp01(outside / 0.6f);
        }
    }
}
