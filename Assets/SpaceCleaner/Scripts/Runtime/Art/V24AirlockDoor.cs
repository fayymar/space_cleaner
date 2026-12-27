using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// AIRLOCK-01 B at the outer end of the corridor: a ring with two sliding leaves that part before the player gets there and
    /// close behind. V2.4.3 (owner: sliding leaves cannot open outside the ship): the leaves slide into a closed housing on both
    /// sides of the opening, as deep as they are, so an open leaf is inside the
    /// wall from every side. Scenery only: it has no colliders, so the passage is as free as it was and nothing waits for the door.
    /// </summary>
    public sealed class V24AirlockDoor : MonoBehaviour
    {
        public const string ObjectName = "V24AirlockDoor";
        public const float OpenDistance = 11f, CloseDistance = 13f;
        private const float Slide = 1.9f, Seconds = 0.6f;
        private const float LeafWidth = 1.68f, PocketEdge = 2.55f;
        // the ring is 2.2 m in radius and 0.59 m deep to both sides, its plate 2.61 x 2.0 m at z -0.25
        private const float HousingOuter = 2.6f, HousingHalfHeight = 1.99f, HousingHole = 2.15f, HousingFront = -0.22f, HousingBack = 0.6f;

        [SerializeField] private Transform left, right;
        private float _open;
        private bool _wanted;

        public float Opening => _open;

        public static V24AirlockDoor Create(Transform ship, Material housing)
        {
            if (!V24Props.Has(V24Props.AirlockDoor))
            {
                return null;
            }

            var root = PrototypeWorldBuilder.Child(ObjectName, ship).transform;
            // the thin edge of the ring touches the end of the corridor
            root.localPosition = new Vector3(0f, PrototypeWorldBuilder.CorridorHeight * 0.5f, -PrototypeWorldBuilder.CorridorLength - 0.62f);
            V24Props.Place(root, V24Props.AirlockDoor, 0, Vector3.zero, Quaternion.identity);
            BuildHousing(root, housing);
            var door = root.gameObject.AddComponent<V24AirlockDoor>();
            door.right = V24Props.Place(root, V24Props.AirlockDoor, 1, Vector3.zero, Quaternion.identity).transform;
            door.left = V24Props.Place(root, V24Props.AirlockDoor, 2, Vector3.zero, Quaternion.identity).transform;
            return door;
        }

        /// <summary>
        /// The hollow wall behind the model's own riveted plate: as wide as the plate, with a round hole for the ring. Its outer face
        /// is the plate, so from the field the door looks as its author made it.
        /// </summary>
        private static void BuildHousing(Transform root, Material fallback)
        {
            const int n = 64;
            var v = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 u, Vector3 w)
            {
                int k = v.Count;
                foreach (var p in new[] { p0, p1, p2, p3 })
                {
                    v.Add(p);
                    uv.Add(new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, w)) * 0.5f); // one texture repeat every 2 m, as in the hall
                }

                tri.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }

            for (int i = 0; i < n; i++)
            {
                var a = Edge(i * 2f * Mathf.PI / n, out var ha);
                var b = Edge((i + 1) * 2f * Mathf.PI / n, out var hb);
                Vector3 front = new Vector3(0f, 0f, HousingFront), back = new Vector3(0f, 0f, HousingBack);
                Quad(ha + back, a + back, b + back, hb + back, Vector3.right, Vector3.up);
                Quad(hb + front, b + front, a + front, ha + front, Vector3.right, Vector3.up);
                bool side = Mathf.Abs(a.x + b.x) > HousingOuter * 1.99f;
                Quad(a + front, b + front, b + back, a + back, Vector3.forward, side ? Vector3.up : Vector3.right);
            }

            var m = new Mesh { name = "V24_AirlockHousing" };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            var wall = Resources.Load<Material>("V24/" + V24HallArt.MaterialName("Wall"));
            PrototypeWorldBuilder.MeshObject("Housing", root, m, wall != null ? wall : fallback);
        }

        /// <summary>The housing's outline and its hole in one direction; where the plate is lower than the ring they are the same point.</summary>
        private static Vector3 Edge(float angle, out Vector3 hole)
        {
            var d = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            float r = Mathf.Min(HousingOuter / Mathf.Max(1e-4f, Mathf.Abs(d.x)), HousingHalfHeight / Mathf.Max(1e-4f, Mathf.Abs(d.y)));
            hole = d * HousingHole;
            return d * Mathf.Max(r, HousingHole);
        }

        /// <summary>The largest |x| an open leaf reaches, and the housing's outer face (tests).</summary>
        public float LeafReach => right.localPosition.x + LeafWidth * right.localScale.x;

        public static float HousingReach => HousingOuter;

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
            // inside the housing the leaf folds up (its panels stack), so the housing stays as narrow as the ring's plate
            // and moves back behind the plate (a closed leaf is 0.55 m deep to both sides)
            float s = x / Slide;
            var fold = new Vector3(Mathf.Min(1f, (PocketEdge - x) / LeafWidth), 1f, Mathf.Lerp(1f, 0.66f, s));
            right.localScale = fold;
            left.localScale = fold;
            right.localPosition += new Vector3(0f, 0f, 0.18f * s);
            left.localPosition += new Vector3(0f, 0f, 0.18f * s);
        }
    }
}
