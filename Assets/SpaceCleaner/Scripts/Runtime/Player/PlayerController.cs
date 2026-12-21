using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    internal static class VectorConversions
    {
        public static Vector3 ToVector3(this Float3 v) => new Vector3(v.X, v.Y, v.Z);
        public static Float3 ToFloat3(this Vector3 v) => new Float3(v.x, v.y, v.z);
    }

    /// <summary>How the player body moves right now.</summary>
    public enum PlayerMoveMode
    {
        /// <summary>Zero gravity: jetpack flight (open space, capsule cabin).</summary>
        Flying = 0,

        /// <summary>Inside a <see cref="GravityZone"/>: walking and jumping.</summary>
        Walking = 1,

        /// <summary>In the pilot seat during the autopilot flight: only looking around.</summary>
        Seated = 2,
    }

    /// <summary>
    /// First-person body. A capsule collider with a Rigidbody that never rotates; the "Head"
    /// child carries yaw and pitch (never roll) and the camera. Velocity comes from the pure
    /// <see cref="FlightModel"/> in zero gravity and from <see cref="WalkModel"/> inside a
    /// <see cref="GravityZone"/>, so the physics engine only resolves collisions.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class PlayerController : MonoBehaviour
    {
        public const float BodyHeight = 1.8f;
        public const float BodyRadius = 0.35f;

        /// <summary>Eye height above the body centre.</summary>
        public const float EyeOffset = 0.7f;

        private const float GroundProbe = 0.08f;

        [SerializeField] private Transform head;
        [SerializeField] private PlayerInputHub input;
        [SerializeField] private SpaceCleanerConfig config;

        private Rigidbody _body;
        private LookAngles _look;
        private PhysicsMaterial _runtimePhysicsMaterial;
        private readonly FlightSettings _scaledFlight = new FlightSettings();
        private Transform _seat;
        private float _seatYaw;
        private bool _jumpQueued;

        public Transform Head => head;
        public Rigidbody Body => _body != null ? _body : (_body = GetComponent<Rigidbody>());
        public LookAngles Look => _look;
        public Vector3 Velocity => Body.isKinematic ? Vector3.zero : Body.linearVelocity;
        public PlayerMoveMode Mode { get; private set; }
        public bool IsGrounded { get; private set; }
        public bool IsSeated => _seat != null;

        /// <summary>Jetpack speed and acceleration multiplier from upgrades (1 = base).</summary>
        public float FlightSpeedMultiplier { get; set; } = 1f;

        /// <summary>Degrees of turn per unit of mouse delta (config x the player's setting). QA input drivers aim through it.</summary>
        public float LookSensitivity => config != null ? config.MouseSensitivity * GameSettings.MouseScale : 0.1f;

        public void Setup(Transform headTransform, PlayerInputHub inputHub, SpaceCleanerConfig gameConfig)
        {
            head = headTransform;
            input = inputHub;
            config = gameConfig;
        }

        /// <summary>Instantly moves the player (spawn, respawn, load), stops all motion and leaves the seat.</summary>
        public void Teleport(Vector3 position, float yaw, float pitch)
        {
            LeaveSeat();
            var rb = Body;
            rb.position = position;
            transform.position = position;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            _look = new LookAngles(yaw, pitch);
            ApplyHeadRotation();
        }

        /// <summary>
        /// Sits down in a seat that may move (the capsule on autopilot). The body follows the seat
        /// and turns with it; the player can still look around.
        /// </summary>
        public void SitDown(Transform seat)
        {
            if (seat == null)
            {
                return;
            }

            var rb = Body;
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            // Kinematic bodies do not support ContinuousDynamic; switch first to avoid a warning.
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
            _seat = seat;
            _seatYaw = seat.eulerAngles.y;
            _look = new LookAngles(_seatYaw, 10f);
            Mode = PlayerMoveMode.Seated;
            IsGrounded = false;
            FollowSeat();
        }

        /// <summary>Stands up where the seat is now. Does nothing when not seated.</summary>
        public void StandUp()
        {
            SyncWithSeat();
            LeaveSeat();
        }

        /// <summary>Moves the seated body to the seat right now (call after moving the vehicle).</summary>
        public void SyncWithSeat()
        {
            if (_seat != null)
            {
                FollowSeat();
            }
        }

        public PlayerPose GetPose() => new PlayerPose(transform.position.ToFloat3(), _look.Yaw, _look.Pitch);

        private void LeaveSeat()
        {
            if (_seat == null)
            {
                return;
            }

            _seat = null;
            var rb = Body;
            rb.isKinematic = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearVelocity = Vector3.zero;
            Mode = PlayerMoveMode.Flying;
        }

        private void Awake()
        {
            var rb = Body;
            rb.useGravity = false;
            rb.linearDamping = 0f;
            rb.angularDamping = 0f;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            // Frictionless body: feet must not stick to walls, and walking speed comes from WalkModel.
            var col = GetComponent<Collider>();
            if (col != null && col.sharedMaterial == null)
            {
                col.sharedMaterial = _runtimePhysicsMaterial = new PhysicsMaterial("PlayerBody (runtime)")
                {
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Minimum,
                };
            }

            if (head != null)
            {
                var e = head.localEulerAngles;
                _look = new LookAngles(e.y, e.x > 180f ? e.x - 360f : e.x);
            }
        }

        private void Update()
        {
            if (input == null || config == null || !input.GameplayEnabled)
            {
                return;
            }

            var frame = input.Frame;
            // M8: the player's own sensitivity multiplier and Y inversion (settings menu).
            float lookY = GameSettings.InvertY ? -frame.LookDelta.y : frame.LookDelta.y;
            _look.Apply(frame.LookDelta.x, lookY, config.MouseSensitivity * GameSettings.MouseScale);
            if (frame.JumpPressed)
            {
                _jumpQueued = true;
            }

            ApplyHeadRotation();
        }

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.PlayerController.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            if (_seat != null)
            {
                FollowSeat();
            }
        }

        private void FixedUpdate()
        {
            if (config == null || _seat != null)
            {
                return;
            }

            var frame = input != null && input.GameplayEnabled ? input.Frame : default;
            float dt = Time.fixedDeltaTime;
            var gravity = GravityZone.FindContaining(transform.position);
            Float3 velocity;
            if (gravity != null)
            {
                Vector3 up = gravity.Up;
                IsGrounded = CheckGround(up);
                Float3 direction = WalkModel.DesiredDirection(_look.Yaw, frame.Move.x, frame.Move.y);
                velocity = WalkModel.Step(Body.linearVelocity.ToFloat3(), up.ToFloat3(), direction, frame.Boost, IsGrounded, _jumpQueued, dt, config.Walk);
                Mode = PlayerMoveMode.Walking;
            }
            else
            {
                IsGrounded = false;
                Float3 direction = FlightModel.DesiredDirection(_look.Forward(), _look.Right(), Float3.Up, frame.Move.x, frame.Move.y, frame.Vertical);
                velocity = FlightModel.Step(Body.linearVelocity.ToFloat3(), direction, frame.Boost, dt, ScaledFlight());
                Mode = PlayerMoveMode.Flying;
            }

            _jumpQueued = false;
            Vector3 v = velocity.ToVector3();
            if (_nudge.sqrMagnitude > 0f && Mode == PlayerMoveMode.Flying)
            {
                v += Vector3.ClampMagnitude(_nudge, 2f); // M13: winch cable reaction, capped per physics step
            }

            _nudge = Vector3.zero;
            Body.linearVelocity = v;
        }

        private Vector3 _nudge;

        /// <summary>
        /// M13: a small velocity change from outside (the winch cable's reaction). Accumulated over the frame and applied on
        /// the next physics step, capped; ignored while walking or seated. The jetpack stays in control.
        /// </summary>
        public void Nudge(Vector3 deltaVelocity)
        {
            if (_seat == null && float.IsFinite(deltaVelocity.x) && float.IsFinite(deltaVelocity.y) && float.IsFinite(deltaVelocity.z))
            {
                _nudge += deltaVelocity;
            }
        }

        private FlightSettings ScaledFlight()
        {
            var baseFlight = config.Flight;
            float k = FlightSpeedMultiplier > 0f && !float.IsInfinity(FlightSpeedMultiplier) ? FlightSpeedMultiplier : 1f;
            _scaledFlight.MaxSpeed = baseFlight.MaxSpeed * k;
            _scaledFlight.Acceleration = baseFlight.Acceleration * k;
            _scaledFlight.BoostMultiplier = baseFlight.BoostMultiplier;
            _scaledFlight.BrakeDeceleration = baseFlight.BrakeDeceleration;
            return _scaledFlight;
        }

        private bool CheckGround(Vector3 up)
        {
            float radius = BodyRadius * 0.9f;
            float distance = BodyHeight * 0.5f - radius + GroundProbe;
            return Physics.SphereCast(transform.position, radius, -up, out var hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                   && Vector3.Dot(hit.normal, up) > 0.5f;
        }

        private void FollowSeat()
        {
            float yaw = _seat.eulerAngles.y;
            _look.Yaw = LookAngles.WrapYaw(_look.Yaw + Mathf.DeltaAngle(_seatYaw, yaw));
            _seatYaw = yaw;
            transform.position = _seat.position;
            Body.position = _seat.position;
            ApplyHeadRotation();
        }

        private void ApplyHeadRotation()
        {
            if (head != null)
            {
                head.localRotation = Quaternion.Euler(_look.Pitch, _look.Yaw, 0f);
            }
        }

        /// <summary>M11: the physics material made at runtime is freed with the player.</summary>
        private void OnDestroy()
        {
            if (_runtimePhysicsMaterial != null)
            {
                Destroy(_runtimePhysicsMaterial);
            }
        }
    }
}
