using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Reads input once per frame (before other scripts) and shares it, so every component sees
    /// the same button presses. Owns cursor locking.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PlayerInputHub : MonoBehaviour
    {
        private IPlayerInputSource _source;
        private bool _gameplayEnabled = true;

        public PlayerInputFrame Frame { get; private set; }

        public bool GameplayEnabled => _gameplayEnabled;

        /// <summary>Replaces the input source (PlayMode tests use <see cref="ScriptedInputSource"/>).</summary>
        public void SetSource(IPlayerInputSource source)
        {
            if (_source != null && !ReferenceEquals(_source, source))
            {
                _source.Dispose();
            }

            _source = source;
            _source?.SetGameplayEnabled(_gameplayEnabled);
        }

        /// <summary>Enables/disables gameplay input and locks or frees the mouse cursor.</summary>
        public void SetGameplayEnabled(bool enabled)
        {
            _gameplayEnabled = enabled;
            _source?.SetGameplayEnabled(enabled);
            ApplyCursor();
        }

        private void Awake()
        {
            if (_source == null)
            {
                _source = new InputSystemPlayerInput();
            }
        }

        private void OnEnable() => ApplyCursor();

        private void Update()
        {
            Frame = _source != null ? _source.ReadFrame() : default;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
            {
                ApplyCursor();
            }
        }

        private void OnDestroy()
        {
            _source?.Dispose();
            _source = null;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void ApplyCursor()
        {
            Cursor.lockState = _gameplayEnabled ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !_gameplayEnabled;
        }
    }
}
