namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M12: one key, two actions. A press released before <see cref="HoldSeconds"/> is a tap; a press held that long is
    /// a hold, reported once while still held (so the lamp switches without waiting for the release) and never
    /// followed by a tap. Pure logic, driven by the input frame and a time step, so tests can feed it.
    /// </summary>
    public sealed class TapHoldClassifier
    {
        public enum Result
        {
            None = 0,
            Tap = 1,
            Hold = 2,
        }

        private bool _down;
        private bool _fired;
        private float _time;

        /// <summary>Press length that counts as a hold, seconds.</summary>
        public float HoldSeconds { get; set; } = 0.45f;

        public bool IsDown => _down;

        /// <summary>
        /// Feeds one frame. <paramref name="pressedThisFrame"/> catches presses shorter than a frame (down and up between
        /// two reads): they are taps.
        /// </summary>
        public Result Update(bool held, bool pressedThisFrame, float deltaSeconds)
        {
            if (held)
            {
                if (!_down)
                {
                    _down = true;
                    _fired = false;
                    _time = 0f;
                    return Result.None;
                }

                _time += deltaSeconds > 0f ? deltaSeconds : 0f;
                if (!_fired && _time >= HoldSeconds)
                {
                    _fired = true;
                    return Result.Hold;
                }

                return Result.None;
            }

            if (_down)
            {
                _down = false;
                return _fired ? Result.None : Result.Tap;
            }

            return pressedThisFrame ? Result.Tap : Result.None;
        }

        /// <summary>Forgets a press in progress (a menu opened while F was held).</summary>
        public void Reset()
        {
            _down = false;
            _fired = true;
            _time = 0f;
        }
    }
}
