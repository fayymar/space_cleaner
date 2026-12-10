using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Spherical volume around the capsule where the suit refills with oxygen. The check is a
    /// plain distance test every frame (more reliable than trigger events when the player is
    /// teleported on respawn or load).
    /// </summary>
    public sealed class OxygenZone : MonoBehaviour
    {
        [SerializeField, Min(0.5f)] private float radius = 4.5f;

        public float Radius => radius;

        public void Setup(float zoneRadius) => radius = Mathf.Max(0.5f, zoneRadius);

        public bool Contains(Vector3 worldPosition)
        {
            return (worldPosition - transform.position).sqrMagnitude <= radius * radius;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.35f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
