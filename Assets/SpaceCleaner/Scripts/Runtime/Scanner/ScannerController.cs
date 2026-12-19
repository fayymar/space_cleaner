using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceCleaner.Gameplay
{
    /// <summary>What a scanner marker points at.</summary>
    public enum ScanTargetKind
    {
        /// <summary>A technical container with research components (gold).</summary>
        Component = 0,

        /// <summary>A source holding an experimental component, recognised from Mk V on (violet).</summary>
        Experimental = 1,

        /// <summary>Components inside a large wreck (Mk IV+): the wreck itself is marked, never a part through its hull.</summary>
        WreckComponent = 2,

        /// <summary>A story find (black box) from the existing story (white, data icon).</summary>
        Story = 3,

        /// <summary>An existing hazard: an incoming or active debris stream (red).</summary>
        Hazard = 4,
    }

    /// <summary>One marker of the last pulse (or the tracked find). Plain data, kept in a reused list.</summary>
    public struct ScanMarker
    {
        public ScanTargetKind Kind;

        /// <summary>Component source index (Component, Experimental, WreckComponent), else -1.</summary>
        public int Source;

        /// <summary>Story secret id (Story), else null.</summary>
        public string SecretId;

        public Vector3 Position;
        public float RevealAt;
        public float ExpiresAt;
        public bool Tracked;

        public bool Valuable => Kind != ScanTargetKind.Hazard;
    }

    /// <summary>
    /// M12: the suit scanner. Owns the F key: a tap fires a pulse, a long hold toggles the flashlight (threshold in the
    /// settings; a hold never also scans). The pulse is an augmented-reality wave of the helmet: a translucent cyan shell
    /// and a sweep over real surfaces (depth-tested, never through vessel walls), the debris highlighter outlines debris
    /// and wrecks as the front passes, and the HUD shows markers for valuable finds as the front reaches them.
    /// Targets come from existing registries only: the session's component sources (a few dozen, no scan over the
    /// billions of debris), the story's black boxes and the active hazards — no fake targets. Markers vanish as soon as
    /// their object is taken. Costs no oxygen, credits or fuel. One shared material and mesh, nothing per target.
    /// </summary>
    public sealed class ScannerController : MonoBehaviour
    {
        private GameRoot _root;
        private readonly TapHoldClassifier _f = new TapHoldClassifier();
        private readonly List<ScanMarker> _markers = new List<ScanMarker>();
        private readonly List<int> _hits = new List<int>();
        private Material _pulseMat;
        private Mesh _sphere;
        private MaterialPropertyBlock _block;
        private float _pulseStart = -1e6f;
        private Vector3 _pulseOrigin;
        private float _pulseRadius;
        private float _pulseSpeed = 80f;
        private bool _resultPosted = true;
        private float _nextPing;
        private float _deniedTimer;
        private int _hazards;

        private static readonly int OriginId = Shader.PropertyToID("_Origin");
        private static readonly int RadiusId = Shader.PropertyToID("_Radius");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int ShellId = Shader.PropertyToID("_Shell");

        /// <summary>Markers of the last pulse plus the tracked find. Read by the HUD every frame.</summary>
        public IReadOnlyList<ScanMarker> Markers => _markers;

        /// <summary>Seconds since the last pulse started (large when none).</summary>
        public float SincePulse => Time.time - _pulseStart;

        /// <summary>The pulse front is still travelling.</summary>
        public bool Scanning => SincePulse < _pulseRadius / Mathf.Max(1f, _pulseSpeed);

        public int Pulses { get; private set; }

        /// <summary>Valuable markers currently shown (HUD indicator "N valuable signals").</summary>
        public int ValuableCount
        {
            get
            {
                int n = 0;
                float now = Time.time;
                foreach (var m in _markers)
                {
                    n += m.Valuable && now >= m.RevealAt ? 1 : 0;
                }

                return n;
            }
        }

        public void Bind(GameRoot root)
        {
            _root = root;
            _markers.Clear();
            _pulseStart = -1e6f;
            _resultPosted = true;
            var art = ArtLibrary.Active;
            if (_pulseMat == null && art != null && art.ScanPulse != null)
            {
                _pulseMat = new Material(art.ScanPulse) { name = "SC_ScanPulse_Runtime", hideFlags = HideFlags.DontSave };
            }

            if (_sphere == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }
        }

        private void OnDestroy()
        {
            if (_pulseMat != null)
            {
                Destroy(_pulseMat);
            }
        }

        private bool CanUse
        {
            get
            {
                var s = _root != null ? _root.Session : null;
                return s != null && !_root.TitleOpen && !_root.IsPaused && !_root.IsModalOpen && _root.Input != null;
            }
        }

        private void Update()
        {
            if (!CanUse)
            {
                _f.Reset();
                PruneMarkers();
                return;
            }

            var frame = _root.Input.Frame;
            _f.HoldSeconds = GameSettings.LongPressSeconds;
            switch (_f.Update(frame.FlashlightHeld, frame.FlashlightPressed, Time.unscaledDeltaTime))
            {
                case TapHoldClassifier.Result.Hold:
                    if (_root.Flashlight != null)
                    {
                        _root.Flashlight.Toggle();
                    }

                    break;
                case TapHoldClassifier.Result.Tap:
                    Pulse();
                    break;
            }

            if (frame.TrackPressed)
            {
                TrackUnderCrosshair();
            }

            _deniedTimer -= Time.unscaledDeltaTime;
            PruneMarkers();
            PingAndReport();
        }

        /// <summary>Fires a pulse if the scanner is ready. Public for tests and the capture tool.</summary>
        public bool Pulse()
        {
            var s = _root != null ? _root.Session : null;
            if (s == null)
            {
                return false;
            }

            if (!s.TryScanPulse())
            {
                if (_deniedTimer <= 0f)
                {
                    _deniedTimer = 1.5f;
                    _root.PostMessage(UiText.ScannerName + ": " + UiText.ScannerCharging((float)s.ScannerCooldown), false, 1.6f);
                    _root.PlaySound(SfxKind.Denied);
                }

                return false;
            }

            var cam = Camera.main;
            _pulseOrigin = cam != null ? cam.transform.position : _root.Player != null ? _root.Player.transform.position : Vector3.zero;
            _pulseRadius = s.ScannerRadius;
            _pulseSpeed = s.Research.Scanner != null ? s.Research.Scanner.WaveSpeed : 80f;
            if (GameSettings.ReducedFlashes)
            {
                _pulseSpeed *= 0.7f; // a slower, calmer front
            }

            _pulseStart = Time.time;
            _resultPosted = false;
            Pulses++;
            float hold = s.ScannerHighlightSeconds;
            CollectTargets(s, hold);
            if (_root.Highlighter != null)
            {
                _root.Highlighter.BeginScan(_pulseOrigin, _pulseRadius, _pulseSpeed, hold, GameSettings.ScanDebrisMarkers);
            }

            _root.PlaySound(SfxKind.ScanPulse, GameSettings.ScannerVolume);
            return true;
        }

        private void CollectTargets(GameSession s, float hold)
        {
            // keep only the tracked find from the previous pulse
            for (int i = _markers.Count - 1; i >= 0; i--)
            {
                if (!_markers[i].Tracked)
                {
                    _markers.RemoveAt(i);
                }
            }

            float now = Time.time;
            var origin = _pulseOrigin.ToFloat3();
            s.FindScanTargets(origin, _pulseRadius, _hits);
            foreach (int index in _hits)
            {
                if (index == s.TrackedSource)
                {
                    continue; // already marked
                }

                var src = s.ComponentSources[index];
                var kind = src.Kind == ComponentSourceKind.Wreck ? ScanTargetKind.WreckComponent
                    : s.ScannerClassifiesRare && s.SourceIsExperimental(index) ? ScanTargetKind.Experimental : ScanTargetKind.Component;
                Vector3 pos = src.Position.ToVector3();
                Add(kind, index, null, pos, now, hold);
            }

            // story finds: black boxes of the existing story (never invented)
            var story = _root.Story;
            if (story != null)
            {
                foreach (var secret in story.Database.Secrets)
                {
                    if (story.IsSecretFound(secret.Id) || !story.IsSecretAvailable(secret))
                    {
                        continue;
                    }

                    var box = _root.StoryView != null ? _root.StoryView.FindBox(secret.Id) : null;
                    if (box == null)
                    {
                        continue;
                    }

                    Vector3 pos = box.transform.position;
                    if ((pos - _pulseOrigin).sqrMagnitude <= _pulseRadius * _pulseRadius)
                    {
                        Add(ScanTargetKind.Story, -1, secret.Id, pos, now, hold);
                    }
                }
            }

            // hazards: a debris stream that is coming or blowing in the player's sector (where it comes from)
            _hazards = 0;
            int sector = _root.CurrentSector;
            var def = s.GetSectorHazards(sector);
            if (def != null && def.HasStorms && _root.Hazards != null)
            {
                var storm = s.GetStormState(sector);
                if (storm.Phase == StormPhase.Warning || storm.Phase == StormPhase.Active)
                {
                    Vector3 from = _pulseOrigin - _root.Hazards.StreamDirection * Mathf.Min(40f, _pulseRadius * 0.8f);
                    Add(ScanTargetKind.Hazard, -1, null, from, now, hold);
                    _hazards++;
                }
            }

            if (def != null && def.RadiationPerSecond > 0 && !_root.PlayerInOxygenZone)
            {
                _hazards++;
            }
        }

        private void Add(ScanTargetKind kind, int source, string secret, Vector3 pos, float now, float hold)
        {
            float reveal = now + Vector3.Distance(pos, _pulseOrigin) / Mathf.Max(1f, _pulseSpeed);
            _markers.Add(new ScanMarker { Kind = kind, Source = source, SecretId = secret, Position = pos, RevealAt = reveal, ExpiresAt = reveal + hold });
        }

        /// <summary>Removes markers whose time is up or whose object is gone; keeps the tracked find in the list.</summary>
        private void PruneMarkers()
        {
            var s = _root != null ? _root.Session : null;
            if (s == null)
            {
                _markers.Clear();
                return;
            }

            float now = Time.time;
            bool hasTracked = false;
            for (int i = _markers.Count - 1; i >= 0; i--)
            {
                var m = _markers[i];
                bool gone = m.Source >= 0 ? s.IsSourceTaken(m.Source) || (m.Kind == ScanTargetKind.WreckComponent && s.IsWreckDestroyed(s.ComponentSources[m.Source].WreckId))
                    : m.SecretId != null && (_root.Story == null || _root.Story.IsSecretFound(m.SecretId));
                m.Tracked = m.Source >= 0 && m.Source == s.TrackedSource;
                if (gone || (!m.Tracked && now > m.ExpiresAt))
                {
                    _markers.RemoveAt(i);
                    continue;
                }

                hasTracked |= m.Tracked;
                _markers[i] = m;
            }

            // the tracked find (Mk VI, saved) stays marked even after loading or another pulse
            int tracked = s.TrackedSource;
            if (!hasTracked && tracked >= 0 && !s.IsSourceTaken(tracked))
            {
                var src = s.ComponentSources[tracked];
                var kind = src.Kind == ComponentSourceKind.Wreck ? ScanTargetKind.WreckComponent
                    : s.SourceIsExperimental(tracked) ? ScanTargetKind.Experimental : ScanTargetKind.Component;
                _markers.Add(new ScanMarker { Kind = kind, Source = tracked, Position = src.Position.ToVector3(), RevealAt = now, ExpiresAt = float.MaxValue, Tracked = true });
            }
        }

        private void PingAndReport()
        {
            float now = Time.time;
            if (!_resultPosted && !Scanning)
            {
                _resultPosted = true;
                int valuable = 0;
                foreach (var m in _markers)
                {
                    valuable += m.Valuable && !m.Tracked ? 1 : 0;
                }

                _root.PostMessage(UiText.ScanResult(valuable, _pulseRadius, _hazards), _hazards > 0, 4f);
            }

            if (now < _nextPing)
            {
                return;
            }

            foreach (var m in _markers)
            {
                if (m.Valuable && m.RevealAt <= now && m.RevealAt > now - Time.deltaTime - 0.001f)
                {
                    _root.PlaySound(SfxKind.ScanPing, GameSettings.ScannerVolume * 0.8f);
                    _nextPing = now + 0.12f;
                    break;
                }
            }
        }

        /// <summary>T: the valuable marker nearest to the crosshair (within 6°) becomes the tracked find (Mk VI).</summary>
        private void TrackUnderCrosshair()
        {
            var s = _root.Session;
            var cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            if (!s.ScannerCanTrack)
            {
                _root.PostMessage(UiText.TrackNeedsMkVI, false, 3f);
                _root.PlaySound(SfxKind.Denied);
                return;
            }

            int best = -1;
            float bestAngle = 6f;
            foreach (var m in _markers)
            {
                if (m.Source < 0 || Time.time < m.RevealAt)
                {
                    continue;
                }

                float angle = Vector3.Angle(cam.transform.forward, m.Position - cam.transform.position);
                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    best = m.Source;
                }
            }

            if (best < 0 || best == s.TrackedSource)
            {
                s.TrySetTrackedSource(-1);
                _root.PostMessage(UiText.TrackCleared, false, 2.5f);
                return;
            }

            if (s.TrySetTrackedSource(best))
            {
                _root.PostMessage(UiText.TrackStarted(MarkerTitle(best)), false, 3f);
                _root.PlaySound(SfxKind.ScanPing, GameSettings.ScannerVolume);
            }
        }

        /// <summary>What a marker of a source says, depending on the scanner generation.</summary>
        public string MarkerTitle(int source)
        {
            var s = _root.Session;
            if (source < 0 || source >= s.ComponentSources.Count)
            {
                return string.Empty;
            }

            var src = s.ComponentSources[source];
            if (s.ScannerIdentifies)
            {
                return UiText.ComponentList(s.Research, src.Components);
            }

            return s.ScannerClassifiesRare && s.SourceIsExperimental(source) ? UiText.MarkerExperimental : UiText.MarkerComponentSignal;
        }

        /// <summary>The second line of a marker (how to get it), from Mk III on.</summary>
        public string MarkerHow(ScanMarker m)
        {
            var s = _root.Session;
            if (!s.ScannerIdentifies || m.Source < 0)
            {
                return null;
            }

            var src = s.ComponentSources[m.Source];
            if (src.Kind == ComponentSourceKind.Wreck)
            {
                var type = s.GetWreckType(src.WreckId);
                return UiText.MarkerNeedsDismantle(type != null ? type.DisplayName : UiText.WreckGeneric);
            }

            return UiText.MarkerContainer;
        }

        // ---------------------------------------------------------------- pulse visual

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.ScannerController.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            if (_pulseMat == null || _sphere == null || _root == null || _root.TitleOpen)
            {
                return;
            }

            float t = SincePulse;
            float travel = _pulseRadius / Mathf.Max(1f, _pulseSpeed);
            if (t < 0f || t > travel + 0.5f)
            {
                return;
            }

            float r = Mathf.Min(_pulseRadius, Mathf.Max(0.5f, t * _pulseSpeed));
            float fade = t <= travel ? 1f : Mathf.Clamp01(1f - (t - travel) / 0.5f);
            float ease = Mathf.Clamp01(1f - r / Mathf.Max(1f, _pulseRadius) * 0.55f); // calmer at the far end
            bool reduced = GameSettings.ReducedFlashes;
            float intensity = GameSettings.ScanEffectIntensity * fade * ease * (reduced ? 0.4f : 1f);
            if (intensity <= 0.002f)
            {
                return;
            }

            _block ??= new MaterialPropertyBlock();
            _block.SetVector(OriginId, _pulseOrigin);
            _block.SetFloat(RadiusId, r);
            _block.SetFloat(IntensityId, intensity);
            _block.SetFloat(WidthId, reduced ? 5f : 2.5f);
            _block.SetFloat(ShellId, reduced ? 0.45f : 1f);
            var rp = new RenderParams(_pulseMat)
            {
                worldBounds = new Bounds(_pulseOrigin, Vector3.one * (r * 2.2f + 2f)),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                matProps = _block,
                layer = 0,
            };
            Graphics.RenderMesh(rp, _sphere, 0, Matrix4x4.TRS(_pulseOrigin, Quaternion.identity, Vector3.one * r * 2f));
        }
    }
}
