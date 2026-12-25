using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// V2.4 hall, approved layout SHOP-01 A: a symmetric hall with a free centre, one large screen with physical consoles opposite
    /// the airlock, technical pipes along both sides, the oxygen station at the entrance, muted cold light at the airlock and warm
    /// light at the station. Surfaces use the four approved materials (<see cref="Surfaces"/>); the shapes are procedural stand-ins
    /// until the approved models INTERIOR-01 B and OXYGEN-01 A are imported (docs/V24_ASSET_REGISTRY.md).
    /// The play volume, its colliders, the windows and the way to the airlock stay as they were. Without the materials (they are
    /// built in the Editor) nothing is changed and the earlier interior stays.
    /// </summary>
    public static class V24HallArt
    {
        public const string RootName = "V24Hall";
        private const string CorridorName = "AirlockCorridor";

        /// <summary>Visible ceiling: above the window tops (4.5 m); the play volume stays 6 m high.</summary>
        public const float Ceiling = 4.7f;

        public static readonly string[] Surfaces = { "Floor", "Wall", "Ceiling", "Grille" };

        private const float Gap = 0.012f; // in front of the prototype boxes that keep the colliders
        private const float ScreenHalfWidth = 3f, ScreenBottom = 1.35f, ScreenTop = 3.85f;
        private static readonly float[] RibZ = { 0.25f, 4f, 8f, 12f, 15.75f };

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

        private static void BuildSurfaces(Transform root)
        {
            float hw = PrototypeWorldBuilder.HallHalfWidth, hl = PrototypeWorldBuilder.HallLength;
            float cw = PrototypeWorldBuilder.CorridorHalfWidth, ch = PrototypeWorldBuilder.CorridorHeight, cl = PrototypeWorldBuilder.CorridorLength;
            Vector3 x = Vector3.right, y = Vector3.up, z = Vector3.forward;

            var floor = new SurfaceMesh(2f);
            floor.Quad(new Vector3(-hw, Gap, 0f), x, hw * 2f, z, hl);
            floor.Build("Floor", root, Load("Floor"));

            var wall = new SurfaceMesh(2f);
            wall.Quad(new Vector3(-hw + Gap, 0f, 0f), z, hl, y, Ceiling);
            wall.Quad(new Vector3(hw - Gap, 0f, hl), -z, hl, y, Ceiling);
            wall.Quad(new Vector3(-hw, 0f, hl - Gap), x, hw * 2f, y, Ceiling);
            // the airlock wall around the corridor opening and the two windows (2.5..7 m, 1.2..4.5 m)
            for (int side = -1; side <= 1; side += 2)
            {
                Back(wall, side, cw, 2.5f, 0f, Ceiling);
                Back(wall, side, 2.5f, 7f, 0f, 1.2f);
                Back(wall, side, 2.5f, 7f, 4.5f, Ceiling);
                Back(wall, side, 7f, hw, 0f, Ceiling);
                foreach (float rz in RibZ)
                {
                    float a = side * (hw - 0.3f), b = side * hw;
                    wall.Box(new Vector3(Mathf.Min(a, b), 0f, rz - 0.18f), new Vector3(Mathf.Max(a, b), Ceiling, rz + 0.18f));
                }
            }

            wall.Quad(new Vector3(cw, ch, Gap), -x, cw * 2f, y, Ceiling - ch);
            wall.Build("Walls", root, Load("Wall"));

            // main panels with two rows of vent grilles; opaque, because the grille set has no opacity map
            const float g0 = 2.2f, g1 = 3.8f;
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
            float hw = PrototypeWorldBuilder.HallHalfWidth;
            for (int side = -1; side <= 1; side += 2)
            {
                float wx = side * hw;
                Pipe(g, assets.ShipHull, new Vector3(wx - side * 0.42f, 3.7f, 0.3f), new Vector3(wx - side * 0.42f, 3.7f, 15.7f), 0.14f);
                Pipe(g, assets.HullDark, new Vector3(wx - side * 0.42f, 3.32f, 0.3f), new Vector3(wx - side * 0.42f, 3.32f, 15.7f), 0.09f);
                Pipe(g, assets.HullDark, new Vector3(wx - side * 0.36f, 3.08f, 0.3f), new Vector3(wx - side * 0.36f, 3.08f, 15.7f), 0.05f);
                foreach (float z in new[] { 3.2f, 11.2f })
                {
                    Pipe(g, assets.ShipHull, new Vector3(wx - side * 0.42f, 1f, z), new Vector3(wx - side * 0.42f, 3.7f, z), 0.1f);
                }

                foreach (float z in new[] { 2.2f, 10.2f })
                {
                    // solid: the player cannot walk through it
                    PrototypeWorldBuilder.Box("Cabinet", g, assets.HullDark, new Vector3(wx - side * 0.35f, 0.5f, z), new Vector3(0.7f, 1f, 2.6f));
                    PrototypeWorldBuilder.Decor("CabinetLamp", g, assets.TerminalScreen, new Vector3(wx - side * 0.71f, 0.82f, z), new Vector3(0.02f, 0.05f, 1.6f));
                }

                PrototypeWorldBuilder.Decor("LightStrip", g, assets.ShipLight, new Vector3(side * 1.95f, Ceiling - 0.03f, 8f), new Vector3(0.12f, 0.04f, 14.5f));
            }
        }

        /// <summary>The large screen and its physical consoles: one station, one interaction (the existing shop terminal).</summary>
        private static void BuildStation(Transform root, Transform hall, PrototypeAssets assets)
        {
            var g = PrototypeWorldBuilder.Child("Station", root).transform;
            float hl = PrototypeWorldBuilder.HallLength;
            float mid = (ScreenBottom + ScreenTop) * 0.5f, height = ScreenTop - ScreenBottom;
            PrototypeWorldBuilder.Decor("ScreenBack", g, assets.HullDark, new Vector3(0f, mid, hl - 0.12f), new Vector3(ScreenHalfWidth * 2f + 0.5f, height + 0.5f, 0.2f));
            for (int side = -1; side <= 1; side += 2)
            {
                PrototypeWorldBuilder.Decor("ScreenEdge", g, assets.ShipHull, new Vector3(side * (ScreenHalfWidth + 0.18f), mid, hl - 0.26f), new Vector3(0.16f, height + 0.5f, 0.12f));
                Pipe(g, assets.ShipHull, new Vector3(side * (ScreenHalfWidth + 0.6f), 0f, hl - 0.3f), new Vector3(side * (ScreenHalfWidth + 0.6f), Ceiling, hl - 0.3f), 0.12f);
                Console(g, assets, new Vector3(side * 2.05f, 0f, hl - 1.02f), side * 14f, 1.5f);
            }

            Console(g, assets, new Vector3(0f, 0f, hl - 0.95f), 0f, 2.2f);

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

        private static void Console(Transform parent, PrototypeAssets assets, Vector3 floor, float yaw, float width)
        {
            var c = PrototypeWorldBuilder.Child("Console", parent).transform;
            c.localPosition = floor;
            c.localRotation = Quaternion.Euler(0f, yaw, 0f);
            PrototypeWorldBuilder.Box("Body", c, assets.HullDark, new Vector3(0f, 0.42f, 0f), new Vector3(width, 0.84f, 0.5f));
            var top = PrototypeWorldBuilder.Decor("Panel", c, assets.ShipHull, new Vector3(0f, 0.92f, -0.02f), new Vector3(width, 0.07f, 0.56f));
            var keys = PrototypeWorldBuilder.Decor("Keys", c, assets.TerminalScreen, new Vector3(0f, 0.96f, -0.04f), new Vector3(width * 0.7f, 0.02f, 0.3f));
            top.transform.localRotation = keys.transform.localRotation = Quaternion.Euler(-18f, 0f, 0f);
        }

        /// <summary>Wall-mounted oxygen bottles beside the airlock. The refill itself is the ship's pressurised volume, as before.</summary>
        private static void BuildOxygenStation(Transform root, PrototypeAssets assets)
        {
            var g = PrototypeWorldBuilder.Child("OxygenStation", root).transform;
            g.localPosition = new Vector3(-2f, 0f, 0f); // the pillar between the airlock and the left window
            PrototypeWorldBuilder.Decor("Plate", g, assets.HullDark, new Vector3(0f, 1.45f, 0.05f), new Vector3(0.86f, 1.7f, 0.08f));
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
                bool warm = l.transform.localPosition.z > 8f;
                if (l.name.StartsWith("HallLight"))
                {
                    var p = l.transform.localPosition;
                    l.transform.localPosition = new Vector3(p.x, Ceiling - 0.6f, p.z);
                    l.color = warm ? new Color(1f, 0.8f, 0.58f) : new Color(0.66f, 0.82f, 1f);
                    l.intensity = 1.7f;
                    l.range = 10f;
                }
                else if (l.name.StartsWith("HallWash"))
                {
                    l.intensity = 0.7f;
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
