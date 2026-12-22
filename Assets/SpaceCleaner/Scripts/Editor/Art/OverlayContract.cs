using System.Collections.Generic;
using System.Globalization;
using SpaceCleaner.Gameplay;
using UnityEditor;
using UnityEngine;

namespace SpaceCleaner.EditorTools.Art
{
    /// <summary>
    /// The objective contract every external-art overlay entry must meet (V2.1, owner-approved split of the former single
    /// "LocalPayload" contract). Two kinds, decided by the role, never by an exception list:
    ///
    /// DEBRIS (role "debris…", up to 100 000 instances on screen): unchanged from the old contract —
    ///   every material has base, normal and metal/smooth maps; LOD chain strictly lighter; LOD0 ≤ 1 500 triangles;
    ///   footprint (longest side) within ±12 % of the model it replaces.
    ///
    /// EQUIPMENT and large models (everything else: ship, capsule, drones, equipment, gear; a few to a few dozen instances):
    ///   * a material either carries the pack's textures with a base map, or is a flat-colour material with NO texture at all
    ///     (hard-surface trim); a texture set without a base map is invalid;
    ///   * a normal map is optional (many free packs ship none) but never faked: if present it must be imported as a normal map,
    ///     and the _NORMALMAP keyword must not be on without one;
    ///   * metal/smooth map optional (constants are used then);
    ///   * LOD chain strictly lighter (same as debris);
    ///   * LOD0 budget by on-screen count: hero models (ONE instance: the ship exterior and interior, capsule exterior and stages, salvage
    ///     vessels, hulk sites) ≤ 200 000 (V2.3: the owner-approved Cargo Spaceship is 187 949 triangles and must not be simplified without need;
    ///     measured cost against the 14 000-triangle V2.2 hull: −1.0 FPS / +0.1 ms at 100 000 objects, docs/V23_PERFORMANCE.md; the budget was
    ///     40 000 before), repeated equipment (drones up to 25 at once, buoys, containers, crates, terminals) ≤ 10 000, small gear ≤ 5 000 triangles;
    ///   * footprint within ±12 % of the model it replaces (same as debris) when such a model exists.
    /// Licence data stays enforced elsewhere (sourceId must be present for the credits).
    /// </summary>
    public static class OverlayContract
    {
        public const int DebrisLod0Budget = 1500;
        public const int HeroLod0Budget = 200000;
        public const int EquipmentLod0Budget = 10000;
        public const int GearLod0Budget = 5000;
        public const float FootprintTolerance = 0.12f;

        public static bool IsDebris(string role) => role != null && role.StartsWith("debris", System.StringComparison.Ordinal);

        public static int Lod0Budget(string role)
        {
            if (IsDebris(role))
            {
                return DebrisLod0Budget;
            }

            // hero = unique large vessels and hulks (one to a few on screen): the player ship, the capsule and its stages,
            // salvage vessels and hulk sites of the world
            if (role != null && (role == "ship:exterior" || role == "ship:interior" || role.StartsWith("ship:stage", System.StringComparison.Ordinal)
                                 || role.StartsWith("capsule:exterior", System.StringComparison.Ordinal) || role.StartsWith("capsule:stage", System.StringComparison.Ordinal)
                                 || role.StartsWith("vessel:", System.StringComparison.Ordinal) || role.StartsWith("site:", System.StringComparison.Ordinal)))
            {
                return HeroLod0Budget;
            }

            if (role != null && role.StartsWith("gear:", System.StringComparison.Ordinal))
            {
                return GearLod0Budget;
            }

            return EquipmentLod0Budget;
        }

        public static int Tris(Mesh m)
        {
            int t = 0;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                t += (int)(m.GetIndexCount(s) / 3);
            }

            return t;
        }

        /// <summary>True when the texture is an imported normal map (editor import settings); runtime-created textures count as not a normal map.</summary>
        public static bool IsImportedNormalMap(Texture t)
        {
            if (t == null)
            {
                return false;
            }

            string path = AssetDatabase.GetAssetPath(t);
            var imp = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as TextureImporter;
            return imp != null && imp.textureType == TextureImporterType.NormalMap;
        }

