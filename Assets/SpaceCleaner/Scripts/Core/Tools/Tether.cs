using System;

namespace SpaceCleaner.Core
{
    /// <summary>State of one winch cable with an object on it.</summary>
    public struct TetherState
    {
        /// <summary>Current rest length of the cable (the drum shortens it while reeling in), metres.</summary>
        public float Length;

        /// <summary>Velocity of the towed object, m/s.</summary>
        public Float3 Velocity;

        /// <summary>Spin of the towed object, degrees per second (the stabiliser damps it).</summary>
        public Float3 Spin;

        /// <summary>Tension in the cable last step, newtons (for the gauge).</summary>
        public float Tension;

        /// <summary>True once the cable was overstretched and snapped.</summary>
        public bool Broken;
    }

    /// <summary>
    /// M13: stable winch cable model. The cable is a one-sided soft constraint: slack = no force, stretched = a spring and a
    /// damper along the cable, the total capped by the winch's force. The object's speed relative to the player is
    /// capped too, so a cable can never pump energy into the system (no "physics explosions", no endless impulse).
    /// Explicit integration is stable for the default stiffness up to dt = 0.1 s for any mass ≥ 8 kg (tested).
    /// </summary>
    public static class TetherMath
    {
        /// <summary>
        /// Force on the object along the cable (towards the anchor), newtons. Zero when slack; never pushes.
        /// </summary>
        public static Float3 CableForce(Float3 anchor, Float3 anchorVelocity, Float3 obj, Float3 objVelocity, float length,
            float stiffness, float damping, float maxForce, out float tension)
        {
            tension = 0f;
            Float3 d = obj - anchor;
            float dist = d.Magnitude;
            if (dist <= length || dist < 1e-5f)
            {
                return Float3.Zero;
            }

            Float3 dir = d * (1f / dist);
            float stretch = dist - length;
            float separating = Float3.Dot(objVelocity - anchorVelocity, dir); // > 0: moving apart
            float f = stiffness * stretch + damping * separating;
            if (!(f > 0f))
            {
                return Float3.Zero; // a cable only pulls
            }

            tension = Math.Min(f, maxForce);
            return dir * -tension;
        }

        /// <summary>
        /// One step of the towed object. <paramref name="reel"/> = the drum turns (shortens the cable down to
        /// <paramref name="minLength"/> unless the winch is at its force limit). Returns the force on the object; the
        /// caller applies the opposite (scaled by the masses) to the player.
        /// </summary>
        public static Float3 Step(ref TetherState s, ref Float3 objPosition, Float3 anchor, Float3 anchorVelocity, float massKg,
            WinchSettings w, float maxForce, float reelSpeed, bool reel, float minLength, float maxLength, float dt)
        {
            if (s.Broken || !(dt > 0f) || !(massKg > 0f))
            {
                return Float3.Zero;
            }

            dt = Math.Min(dt, 0.1f);

            // the drum winds only a taut-but-not-overstretched cable and only below the motor's limit: it never gets ahead
            // of a heavy object (that would overstretch and snap the cable)
            float currentStretch = (objPosition - anchor).Magnitude - s.Length;
            if (reel && s.Tension < maxForce * 0.98f && currentStretch < 0.5f)
            {
                s.Length = Math.Max(minLength, s.Length - reelSpeed * dt);
            }

            s.Length = Math.Min(s.Length, maxLength);
            Float3 force = CableForce(anchor, anchorVelocity, objPosition, s.Velocity, s.Length, w.Stiffness, w.Damping, maxForce, out float tension);
            s.Tension = tension;

            // overstretched beyond the cable's strength: it snaps (the object keeps its momentum)
            float dist = (objPosition - anchor).Magnitude;
            if (dist > s.Length * w.BreakStretch + 0.5f && tension >= maxForce * 0.98f)
            {
                s.Broken = true;
                return Float3.Zero;
            }

            s.Velocity = s.Velocity + force * (dt / massKg);
            s.Velocity = ClampRelative(s.Velocity, anchorVelocity, w.MaxRelativeSpeed);
            objPosition = objPosition + s.Velocity * dt;
            float spinDamp = (float)Math.Exp(-w.StabiliseRate * dt);
            s.Spin = s.Spin * spinDamp;
            return force;
        }

        /// <summary>Caps the speed relative to a reference velocity.</summary>
        public static Float3 ClampRelative(Float3 velocity, Float3 reference, float maxRelative)
        {
            Float3 rel = velocity - reference;
            float m = rel.Magnitude;
            return m > maxRelative && m > 1e-6f ? reference + rel * (maxRelative / m) : velocity;
        }

        /// <summary>Velocity change of the player from the cable's reaction this step, capped (the jetpack stays in control).</summary>
        public static Float3 PlayerReaction(Float3 forceOnObject, float playerMassKg, float dt, float maxDeltaV)
        {
            if (!(playerMassKg > 0f))
            {
                return Float3.Zero;
            }

            Float3 dv = forceOnObject * (-dt / playerMassKg);
            float m = dv.Magnitude;
            return m > maxDeltaV && m > 1e-6f ? dv * (maxDeltaV / m) : dv;
        }
    }
}
