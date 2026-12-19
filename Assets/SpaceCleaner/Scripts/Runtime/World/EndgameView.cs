using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M15 experiment: the aggregates of the Great Orbital Junkyard as huge instanced clouds of coarse debris (LOD2 of the
    /// tank / panel families), up to 900 pieces each, thinned in proportion to what is left — an aggregate visibly shrinks
    /// as the rigs process it and disappears when it is empty. A worked aggregate shows a cyan beam column (the rig).
    /// No objects, no colliders: nothing here can be grabbed; the bulk processing is the rigs' job.
    /// </summary>
    public sealed class EndgameView : MonoBehaviour
    {
        private const int PerAggregate = 900;
        private GameRoot _root;
        private readonly Dictionary<long, List<Matrix4x4>> _batches = new Dictionary<long, List<Matrix4x4>>();
        private readonly Dictionary<long, (Mesh mesh, Material mat)> _looks = new Dictionary<long, (Mesh, Material)>();
        private Matrix4x4[] _array = new Matrix4x4[1023];
        private float _timer;
        private Material _beam;
        private Mesh _beamMesh;

        public static EndgameView Create(GameRoot root)
        {
            var go = new GameObject("EndgameView");
            var v = go.AddComponent<EndgameView>();
            v._root = root;
            return v;
        }

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.EndgameView.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            var s = _root != null ? _root.Session : null;
            var eg = s?.Endgame;
            if (eg == null || !s.IsSectorUnlocked(s.FindSector(EndgameExperiment.SectorId)))
            {
                return;
            }

            _timer -= Time.deltaTime;
            if (_timer <= 0f)
            {
                _timer = 0.5f;
                Rebuild(s, eg);
            }

            var bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            foreach (var pair in _batches)
            {
                var look = _looks[pair.Key];
                if (look.mesh == null || look.mat == null)
                {
                    continue;
                }

                var rp = new RenderParams(look.mat) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                var list = pair.Value;
                for (int start = 0; start < list.Count; start += 1023)
                {
                    int n = Mathf.Min(1023, list.Count - start);
                    list.CopyTo(start, _array, 0, n);
                    Graphics.RenderMeshInstanced(rp, look.mesh, 0, _array, n);
                }
            }

            DrawRigBeams(eg);
        }

        private void Rebuild(GameSession s, EndgameState eg)
        {
            foreach (var l in _batches.Values)
            {
                l.Clear();
            }

            var art = ArtLibrary.Active;
            int[] types = { 4, 3, 2 }; // tank shards, panels, boards: heavy industrial junk
            foreach (var a in eg.Aggregates)
            {
                int n = Mathf.RoundToInt((float)(PerAggregate * a.RemainingFraction));
                uint h = (uint)(a.Id * 2654435761u);
                for (int i = 0; i < n; i++)
                {
                    h = h * 1664525u + 1013904223u;
                    int type = types[h % 3];
                    float u = ((h >> 8) & 0xFFFF) / 65535f, v = ((h >> 4) & 0xFFF) / 4095f, w = ((h >> 16) & 0xFFFF) / 65535f;
                    var dir = new Vector3(Mathf.Cos(u * 6.2832f) * Mathf.Sqrt(1 - (2 * v - 1) * (2 * v - 1)), 2 * v - 1, Mathf.Sin(u * 6.2832f) * Mathf.Sqrt(1 - (2 * v - 1) * (2 * v - 1)));
                    var pos = a.Center.ToVector3() + dir * a.Radius * Mathf.Pow(w, 0.6f);
                    float size = 1.5f + 4f * (((h >> 3) & 0xFF) / 255f);
                    int variant = (int)((h >> 20) % 3);
                    long key = type * 16 + variant;
                    if (!_batches.TryGetValue(key, out var list))
                    {
                        _batches[key] = list = new List<Matrix4x4>();
                        var mesh = art != null ? art.VariantMesh(ArtLibrary.DebrisRole(type), variant, 2) : ProceduralMeshes.Fallback(type);
                        var mat = art != null ? art.Atlas : RuntimeMaterials.Debris(type);
                        if (mat != null && !mat.enableInstancing)
                        {
                            mat = new Material(mat) { enableInstancing = true, hideFlags = HideFlags.DontSave };
                        }

                        _looks[key] = (mesh, mat);
                    }

                    list.Add(Matrix4x4.TRS(pos, Quaternion.Euler(h % 360, (h >> 7) % 360, (h >> 13) % 360), Vector3.one * size));
                }
            }
        }

        private void DrawRigBeams(EndgameState eg)
        {
            if (_beam == null)
            {
                _beam = RuntimeMaterials.CreateUnlit("RigBeam", new Color(0.2f, 0.85f, 0.95f, 1f));
                _beam.hideFlags = HideFlags.DontSave;
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                _beamMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }

            var rp = new RenderParams(_beam) { worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000f), shadowCastingMode = ShadowCastingMode.Off };
            foreach (var r in eg.Rigs)
            {
                if (r.Aggregate < 0 || r.RelocateLeft > 0)
                {
                    continue;
                }

                var a = eg.Aggregates[r.Aggregate];
                var m = Matrix4x4.TRS(a.Center.ToVector3() + Vector3.up * (a.Radius + 20f), Quaternion.identity, new Vector3(2.5f, a.Radius + 20f, 2.5f));
                Graphics.RenderMesh(rp, _beamMesh, 0, m);
            }
        }
    }
}
