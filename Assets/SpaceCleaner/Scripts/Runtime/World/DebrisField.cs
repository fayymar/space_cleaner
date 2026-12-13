using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Spawns the visual pieces of debris from the deterministic spawn plan when the game starts,
    /// and keeps their visibility in sync with the ledger (collected → hidden, returned → shown).
    /// The scene file only stores this component and the shared meshes/materials, not 300 objects.
    /// M4: holds the explicit pieces only (landing zone and the parts of every large wreck); the
    /// small debris of the far sectors is streamed by <see cref="SectorStreamer"/>.
    /// </summary>
    public sealed class DebrisField : MonoBehaviour
    {
        [SerializeField] private Mesh[] typeMeshes = new Mesh[0];
        [SerializeField] private Material[] typeMaterials = new Material[0];
        [SerializeField] private SpaceCleanerConfig previewConfig;

        private readonly List<DebrisPiece> _pieces = new List<DebrisPiece>();
        private readonly Dictionary<int, DebrisPiece> _byId = new Dictionary<int, DebrisPiece>();

        public IReadOnlyList<DebrisPiece> Pieces => _pieces;

        public int VisibleCount
        {
            get
            {
                int n = 0;
                foreach (var p in _pieces)
                {
                    if (p != null && p.gameObject.activeSelf)
                    {
                        n++;
                    }
                }

                return n;
            }
        }

        public void Setup(Mesh[] meshes, Material[] materials, SpaceCleanerConfig config)
        {
            typeMeshes = meshes ?? new Mesh[0];
            typeMaterials = materials ?? new Material[0];
            previewConfig = config;
        }

        /// <summary>Creates one GameObject per piece. Pieces already recycled or carried start hidden.</summary>
        public void Spawn(GameSession session)
        {
            Clear();
            var spawns = session.ExplicitSpawns;
            for (int i = 0; i < spawns.Count; i++)
            {
                var s = spawns[i];
                var go = new GameObject("Debris_" + s.Id.ToString("D5"));
                go.layer = gameObject.layer;
                var t = go.transform;
                t.SetParent(transform, false);
                t.localPosition = s.Position.ToVector3();
                t.localRotation = Quaternion.Euler(s.EulerDegrees.ToVector3());
                t.localScale = Vector3.one * s.Scale;

                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = MeshFor(s.TypeIndex, s.Id);
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = MaterialsFor(s.TypeIndex, filter.sharedMesh);
                bool dressed = ArtLibrary.Active != null && DebrisCluster.Dress(t, s.Id, this, ArtLibrary.Active.Atlas);

                // A12: the grab sphere covers the real model (and its fragments) instead of a fixed 0.75 radius,
                // so every visible part of the piece can be aimed at.
                var col = go.AddComponent<SphereCollider>();
                col.isTrigger = true;
                DebrisCluster.FitCollider(col, filter.sharedMesh, dressed, FragmentModelRadius);

                var piece = go.AddComponent<DebrisPiece>();
                piece.Setup(s.Id, s.SpinDegreesPerSecond.ToVector3());
                _pieces.Add(piece);
                _byId[s.Id] = piece;

                go.SetActive(session.Ledger.GetLocation(s.Id) == DebrisLocation.World);
            }
        }

        private float _fragmentModelRadius = -1f;

        /// <summary>A12: largest fragment model radius (cached), used to fit grab colliders to the aggregates.</summary>
        public float FragmentModelRadius => _fragmentModelRadius > 0f ? _fragmentModelRadius : (_fragmentModelRadius = DebrisCluster.FragmentModelRadius(this));

        /// <summary>The explicit piece with this debris id, or null (streamed or unknown ids).</summary>
        public DebrisPiece Get(int id) => _byId.TryGetValue(id, out var piece) ? piece : null;

        public void Clear()
        {
            foreach (var p in _pieces)
            {
                if (p != null)
                {
                    Destroy(p.gameObject);
                }
            }

            _pieces.Clear();
            _byId.Clear();
        }

        /// <summary>
        /// Art pass: the visual variant of a piece (chosen from its id, so the same piece always looks the
        /// same) at a LOD level, from the <see cref="ArtLibrary"/>; the prototype mesh when there is no art.
        /// </summary>
        public Mesh MeshFor(int typeIndex, int id, int lod = 0)
        {
            var art = ArtLibrary.Active;
            if (art != null)
            {
                var m = art.MeshFor(ArtLibrary.DebrisRole(typeIndex), id, lod);
                if (m != null)
                {
                    return m;
                }
            }

            return MeshFor(typeIndex);
        }

        /// <summary>Number of visual variants of a type (1 without art).</summary>
        public int VariantCount(int typeIndex)
        {
            var art = ArtLibrary.Active;
            int n = art != null ? art.VariantCount(ArtLibrary.DebrisRole(typeIndex)) : 0;
            return Mathf.Max(1, n);
        }

        /// <summary>Mesh of a specific variant (far instanced batches are grouped per variant).</summary>
        public Mesh VariantMesh(int typeIndex, int variant, int lod)
        {
            var art = ArtLibrary.Active;
            var m = art != null ? art.VariantMesh(ArtLibrary.DebrisRole(typeIndex), variant, lod) : null;
            return m != null ? m : MeshFor(typeIndex);
        }

        /// <summary>Materials matching <see cref="MeshFor(int,int,int)"/> (shared atlas for art meshes).</summary>
        public Material[] MaterialsFor(int typeIndex, Mesh mesh)
        {
            var art = ArtLibrary.Active;
            if (art != null && art.Atlas != null && art.Find(ArtLibrary.DebrisRole(typeIndex)) != null)
            {
                return art.MaterialsFor(mesh);
            }

            return new[] { MaterialFor(typeIndex) };
        }

        public Mesh MeshFor(int typeIndex)
        {
            var art = ArtLibrary.Active;
            var artMesh = art != null ? art.VariantMesh(ArtLibrary.DebrisRole(typeIndex), 0, 0) : null;
            if (artMesh != null)
            {
                return artMesh;
            }

            if (typeMeshes != null && typeMeshes.Length > 0)
            {
                var m = typeMeshes[Mathf.Clamp(typeIndex, 0, typeMeshes.Length - 1)];
                if (m != null)
                {
                    return m;
                }
            }

            return ProceduralMeshes.Fallback(typeIndex);
        }

        public Material MaterialFor(int typeIndex)
        {
            var art = ArtLibrary.Active;
            if (art != null && art.Atlas != null && art.Find(ArtLibrary.DebrisRole(typeIndex)) != null)
            {
                return art.Atlas;
            }

            if (typeMaterials != null && typeMaterials.Length > 0)
            {
                var m = typeMaterials[Mathf.Clamp(typeIndex, 0, typeMaterials.Length - 1)];
                if (m != null)
                {
                    return m;
                }
            }

            return RuntimeMaterials.Debris(typeIndex);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < _pieces.Count; i++)
            {
                var p = _pieces[i];
                if (p != null && p.gameObject.activeSelf)
                {
                    p.Spin(dt);
                }
            }
        }

        private void OnDrawGizmosSelected()
        {
            // Preview of where the debris will appear in Play mode.
            if (previewConfig == null || previewConfig.Balance == null || _pieces.Count > 0)
            {
                return;
            }

            Gizmos.color = new Color(1f, 0.7f, 0.2f, 0.8f);
            foreach (var s in DebrisFieldGenerator.Generate(previewConfig.Balance))
            {
                Gizmos.DrawWireCube(transform.TransformPoint(s.Position.ToVector3()), Vector3.one * s.Scale);
            }
        }
    }
}
