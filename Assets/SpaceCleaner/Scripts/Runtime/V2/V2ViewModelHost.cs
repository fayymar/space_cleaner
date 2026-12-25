using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.2: feeds the ORIGINAL first-person view model (Robo Hand gloves, held tools, grab / push / point animations, the wrist
    /// computer) from the V2 game. The hands are always visible in normal play, also with a tool in hand. V2.4: the first two
    /// devices are the V1 models (gravity collector, capture net). TEMPORARY stand-ins until the approved sources are
    /// imported: Graviton = the largest variant of the gravity collector, Phase net = the largest variant of the capture net,
    /// quantum relay = the V1 two-handed industrial tool. They are not the approved models (docs/V24_ASSET_REGISTRY.md).
    /// </summary>
    public sealed class V2ViewModelHost : IViewModelHost
    {
        private readonly V2Root _root;
        private Vector3 _lastHead;
        private Vector3 _velocity;
        private int _lastFrame = -1;

        public V2ViewModelHost(V2Root root)
        {
            _root = root;
        }

        public static ToolKind KindOf(V2Tool t)
        {
            switch (t)
            {
                case V2Tool.Gravity:
                case V2Tool.Graviton: return ToolKind.GravityCollector;
                case V2Tool.Net:
                case V2Tool.Phase: return ToolKind.CaptureNet;
                case V2Tool.Relay: return ToolKind.Shredder;
                default: return ToolKind.Hands;
            }
        }

        public bool Hidden => _root == null || _root.Game == null || _root.CutsceneRunning || _root.TitleOpen;

        public ToolKind SelectedTool => _root.PlayerInAir ? ToolKind.Hands : KindOf(_root.SelectedTool);

        public int ToolTier(ToolKind tool)
        {
            // the art has three variants per tool: the V1 devices use the first two, the later device of the same family the third
            var shop = _root.Game.Shop;
            switch (tool)
            {
                case ToolKind.CaptureNet: return _root.SelectedTool == V2Tool.Phase ? 3 : shop.LevelOf("net_capacity") >= 2 ? 2 : 1;
                case ToolKind.GravityCollector: return _root.SelectedTool == V2Tool.Graviton ? 3 : shop.LevelOf("gravity_rate") >= 2 ? 2 : 1;
                default: return 1;
            }
        }

        public bool TwoHanded(ToolKind tool) => tool == ToolKind.GravityCollector || tool == ToolKind.CaptureNet || tool == ToolKind.Shredder;

        public long HeldUnits => _root.BackpackCount + _root.GravityCount + _root.GravitonCount;

        public bool InsideShip => _root.PlayerInAir;

        public bool PdaOpen => false;

        public bool TargetIsPiece => _root.AimPiece >= 0 && _root.AimDistance <= _root.HandReach(_root.AimPiece) + 0.5f;

        public bool TargetIsHandle => false;

        public bool HasTarget => TargetIsPiece || (_root.AimInteractable != null && _root.AimDistance <= V2Balance.InteractRange);

        public Vector3 TargetPosition
        {
            get
            {
                if (_root.AimPiece >= 0)
                {
                    return _root.PositionOf(_root.AimPiece);
                }

                return _root.AimInteractable is Component c && c != null ? c.transform.position : Vector3.zero;
            }
        }

        public bool InteractPressed => _root.Input != null && _root.Input.Frame.InteractPressed;

        public int ScannerPulses => V2Hud.ScanPulses;

        public bool ToolWorking => _root.PullCount > 0 || _root.LastNetAge < 0.3f || _root.LastRelayAge < 0.3f;

        public bool ToolTrying => _root.Input != null && _root.Input.Frame.PrimaryHeld && _root.SelectedTool != V2Tool.Hands && !_root.PlayerInAir;

        public bool MagnetActive => false;

        public int CapturedThisFrame => _root.SelectedTool != V2Tool.Hands ? _root.PickedThisFrame : 0;

        public Vector3 HeadVelocity
        {
            get
            {
                if (_root.Player == null || Time.frameCount == _lastFrame)
                {
                    return _velocity;
                }

                _lastFrame = Time.frameCount;
                var p = _root.Player.Head.position;
                float dt = Mathf.Max(1e-4f, Time.deltaTime);
                var v = (p - _lastHead) / dt;
                _lastHead = p;
                if (v.sqrMagnitude > 400f * 400f)
                {
                    v = Vector3.zero; // a teleport (respawn, load), not flight
                }

                _velocity = Vector3.Lerp(_velocity, v, 1f - Mathf.Exp(-dt * 12f));
                return _velocity;
            }
        }

        public bool Wrist(out string line1, out string line2, out string line3, out float bar)
        {
            // the wrist computer shows the oxygen and the backpack (the V1 scanner computer on the same cuff)
            line1 = "O₂ " + Mathf.CeilToInt((float)_root.Oxygen.Current) + (UiText.En ? " s" : " с");
            line2 = V2Text.BackpackLabel + " " + _root.BackpackCount + "/" + _root.BackpackCapacity;
            line3 = V2Hud.ScanReady ? (UiText.En ? "SCAN READY" : "СКАНЕР ГОТОВ") : (UiText.En ? "SCANNING" : "СКАНИРОВАНИЕ");
            bar = (float)_root.Oxygen.Fraction;
            return true;
        }
    }
}
