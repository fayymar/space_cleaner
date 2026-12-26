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
        public Material CapsuleInterior;
        public Material ShipHull;
        public Material ShipFloor;
        public Material ShipLight;

        // M3: large wrecks and tool effects.
        public Mesh[] WreckBodyMeshes;
        public Material WreckHull;
        public Material WreckGlow;
        public Material CutterBeam;
        public Material MagnetBeam;
        public Material Sparks;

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
            a.CapsuleInterior = CreateCapsuleInterior();
            a.ShipHull = CreateShipHull();
            a.ShipFloor = CreateShipFloor();
            a.ShipLight = CreateShipLight();
            a.WreckBodyMeshes = new Mesh[ProceduralMeshes.WreckBodyMeshNames.Length];
            for (int i = 0; i < a.WreckBodyMeshes.Length; i++)
            {
                a.WreckBodyMeshes[i] = ProceduralMeshes.CreateWreckBody(i);
            }

            a.WreckHull = CreateWreckHull();
            a.WreckGlow = CreateWreckGlow();
            a.CutterBeam = CreateCutterBeam();
            a.MagnetBeam = CreateMagnetBeam();
            a.Sparks = CreateSparks();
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
        public static Material CreateCapsuleInterior() => RuntimeMaterials.CreateLit("Capsule_Interior", new Color(0.62f, 0.6f, 0.55f), Color.black, 0.25f);
        public static Material CreateShipHull() => RuntimeMaterials.CreateLit("Ship_Hull", new Color(0.45f, 0.48f, 0.52f), Color.black, 0.35f);
        public static Material CreateShipFloor() => RuntimeMaterials.CreateLit("Ship_Floor", new Color(0.3f, 0.3f, 0.32f), Color.black, 0.2f);
        public static Material CreateShipLight() => RuntimeMaterials.CreateLit("Ship_Light", new Color(0.9f, 0.95f, 1f), new Color(2.2f, 2.4f, 2.6f), 0.5f);
        public static Material CreateWreckHull() => RuntimeMaterials.CreateLit("Wreck_Hull", new Color(0.7f, 0.68f, 0.62f), Color.black, 0.4f);
        public static Material CreateWreckGlow() => RuntimeMaterials.CreateLit("Wreck_AttachmentGlow", new Color(1f, 0.55f, 0.1f), new Color(4f, 1.6f, 0.25f), 0.6f);
        public static Material CreateCutterBeam() => RuntimeMaterials.CreateUnlit("Tool_CutterBeam", new Color(1f, 0.55f, 0.2f));
        public static Material CreateMagnetBeam() => RuntimeMaterials.CreateUnlit("Tool_MagnetBeam", new Color(0.4f, 0.8f, 1f));
        public static Material CreateSparks() => RuntimeMaterials.CreateUnlit("Tool_Sparks", new Color(1f, 0.85f, 0.45f));
    }

    /// <summary>
    /// Builds the whole prototype world (M4) from code: the enterable capsule (hatch, window, pilot
    /// seat with autopilot console, incinerator, oxygen), the mother ship (airlock corridor and hall
    /// with artificial gravity, air and the upgrade shop), Earth and stars, the debris field and the
    /// large wrecks, the sector streamer of the far sectors, the player with camera, flashlight and tools, HUD and systems. The editor generator calls this in edit
    /// mode and saves the result as a scene; PlayMode tests call it at runtime. One code path means
    /// the tests exercise the same construction the scene uses.
    /// </summary>
    public static class PrototypeWorldBuilder
    {
        public const string RootName = "SpaceCleanerPrototype";
        public const int IgnoreRaycastLayer = 2;

        public static readonly Vector3 EarthPosition = new Vector3(600f, -1200f, -3200f);
        public const float EarthRadius = 1500f;
        public const float StarSphereRadius = 7000f;

        /// <summary>Capsule pose at the debris field (the field is centred on the origin).</summary>
        public static readonly Vector3 FieldDockPosition = Vector3.zero;

        /// <summary>The mother ship is parked ahead of the capsule window, outside the debris field.</summary>
        public static readonly Vector3 ShipPosition = new Vector3(0f, 20f, 400f);

        // ---- capsule cabin, local space (metres). Floor top y = -1.2, ceiling y = 1.4, inside |x| < 1.6, |z| < 3.
        public const float CabinHalfWidth = 1.6f;
        public const float CabinFloorY = -1.2f;
        public const float CabinCeilingY = 1.4f;
        public const float CabinHalfLength = 3f;
        public const float Wall = 0.2f;

        public static readonly Vector3 SpawnLocal = new Vector3(0f, -0.25f, -0.6f);
        public static readonly Vector3 SeatLocal = new Vector3(0f, -0.25f, 1.55f);

        // ---- ship, local space. Floor top y = 0. Corridor: |x| < 1.5, z in [-8, 0]. Hall: |x| < 8, z in [0, 16], height 6.
        public const float CorridorLength = 8f;
        public const float CorridorHalfWidth = 1.5f;
        public const float CorridorHeight = 3f;
        public const float HallHalfWidth = 8f;
        public const float HallLength = 16f;
        public const float HallHeight = 6f;

        /// <summary>
        /// A12: docked capsule in ship space, side-on: the side hatch (capsule +x) faces the corridor end, the
        /// doorway centred on the corridor, floors level, the outer hull face at the corridor's end plane.
        /// </summary>
        public static Vector3 ShipDockLocal => new Vector3(CapsuleHatch.DoorZCenter, -CabinFloorY, -CorridorLength - CapsuleHullOuterX);

        /// <summary>A12: capsule +x (side hatch) → ship +z (towards the hall).</summary>
        public static readonly Quaternion ShipDockRotation = Quaternion.Euler(0f, -90f, 0f);

        /// <summary>Outer face of the capsule's side wall at the doorway (capsule local x); follows the active hull.</summary>
        public static float CapsuleHullOuterX => CapsuleHatch.FrameOuterX;

        /// <summary>Before A12 the capsule docked back hatch first (kept for loading old saves, see GameRoot.PoseNeedsRescue).</summary>
        public static readonly Vector3 LegacyShipDockLocal = new Vector3(0f, -CabinFloorY, -CorridorLength - CabinHalfLength - Wall);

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

            BuildEnvironment(rootT, assets);

            var fieldDock = Child("FieldDock", rootT).transform;
            fieldDock.position = FieldDockPosition;

            var capsule = BuildCapsule(rootT, assets);
            capsule.SetPose(fieldDock.position, fieldDock.rotation);

            var ship = BuildMotherShip(rootT, assets);

            // Art pass: factory models over the prototype shapes (colliders and zones untouched).
            ArtDressing.DressCapsule(capsule.transform);
            ArtDressing.DressShip(ship.transform);

            // ---- debris
            var fieldGo = Child("DebrisField", rootT);
            var field = fieldGo.AddComponent<DebrisField>();
            field.Setup(assets.DebrisMeshes, assets.DebrisMaterials, assets.Config);

            // ---- large wrecks (spawned from the session at start, like the debris)
            var wrecksGo = Child("WreckField", rootT);
            var wrecks = wrecksGo.AddComponent<WreckField>();
            wrecks.Setup(assets.WreckBodyMeshes, assets.WreckHull, assets.WreckGlow, assets.Sparks, field);

            // ---- M4: far sectors, streamed around the player at runtime (nothing of them is saved in the scene)
            var streamerGo = Child("SectorStreamer", rootT);
            var streamer = streamerGo.AddComponent<SectorStreamer>();

            // ---- player
            var controller = BuildPlayerRig(rootT, inputHub, sfx, assets.Config, capsule.SpawnPoint.position, out var head, out var flashlight);
            var playerGo = controller.gameObject;
            var interactor = playerGo.AddComponent<PlayerInteractor>();
            interactor.Setup(head.transform, inputHub, gameRoot);
            var tools = playerGo.AddComponent<ToolController>();
            tools.Setup(head.transform, inputHub, gameRoot, assets.CutterBeam, assets.MagnetBeam, assets.Sparks);

            streamer.Setup(field, head.transform);
            gameRoot.Setup(assets.Config, controller, inputHub, interactor, flashlight, field, capsule, ship, fieldDock, sfx, wrecks, tools, streamer);

            root.SetActive(true);
            return gameRoot;
        }

        /// <summary>
        /// The player body (rigidbody, capsule collider), head camera, audio listener and flashlight with the
        /// movement controller. Shared by the legacy world and the V2 world so both use the same proven rig.
        /// </summary>
        internal static PlayerController BuildPlayerRig(Transform rootT, PlayerInputHub inputHub, ProceduralSfx sfx, SpaceCleanerConfig config,
            Vector3 position, out GameObject head, out Flashlight flashlight)
        {
            var playerGo = Child("Player", rootT);
            playerGo.layer = IgnoreRaycastLayer;
            playerGo.transform.position = position;
            var rb = playerGo.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.mass = 80f;
            var body = playerGo.AddComponent<CapsuleCollider>();
            body.direction = 1;
            body.height = PlayerController.BodyHeight;
            body.radius = PlayerController.BodyRadius;

            head = Child("Head", playerGo.transform);
            head.layer = IgnoreRaycastLayer;
            head.transform.localPosition = new Vector3(0f, PlayerController.EyeOffset, 0f);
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
            flashlight = lampGo.AddComponent<Flashlight>();
            flashlight.Setup(inputHub, sfx);

            var controller = playerGo.AddComponent<PlayerController>();
            controller.Setup(head.transform, inputHub, config);
            return controller;
        }

        /// <summary>Space look: no skybox, dim blue ambient light, no fog.</summary>
        public static void ApplyRenderSettings()
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.07f, 0.08f, 0.12f);
            RenderSettings.fog = false;
        }

        // ------------------------------------------------------------------ environment

        internal static void BuildEnvironment(Transform rootT, PrototypeAssets assets)
        {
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
        }

        // ------------------------------------------------------------------ capsule

        private static CapsuleVessel BuildCapsule(Transform rootT, PrototypeAssets assets)
        {
            var capsuleGo = Child("Capsule", rootT);
            var c = capsuleGo.transform;
            var rb = capsuleGo.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.None;

            float w = CabinHalfWidth, f = CabinFloorY, top = CabinCeilingY, l = CabinHalfLength, t = Wall;
            float outerW = (w + t) * 2f, outerL = (l + t) * 2f, height = top - f, midY = (top + f) * 0.5f;
            var shell = Child("Shell", c).transform;
            Box("Floor", shell, assets.HullDark, new Vector3(0f, f - t * 0.5f, 0f), new Vector3(outerW, t, outerL));
            Box("Ceiling", shell, assets.Hull, new Vector3(0f, top + t * 0.5f, 0f), new Vector3(outerW, t, outerL));
            Box("WallLeft", shell, assets.Hull, new Vector3(-w - t * 0.5f, midY, 0f), new Vector3(t, height, outerL));
            Box("WallRight", shell, assets.Hull, new Vector3(w + t * 0.5f, midY, 0f), new Vector3(t, height, outerL));

            // Front wall with the window (opening |x| < 1.1, y in [-0.3, 1.0]).
            float zFront = l + t * 0.5f;
            const float winHalf = 1.1f, winBottom = -0.3f, winTop = 1f;
            Box("FrontBelowWindow", shell, assets.Hull, new Vector3(0f, (f + winBottom) * 0.5f, zFront), new Vector3(w * 2f, winBottom - f, t));
            Box("FrontAboveWindow", shell, assets.Hull, new Vector3(0f, (winTop + top) * 0.5f, zFront), new Vector3(w * 2f, top - winTop, t));
            float sideW = w - winHalf, sideX = winHalf + sideW * 0.5f, winMidY = (winBottom + winTop) * 0.5f, winH = winTop - winBottom;
            Box("FrontWindowLeft", shell, assets.Hull, new Vector3(-sideX, winMidY, zFront), new Vector3(sideW, winH, t));
            Box("FrontWindowRight", shell, assets.Hull, new Vector3(sideX, winMidY, zFront), new Vector3(sideW, winH, t));
            InvisibleWall("Window", shell, new Vector3(0f, winMidY, zFront), new Vector3(winHalf * 2f, winH, t));

            // Back wall with the hatch (opening |x| < 0.7, y in [floor, 0.8]).
            float zBack = -l - t * 0.5f;
            const float hatchHalf = 0.7f, hatchTop = 0.8f;
            float backSideW = w - hatchHalf, backSideX = hatchHalf + backSideW * 0.5f;
            Box("BackLeft", shell, assets.Hull, new Vector3(-backSideX, midY, zBack), new Vector3(backSideW, height, t));
            Box("BackRight", shell, assets.Hull, new Vector3(backSideX, midY, zBack), new Vector3(backSideW, height, t));
            Box("BackAboveHatch", shell, assets.HullDark, new Vector3(0f, (hatchTop + top) * 0.5f, zBack), new Vector3(hatchHalf * 2f, top - hatchTop, t));

            // Inner lining (visual only), so the cabin is warmer than the white hull.
            var lining = Child("Lining", c).transform;
            Decor("LiningLeft", lining, assets.CapsuleInterior, new Vector3(-w + 0.01f, midY, 0f), new Vector3(0.02f, height, l * 2f));
            Decor("LiningRight", lining, assets.CapsuleInterior, new Vector3(w - 0.01f, midY, 0f), new Vector3(0.02f, height, l * 2f));
            Decor("CeilingLamp", lining, assets.ShipLight, new Vector3(0f, top - 0.02f, 0f), new Vector3(0.6f, 0.03f, 2.4f));

            // Outside details.
            var outside = Child("Exterior", c).transform;
            for (int side = -1; side <= 1; side += 2)
            {
                var engine = Primitive(PrimitiveType.Cylinder, side < 0 ? "ThrusterLeft" : "ThrusterRight", outside, assets.HullDark,
                    new Vector3(side * (w + t + 0.25f), f + 0.4f, -l + 0.6f), new Vector3(0.5f, 0.6f, 0.5f));
                engine.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                RemoveCollider(engine);
            }

            var antenna = Primitive(PrimitiveType.Cylinder, "Antenna", outside, assets.HullDark, new Vector3(0.8f, top + t + 0.35f, -1.5f), new Vector3(0.08f, 0.35f, 0.08f));
            RemoveCollider(antenna);
            var beacon = Primitive(PrimitiveType.Sphere, "Beacon", outside, assets.Beacon, new Vector3(0.8f, top + t + 0.8f, -1.5f), Vector3.one * 0.25f);
            RemoveCollider(beacon);
            var beaconLight = beacon.AddComponent<Light>();
            beaconLight.type = LightType.Point;
            beaconLight.color = new Color(1f, 0.3f, 0.2f);
            beaconLight.range = 12f;
            beaconLight.intensity = 2f;
            // A12: the entrance is the side hatch (CapsuleHatch, built at runtime); the right wall gets the doorway
            // and the old back opening is closed.
            CapsuleHatch.ConvertWalls(c);

            // Cabin light.
            var lampGo = Child("CabinLight", c);
            lampGo.transform.localPosition = new Vector3(0f, top - 0.25f, 0f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.93f, 0.82f);
            lamp.range = 7f;
            lamp.intensity = 1.6f;
            lamp.shadows = LightShadows.None;

            // Pilot seat (visual only, so standing up never overlaps a collider) and console.
            var seatGroup = Child("PilotSeat", c).transform;
            Decor("SeatCushion", seatGroup, assets.HullDark, new Vector3(0f, f + 0.25f, SeatLocal.z), new Vector3(0.8f, 0.5f, 0.7f));
            Decor("SeatBack", seatGroup, assets.HullDark, new Vector3(0f, f + 0.85f, SeatLocal.z - 0.42f), new Vector3(0.8f, 0.9f, 0.14f));
            var seatAnchor = Child("SeatAnchor", seatGroup).transform;
            seatAnchor.localPosition = SeatLocal;

            var console = Box("PilotConsole", c, assets.HullDark, new Vector3(0f, f + 0.5f, l - 0.45f), new Vector3(2.2f, 1f, 0.5f));
            console.AddComponent<PilotConsole>();
            var screen = Decor("ConsoleScreen", c, assets.TerminalScreen, new Vector3(0f, f + 1.03f, l - 0.5f), new Vector3(1.2f, 0.04f, 0.32f));
            screen.transform.localRotation = Quaternion.Euler(-30f, 0f, 0f);

            // Incinerator along the left wall; its mouth (local -Z) faces the cabin centre (+X).
            var incinerator = Box("Incinerator", c, assets.HullDark, new Vector3(-w + 0.3f, f + 0.7f, -1.6f), new Vector3(1.2f, 1.4f, 0.6f));
            incinerator.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            var mouth = Primitive(PrimitiveType.Cube, "IncineratorMouth", incinerator.transform, assets.Incinerator, new Vector3(0f, 0f, -0.52f), new Vector3(0.7f, 0.6f, 0.1f));
            RemoveCollider(mouth);
            var glowGo = Child("IncineratorGlow", incinerator.transform);
            glowGo.transform.localPosition = new Vector3(0f, 0f, -1.2f);
            var glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.5f, 0.15f);
            glow.range = 4f;
            glow.intensity = 1.5f;
            incinerator.AddComponent<IncineratorStation>().Setup(glow);

            var zone = Child("CabinAir", c).AddComponent<OxygenZone>();
            zone.Setup(new Vector3(0f, midY, 0f), new Vector3(w * 2f, height, l * 2f), UiText.CapsuleZoneLabel);

            var spawn = Child("PlayerSpawn", c).transform;
            spawn.localPosition = SpawnLocal;
            spawn.localRotation = Quaternion.identity; // facing the console and the window

            var vessel = capsuleGo.AddComponent<CapsuleVessel>();
            vessel.Setup(seatAnchor, spawn, zone);
            return vessel;
        }

        // ------------------------------------------------------------------ mother ship

        /// <param name="withLegacyShop">V2 installs its own shop terminal on the same console, so the legacy one is left out.</param>
        /// <param name="compact">V2.4.3: the small hall that fits the approved hull (<see cref="ShipLayout"/>).</param>
        internal static MotherShip BuildMotherShip(Transform rootT, PrototypeAssets assets, bool withLegacyShop = true, bool compact = false)
        {
            var shipGo = Child("MotherShip", rootT);
            var s = shipGo.transform;
            s.position = ShipPosition;
            var layout = shipGo.AddComponent<ShipLayout>();
            if (compact)
            {
                layout.SetCompact();
            }

            float t = Wall;

            // Airlock corridor: |x| < 1.5, y in [0, 3], z in [-8, 0]. Its outer end is open; the capsule docks there.
            float cw = CorridorHalfWidth, ch = CorridorHeight, cl = CorridorLength, cz = -cl * 0.5f;
            var corridor = Child("Corridor", s).transform;
            Box("Floor", corridor, assets.ShipFloor, new Vector3(0f, -t * 0.5f, cz), new Vector3(cw * 2f + t * 2f, t, cl));
            Box("Ceiling", corridor, assets.ShipHull, new Vector3(0f, ch + t * 0.5f, cz), new Vector3(cw * 2f + t * 2f, t, cl));
            Box("WallLeft", corridor, assets.ShipHull, new Vector3(-cw - t * 0.5f, ch * 0.5f, cz), new Vector3(t, ch, cl));
            Box("WallRight", corridor, assets.ShipHull, new Vector3(cw + t * 0.5f, ch * 0.5f, cz), new Vector3(t, ch, cl));
            Decor("LightStrip", corridor, assets.ShipLight, new Vector3(0f, ch - 0.02f, cz), new Vector3(0.3f, 0.03f, cl - 1f));
            Decor("DockRing", corridor, assets.Beacon, new Vector3(0f, ch + t + 0.05f, -cl + 0.1f), new Vector3(cw * 2f + 0.6f, 0.1f, 0.2f));
            PointLight("CorridorLight", corridor, new Vector3(0f, ch - 0.4f, cz), 7f, 1.4f);
            var corridorVolume = Child("CorridorVolume", corridor);
            corridorVolume.AddComponent<OxygenZone>().Setup(new Vector3(0f, ch * 0.5f, cz), new Vector3(cw * 2f, ch, cl), UiText.ShipZoneLabel);
            corridorVolume.AddComponent<GravityZone>().SetBox(new Vector3(0f, ch * 0.5f, cz), new Vector3(cw * 2f, ch, cl));

            // Hall: |x| < 8, y in [0, 6], z in [0, 16] (the compact one: 3.5, 5, 9).
            float hw = layout.HalfWidth, hh = layout.Height, hl = layout.Length, hz = hl * 0.5f;
            var hall = Child("Hall", s).transform;
            Box("Floor", hall, assets.ShipFloor, new Vector3(0f, -t * 0.5f, hz), new Vector3(hw * 2f + t * 2f, t, hl + t * 2f));
            Box("Ceiling", hall, assets.ShipHull, new Vector3(0f, hh + t * 0.5f, hz), new Vector3(hw * 2f + t * 2f, t, hl + t * 2f));
            Box("WallLeft", hall, assets.ShipHull, new Vector3(-hw - t * 0.5f, hh * 0.5f, hz), new Vector3(t, hh, hl + t * 2f));
            Box("WallRight", hall, assets.ShipHull, new Vector3(hw + t * 0.5f, hh * 0.5f, hz), new Vector3(t, hh, hl + t * 2f));
            Box("WallFront", hall, assets.ShipHull, new Vector3(0f, hh * 0.5f, hl + t * 0.5f), new Vector3(hw * 2f, hh, t));

            // Back wall faces the debris field and Earth: the corridor opening in the middle and two big windows.
            float bz = -t * 0.5f;
            const float winInner = 2.5f, winOuter = 7f, winBottom = 1.2f, winTop = 4.5f;
            for (int side = -1; side <= 1 && !compact; side += 2)
            {
                string n = side < 0 ? "Left" : "Right";
                Box("BackEdge" + n, hall, assets.ShipHull, new Vector3(side * (winOuter + hw) * 0.5f, hh * 0.5f, bz), new Vector3(hw - winOuter, hh, t));
                Box("BackBelowWindow" + n, hall, assets.ShipHull, new Vector3(side * (winInner + winOuter) * 0.5f, winBottom * 0.5f, bz), new Vector3(winOuter - winInner, winBottom, t));
                Box("BackAboveWindow" + n, hall, assets.ShipHull, new Vector3(side * (winInner + winOuter) * 0.5f, (winTop + hh) * 0.5f, bz), new Vector3(winOuter - winInner, hh - winTop, t));
                Box("BackPillar" + n, hall, assets.ShipHull, new Vector3(side * (cw + winInner) * 0.5f, hh * 0.5f, bz), new Vector3(winInner - cw, hh, t));
                InvisibleWall("Window" + n, hall, new Vector3(side * (winInner + winOuter) * 0.5f, (winBottom + winTop) * 0.5f, bz), new Vector3(winOuter - winInner, winTop - winBottom, t));
                Decor("WindowSill" + n, hall, assets.Beacon, new Vector3(side * (winInner + winOuter) * 0.5f, winBottom + 0.03f, bz + 0.12f), new Vector3(winOuter - winInner, 0.05f, 0.05f));
            }

            if (compact)
            {
                CompactBackWall(hall, assets, hw, hh, bz);
            }
            else
            {
                Box("BackAboveCorridor", hall, assets.ShipHull, new Vector3(0f, (ch + hh) * 0.5f, bz), new Vector3(cw * 2f, hh - ch, t));
            }

            for (int i = 0; i < 4; i++)
            {
                float x = (i % 2 == 0 ? -0.5f : 0.5f) * hw;
                float z = (i < 2 ? 0.25f : 0.75f) * hl;
                Decor("CeilingPanel" + i, hall, assets.ShipLight, new Vector3(x, hh - 0.02f, z), new Vector3(0.3f * hw, 0.03f, 0.3f * hw));
                PointLight("HallLight" + i, hall, new Vector3(x, hh - 0.6f, z), 12f, 1.8f);
            }

            // Crates to walk around and jump on.
            if (!compact)
            {
                Box("Crate1", hall, assets.HullDark, new Vector3(-6.2f, 0.5f, 13.5f), new Vector3(1.2f, 1f, 1.2f));
                Box("Crate2", hall, assets.HullDark, new Vector3(-6.2f, 0.35f, 11.9f), new Vector3(1f, 0.7f, 1f));
                Box("Crate3", hall, assets.HullDark, new Vector3(6f, 0.4f, 3f), new Vector3(1.4f, 0.8f, 1.4f));
            }

            // Upgrade shop at the far wall, facing the corridor.
            var shopGo = Box("ShopTerminal", hall, assets.HullDark, new Vector3(0f, 1.1f, hl - 0.35f), new Vector3(2.2f, 2.2f, 0.5f));
            var shop = withLegacyShop ? shopGo.AddComponent<ShopTerminal>() : null;
            Decor("ShopScreen", hall, assets.TerminalScreen, new Vector3(0f, 1.45f, hl - 0.62f), new Vector3(1.7f, 1f, 0.04f));
            Decor("ShopSign", hall, assets.ShipLight, new Vector3(0f, 2.6f, hl - 0.05f), new Vector3(3.2f, 0.25f, 0.04f));

            var hallVolume = Child("HallVolume", hall);
            hallVolume.AddComponent<OxygenZone>().Setup(new Vector3(0f, hh * 0.5f, hz), new Vector3(hw * 2f, hh, hl), UiText.ShipZoneLabel);
            hallVolume.AddComponent<GravityZone>().SetBox(new Vector3(0f, hh * 0.5f, hz), new Vector3(hw * 2f, hh, hl));

            // Exterior hull, engines and running lights (visible from the debris field).
            var outside = Child("Exterior", s).transform;
            Box("HullTop", outside, assets.ShipHull, new Vector3(0f, hh + t + 1.3f, hz + 2f), new Vector3(20f, 2.6f, 22f));
            Box("HullBottom", outside, assets.ShipHull, new Vector3(0f, -t - 1.3f, hz + 2f), new Vector3(20f, 2.6f, 22f));
            for (int side = -1; side <= 1; side += 2)
            {
                string n = side < 0 ? "Left" : "Right";
                Box("Pod" + n, outside, assets.ShipHull, new Vector3(side * 12.5f, hh * 0.5f, hz + 1f), new Vector3(7f, 9f, 26f));
                Decor("RunningLight" + n, outside, assets.Beacon, new Vector3(side * 16.05f, hh * 0.5f, -3f), new Vector3(0.1f, 0.6f, 0.6f));
                var engine = Primitive(PrimitiveType.Cylinder, "Engine" + n, outside, assets.HullDark, new Vector3(side * 5f, hh * 0.5f, hl + t + 6f), new Vector3(4f, 3f, 4f));
                engine.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                RemoveCollider(engine);
                Decor("EngineGlow" + n, outside, assets.ShipLight, new Vector3(side * 5f, hh * 0.5f, hl + t + 9.05f), new Vector3(3f, 3f, 0.05f));
            }

            Box("EngineBlock", outside, assets.ShipHull, new Vector3(0f, hh * 0.5f, hl + t + 2.5f), new Vector3(16f, 8f, 5f));
            var beaconGo = Decor("TopBeacon", outside, assets.Beacon, new Vector3(0f, hh + t + 3f, 1f), Vector3.one * 0.6f);
            var beaconLight = beaconGo.AddComponent<Light>();
            beaconLight.type = LightType.Point;
            beaconLight.color = new Color(1f, 0.35f, 0.25f);
            beaconLight.range = 40f;
            beaconLight.intensity = 3f;

            var dock = Child("CapsuleDock", s).transform;
            dock.localPosition = ShipDockLocal;
            dock.localRotation = ShipDockRotation; // A12: side hatch to the corridor

            var hallCenter = Child("HallCenter", s).transform;
            hallCenter.localPosition = new Vector3(0f, 1f, hz);

            var ship = shipGo.AddComponent<MotherShip>();
            ship.Setup(dock, hallCenter, shop);
            return ship;
        }

        /// <summary>The compact hall's airlock wall: solid beside and above the corridor, one window above it.</summary>
        private static void CompactBackWall(Transform hall, PrototypeAssets assets, float hw, float hh, float bz)
        {
            const float cw = CorridorHalfWidth, ch = CorridorHeight, w = ShipLayout.WindowHalfWidth, y0 = ShipLayout.WindowBottom, y1 = ShipLayout.WindowTop;
            for (int side = -1; side <= 1; side += 2)
            {
                string n = side < 0 ? "Left" : "Right";
                Box("BackPillar" + n, hall, assets.ShipHull, new Vector3(side * (cw + hw) * 0.5f, y0 * 0.5f, bz), new Vector3(hw - cw, y0, Wall));
                Box("BackEdge" + n, hall, assets.ShipHull, new Vector3(side * (w + hw) * 0.5f, (y0 + hh) * 0.5f, bz), new Vector3(hw - w, hh - y0, Wall));
            }

            Box("BackAboveCorridor", hall, assets.ShipHull, new Vector3(0f, (ch + y0) * 0.5f, bz), new Vector3(cw * 2f, y0 - ch, Wall));
            Box("BackAboveWindow", hall, assets.ShipHull, new Vector3(0f, (y1 + hh) * 0.5f, bz), new Vector3(w * 2f, hh - y1, Wall));
            InvisibleWall("Window", hall, new Vector3(0f, (y0 + y1) * 0.5f, bz), new Vector3(w * 2f, y1 - y0, Wall));
            Decor("WindowSill", hall, assets.Beacon, new Vector3(0f, y0 + 0.03f, bz + 0.12f), new Vector3(w * 2f, 0.05f, 0.05f));
        }

        // ------------------------------------------------------------------ helpers

        internal static GameObject Child(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        internal static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material material)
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

        internal static GameObject Primitive(PrimitiveType type, string name, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        internal static GameObject Primitive(PrimitiveType type, string name, Transform parent, Material material, Vector3 localPos, Vector3 localScale)
        {
            var go = Primitive(type, name, parent, material);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            return go;
        }

        /// <summary>Solid cube: renderer and box collider.</summary>
        internal static GameObject Box(string name, Transform parent, Material material, Vector3 localPos, Vector3 size)
            => Primitive(PrimitiveType.Cube, name, parent, material, localPos, size);

        /// <summary>Visual-only cube (no collider).</summary>
        internal static GameObject Decor(string name, Transform parent, Material material, Vector3 localPos, Vector3 size)
        {
            var go = Box(name, parent, material, localPos, size);
            RemoveCollider(go);
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Collider without a renderer: window glass.</summary>
        internal static GameObject InvisibleWall(string name, Transform parent, Vector3 localPos, Vector3 size)
        {
            var go = Child(name, parent);
            go.transform.localPosition = localPos;
            go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        internal static void PointLight(string name, Transform parent, Vector3 localPos, float range, float intensity)
        {
            var go = Child(name, parent);
            go.transform.localPosition = localPos;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.92f, 0.96f, 1f);
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }

        internal static void RemoveCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col != null)
            {
                Object.DestroyImmediate(col);
            }
        }

        internal static void DisableShadows(GameObject go)
        {
            var r = go.GetComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }
}
