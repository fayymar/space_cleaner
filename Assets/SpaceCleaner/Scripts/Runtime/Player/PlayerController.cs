using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    internal static class VectorConversions
    {
        public static Vector3 ToVector3(this Float3 v) => new Vector3(v.X, v.Y, v.Z);
        public static Float3 ToFloat3(this Vector3 v) => new Float3(v.x, v.y, v.z);
    }

    /// <summary>
    /// First-person EVA movement. The body is a sphere with a Rigidbody that never rotates;
    /// the "Head" child carries yaw and pitch (never roll) and the camera. Velocity comes from
    /// the pure <see cref="FlightModel"/>, so the physics engine only resolves collisions.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class PlayerController : MonoBehaviour
    {
        [SerializeField] private Transform head;
        [SerializeField] private PlayerInputHub input;
        [SerializeField] private SpaceCleanerConfig config;

        private Rigidbody _body;
        private LookAngles _look;

        public Transform Head => head;
        public Rigidbody Body => _body != null ? _body : (_body = GetComponent<Rigidbody>());
        public LookAngles Look => _look;
        public Vector3 Velocity => Body.linearVelocity;

        public void Setup(Transform headTransform, PlayerInputHub inputHub, SpaceCleanerConfig gameConfig)
        {
            head = headTransform;
            input = inputHub;
            config = gameConfig;
        }

        /// <summary>Instantly moves the player (spawn, respawn, load) and stops all motion.</summary>
        public void Teleport(Vector3 position, float yaw, float pitch)
        {
            var rb = Body;
            rb.position = position;
            transform.position = position;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            _look = new LookAngles(yaw, pitch);
            ApplyHeadRotation();
        }

        public PlayerPose GetPose() => new PlayerPose(transform.position.ToFloat3(), _look.Yaw, _look.Pitch);

        private void Awake()
        {
            var rb = Body;
            rb.useGravity = false;
            rb.linearDamping = 0f;
            rb.angularDamping = 0f;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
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

            var delta = input.Frame.LookDelta;
            _look.Apply(delta.x, delta.y, config.MouseSensitivity);
            ApplyHeadRotation();
        }

        private void FixedUpdate()
        {
            if (config == null)
            {
                return;
            }

            var frame = input != null && input.GameplayEnabled ? input.Frame : default;
            Float3 direction = FlightModel.DesiredDirection(_look.Forward(), _look.Right(), Float3.Up, frame.Move.x, frame.Move.y, frame.Vertical);
            Float3 velocity = FlightModel.Step(Body.linearVelocity.ToFloat3(), direction, frame.Boost, Time.fixedDeltaTime, config.Flight);
            Body.linearVelocity = velocity.ToVector3();
        }

        private void ApplyHeadRotation()
        {
            if (head != null)
            {
                head.localRotation = Quaternion.Euler(_look.Pitch, _look.Yaw, 0f);
            }
        }
    }
}
