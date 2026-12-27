using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// V2.4: places the approved ready-made models of the art library (Art/art_roles_v24.txt) as scenery: no colliders, a LODGroup
    /// when the family has a second level. Every caller keeps its earlier geometry when a role is missing.
    /// </summary>
    public static class V24Props
    {
        public const string OxygenTank = "v24:oxygen_tank";
        public const string CagedLight = "v24:light_caged";
        public const string SecurityLight = "v24:light_security";
        public const string Pipes = "v24:pipes";
        public const string Cables = "v24:cables";
        public const string CorridorWall = "v24:corridor_wall";
        public const string WallConsole = "v24:station_console";
        public const string Terminal = "v24:station_terminal";
        public const string AirlockDoor = "v24:airlock_door";
        public const string RecyclerGateway = "v24:recycler_gateway";
        public const string RecyclerPortal = "v24:recycler_portal";
        public const string RecyclerRotor = "v24:recycler_rotor";
        public const string RecyclerGate = "v24:recycler_gate";

        public static readonly string[] SceneryRoles =
        {
            OxygenTank, CagedLight, SecurityLight, Pipes, Cables, CorridorWall, WallConsole, Terminal, AirlockDoor,
            RecyclerGateway, RecyclerPortal, RecyclerRotor, RecyclerGate,
        };

        public static bool Has(string role) => ArtLibrary.Active != null && ArtLibrary.Active.Find(role) != null;

        public static GameObject Place(Transform parent, string role, int variant, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            if (!Has(role))
            {
                return null;
            }

            var art = ArtLibrary.Active;
            var family = art.Find(role);
            var lods = family.Variants[Mathf.Clamp(variant, 0, family.Variants.Length - 1)].Lods;
            var go = PrototypeWorldBuilder.Child(family.Name, parent);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            if (lods.Length < 2)
            {
                Follow(role, Level(go, lods[0], art));
                return go;
            }

            var group = go.AddComponent<LODGroup>();
            var levels = new LOD[lods.Length];
            for (int i = 0; i < lods.Length; i++)
            {
                var r = Level(PrototypeWorldBuilder.Child("LOD" + i, go.transform), lods[i], art);
                Follow(role, r);
                levels[i] = new LOD(i == lods.Length - 1 ? 0.004f : 0.25f / (i + 1), new Renderer[] { r });
            }

            group.SetLODs(levels);
            group.RecalculateBounds();
            return go;
        }

        public static GameObject Place(Transform parent, string role, int variant, Vector3 position, Quaternion rotation) =>
            Place(parent, role, variant, position, rotation, Vector3.one);

        /// <summary>Frost of the switchable graphics pass lies on the pipes and the oxygen bottles only.</summary>
        private static void Follow(string role, Renderer r)
        {
            if (role == Pipes || role == OxygenTank)
            {
                LookMaterials.Register(r, role == Pipes ? LookSurface.Pipes : LookSurface.Bottle);
            }
        }

        private static MeshRenderer Level(GameObject go, Mesh mesh, ArtLibrary art)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = art.MaterialsFor(mesh);
            return r;
        }
    }
}
