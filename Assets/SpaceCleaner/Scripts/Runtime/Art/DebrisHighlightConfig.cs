using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// A12 — Debris Visibility System tuning (separate from the game balance: purely visual). Loaded from
    /// Resources/SpaceCleanerHighlight.asset when present (created by "Rebuild Art Library", never overwritten),
    /// otherwise the defaults below are used. Distances in metres, sizes in reference pixels at 1080p.
    /// </summary>
    [CreateAssetMenu(menuName = "Space Cleaner/Debris Highlight Config", fileName = "SpaceCleanerHighlight")]
    public sealed class DebrisHighlightConfig : ScriptableObject
    {
        public const string ResourcePath = "SpaceCleanerHighlight";

        [Header("Ranges (m)")]
        [Tooltip("Upper limit of the detection range (the player's setting is clamped to it).")]
        public float MaxRange = 140f;
        [Tooltip("Closer than this the highlight is gone (the real model and materials are visible).")]
        public float MinRange = 3f;
        [Tooltip("The close-range contour fades in between MinRange and this distance.")]
        public float RimFadeInEnd = 7f;
        [Tooltip("The contour is at full strength until here, then fades out by RimFadeOutEnd.")]
        public float RimFullUntil = 28f;
        public float RimFadeOutEnd = 55f;
        [Tooltip("The long-range halo fades in between these distances...")]
        public float HaloFadeInStart = 22f;
        public float HaloFadeInEnd = 42f;
        [Tooltip("...and fades out over the last part of the detection range (fraction of the range).")]
        [Range(0.3f, 1f)] public float HaloFadeOutFrom = 0.72f;

        [Header("Look")]
        [Tooltip("Global intensity multiplier (the player's 0–100 % setting scales it, 55 % = 1).")]
        public float Intensity = 1f;
        [Tooltip("Contour width in pixels (1080p reference).")]
        public float OutlinePixels = 2.2f;
        public float AimOutlinePixels = 3.4f;
        [Tooltip("Halo diameter in pixels (1080p reference) at long range.")]
        public float HaloPixels = 15f;
        [Tooltip("Fresnel power of the contour (higher = thinner rim).")]
        public float RimPower = 2.4f;
        public float RimIntensity = 0.95f;
        public float HaloIntensity = 0.36f;
        public float AimBoost = 2.2f;

        [Header("Colours")]
        public Color Collectable = new Color(0.22f, 0.87f, 0.92f);
        public Color Dismantle = new Color(0.96f, 0.47f, 0.13f);
        public Color Rare = new Color(0.98f, 0.78f, 0.36f);
        public Color Aimed = new Color(0.75f, 1f, 1f);

        [Header("Behaviour")]
        [Tooltip("How fast the aimed highlight blends in and out (1/s).")]
        public float TransitionSpeed = 7f;
        [Tooltip("At most this many contours per frame (closest first).")]
        public int MaxRimObjects = 160;
        [Tooltip("At most this many halos per frame (closest first).")]
        public int MaxHalos = 700;

        private static DebrisHighlightConfig _active;

        public static DebrisHighlightConfig Active
        {
            get
            {
                if (_active == null)
                {
                    _active = Resources.Load<DebrisHighlightConfig>(ResourcePath);
                    if (_active == null)
                    {
                        _active = CreateInstance<DebrisHighlightConfig>();
                        _active.hideFlags = HideFlags.DontSave;
                    }
                }

                return _active;
            }
        }

        /// <summary>Contour strength 0..1 at a distance (smooth fade-in near, fade-out far).</summary>
        public float RimWeight(float distance)
        {
            if (distance <= MinRange || distance >= RimFadeOutEnd)
            {
                return 0f;
            }

            float inW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(MinRange, RimFadeInEnd, distance));
            float outW = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(RimFullUntil, RimFadeOutEnd, distance));
            return inW * outW;
        }

        /// <summary>Halo strength 0..1 at a distance for a detection range.</summary>
        public float HaloWeight(float distance, float range)
        {
            if (distance <= HaloFadeInStart || distance >= range)
            {
                return 0f;
            }

            float inW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(HaloFadeInStart, HaloFadeInEnd, distance));
            float outW = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(range * HaloFadeOutFrom, range, distance));
            return inW * outW;
        }
    }
}
