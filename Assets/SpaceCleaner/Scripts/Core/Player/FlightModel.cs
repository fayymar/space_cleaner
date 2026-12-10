using System;

namespace SpaceCleaner.Core
{
    /// <summary>Tuning for the hybrid zero-g jetpack.</summary>
    [Serializable]
    public sealed class FlightSettings
    {
        /// <summary>Cruise speed, m/s.</summary>
        public float MaxSpeed = 6f;

        /// <summary>Speed multiplier while Shift is held.</summary>
        public float BoostMultiplier = 2.2f;

        /// <summary>How fast the jetpack reaches the target velocity, m/s².</summary>
        public float Acceleration = 9f;

        /// <summary>Automatic braking when no movement key is held, m/s². Gives "inertia then stop".</summary>
        public float BrakeDeceleration = 5f;
    }

    /// <summary>
    /// Pure movement math for the jetpack, independent of Unity physics so it can be unit-tested.
    ///
    /// Controls (docs/GDD.md): W/S move along the camera look direction (including up/down),
    /// A/D strafe along the camera right vector, Space/Ctrl move along the stable "up" of the
    /// reference frame (no roll), Shift boosts. Releasing all keys brakes smoothly to a stop.
    /// </summary>
    public static class FlightModel
    {
        /// <summary>
        /// Combines the inputs into a desired direction (length ≤ 1).
        /// </summary>
        /// <param name="lookForward">Camera forward (includes pitch).</param>
        /// <param name="lookRight">Camera right (horizontal).</param>
        /// <param name="frameUp">Stable up axis of the reference frame.</param>
        /// <param name="strafe">A/D axis in [-1, 1].</param>
        /// <param name="forward">W/S axis in [-1, 1].</param>
        /// <param name="vertical">Space/Ctrl axis in [-1, 1].</param>
        public static Float3 DesiredDirection(Float3 lookForward, Float3 lookRight, Float3 frameUp, float strafe, float forward, float vertical)
        {
            strafe = Clamp(strafe);
            forward = Clamp(forward);
            vertical = Clamp(vertical);
            Float3 dir = lookForward.Normalized * forward + lookRight.Normalized * strafe + frameUp.Normalized * vertical;
            return Float3.ClampMagnitude(dir, 1f);
        }

        /// <summary>
        /// Advances velocity by one step. With input, velocity approaches
        /// <c>direction * MaxSpeed (* boost)</c> at the acceleration rate; without input, it
        /// decays to zero at the braking rate. Invalid input leaves velocity unchanged.
        /// </summary>
        public static Float3 Step(Float3 velocity, Float3 desiredDirection, bool boost, float deltaTime, FlightSettings settings)
        {
            if (settings == null || !(deltaTime > 0) || float.IsInfinity(deltaTime) || !desiredDirection.IsFinite)
            {
                return velocity.IsFinite ? velocity : Float3.Zero;
            }

            if (!velocity.IsFinite)
            {
                velocity = Float3.Zero;
            }

            float boostFactor = boost ? Math.Max(1f, settings.BoostMultiplier) : 1f;
            Float3 dir = Float3.ClampMagnitude(desiredDirection, 1f);
            if (dir.SqrMagnitude > 1e-6f)
            {
                Float3 target = dir * (settings.MaxSpeed * boostFactor);
                return Float3.MoveTowards(velocity, target, settings.Acceleration * boostFactor * deltaTime);
            }

            return Float3.MoveTowards(velocity, Float3.Zero, settings.BrakeDeceleration * deltaTime);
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
    /// First-person look angles. Yaw wraps to [0, 360), pitch is clamped so the camera can
    /// never flip over; there is no roll.
    /// </summary>
    public struct LookAngles
    {
        public const float MaxPitch = 89f;

        public float Yaw;
        public float Pitch;

        public LookAngles(float yaw, float pitch)
        {
            Yaw = WrapYaw(yaw);
            Pitch = ClampPitch(pitch);
        }

        /// <summary>Applies a mouse delta. Positive <paramref name="deltaY"/> looks up.</summary>
        public void Apply(float deltaX, float deltaY, float sensitivity)
        {
            if (float.IsNaN(deltaX) || float.IsNaN(deltaY) || float.IsInfinity(deltaX) || float.IsInfinity(deltaY))
            {
                return;
            }

            Yaw = WrapYaw(Yaw + deltaX * sensitivity);
            Pitch = ClampPitch(Pitch - deltaY * sensitivity);
        }

        public static float WrapYaw(float yaw)
        {
            if (float.IsNaN(yaw) || float.IsInfinity(yaw))
            {
                return 0f;
            }

            yaw %= 360f;
            return yaw < 0f ? yaw + 360f : yaw;
        }

        public static float ClampPitch(float pitch)
        {
            if (float.IsNaN(pitch) || float.IsInfinity(pitch))
            {
                return 0f;
            }

            return pitch < -MaxPitch ? -MaxPitch : (pitch > MaxPitch ? MaxPitch : pitch);
        }

        /// <summary>Forward vector for these angles (Unity convention: +Z forward, +Y up, pitch positive = looking down).</summary>
        public Float3 Forward()
        {
            double yaw = Yaw * Math.PI / 180.0;
            double pitch = Pitch * Math.PI / 180.0;
            double cp = Math.Cos(pitch);
            return new Float3((float)(Math.Sin(yaw) * cp), (float)(-Math.Sin(pitch)), (float)(Math.Cos(yaw) * cp));
        }

        /// <summary>Horizontal right vector for these angles.</summary>
        public Float3 Right()
        {
            double yaw = Yaw * Math.PI / 180.0;
            return new Float3((float)Math.Cos(yaw), 0f, (float)(-Math.Sin(yaw)));
        }
    }
}
