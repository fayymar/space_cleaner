using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The towed container (with its compressor upgrade). It follows the suit outside on a short virtual tow line (no winch
    /// or harpoon), takes whatever no longer fits into the suit while it is close, parks beside the furnace while the
    /// player is inside the ship, and is emptied together with the suit at the furnace intake. Pieces inside are
    /// ledger state InContainer (owner = this container), so nothing can be paid twice or lost.
    /// </summary>
    public sealed class V2Container : MonoBehaviour
    {
        public const int LedgerId = 2;
        public const float TowDistance = 4.5f;
        public const float ReachRadius = 14f;

        [SerializeField] private Transform parking;
        private Vector3 _velocity;
        private bool _shown = true;

        public void Setup(Transform parkingPoint) => parking = parkingPoint;

        private void LateUpdate()
        {
            var root = V2Root.Active;
            if (root == null || root.Game == null)
            {
                return;
            }

            bool owned = root.ContainerCapacityLiters > 0;
            if (_shown != owned)
            {
                _shown = owned;
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = owned;
                }
            }

            if (!owned || root.Player == null)
            {
                return;
            }

            Vector3 target;
            if (root.PlayerInAir || !root.Player.gameObject.activeInHierarchy)
            {
                target = parking != null ? parking.position : transform.position;
            }
            else
            {
                var head = root.Player.Head;
                target = head.position - head.forward * TowDistance - head.up * 1.2f;
            }

            transform.position = Vector3.SmoothDamp(transform.position, target, ref _velocity, 0.6f, 30f, Time.deltaTime);
            var look = (root.Player.Head.position - transform.position);
            if (look.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized, Vector3.up), Time.deltaTime * 2f);
            }
        }

        public bool IsNear(Vector3 point) => (transform.position - point).sqrMagnitude <= ReachRadius * ReachRadius;
    }
}
