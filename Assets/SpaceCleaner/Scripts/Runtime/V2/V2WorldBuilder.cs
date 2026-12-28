using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Builds the V2 world from code (one path for the scene at runtime and for PlayMode tests):
    /// V2.2: the unchanged mother ship hull IN THE CENTRE of the junkyard (no capsule, no docking, no sector map), the airlock
    /// corridor open to space, the external furnace module beside the airlock, the shop terminal in the hall, the junk field
    /// view around the ship, the player rig with the V1 suit gloves (ToolViewModel), the approved V1 HUD
    /// (V2HudCanvas), storage containers, drones and the return-home cutscene engines. Legacy GameRoot/GameSession are not created.
    /// </summary>
    public static class V2WorldBuilder
    {
        /// <summary>Same root name as the legacy prototype: the shared environment art (sky, Earth, lighting) looks objects up under it.</summary>
        public const string RootName = PrototypeWorldBuilder.RootName;

        /// <summary>Ship-local position of the furnace module (outside the hull, right of the airlock, intake towards the field).</summary>
        /// V2.1: moved beside the right-hand hull pod so it no longer blocks the hall's panoramic window.
        public static readonly Vector3 FurnaceLocal = new Vector3(11f, 1.8f, -5.8f);

        /// <summary>Ship-local spawn point in the hall, facing the corridor and the field.</summary>
        public static readonly Vector3 SpawnLocal = new Vector3(0f, 1.0f, 5f);

        /// <summary>The middle of the hall along the ship.</summary>
        public const float HallMidZ = ShipLayout.CompactLength * 0.5f;

        public static V2Root Build(PrototypeAssets assets, bool applyRenderSettings = true)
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
                PrototypeWorldBuilder.ApplyRenderSettings();
            }

            var systems = PrototypeWorldBuilder.Child("Systems", rootT);
            var inputHub = systems.AddComponent<PlayerInputHub>();
            var audio = systems.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            var sfx = systems.AddComponent<ProceduralSfx>();

            PrototypeWorldBuilder.BuildEnvironment(rootT, assets);

            var ship = PrototypeWorldBuilder.BuildMotherShip(rootT, assets, withLegacyShop: false, compact: true);
            ship.transform.position = V2Space.ShipPosition;
            var shipT = ship.transform;
            var shopGo = shipT.Find("Hall/ShopTerminal");
            if (shopGo != null)
            {
                shopGo.gameObject.AddComponent<V2ShopTerminal>();
            }

            // The capsule dock is unused in V2: the airlock opens straight into space.
            var dock = shipT.Find("CapsuleDock");
            if (dock != null)
            {
                Object.DestroyImmediate(dock.gameObject);
            }

            ArtDressing.DressShip(shipT);
            V23ShipArt.AdaptInterior(shipT);
            V24HallArt.Apply(shipT, assets);
            BuildAirlockMarkers(shipT, assets);
            V24AirlockDoor.Create(shipT, assets.HullDark);
            V24InnerDoor.Create(shipT);
            var furnace = BuildFurnace(shipT, assets);
            var hullEntry = ArtDressing.ExternalEntry("ship:exterior");
            bool v23Hull = hullEntry != null && hullEntry.label != null && hullEntry.label.StartsWith("Ship_Hull_V23", System.StringComparison.Ordinal);
            var engines = BuildEngines(shipT, assets, v23Hull, out var engineLights, out var engineGlows);

            var spawn = PrototypeWorldBuilder.Child("V2Spawn", shipT).transform;
            spawn.localPosition = SpawnLocal;
            spawn.localRotation = Quaternion.Euler(0f, 180f, 0f);

            // ---- junk field view (art provider = the existing debris model library)
            var fieldGo = PrototypeWorldBuilder.Child("V2Field", rootT);
            var art = fieldGo.AddComponent<DebrisField>();
            art.Setup(assets.DebrisMeshes, assets.DebrisMaterials, assets.Config);
            var view = fieldGo.AddComponent<V2FieldView>();
            view.Setup(art);

            var player = PrototypeWorldBuilder.BuildPlayerRig(rootT, inputHub, sfx, assets.Config, spawn.position, out var head, out var flashlight);

            var cutscene = systems.AddComponent<V2Cutscene>();
            cutscene.Setup(shipT, engines, engineLights, engineGlows);
            cutscene.NoseForward = v23Hull;
            var v2 = systems.AddComponent<V2Root>();
            v2.Setup(assets.Config, player, inputHub, sfx, flashlight, view, furnace, spawn, cutscene);
            PrototypeWorldBuilder.Child("V2Containers", rootT).AddComponent<V2ContainerView>();
            V24HallScreens.Create(shipT, v2);
            var hud = systems.AddComponent<V2Hud>();
            hud.Setup(v2);
            V2HudCanvas.Create(v2, systems.transform);
            if (V2DevAccess.Allowed)
            {
                systems.AddComponent<V2DevMenu>().Setup(v2);
            }

            // the V1 first-person suit gloves and tool models of V1 (same rig, materials, poses and camera placement)
            var hands = ToolViewModel.Create(head.transform, new V2ViewModelHost(v2));

            root.SetActive(true);

            // Shared presentation helpers of the existing game (they work without the legacy GameRoot):
            // sky, Earth, lighting profile and dust; graphics quality presets; music; footsteps and room acoustics.
            var env = PrototypeWorldBuilder.Child("EnvironmentArt", systems.transform).AddComponent<EnvironmentArt>();
            env.Bind(null);
            env.gameObject.AddComponent<V2ProbeRefresh>().Setup(env);
            ArtFx.Create(systems.transform, null); // V1 pooled particle effects (pickup motes, rings, flashes, incineration)
            V2ToolFx.Create(systems.transform, v2, hands); // the five tool effects
            var graphics = PrototypeWorldBuilder.Child("GraphicsPresets", systems.transform).AddComponent<GraphicsPresets>();
            graphics.Bind(null);
            var music = PrototypeWorldBuilder.Child("AmbientMusic", systems.transform).AddComponent<AmbientMusic>();
            music.SetVolume(GameSettings.MusicVolume);
            music.Bind(null);
            v2.SetMusic(music);
            var look = PrototypeWorldBuilder.Child("Look", systems.transform).AddComponent<LookController>(); // switchable graphics pass, after every light and the presets' pipeline copy
            look.Notify = text => v2.Messages.Post(text, false, 3f);
            look.Setup(env, shipT);
            PrototypeWorldBuilder.Child("V2Drones", rootT).AddComponent<V2DroneView>();
            Footsteps.Install(player, sfx);
            RoomAcoustics.Install(null, shipT);
            return v2;
        }

        private static void BuildAirlockMarkers(Transform ship, PrototypeAssets assets)
        {
            float cw = PrototypeWorldBuilder.CorridorHalfWidth, ch = PrototypeWorldBuilder.CorridorHeight, cl = PrototypeWorldBuilder.CorridorLength;
            var g = PrototypeWorldBuilder.Child("V2Airlock", ship).transform;
            for (int side = -1; side <= 1; side += 2)
            {
                PrototypeWorldBuilder.Decor(side < 0 ? "EdgeLeft" : "EdgeRight", g, assets.TerminalScreen, new Vector3(side * (cw - 0.05f), ch * 0.5f, -cl + 0.15f), new Vector3(0.08f, ch - 0.2f, 0.08f));
            }

            PrototypeWorldBuilder.Decor("EdgeFloor", g, assets.TerminalScreen, new Vector3(0f, 0.03f, -cl + 0.15f), new Vector3(cw * 2f - 0.2f, 0.04f, 0.08f));
            PrototypeWorldBuilder.PointLight("AirlockLight", g, new Vector3(0f, ch - 0.5f, -cl + 0.6f), 9f, 1.6f);
        }

        private static V2FurnaceIntake BuildFurnace(Transform ship, PrototypeAssets assets)
        {
            var f = PrototypeWorldBuilder.Child("V2Furnace", ship).transform;
            f.localPosition = FurnaceLocal;
            // Flush against the hull's bow face beside the airlock tube, the intake facing the field.
            var body = PrototypeWorldBuilder.Box("Body", f, assets.HullDark, Vector3.zero, new Vector3(4f, 4f, 3.2f));
            PrototypeWorldBuilder.Decor("Collar", f, assets.ShipHull, new Vector3(0f, 0f, -1.65f), new Vector3(3.3f, 3.3f, 0.2f));
            var mouth = PrototypeWorldBuilder.Decor("Mouth", f, V2FurnaceIntake.CreateMouthMaterial(), new Vector3(0f, 0f, -1.77f), new Vector3(2.3f, 2.3f, 0.05f));
            PrototypeWorldBuilder.Decor("Sign", f, assets.Beacon, new Vector3(0f, 2.3f, -1.5f), new Vector3(3f, 0.25f, 0.06f));
            for (int side = -1; side <= 1; side += 2)
            {
                PrototypeWorldBuilder.Decor(side < 0 ? "PipeLeft" : "PipeRight", f, assets.ShipHull, new Vector3(side * 2.25f, -1.2f, 0.4f), new Vector3(0.5f, 0.5f, 2.6f));
            }

            // V2.1 visual: the industrial recycler from the existing art library around the intake (the box keeps the collider),
            // its ring framing the glowing mouth; a procedural fallback stays when the library lacks the model.
            var art = ArtLibrary.Active;
            var v23 = ExternalArtOverlay.ActiveExtra(V23ShipArt.FurnaceRole);
            if (v23 != null)
            {
                // V2.3 (owner): the approved ready-made furnace (SCIFI GENERATOR, LordCinn, CC BY 4.0) with its own PBR set:
                // 8 m long, the round intake ring facing the field around the glowing mouth. The gameplay box becomes its
                // collider (the same front face, so the intake point and the furnace zone do not move).
                V23ShipArt.Model(f, v23, "Model_v23_furnace", Vector3.zero, Quaternion.identity, 0.12f);
                foreach (string part in new[] { "Collar", "Sign", "PipeLeft", "PipeRight" })
                {
                    var t = f.Find(part);
                    if (t != null)
                    {
                        t.gameObject.SetActive(false);
                    }
                }

                body.GetComponent<Renderer>().enabled = false;

                // the glowing maw becomes a disc inside the generator's intake ring (it pulses on every delivery, as before)
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                mouth.GetComponent<MeshFilter>().sharedMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                V23ShipArt.SafeDestroy(tmp);
                mouth.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                mouth.transform.localScale = new Vector3(2.5f, 0.02f, 2.5f);
                mouth.transform.localPosition = new Vector3(0f, 0f, -1.79f);
                var box = body.GetComponent<BoxCollider>();
                if (box != null)
                {
                    // body box size (4, 4, 3.2) is scaled into the transform: the collider grows backwards to cover the model
                    var s = body.transform.localScale;
                    box.center = new Vector3(0f, 0f, 2.4f / Mathf.Max(0.01f, s.z));
                    box.size = new Vector3(4.3f / Mathf.Max(0.01f, s.x), 4f / Mathf.Max(0.01f, s.y), 8f / Mathf.Max(0.01f, s.z));
                }

                V24Recycler.Create(f, mouth.GetComponent<Renderer>());
            }
            // the processing chamber sits on top of the intake block, the ring frames the glowing mouth
            else if (FitModel(art, "station:recycler", f, new Vector3(0f, 3.4f, 0.6f), 3.8f, Quaternion.identity) != null)
            {
                FitModel(art, "station:recycler_ring", f, new Vector3(0f, 0f, -1.78f), 3.0f, Quaternion.identity);
            }

            var glowGo = PrototypeWorldBuilder.Child("Glow", f);
            glowGo.transform.localPosition = new Vector3(0f, 0f, -2.8f);
            var glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(0.35f, 0.75f, 1f);
            glow.range = 9f;
            glow.intensity = 0.35f;
            glow.shadows = LightShadows.None;
            var sparks = BuildSparks(f, new Vector3(0f, 0f, -1.9f));
            var intake = body.AddComponent<V2FurnaceIntake>();
            intake.Setup(glow, mouth.GetComponent<Renderer>(), sparks);
            // the delivery point in front of the mouth (outside the body: the line of sight to it is never blocked by the furnace itself)
            var point = PrototypeWorldBuilder.Child("Intake", f).transform;
            point.localPosition = new Vector3(0f, 0f, -2.6f);
            intake.SetIntake(point);
            BuildFuelTank(ship, assets);
            return intake;
        }

        /// <summary>Places a library model under <paramref name="parent"/>, scaled so its longest side is <paramref name="size"/> metres. Null when absent.</summary>
        private static GameObject FitModel(ArtLibrary art, string role, Transform parent, Vector3 localPos, float size, Quaternion localRot)
        {
            var mesh = art != null && art.Find(role) != null ? art.VariantMesh(role, 0, 0) : null;
            if (mesh == null)
            {
                return null;
            }

            var go = new GameObject("Model_" + role.Replace(':', '_'));
            go.transform.SetParent(parent, false);
            float longest = Mathf.Max(0.01f, Mathf.Max(mesh.bounds.size.x, Mathf.Max(mesh.bounds.size.y, mesh.bounds.size.z)));
            float k = size / longest;
            go.transform.localRotation = localRot;
            go.transform.localScale = Vector3.one * k;
            go.transform.localPosition = localPos - localRot * (mesh.bounds.center * k);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = art.MaterialsFor(mesh);
            return go;
        }

        /// <summary>FX-01 A, the blue molecular breakdown at the recycler mouth: purely visual, emitted once per delivery burst (never per piece).</summary>
        private static ParticleSystem BuildSparks(Transform parent, Vector3 localPos)
        {
            var go = PrototypeWorldBuilder.Child("Sparks", parent);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(180f, 0f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.6f, 0.9f, 1f), new Color(0.2f, 0.55f, 1f));
            main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.8f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.material = RuntimeMaterials.CreateLit("V2Sparks_Mat", new Color(0.45f, 0.8f, 1f), new Color(0.6f, 2.2f, 4f), 0f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        /// <summary>
        /// The return-trip fuel tank on the hull beside the furnace: a library-free procedural tank with a glowing gauge strip whose
        /// length follows the tank fill (presentation of V2FuelTank; the tank itself is not upgradable).
        /// </summary>
        private static void BuildFuelTank(Transform ship, PrototypeAssets assets)
        {
            var g = PrototypeWorldBuilder.Child("V2FuelTank", ship).transform;
            g.localPosition = FurnaceLocal + new Vector3(4.4f, 0.2f, 1.2f);
            var body = new GameObject("Body");
            body.transform.SetParent(g, false);
            var tankMesh = ProceduralMeshes.CreateFuelTankBody();
            var tb = tankMesh.bounds;
            float tk = 3.4f / Mathf.Max(0.01f, Mathf.Max(tb.size.x, Mathf.Max(tb.size.y, tb.size.z))); // a 3.4 m tank standing upright
            body.transform.localScale = Vector3.one * tk;
            body.transform.localPosition = -tb.center * tk;
            body.AddComponent<MeshFilter>().sharedMesh = tankMesh;
            body.AddComponent<MeshRenderer>().sharedMaterial = assets.ShipHull;
            // gauge strip across the front of the tank (towards the field), filling left to right
            var gauge = PrototypeWorldBuilder.Decor("Gauge", g, assets.Incinerator, new Vector3(0f, 0f, -1.1f), new Vector3(1.8f, 0.2f, 0.05f));
            PrototypeWorldBuilder.Decor("GaugeFrame", g, assets.HullDark, new Vector3(0f, 0f, -1.08f), new Vector3(2.0f, 0.34f, 0.04f));
            g.gameObject.AddComponent<V2FuelGauge>().Setup(gauge.transform, 1.8f);
        }

        /// <summary>Engine nozzles at the stern (dark until the return-home cutscene lights them).</summary>
        private static Transform BuildEngines(Transform ship, PrototypeAssets assets, bool v23Hull, out Light[] lights, out Renderer[] glows)
        {
            var g = PrototypeWorldBuilder.Child("V2Engines", ship).transform;
            var lightList = new List<Light>();
            var glowList = new List<Renderer>();
            if (v23Hull)
            {
                // V2.3: the approved hull has its own drive section; only the ignition glow and light are added, on the
                // cargo-door end (the ship flies nose first in the cutscene), clear of the airlock corridor
                for (int i = 0; i < 4; i++)
                {
                    float x = i % 2 == 0 ? -5.6f : 5.6f;
                    float y = i < 2 ? 0.8f : 5.2f;
                    var disc = PrototypeWorldBuilder.Primitive(PrimitiveType.Cylinder, "Glow" + i, g, assets.TerminalScreen, new Vector3(x, y, -0.7f), new Vector3(2.2f, 0.05f, 2.2f));
                    disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    PrototypeWorldBuilder.RemoveCollider(disc);
                    glowList.Add(disc.GetComponent<Renderer>());
                    var lg = PrototypeWorldBuilder.Child("Light" + i, g);
                    lg.transform.localPosition = new Vector3(x, y, -3f);
                    var l = lg.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.color = new Color(0.55f, 0.8f, 1f);
                    l.range = 30f;
                    l.intensity = 0f;
                    l.shadows = LightShadows.None;
                    lightList.Add(l);
                }

                lights = lightList.ToArray();
                glows = glowList.ToArray();
                return g;
            }

            var bell = NozzleMesh();
            var housing = ProceduralMeshes.CreateEngineBlock();
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -4.5f : 4.5f;
                float y = i < 2 ? 2f : 6.5f;
                // V2.1 visual: an engine block on the hull and a real bell nozzle (lathe profile) instead of a plain cylinder
                var block = new GameObject("Housing" + i);
                block.transform.SetParent(g, false);
                block.transform.localPosition = new Vector3(x, y, 19.6f);
                block.transform.localScale = new Vector3(2.6f, 2.6f, 2.2f);
                block.AddComponent<MeshFilter>().sharedMesh = housing;
                block.AddComponent<MeshRenderer>().sharedMaterial = assets.ShipHull;
                var nozzle = new GameObject("Nozzle" + i);
                nozzle.transform.SetParent(g, false);
                nozzle.transform.localPosition = new Vector3(x, y, 20.4f);
                nozzle.transform.localScale = Vector3.one * 1.1f;
                nozzle.AddComponent<MeshFilter>().sharedMesh = bell;
                nozzle.AddComponent<MeshRenderer>().sharedMaterial = assets.HullDark;
                var disc = PrototypeWorldBuilder.Primitive(PrimitiveType.Cylinder, "Glow" + i, g, assets.TerminalScreen, new Vector3(x, y, 22.65f), new Vector3(2.4f, 0.05f, 2.4f));
                disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                PrototypeWorldBuilder.RemoveCollider(disc);
                glowList.Add(disc.GetComponent<Renderer>());
                var lg = PrototypeWorldBuilder.Child("Light" + i, g);
                lg.transform.localPosition = new Vector3(x, y, 24f);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(0.55f, 0.8f, 1f);
                l.range = 30f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                lightList.Add(l);
            }

            lights = lightList.ToArray();
            glows = glowList.ToArray();
            return g;
        }

        /// <summary>A rocket bell nozzle along +Z (throat at z = 0, exit at z = 2.2), double-sided so the inside reads too.</summary>
        private static Mesh NozzleMesh()
        {
            const int seg = 32, rings = 10;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings;
                float radius = Mathf.Lerp(0.45f, 1.15f, Mathf.Pow(t, 0.6f)); // bell: fast opening near the throat
                float z = t * 2.2f;
                for (int s = 0; s <= seg; s++)
                {
                    float a = s / (float)seg * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, z));
                }
            }

            // a second copy of the vertices for the inside, so each side gets its own normals
            int half = verts.Count;
            verts.AddRange(verts.ToArray());
            int row = seg + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < seg; s++)
                {
                    int a = r * row + s, b = a + row, c = a + 1, d = b + 1;
                    tris.AddRange(new[] { a, c, b, c, d, b }); // outside
                    tris.AddRange(new[] { half + a, half + b, half + c, half + c, half + b, half + d }); // inside
                }
            }

            var m = new Mesh { name = "V2_Nozzle" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
