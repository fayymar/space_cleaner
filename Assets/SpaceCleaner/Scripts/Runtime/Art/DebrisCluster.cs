using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art pass A11 ("scale of a polluted orbit"): every logical debris piece is drawn as a small aggregate —
    /// the main model plus a few tiny fragments drifting with it (flakes, bolts, wire bits). The fragments are
    /// pure presentation of the SAME logical object: no colliders, not counted, not saved, and they vanish
    /// together with their piece when it is collected (children of the piece / rebuilt with the far ring),
    /// so a fully cleaned sector is empty. Deterministic from the debris id.
    /// </summary>
    public static class DebrisCluster
    {
        public const string ChildName = "ArtCluster";
        public const int MaxFragments = 4;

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

        public static Fragment Get(int id, int i, System.Func<int, int> variantCount)
        {
            int type = FragmentTypes[Hash(id, 11 + i) % (uint)FragmentTypes.Length];
            int n = variantCount != null ? Mathf.Max(1, variantCount(type)) : 1;
            var dir = new Vector3(H01(id, 20 + i) * 2f - 1f, (H01(id, 30 + i) * 2f - 1f) * 0.7f, H01(id, 40 + i) * 2f - 1f);
            if (dir.sqrMagnitude < 0.01f)
            {
                dir = Vector3.right;
            }

            return new Fragment
            {
                Type = type,
                Variant = (int)(Hash(id, 50 + i) % (uint)n),
                Offset = dir.normalized * Mathf.Lerp(0.55f, 1.05f, H01(id, 60 + i)),
                Rotation = Quaternion.Euler(H01(id, 70 + i) * 360f, H01(id, 80 + i) * 360f, H01(id, 90 + i) * 360f),
                Scale = Mathf.Lerp(0.12f, 0.26f, H01(id, 100 + i)),
            };
        }

        /// <summary>Creates or refreshes the fragment children of a near (GameObject) piece.</summary>
        public static void Dress(Transform piece, int id, DebrisField field, Material material)
        {
            if (field == null || ArtLibrary.Active == null || material == null)
            {
                return;
            }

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

                var frag = Get(id, i, field.VariantCount);
                t.localPosition = frag.Offset;
                t.localRotation = frag.Rotation;
                t.localScale = Vector3.one * frag.Scale;
                t.GetComponent<MeshFilter>().sharedMesh = field.VariantMesh(frag.Type, frag.Variant, 1);
                t.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
        }
    }
}
