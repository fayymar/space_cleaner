using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>What a compass marker stands for (decides colour, shape and priority).</summary>
    public enum NavTargetKind
    {
        Capsule = 0,
        MotherShip = 1,
        Cluster = 2,
        Wreck = 3,
        Component = 4,
        Experimental = 5,
        Selected = 6,
        Beacon = 7,
        Station = 8,
        Vessel = 9,
        Hazard = 10,
        Story = 11,
        Container = 12,

        /// <summary>A tracked quest pointing to another sector.</summary>
        Quest = 13,

        /// <summary>The search area of an intercepted SOS / mysterious signal.</summary>
        Signal = 14,

        /// <summary>A located or found exploration site that still holds a find.</summary>
        Site = 15,
    }

    /// <summary>One navigation target in world space (plain data, filled by the runtime from existing registries).</summary>
    public struct NavTarget
    {
        public NavTargetKind Kind;
        public Float3 Position;

        /// <summary>Stable key (kind + index), so a marker keeps its widget between frames and fades smoothly.</summary>
        public long Key;

        /// <summary>Name shown for important targets (null = icon only).</summary>
        public string Label;

        /// <summary>Clusters: share still floating (0..1); else -1.</summary>
        public float Remaining;

        /// <summary>Extra urgency (critical oxygen makes the capsule shout).</summary>
        public bool Urgent;
    }

    /// <summary>A target placed on the strip: where, how far, above or below, and whether it was merged or pinned to an edge.</summary>
    public struct CompassPlacement
    {
        public NavTarget Target;

        /// <summary>Horizontal position on the strip, -1 (left end) … +1 (right end).</summary>
        public float X;

        public float Distance;

        /// <summary>Degrees above (+) or below (−) the player's horizontal plane in the sector frame.</summary>
        public float Elevation;

        /// <summary>Outside the visible span: drawn as a pointer at the end of the strip.</summary>
        public bool Pinned;

        /// <summary>Lower-priority markers hidden behind this one (shown as "+N").</summary>
        public int Merged;

        public bool ShowLabel;
        public int Priority;
    }

    /// <summary>
    /// M14.1 Orbital Compass maths, in the sector's own frame: azimuth 0° = +Z of the sector (the axis the ship and the
    /// sectors are laid out along), growing clockwise towards +X, like a heading. The heading comes from the player's yaw,
    /// which never flips when looking straight up or down (there is no roll), so the strip never spins.
    /// </summary>
    public static class CompassMath
    {
        /// <summary>Degrees above / below that count as "above" or "below" (arrow on the marker).</summary>
        public const float VerticalThreshold = 12f;

        /// <summary>Azimuth of a direction in the sector frame, 0..360.</summary>
        public static float Azimuth(Float3 from, Float3 to)
        {
            float dx = to.X - from.X, dz = to.Z - from.Z;
            if (dx * dx + dz * dz < 1e-8f)
            {
                return 0f;
            }

            return Wrap360((float)(Math.Atan2(dx, dz) * 180.0 / Math.PI));
        }

        /// <summary>Elevation of a target above the horizontal plane through the viewer, −90..90.</summary>
        public static float Elevation(Float3 from, Float3 to)
        {
            float dx = to.X - from.X, dy = to.Y - from.Y, dz = to.Z - from.Z;
            float h = (float)Math.Sqrt(dx * dx + dz * dz);
            return (float)(Math.Atan2(dy, Math.Max(1e-4f, h)) * 180.0 / Math.PI);
        }

        /// <summary>Signed angle from the heading to the azimuth, −180..180 (positive = to the right).</summary>
        public static float Relative(float heading, float azimuth)
        {
            float d = Wrap360(azimuth - heading);
            return d > 180f ? d - 360f : d;
        }

        public static float Wrap360(float a)
        {
            a %= 360f;
            return a < 0f ? a + 360f : a;
        }

        /// <summary>Heading text: "045°".</summary>
        public static string HeadingText(float heading) => ((int)Math.Round(Wrap360(heading)) % 360).ToString("000", System.Globalization.CultureInfo.InvariantCulture) + "°";

        /// <summary>Default priority of a kind (higher wins a crowded spot; the capsule is always first).</summary>
        public static int PriorityOf(NavTargetKind k, bool urgent)
        {
            switch (k)
            {
                case NavTargetKind.Capsule: return urgent ? 120 : 100;
                case NavTargetKind.Selected: return 95;
                case NavTargetKind.Quest: return urgent ? 93 : 88;
                case NavTargetKind.Hazard: return 90;
                case NavTargetKind.Site: return 86;
                case NavTargetKind.Signal: return 78;
                case NavTargetKind.Experimental: return 85;
                case NavTargetKind.Component: return 80;
                case NavTargetKind.Story: return 75;
                case NavTargetKind.MotherShip: return 70;
                case NavTargetKind.Container: return 55;
                case NavTargetKind.Station: return 50;
                case NavTargetKind.Vessel: return 48;
                case NavTargetKind.Beacon: return 45;
                case NavTargetKind.Wreck: return 30;
                default: return 20; // clusters
            }
        }

        /// <summary>Kinds whose name is worth a label on the strip.</summary>
        public static bool Important(NavTargetKind k)
            => k == NavTargetKind.Capsule || k == NavTargetKind.Selected || k == NavTargetKind.Component || k == NavTargetKind.Experimental
               || k == NavTargetKind.Story || k == NavTargetKind.MotherShip || k == NavTargetKind.Hazard
               || k == NavTargetKind.Quest || k == NavTargetKind.Signal || k == NavTargetKind.Site;

        /// <summary>
        /// Places targets on a strip that shows ±<paramref name="halfSpan"/> degrees around the heading. Targets beyond
        /// <paramref name="range"/> metres are dropped (the capsule and the ship never). Off-span targets of high
        /// priority are pinned to the nearest end; the rest off-span are dropped. Markers closer than
        /// <paramref name="minGap"/> (strip units) collapse into the higher-priority one ("+N"); at most
        /// <paramref name="maxMarkers"/> survive; labels go to important targets only, never two closer than
        /// <paramref name="labelGap"/>. Output is ordered by priority (highest first). Allocation-free with a reused list.
        /// </summary>
        public static void Place(Float3 viewer, float heading, IReadOnlyList<NavTarget> targets, float halfSpan, float range,
            float minGap, float labelGap, int maxMarkers, List<CompassPlacement> result)
        {
            result.Clear();
            for (int i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                float dist = (t.Position - viewer).Magnitude;
                bool always = t.Kind == NavTargetKind.Capsule || t.Kind == NavTargetKind.MotherShip || t.Kind == NavTargetKind.Selected;
                if (!always && dist > range)
                {
                    continue;
                }

                float rel = Relative(heading, Azimuth(viewer, t.Position));
                int priority = PriorityOf(t.Kind, t.Urgent);
                bool pinned = Math.Abs(rel) > halfSpan;
                if (pinned && priority < 70)
                {
                    continue; // only high-priority targets get an edge pointer
                }

                result.Add(new CompassPlacement
                {
                    Target = t,
                    X = Math.Max(-1f, Math.Min(1f, rel / halfSpan)),
                    Distance = dist,
                    Elevation = Elevation(viewer, t.Position),
                    Pinned = pinned,
                    Priority = priority,
                });
            }

            result.Sort((a, b) => a.Priority != b.Priority ? b.Priority.CompareTo(a.Priority) : a.Distance.CompareTo(b.Distance));

            // merge crowded markers into the stronger one, nearest first among equals
            for (int i = 0; i < result.Count; i++)
            {
                for (int j = result.Count - 1; j > i; j--)
                {
                    if (Math.Abs(result[j].X - result[i].X) < minGap && result[j].Pinned == result[i].Pinned)
                    {
                        var keep = result[i];
                        keep.Merged += 1 + result[j].Merged;
                        result[i] = keep;
                        result.RemoveAt(j);
                    }
                }
            }

            if (result.Count > maxMarkers)
            {
                result.RemoveRange(maxMarkers, result.Count - maxMarkers);
            }

            // labels: important targets, highest priority first, never overlapping another label
            for (int i = 0; i < result.Count; i++)
            {
                if (!Important(result[i].Target.Kind) || string.IsNullOrEmpty(result[i].Target.Label))
                {
                    continue;
                }

                bool free = true;
                for (int j = 0; j < i && free; j++)
                {
                    free = !result[j].ShowLabel || Math.Abs(result[j].X - result[i].X) >= labelGap;
                }

                if (free)
                {
                    var p = result[i];
                    p.ShowLabel = true;
                    result[i] = p;
                }
            }
        }

        /// <summary>"85 m", "1.2 km" (invariant digits; the unit word comes from the UI language).</summary>
        public static string Distance(float metres, string m, string km)
        {
            if (metres < 1000f)
            {
                return ((int)Math.Round(metres)).ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + m;
            }

            return (metres / 1000f).ToString(metres < 10000f ? "0.0" : "0", System.Globalization.CultureInfo.InvariantCulture) + " " + km;
        }
    }
}
