using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Index of the art produced by the Asset Factory (Tools/AssetFactory): mesh variants and LODs per
    /// game role, plus the shared materials. Built by the editor menu "Space Cleaner → Art → Rebuild Art
    /// Library" (ArtLibraryBuilder) into Resources/SpaceCleanerArt.asset; never edited by hand.
    ///
    /// Purely visual: gameplay never reads it. When the asset is missing (or a role has no art yet) every
    /// caller falls back to the procedural prototype meshes, so the game always runs.
    ///
    /// Roles: "debris:&lt;type index&gt;", "wreck_body:&lt;wreck type index&gt;", "tool:magnet", "tool:cutter",
    /// "drone:&lt;tier&gt;", "capsule:exterior", ... (see Tools/AssetFactory/generators).
    /// </summary>
    [CreateAssetMenu(menuName = "Space Cleaner/Art Library", fileName = "SpaceCleanerArt")]
    public sealed class ArtLibrary : ScriptableObject
    {
        public const string ResourcePath = "SpaceCleanerArt";

        [Serializable]
        public sealed class Variant
        {
            [Tooltip("LOD0 (closest) first.")] public Mesh[] Lods = new Mesh[0];

            [Tooltip("A11: unique baked PBR material of a hero model (null = shared atlas).")]
            public Material Hero;

            [Tooltip("External Assets First: the pack's own PBR materials, one per sub-mesh (null = use Hero/atlas).")]
            public Material[] Materials;

            public Mesh Lod(int level)
            {
                if (Lods == null || Lods.Length == 0)
                {
                    return null;
                }

                return Lods[Mathf.Clamp(level, 0, Lods.Length - 1)];
            }
        }

        [Serializable]
        public sealed class Family
        {
            public string Name;
            public string Role;
            public Variant[] Variants = new Variant[0];
        }

        [Tooltip("Shared URP Lit material using the factory atlas (almost every model).")]
        public Material Atlas;

        [Tooltip("Transparent glass (second sub-mesh of models with windows).")]
        public Material Glass;

        public List<Family> Families = new List<Family>();

        [Header("Environment (A6)")]
        public Material Skybox;
        public Material Earth;
        public Material Atmosphere;
        public Material SunGlow;
        [Tooltip("Global look: bloom, tonemapping, colour grading, vignette.")]
        public UnityEngine.Rendering.VolumeProfile PostProfile;
        [Tooltip("Per-sector grading blended by distance (index = sector index).")]
        public UnityEngine.Rendering.VolumeProfile[] SectorProfiles = new UnityEngine.Rendering.VolumeProfile[0];

        [Header("Rigged collector drone (V2.4)")]
        [Tooltip("Mech Drone (Art/Models/Rigged/Drone_Mech.fbx) with its looping hover clip.")]
        public GameObject DroneRig;
        public Material DroneMaterial;

        [Header("Rigged gloves (A11)")]
        [Tooltip("Skinned right hand (Art/Models/Rigged/RoboHandRight.fbx), bones driven by ToolViewModel.")]
        public GameObject HandRightRig;
        public GameObject HandLeftRig;

        /// <summary>A11: warm grading blended in while the camera is inside the capsule or the ship.</summary>
        public UnityEngine.Rendering.VolumeProfile InteriorProfile;

        [Header("UI (A8)")]
        [Tooltip("Play Regular (SIL Open Font License, Art/Fonts/OFL.txt).")]
        public Font UiFont;
        public Font UiFontBold;

        [Header("Effects (A7)")]
        public Material FxGlow;
        public Material FxBeamMagnet;
        public Material FxBeamCutter;
        public Material FxSpark;
        public Material FxRing;
        public Material FxPuff;

        [Header("Debris highlight (A12)")]
        [Tooltip("Instanced Fresnel contour drawn over interactive debris (SC_HighlightRim.shader).")]
        public Material HighlightRim;
        [Tooltip("Instanced long-range halo of interactive debris (SC_HighlightHalo.shader).")]
        public Material HighlightHalo;

        [Header("Capsule side hatch (A12)")]
        [Tooltip("Unlit emissive material of the hatch status lenses (tinted per state with a property block).")]
        public Material HatchLens;

        [Header("Scanner and holograms (M12)")]
        [Tooltip("Scanner pulse: translucent shell + surface sweep from the depth texture (SC_ScanPulse.shader).")]
        public Material ScanPulse;
        [Tooltip("Additive hologram (SC_Hologram.shader), tinted per object with a property block.")]
        public Material Hologram;
        [Tooltip("Hologram with the Earth map as a mask (continents).")]
        public Material HologramEarth;

        [Header("Gloves (A12)")]
        [Tooltip("Unique PBR material of the hands (Art/Textures/Hero/Gear_RoboHand_*); null = atlas.")]
        public Material HandMaterial;

        [Tooltip("Cloth of the suit sleeve behind the left forearm (Art/Textures/Hero/Gear_Hand_*).")]
        public Material SleeveMaterial;

        [NonSerialized] private Dictionary<string, Family> _byRole;
        [NonSerialized] private Material[] _atlasOnly;
        [NonSerialized] private Material[] _atlasGlass;

        private static ArtLibrary _active;
        private static bool _loaded;

        /// <summary>The library in Resources, or null when no art has been built (fallback visuals).</summary>
        public static ArtLibrary Active
        {
            get
            {
                if (!_loaded)
                {
                    _active = Resources.Load<ArtLibrary>(ResourcePath);
                    _loaded = true;
                }

                return _active;
            }
        }

        /// <summary>Tests can force the fallback visuals (null) or a specific library.</summary>
        public static void OverrideActive(ArtLibrary library)
        {
            _active = library;
            _loaded = true;
        }

        /// <summary>Forget the cached library (after a rebuild in the editor).</summary>
        public static void ResetActive()
        {
            _active = null;
            _loaded = false;
        }

        public Family Find(string role)
        {
            if (_byRole == null)
            {
                _byRole = new Dictionary<string, Family>();
                foreach (var f in EffectiveFamilies())
                {
                    if (f != null && !string.IsNullOrEmpty(f.Role) && f.Variants != null && f.Variants.Length > 0)
                    {
                        _byRole[f.Role] = f;
                    }
                }

                MergeDebrisVariants();
            }

            return _byRole.TryGetValue(role, out var family) ? family : null;
        }

        private static string[] _debrisTypeIds;

        /// <summary>
        /// M14: the debris type ids of the running config, in index order. The visual families of the M14 Asset Factory
        /// ("debrisv:&lt;typeId&gt;:&lt;Family&gt;": fuel-tank shards, bent panels, cable bundles…) are added to the variants of
        /// "debris:&lt;index&gt;", so every piece of a type picks one of all its looks by its id (deterministic).
        /// </summary>
        public static void RegisterDebrisTypes(IReadOnlyList<string> typeIds)
        {
            var ids = new string[typeIds?.Count ?? 0];
            for (int i = 0; i < ids.Length; i++)
            {
                ids[i] = typeIds[i];
            }

            bool same = _debrisTypeIds != null && _debrisTypeIds.Length == ids.Length;
            for (int i = 0; same && i < ids.Length; i++)
            {
                same = _debrisTypeIds[i] == ids[i];
            }

            if (!same)
            {
                _debrisTypeIds = ids;
                if (_active != null)
                {
                    _active.InvalidateCache();
                }
            }
        }

        private void MergeDebrisVariants()
        {
            if (_debrisTypeIds == null)
            {
                return;
            }

            for (int i = 0; i < _debrisTypeIds.Length; i++)
            {
                string prefix = "debrisv:" + _debrisTypeIds[i] + ":";
                var extra = new List<Variant>();
                foreach (var f in EffectiveFamilies())
                {
                    if (f?.Role != null && f.Variants != null && f.Role.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        extra.AddRange(f.Variants);
                    }
                }

                if (extra.Count == 0)
                {
                    continue;
                }

                string role = DebrisRole(i);
                var merged = new Family { Name = "merged_" + role, Role = role };
                var all = new List<Variant>();
                if (_byRole.TryGetValue(role, out var basic))
                {
                    all.AddRange(basic.Variants);
                }

                all.AddRange(extra);
                merged.Variants = all.ToArray();
                _byRole[role] = merged;
            }
        }

        public void InvalidateCache()
        {
            _effective = null;
            _byRole = null;
            _atlasOnly = null;
            _atlasGlass = null;
            _hero = null;
        }

        /// <summary>Deterministic variant choice from an id (same piece → same look in every session).</summary>
        public static int VariantIndex(int id, int count)
        {
            if (count <= 1)
            {
                return 0;
            }

            unchecked
            {
                uint h = (uint)id * 2654435761u;
                h ^= h >> 15;
                return (int)(h % (uint)count);
            }
        }

        /// <summary>Mesh of a role for an id at a LOD level, or null when there is no art.</summary>
        public Mesh MeshFor(string role, int id, int lod = 0)
        {
            var f = Find(role);
            if (f == null)
            {
                return null;
            }

            var v = f.Variants[VariantIndex(id, f.Variants.Length)];
            return v != null ? v.Lod(lod) : null;
        }

        public int VariantCount(string role)
        {
            var f = Find(role);
            return f != null ? f.Variants.Length : 0;
        }

        public Mesh VariantMesh(string role, int variant, int lod = 0)
        {
            var f = Find(role);
            if (f == null || f.Variants.Length == 0)
            {
                return null;
            }

            var v = f.Variants[Mathf.Clamp(variant, 0, f.Variants.Length - 1)];
            return v != null ? v.Lod(lod) : null;
        }

        /// <summary>Materials for a mesh: atlas, plus glass on the second sub-mesh.</summary>
        public Material[] MaterialsFor(Mesh mesh)
        {
            if (mesh != null && HeroMaterials().TryGetValue(mesh, out var hero))
            {
                return hero;
            }

            if (mesh != null && mesh.subMeshCount > 1 && Glass != null)
            {
                return _atlasGlass ?? (_atlasGlass = new[] { Atlas, Glass });
            }

            return _atlasOnly ?? (_atlasOnly = new[] { Atlas });
        }

        /// <summary>A11: hero meshes (every LOD of a variant with a baked material) → their material set.</summary>
        private Dictionary<Mesh, Material[]> HeroMaterials()
        {
            if (_hero != null)
            {
                return _hero;
            }

            _hero = new Dictionary<Mesh, Material[]>();
            foreach (var f in EffectiveFamilies())
            {
                if (f?.Variants == null)
                {
                    continue;
                }

                foreach (var v in f.Variants)
                {
                    if (v?.Lods != null && v.Materials != null && v.Materials.Length > 0)
                    {
                        foreach (var m in v.Lods)
                        {
                            if (m != null)
                            {
                                _hero[m] = v.Materials;
                            }
                        }

                        continue;
                    }

                    if (v?.Hero == null || v.Lods == null)
                    {
                        continue;
                    }

                    foreach (var m in v.Lods)
                    {
                        if (m != null)
                        {
                            _hero[m] = m.subMeshCount > 1 && Glass != null ? new[] { v.Hero, Glass } : new[] { v.Hero };
                        }
                    }
                }
            }

            return _hero;
        }

        [NonSerialized] private Dictionary<Mesh, Material[]> _hero;
        [NonSerialized] private List<Family> _effective;

        /// <summary>
        /// The families the game uses: the built ones, with the roles of the optional <see cref="ExternalArtOverlay"/>
        /// (ready-made external meshes + their own materials) replacing the Asset Factory family of the same role.
        /// Without an overlay this is simply <see cref="Families"/>.
        /// </summary>
        private List<Family> EffectiveFamilies()
        {
            var ov = ExternalArtOverlay.Active;
            if (ov == null || ov.entries == null || ov.entries.Length == 0)
            {
                return Families;
            }

            if (_effective != null)
            {
                return _effective;
            }

            var replacement = new Dictionary<string, Family>();
            foreach (var e in ov.entries)
            {
                if (e == null || string.IsNullOrEmpty(e.role) || e.variants == null || !ExternalArtOverlay.Allows(e))
                {
                    continue;
                }

                var vs = new List<Variant>();
                foreach (var v in e.variants)
                {
                    if (v != null && v.lods != null && v.lods.Length > 0 && v.lods[0] != null)
                    {
                        vs.Add(new Variant { Lods = v.lods, Materials = v.materials });
                    }
                }

                if (vs.Count > 0)
                {
                    replacement[e.role] = new Family { Name = string.IsNullOrEmpty(e.label) ? e.role : e.label, Role = e.role, Variants = vs.ToArray() };
                }
            }

            var list = new List<Family>(Families.Count + replacement.Count);
            var used = new HashSet<string>();
            foreach (var f in Families)
            {
                if (f != null && f.Role != null && replacement.TryGetValue(f.Role, out var rep))
                {
                    list.Add(rep);
                    used.Add(f.Role);
                }
                else
                {
                    list.Add(f);
                }
            }

            foreach (var kv in replacement)
            {
                if (!used.Contains(kv.Key))
                {
                    list.Add(kv.Value);
                }
            }

            _effective = list;
            return list;
        }

        public static string DebrisRole(int typeIndex) => "debris:" + typeIndex;

        public static string WreckBodyRole(int typeIndex) => "wreck_body:" + typeIndex;
    }
}
