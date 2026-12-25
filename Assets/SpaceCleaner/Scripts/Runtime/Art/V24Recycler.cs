using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// RECYCLE-01 A+B+C+E around the approved V2.3 furnace: the gateway ring (A) and the lit inner ring (B) frame the portal face (E)
    /// at the intake, the rotor (C) turns at the far end. Scenery only: the furnace keeps its body, collider, intake point and zone.
    /// </summary>
    public sealed class V24Recycler : MonoBehaviour
    {
        public const string ObjectName = "V24Recycler";
        private const string SwirlTexture = "V24/V24_RecyclerVortex";
        private const float Front = -1.79f; // the intake disc of the V2.3 furnace

        [SerializeField] private Transform swirl, ring, rotor;

        public static V24Recycler Create(Transform furnace, Renderer mouth)
        {
            if (!V24Props.Has(V24Props.RecyclerGate) || !V24Props.Has(V24Props.RecyclerGateway) || !V24Props.Has(V24Props.RecyclerPortal))
            {
                return null;
            }

            var root = PrototypeWorldBuilder.Child(ObjectName, furnace).transform;
            var r = root.gameObject.AddComponent<V24Recycler>();
            V24Props.Place(root, V24Props.RecyclerGate, 0, new Vector3(0f, 0f, Front - 0.26f), Quaternion.identity);
            V24Props.Place(root, V24Props.RecyclerGateway, 0, new Vector3(0f, 0f, Front - 0.1f), Quaternion.identity);
            r.ring = V24Props.Place(root, V24Props.RecyclerPortal, 0, new Vector3(0f, 0f, Front - 0.4f), Quaternion.identity).transform;
            var turbine = V24Props.Place(root, V24Props.RecyclerRotor, 0, new Vector3(0f, 0f, 6.55f), Quaternion.identity);
            r.rotor = turbine != null ? turbine.transform : null;

            // the pulsing disc of the intake shows the portal's own swirl, in front of the portal's still face
            var picture = Resources.Load<Texture2D>(SwirlTexture);
            if (mouth != null && picture != null)
            {
                mouth.sharedMaterial.SetTexture("_BaseMap", picture);
                mouth.GetComponent<MeshFilter>().sharedMesh = Disc(48);
                mouth.transform.localRotation = Quaternion.identity;
                mouth.transform.localScale = new Vector3(0.93f, 0.93f, 1f);
                mouth.transform.localPosition = new Vector3(0f, 0f, Front - 0.02f);
                r.swirl = mouth.transform;
            }

            return r;
        }

        /// <summary>A unit disc facing -Z with the picture across it.</summary>
        private static Mesh Disc(int segments)
        {
            var v = new Vector3[segments + 1];
            var uv = new Vector2[segments + 1];
            var n = new Vector3[segments + 1];
            var t = new int[segments * 3];
            uv[0] = new Vector2(0.5f, 0.5f);
            n[0] = Vector3.back;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                v[i + 1] = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                uv[i + 1] = new Vector2(0.5f + Mathf.Cos(a) * 0.485f, 0.5f + Mathf.Sin(a) * 0.485f);
                n[i + 1] = Vector3.back;
                t[i * 3] = 0;
                t[i * 3 + 1] = (i + 1) % segments + 1;
                t[i * 3 + 2] = i + 1;
            }

            var m = new Mesh { name = "V24_IntakeDisc", vertices = v, uv = uv, normals = n, triangles = t };
            m.RecalculateBounds();
            return m;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (swirl != null)
            {
                swirl.Rotate(0f, 0f, 14f * dt, Space.Self);
            }

            ring.Rotate(0f, 0f, -6f * dt, Space.Self);
            if (rotor != null)
            {
                rotor.Rotate(0f, 0f, 10f * dt, Space.Self);
            }
        }
    }
}
