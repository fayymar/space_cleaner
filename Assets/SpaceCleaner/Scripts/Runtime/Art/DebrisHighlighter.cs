using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// A12 — Debris Visibility System: the suit's "object detection" overlay that makes real, interactive debris
    /// readable against the stars without turning space into a neon garland.
    /// <list type="bullet">
    /// <item>long range (≈22 m … detection range): a soft camera-facing halo per piece, one instanced draw;</item>
    /// <item>mid range (≈3 … 55 m): a thin Fresnel contour over the piece's own mesh (instanced per mesh, the
    /// object's material is never changed, no material per piece);</item>
    /// <item>close range: both fade out, so the real model and its materials are seen;</item>
    /// <item>under the crosshair: a stronger, brighter contour (smoothly blended).</item>
    /// </list>
    /// Only real interactive objects are considered: debris still in the world (ledger), in open sectors, not
    /// flying into the suit, plus the still-attached parts of large wrecks (orange: "dismantle"). Decorative things
    /// (cluster fragments, dust, vessels) are never touched. Depth-tested: nothing shows through vessel walls.
    /// No lights, no per-object materials; per-frame work is a distance sort of the candidates in range.
    /// </summary>
    public sealed class DebrisHighlighter : MonoBehaviour
    {
        private const int MaxInstancesPerDraw = 1023;

        private GameRoot _root;
        private Material _rim, _halo;
        private Mesh _quad;
        private DebrisHighlightConfig _cfg;

        private sealed class Batch
        {
            public Mesh Mesh;
            public Matrix4x4[] Matrices = new Matrix4x4[64];
            public Vector4[] Colors = new Vector4[64];
            public float[] Inflate = new float[64];
            public int Count;
            public MaterialPropertyBlock Block; // created on first draw (not allowed in a MonoBehaviour field initializer)

            public void Push(in Matrix4x4 m, Vector4 c, float inflate)
            {
                if (Count == Matrices.Length)
                {
                    int n = Mathf.Min(MaxInstancesPerDraw, Count * 2);
                    if (Count >= n)
                    {
                        return;
                    }

                    System.Array.Resize(ref Matrices, n);
                    System.Array.Resize(ref Colors, n);
                    System.Array.Resize(ref Inflate, n);
                    Block = null; // array sizes are fixed per block: a new one on the next draw
                }

                Matrices[Count] = m;
                Colors[Count] = c;
                Inflate[Count] = inflate;
                Count++;
            }
        }

        private struct Candidate
        {
            public float Distance;
            public Transform Transform;
            public Mesh Mesh;
            public Vector3 Position;
            public float Radius;
            public Color Color;
            public int Key;

            /// <summary>M12: scanner pulse weight 0..1 (0 = not revealed by a pulse).</summary>
            public float Scan;

            /// <summary>
            /// M14: in dense clusters there are far more candidates than outlines; the cap keeps the aimed object (3),
            /// component containers (2) and wreck parts (1) before ordinary debris (0), each group nearest first.
            /// </summary>
            public int Priority;
        }

        private readonly Dictionary<Mesh, Batch> _rimBatches = new Dictionary<Mesh, Batch>();
        private Batch _haloBatch;
        private readonly List<Candidate> _rimCandidates = new List<Candidate>();
        private readonly List<Candidate> _haloCandidates = new List<Candidate>();
        private readonly HashSet<int> _seenFar = new HashSet<int>();
        private readonly HashSet<int> _rimIds = new HashSet<int>();
        private static readonly int ColorId = Shader.PropertyToID("_HLColor");
        private static readonly int InflateId = Shader.PropertyToID("_HLInflate");
        private static readonly System.Comparison<Candidate> ByDistance = (a, b) => a.Priority != b.Priority ? b.Priority.CompareTo(a.Priority) : a.Distance.CompareTo(b.Distance);

        private int _aimKey = int.MinValue;
        private float _aimBlend;

        public int RimCount { get; private set; }
        public int HaloCount { get; private set; }

        /// <summary>Debris ids highlighted in the last frame (tests: only real world debris may be here).</summary>
        public readonly List<int> HighlightedIds = new List<int>();

        /// <summary>Debris ids the lock magnet is pulling now (set by ToolController; outlined cyan like a scan).</summary>
        public static readonly HashSet<int> MagnetLocked = new HashSet<int>();

        public bool Ready => _rim != null && _halo != null && _haloBatch != null && _cfg != null;

        // ---------------------------------------------------------------- M12: scanner pulse

        private Vector3 _scanOrigin;
        private float _scanStart = -1e6f;
        private float _scanSpeed = 80f;
        private float _scanRadius;
        private float _scanHold;
        private bool _scanDebris;

        /// <summary>
        /// M12: a scanner pulse outlines the debris (cyan) and wreck parts (orange) it passes, for <paramref name="hold"/>
        /// seconds after the front reached each of them. Uses the same instanced contours (nothing new is created).
        /// </summary>
        public void BeginScan(Vector3 origin, float radius, float speed, float hold, bool debris)
        {
            _scanOrigin = origin;
            _scanStart = Time.time;
            _scanRadius = Mathf.Max(0f, radius);
            _scanSpeed = Mathf.Max(1f, speed);
            _scanHold = Mathf.Max(0f, hold);
            _scanDebris = debris;
        }

        public bool ScanActive => _scanDebris && Time.time - _scanStart < _scanRadius / _scanSpeed + _scanHold;

        /// <summary>Pulse weight of a position now: flashes when the front passes, holds, fades over the last 1.5 s.</summary>
        public float ScanWeight(Vector3 position)
        {
            if (!_scanDebris)
            {
                return 0f;
            }

            float d = Vector3.Distance(position, _scanOrigin);
            if (d > _scanRadius)
            {
                return 0f;
            }

            float t = Time.time - _scanStart - d / _scanSpeed;
            if (t < 0f || t > _scanHold)
            {
                return 0f;
            }

            float flash = 1f + 0.6f * Mathf.Clamp01(1f - t / 0.5f);
            float fade = Mathf.Clamp01((_scanHold - t) / 1.5f);
            return 0.75f * flash * fade;
        }

        public void Bind(GameRoot root)
        {
            _root = root;
            _cfg = DebrisHighlightConfig.Active;
            var art = ArtLibrary.Active;
            if (_rim == null && art != null && art.HighlightRim != null)
            {
                _rim = new Material(art.HighlightRim) { name = "SC_HighlightRim_Runtime", hideFlags = HideFlags.DontSave, enableInstancing = true };
            }

            if (_halo == null && art != null && art.HighlightHalo != null)
            {
                _halo = new Material(art.HighlightHalo) { name = "SC_HighlightHalo_Runtime", hideFlags = HideFlags.DontSave, enableInstancing = true };
            }

            if (_quad == null)
            {
                _quad = new Mesh { name = "HighlightQuad", hideFlags = HideFlags.DontSave };
                _quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
                _quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                _quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                _quad.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            }

            _haloBatch ??= new Batch();
            _haloBatch.Mesh = _quad;
        }

        private void OnDestroy()
        {
            if (_rim != null)
            {
                Destroy(_rim);
            }

            if (_halo != null)
            {
                Destroy(_halo);
            }

            if (_quad != null)
            {
                Destroy(_quad);
            }
        }

        /// <summary>Detection range now: the player's setting clamped to the configured maximum.</summary>
        public float Range => Mathf.Min(GameSettings.DebrisHighlightRange, _cfg != null ? _cfg.MaxRange : 140f);

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.DebrisHighlighter.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            RimCount = HaloCount = 0;
            HighlightedIds.Clear();
            _rimIds.Clear();
            var streamer = _root != null ? _root.Streamer : null;
            bool normal = GameSettings.DebrisHighlight;
            bool scan = ScanActive;
            if (streamer != null)
            {
                streamer.HighlightRadius = Mathf.Max(normal ? Range : 0f, scan ? _scanRadius : 0f);
            }

            var s = _root != null ? _root.Session : null;
            var cam = Camera.main;
            if (!Ready || s == null || cam == null || (!normal && !scan) || _root.TitleOpen || _root.IsTraveling)
            {
                return;
            }

            float user = GameSettings.DebrisHighlightIntensity / GameSettings.DefaultHighlightIntensity; // 55 % = 1×
            float intensity = normal ? _cfg.Intensity * user : 0f;
            float scanIntensity = _cfg.Intensity * Mathf.Lerp(0.6f, 1f, GameSettings.ScanEffectIntensity);
            if (intensity <= 0.001f && !scan)
            {
                return;
            }

            _rim.SetFloat("_Power", _cfg.RimPower);
            Vector3 camPos = cam.transform.position;
            Vector3 camFwd = cam.transform.forward;
            float range = Mathf.Max(normal ? Range : 0f, scan ? _scanRadius : 0f);
            float pixelAngle = cam.fieldOfView * Mathf.Deg2Rad / 1080f; // radians per 1080p reference pixel
            float cosView = Mathf.Cos(Mathf.Min(89f, cam.fieldOfView * 0.5f * Mathf.Max(1f, cam.aspect) + 12f) * Mathf.Deg2Rad);

            // the aimed object (bright contour), from the crosshair logic
            int aimKey = AimKey();
            if (aimKey != _aimKey)
            {
                _aimKey = aimKey;
                _aimBlend = 0f;
            }

            _aimBlend = Mathf.MoveTowards(_aimBlend, aimKey != int.MinValue ? 1f : 0f, Time.unscaledDeltaTime * _cfg.TransitionSpeed);

            _rimCandidates.Clear();
            _haloCandidates.Clear();
            _seenFar.Clear();
            using (PmCollect.Auto())
            {
                CollectDebris(s, camPos, camFwd, cosView, range);
                CollectWrecks(s, camPos, camFwd, cosView, range);
                CollectContainers(s, camPos, camFwd, cosView, range);
            }

            foreach (var b in _rimBatches.Values)
            {
                b.Count = 0;
            }

            _haloBatch.Count = 0;
            int rimMax = Mathf.Min(_rimCandidates.Count, _cfg.MaxRimObjects);
            using (PmSelect.Auto())
            {
                Nearest(_rimCandidates, rimMax);
            }

            for (int i = 0; i < rimMax; i++)
            {
                var c = _rimCandidates[i];
                bool aimed = c.Key == _aimKey;
                float w = intensity > 0f ? _cfg.RimWeight(c.Distance) : 0f;
                float aim = aimed && normal ? _aimBlend : 0f;
                w = Mathf.Max(w, aim); // the aimed object keeps its contour even very close
                if ((w <= 0.003f && c.Scan <= 0.003f) || c.Mesh == null)
                {
                    continue;
                }

                float strength = Mathf.Max(_cfg.RimIntensity * intensity * w * (1f + (_cfg.AimBoost - 1f) * aim), _cfg.RimIntensity * scanIntensity * c.Scan);
                Color col = Color.Lerp(c.Color, _cfg.Aimed, aim) * strength;
                float px = Mathf.Lerp(_cfg.OutlinePixels, _cfg.AimOutlinePixels, aim);
                float inflate = Mathf.Clamp(px * pixelAngle * c.Distance / Mathf.Max(0.05f, c.Radius), 0.01f, 0.6f);
                if (!_rimBatches.TryGetValue(c.Mesh, out var batch))
                {
                    batch = new Batch { Mesh = c.Mesh };
                    _rimBatches[c.Mesh] = batch;
                }

                batch.Push(c.Transform.localToWorldMatrix, col, inflate);
                RimCount++;
                if (c.Key >= 0 && _rimIds.Add(c.Key))
                {
                    HighlightedIds.Add(c.Key);
                }
            }

            int haloMax = Mathf.Min(_haloCandidates.Count, _cfg.MaxHalos);
            using (PmSelect.Auto())
            {
                Nearest(_haloCandidates, haloMax);
            }

            for (int i = 0; i < haloMax; i++)
            {
                var c = _haloCandidates[i];
                float w = intensity > 0f ? _cfg.HaloWeight(c.Distance, Range) : 0f;
                if (w <= 0.003f && c.Scan <= 0.003f)
                {
                    continue;
                }

                float size = Mathf.Max(c.Radius * 3f, _cfg.HaloPixels * pixelAngle * c.Distance);
                Color col = c.Color * Mathf.Max(_cfg.HaloIntensity * intensity * w, _cfg.HaloIntensity * 1.6f * scanIntensity * c.Scan);
                _haloBatch.Push(Matrix4x4.TRS(c.Position, Quaternion.identity, Vector3.one * size), col, c.Radius);
                HaloCount++;
                if (c.Key >= 0 && _rimIds.Add(c.Key))
                {
                    HighlightedIds.Add(c.Key);
                }
            }

            var bounds = new Bounds(camPos, Vector3.one * (range * 2f + 50f));
            foreach (var b in _rimBatches.Values)
            {
                Draw(_rim, b, bounds);
            }

            Draw(_halo, _haloBatch, bounds);
        }

        private static readonly Unity.Profiling.ProfilerMarker PmCollect = new Unity.Profiling.ProfilerMarker("SC.DebrisHighlighter.Collect");
        private static readonly Unity.Profiling.ProfilerMarker PmSelect = new Unity.Profiling.ProfilerMarker("SC.DebrisHighlighter.Select");

        /// <summary>
        /// Full pass D (CPU): only the nearest <paramref name="k"/> candidates are drawn, and their order does not matter
        /// (additive contours and halos), so instead of sorting thousands of far pieces every frame the k nearest are
        /// moved to the front with a quickselect (O(n)). Same set as the full sort; -sc-perf-legacy sorts as before.
        /// </summary>
        private static void Nearest(List<Candidate> list, int k)
        {
            if (ArtLighting.LegacyPerf)
            {
                list.Sort(ByDistance);
                return;
            }

            ListSelect.Smallest(list, k, ByDistance);
        }

        private void Draw(Material mat, Batch b, Bounds bounds)
        {
            if (b.Count == 0 || b.Mesh == null)
            {
                return;
            }

            b.Block ??= new MaterialPropertyBlock();
            b.Block.SetVectorArray(ColorId, b.Colors);
            b.Block.SetFloatArray(InflateId, b.Inflate);
            var rp = new RenderParams(mat)
            {
                worldBounds = bounds,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                layer = gameObject.layer,
                matProps = b.Block,
            };
            Graphics.RenderMeshInstanced(rp, b.Mesh, 0, b.Matrices, b.Count);
        }

        /// <summary>Key of the object under the crosshair: debris id, or -(wreck*64+part)-2 for a wreck part.</summary>
        private int AimKey()
        {
            var it = _root.Interactor;
            if (it != null && it.Target is DebrisPiece p)
            {
                return p.DebrisId;
            }

            if (it != null && it.FarDebris != null)
            {
                return it.FarDebris.DebrisId;
            }

            var tools = _root.Tools;
            var mount = tools != null ? tools.AimedPoint : null;
            if (mount != null)
            {
                return WreckKey(mount.WreckId, mount.PointIndex);
            }

            if (it != null && it.LookWreck != null && it.LookWreck.Point >= 0)
            {
                return WreckKey(it.LookWreck.WreckId, it.LookWreck.Point);
            }

            return int.MinValue;
        }

        private static int WreckKey(int wreck, int part) => -(wreck * 64 + part) - 2;

        private bool Visible(Vector3 pos, Vector3 camPos, Vector3 camFwd, float cosView, float radius, out float distance)
        {
            Vector3 d = pos - camPos;
            distance = d.magnitude;
            if (distance < 0.001f)
            {
                return false;
            }

            // generous cone test (radius-aware), the GPU clips the rest
            return Vector3.Dot(d, camFwd) >= distance * cosView - radius;
        }

        private void CollectDebris(GameSession s, Vector3 camPos, Vector3 camFwd, float cosView, float range)
        {
            var field = _root.Field;
            if (field != null)
            {
                var pieces = field.Pieces;
                for (int i = 0; i < pieces.Count; i++)
                {
                    AddPiece(s, pieces[i], camPos, camFwd, cosView, range);
                }
            }

            var streamer = _root.Streamer;
            if (streamer == null)
            {
                return;
            }

            foreach (var p in streamer.ActivePieces)
            {
                AddPiece(s, p, camPos, camFwd, cosView, range);
            }

            var far = streamer.FarNearby;
            for (int i = 0; i < far.Count; i++)
            {
                var f = far[i];
                if (_seenFar.Contains(f.Id) || !s.Ledger.IsValidId(f.Id) || s.Ledger.GetLocation(f.Id) != DebrisLocation.World)
                {
                    continue;
                }

                if (!Visible(f.Position, camPos, camFwd, cosView, f.Radius, out float dist) || dist > range)
                {
                    continue;
                }

                float sw = ScanWeight(f.Position);
                if ((dist > Range || !GameSettings.DebrisHighlight) && sw <= 0f)
                {
                    continue;
                }

                _haloCandidates.Add(new Candidate { Distance = dist, Position = f.Position, Radius = f.Radius, Color = _cfg.Collectable, Key = f.Id, Scan = sw });
            }
        }

        private void AddPiece(GameSession s, DebrisPiece p, Vector3 camPos, Vector3 camFwd, float cosView, float range)
        {
            if (p == null || !p.gameObject.activeInHierarchy || p.IsBeingCollected)
            {
                return;
            }

            int id = p.DebrisId;
            if (!s.Ledger.IsValidId(id) || s.Ledger.GetLocation(id) != DebrisLocation.World || !s.IsSectorUnlocked(s.SectorOf(id)))
            {
                return;
            }

            _seenFar.Add(id); // a streamed piece is never also drawn from the far list
            var t = p.transform;
            var filter = ArtLighting.LegacyPerf ? p.GetComponent<MeshFilter>() : p.Filter;
            var mesh = filter != null ? filter.sharedMesh : null;
            float radius = DebrisCluster.MeshRadius(mesh) * t.lossyScale.x;
            Vector3 pos = t.position;
            if (!Visible(pos, camPos, camFwd, cosView, radius, out float dist) || dist > range)
            {
                return;
            }

            float sw = ScanWeight(pos);
            if (MagnetLocked.Contains(id))
            {
                sw = Mathf.Max(sw, 0.85f); // the lock magnet holds it: a soft cyan contour at any distance
            }

            if ((dist > Range || !GameSettings.DebrisHighlight) && sw <= 0f)
            {
                return;
            }

            var c = new Candidate { Distance = dist, Transform = t, Mesh = mesh, Position = pos, Radius = radius, Color = _cfg.Collectable, Key = id, Scan = sw, Priority = id == _aimKey ? 3 : 0 };
            if (dist < _cfg.RimFadeOutEnd || id == _aimKey || sw > 0f)
            {
                _rimCandidates.Add(c);
            }

            if (dist > _cfg.HaloFadeInStart)
            {
                _haloCandidates.Add(c);
            }
        }

        /// <summary>M12: technical containers with research components (gold: "rare").</summary>
        private void CollectContainers(GameSession s, Vector3 camPos, Vector3 camFwd, float cosView, float range)
        {
            var field = _root.Components;
            if (field == null)
            {
                return;
            }

            var views = field.Views;
            for (int i = 0; i < views.Count; i++)
            {
                var v = views[i];
                if (v == null || !v.gameObject.activeInHierarchy || !v.CanInteract(_root))
                {
                    continue;
                }

                var t = v.transform;
                var mesh = v.GetComponent<MeshFilter>().sharedMesh;
                float radius = DebrisCluster.MeshRadius(mesh) * t.lossyScale.x;
                Vector3 pos = t.position;
                if (!Visible(pos, camPos, camFwd, cosView, radius, out float dist) || dist > range)
                {
                    continue;
                }

                float sw = ScanWeight(pos);
                if ((dist > Range || !GameSettings.DebrisHighlight) && sw <= 0f)
                {
                    continue;
                }

                var c = new Candidate { Distance = dist, Transform = t, Mesh = mesh, Position = pos, Radius = radius, Color = _cfg.Rare, Key = -1_000_000 - v.SourceIndex, Scan = sw, Priority = 2 };
                if (dist < _cfg.RimFadeOutEnd || sw > 0f)
                {
                    _rimCandidates.Add(c);
                }

                if (dist > _cfg.HaloFadeInStart)
                {
                    _haloCandidates.Add(c);
                }
            }
        }

        private void CollectWrecks(GameSession s, Vector3 camPos, Vector3 camFwd, float cosView, float range)
        {
            var wrecks = _root.Wrecks;
            if (wrecks == null)
            {
                return;
            }

            for (int w = 0; w < wrecks.Count; w++)
            {
                if (s.IsWreckDestroyed(w) || !s.IsValidWreck(w) || !s.IsSectorUnlocked(s.Wrecks[w].SectorIndex))
                {
                    continue;
                }

                var root = wrecks.GetWreck(w);
                if (root == null || !root.gameObject.activeInHierarchy)
                {
                    continue;
                }

                int parts = wrecks.PartCount(w);
                for (int p = 0; p < parts; p++)
                {
                    if (s.IsPointCut(w, p))
                    {
                        continue;
                    }

                    var part = wrecks.GetAttachedPart(w, p);
                    if (part == null || !part.activeInHierarchy)
                    {
                        continue;
                    }

                    var t = part.transform;
                    var filter = part.GetComponent<MeshFilter>();
                    var mesh = filter != null ? filter.sharedMesh : null;
                    float radius = DebrisCluster.MeshRadius(mesh) * t.lossyScale.x;
                    Vector3 pos = t.position;
                    if (!Visible(pos, camPos, camFwd, cosView, radius, out float dist) || dist > range)
                    {
                        continue;
                    }

                    float sw = ScanWeight(pos);
                    if ((dist > Range || !GameSettings.DebrisHighlight) && sw <= 0f)
                    {
                        continue;
                    }

                    int key = WreckKey(w, p);
                    var c = new Candidate { Distance = dist, Transform = t, Mesh = mesh, Position = pos, Radius = radius, Color = _cfg.Dismantle, Key = key, Scan = sw, Priority = key == _aimKey ? 3 : 1 };
                    if (dist < _cfg.RimFadeOutEnd || key == _aimKey || sw > 0f)
                    {
                        _rimCandidates.Add(c);
                    }

                    if (dist > _cfg.HaloFadeInStart)
                    {
                        _haloCandidates.Add(c);
                    }
                }
            }
        }
    }
}
