using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// What the first-person view model (the V1 suit gloves and the held tool, <see cref="ToolViewModel"/>) needs to know about the
    /// game. V2.2: the same original hands, models, poses and animations serve the legacy game (<see cref="GameRootViewModelHost"/>)
    /// and V2 (Gameplay.V2.V2ViewModelHost); only this adapter differs. Purely visual.
    /// </summary>
    public interface IViewModelHost
    {
        /// <summary>No game yet, travelling or seated: the hands go down.</summary>
        bool Hidden { get; }

        /// <summary>The tool model to show (Hands = bare gloves).</summary>
        ToolKind SelectedTool { get; }

        /// <summary>Art variant of the tool (1-based tier).</summary>
        int ToolTier(ToolKind tool);

        bool TwoHanded(ToolKind tool);

        /// <summary>
        /// V2.4: a model of its own for the selected tool (art library role and emitter in model space). False = the V1 model of
        /// <see cref="SelectedTool"/>, which also stays in use while the art library does not have the role yet.
        /// </summary>
        bool OwnModel(out string role, out Vector3 emitter);

        /// <summary>How far the selected tool is upgraded (1..3) and the name of its details in <see cref="ToolTierKit"/>; 0 = no details.</summary>
        int UpgradeStage(out string kit);

        /// <summary>Objects the player holds; a rise with bare hands plays the grab.</summary>
        long HeldUnits { get; }

        /// <summary>Inside the ship (or capsule): the hands drop while walking.</summary>
        bool InsideShip { get; }

        bool PdaOpen { get; }

        /// <summary>The PDA is a projector on the forearm with its screen above the arm (V2); false = the raised wrist of V1.</summary>
        bool ArmProjector { get; }

        /// <summary>Counts arriving letters: every new one lifts the left arm and makes the PDA blink.</summary>
        int LetterSignals { get; }

        /// <summary>There is a letter nobody has read yet.</summary>
        bool LetterWaiting { get; }

        bool TargetIsPiece { get; }
        bool TargetIsHandle { get; }
        bool HasTarget { get; }
        Vector3 TargetPosition { get; }
        bool InteractPressed { get; }
        int ScannerPulses { get; }

        bool ToolWorking { get; }
        bool ToolTrying { get; }
        bool MagnetActive { get; }
        int CapturedThisFrame { get; }

        /// <summary>Counts shots; every new one gives the held model one recoil of <see cref="ShotStrength"/> (0..1).</summary>
        int Shots { get; }
        float ShotStrength { get; }

        Vector3 HeadVelocity { get; }

        /// <summary>The wrist computer's three lines and bar (false = nothing to show).</summary>
        bool Wrist(out string line1, out string line2, out string line3, out float bar);
    }

    /// <summary>The legacy game's adapter (behaviour unchanged from before V2.2).</summary>
    public sealed class GameRootViewModelHost : IViewModelHost
    {
        private readonly GameRoot _root;
        private readonly ToolController _tools;

        public GameRootViewModelHost(GameRoot root, ToolController tools)
        {
            _root = root;
            _tools = tools;
        }

        private GameSession S => _root != null ? _root.Session : null;

        public bool Hidden => S == null || _root.IsTraveling || (_root.Player != null && _root.Player.IsSeated);
        public ToolKind SelectedTool => S != null ? S.SelectedTool : ToolKind.Hands;
        public int ToolTier(ToolKind tool) => S == null ? 0 : S.ToolTier(tool);
        public bool TwoHanded(ToolKind tool) => S != null && S.ToolDef(tool) != null && S.ToolDef(tool).Grip == ToolGrip.TwoHands;

        public bool OwnModel(out string role, out Vector3 emitter)
        {
            role = null;
            emitter = Vector3.zero;
            return false;
        }

        public int UpgradeStage(out string kit)
        {
            kit = null;
            return 0;
        }

        public long HeldUnits => S != null ? S.Inventory.UsedUnits : 0;
        public bool InsideShip => _root != null && _root.PlayerInOxygenZone;
        public bool PdaOpen => _root != null && _root.PdaOpen;
        public bool ArmProjector => false;
        public int LetterSignals => 0;
        public bool LetterWaiting => false;
        private object Target => _root != null && _root.Interactor != null ? _root.Interactor.Target : null;
        public bool TargetIsPiece => Target is DebrisPiece;
        public bool TargetIsHandle => Target is CapsuleHatch;
        public bool HasTarget => Target != null;
        public Vector3 TargetPosition => Target is Component c && c != null ? c.transform.position : Vector3.zero;
        public bool InteractPressed => _root != null && _root.Input != null && _root.Input.Frame.InteractPressed;
        public int ScannerPulses => _root != null && _root.Scanner != null ? _root.Scanner.Pulses : 0;
        public bool ToolWorking => _tools != null && _tools.IsWorking;
        public bool ToolTrying => _tools != null && _tools.IsTrying;
        public bool MagnetActive => _tools != null && _tools.IsMagnetActive;
        public int CapturedThisFrame => _tools != null ? _tools.CapturedThisFrame : 0;
        public int Shots => 0; // the V1 tools keep their own feedback
        public float ShotStrength => 0f;
        public Vector3 HeadVelocity => _tools != null ? _tools.HeadVelocity : Vector3.zero;

        public bool Wrist(out string line1, out string line2, out string line3, out float bar)
        {
            line1 = line2 = line3 = null;
            bar = 0f;
            var session = S;
            if (session == null)
            {
                return false;
            }

            var scanner = _root.Scanner;
            int tier = session.ScannerTier;
            if (scanner != null && scanner.Scanning && scanner.Pulses > 0)
            {
                line2 = UiText.WristScanning;
                bar = 1f;
            }
            else if (session.ScannerReady)
            {
                line2 = UiText.WristReady;
                bar = 1f;
            }
            else
            {
                line2 = UiText.WristCooldown(session.ScannerCooldown);
                float total = Mathf.Max(0.01f, session.ScannerCooldownSeconds);
                bar = 1f - Mathf.Clamp01((float)session.ScannerCooldown / total);
            }

            line1 = UiText.WristScanner(tier);
            line3 = UiText.WristSignals(scanner != null ? scanner.ValuableCount : 0);
            return true;
        }
    }
}
