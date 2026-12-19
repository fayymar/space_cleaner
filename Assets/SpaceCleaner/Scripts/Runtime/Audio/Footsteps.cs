using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass C (owner requirement 10): footsteps. Only where there is a floor to walk on — inside a gravity zone (the
    /// mother ship), on the ground, actually moving — one recorded step (Resources/Sfx/Footstep, CC0 "Metal footsteps on
    /// concrete" by Thimras) per stride; the stride shortens when sprinting. Weightless places (open space, the capsule, a
    /// derelict) have no steps. Purely audio; reads the controller, never drives it.
    /// </summary>
    public sealed class Footsteps : MonoBehaviour
    {
        public const float StrideMetres = 0.78f;
        public const float MinSpeed = 0.5f;

        private PlayerController _player;
        private ProceduralSfx _sfx;
        private float _travelled;

        /// <summary>Steps played since start (tests).</summary>
        public int Steps { get; private set; }

        public static Footsteps Install(PlayerController player, ProceduralSfx sfx)
        {
            if (player == null || sfx == null)
            {
                return null;
            }

            var f = player.GetComponent<Footsteps>();
            if (f == null)
            {
                f = player.gameObject.AddComponent<Footsteps>();
            }

            f._player = player;
            f._sfx = sfx;
            return f;
        }

        /// <summary>The step rule on its own (tests): distance walked this frame on the ground, true when a step is due.</summary>
        public bool Advance(bool walkingOnGround, Vector3 velocity, Vector3 up, float dt)
        {
            if (!walkingOnGround)
            {
                _travelled = StrideMetres * 0.6f; // the first step comes soon after landing / starting to walk
                return false;
            }

            Vector3 flat = velocity - up * Vector3.Dot(velocity, up);
            float speed = flat.magnitude;
            if (speed < MinSpeed)
            {
                return false;
            }

            _travelled += speed * dt;
            float stride = speed > 4f ? StrideMetres * 1.25f : StrideMetres; // longer, faster strides when sprinting
            if (_travelled < stride)
            {
                return false;
            }

            _travelled -= stride;
            Steps++;
            return true;
        }

        private void Update()
        {
            if (_player == null || _sfx == null || Time.timeScale <= 0f)
            {
                return;
            }

            bool walking = _player.Mode == PlayerMoveMode.Walking && _player.IsGrounded;
            var zone = walking ? GravityZone.FindContaining(_player.transform.position) : null;
            Vector3 up = zone != null ? zone.Up : Vector3.up;
            if (Advance(walking, _player.Velocity, up, Time.deltaTime))
            {
                _sfx.Play(SfxKind.Footstep, 0.55f);
            }
        }
    }
}
