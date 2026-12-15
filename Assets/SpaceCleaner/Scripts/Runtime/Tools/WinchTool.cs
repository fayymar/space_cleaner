using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M13.2 grappling winch. Hold the trigger to charge, release to fire the harpoon at a heavy piece or the towed
    /// container. Hooked: hold the trigger to reel in, the secondary button lets go; the spin is damped while hooked. It
    /// keeps towing when another tool is in hand (so the magnet can fill the container on the cable). A hooked piece is
    /// <see cref="DebrisLocation.Captured"/>: it reaches the hold only when reeled in, never directly.
    /// Physics: <see cref="TetherMath"/> (soft one-sided cable, capped force and relative speed): no explosions.
    /// </summary>
    public sealed class WinchTool : ToolModule
    {
        private enum State
        {
            Ready,
            Charging,
            Flying,
            Hooked,
            Retracting,
        }

        private const float HookDistance = 0.6f;
        private const float DeliverDistance = 2.4f;
        private const float MinCable = 2.2f;
        private const float MaxPlayerKick = 0.25f;
        private const int CableSegments = 18;

        private State _state;
        private float _charge;
        private float _cooldown;
        private Vector3 _headPos;
        private Vector3 _headTarget;
        private float _flightLeft;
        private DebrisPiece _piece;
        private int _pieceId = -1;
        private ContainerView _container;
        private Vector3 _localHook;
        private TetherState _tether;
        private bool _reeling;
        private float _tensionShown;
        private LineRenderer _cable;
        private Material _cableMaterial;
        private GameObject _headObject;
        private float _messageTimer;

        public override ToolKind Kind => ToolKind.Winch;
        public override bool PersistsWhenHolstered => _state == State.Hooked;
        public override bool Working => _state == State.Hooked && _reeling || _state == State.Flying;
        public override bool Trying => _state == State.Charging;
        public override SfxLoop Loop => _state == State.Hooked && _reeling ? SfxLoop.WinchReel : SfxLoop.None;
        public override float CooldownLeft => _cooldown;

        public bool IsHooked => _state == State.Hooked;
        public bool IsTowingContainer => _state == State.Hooked && _container != null;
        public float Tension => _tensionShown;
        public float CableLength => _tether.Length;
        public int HookedPieceId => _state == State.Hooked ? _pieceId : -1;

        public override float HudGauge => _state == State.Hooked ? Mathf.Clamp01(_tensionShown) : _state == State.Charging ? ChargeShare : -1f;

        private float ChargeShare
        {
            get
            {
                float need = Session != null ? Session.ToolChargeSeconds(ToolKind.Winch) : 0.3f;
                return need > 0f ? Mathf.Clamp01(_charge / need) : 1f;
            }
        }

        public override string HudStatus
        {
            get
            {
                switch (_state)
                {
                    case State.Charging: return UiText.WinchCharging;
                    case State.Flying: return UiText.WinchFlying;
                    case State.Hooked: return UiText.WinchHooked(_tether.Length, _tensionShown, _container != null);
                    case State.Retracting: return UiText.WinchRetracting;
                    default: return _cooldown > 0f ? null : UiText.WinchReady;
                }
            }
        }

        public override void Tick(in PlayerInputFrame frame, float dt)
        {
            var s = Session;
            switch (_state)
            {
                case State.Ready:
                    if (frame.PrimaryHeld && _cooldown <= 0f && s.WinchTier > 0)
                    {
                        _state = State.Charging;
                        _charge = 0f;
                    }

                    break;
                case State.Charging:
                    _charge += dt;
                    if (!frame.PrimaryHeld)
                    {
                        if (_charge >= s.ToolChargeSeconds(ToolKind.Winch))
                        {
                            Fire();
                        }
                        else
                        {
                            _state = State.Ready; // a tap does not fire: hold, then release
                        }
                    }

                    break;
                case State.Hooked:
                    _reeling = frame.PrimaryHeld;
                    if (frame.SecondaryPressed)
                    {
                        Detach(UiText.WinchReleased, false);
                        return;
                    }

                    Simulate(dt, true);
                    break;
            }
        }

        public override void TickHolstered(float dt)
        {
            _reeling = false;
            Simulate(dt, false);
        }

        public override void Release(MagnetReleaseReason reason)
        {
            if (_state == State.Charging)
            {
                _state = State.Ready;
            }

            if (reason == MagnetReleaseReason.Unusable && (_state == State.Hooked || _state == State.Flying || _state == State.Retracting))
            {
                Detach(null, false);
                _state = State.Ready;
            }
        }

        // ---------------------------------------------------------------- firing

        private void Fire()
        {
            var s = Session;
            float range = s.WinchCableLength;
            var hit = Ctl.AimAt(range, 0.25f, p => s.Ledger.IsValidId(p.DebrisId) && s.LandingUnitsOf(p.DebrisId) >= s.Equip.Winch.MinTargetUnits, out Vector3 point);
            _headPos = Ctl.MuzzlePosition;
            _piece = null;
            _container = null;
            _pieceId = -1;
            string refusal = null;
            if (hit is DebrisPiece piece)
            {
                var ok = s.CanWinchPiece(piece.DebrisId);
                if (ok == EquipmentOutcome.Ok)
                {
                    _piece = piece;
                    _pieceId = piece.DebrisId;
                }
                else
                {
                    refusal = UiText.WinchRefused(ok);
                }
            }
            else if (hit is ContainerView container)
            {
                var ok = s.CanWinchContainer();
                if (ok == EquipmentOutcome.Ok)
                {
                    _container = container;
                }
                else
                {
                    refusal = UiText.WinchRefused(ok);
                }
            }

            _headTarget = _piece != null || _container != null ? point : Head.position + Head.forward * range;
            _localHook = _piece != null ? _piece.transform.InverseTransformPoint(point)
                : _container != null ? _container.transform.InverseTransformPoint(_container.TowRingWorld) : Vector3.zero;
            if (_container != null)
            {
                _headTarget = _container.TowRingWorld;
            }

            _flightLeft = Vector3.Distance(_headPos, _headTarget) / Mathf.Max(1f, s.Equip.Winch.LaunchSpeed);
            _state = State.Flying;
            Root.PlaySound(SfxKind.WinchFire, 0.8f);
            if (refusal != null)
            {
                Root.PostMessage(refusal, false, 2.5f);
            }
        }

        // ---------------------------------------------------------------- per frame (in hand or holstered)

        public override void UpdateEffects(Vector3 muzzle, float dt)
        {
            _cooldown = Mathf.Max(0f, _cooldown - dt);
            _messageTimer -= dt;
            if (_state == State.Flying)
            {
                Vector3 target = _piece != null && _piece.gameObject.activeInHierarchy ? _piece.transform.TransformPoint(_localHook)
                    : _container != null ? _container.TowRingWorld : _headTarget;
                float speed = Session != null ? Session.Equip.Winch.LaunchSpeed : 45f;
                _headPos = Vector3.MoveTowards(_headPos, target, speed * dt);
                _flightLeft -= dt;
                if ((_headPos - target).sqrMagnitude < HookDistance * HookDistance || _flightLeft <= -0.5f)
                {
                    Arrive();
                }
            }
            else if (_state == State.Retracting)
            {
                _headPos = Vector3.MoveTowards(_headPos, muzzle, 30f * dt);
                if ((_headPos - muzzle).sqrMagnitude < 0.04f)
                {
                    _state = State.Ready;
                }
            }
            else if (_state == State.Hooked)
            {
                _headPos = _piece != null ? _piece.transform.TransformPoint(_localHook) : _container != null ? _container.TowRingWorld : _headPos;
            }

            _tensionShown = Mathf.MoveTowards(_tensionShown, _state == State.Hooked ? Mathf.Clamp01(_tether.Tension / Mathf.Max(1f, MaxForce)) : 0f, dt * 3f);
            DrawCable(muzzle);
        }

        private float MaxForce => Session != null ? Session.WinchMaxForce : 1f;

        private void Arrive()
        {
            var s = Session;
            if (_piece != null && _piece.gameObject.activeInHierarchy && _piece.DebrisId == _pieceId && s.TryCapture(_pieceId))
            {
                Hook(_piece.transform.position, Vector3.zero, s.PieceMassKg(_pieceId));
                Root.PlaySound(SfxKind.WinchAttach, 0.8f);
                return;
            }

            if (_container != null && s.CanWinchContainer() == EquipmentOutcome.Ok)
            {
                Hook(_container.TowRingWorld, _container.Velocity, s.ContainerMassKg);
                Root.PlaySound(SfxKind.WinchAttach, 0.8f);
                return;
            }

            _piece = null;
            _container = null;
            _pieceId = -1;
            _state = State.Retracting; // a miss: the harpoon comes back
            _cooldown = Session.ToolCooldown(ToolKind.Winch);
        }

        private void Hook(Vector3 at, Vector3 velocity, float massKg)
        {
            _state = State.Hooked;
            float len = Mathf.Max(MinCable, Vector3.Distance(Anchor, at));
            _tether = new TetherState { Length = Mathf.Min(len, Session.WinchCableLength), Velocity = velocity.ToFloat3() };
        }

        private Vector3 Anchor => Session != null && Session.SelectedTool == ToolKind.Winch ? Ctl.MuzzlePosition : Head.position - Head.up * 0.4f;

        private void Simulate(float dt, bool inHand)
        {
            var s = Session;
            if (_state != State.Hooked || s == null || dt <= 0f)
            {
                return;
            }

            var w = s.Equip.Winch;
            Vector3 anchor = Anchor;
            Vector3 playerVel = Root.Player != null ? Root.Player.Velocity : Vector3.zero;
            if (_piece != null)
            {
                // the hooked piece: still the same, still on the cable (streamed out / taken = the link is lost)
                if (!_piece.gameObject.activeInHierarchy || _piece.DebrisId != _pieceId || s.Ledger.GetLocation(_pieceId) != DebrisLocation.Captured)
                {
                    Detach(UiText.WinchLost, true);
                    return;
                }

                Float3 pos = _piece.transform.position.ToFloat3();
                Float3 force = TetherMath.Step(ref _tether, ref pos, anchor.ToFloat3(), playerVel.ToFloat3(), s.PieceMassKg(_pieceId), w,
                    s.WinchMaxForce, s.WinchReelSpeed, _reeling && inHand, MinCable, s.WinchCableLength, dt);
                if (_tether.Broken)
                {
                    Detach(UiText.WinchSnapped, true);
                    return;
                }

                Vector3 next = CollideMove(_piece.transform.position, pos.ToVector3(), 0.3f, _piece.transform);
                _piece.SetPulled(next, dt * (0.2f + 0.8f * Mathf.Exp(-w.StabiliseRate))); // the stabiliser calms the tumble
                PushPlayer(force, dt);

                if (Vector3.Distance(next, anchor) <= DeliverDistance && _tether.Length <= MinCable + 0.3f)
                {
                    var outcome = s.TryDeliverCaptured(_pieceId);
                    if (outcome == CollectOutcome.Collected)
                    {
                        _piece = null; // the session's DebrisCollected event plays the pick-up on the view
                        _pieceId = -1;
                        _state = State.Retracting;
                        _cooldown = s.ToolCooldown(ToolKind.Winch);
                    }
                    else if (_messageTimer <= 0f)
                    {
                        Root.PostMessage(UiText.InventoryFull, true, 2.5f); // it stays on the short cable until there is room
                        _messageTimer = 4f;
                    }
                }

                return;
            }

            if (_container != null && _container.isActiveAndEnabled)
            {
                Vector3 ring = _container.TowRingWorld;
                float mass = Mathf.Max(20f, s.ContainerMassKg);
                if (_reeling && inHand && _tether.Tension < s.WinchMaxForce * 0.98f && Vector3.Distance(ring, anchor) - _tether.Length < 0.5f)
                {
                    _tether.Length = Mathf.Max(4f, _tether.Length - s.WinchReelSpeed * dt);
                }

                Float3 force = TetherMath.CableForce(anchor.ToFloat3(), playerVel.ToFloat3(), ring.ToFloat3(), _container.Velocity.ToFloat3(),
                    _tether.Length, w.Stiffness * mass / 100f, w.Damping * mass / 100f, s.WinchMaxForce, out float tension);
                _tether.Tension = tension;
                if (Vector3.Distance(ring, anchor) > _tether.Length * w.BreakStretch + 0.5f && tension >= s.WinchMaxForce * 0.98f)
                {
                    Detach(UiText.WinchSnapped, true);
                    return;
                }

                _container.ApplyTow(force.ToVector3(), ring, playerVel, w.MaxRelativeSpeed, w.StabiliseRate);
                PushPlayer(force, dt);
                s.SetContainerFeeding(Vector3.Distance(_container.transform.position, Head.position) <= s.Equip.Container.FeedRadius);
                return;
            }

            Detach(UiText.WinchLost, true);
        }

        /// <summary>Moves a towed piece but stops it at solid obstacles (hulls, walls, wreck bodies); it bounces softly.</summary>
        private Vector3 CollideMove(Vector3 from, Vector3 to, float radius, Transform self)
        {
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist < 1e-4f)
            {
                return to;
            }

            if (Physics.SphereCast(from, radius, d / dist, out RaycastHit hit, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.collider != null && !hit.collider.transform.IsChildOf(self)
                && (hit.collider.attachedRigidbody == null || hit.collider.attachedRigidbody.transform != Ctl.transform))
            {
                Vector3 n = hit.normal;
                Float3 v = _tether.Velocity;
                Vector3 vel = v.ToVector3();
                vel = Vector3.Reflect(vel, n) * 0.25f; // a soft, damped bounce: never gains energy
                _tether.Velocity = vel.ToFloat3();
                return from + d / dist * Mathf.Max(0f, hit.distance - 0.02f);
            }

            return to;
        }

        private void PushPlayer(Float3 forceOnObject, float dt)
        {
            if (Root.Player == null)
            {
                return;
            }

            Float3 dv = TetherMath.PlayerReaction(forceOnObject, Session.Equip.Winch.PlayerMassKg, dt, MaxPlayerKick * dt * 60f * 0.1f);
            Root.Player.Nudge(dv.ToVector3());
        }

        private void Detach(string message, bool important)
        {
            var s = Session;
            if (_pieceId >= 0 && s != null)
            {
                s.ReleaseCaptured(_pieceId); // the piece floats free where it is; nothing is lost
            }

            if (_container != null && s != null)
            {
                s.SetContainerFeeding(false);
            }

            bool wasHooked = _state == State.Hooked;
            _piece = null;
            _container = null;
            _pieceId = -1;
            _tether = default;
            _reeling = false;
            if (_state == State.Hooked || _state == State.Flying)
            {
                _state = State.Retracting;
                _cooldown = s != null ? s.ToolCooldown(ToolKind.Winch) : 1f;
            }

            if (Root != null && (wasHooked || message != null))
            {
                Root.PlaySound(SfxKind.WinchDetach, 0.7f);
                if (message != null)
                {
                    Root.PostMessage(message, important, 3f);
                }
            }
        }

        // ---------------------------------------------------------------- cable view

        private void DrawCable(Vector3 muzzle)
        {
            bool visible = _state == State.Flying || _state == State.Hooked || _state == State.Retracting;
            if (_cable == null)
            {
                if (!visible)
                {
                    return;
                }

                var go = new GameObject("WinchCable");
                go.transform.SetParent(Ctl.transform, false);
                _cable = go.AddComponent<LineRenderer>();
                _cable.useWorldSpace = true;
                _cable.positionCount = CableSegments;
                _cable.numCapVertices = 2;
                _cable.textureMode = LineTextureMode.Stretch;
                _cable.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _cable.widthMultiplier = 0.05f; // readable against dark space at 10–30 m
                var art = ArtLibrary.Active;
                var source = art != null && art.Atlas != null ? art.Atlas : Ctl.SparkMaterial;
                _cableMaterial = new Material(source) { name = "WinchCable (runtime)", hideFlags = HideFlags.DontSave };
                if (_cableMaterial.HasProperty("_BaseMap"))
                {
                    _cableMaterial.SetTexture("_BaseMap", null);
                }

                _cable.sharedMaterial = _cableMaterial;
                _headObject = BuildHarpoonHead();
            }

            _cable.enabled = visible;
            if (_headObject != null)
            {
                _headObject.SetActive(visible);
            }

            if (!visible)
            {
                return;
            }

            // the cable sags when slack and is straight when taut; colour warms up with the tension (gauge on the cable)
            Vector3 end = _headPos;
            float dist = Vector3.Distance(muzzle, end);
            float slack = _state == State.Hooked ? Mathf.Clamp01((_tether.Length - dist) / Mathf.Max(1f, _tether.Length)) : 0.05f;
            Vector3 down = -Head.up;
            for (int i = 0; i < CableSegments; i++)
            {
                float t = i / (float)(CableSegments - 1);
                Vector3 p = Vector3.Lerp(muzzle, end, t) + down * (4f * t * (1f - t) * slack * dist * 0.35f);
                _cable.SetPosition(i, p);
            }

            Color baseColor = Color.Lerp(new Color(0.78f, 0.80f, 0.82f), new Color(0.95f, 0.45f, 0.12f), _tensionShown * _tensionShown); // light steel, warms up with tension
            if (_cableMaterial.HasProperty("_BaseColor"))
            {
                _cableMaterial.SetColor("_BaseColor", baseColor);
            }

            if (_headObject != null)
            {
                _headObject.transform.position = end;
                Vector3 dir = end - muzzle;
                if (dir.sqrMagnitude > 1e-4f)
                {
                    _headObject.transform.rotation = Quaternion.LookRotation(dir.normalized, Head.up);
                }
            }
        }

        private GameObject BuildHarpoonHead()
        {
            var art = ArtLibrary.Active;
            var mesh = art != null ? art.VariantMesh("tool:winch_head", 0, 0) : null;
            var go = new GameObject("WinchHarpoon");
            go.transform.SetParent(Ctl.transform, false);
            if (mesh != null)
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = art.MaterialsFor(mesh);
            }
            else
            {
                var prim = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Object.Destroy(prim.GetComponent<Collider>());
                prim.transform.SetParent(go.transform, false);
                prim.transform.localScale = new Vector3(0.06f, 0.1f, 0.06f);
                prim.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }

            return go;
        }

        public override void Dispose()
        {
            if (_cableMaterial != null)
            {
                Object.Destroy(_cableMaterial);
            }
        }
    }
}
