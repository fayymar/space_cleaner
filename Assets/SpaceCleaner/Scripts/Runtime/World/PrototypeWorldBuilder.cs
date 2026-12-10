using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>Meshes, materials and config the prototype world is built from.</summary>
    public sealed class PrototypeAssets
    {
        public SpaceCleanerConfig Config;
        public Mesh[] DebrisMeshes;
        public Material[] DebrisMaterials;
        public Mesh EarthMesh;
        public Material[] EarthMaterials; // ocean, land, ice
        public Mesh StarMesh;
        public Material StarMaterial;
        public Material Hull;
        public Material HullDark;
        public Material Incinerator;
        public Material TerminalScreen;
        public Material Beacon;

        /// <summary>Creates every asset in memory. Used by PlayMode tests and as a fallback.</summary>
        public static PrototypeAssets CreateRuntime(SpaceCleanerConfig config = null)
        {
            var a = new PrototypeAssets { Config = config != null ? config : SpaceCleanerConfig.CreateDefault() };
            a.DebrisMeshes = new Mesh[ProceduralMeshes.DebrisMeshNames.Length];
            a.DebrisMaterials = new Material[ProceduralMeshes.DebrisMeshNames.Length];
            for (int i = 0; i < a.DebrisMeshes.Length; i++)
            {
                a.DebrisMeshes[i] = ProceduralMeshes.CreateDebris(i);
                a.DebrisMaterials[i] = CreateDebrisMaterial(i);
            }

            a.EarthMesh = ProceduralMeshes.CreateEarth();
            a.EarthMaterials = CreateEarthMaterials();
            a.StarMesh = ProceduralMeshes.CreateStarField();
            a.StarMaterial = CreateStarMaterial();
            a.Hull = CreateHull();
            a.HullDark = CreateHullDark();
            a.Incinerator = CreateIncinerator();
            a.TerminalScreen = CreateTerminalScreen();
            a.Beacon = CreateBeacon();
            return a;
        }

        public static Material CreateDebrisMaterial(int i) => RuntimeMaterials.CreateLit(ProceduralMeshes.DebrisMeshNames[i] + "_Mat", RuntimeMaterials.DebrisColors[i], Color.black, 0.35f);

        public static Material[] CreateEarthMaterials() => new[]
        {
            RuntimeMaterials.CreateLit("Earth_Ocean", new Color(0.1f, 0.32f, 0.72f), new Color(0.01f, 0.03f, 0.08f), 0.6f),
            RuntimeMaterials.CreateLit("Earth_Land", new Color(0.3f, 0.55f, 0.25f), Color.black, 0.15f),
            RuntimeMaterials.CreateLit("Earth_Ice", new Color(0.92f, 0.95f, 1f), Color.black, 0.3f),
        };

        public static Material CreateStarMaterial() => RuntimeMaterials.CreateUnlit("Stars", Color.white);
        public static Material CreateHull() => RuntimeMaterials.CreateLit("Capsule_Hull", new Color(0.86f, 0.86f, 0.82f), Color.black, 0.45f);
        public static Material CreateHullDark() => RuntimeMaterials.CreateLit("Capsule_HullDark", new Color(0.22f, 0.24f, 0.28f), Color.black, 0.3f);
        public static Material CreateIncinerator() => RuntimeMaterials.CreateLit("Incinerator_Glow", new Color(1f, 0.45f, 0.1f), new Color(3f, 1.1f, 0.2f), 0.2f);
        public static Material CreateTerminalScreen() => RuntimeMaterials.CreateLit("Terminal_Screen", new Color(0.2f, 0.9f, 1f), new Color(0.3f, 1.6f, 2f), 0.8f);
        public static Material CreateBeacon() => RuntimeMaterials.CreateLit("Beacon", new Color(1f, 0.2f, 0.15f), new Color(3f, 0.3f, 0.2f), 0.5f);
    }

    /// <summary>
    /// Builds the whole M1 prototype world from code: capsule with oxygen zone, incinerator and
    /// upgrade terminal; Earth and stars; the debris field; the player with camera and flashlight;
    /// HUD and systems. The editor generator calls this in edit mode and saves the result as a
    /// scene; PlayMode tests call it at runtime. One code path means the tests exercise the same
    /// construction the scene uses.
    /// </summary>
    public static class PrototypeWorldBuilder
    {
        public const string RootName = "SpaceCleanerPrototype";
        public const int IgnoreRaycastLayer = 2;

        public static readonly Vector3 SpawnPosition = new Vector3(0f, 0f, -3.6f);
        public static readonly Vector3 EarthPosition = new Vector3(600f, -1200f, -3200f);
        public const float EarthRadius = 1500f;
        public const float StarSphereRadius = 7000f;
        public const float OxygenZoneRadius = 4.5f;

        /// <summary>
        /// Builds the world under a new root object. The root stays inactive while components are
        /// wired, so no Awake runs on half-configured objects; it is activated at the end.
        /// </summary>
        public static GameRoot Build(PrototypeAssets assets, bool applyRenderSettings = true)
        {
            if (assets == null)
            {
                assets = PrototypeAssets.CreateRuntime();
            }

            var root = new GameObject(RootName);
            root.SetActive(false);
            var rootT = root.transform;

            if (applyRenderSettings)
            {
                ApplyRenderSettings();
            }

            // ---- systems
            var systems = Child("Systems", rootT);
            var inputHub = systems.AddComponent<PlayerInputHub>();
            var audioSource = systems.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            var sfx = systems.AddComponent<ProceduralSfx>();
            var gameRoot = systems.AddComponent<GameRoot>();
            var hud = systems.AddComponent<HudView>();
            hud.Setup(gameRoot);

            // ---- environment
            var env = Child("Environment", rootT).transform;
            var sunGo = Child("Sun", env);
            sunGo.transform.rotation = Quaternion.Euler(28f, -35f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.intensity = 1.4f;
            sun.shadows = LightShadows.Soft;

            var stars = MeshObject("StarField", env, assets.StarMesh, assets.StarMaterial);
            stars.transform.localScale = Vector3.one * StarSphereRadius;
            DisableShadows(stars);

            var earth = MeshObject("Earth", env, assets.EarthMesh, null);
            earth.GetComponent<MeshRenderer>().sharedMaterials = assets.EarthMaterials;
            earth.transform.position = EarthPosition;
            earth.transform.rotation = Quaternion.Euler(18f, 0f, -12f);
            earth.transform.localScale = Vector3.one * EarthRadius;
            earth.AddComponent<Spinner>().Setup(new Vector3(0f, 0.6f, 0f));
            DisableShadows(earth);

            // ---- capsule
            var capsule = Child("Capsule", rootT).transform;
            var body = Primitive(PrimitiveType.Cylinder, "Hull", capsule, assets.Hull);
            body.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            body.transform.localScale = new Vector3(3.2f, 2.5f, 3.2f); // radius 1.6 m, length 5 m along X
            Primitive(PrimitiveType.Sphere, "NoseLeft", capsule, assets.Hull, new Vector3(-2.5f, 0f, 0f), Vector3.one * 3.2f);
            Primitive(PrimitiveType.Sphere, "NoseRight", capsule, assets.Hull, new Vector3(2.5f, 0f, 0f), Vector3.one * 3.2f);
            Primitive(PrimitiveType.Cube, "Hatch", capsule, assets.HullDark, new Vector3(0f, 0f, -1.55f), new Vector3(1.1f, 1.5f, 0.2f));
            var antenna = Primitive(PrimitiveType.Cylinder, "Antenna", capsule, assets.HullDark, new Vector3(0.8f, 2.2f, 0f), new Vector3(0.08f, 0.7f, 0.08f));
            antenna.GetComponent<Collider>().enabled = false;

            var beacon = Primitive(PrimitiveType.Sphere, "Beacon", capsule, assets.Beacon, new Vector3(0.8f, 2.95f, 0f), Vector3.one * 0.25f);
            var beaconLight = beacon.AddComponent<Light>();
            beaconLight.type = LightType.Point;
            beaconLight.color = new Color(1f, 0.3f, 0.2f);
            beaconLight.range = 12f;
            beaconLight.intensity = 2f;

            // Incinerator: burn chamber on the left of the hatch.
            var incinerator = Primitive(PrimitiveType.Cube, "Incinerator", capsule, assets.HullDark, new Vector3(-1.55f, -0.1f, -1.85f), new Vector3(1.2f, 1.2f, 0.7f));
            var mouth = Primitive(PrimitiveType.Cube, "IncineratorMouth", incinerator.transform, assets.Incinerator, new Vector3(0f, 0f, -0.52f), new Vector3(0.7f, 0.6f, 0.1f));
            mouth.GetComponent<Collider>().enabled = false;
            var glowGo = Child("IncineratorGlow", incinerator.transform);
            glowGo.transform.localPosition = new Vector3(0f, 0f, -1.2f);
            var glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.5f, 0.15f);
            glow.range = 5f;
            glow.intensity = 1.5f;
            incinerator.AddComponent<IncineratorStation>().Setup(glow);

            // Upgrade terminal on the right of the hatch.
            var terminal = Primitive(PrimitiveType.Cube, "UpgradeTerminal", capsule, assets.HullDark, new Vector3(1.55f, -0.05f, -1.75f), new Vector3(0.9f, 1.1f, 0.35f));
            var screen = Primitive(PrimitiveType.Cube, "Screen", terminal.transform, assets.TerminalScreen, new Vector3(0f, 0.1f, -0.52f), new Vector3(0.8f, 0.6f, 0.05f));
            screen.GetComponent<Collider>().enabled = false;
            terminal.AddComponent<UpgradeTerminal>();

            var zoneGo = Child("OxygenZone", capsule);
            var zone = zoneGo.AddComponent<OxygenZone>();
            zone.Setup(OxygenZoneRadius);

            var spawn = Child("PlayerSpawn", capsule).transform;
            spawn.localPosition = SpawnPosition;
            spawn.localRotation = Quaternion.identity; // facing +Z: the hatch, incinerator and terminal

            // ---- debris
            var fieldGo = Child("DebrisField", rootT);
            var field = fieldGo.AddComponent<DebrisField>();
            field.Setup(assets.DebrisMeshes, assets.DebrisMaterials, assets.Config);

            // ---- player
            var playerGo = Child("Player", rootT);
            playerGo.layer = IgnoreRaycastLayer;
            playerGo.transform.position = SpawnPosition;
            var rb = playerGo.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.mass = 80f;
            var sphere = playerGo.AddComponent<SphereCollider>();
            sphere.radius = 0.45f;

            var head = Child("Head", playerGo.transform);
            head.layer = IgnoreRaycastLayer;
            var cam = head.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.005f, 0.006f, 0.012f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 9000f;
            cam.fieldOfView = 70f;
            head.tag = "MainCamera";
            head.AddComponent<AudioListener>();

            var lampGo = Child("Flashlight", head.transform);
            lampGo.transform.localPosition = new Vector3(0.15f, -0.1f, 0.1f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.range = 30f;
            lamp.spotAngle = 55f;
            lamp.innerSpotAngle = 30f;
            lamp.intensity = 6f;
            lamp.color = new Color(1f, 0.97f, 0.88f);
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;
            var flashlight = lampGo.AddComponent<Flashlight>();
            flashlight.Setup(inputHub, sfx);

            var controller = playerGo.AddComponent<PlayerController>();
            controller.Setup(head.transform, inputHub, assets.Config);
            var interactor = playerGo.AddComponent<PlayerInteractor>();
            interactor.Setup(head.transform, inputHub, gameRoot);

            gameRoot.Setup(assets.Config, controller, inputHub, interactor, flashlight, field, zone, spawn, sfx);

            root.SetActive(true);
            return gameRoot;
        }

        /// <summary>Space look: no skybox, dim blue ambient light, no fog.</summary>
        public static void ApplyRenderSettings()
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.07f, 0.08f, 0.12f);
            RenderSettings.fog = false;
        }

        private static GameObject Child(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = Child(name, parent);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            if (material != null)
            {
                r.sharedMaterial = material;
            }

            return go;
        }

        private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Material material, Vector3 localPos, Vector3 localScale)
        {
            var go = Primitive(type, name, parent, material);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            return go;
        }

        private static void DisableShadows(GameObject go)
        {
            var r = go.GetComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }
}
