using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.2: feeds the ORIGINAL first-person view model (V1 suit gloves, held tools, grab / push / point animations, the wrist
    /// computer) from the V2 game. The hands are always visible in normal play, also with a tool in hand. V2.4: the first two
    /// devices are the V1 models (gravity collector, capture net). Graviton and the Phase net have their own models, assembled on
    /// the V1 shredder and winch bodies (Tools/AssetFactory/generators/v24_tools.py); the plain bodies are the fallback.
    /// Quantum relay = the approved QUANTUM-01 A pistol (Tools/V2/build_v24_models.py); without it, the largest gravity collector.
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
                case V2Tool.Relay: return ToolKind.GravityCollector;
                case V2Tool.Net: return ToolKind.CaptureNet;
                case V2Tool.Graviton: return ToolKind.Shredder;
                case V2Tool.Phase: return ToolKind.Winch;
                default: return ToolKind.Hands;
            }
        }

        public bool Hidden => _root == null || _root.Game == null || _root.CutsceneRunning || _root.TitleOpen;

        public ToolKind SelectedTool => _root.PlayerInAir ? ToolKind.Hands : KindOf(_root.SelectedTool);

        public int ToolTier(ToolKind tool)
        {
            // the first of the three art variants: upgrades show as added details (UpgradeStage); the relay stand-in is the third
            return tool == ToolKind.GravityCollector && _root.SelectedTool == V2Tool.Relay ? 3 : 1;
        }

        public bool TwoHanded(ToolKind tool) => tool == ToolKind.GravityCollector || tool == ToolKind.CaptureNet || tool == ToolKind.Shredder || tool == ToolKind.Winch;

        // art library roles and emitters (Unity model space) of the V2.4 models; the numbers come from v24_tools.py and build_v24_models.py
        public const string GravitonRole = "tool:graviton";
        public const string PhaseRole = "tool:phase_net";
        public const string RelayRole = "tool:quantum_relay";

        /// <summary>Every art role V2.4 added to the library (the scene generator and the build make sure they are there).</summary>
        public static readonly string[] V24Roles = { GravitonRole, PhaseRole, RelayRole, V2ContainerView.ModelRole };

        private static readonly Vector3 GravitonEmitter = new Vector3(0f, 0.112f, 0.330f);
        private static readonly Vector3 PhaseEmitter = new Vector3(0f, 0.080f, 0.300f);
        private static readonly Vector3 RelayEmitter = new Vector3(0f, 0.105f, 0.407f);

        public static bool OwnModelOf(V2Tool t, out string role, out Vector3 emitter)
        {
            switch (t)
            {
                case V2Tool.Graviton:
                    role = GravitonRole;
                    emitter = GravitonEmitter;
                    return true;
                case V2Tool.Phase:
                    role = PhaseRole;
                    emitter = PhaseEmitter;
                    return true;
                case V2Tool.Relay:
                    role = RelayRole;
                    emitter = RelayEmitter;
                    return true;
                default:
                    role = null;
                    emitter = Vector3.zero;
                    return false;
            }
        }

        public bool OwnModel(out string role, out Vector3 emitter) => OwnModelOf(_root.SelectedTool, out role, out emitter);

        /// <summary>Visual QA only (V2FeelCapture): shows this stage whatever is bought; 0 = the real one.</summary>
        internal static int QaStage;

        public int UpgradeStage(out string kit)
        {
            kit = V2ToolStage.IdOf(_root.SelectedTool);
            return kit == null ? 0 : QaStage > 0 ? QaStage : V2ToolStage.Of(_root.Game.Catalog, _root.Game.Shop, _root.SelectedTool);
        }

        public long HeldUnits => _root.BackpackCount + _root.GravityCount + _root.GravitonCount;

        public bool InsideShip => _root.PlayerInAir;

        /// <summary>The PDA is open: the left arm comes up and V2PdaScreen hangs its hologram above it.</summary>
        public bool PdaOpen => _root.StatsOpen;

        public bool ArmProjector => true;

        public int LetterSignals => _root.LettersArrived;

        public bool LetterWaiting => _root.Mail != null && _root.Mail.UnreadCount > 0;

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

        public int Shots => _root.ShotCount;

        public float ShotStrength => _root.ShotStrength;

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
