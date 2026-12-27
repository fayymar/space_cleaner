using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// The inner door of the airlock, at the hall's end of the corridor. From space the hall is not drawn (the hull is), so this door is
    /// closed while the player is outside; it slides into the corridor's walls when the player comes in and the hall appears behind it.
    /// Scenery only, no colliders. Before V2.4.3 a yellow piece of the hull's texture stood there.
    /// </summary>
    public sealed class V24InnerDoor : MonoBehaviour
    {
        public const string ObjectName = "V24InnerDoor";
        private const float Seconds = 0.6f, Slide = 1.75f;

        [SerializeField] private Transform left, right;
        [SerializeField] private ExteriorCulling culling;
        private float _open;
        private bool _applied;

        public float Opening => _open;

        public static V24InnerDoor Create(Transform ship)
        {
            var bulkhead = ship.Find(V23ShipArt.InnerDoorName);
            var c = ship.GetComponent<ExteriorCulling>();
            if (bulkhead == null || c == null || !V24Props.Has(V24Props.AirlockDoor))
            {
                return null;
            }

            var wall = Resources.Load<Material>("V24/" + V24HallArt.MaterialName("Wall"));
            if (wall != null)
            {
                bulkhead.GetComponent<Renderer>().sharedMaterial = wall;
            }

            var root = PrototypeWorldBuilder.Child(ObjectName, ship).transform;
            root.localPosition = new Vector3(0f, PrototypeWorldBuilder.CorridorHeight * 0.5f, -0.45f);
            var door = root.gameObject.AddComponent<V24InnerDoor>();
            door.culling = c;
            // a little smaller than the 3 x 3 m corridor and flatter than the outer door
            var size = new Vector3(0.84f, 0.76f, 0.5f);
            door.right = V24Props.Place(root, V24Props.AirlockDoor, 1, Vector3.zero, Quaternion.identity, size).transform;
            door.left = V24Props.Place(root, V24Props.AirlockDoor, 2, Vector3.zero, Quaternion.identity, size).transform;
            return door;
        }

        private void LateUpdate()
        {
            float target = culling != null && culling.CameraInside ? 1f : 0f;
            if (_applied && Mathf.Approximately(_open, target))
            {
                return;
            }

            // from outside it is closed at once: the hall behind it is gone in the same frame
            _open = target < 0.5f ? 0f : Mathf.MoveTowards(_open, 1f, Time.deltaTime / Seconds);
            _applied = true;
            float x = Mathf.SmoothStep(0f, Slide, _open);
            right.localPosition = new Vector3(x, 0f, 0f);
            left.localPosition = new Vector3(-x, 0f, 0f);
            bool drawn = _open < 1f;
            right.gameObject.SetActive(drawn);
            left.gameObject.SetActive(drawn);
        }
    }
}
