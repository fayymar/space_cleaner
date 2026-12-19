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
        }

        public Entry[] entries = new Entry[0];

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
        public static bool Allows(Entry e)
        {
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
