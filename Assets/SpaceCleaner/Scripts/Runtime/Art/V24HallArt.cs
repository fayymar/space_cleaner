using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// V2.4 hall, approved layout SHOP-01 A: a symmetric hall with a free centre, one large screen with physical consoles opposite
    /// the airlock, technical pipes along both sides, the oxygen station at the entrance, muted cold light at the airlock and warm
    /// light at the station. Surfaces use the four approved materials (<see cref="Surfaces"/>); the approved models come from the art
    /// library (<see cref="V24Props"/>), each with the earlier procedural shape as its fallback (docs/V24_ASSET_REGISTRY.md).
    /// V2.4.3: laid out for the compact hall (<see cref="ShipLayout"/>), whose colliders come from the world builder. Without the materials (they are
    /// built in the Editor) nothing is changed and the earlier interior stays.
    /// </summary>
    public static class V24HallArt
    {
        public const string RootName = "V24Hall";
        private const string CorridorName = "AirlockCorridor";

        /// <summary>Visible ceiling: above the window's top (4.45 m); the play volume is 5 m high.</summary>
        public const float Ceiling = 4.7f;

        /// <summary>The caged ceiling lamps: both sides of the middle line, three rows.</summary>
        public const float LampX = 1.1f;
        public static readonly float[] LampZ = { 1.4f, 4.5f, 7.6f };

        public static readonly string[] Surfaces = { "Floor", "Wall", "Ceiling", "Grille" };

        private const float Gap = 0.012f; // in front of the prototype boxes that keep the colliders
        private const float HallHalfWidth = ShipLayout.CompactHalfWidth, HallLength = ShipLayout.CompactLength;
        private const float ScreenHalfWidth = 2.1f, ScreenBottom = 1.25f, ScreenTop = 3.05f;
        private const float ModuleZ0 = 2.5f, ModuleZ1 = 6.5f; // the middle bay of the long walls; the bays before and after it are plain
        private static readonly float[] RibZ = { 0.25f, ModuleZ0, ModuleZ1, HallLength - 0.25f };

        /// <summary>The oxygen station's place on the airlock wall (ship x).</summary>
        public const float OxygenX = -2.45f;

        // INTERIOR-01 B stands in the middle bay of the long walls, its back sunk behind the wall so that only 0.35 m stands out at
        // the floor; STATION-01 A is sunk into the station wall the same way. The room's colliders stay where they were.
        private const float ModuleSink = 1.2f;

        // V2.4.3 (owner: "the desk is at head height"): the console model is 4.18 m high with its desk at 1.8 m; at this scale and
        // set a little into the floor the desk is at about 1.05 m and the middle of the screen at eye level.
        private const float StationScale = 0.64f, StationFloor = -0.12f;
        private const float StationHalfWidth = 3.32f * StationScale, StationSink = 1.15f * StationScale, StationZ = HallLength - 0.1f * StationScale;
        private const float StationHeight = 4.18f * StationScale + StationFloor, StationMiddle = 4.18f * 0.5f * StationScale + StationFloor;
        private static bool WallModules => V24Props.Has(V24Props.CorridorWall);
        private static bool StationModel => V24Props.Has(V24Props.WallConsole);

        /// <summary>The middle screen of the console model, in ship space: centre, tilt and size in metres (V24HallScreens).</summary>
        public static bool StationScreen(out Vector3 centre, out Vector2 size)
        {
            centre = new Vector3(0f, StationMiddle + 1.025f * StationScale, StationZ + 0.53f * StationScale);
            size = new Vector2(2.14f, 1.46f) * StationScale;
            return StationModel;
        }

        public static string MaterialName(string surface) => "SC_V24_" + surface;

        private static Material Load(string surface) => Resources.Load<Material>("V24/" + MaterialName(surface));

        public static bool MaterialsReady
        {
            get
            {
                foreach (string s in Surfaces)
                {
                    if (Load(s) == null)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        public static bool IsBuilt(Transform ship) => ship != null && ship.Find(RootName) != null;

        /// <summary>Builds the hall once. Returns false (and changes nothing) when the materials are not there.</summary>
        public static bool Apply(Transform ship, PrototypeAssets assets)
        {
            var hall = ship != null ? ship.Find("Hall") : null;
            if (hall == null || IsBuilt(ship))
            {
                return false;
            }

            if (!MaterialsReady)
            {
                Debug.LogWarning("[V24] interior materials missing (menu Space Cleaner/V2/Build V2.4 interior materials): the earlier hall is kept");
                return false;
            }

            HideEarlierInterior(ship, hall);
            var root = PrototypeWorldBuilder.Child(RootName, ship).transform;
            BuildSurfaces(root);
            BuildWindow(root, assets);
            BuildSides(root, assets);
            BuildStation(root, hall, assets);
            BuildOxygenStation(root, assets);

            var culling = ship.GetComponent<ExteriorCulling>();
            if (culling != null && culling.InteriorRendererCount > 0)
            {
                // the airlock corridor sticks out of the cargo door and is seen from outside too
                var inside = new List<Renderer>(root.GetComponentsInChildren<Renderer>(true));
                inside.RemoveAll(r => r.transform.parent.name == CorridorName);
                culling.AddInteriorOnly(inside);
            }

            return true;
        }

        /// <summary>The earlier interior art and the asymmetric crates go; the hull, the volumes and the room's colliders stay.</summary>
        private static void HideEarlierInterior(Transform ship, Transform hall)
        {
            var art = ship.Find(ArtDressing.ArtChildName);
            if (art != null)
            {
                foreach (string name in new[] { "ship_interior", "ship_terminal" })
                {
                    var t = art.Find(name);
                    if (t != null)
                    {
                        t.gameObject.SetActive(false);
                    }
                }
            }

            foreach (Transform child in hall)
            {
                if (child.name.StartsWith("Crate"))
                {
                    child.gameObject.SetActive(false);
                }
                else if (child.name.StartsWith("Ceiling") || child.name.StartsWith("Shop"))
                {
                    var r = child.GetComponent<Renderer>();
                    if (r != null)
                    {
                        r.enabled = false;
                    }
                }
                else if ((WallModules && (child.name == "WallLeft" || child.name == "WallRight")) || (StationModel && child.name == "WallFront"))
                {
                    child.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.ShadowsOnly; // the models are sunk into it
                }
                else if (child.name.StartsWith("Kit"))
                {
                    child.gameObject.SetActive(false); // V2.3 kit lamps: Light() sets the V2.4 mood
                }
            }

            // the corridor's own boxes are its outer shell again (the earlier interior model dressed it)
            var corridor = ship.Find("Corridor");
            if (corridor != null)
            {
                foreach (var r in corridor.GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = true;
                }
            }
        }

        /// <summary>
        /// Frame, two mullions and a pane for the window above the airlock. Without them the opening read as a hole in the wall
        /// (owner, 28.12.2026). Decoration only: the invisible wall in the opening has always been there.
        /// </summary>
        private static void BuildWindow(Transform root, PrototypeAssets assets)
        {
            const float w = ShipLayout.WindowHalfWidth, y0 = ShipLayout.WindowBottom, y1 = ShipLayout.WindowTop, bar = 0.14f, deep = 0.16f;
            float mid = (y0 + y1) * 0.5f, face = deep * 0.5f;
            var g = PrototypeWorldBuilder.Child("Window", root).transform;
            foreach (float y in new[] { y0, y1 })
            {
                PrototypeWorldBuilder.Decor("FrameLong", g, assets.HullDark, new Vector3(0f, y, face), new Vector3(w * 2f + bar, bar, deep));
            }

            for (int side = -1; side <= 1; side += 2)
            {
                PrototypeWorldBuilder.Decor("FrameSide", g, assets.HullDark, new Vector3(side * w, mid, face), new Vector3(bar, y1 - y0 - bar, deep));
                PrototypeWorldBuilder.Decor("Mullion", g, assets.HullDark, new Vector3(side * w / 3f, mid, face), new Vector3(bar * 0.5f, y1 - y0 - bar, deep * 0.8f));
            }

            var glass = ArtLibrary.Active != null ? ArtLibrary.Active.Glass : null;
            if (glass != null)
            {
                var clear = new Material(glass) { name = "V24_WindowGlass", hideFlags = HideFlags.DontSave };
                clear.SetColor("_BaseColor", new Color(0.55f, 0.75f, 0.85f, 0.06f)); // the field stays clearly visible
                PrototypeWorldBuilder.Decor("Glass", g, clear, new Vector3(0f, mid, 0.04f), new Vector3(w * 2f, y1 - y0, 0.02f));
            }
        }

        private static void BuildSurfaces(Transform root)
        {
            const float hw = HallHalfWidth, hl = HallLength;
            float cw = PrototypeWorldBuilder.CorridorHalfWidth, ch = PrototypeWorldBuilder.CorridorHeight, cl = PrototypeWorldBuilder.CorridorLength;
            Vector3 x = Vector3.right, y = Vector3.up, z = Vector3.forward;

            var floor = new SurfaceMesh(2f);
            floor.Quad(new Vector3(-hw, Gap, 0f), x, hw * 2f, z, hl);
            if (StationModel)
            {
                floor.Quad(new Vector3(-StationHalfWidth, Gap, hl), x, StationHalfWidth * 2f, z, StationSink + 0.1f); // under the console
            }

            if (WallModules)
            {
                floor.Quad(new Vector3(-hw - ModuleSink - 0.05f, Gap, ModuleZ0), x, ModuleSink + 0.05f, z, ModuleZ1 - ModuleZ0);
                floor.Quad(new Vector3(hw, Gap, ModuleZ0), x, ModuleSink + 0.05f, z, ModuleZ1 - ModuleZ0);
            }

            floor.Build("Floor", root, Load("Floor"));

            var wall = new SurfaceMesh(2f);
            var bays = new[] { 0f, ModuleZ0, ModuleZ1, hl };
            for (int bay = 0; bay < 3; bay++)
            {
                float z0 = bays[bay], z1 = bays[bay + 1];
                if (WallModules && bay == 1)
                {
                    // the recess behind a module: two cheeks and a lid
                    float lo = hw - 0.3f, deep = ModuleSink + 0.3f + 0.05f;
                    wall.Quad(new Vector3(-lo - deep, 0f, z0 + 0.02f), x, deep, y, Ceiling);
                    wall.Quad(new Vector3(lo, 0f, z0 + 0.02f), x, deep, y, Ceiling);
                    wall.Quad(new Vector3(-lo, 0f, z0 + 0.02f), -x, deep, y, Ceiling);
                    wall.Quad(new Vector3(lo + deep, 0f, z0 + 0.02f), -x, deep, y, Ceiling);
                    wall.Quad(new Vector3(-lo - deep, 0f, z1 - 0.02f), x, deep, y, Ceiling);
                    wall.Quad(new Vector3(lo, 0f, z1 - 0.02f), x, deep, y, Ceiling);
                    Overhead(wall, -lo - deep, -hw, z0, z1, Ceiling);
                    Overhead(wall, hw, lo + deep, z0, z1, Ceiling);
                    continue;
                }

                wall.Quad(new Vector3(-hw + Gap, 0f, z0), z, z1 - z0, y, Ceiling);
                wall.Quad(new Vector3(hw - Gap, 0f, z1), -z, z1 - z0, y, Ceiling);
            }

            if (StationModel)
            {
                const float w = StationHalfWidth, back = StationSink + 0.1f;
                wall.Quad(new Vector3(-hw, 0f, hl - Gap), x, hw - w, y, Ceiling);
                wall.Quad(new Vector3(w, 0f, hl - Gap), x, hw - w, y, Ceiling);
                wall.Quad(new Vector3(-w, StationHeight, hl - Gap), x, w * 2f, y, Ceiling - StationHeight);
                wall.Quad(new Vector3(-w, 0f, hl + back), x, w * 2f, y, StationHeight);
                wall.Quad(new Vector3(-w, 0f, hl - Gap), z, back + Gap, y, StationHeight); // from the front panel to the back one: no slit
                wall.Quad(new Vector3(w, 0f, hl + back), -z, back + Gap, y, StationHeight);
                Overhead(wall, -w, w, hl - Gap, hl + back, StationHeight);
            }
            else
            {
                wall.Quad(new Vector3(-hw, 0f, hl - Gap), x, hw * 2f, y, Ceiling);
            }

            // the airlock wall around the corridor opening and the window above it
            const float winX = ShipLayout.WindowHalfWidth, win0 = ShipLayout.WindowBottom, win1 = ShipLayout.WindowTop;
            for (int side = -1; side <= 1; side += 2)
            {
                Back(wall, side, cw, hw, 0f, win0);
                Back(wall, side, winX, hw, win0, Ceiling);
                Back(wall, side, 0f, winX, win1, Ceiling);
                foreach (float rz in RibZ)
                {
                    float a = side * (hw - 0.3f), b = side * hw;
                    wall.Box(new Vector3(Mathf.Min(a, b), 0f, rz - 0.18f), new Vector3(Mathf.Max(a, b), Ceiling, rz + 0.18f));
                }
            }

            wall.Quad(new Vector3(cw, ch, Gap), -x, cw * 2f, y, win0 - ch);
            wall.Build("Walls", root, Load("Wall"));

            // main panels with two rows of vent grilles; opaque, because the grille set has no opacity map
            const float g0 = 1.5f, g1 = 2.5f;
            var ceiling = new SurfaceMesh(2f);
            Overhead(ceiling, -g0, g0, 0f, hl, Ceiling);
            Overhead(ceiling, -hw, -g1, 0f, hl, Ceiling);
            Overhead(ceiling, g1, hw, 0f, hl, Ceiling);
            foreach (float rz in RibZ)
            {
                ceiling.Box(new Vector3(-hw, Ceiling - 0.18f, rz - 0.18f), new Vector3(hw, Ceiling, rz + 0.18f));
            }

            ceiling.Build("Ceiling", root, Load("Ceiling"));
            var grille = new SurfaceMesh(1f);
            Overhead(grille, -g1, -g0, 0f, hl, Ceiling);
            Overhead(grille, g0, g1, 0f, hl, Ceiling);
            grille.Build("Grilles", root, Load("Grille"));

            var corridor = PrototypeWorldBuilder.Child(CorridorName, root).transform;
            var cFloor = new SurfaceMesh(2f);
            cFloor.Quad(new Vector3(-cw, Gap, -cl), x, cw * 2f, z, cl);
            cFloor.Build("CorridorFloor", corridor, Load("Floor"));
            var cWall = new SurfaceMesh(2f);
            cWall.Quad(new Vector3(-cw + Gap, 0f, -cl), z, cl, y, ch);
            cWall.Quad(new Vector3(cw - Gap, 0f, 0f), -z, cl, y, ch);
            cWall.Build("CorridorWalls", corridor, Load("Wall"));
            var cCeiling = new SurfaceMesh(2f);
            Overhead(cCeiling, -cw, cw, -cl, 0f, ch - Gap);
            cCeiling.Build("CorridorCeiling", corridor, Load("Ceiling"));
        }

        private static void Back(SurfaceMesh m, int side, float x0, float x1, float y0, float y1)
        {
            float right = side > 0 ? x1 : -x0; // seen from the hall (looking at -z) +x is to the left
            m.Quad(new Vector3(right, y0, Gap), Vector3.left, x1 - x0, Vector3.up, y1 - y0);
        }

        private static void Overhead(SurfaceMesh m, float x0, float x1, float z0, float z1, float height) =>
            m.Quad(new Vector3(x0, height, z1), Vector3.right, x1 - x0, Vector3.back, z1 - z0);

        /// <summary>Pipes and low equipment along both long walls, mirrored; nothing stands in the middle of the hall.</summary>
        private static void BuildSides(Transform root, PrototypeAssets assets)
        {
            var g = PrototypeWorldBuilder.Child("Sides", root).transform;
            const float hw = HallHalfWidth, far = HallLength - 0.3f;
            for (int side = -1; side <= 1; side += 2)
            {
                float wx = side * hw;
                bool models = V24Props.Has(V24Props.Pipes) && WallModules;
                if (models)
                {
                    ModelSide(g, side, wx);
                }
                else
                {
                    Pipe(g, assets.ShipHull, new Vector3(wx - side * 0.42f, 3.7f, 0.3f), new Vector3(wx - side * 0.42f, 3.7f, far), 0.14f);
                    Pipe(g, assets.HullDark, new Vector3(wx - side * 0.42f, 3.32f, 0.3f), new Vector3(wx - side * 0.42f, 3.32f, far), 0.09f);
                    Pipe(g, assets.HullDark, new Vector3(wx - side * 0.36f, 3.08f, 0.3f), new Vector3(wx - side * 0.36f, 3.08f, far), 0.05f);
                    foreach (float z in new[] { 2.1f, 6.95f })
                    {
                        Pipe(g, assets.ShipHull, new Vector3(wx - side * 0.42f, 1f, z), new Vector3(wx - side * 0.42f, 3.7f, z), 0.1f);
                    }
                    }


                if (V24Props.Has(V24Props.CagedLight))
                {
                    foreach (float z in LampZ) // LIGHT-01 A; the light itself still comes from the hall's lamps
                    {
                        V24Props.Place(g, V24Props.CagedLight, 0, new Vector3(side * LampX, Ceiling, z), Quaternion.identity);
                    }
                }
                else
                {
                    PrototypeWorldBuilder.Decor("LightStrip", g, assets.ShipLight, new Vector3(side * 1.1f, Ceiling - 0.03f, HallLength * 0.5f), new Vector3(0.12f, 0.04f, HallLength - 1.5f));
                }

                V24Props.Place(g, V24Props.SecurityLight, 0, new Vector3(side * 2.45f, 2.9f, Gap), Quaternion.Euler(0f, 180f, 0f)); // LIGHT-01 C beside the airlock
                V24Props.Place(g, V24Props.SecurityLight, 0, new Vector3(side * 2.75f, 3.1f, HallLength - Gap), Quaternion.identity);
            }
        }

        /// <summary>INTERIOR-01 B in the middle bay, INT-04 A pipes and INT-04 B cables on the plain bays beside it (mirrored).</summary>
        private static void ModelSide(Transform g, int side, float wx)
        {
            var facing = Quaternion.LookRotation(new Vector3(-side, 0f, 0f));
            var toWall = Quaternion.LookRotation(new Vector3(side, 0f, 0f));
            V24Props.Place(g, V24Props.CorridorWall, 0, new Vector3(wx + side * ModuleSink, 0f, (ModuleZ0 + ModuleZ1) * 0.5f), facing);
            for (int bay = 0; bay < 2; bay++)
            {
                float z0 = bay == 0 ? 0.3f : ModuleZ1 + 0.1f, z1 = bay == 0 ? ModuleZ0 : HallLength - 0.3f, x = wx - side * 0.42f;
                PipeRun(g, new Vector3(x, 3.95f, z0), new Vector3(x, 3.95f, z1), 1.35f);
                PipeRun(g, new Vector3(x + side * 0.05f, 3.55f, z0), new Vector3(x + side * 0.05f, 3.55f, z1), 0.9f);
                float zv = bay == 0 ? 2.1f : 6.95f; // the vertical pipe stands beside the module
                PipeRun(g, new Vector3(x, 0f, zv), new Vector3(x, 1.3f, zv), 0.95f);
                V24Props.Place(g, V24Props.Pipes, 2, new Vector3(x, 1.48f, zv), Quaternion.LookRotation(new Vector3(side, 0f, 0f)), Vector3.one * 0.95f);
                PipeRun(g, new Vector3(x, 1.66f, zv), new Vector3(x, 3.95f, zv), 0.95f);
                float xw = wx - side * (Gap + 0.05f), zc = bay == 0 ? 0.75f : 7.55f;
                V24Props.Place(g, V24Props.Cables, 1, new Vector3(xw, 1.55f, zc), toWall);
                V24Props.Place(g, V24Props.Cables, 0, new Vector3(xw, 2.75f, zc), toWall);
                V24Props.Place(g, V24Props.Cables, 3, new Vector3(xw, 1.55f, zc + 0.75f), toWall);
                V24Props.Place(g, V24Props.Cables, 2, new Vector3(xw, 2.75f, zc + 0.75f), toWall);
            }
        }

        /// <summary>Straight 1.95 m sections from a to b, stretched a little to end exactly there.</summary>
        private static void PipeRun(Transform parent, Vector3 a, Vector3 b, float scale)
        {
            const float section = 1.954f;
            float length = Vector3.Distance(a, b);
            int n = Mathf.Max(1, Mathf.RoundToInt(length / (section * scale)));
            var along = (b - a) / n;
            var rot = Quaternion.FromToRotation(Vector3.up, along.normalized);
            for (int i = 0; i < n; i++)
            {
                V24Props.Place(parent, V24Props.Pipes, 0, a + along * (i + 0.5f), rot, new Vector3(scale, along.magnitude / section, scale));
            }
        }

        /// <summary>The large screen and its physical consoles: one station, one interaction (the existing shop terminal).</summary>
        private static void BuildStation(Transform root, Transform hall, PrototypeAssets assets)
        {
            var g = PrototypeWorldBuilder.Child("Station", root).transform;
            const float hl = HallLength;
            float mid = (ScreenBottom + ScreenTop) * 0.5f, height = ScreenTop - ScreenBottom;
            bool model = StationModel;
            if (model)
            {
                // STATION-01 A: the desk's front edge stands where the consoles stood; STATION-01 C at both sides of it
                V24Props.Place(g, V24Props.WallConsole, 0, new Vector3(0f, StationMiddle, StationZ), Quaternion.identity, Vector3.one * StationScale);
                for (int side = -1; side <= 1; side += 2)
                {
                    V24Props.Place(g, V24Props.Terminal, 0, new Vector3(side * 2.7f, 0.93f * 0.8f, hl - 0.2f), Quaternion.identity, Vector3.one * 0.8f);
                }
            }
            else
            {
                PrototypeWorldBuilder.Decor("ScreenBack", g, assets.HullDark, new Vector3(0f, mid, hl - 0.12f), new Vector3(ScreenHalfWidth * 2f + 0.5f, height + 0.5f, 0.2f));
            }

            for (int side = -1; side <= 1; side += 2)
            {
                if (!model)
                {
                    PrototypeWorldBuilder.Decor("ScreenEdge", g, assets.ShipHull, new Vector3(side * (ScreenHalfWidth + 0.18f), mid, hl - 0.26f), new Vector3(0.16f, height + 0.5f, 0.12f));
                    Pipe(g, assets.ShipHull, new Vector3(side * (ScreenHalfWidth + 0.6f), 0f, hl - 0.3f), new Vector3(side * (ScreenHalfWidth + 0.6f), Ceiling, hl - 0.3f), 0.12f);
                }

                Console(g, assets, new Vector3(side * 1.3f, 0f, hl - 0.68f), side * 14f, 1f, !model);
            }

            Console(g, assets, new Vector3(0f, 0f, hl - 0.64f), 0f, 1.6f, !model);

            var terminal = hall.Find("ShopTerminal");
            var box = terminal != null ? terminal.GetComponent<BoxCollider>() : null;
            if (box != null)
            {
                // the whole screen answers to E, not only the old narrow console
                var s = terminal.localScale;
                box.size = new Vector3((ScreenHalfWidth * 2f + 0.4f) / s.x, (ScreenTop + 0.25f) / s.y, 1f);
                box.center = new Vector3(0f, ((ScreenTop + 0.25f) * 0.5f - terminal.localPosition.y) / s.y, 0f);
            }
        }

        private static void Console(Transform parent, PrototypeAssets assets, Vector3 floor, float yaw, float width, bool visible)
        {
            var c = PrototypeWorldBuilder.Child("Console", parent).transform;
            c.localPosition = floor;
            c.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var body = PrototypeWorldBuilder.Box("Body", c, assets.HullDark, new Vector3(0f, 0.42f, 0f), new Vector3(width, 0.84f, 0.5f));
            if (!visible)
            {
                body.GetComponent<Renderer>().enabled = false; // the desk of the console model is drawn, this body keeps it solid
                return;
            }

            var top = PrototypeWorldBuilder.Decor("Panel", c, assets.ShipHull, new Vector3(0f, 0.92f, -0.02f), new Vector3(width, 0.07f, 0.56f));
            var keys = PrototypeWorldBuilder.Decor("Keys", c, assets.TerminalScreen, new Vector3(0f, 0.96f, -0.04f), new Vector3(width * 0.7f, 0.02f, 0.3f));
            top.transform.localRotation = keys.transform.localRotation = Quaternion.Euler(-18f, 0f, 0f);
        }

        /// <summary>Wall-mounted oxygen bottles beside the airlock. The refill itself is the ship's pressurised volume, as before.</summary>
        private static void BuildOxygenStation(Transform root, PrototypeAssets assets)
        {
            var g = PrototypeWorldBuilder.Child("OxygenStation", root).transform;
            g.localPosition = new Vector3(OxygenX, 0f, 0f); // beside the airlock
            PrototypeWorldBuilder.Decor("Plate", g, assets.HullDark, new Vector3(0f, 1.45f, 0.05f), new Vector3(0.86f, 1.7f, 0.08f));
            if (V24Props.Has(V24Props.OxygenTank))
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    V24Props.Place(g, V24Props.OxygenTank, 0, new Vector3(side * 0.215f, 1.37f, 0.3f), Quaternion.Euler(0f, 180f, 0f), Vector3.one * 0.88f);
                }

                PrototypeWorldBuilder.Decor("Shelf", g, assets.HullDark, new Vector3(0f, 0.87f, 0.28f), new Vector3(0.86f, 0.06f, 0.44f));
                return;
            }

            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 0.2f;
                Pipe(g, assets.ShipHull, new Vector3(x, 0.85f, 0.24f), new Vector3(x, 1.7f, 0.24f), 0.15f);
                Cap(g, assets.ShipHull, new Vector3(x, 0.85f, 0.24f), 0.3f);
                Cap(g, assets.ShipHull, new Vector3(x, 1.7f, 0.24f), 0.3f);
                Pipe(g, assets.HullDark, new Vector3(x, 1.8f, 0.24f), new Vector3(x, 1.95f, 0.24f), 0.035f);
            }

            Pipe(g, assets.HullDark, new Vector3(-0.2f, 1.95f, 0.24f), new Vector3(0.2f, 1.95f, 0.24f), 0.03f);
            PrototypeWorldBuilder.Decor("StrapLow", g, assets.Beacon, new Vector3(0f, 1f, 0.24f), new Vector3(0.74f, 0.05f, 0.33f));
            PrototypeWorldBuilder.Decor("StrapHigh", g, assets.Beacon, new Vector3(0f, 1.55f, 0.24f), new Vector3(0.74f, 0.05f, 0.33f));
        }

        private static void Pipe(Transform parent, Material mat, Vector3 a, Vector3 b, float radius)
        {
            var p = PrototypeWorldBuilder.Primitive(PrimitiveType.Cylinder, "Pipe", parent, mat, (a + b) * 0.5f, new Vector3(radius * 2f, Vector3.Distance(a, b) * 0.5f, radius * 2f));
            p.transform.localRotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized);
            PrototypeWorldBuilder.RemoveCollider(p);
        }

        private static void Cap(Transform parent, Material mat, Vector3 at, float diameter) =>
            PrototypeWorldBuilder.RemoveCollider(PrototypeWorldBuilder.Primitive(PrimitiveType.Sphere, "Cap", parent, mat, at, Vector3.one * diameter));

        /// <summary>Muted mixed light: cold at the airlock, warm at the station. Called by ArtLighting after its own hall set-up.</summary>
        public static void Light(Transform ship)
        {
            var hall = ship != null ? ship.Find("Hall") : null;
            if (hall == null || !IsBuilt(ship))
            {
                return;
            }

            foreach (var l in hall.GetComponentsInChildren<Light>(true))
            {
                bool warm = l.transform.localPosition.z > HallLength * 0.5f;
                if (l.name.StartsWith("HallLight"))
                {
                    var p = l.transform.localPosition;
                    l.transform.localPosition = new Vector3(p.x, Ceiling - 0.6f, p.z);
                    l.color = warm ? new Color(1f, 0.8f, 0.58f) : new Color(0.66f, 0.82f, 1f);
                    l.intensity = 3.4f; // the hall's only main light: the gloves' fill light no longer reaches the walls
                    l.range = 9f;
                }
                else if (l.name.StartsWith("HallWash"))
                {
                    l.intensity = 0.5f;
                }
                else if (l.name == "HallAccent_Terminal")
                {
                    l.intensity = 1f; // the glow of the large screen
                }
            }
        }

        /// <summary>Flat panels in one mesh with world-scale UVs (one texture repeat every <c>tile</c> metres, continuous across panels).</summary>
        public sealed class SurfaceMesh
        {
            private readonly float _tile;
            private readonly List<Vector3> _v = new List<Vector3>();
            private readonly List<Vector3> _n = new List<Vector3>();
            private readonly List<Vector4> _t = new List<Vector4>();
            private readonly List<Vector2> _uv = new List<Vector2>();
            private readonly List<int> _i = new List<int>();

            public SurfaceMesh(float tile)
            {
                _tile = tile;
            }

            /// <summary>A rectangle from its lower left corner; it is visible from the side of Cross(v, u).</summary>
            public void Quad(Vector3 origin, Vector3 u, float width, Vector3 v, float height)
            {
                int k = _v.Count;
                var normal = Vector3.Cross(v, u);
                var tangent = new Vector4(u.x, u.y, u.z, -1f); // +v is the bitangent: OpenGL normal maps, as Unity expects
                for (int c = 0; c < 4; c++)
                {
                    var p = origin + (c == 2 || c == 3 ? u * width : Vector3.zero) + (c == 1 || c == 2 ? v * height : Vector3.zero);
                    _v.Add(p);
                    _n.Add(normal);
                    _t.Add(tangent);
                    _uv.Add(new Vector2(Vector3.Dot(p, u) / _tile, Vector3.Dot(p, v) / _tile));
                }

                _i.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }

            /// <summary>An axis-aligned box seen from outside.</summary>
            public void Box(Vector3 min, Vector3 max)
            {
                var s = max - min;
                Vector3 x = Vector3.right, y = Vector3.up, z = Vector3.forward;
                Quad(min, x, s.x, y, s.y); // -z
                Quad(new Vector3(max.x, min.y, max.z), -x, s.x, y, s.y); // +z
                Quad(new Vector3(min.x, min.y, max.z), -z, s.z, y, s.y); // -x
                Quad(new Vector3(max.x, min.y, min.z), z, s.z, y, s.y); // +x
                Quad(new Vector3(min.x, max.y, min.z), x, s.x, z, s.z); // +y
                Quad(new Vector3(min.x, min.y, max.z), x, s.x, -z, s.z); // -y
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(_v);
                m.SetNormals(_n);
                m.SetTangents(_t);
                m.SetUVs(0, _uv);
                m.SetTriangles(_i, 0);
                m.RecalculateBounds();
                return m;
            }

            public void Build(string name, Transform parent, Material mat)
            {
                var go = PrototypeWorldBuilder.MeshObject(name, parent, ToMesh("V24_" + name), mat);
                go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off; // the prototype boxes behind cast the room's shadows
            }
        }
    }
}
