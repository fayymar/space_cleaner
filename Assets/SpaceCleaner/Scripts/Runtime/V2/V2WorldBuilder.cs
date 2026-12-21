using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Builds the V2 world from code (one path for the scene at runtime and for PlayMode tests):
    /// the unchanged mother ship hull at the edge of the junkyard (no capsule, no docking, no sector map), the airlock
    /// corridor open to space, the external furnace module beside the airlock, the shop terminal in the hall, the junk
    /// field view, the player rig, HUD and the return-home cutscene engines. Legacy GameRoot/GameSession are not created.
    /// </summary>
    public static class V2WorldBuilder
    {
        /// <summary>Same root name as the legacy prototype: the shared environment art (sky, Earth, lighting) looks objects up under it.</summary>
        public const string RootName = PrototypeWorldBuilder.RootName;

        /// <summary>Ship-local position of the furnace module (outside the hull, right of the airlock, intake towards the field).</summary>
        /// V2.1: moved beside the right-hand hull pod so it no longer blocks the hall's panoramic window.
        public static readonly Vector3 FurnaceLocal = new Vector3(11f, 1.8f, -5.8f);

        /// <summary>Ship-local spawn point in the hall, facing the corridor and the field.</summary>
        public static readonly Vector3 SpawnLocal = new Vector3(0f, 1.0f, 9f);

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

            var ship = PrototypeWorldBuilder.BuildMotherShip(rootT, assets, withLegacyShop: false);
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
            BuildAirlockMarkers(shipT, assets);
            var furnace = BuildFurnace(shipT, assets);
            var engines = BuildEngines(shipT, assets, out var engineLights, out var engineGlows);

            var spawn = PrototypeWorldBuilder.Child("V2Spawn", shipT).transform;
            spawn.localPosition = SpawnLocal;
            spawn.localRotation = Quaternion.Euler(0f, 180f, 0f);

            // ---- junk field view (art provider = the existing debris model library)
            var fieldGo = PrototypeWorldBuilder.Child("V2Field", rootT);
            var art = fieldGo.AddComponent<DebrisField>();
            art.Setup(assets.DebrisMeshes, assets.DebrisMaterials, assets.Config);
            var view = fieldGo.AddComponent<V2FieldView>();
            view.Setup(art);

            var player = PrototypeWorldBuilder.BuildPlayerRig(rootT, inputHub, sfx, assets.Config, spawn.position, out _, out var flashlight);

            var cutscene = systems.AddComponent<V2Cutscene>();
            cutscene.Setup(shipT, engines, engineLights, engineGlows);
            var v2 = systems.AddComponent<V2Root>();
            v2.Setup(assets.Config, player, inputHub, sfx, flashlight, view, furnace, spawn, cutscene);
            v2.SetContainer(BuildContainer(rootT, shipT, assets));
            var hud = systems.AddComponent<V2Hud>();
            hud.Setup(v2);

            root.SetActive(true);

            // Shared presentation helpers of the existing game (they work without the legacy GameRoot):
            // sky, Earth, lighting profile and dust; graphics quality presets; music; footsteps and room acoustics.
            var env = PrototypeWorldBuilder.Child("EnvironmentArt", systems.transform).AddComponent<EnvironmentArt>();
            env.Bind(null);
            env.gameObject.AddComponent<V2ProbeRefresh>().Setup(env);
            var graphics = PrototypeWorldBuilder.Child("GraphicsPresets", systems.transform).AddComponent<GraphicsPresets>();
            graphics.Bind(null);
            var music = PrototypeWorldBuilder.Child("AmbientMusic", systems.transform).AddComponent<AmbientMusic>();
            music.SetVolume(GameSettings.MusicVolume);
            music.Bind(null);
            PrototypeWorldBuilder.Child("V2Drones", rootT).AddComponent<V2DroneView>();
            PrototypeWorldBuilder.Child("V2Buoys", rootT).AddComponent<V2BuoyView>();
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
            var mouth = PrototypeWorldBuilder.Decor("Mouth", f, assets.Incinerator, new Vector3(0f, 0f, -1.77f), new Vector3(2.3f, 2.3f, 0.05f));
            PrototypeWorldBuilder.Decor("Sign", f, assets.Beacon, new Vector3(0f, 2.3f, -1.5f), new Vector3(3f, 0.25f, 0.06f));
            for (int side = -1; side <= 1; side += 2)
            {
                PrototypeWorldBuilder.Decor(side < 0 ? "PipeLeft" : "PipeRight", f, assets.ShipHull, new Vector3(side * 2.25f, -1.2f, 0.4f), new Vector3(0.5f, 0.5f, 2.6f));
            }

            // V2.1 visual: the industrial recycler from the existing art library around the intake (the box keeps the collider),
            // its ring framing the glowing mouth; a procedural fallback stays when the library lacks the model.
            var art = ArtLibrary.Active;
            // the processing chamber sits on top of the intake block, the ring frames the glowing mouth
            if (FitModel(art, "station:recycler", f, new Vector3(0f, 3.4f, 0.6f), 3.8f, Quaternion.identity) != null)
            {
                FitModel(art, "station:recycler_ring", f, new Vector3(0f, 0f, -1.78f), 3.0f, Quaternion.identity);
            }

            var glowGo = PrototypeWorldBuilder.Child("Glow", f);
            glowGo.transform.localPosition = new Vector3(0f, 0f, -2.8f);
            var glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.5f, 0.15f);
            glow.range = 9f;
            glow.intensity = 0.6f;
            glow.shadows = LightShadows.None;
            var sparks = BuildSparks(f, new Vector3(0f, 0f, -1.9f));
            var intake = body.AddComponent<V2FurnaceIntake>();
            intake.Setup(glow, mouth.GetComponent<Renderer>(), sparks);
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

        /// <summary>Sparks at the furnace mouth: purely visual, emitted once per delivery burst (never per piece).</summary>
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
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.3f), new Color(1f, 0.4f, 0.1f));
            main.maxParticles = 300;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 35f;
            shape.radius = 0.8f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.material = RuntimeMaterials.CreateLit("V2Sparks_Mat", new Color(1f, 0.6f, 0.2f), new Color(4f, 1.8f, 0.4f), 0f);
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

        /// <summary>The towed container (hidden until bought), parked beside the furnace while the player is inside.</summary>
        private static V2Container BuildContainer(Transform rootT, Transform ship, PrototypeAssets assets)
        {
            var park = PrototypeWorldBuilder.Child("V2ContainerParking", ship).transform;
            park.localPosition = FurnaceLocal + new Vector3(4.8f, -0.6f, -0.8f);
            var go = PrototypeWorldBuilder.Child("V2Container", rootT);
            go.transform.position = park.position;
            var art = ArtLibrary.Active;
            var model = art != null && art.Find("equip:tow_container") != null ? art.VariantMesh("equip:tow_container", 0, 0) : null;
            if (model != null)
            {
                // the existing factory model of the towed container, fitted to about 3.2 m
                var m = new GameObject("Model");
                m.transform.SetParent(go.transform, false);
                float size = Mathf.Max(0.01f, Mathf.Max(model.bounds.size.x, Mathf.Max(model.bounds.size.y, model.bounds.size.z)));
                m.transform.localScale = Vector3.one * (3.2f / size);
                m.transform.localPosition = -model.bounds.center * (3.2f / size);
                m.AddComponent<MeshFilter>().sharedMesh = model;
                m.AddComponent<MeshRenderer>().sharedMaterials = art.MaterialsFor(model);
            }
            else
            {
                PrototypeWorldBuilder.Decor("Box", go.transform, assets.HullDark, Vector3.zero, new Vector3(2.2f, 2f, 3.2f));
                PrototypeWorldBuilder.Decor("BandFront", go.transform, assets.Beacon, new Vector3(0f, 0f, 1.62f), new Vector3(2.25f, 0.18f, 0.05f));
                PrototypeWorldBuilder.Decor("BandBack", go.transform, assets.Beacon, new Vector3(0f, 0f, -1.62f), new Vector3(2.25f, 0.18f, 0.05f));
            }
            var c = go.AddComponent<V2Container>();
            c.Setup(park);
            return c;
        }

        /// <summary>Engine nozzles at the stern (dark until the return-home cutscene lights them).</summary>
        private static Transform BuildEngines(Transform ship, PrototypeAssets assets, out Light[] lights, out Renderer[] glows)
        {
            var g = PrototypeWorldBuilder.Child("V2Engines", ship).transform;
            var lightList = new List<Light>();
            var glowList = new List<Renderer>();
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
