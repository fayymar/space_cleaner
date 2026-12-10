using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>Tools in the hotbar. The number key is the value + 1 (1 = hands, 2 = magnet, 3 = cutter).</summary>
    public enum ToolKind
    {
        /// <summary>Always available: E / left mouse button picks up one piece.</summary>
        Hands = 0,

        /// <summary>Hold the left mouse button: small debris in a cone in front of the player flies into the cargo.</summary>
        Magnet = 1,

        /// <summary>Hold the left mouse button on a glowing attachment point of a large wreck to cut it.</summary>
        Cutter = 2,
    }

    public enum CutOutcome
    {
        /// <summary>The point is being cut; progress grew.</summary>
        Cutting = 0,

        /// <summary>The point was cut through and its part floats free.</summary>
        PointCut = 1,

        /// <summary>The last point was cut: the wreck fell apart completely.</summary>
        WreckDestroyed = 2,

        NoCutter = 3,
        ToolNotSelected = 4,
        AlreadyCut = 5,
        InvalidTarget = 6,

        /// <summary>The wreck lies in a sector that is not open yet (M4).</summary>
        SectorLocked = 7,
    }

    /// <summary>What one finished cut released.</summary>
    public readonly struct WreckCutResult
    {
        public readonly int WreckId;
        public readonly int PointIndex;

        /// <summary>Debris ids that became free (the part; plus the core when the wreck fell apart).</summary>
        public readonly IReadOnlyList<int> ReleasedIds;

        public readonly bool WreckDestroyed;

        public WreckCutResult(int wreckId, int pointIndex, IReadOnlyList<int> releasedIds, bool wreckDestroyed)
        {
            WreckId = wreckId;
            PointIndex = pointIndex;
            ReleasedIds = releasedIds;
            WreckDestroyed = wreckDestroyed;
        }
    }

    /// <summary>Geometry of the magnet, independent of the engine so it can be tested.</summary>
    public static class MagnetMath
    {
        /// <summary>
        /// True when <paramref name="point"/> is within <paramref name="range"/> of <paramref name="origin"/>
        /// and at most <paramref name="halfAngleDegrees"/> away from the <paramref name="forward"/> direction.
        /// </summary>
        public static bool InCone(Float3 origin, Float3 forward, Float3 point, float range, float halfAngleDegrees)
        {
            Float3 to = point - origin;
            float sqr = to.SqrMagnitude;
            if (sqr > range * range)
            {
                return false;
            }

            if (sqr < 1e-6f)
            {
                return true;
            }

            float forwardLength = forward.Magnitude;
            if (forwardLength < 1e-6f)
            {
                return false;
            }

            double cos = Float3.Dot(to, forward) / (Math.Sqrt(sqr) * forwardLength);
            return cos >= Math.Cos(halfAngleDegrees * Math.PI / 180.0);
        }

        /// <summary>One frame of pulling: moves at most <paramref name="speed"/>·<paramref name="deltaSeconds"/> towards the target.</summary>
        public static Float3 PullStep(Float3 position, Float3 target, float speed, float deltaSeconds)
            => Float3.MoveTowards(position, target, Math.Max(0f, speed * deltaSeconds));
    }
}
