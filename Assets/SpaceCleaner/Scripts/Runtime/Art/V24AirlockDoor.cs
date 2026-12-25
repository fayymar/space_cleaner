using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// AIRLOCK-01 B at the outer end of the corridor: a ring with two sliding leaves that part before the player gets there and
    /// close behind. Scenery only: it has no colliders, so the passage is as free as it was and nothing waits for the door.
    /// </summary>
    public sealed class V24AirlockDoor : MonoBehaviour
    {
        public const string ObjectName = "V24AirlockDoor";
        public const float OpenDistance = 11f, CloseDistance = 13f;
        private const float Slide = 1.9f, Seconds = 0.6f;
        private const float LeafWidth = 1.68f, PlateHalfWidth = 2.5f;

        [SerializeField] private Transform left, right;
        private float _open;
        private bool _wanted;

        public float Opening => _open;

        public static V24AirlockDoor Create(Transform ship)
        {
            if (!V24Props.Has(V24Props.AirlockDoor))
            {
                return null;
            }

            var root = PrototypeWorldBuilder.Child(ObjectName, ship).transform;
            // the thin edge of the ring touches the end of the corridor
            root.localPosition = new Vector3(0f, PrototypeWorldBuilder.CorridorHeight * 0.5f, -PrototypeWorldBuilder.CorridorLength - 0.62f);
            V24Props.Place(root, V24Props.AirlockDoor, 0, Vector3.zero, Quaternion.identity);
            var door = root.gameObject.AddComponent<V24AirlockDoor>();
            door.right = V24Props.Place(root, V24Props.AirlockDoor, 1, Vector3.zero, Quaternion.identity).transform;
            door.left = V24Props.Place(root, V24Props.AirlockDoor, 2, Vector3.zero, Quaternion.identity).transform;
            return door;
        }

        /// <summary>Tests and captures: jump to a position without waiting.</summary>
        public void Snap(bool open)
        {
            _wanted = open;
            _open = open ? 1f : 0f;
            Apply();
        }

        private void Update()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            float d = Vector3.Distance(cam.transform.position, transform.position);
            _wanted = _wanted ? d < CloseDistance : d < OpenDistance;
            float target = _wanted ? 1f : 0f;
            if (!Mathf.Approximately(_open, target))
            {
                _open = Mathf.MoveTowards(_open, target, Time.deltaTime / Seconds);
                Apply();
            }
        }

        private void Apply()
        {
            float x = Mathf.SmoothStep(0f, Slide, _open);
            right.localPosition = new Vector3(x, 0f, 0f);
            left.localPosition = new Vector3(-x, 0f, 0f);
            // a leaf folds up behind the ring's plate, so nothing sticks out beside the airlock
            var fold = new Vector3(Mathf.Min(1f, (PlateHalfWidth - x) / LeafWidth), 1f, 1f);
            right.localScale = fold;
            left.localScale = fold;
        }
    }
}
