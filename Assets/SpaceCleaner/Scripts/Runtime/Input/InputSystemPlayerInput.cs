using UnityEngine;
using UnityEngine.InputSystem;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Keyboard and mouse bindings from docs/GDD.md, built in code with the Input System package
    /// (no .inputactions asset to keep in sync). M16: the player's key changes are overrides kept by <see cref="InputBindings"/>.
    ///
    /// Two maps: "Player" (gameplay, disabled while paused) and "System" (Esc, debug key, journal; always on).
    /// </summary>
    public sealed class InputSystemPlayerInput : IPlayerInputSource
    {
        public const string PlayerMapName = "Player";
        public const string SystemMapName = "System";

        private readonly InputActionMap _player;
        private readonly InputActionMap _system;

        private readonly InputAction _move;
        private readonly InputAction _vertical;
        private readonly InputAction _look;
        private readonly InputAction _boost;
        private readonly InputAction _jump;
        private readonly InputAction _interact;
        private readonly InputAction _primary;
        private readonly InputAction _secondary;
        private readonly InputAction _flashlight;
        private readonly InputAction _track;
        private readonly InputAction _inventory;
        private readonly InputAction[] _tools = new InputAction[6];
        private readonly InputAction _scroll;
        private readonly InputAction _deploy;
        private readonly InputAction _pause;
        private readonly InputAction _debug;
        private readonly InputAction _journal;
        private readonly InputAction _hideHud;
        private readonly InputAction _pda;

        public InputSystemPlayerInput()
        {
            _player = new InputActionMap(PlayerMapName);
            _move = _player.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");

            _vertical = _player.AddAction("Vertical", InputActionType.Value, expectedControlLayout: "Axis");
            _vertical.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/leftCtrl")
                .With("Positive", "<Keyboard>/space");

            _look = _player.AddAction("Look", InputActionType.Value, "<Mouse>/delta", expectedControlLayout: "Vector2");
            _boost = _player.AddAction("Boost", InputActionType.Button, "<Keyboard>/leftShift");
            _jump = _player.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            _interact = _player.AddAction("Interact", InputActionType.Button, "<Keyboard>/e");
            _primary = _player.AddAction("Primary", InputActionType.Button, "<Mouse>/leftButton");
            _secondary = _player.AddAction("Secondary", InputActionType.Button, "<Mouse>/rightButton");
            _flashlight = _player.AddAction("Flashlight", InputActionType.Button, "<Keyboard>/f"); // M12: tap = scanner, hold = lamp
            _track = _player.AddAction("Track", InputActionType.Button, "<Keyboard>/t"); // M12: new key, existing ones unchanged
            _inventory = _player.AddAction("Inventory", InputActionType.Button, "<Keyboard>/tab");
            for (int i = 0; i < _tools.Length; i++)
            {
                _tools[i] = _player.AddAction("Tool" + (i + 1), InputActionType.Button, "<Keyboard>/" + (i + 1));
            }

            _scroll = _player.AddAction("ToolScroll", InputActionType.Value, "<Mouse>/scroll/y", expectedControlLayout: "Axis"); // M13
            _deploy = _player.AddAction("Deploy", InputActionType.Button, "<Keyboard>/b"); // M13: new key only, existing ones unchanged

            _system = new InputActionMap(SystemMapName);
            _pause = _system.AddAction("Pause", InputActionType.Button, "<Keyboard>/escape");
            _debug = _system.AddAction("Debug", InputActionType.Button, "<Keyboard>/f1");
            _journal = _system.AddAction("Journal", InputActionType.Button, "<Keyboard>/j");
            _hideHud = _system.AddAction("HideHud", InputActionType.Button, "<Keyboard>/f2"); // A12: new key only, existing ones unchanged
            _pda = _system.AddAction("Pda", InputActionType.Button, "<Keyboard>/q"); // M16: Q was free (F/T/B/E/J/Tab/F1/F2/F9 kept)

            _player.Enable();
            _system.Enable();
            InputBindings.Attach(this);
        }

        internal InputAction FindAction(string name) => _player.FindAction(name) ?? _system.FindAction(name);

        internal string SaveOverrides() => "{\"player\":" + Quote(_player.SaveBindingOverridesAsJson()) + ",\"system\":" + Quote(_system.SaveBindingOverridesAsJson()) + "}";

        internal void LoadOverrides(string json)
        {
            var w = JsonUtility.FromJson<Wrapper>(json);
            if (w == null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(w.player))
            {
                _player.LoadBindingOverridesFromJson(w.player);
            }

            if (!string.IsNullOrEmpty(w.system))
            {
                _system.LoadBindingOverridesFromJson(w.system);
            }
        }

        internal void ClearOverrides()
        {
            _player.RemoveAllBindingOverrides();
            _system.RemoveAllBindingOverrides();
        }

        private bool _wasPlayerEnabled;
        private bool _gameplay = true;

        /// <summary>Rebinding: every action is off while the new key is awaited, then the previous state comes back.</summary>
        internal void SetAllEnabled(bool on)
        {
            if (!on)
            {
                _wasPlayerEnabled = _gameplay;
                _player.Disable();
                _system.Disable();
                return;
            }

            _system.Enable();
            SetPlayerMap(_wasPlayerEnabled);
        }

        [System.Serializable]
        private sealed class Wrapper
        {
            public string player;
            public string system;
        }

        private static string Quote(string s) => "\"" + (s ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        public InputActionMap PlayerMap => _player;
        public InputActionMap SystemMap => _system;

        public PlayerInputFrame ReadFrame()
        {
            if (InputBindings.IsRebinding || InputBindings.LastRebindFrame >= Time.frameCount - 1)
            {
                return default; // the key pressed for a rebind (or Esc that cancelled it) is not also a game command
            }

            var f = new PlayerInputFrame
            {
                PausePressed = _pause.WasPressedThisFrame(),
                DebugPressed = _debug.WasPressedThisFrame(),
                JournalPressed = _journal.WasPressedThisFrame(),
                HideHudPressed = _hideHud.WasPressedThisFrame(),
                PdaPressed = _pda.WasPressedThisFrame(),
            };

            if (!_gameplay)
            {
                f.InventoryPressedInMenu = _inventory.WasPressedThisFrame();
                return f;
            }

            f.Move = Vector2.ClampMagnitude(_move.ReadValue<Vector2>(), 1f);
            f.Vertical = Mathf.Clamp(_vertical.ReadValue<float>(), -1f, 1f);
            f.LookDelta = _look.ReadValue<Vector2>();
            f.Boost = _boost.IsPressed();
            f.JumpPressed = _jump.WasPressedThisFrame();
            f.InteractPressed = _interact.WasPressedThisFrame();
            f.PrimaryPressed = _primary.WasPressedThisFrame();
            f.PrimaryHeld = _primary.IsPressed();
            f.SecondaryPressed = _secondary.WasPressedThisFrame();
            f.FlashlightPressed = _flashlight.WasPressedThisFrame();
            f.FlashlightHeld = _flashlight.IsPressed();
            f.TrackPressed = _track.WasPressedThisFrame();
            f.InventoryPressed = _inventory.WasPressedThisFrame();
            for (int i = 0; i < _tools.Length; i++)
            {
                if (_tools[i].WasPressedThisFrame())
                {
                    f.ToolSlotPressed = i + 1;
                }
            }

            float wheel = _scroll.ReadValue<float>();
            f.ToolScroll = wheel > 0.01f ? -1 : wheel < -0.01f ? 1 : 0; // wheel down = next tool
            f.DeployPressed = _deploy.WasPressedThisFrame();
            return f;
        }

        public void SetGameplayEnabled(bool enabled)
        {
            if (InputBindings.IsRebinding)
            {
                _wasPlayerEnabled = enabled; // applied when the rebind ends
                return;
            }

            SetPlayerMap(enabled);
        }

        /// <summary>Gameplay keys on or off. The inventory key stays on: it also closes what it has opened.</summary>
        private void SetPlayerMap(bool on)
        {
            _gameplay = on;
            if (on)
            {
                _player.Enable();
                return;
            }

            foreach (var action in _player.actions)
            {
                if (action != _inventory)
                {
                    action.Disable();
                }
            }

            _inventory.Enable();
        }

        public void Dispose()
        {
            InputBindings.Detach(this);
            _player.Disable();
            _system.Disable();
            _player.Dispose();
            _system.Dispose();
        }
    }
}
