using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M13.4 orbital capture net. With the net in hand a cyan ring previews the capture area at the aim point (how many
    /// pieces and how much mass it would take). The trigger fires: the net flies, opens, wraps the nearest pieces up to its
    /// piece and mass limits into a bundle (Captured, not recycled), and is reeled back; at the player the bundle goes into
    /// the towed container or the hold, and what does not fit is let go. The secondary button releases the bundle early.
    /// Optimised representation: 4 corner pods + a procedural mesh, no cloth simulation, no physics joints.
    /// </summary>
    public sealed class NetTool : ToolModule
    {
        private enum State
        {
            Ready,
            Flying,
            Opening,
            Returning,
        }

        private const int MaxHits = 512;
        private const int RingPoints = 40;
        private const float DeliverDistance = 2.2f;

        private readonly Collider[] _hits = new Collider[MaxHits];
        private readonly List<(int id, float distance)> _preview = new List<(int, float)>();
        private readonly List<(DebrisPiece piece, int id, Vector3 offset)> _bundle = new List<(DebrisPiece, int, Vector3)>();
        private readonly GameObject[] _pods = new GameObject[4];
        private State _state;
        private Vector3 _netPos;
        private Vector3 _target;
        private float _openT;
        private float _cooldown;
        private int _previewPieces;
        private long _previewMass;
        private bool _previewOver;
        private LineRenderer _ring;
        private LineRenderer _mesh;
        private float _scanTimer;

        public override ToolKind Kind => ToolKind.CaptureNet;
        public override bool Working => _state != State.Ready;
        public override float CooldownLeft => _cooldown;

        public int BundleCount => _bundle.Count;
        public bool IsBusy => _state != State.Ready;

        public override float HudGauge
        {
            get
            {
                if (_state == State.Ready && _cooldown > 0f && Session != null)
                {
                    float total = Mathf.Max(0.01f, Session.ToolCooldown(ToolKind.CaptureNet));
                    return 1f - Mathf.Clamp01(_cooldown / total);
                }

                return _state == State.Opening ? _openT : -1f;
            }
        }

        public override string HudStatus
        {
            get
            {
                switch (_state)
                {
                    case State.Flying: return UiText.NetFlying;
                    case State.Opening: return UiText.NetOpening;
                    case State.Returning: return UiText.NetReturning(_bundle.Count);
                    default:
                        if (_cooldown > 0f)
                        {
                            return UiText.NetCooldown(_cooldown);
                        }

                        return Session != null ? UiText.NetPreview(_previewPieces, _previewMass, Session.NetMaxPieces, Session.NetMaxMassUnits, _previewOver) : null;
                }
            }
        }

        public override void Tick(in PlayerInputFrame frame, float dt)
        {
            var s = Session;
            if (_state == State.Ready)
            {
                _scanTimer -= dt;
                if (_scanTimer <= 0f)
                {
                    _scanTimer = 0.1f;
                    UpdatePreview(s);
                }

                if (frame.PrimaryPressed && _cooldown <= 0f && s.NetTier > 0)
                {
                    _netPos = Ctl.MuzzlePosition;
                    _state = State.Flying;
                    Root.PlaySound(SfxKind.NetFire, 0.8f);
                }

                return;
            }

            if (frame.SecondaryPressed && _state == State.Returning)
            {
                ReleaseBundle();
                Root.PostMessage(UiText.NetReleased, false, 2f);
            }
        }

        private void UpdatePreview(GameSession s)
        {
            var hit = Ctl.AimAt(s.NetRange, 0.4f, out Vector3 point);
            _target = point;
            _preview.Clear();
            int n = Physics.OverlapSphereNonAlloc(_target, s.NetRadius, _hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var piece = _hits[i] != null ? _hits[i].GetComponent<DebrisPiece>() : null;
                if (piece == null || !piece.gameObject.activeInHierarchy || piece.IsBeingCollected)
                {
                    continue;
                }

                int id = piece.DebrisId;
                if (!s.Ledger.IsValidId(id) || s.Ledger.GetLocation(id) != DebrisLocation.World || s.IsReservedByOther(id, ReservationOwner.Player))
                {
                    continue;
                }

                _preview.Add((id, Vector3.Distance(piece.transform.position, _target)));
            }

            // what the net would take: nearest first within its limits (the same rule as the capture)
            _preview.Sort((a, b) => a.distance.CompareTo(b.distance));
            _previewPieces = 0;
            _previewMass = 0;
            _previewOver = false;
            foreach (var (id, _) in _preview)
            {
                long m = s.LandingUnitsOf(id);
                if (_previewPieces >= s.NetMaxPieces)
                {
                    break;
                }

                if (_previewMass + m > s.NetMaxMassUnits)
                {
                    _previewOver = true;
                    continue;
                }

                _previewPieces++;
                _previewMass += m;
            }
        }

        public override void UpdateEffects(Vector3 muzzle, float dt)
        {
            var s = Session;
            _cooldown = Mathf.Max(0f, _cooldown - dt);
            switch (_state)
            {
                case State.Flying:
                {
                    float speed = s != null ? s.Equip.Net.FlightSpeed : 35f;
                    _netPos = Vector3.MoveTowards(_netPos, _target, speed * dt);
                    if ((_netPos - _target).sqrMagnitude < 0.05f)
                    {
                        _state = State.Opening;
                        _openT = 0f;
                    }

                    break;
                }

                case State.Opening:
                {
                    float open = s != null ? Mathf.Max(0.05f, s.Equip.Net.OpenSeconds) : 0.5f;
                    _openT = Mathf.Min(1f, _openT + dt / open);
                    if (_openT >= 1f)
                    {
                        Capture(s);
                    }

                    break;
                }

                case State.Returning:
                    ReturnBundle(s, dt);
                    break;
            }

            DrawPreview(s);
            DrawNet(muzzle);
        }

        private void Capture(GameSession s)
        {
            UpdatePreview(s); // what is inside the open net now
            _target = _netPos;
            var caught = s.CaptureWithNet(_preview, out bool overloaded);
            _bundle.Clear();
            foreach (int id in caught)
            {
                var piece = Root.FindPiece(id);
                if (piece == null || !piece.gameObject.activeInHierarchy)
                {
                    s.ReleaseCaptured(id); // nothing to show: leave it in space
                    continue;
                }

                Vector3 off = Vector3.ClampMagnitude(piece.transform.position - _netPos, s.NetRadius * 0.35f);
                _bundle.Add((piece, id, off));
            }

            if (_bundle.Count > 0)
            {
                Root.PlaySound(SfxKind.NetCatch, 0.8f);
            }

            if (overloaded)
            {
                Root.PostMessage(UiText.NetOverloaded, false, 2.5f);
            }

            _state = State.Returning;
        }

        private void ReturnBundle(GameSession s, float dt)
        {
            Vector3 home = Ctl.CollectPoint;
            float speed = s != null ? s.Equip.Net.ReturnSpeed : 9f;
            Vector3 playerVel = Ctl.HeadVelocity;
            _netPos = Vector3.MoveTowards(_netPos + playerVel * dt, home, speed * dt);
            float shrink = Mathf.Clamp01(Vector3.Distance(_netPos, home) / 8f);
            for (int i = _bundle.Count - 1; i >= 0; i--)
            {
                var (piece, id, off) = _bundle[i];
                if (piece == null || !piece.gameObject.activeInHierarchy || piece.DebrisId != id || s.Ledger.GetLocation(id) != DebrisLocation.Captured)
                {
                    s.ReleaseCaptured(id);
                    _bundle.RemoveAt(i);
                    continue;
                }

                piece.SetPulled(Vector3.Lerp(piece.transform.position, _netPos + off * (0.4f + 0.6f * shrink), 1f - Mathf.Exp(-dt * 8f)), dt);
            }

            if ((_netPos - home).sqrMagnitude > DeliverDistance * DeliverDistance)
            {
                return;
            }

            // unload: the towed container first (when feeding), else the hold; what does not fit is let go here
            int left = 0;
            foreach (var (piece, id, _) in _bundle)
            {
                if (s.TryDeliverCaptured(id) != CollectOutcome.Collected)
                {
                    s.ReleaseCaptured(id);
                    left++;
                }
            }

            _bundle.Clear();
            if (left > 0)
            {
                Root.PostMessage(UiText.NetLeftOver(left), true, 3f);
            }

            _state = State.Ready;
            _cooldown = s.ToolCooldown(ToolKind.CaptureNet);
        }

        private void ReleaseBundle()
        {
            var s = Session;
            foreach (var (_, id, _) in _bundle)
            {
                s?.ReleaseCaptured(id);
            }

            _bundle.Clear();
            if (_state != State.Ready)
            {
                _state = State.Ready;
                _cooldown = s != null ? s.ToolCooldown(ToolKind.CaptureNet) : 3f;
            }
        }

        public override void Release(MagnetReleaseReason reason)
        {
            if (reason == MagnetReleaseReason.Unusable || _state == State.Returning)
            {
                ReleaseBundle(); // death, cabin, travel, tool switch while bringing it in: the bundle is let go, nothing lost
            }
            else if (_state != State.Ready)
            {
                _state = State.Ready;
            }
        }

        // ---------------------------------------------------------------- view

        private void DrawPreview(GameSession s)
        {
            bool show = s != null && s.SelectedTool == ToolKind.CaptureNet && _state == State.Ready && _cooldown <= 0f
                        && Root.Tools != null && Root.Tools.Current == this;
            if (_ring == null)
            {
                if (!show)
                {
                    return;
                }

                var art = ArtLibrary.Active;
                var mat = art != null && art.FxRing != null ? art.FxRing : (art != null && art.FxBeamMagnet != null ? art.FxBeamMagnet : Ctl.MagnetBeamMaterial);
                _ring = EffectFactory.CreateBeam("NetPreview", Ctl.transform, mat, 0.035f);
                _ring.positionCount = RingPoints;
                _ring.loop = true;
            }

            _ring.enabled = show;
            if (!show)
            {
                return;
            }

            Color c = _previewOver ? new Color(1f, 0.6f, 0.2f, 0.7f) : new Color(0.45f, 0.95f, 1f, 0.7f);
            _ring.startColor = _ring.endColor = c;
            float r = s.NetRadius;
            Vector3 right = Head.right;
            Vector3 up = Head.up;
            for (int k = 0; k < RingPoints; k++)
            {
                float a = k / (float)RingPoints * Mathf.PI * 2f;
                _ring.SetPosition(k, _target + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * r);
            }
        }

        private void DrawNet(Vector3 muzzle)
        {
            bool show = _state != State.Ready;
            if (_mesh == null)
            {
                if (!show)
                {
                    return;
                }

                var art = ArtLibrary.Active;
                var mat = art != null && art.FxBeamMagnet != null ? art.FxBeamMagnet : Ctl.MagnetBeamMaterial;
                _mesh = EffectFactory.CreateBeam("NetMesh", Ctl.transform, mat, 0.012f);
                _mesh.positionCount = 13;
                _mesh.loop = true;
                var podMesh = art != null ? art.VariantMesh("fx:net_pod", 0, 0) : null;
                for (int i = 0; i < _pods.Length; i++)
                {
                    var go = new GameObject("NetPod_" + i);
                    go.transform.SetParent(Ctl.transform, false);
                    if (podMesh != null)
                    {
                        go.AddComponent<MeshFilter>().sharedMesh = podMesh;
                        go.AddComponent<MeshRenderer>().sharedMaterials = art.MaterialsFor(podMesh);
                    }

                    _pods[i] = go;
                }
            }

            _mesh.enabled = show;
            foreach (var p in _pods)
            {
                p.SetActive(show);
            }

            if (!show || Session == null)
            {
                return;
            }

            // the net: a star of 4 pods around the centre, opened by _openT; folded while flying and returning loaded
            float open = _state == State.Flying ? 0.15f : _state == State.Opening ? _openT : 0.35f;
            float r = Session.NetRadius * open;
            Vector3 right = Head.right;
            Vector3 up = Head.up;
            float spin = Time.time * 0.8f;
            for (int i = 0; i < _pods.Length; i++)
            {
                float a = spin + i * Mathf.PI * 0.5f;
                Vector3 p = _netPos + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * r;
                _pods[i].transform.position = p;
                _pods[i].transform.rotation = Quaternion.LookRotation((p - _netPos).sqrMagnitude > 1e-4f ? (p - _netPos).normalized : Head.forward, Head.forward);
            }

            // mesh outline: pods joined with a sagging edge and two crossing lines (cheap, readable)
            for (int k = 0; k < 13; k++)
            {
                float a = spin + k / 12f * Mathf.PI * 2f;
                float sag = 1f - 0.18f * Mathf.Abs(Mathf.Sin(a * 2f));
                _mesh.SetPosition(k, _netPos + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * r * sag + Head.forward * (0.3f * open * Mathf.Sin(a * 2f)));
            }
        }
    }
}
