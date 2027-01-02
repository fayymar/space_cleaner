using System.Collections.Generic;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// What the junk of a sector looks like (owner, 02.01.2027: "three sectors with different junk", as in the first version): the
    /// landing zone has the crew's things and white plating, the graveyard has rocket parts, the belt has pieces of satellites.
    /// Only existing models of the library. The category, size and value of a piece come from the Core and do not change here.
    /// </summary>
    public static class V2SectorLook
    {
        /// <summary>One model of a pool: the art role, its variant and the legacy debris type (far tint and fallback).</summary>
        public readonly struct Model
        {
            public readonly string Role;
            public readonly int Variant, Type;

            public Model(string role, int variant, int type)
            {
                Role = role;
                Variant = variant;
                Type = type;
            }
        }

        // Names: a family of debris models as listed in art_roles*.txt ("Debris_" left out), or a whole role (with ':').
        // [sector][category]: small, industrial scrap, electronics, tech modules, large wreckage.
        private static readonly string[][][] Names =
        {
            new[]
            {
                new[] { "CrewCup", "CrewFabric", "CrewFoodPack", "CrewGlove", "CrewNotebook", "CrewPersonal", "CrewSqueezeTube", "CrewScrewdriver", "CrewWrench", "FastenerNut", "FastenerWasher", "MechHose" },
                new[] { "HullPlateWhite", "HullGlassPane", "HullInsulation", "JunkPanel", "CrewStorageBox", "HwOxygenBottle", "HwFilter" },
                new[] { "ElecScreen", "ElecFuse", "ElecDataDrive", "JunkTechbox" },
                new[] { "debris:5" },
                new[] { "debris:6" },
            },
            new[]
            {
                new[] { "MechActuator", "MechPipe", "MechPiston", "MechBearing", "MechCoupling", "MechFlange", "MechGear", "MechValve", "FastenerHexBolt", "FastenerBracket", "FastenerClamp" },
                new[] { "HullPlateOrange", "HullBurnedSkin", "HullIsogrid", "HwNozzle", "HwPropTank", "JunkTank", "JunkTankSmall" },
                new[] { "ElecBattery", "ElecPowerSupply", "ElecConnector" },
                new[] { "debris:7" },
                new[] { "wreck_body:2", "wreck_body:1", "JunkEngine", "JunkFrame" },
            },
            new[]
            {
                new[] { "FastenerScrew", "FastenerSpring", "FastenerRivet", "MechLinkage", "debris:1" },
                new[] { "HullSolarCell", "HullMliFoil", "HullComposite", "HwAntennaDish", "HwSensorHead", "HwCameraTube" },
                new[] { "ElecPcbGreen", "ElecPcbDark", "ElecChip", "ElecModule" },
                new[] { "debris:5", "JunkAntenna", "HwReactionWheel", "HwGyroHousing" },
                new[] { "wreck_body:0", "JunkHead" },
            },
        };

        /// <summary>Colour of the far proxies: burnt metal in the graveyard, cold foil and cells in the belt.</summary>
        public static readonly Color[] FarTint = { Color.white, new Color(1.05f, 0.8f, 0.62f), new Color(0.8f, 0.94f, 1.15f) };

        /// <summary>The model on the course card and above the table (role, as the shop's holograms know it).</summary>
        public static readonly string[] EmblemRoles = { "debrisv:tank:Debris_CrewStorageBox", "wreck_body:2", "wreck_body:0" };

        private static ArtLibrary _art;
        private static readonly Dictionary<int, Model[]> Pools = new Dictionary<int, Model[]>();

        public static IReadOnlyList<string> NamesOf(int sector, V2Category category) => Names[sector][(int)category];

        public static bool Covers(int sector, V2Category category) => sector >= 0 && sector < Names.Length && (int)category < Names[sector].Length;

        /// <summary>The models of a category in a sector; empty when the library has none of them (the caller keeps the general look).</summary>
        public static Model[] PoolOf(ArtLibrary art, int sector, V2Category category)
        {
            if (art == null || !Covers(sector, category))
            {
                return System.Array.Empty<Model>();
            }

            if (_art != art)
            {
                _art = art;
                Pools.Clear();
            }

            int key = sector * 16 + (int)category;
            if (Pools.TryGetValue(key, out var pool))
            {
                return pool;
            }

            // "debris:1" also lists the extra families of its type ("debrisv:wire:…"): here it means the type's own models only
            var extras = new HashSet<Mesh>();
            foreach (var f in art.Families)
            {
                for (int v = 0; f != null && f.Role != null && f.Role.StartsWith("debrisv:", System.StringComparison.Ordinal) && v < art.VariantCount(f.Role); v++)
                {
                    extras.Add(art.VariantMesh(f.Role, v));
                }
            }

            var list = new List<Model>();
            foreach (string name in Names[sector][(int)category])
            {
                if (!Resolve(art, name, category, out string role, out int type))
                {
                    continue;
                }

                bool own = role.StartsWith("debris:", System.StringComparison.Ordinal);
                for (int v = 0; v < art.VariantCount(role); v++)
                {
                    var mesh = art.VariantMesh(role, v);
                    if (mesh != null && !(own && extras.Contains(mesh)))
                    {
                        list.Add(new Model(role, v, type));
                    }
                }
            }

            pool = list.ToArray();
            Pools[key] = pool;
            return pool;
        }

        private static bool Resolve(ArtLibrary art, string name, V2Category category, out string role, out int type)
        {
            role = name;
            type = V2FieldView.LegacyTypeOf(category, 0);
            if (name.IndexOf(':') >= 0)
            {
                if (name.StartsWith("debris:", System.StringComparison.Ordinal))
                {
                    type = name[name.Length - 1] - '0';
                }

                return art.Find(role) != null;
            }

            for (int t = 0; t < V2FieldView.LegacyTypeIds.Length; t++)
            {
                role = "debrisv:" + V2FieldView.LegacyTypeIds[t] + ":Debris_" + name;
                if (art.Find(role) != null)
                {
                    type = t;
                    return true;
                }
            }

            return false;
        }
    }
}
