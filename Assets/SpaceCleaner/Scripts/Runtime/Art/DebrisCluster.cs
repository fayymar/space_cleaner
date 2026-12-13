using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art pass A11 ("scale of a polluted orbit"): every logical debris piece is drawn as a small aggregate —
    /// the main model plus a few tiny fragments drifting with it (flakes, bolts, wire bits). The fragments are
    /// pure presentation of the SAME logical object: no colliders of their own, not counted, not saved, and they
    /// vanish together with their piece when it is collected (children of the piece / rebuilt with the far ring),
    /// so a fully cleaned sector is empty. Deterministic from the debris id.
    ///
    /// A12 fix ("debris that cannot be picked up"): the fragments used to float up to 1.05 piece units away from
    /// the centre while the piece's grab collider had a fixed radius of 0.75, so players aimed at a fragment and
    /// nothing happened. Fragments now hug the silhouette of their own piece (offset relative to the real mesh
    /// radius) and the piece's collider is fitted to cover the whole aggregate (<see cref="BoundingRadius"/>).
    /// </summary>
    public static class DebrisCluster
    {
        public const string ChildName = "ArtCluster";
        public const int MaxFragments = 4;

        /// <summary>Fragment centres sit at this fraction range of the piece radius (touching its silhouette).</summary>
        public const float MinOffset = 0.7f, MaxOffset = 0.95f;

        /// <summary>Fragment size as a fraction of a debris model (they are 2–5 times smaller than their piece).</summary>
        public const float MinScale = 0.12f, MaxScale = 0.22f;

        // Small, flat or thin debris types read best as fragments: bolt, wire, panel, hull section.
        private static readonly int[] FragmentTypes = { 0, 1, 3, 6, 0, 3 };

        public struct Fragment
        {
            public int Type;
            public int Variant;
            public Vector3 Offset;
            public Quaternion Rotation;
            public float Scale;
        }

        private static uint Hash(int id, int salt)
        {
            uint h = (uint)id * 2654435761u ^ (uint)(salt * 40503 + 0x9E3779B9);
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            h *= 3266489917u;
            h ^= h >> 16;
            return h;
        }

        private static float H01(int id, int salt) => (Hash(id, salt) & 0xFFFFFF) / 16777215f;

        /// <summary>2..4 fragments per piece.</summary>
        public static int Count(int id) => 2 + (int)(Hash(id, 7) % 3u);

        /// <summary>
        /// Fragment <paramref name="i"/> of a piece whose own model has radius <paramref name="pieceRadius"/>
        /// (model space, before the piece scale).
        /// </summary>
        public static Fragment Get(int id, int i, System.Func<int, int> variantCount, float pieceRadius = 1f)
        {
            int type = FragmentTypes[Hash(id, 11 + i) % (uint)FragmentTypes.Length];
            int n = variantCount != null ? Mathf.Max(1, variantCount(type)) : 1;
            var dir = new Vector3(H01(id, 20 + i) * 2f - 1f, (H01(id, 30 + i) * 2f - 1f) * 0.7f, H01(id, 40 + i) * 2f - 1f);
            if (dir.sqrMagnitude < 0.01f)
            {
                dir = Vector3.right;
            }

            float r = Mathf.Max(0.05f, pieceRadius);
            return new Fragment
            {
                Type = type,
                Variant = (int)(Hash(id, 50 + i) % (uint)n),
                Offset = dir.normalized * (r * Mathf.Lerp(MinOffset, MaxOffset, H01(id, 60 + i))),
                Rotation = Quaternion.Euler(H01(id, 70 + i) * 360f, H01(id, 80 + i) * 360f, H01(id, 90 + i) * 360f),
                Scale = Mathf.Lerp(MinScale, MaxScale, H01(id, 100 + i)),
            };
        }

        /// <summary>
        /// Radius (piece model space) that contains the main model and every fragment: the size the grab collider
        /// must have so that aiming at any visible part of the aggregate targets the piece.
        /// </summary>
        public static float BoundingRadius(float pieceRadius, float fragmentModelRadius)
        {
            return Mathf.Max(pieceRadius, pieceRadius * MaxOffset + MaxScale * Mathf.Max(0f, fragmentModelRadius));
        }

        private static readonly Dictionary<Mesh, float> Radii = new Dictionary<Mesh, float>();

        /// <summary>Distance from the model origin to the farthest corner of its bounds (cached per mesh).</summary>
        public static float MeshRadius(Mesh mesh)
        {
            if (mesh == null)
            {
                return 0.5f;
            }

            if (!Radii.TryGetValue(mesh, out float r))
            {
                var b = mesh.bounds;
                r = b.center.magnitude + b.extents.magnitude;
                Radii[mesh] = r;
            }

            return r;
        }

        /// <summary>Fits a piece's trigger sphere to its visible aggregate (model + fragments). Returns the radius.</summary>
        public static float FitCollider(SphereCollider col, Mesh mesh, bool withFragments, float fragmentModelRadius = 0.5f)
        {
            float r = MeshRadius(mesh);
            float radius = withFragments ? BoundingRadius(r, fragmentModelRadius) : r;
            radius = Mathf.Max(0.3f, radius);
            if (col != null)
            {
                col.center = Vector3.zero;
                col.radius = radius;
            }

            return radius;
        }

        /// <summary>
        /// Creates or refreshes the fragment children of a near (GameObject) piece. Returns true when fragments
        /// are shown (the caller then fits the collider to the whole aggregate).
        /// </summary>
        public static bool Dress(Transform piece, int id, DebrisField field, Material material)
        {
            if (field == null || ArtLibrary.Active == null || material == null)
            {
                return false;
            }

            var filter = piece.GetComponent<MeshFilter>();
            float pieceRadius = MeshRadius(filter != null ? filter.sharedMesh : null);
            var root = piece.Find(ChildName);
            if (root == null)
            {
                var go = new GameObject(ChildName);
                go.layer = piece.gameObject.layer;
                root = go.transform;
                root.SetParent(piece, false);
                for (int i = 0; i < MaxFragments; i++)
                {
                    var f = new GameObject("Fragment" + i);
                    f.layer = go.layer;
                    f.transform.SetParent(root, false);
                    f.AddComponent<MeshFilter>();
                    var r = f.AddComponent<MeshRenderer>();
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            int count = Count(id);
            for (int i = 0; i < MaxFragments; i++)
            {
                var t = root.GetChild(i);
                bool on = i < count;
                t.gameObject.SetActive(on);
                if (!on)
                {
                    continue;
                }

                var frag = Get(id, i, field.VariantCount, pieceRadius);
                t.localPosition = frag.Offset;
                t.localRotation = frag.Rotation;
                t.localScale = Vector3.one * frag.Scale;
                t.GetComponent<MeshFilter>().sharedMesh = field.VariantMesh(frag.Type, frag.Variant, 1);
                t.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            return true;
        }

        /// <summary>Largest model radius among the fragment types (for <see cref="BoundingRadius"/>).</summary>
        public static float FragmentModelRadius(DebrisField field)
        {
            if (field == null)
            {
                return 0.5f;
            }

            float r = 0f;
            foreach (int type in FragmentTypes)
            {
                int n = field.VariantCount(type);
                for (int v = 0; v < n; v++)
                {
                    r = Mathf.Max(r, MeshRadius(field.VariantMesh(type, v, 1)));
                }
            }

            return r > 0f ? r : 0.5f;
        }
    }
}
