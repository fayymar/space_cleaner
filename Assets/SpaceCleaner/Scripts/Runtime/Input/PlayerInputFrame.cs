using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>One frame of player intent, independent of devices. Tests can fabricate it.</summary>
    public struct PlayerInputFrame
    {
        /// <summary>A/D in x, W/S in y, each in [-1, 1].</summary>
        public Vector2 Move;

        /// <summary>Space = +1, Ctrl = -1.</summary>
        public float Vertical;

        /// <summary>Mouse delta in pixels this frame.</summary>
        public Vector2 LookDelta;

        public bool Boost;

        /// <summary>Space pressed this frame: jump while walking in artificial gravity.</summary>
        public bool JumpPressed;

        public bool InteractPressed;

        /// <summary>Left mouse button went down this frame (hands: pick up).</summary>
        public bool PrimaryPressed;

        /// <summary>Left mouse button is held down (magnet pulls, cutter cuts).</summary>
        public bool PrimaryHeld;

        public bool SecondaryPressed;

        /// <summary>F went down this frame (M12: a short press fires the scanner, a long hold toggles the lamp).</summary>
        public bool FlashlightPressed;

        /// <summary>M12: F is held down this frame.</summary>
        public bool FlashlightHeld;

        /// <summary>M12: T pressed this frame: track the scanner find under the crosshair (Mk VI).</summary>
        public bool TrackPressed;
        public bool InventoryPressed;

        /// <summary>The same key while gameplay input is off (a screen is open): it closes the V2 PDA it has opened.</summary>
        public bool InventoryPressedInMenu;
        public bool PausePressed;
        public bool DebugPressed;

        /// <summary>J pressed this frame: open or close the journal (M7). Works in menus too.</summary>
        public bool JournalPressed;

        /// <summary>A12: F2 pressed this frame: hide / show the HUD for screenshots.</summary>
        public bool HideHudPressed;

        /// <summary>M16: Q pressed this frame: raise / lower the wrist PDA. Works while the PDA has the controls.</summary>
        public bool PdaPressed;

        /// <summary>1–5 when a tool key was pressed this frame, otherwise 0.</summary>
        public int ToolSlotPressed;

        /// <summary>M13: mouse wheel this frame: +1 next tool, -1 previous tool, 0 none.</summary>
        public int ToolScroll;

        /// <summary>M13: B pressed this frame: deploy a magnetic beacon.</summary>
        public bool DeployPressed;
    }

    /// <summary>Anything that can produce player input: the Input System reader or a test script.</summary>
    public interface IPlayerInputSource
    {
        PlayerInputFrame ReadFrame();

        /// <summary>Gameplay actions (movement, look, interaction) are ignored while disabled; pause still works.</summary>
        void SetGameplayEnabled(bool enabled);

        void Dispose();
    }

    /// <summary>Input source driven from code; used by PlayMode tests.</summary>
    public sealed class ScriptedInputSource : IPlayerInputSource
    {
        private PlayerInputFrame _held;
        private PlayerInputFrame _oneShot;
        private bool _gameplayEnabled = true;

        /// <summary>Continuous state (movement, boost, held mouse button) that stays until changed.</summary>
        public PlayerInputFrame Held
        {
            get => _held;
            set => _held = value;
        }

        /// <summary>Queues button presses / look delta for exactly one frame.</summary>
        public void Press(PlayerInputFrame oneShot) => _oneShot = oneShot;

        public PlayerInputFrame ReadFrame()
        {
            var f = _held;
            f.LookDelta += _oneShot.LookDelta;
            f.JumpPressed |= _oneShot.JumpPressed;
            f.InteractPressed |= _oneShot.InteractPressed;
            f.PrimaryPressed |= _oneShot.PrimaryPressed;
            f.SecondaryPressed |= _oneShot.SecondaryPressed;
            f.FlashlightPressed |= _oneShot.FlashlightPressed;
            f.FlashlightHeld |= _oneShot.FlashlightHeld;
            f.TrackPressed |= _oneShot.TrackPressed;
            f.InventoryPressed |= _oneShot.InventoryPressed;
            f.PausePressed |= _oneShot.PausePressed;
            f.DebugPressed |= _oneShot.DebugPressed;
            f.JournalPressed |= _oneShot.JournalPressed;
            f.HideHudPressed |= _oneShot.HideHudPressed;
            f.PdaPressed |= _oneShot.PdaPressed;
            if (_oneShot.ToolSlotPressed != 0)
            {
                f.ToolSlotPressed = _oneShot.ToolSlotPressed;
            }

            if (_oneShot.ToolScroll != 0)
            {
                f.ToolScroll = _oneShot.ToolScroll;
            }

            f.DeployPressed |= _oneShot.DeployPressed;

            _oneShot = default;
            if (!_gameplayEnabled)
            {
                bool pause = f.PausePressed;
                bool debug = f.DebugPressed;
                bool journal = f.JournalPressed;
                bool hud = f.HideHudPressed;
                bool pda = f.PdaPressed;
                bool inventory = f.InventoryPressed;
                f = default;
                f.PausePressed = pause;
                f.DebugPressed = debug;
                f.JournalPressed = journal;
                f.HideHudPressed = hud;
                f.PdaPressed = pda;
                f.InventoryPressedInMenu = inventory;
            }

            return f;
        }

        public void SetGameplayEnabled(bool enabled) => _gameplayEnabled = enabled;

        public void Dispose()
        {
        }
    }
}