        /// <summary>
        /// Every rule the entry breaks (empty = it meets the contract). <paramref name="replaced"/> is the model it replaces
        /// (null when the role is new); <paramref name="isNormalMap"/> decides whether a texture is a real normal map.
        /// </summary>
        public static List<string> Violations(ExternalArtOverlay.Entry e, Mesh replaced, System.Func<Texture, bool> isNormalMap = null)
        {
            isNormalMap ??= IsImportedNormalMap;
            var v = new List<string>();
            string id = e.registryId ?? e.label ?? e.role;
            if (string.IsNullOrEmpty(e.role))
            {
                v.Add(id + ": no role");
                return v;
            }

            if (string.IsNullOrEmpty(e.sourceId))
            {
                v.Add(id + ": no source id (credits / licence trail)");
            }

            if (e.variants == null || e.variants.Length == 0)
            {
                v.Add(id + ": no variants");
                return v;
            }

            bool debris = IsDebris(e.role);
            int budget = Lod0Budget(e.role);
            for (int vi = 0; vi < e.variants.Length; vi++)
            {
                var vr = e.variants[vi];
                string tag = id + " V" + vi;
                if (vr.lods == null || vr.lods.Length == 0 || vr.lods[0] == null)
                {
                    v.Add(tag + ": no LOD0 mesh");
                    continue;
                }

                int prev = int.MaxValue;
                foreach (var m in vr.lods)
                {
                    if (m == null)
                    {
                        v.Add(tag + ": null LOD mesh");
                        continue;
                    }

                    int t = Tris(m);
                    if (t >= prev)
                    {
                        v.Add(tag + ": LOD not lighter than the previous (" + t + " ≥ " + prev + ")");
                    }

                    prev = t;
                    if (vr.materials == null || vr.materials.Length != m.subMeshCount)
                    {
                        v.Add(tag + ": needs one material per sub-mesh");
                    }
                }

                int lod0 = Tris(vr.lods[0]);
                if (lod0 > budget)
                {
                    v.Add(tag + ": LOD0 " + lod0 + " triangles > " + (debris ? "mass-debris" : "equipment") + " budget " + budget);
                }

                foreach (var mat in vr.materials ?? new Material[0])
                {
                    if (mat == null)
                    {
                        v.Add(tag + ": null material");
                        continue;
                    }

                    var baseMap = mat.GetTexture("_BaseMap");
                    var bump = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
                    var metal = mat.HasProperty("_MetallicGlossMap") ? mat.GetTexture("_MetallicGlossMap") : null;
                    if (debris)
                    {
                        if (baseMap == null) v.Add(tag + " " + mat.name + ": base map missing (debris)");
                        if (bump == null) v.Add(tag + " " + mat.name + ": normal map missing (debris)");
                        if (metal == null) v.Add(tag + " " + mat.name + ": metal/smooth map missing (debris)");
                    }
                    else
                    {
                        bool anyTexture = baseMap != null || bump != null || metal != null;
                        if (anyTexture && baseMap == null)
                        {
                            v.Add(tag + " " + mat.name + ": textured material without a base map");
                        }
                    }

                    if (bump != null && !isNormalMap(bump))
                    {
                        v.Add(tag + " " + mat.name + ": the normal slot holds a texture that is not imported as a normal map (fake normal)");
                    }

                    if (bump == null && mat.IsKeywordEnabled("_NORMALMAP"))
                    {
                        v.Add(tag + " " + mat.name + ": _NORMALMAP enabled without a normal map");
                    }
                }
            }

            if (replaced != null && e.variants[0].lods != null && e.variants[0].lods.Length > 0 && e.variants[0].lods[0] != null)
            {
                var ob = replaced.bounds.size;
                var nb = e.variants[0].lods[0].bounds.size;
                float o = Mathf.Max(ob.x, ob.y, ob.z), n = Mathf.Max(nb.x, nb.y, nb.z);
                if (Mathf.Abs(o - n) > o * FootprintTolerance)
                {
                    v.Add(id + ": footprint " + (n / Mathf.Max(o, 1e-6f) * 100f).ToString("0", CultureInfo.InvariantCulture) + " % of the replaced model ("
                          + n.ToString("0.0", CultureInfo.InvariantCulture) + " vs " + o.ToString("0.0", CultureInfo.InvariantCulture) + " m), allowed ±12 %");
                }
            }
            else if (replaced == null && debris)
            {
                v.Add(id + ": the debris role must exist in the current art (nothing is invented)");
            }

            return v;
        }
    }
}
