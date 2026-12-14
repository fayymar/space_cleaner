using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>States of a piece for the lock magnet (for tests, HUD and effects).</summary>
    public enum MagnetPieceState
    {
        /// <summary>Not touched by the magnet.</summary>
        Free = 0,

        /// <summary>Just entered the cone this frame and was locked.</summary>
        Captured = 1,

        /// <summary>Locked and chasing the player.</summary>
        Pulling = 2,

        /// <summary>Taken into the cargo.</summary>
        Collected = 3,

        /// <summary>Let go (button released, tool changed, out of hold range, no room, taken by a drone…).</summary>
        Released = 4,
    }

    /// <summary>Why a lock ended (tests and the HUD read it).</summary>
    public enum MagnetReleaseReason
    {
        None = 0,
        ButtonReleased = 1,
        OutOfHoldRange = 2,
        NoLongerInWorld = 3,
        CargoFull = 4,
        Unusable = 5,
    }

    /// <summary>The numbers of the lock magnet for the current tier, resolved once per frame from the balance.</summary>
    public readonly struct MagnetStats
    {
        public readonly float HalfAngleDegrees;
        public readonly float CaptureRange;
        public readonly float HoldRange;
        public readonly int MaxLocked;
        public readonly float BasePullSpeed;
        public readonly float Acceleration;
        public readonly float CatchUpFactor;
        public readonly float MaxPullSpeed;
        public readonly float ArriveRadius;
        public readonly float CollectDistance;

        public MagnetStats(float halfAngle, float captureRange, float holdRange, int maxLocked, float basePullSpeed, float acceleration,
            float catchUpFactor, float maxPullSpeed, float arriveRadius, float collectDistance)
        {
            HalfAngleDegrees = halfAngle;
            CaptureRange = captureRange;
            HoldRange = Math.Max(holdRange, captureRange);
            MaxLocked = Math.Max(1, maxLocked);
            BasePullSpeed = basePullSpeed;
            Acceleration = acceleration;
            CatchUpFactor = Math.Max(1f, catchUpFactor);
            MaxPullSpeed = maxPullSpeed;
            ArriveRadius = Math.Max(0f, arriveRadius);
            CollectDistance = collectDistance;
        }

        /// <summary>Resolves the stats of a magnet tier (1-based) from the balance; tier 0 = no magnet.</summary>
        public static MagnetStats For(ToolSettings tools, int tier)
        {
            var l = tools?.Lock ?? new MagnetLockSettings();
            int i = Math.Max(0, tier - 1);
            float full = Pick(l.ConeFullAngleByTier, i, 90f);
            float range = Pick(tools?.MagnetRangeByTier, i, 9f);
            return new MagnetStats(
                Math.Min(89.5f, full * 0.5f),
                range,
                Pick(l.HoldRangeByTier, i, range * 2f),
                l.MaxLockedByTier != null && l.MaxLockedByTier.Length > 0 ? l.MaxLockedByTier[Math.Min(i, l.MaxLockedByTier.Length - 1)] : 4,
                Pick(tools?.MagnetPullSpeedByTier, i, 5f),
                l.PullAcceleration,
                l.CatchUpFactor,
                l.MaxPullSpeed,
                l.ArriveRadius,
                l.CollectDistance);
        }

        private static float Pick(float[] a, int i, float fallback) => a != null && a.Length > 0 ? a[Math.Min(i, a.Length - 1)] : fallback;
    }

    /// <summary>Engine-free geometry of the lock magnet.</summary>
    public static class MagnetSweep
    {
        /// <summary>Most cone checks one sweep makes (a frame where the player moved very far is still bounded).</summary>
        public const int MaxSteps = 24;

        /// <summary>
        /// True when the point was inside the capture cone at some moment between the previous and the current frame:
        /// the head moved from <paramref name="fromOrigin"/> to <paramref name="toOrigin"/> while the view turned from
        /// <paramref name="fromForward"/> to <paramref name="toForward"/>. Samples are at most a quarter of the range apart,
        /// so fast flight (Shift) cannot jump over a piece between two frames, whatever the frame rate. The cone still
        /// only looks forward: a piece the player never looked at stays free.
        /// </summary>
        public static bool SweptInCone(Float3 fromOrigin, Float3 fromForward, Float3 toOrigin, Float3 toForward, Float3 point,
            float range, float halfAngleDegrees)
        {
            if (MagnetMath.InCone(toOrigin, toForward, point, range, halfAngleDegrees))
            {
                return true;
            }

            float moved = Float3.Distance(fromOrigin, toOrigin);
            double turnCos = Float3.Dot(Norm(fromForward), Norm(toForward));
            double turnDeg = Math.Acos(Math.Max(-1.0, Math.Min(1.0, turnCos))) * 180.0 / Math.PI;
            int byDistance = (int)Math.Ceiling(moved / Math.Max(0.25f, range * 0.25f));
            int byTurn = (int)Math.Ceiling(turnDeg / Math.Max(1.0, halfAngleDegrees * 0.5));
            int steps = Math.Min(MaxSteps, Math.Max(byDistance, byTurn));
            for (int s = 0; s < steps; s++)
            {
                float t = (float)s / Math.Max(1, steps);
                Float3 o = fromOrigin + (toOrigin - fromOrigin) * t;
                Float3 f = Norm(fromForward) * (1f - t) + Norm(toForward) * t;
                if (f.SqrMagnitude < 1e-8f)
                {
                    f = toForward;
                }

                if (MagnetMath.InCone(o, f, point, range, halfAngleDegrees))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// One step of the pull ("arrive" steering): the piece accelerates towards where the player is and how he moves,
        /// faster than him (catch-up), never faster than the limit, and slows down inside the arrive radius. Frame-rate
        /// independent within a few percent (semi-implicit, acceleration-limited).
        /// </summary>
        public static void PullStep(ref Float3 position, ref Float3 velocity, Float3 target, Float3 targetVelocity, in MagnetStats stats, float dt)
        {
            if (!(dt > 0f))
            {
                return;
            }

            Float3 to = target - position;
            float dist = to.Magnitude;
            float playerSpeed = targetVelocity.Magnitude;
            // relative speed wanted: the tier's pull speed plus a share of the player's speed so the piece gains on him
            float closing = Math.Min(stats.MaxPullSpeed, stats.BasePullSpeed + playerSpeed * (stats.CatchUpFactor - 1f) + playerSpeed * 0.15f);
            if (stats.ArriveRadius > 0f && dist < stats.ArriveRadius)
            {
                closing *= Math.Max(0.35f, dist / stats.ArriveRadius);
            }

            Float3 desired = (dist > 1e-5f ? to / dist : Float3.Zero) * closing + targetVelocity;
            Float3 change = desired - velocity;
            float maxChange = (stats.Acceleration + playerSpeed * 2f) * dt;
            velocity = velocity + Float3.ClampMagnitude(change, maxChange);
            Float3 step = velocity * dt;
            // never overshoot the collection point in one step
            if (step.SqrMagnitude >= to.SqrMagnitude && dist > 0f)
            {
                position = target;
                return;
            }

            position = position + step;
        }

        private static Float3 Norm(Float3 v)
        {
            float m = v.Magnitude;
            return m > 1e-6f ? v / m : Float3.Zero;
        }
    }

    /// <summary>
    /// Bookkeeping of the locked pieces: at most <see cref="MagnetStats.MaxLocked"/>, each with its cargo room reserved
    /// (units), so the magnet never chases more than the hold can take. A piece is either locked once or not at all; the
    /// ledger decides the actual collection (the lock never adds anything to the cargo itself).
    /// </summary>
    public sealed class MagnetLockSet
    {
        public struct Entry
        {
            public int Id;
            public long Units;
            public MagnetPieceState State;
            public Float3 Velocity;
        }

        private readonly List<Entry> _entries = new List<Entry>();

        public int Count => _entries.Count;
        public long ReservedUnits { get; private set; }
        public IReadOnlyList<Entry> Entries => _entries;

        /// <summary>Totals since the set was created (tests).</summary>
        public int CapturedTotal { get; private set; }
        public int CollectedTotal { get; private set; }
        public MagnetReleaseReason LastReleaseReason { get; private set; }

        public bool Contains(int id) => IndexOf(id) >= 0;

        public int IndexOf(int id)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        public Entry this[int index] => _entries[index];

        /// <summary>
        /// Locks a piece if there is a free lock slot and the cargo (minus what is already reserved) fits it.
        /// <paramref name="canFit"/> asks the inventory whether that many units fit.
        /// </summary>
        public bool TryCapture(int id, long units, int maxLocked, Func<long, bool> canFit, Float3 initialVelocity = default)
        {
            if (id < 0 || units < 0 || Contains(id) || _entries.Count >= Math.Max(1, maxLocked))
            {
                return false;
            }

            long total = ReservedUnits + units;
            if (total < ReservedUnits || canFit == null || !canFit(total))
            {
                return false;
            }

            _entries.Add(new Entry { Id = id, Units = units, State = MagnetPieceState.Captured, Velocity = initialVelocity });
            ReservedUnits = total;
            CapturedTotal++;
            return true;
        }

        public void SetVelocity(int index, Float3 v)
        {
            var e = _entries[index];
            e.Velocity = v;
            e.State = MagnetPieceState.Pulling;
            _entries[index] = e;
        }

        /// <summary>The piece went into the cargo: its reservation ends (the inventory holds it now).</summary>
        public bool MarkCollected(int id)
        {
            int i = IndexOf(id);
            if (i < 0)
            {
                return false;
            }

            ReservedUnits -= _entries[i].Units;
            _entries.RemoveAt(i);
            CollectedTotal++;
            return true;
        }

        public bool Release(int id, MagnetReleaseReason reason)
        {
            int i = IndexOf(id);
            if (i < 0)
            {
                return false;
            }

            ReservedUnits -= _entries[i].Units;
            _entries.RemoveAt(i);
            LastReleaseReason = reason;
            return true;
        }

        public void ReleaseAll(MagnetReleaseReason reason)
        {
            if (_entries.Count > 0)
            {
                LastReleaseReason = reason;
            }

            _entries.Clear();
            ReservedUnits = 0;
        }
    }
}
