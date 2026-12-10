using System;

namespace SpaceCleaner.Core
{
    /// <summary>Tuning for walking inside the mother ship (artificial gravity).</summary>
    [Serializable]
    public sealed class WalkSettings
    {
        /// <summary>Walking speed, m/s.</summary>
        public float WalkSpeed = 4f;

        /// <summary>Speed multiplier while Shift is held.</summary>
        public float SprintMultiplier = 1.6f;

        /// <summary>How quickly feet reach the target speed on the floor, m/s².</summary>
        public float GroundAcceleration = 35f;

        /// <summary>Steering while in the air, m/s².</summary>
        public float AirAcceleration = 6f;

        /// <summary>Artificial gravity, m/s².</summary>
        public float Gravity = 9.81f;

        /// <summary>Upward speed of a jump, m/s (about 1 m high with default gravity).</summary>
        public float JumpSpeed = 4.5f;

        /// <summary>Fall speed limit, m/s.</summary>
        public float MaxFallSpeed = 25f;
    }

    /// <summary>
    /// Pure walking math for gravity zones, independent of Unity physics. W/S/A/D move along the
    /// floor in the direction the player faces (pitch is ignored), Shift sprints, Space jumps.
    /// </summary>
    public static class WalkModel
    {
        /// <summary>Floor-plane direction (length ≤ 1) from yaw and the W/S and A/D axes.</summary>
        public static Float3 DesiredDirection(float yawDegrees, float strafe, float forward)
        {
            var look = new LookAngles(yawDegrees, 0f);
            Float3 dir = look.Forward() * Clamp(forward) + look.Right() * Clamp(strafe);
            return Float3.ClampMagnitude(dir, 1f);
        }

        /// <summary>
        /// Advances velocity by one step. <paramref name="up"/> is the gravity frame's up axis
        /// (unit length). Horizontal speed approaches the target, gravity pulls down, a jump only
        /// starts from the ground. Invalid input leaves velocity unchanged.
        /// </summary>
        public static Float3 Step(Float3 velocity, Float3 up, Float3 desiredDirection, bool sprint, bool grounded, bool jump,
            float deltaTime, WalkSettings settings)
        {
            if (settings == null || !(deltaTime > 0) || float.IsInfinity(deltaTime) || !desiredDirection.IsFinite || !up.IsFinite || up.SqrMagnitude < 1e-6f)
            {
                return velocity.IsFinite ? velocity : Float3.Zero;
            }

            if (!velocity.IsFinite)
            {
                velocity = Float3.Zero;
            }

            up = up.Normalized;
            float vertical = Float3.Dot(velocity, up);
            Float3 horizontal = velocity - up * vertical;

            // Only the floor-plane part of the wish direction counts.
            Float3 wish = desiredDirection - up * Float3.Dot(desiredDirection, up);
            wish = Float3.ClampMagnitude(wish, 1f);
            float speed = settings.WalkSpeed * (sprint ? Math.Max(1f, settings.SprintMultiplier) : 1f);
            float accel = grounded ? settings.GroundAcceleration : settings.AirAcceleration;
            horizontal = Float3.MoveTowards(horizontal, wish * speed, accel * deltaTime);

            if (grounded && vertical < 0f)
            {
                vertical = 0f;
            }

            if (grounded && jump)
            {
                vertical = settings.JumpSpeed;
            }

            vertical -= settings.Gravity * deltaTime;
            if (vertical < -settings.MaxFallSpeed)
            {
                vertical = -settings.MaxFallSpeed;
            }

            return horizontal + up * vertical;
        }

        private static float Clamp(float v)
        {
            if (float.IsNaN(v))
            {
                return 0f;
            }

            return v < -1f ? -1f : (v > 1f ? 1f : v);
        }
    }

    /// <summary>
    /// Smooth autopilot path of the capsule between the debris field and the mother ship:
    /// ease-in/ease-out along a straight line with a gentle arc, so the start and the docking are
    /// slow and the middle is fast.
    /// </summary>
    public static class CapsuleTravel
    {
        /// <summary>Smoothstep of <paramref name="t"/> clamped to [0, 1].</summary>
        public static float Ease(float t)
        {
            if (float.IsNaN(t) || t <= 0f)
            {
                return 0f;
            }

            if (t >= 1f)
            {
                return 1f;
            }

            return t * t * (3f - 2f * t);
        }

        /// <summary>Position at normalized time <paramref name="t"/>; equals the endpoints at t = 0 and 1.</summary>
        public static Float3 Position(Float3 from, Float3 to, float t, Float3 arcUp, float arcHeight)
        {
            float e = Ease(t);
            Float3 straight = from + (to - from) * e;
            return straight + arcUp * (arcHeight * 4f * e * (1f - e));
        }
    }
}
