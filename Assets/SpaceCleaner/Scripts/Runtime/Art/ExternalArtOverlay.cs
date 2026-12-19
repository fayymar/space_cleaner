using System;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// External Assets First: ready-made third-party meshes (Poly Haven CC0, Sketchfab CC BY, ...) that replace the art of
    /// whole <see cref="ArtLibrary"/> families (same role string, same footprint, own PBR materials). Built by
    /// Tools/ExternalAssets + "Space Cleaner/Art/External Assets/Build Overlay" into the git-ignored
    /// Art/External/Resources/SpaceCleanerExternalArt.asset. Missing asset (clean checkout) = nothing changes: the game
    /// always runs on the Asset Factory art. Purely visual: gameplay never reads it.
    /// Command line <c>-sc-ext 0</c> disables it (A/B measurements), <c>-sc-ext 1</c> (default) enables it.
    /// </summary>
    public sealed class ExternalArtOverlay : ScriptableObject
    {
        public const string ResourceName = "SpaceCleanerExternalArt";

        [Serializable]
        public sealed class VariantRec
        {
            [Tooltip("LOD0 (closest) first.")] public Mesh[] lods = new Mesh[0];
            [Tooltip("One material per sub-mesh of the meshes above (the pack's own PBR set).")] public Material[] materials = new Material[0];
        }

        [Serializable]
        public sealed class Entry
        {
            public string registryId;
            [Tooltip("ArtLibrary role this entry replaces, e.g. debrisv:wire:Debris_MechPipe.")] public string role;
            public string sourceId;
            public string label;
            public VariantRec[] variants = new VariantRec[0];

            [Tooltip("Vessel hulls only: the hull has inner parts that cross the interior, so it draws only its shadow while the camera is inside (ExteriorCulling). False for a hull fitted around the interior (Tools/ExternalAssets/ea_fit_hull.py).")]
            public bool hideFromInside;

            [Tooltip("Capsule hulls only (full pass D): capsule-local x of the docking face (outer face of the side-hatch portal); 0 = the Asset Factory hull's geometry.")]
            public float dockFaceX;

            [Tooltip("Capsule hulls only: capsule-local x of the hull's flat side next to the hatch (outer lenses / panel sit on it).")]
            public float hullSideX;

            [Tooltip("Vessel hulls fitted around the interior: the LOD0 mesh also becomes a static MeshCollider, so nothing passes through the visible hull.")]
            public bool collider;
        }

        public Entry[] entries = new Entry[0];

        /// <summary>
        /// First-person hands from a ready-made model (Tools/ExternalAssets/ea_robohand.py): two skinned rigs with the
        /// EvaHandRig bone names, their material and the per-finger flex axes measured on that model.
        /// </summary>
        [Serializable]
        public sealed class HandRigRec
        {
            public string sourceId;
            public string label = "Hands_RoboHand";
            public GameObject right;
            public GameObject left;
            public Material material;
            [Tooltip("Flex axis per finger (thumb..pinky) in RIGHT hand-root space; empty = the old glove's axes.")]
            public Vector3[] flexAxesRight = new Vector3[0];
            public Vector3 thumbTwistAxisRight;
        }

        public HandRigRec hands;

        /// <summary>
        /// New ready-made content that replaces nothing (e.g. the processing bay, role "bay:..."). Kept apart from
        /// <see cref="entries"/>, which by contract only re-skin roles that already exist in the Asset Factory art.
        /// </summary>
        public Entry[] extras = new Entry[0];

        /// <summary>The allowed extra of a role in the active overlay, or null.</summary>
        public static Entry ActiveExtra(string role)
        {
            var o = Active;
            if (o == null || o.extras == null)
            {
                return null;
            }

            foreach (var e in o.extras)
            {
                if (e != null && e.role == role && e.variants != null && e.variants.Length > 0 && Allows(e))
                {
                    return e;
                }
            }

            return null;
        }

        /// <summary>The overlay's hands when present and allowed (<c>-sc-ext-only</c>), else null.</summary>
        public static HandRigRec ActiveHands
        {
            get
            {
                var o = Active;
                if (o == null || o.hands == null || o.hands.right == null || o.hands.left == null)
                {
                    return null;
                }

                return Allows(new Entry { label = o.hands.label }) ? o.hands : null;
            }
        }

        private static ExternalArtOverlay _active;
        private static bool _loaded;
        private static bool _enabled = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ReadCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-sc-ext")
                {
                    _enabled = args[i + 1] != "0";
                }

                if (args[i] == "-sc-ext-only")
                {
                    _only = args[i + 1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                }

                if (args[i] == "-sc-variant")
                {
                    foreach (string kv in args[i + 1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int eq = kv.IndexOf('=');
                        if (eq > 0)
                        {
                            Variants[kv.Substring(0, eq)] = kv.Substring(eq + 1);
                        }
                    }
                }
            }
        }

        /// <summary>The overlay in Resources, or null (disabled, or no payload built on this machine).</summary>
        public static ExternalArtOverlay Active
        {
            get
            {
                if (!_enabled)
                {
                    return null;
                }

                if (!_loaded)
                {
                    _active = Resources.Load<ExternalArtOverlay>(ResourceName);
                    _loaded = true;
                }

                return _active;
            }
        }

        public static bool Enabled => _enabled;

        private static string[] _only;

        /// <summary>
        /// Diagnostics / owner A/B: <c>-sc-ext-only Capsule_,Ship_Exterior</c> keeps only the families whose label starts with
        /// one of the prefixes (everything else falls back to the Asset Factory art). No argument = every family.
        /// </summary>
        /// <summary>
        /// Visual-acceptance alternatives: a family labelled <c>Name@Variant</c> is used only when chosen with
        /// <c>-sc-variant Name=Variant</c> (several: comma-separated). Families without '@' are the defaults; a chosen
        /// variant replaces the default of the same role (the role index takes the first allowed entry).
        /// </summary>
        public static readonly System.Collections.Generic.Dictionary<string, string> Variants =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Is this entry hidden by the variant choice (an alternative not chosen, or a default whose alternative is)?</summary>
        public static bool VariantHidden(Entry e, Entry[] all)
        {
            if (e == null || string.IsNullOrEmpty(e.label))
            {
                return false;
            }

            int at = e.label.IndexOf('@');
            if (at > 0)
            {
                return !(Variants.TryGetValue(e.label.Substring(0, at), out var v) && v == e.label.Substring(at + 1));
            }

            // a default is hidden when a chosen alternative exists for the same role
            if (all != null)
            {
                foreach (var o in all)
                {
                    if (o != null && o != e && o.role == e.role && !string.IsNullOrEmpty(o.label) && o.label.IndexOf('@') > 0 && !VariantHidden(o, null))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool Allows(Entry e)
        {
            if (e != null && VariantHidden(e, Active != null ? Active.entries : null))
            {
                return false;
            }

            if (_only == null || e == null)
            {
                return true;
            }

            foreach (var p in _only)
            {
                if (!string.IsNullOrEmpty(e.label) && e.label.StartsWith(p, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Tests and A/B tools: turn the overlay on/off and rebuild the library's role index.</summary>
        public static void SetEnabled(bool on)
        {
            _enabled = on;
            ArtLibrary.Active?.InvalidateCache();
        }

        /// <summary>Tests can inject an overlay (or null for none).</summary>
        public static void OverrideActive(ExternalArtOverlay overlay)
        {
            _active = overlay;
            _loaded = true;
            ArtLibrary.Active?.InvalidateCache();
        }

        public static void ResetActive()
        {
            _active = null;
            _loaded = false;
            ArtLibrary.Active?.InvalidateCache();
        }
    }
}
