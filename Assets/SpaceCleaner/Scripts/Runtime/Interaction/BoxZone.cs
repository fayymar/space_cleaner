using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Box-shaped volume in the local space of its object, so it moves and turns with the capsule or
    /// ship it belongs to. The check is a plain math test every frame instead of trigger events,
    /// which is more reliable when the player is teleported on respawn or load.
    /// </summary>
    public abstract class BoxZone : MonoBehaviour
    {
        [SerializeField, Tooltip("Centre of the box in local space.")]
        private Vector3 center;

        [SerializeField, Tooltip("Size of the box in local space, metres.")]
        private Vector3 size = new Vector3(3f, 3f, 3f);

        public Vector3 Center => center;
        public Vector3 Size => size;

        protected abstract Color GizmoColor { get; }

        public void SetBox(Vector3 localCenter, Vector3 localSize)
        {
            center = localCenter;
            size = Vector3.Max(localSize, Vector3.one * 0.1f);
        }

        public bool Contains(Vector3 worldPosition)
        {
            Vector3 p = transform.InverseTransformPoint(worldPosition) - center;
            Vector3 h = size * 0.5f;
            return Mathf.Abs(p.x) <= h.x && Mathf.Abs(p.y) <= h.y && Mathf.Abs(p.z) <= h.z;
        }

        private void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = GizmoColor;
            Gizmos.DrawWireCube(center, size);
        }
    }
}
