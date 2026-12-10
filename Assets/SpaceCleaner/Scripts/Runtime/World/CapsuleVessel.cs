using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// The player's capsule: a hollow cabin with a hatch at the back, a window and the pilot seat
    /// at the front, the incinerator and an oxygen zone inside. Its kinematic Rigidbody lets the
    /// autopilot move the whole cabin (walls, seat, player respawn point) between the debris field
    /// and the mother ship.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CapsuleVessel : MonoBehaviour
    {
        [SerializeField] private Transform seat;
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private OxygenZone oxygenZone;

        private Rigidbody _body;

        /// <summary>Where the seated player's body centre goes; its forward is the view out of the window.</summary>
        public Transform Seat => seat;

        /// <summary>Respawn point after running out of oxygen (inside the cabin).</summary>
        public Transform SpawnPoint => spawnPoint;

        public OxygenZone OxygenZone => oxygenZone;

        public void Setup(Transform seatTransform, Transform spawn, OxygenZone zone)
        {
            seat = seatTransform;
            spawnPoint = spawn;
            oxygenZone = zone;
        }

        /// <summary>Moves the whole capsule instantly (autopilot step, docking, loading a save).</summary>
        public void SetPose(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            var body = Body;
            body.position = position;
            body.rotation = rotation;
        }

        private Rigidbody Body
        {
            get
            {
                if (_body == null)
                {
                    _body = GetComponent<Rigidbody>();
                    _body.isKinematic = true;
                    _body.useGravity = false;
                }

                return _body;
            }
        }

        private void Awake()
        {
            _ = Body;
        }
    }
}
