using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.2: feeds the ORIGINAL first-person view model (Robo Hand gloves, held tools, grab / push / point animations, the wrist
    /// computer) from the V2 game. The hands are always visible in normal play, also with a tool in hand. Tool models are the V1
    /// art: electromagnet = the magnet, impulse net = the capture net, gravity collector = the gravity collector, industrial
    /// grabber = the heavy two-handed industrial tool (the V1 shredder model; no shredding, no cutting).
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
                case V2Tool.Magnet: return ToolKind.Magnet;
                case V2Tool.Net: return ToolKind.CaptureNet;
                case V2Tool.Gravity: return ToolKind.GravityCollector;
                case V2Tool.Grabber: return ToolKind.Shredder;
                default: return ToolKind.Hands;
            }
        }

        public bool Hidden => _root == null || _root.Game == null || _root.CutsceneRunning || _root.TitleOpen;

        public ToolKind SelectedTool => _root.PlayerInAir ? ToolKind.Hands : KindOf(_root.SelectedTool);

        public int ToolTier(ToolKind tool)
        {
            // the art has three variants per tool: follow the tool's own upgrade line
            var s = _root.Game.Stats;
            switch (tool)
            {
                case ToolKind.Magnet: return 1 + Tier(s[V2Stat.MagnetPullCount], 4, 8);
                case ToolKind.CaptureNet: return 1 + Tier(s[V2Stat.NetMaxPieces], 13, 25);
                case ToolKind.GravityCollector: return 1 + Tier(s[V2Stat.GravityRatePps], 4, 6.2);
                case ToolKind.Shredder: return 1 + (s.Size(V2Stat.GrabberMaxSize) == V2SizeClass.Huge ? 2 : Tier(s[V2Stat.GrabberCapacity], 8, 99));
                default: return 1;
            }
        }

        private static int Tier(double v, double second, double third) => v >= third ? 2 : v >= second ? 1 : 0;

        public bool TwoHanded(ToolKind tool) => tool == ToolKind.GravityCollector || tool == ToolKind.CaptureNet || tool == ToolKind.Shredder;

        public long HeldUnits => _root.BackpackCount + _root.GravityCount + _root.GrabberCount;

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

        public bool ToolWorking => _root.PullCount > 0 || _root.GrabTarget >= 0 || _root.LastNetAge < 0.3f;

        public bool ToolTrying => _root.Input != null && _root.Input.Frame.PrimaryHeld && _root.SelectedTool != V2Tool.Hands && !_root.PlayerInAir;

        public bool MagnetActive => _root.SelectedTool == V2Tool.Magnet && ToolTrying;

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
