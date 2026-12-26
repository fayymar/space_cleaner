using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Size of the mother ship's hall (ship space: |x| &lt; HalfWidth, y 0..Height, z 0..Length; the airlock corridor is the same
    /// everywhere). The V1 scene keeps the wide prototype hall; V2.4.3 (owner: smaller, and the same ship inside and outside) uses
    /// a compact one that fits the cargo hold of the approved hull, with one window where that hull has its slit.
    /// </summary>
    public sealed class ShipLayout : MonoBehaviour
    {
        /// <summary>The compact hall: the hull's hold is about 5.5 m wide at the floor, 10.8 m at mid height and 9 m long.</summary>
        public const float CompactHalfWidth = 3.5f, CompactLength = 9f, CompactHeight = 5f;

        /// <summary>The compact hall's window above the airlock, in front of the slit in the hull's stern.</summary>
        public const float WindowHalfWidth = 2.6f, WindowBottom = 3.45f, WindowTop = 4.45f;

        [SerializeField] private float halfWidth = PrototypeWorldBuilder.HallHalfWidth;
        [SerializeField] private float length = PrototypeWorldBuilder.HallLength;
        [SerializeField] private float height = PrototypeWorldBuilder.HallHeight;
        [SerializeField] private bool compact;

        public float HalfWidth => halfWidth;
        public float Length => length;
        public float Height => height;
        public bool Compact => compact;
        public Vector3 HallCenter => new Vector3(0f, height * 0.5f, length * 0.5f);
        public Vector3 HallSize => new Vector3(halfWidth * 2f, height, length);

        /// <summary>The ship's layout; a ship built before this component existed has the prototype hall.</summary>
        public static ShipLayout Of(Transform ship)
        {
            var l = ship.GetComponent<ShipLayout>();
            return l != null ? l : ship.gameObject.AddComponent<ShipLayout>();
        }

        internal void SetCompact()
        {
            compact = true;
            halfWidth = CompactHalfWidth;
            length = CompactLength;
            height = CompactHeight;
        }
    }
}
