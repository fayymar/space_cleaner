using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M13.5 industrial shredder. Hold the trigger on a large free fragment within reach: the fragment shakes, shrinks and
    /// throws grit while the session grinds it; when done it goes into the container or the hold as pressed cargo (same
    /// units, same price, smaller volume, paid only when recycled). Small debris is left to the magnet; intact wrecks and
    /// attached parts are the cutter's job (it is not a <see cref="DebrisPiece"/> the shredder could grab).
    /// </summary>
    public sealed class ShredderTool : ToolModule
    {
        private DebrisPiece _target;
        private int _targetId = -1;
        private Vector3 _baseScale;
        private bool _grinding;
        private float _gritTimer;
        private float _messageTimer;
        private ShredOutcome _last = ShredOutcome.InvalidTarget;

        public override ToolKind Kind => ToolKind.Shredder;
        public override bool Working => _grinding;
        public override bool Trying => _target != null;
        public override SfxLoop Loop => _grinding ? SfxLoop.Shredder : SfxLoop.None;

        public bool IsGrinding => _grinding;

        public override float HudGauge => _grinding && Session != null ? (float)Session.ShredProgress(_targetId) : -1f;

        public override string HudStatus
        {
            get
            {
                if (_grinding)
                {
                    return UiText.ShredderWorking((float)(Session?.ShredProgress(_targetId) ?? 0));
                }

                return _last == ShredOutcome.TooSmall ? UiText.ShredderTooSmall
                    : _last == ShredOutcome.NoSpace ? UiText.InventoryFull
                    : UiText.ShredderAim;
            }
        }

        public override void Tick(in PlayerInputFrame frame, float dt)
        {
            var s = Session;
            _messageTimer -= dt;
            var hit = Ctl.AimAt(s.ShredderRange, 0.35f, p => s.Ledger.IsValidId(p.DebrisId) && s.LandingUnitsOf(p.DebrisId) >= s.Equip.Shredder.MinPieceUnits, out _);
            var piece = hit as DebrisPiece;
            if (piece != _target)
            {
                RestoreScale();
                _target = piece;
                _targetId = piece != null ? piece.DebrisId : -1;
                _baseScale = piece != null ? piece.transform.localScale : Vector3.one;
            }

            _grinding = false;
            if (!frame.PrimaryHeld || _target == null)
            {
                RestoreScale();
                if (_target == null)
                {
                    _last = ShredOutcome.InvalidTarget;
                }

                return;
            }

            var outcome = s.TickShred(_targetId, dt);
            _last = outcome;
            switch (outcome)
            {
                case ShredOutcome.Shredding:
                    _grinding = true;
                    float p = (float)s.ShredProgress(_targetId);
                    _target.transform.localScale = _baseScale * (1f - 0.55f * p);
                    _target.SetPulled(_target.transform.position + Random.insideUnitSphere * 0.015f, dt * 4f);
                    break;
                case ShredOutcome.Done:
                    Root.PlaySound(SfxKind.ShredDone, 0.9f);
                    _target = null;
                    _targetId = -1;
                    break;
                case ShredOutcome.NoSpace:
                    if (_messageTimer <= 0f)
                    {
                        Root.PostMessage(UiText.InventoryFull, true, 2.5f);
                        _messageTimer = 4f;
                    }

                    break;
                case ShredOutcome.TooSmall:
                    if (_messageTimer <= 0f)
                    {
                        Root.PostMessage(UiText.ShredderTooSmall, false, 2.5f);
                        _messageTimer = 4f;
                    }

                    break;
            }
        }

        private void RestoreScale()
        {
            if (_target != null && _target.gameObject.activeInHierarchy && _target.DebrisId == _targetId && Session != null
                && Session.Ledger.GetLocation(_targetId) == DebrisLocation.World)
            {
                _target.transform.localScale = _baseScale;
            }
        }

        public override void Release(MagnetReleaseReason reason)
        {
            _grinding = false;
            RestoreScale();
            _target = null;
            _targetId = -1;
        }

        public override void UpdateEffects(Vector3 muzzle, float dt)
        {
            if (!_grinding || _target == null)
            {
                return;
            }

            _gritTimer -= dt;
            if (_gritTimer > 0f || ArtFx.Instance == null)
            {
                return;
            }

            _gritTimer = 0.05f;
            Vector3 at = _target.transform.position;
            Vector3 back = (muzzle - at).normalized;
            ArtFx.Instance.Sparks(at, back + Random.insideUnitSphere * 0.6f, 4, ArtFx.Amber, 3f);
            ArtFx.Instance.Motes(at, muzzle, 2);
        }
    }
}
