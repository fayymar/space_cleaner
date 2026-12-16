using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Pilot console in front of the capsule seat. M15.1: E launches the autopilot directly; the M4 flight-map
    /// menu is no longer opened from here (the physical launch lever model is M19).
    /// </summary>
    public sealed class PilotConsole : UnityEngine.MonoBehaviour, IInteractable
    {
        public bool CanInteract(GameRoot root) => root != null && root.Session != null && !root.IsTraveling;

        /// <summary>
        /// The prompt names what the autopilot can do from here (same rule as <see cref="GameSession.CheckFlight"/>):
        /// back to the mother ship from a sector, to the chosen sector from the ship, or why it cannot fly yet.
        /// The same rule decides what E does (see Interact).
        /// </summary>
        public string GetPrompt(GameRoot root)
        {
            var s = root != null ? root.Session : null;
            if (s == null)
            {
                return UiText.NavigationPrompt;
            }

            if (s.CapsuleLocation != CapsuleLocation.MotherShip)
            {
                return UiText.AutopilotPromptToShip;
            }

            int target = s.NextFlightTarget;
            if (target >= 0)
            {
                return UiText.AutopilotPromptToSector(root.PlaceName(target));
            }

            return s.DestinationSector != GameSession.NoDestination && s.CheckFlight(s.DestinationSector) == FlightCheck.DestinationLocked
                ? UiText.FlightRefused(FlightCheck.DestinationLocked)
                : UiText.AutopilotPromptNoDestination;
        }

        /// <summary>
        /// M15.1: one context action, no menu. E launches straight to the only allowed destination (the prompt
        /// names it before the press): from a sector the ship, from the ship the sector chosen on the strategic
        /// table. Not allowed → the existing refusal message and sound from <see cref="GameRoot.StartAutopilotTo"/>.
        /// M19: an allowed launch first pulls the physical lever (state check → lever animation → mechanical clunk →
        /// the hatch closes with the travel → flight). Flight rules are unchanged; a lock-out stops a double press.
        /// </summary>
        public void Interact(GameRoot root)
        {
            var s = root != null ? root.Session : null;
            if (s == null || root.IsTraveling || _pulling || UnityEngine.Time.unscaledTime < _readyAt)
            {
                return;
            }

            int target = s.NextFlightTarget;
            if (target == -2)
            {
                target = s.DestinationSector; // refused: StartAutopilotTo explains why
            }

            if (s.CheckFlight(target) != FlightCheck.Allowed)
            {
                root.StartAutopilotTo(target); // the refusal path: message and sound, the lever does not move
                return;
            }

            _root = root;
            _target = target;
            _pullStart = UnityEngine.Time.unscaledTime;
            _pulling = true;
            LeverPulls++;
            root.PlayLever();
        }

        /// <summary>After a launch the console ignores E for this long (arrival + accidental repeat).</summary>
        public const float RelaunchLockSeconds = 1.5f;

        /// <summary>M19: the lever travel before the capsule leaves (real time).</summary>
        public const float LeverSeconds = 0.55f;

        /// <summary>M19: the lever's travel angle (degrees about its local X axis).</summary>
        public const float LeverAngle = 55f;

        /// <summary>Tests: pulls that started a launch sequence.</summary>
        public int LeverPulls { get; private set; }

        /// <summary>0 = rest … 1 = pulled down.</summary>
        public float LeverPosition { get; private set; }

        private float _readyAt;
        private bool _pulling;
        private float _pullStart;
        private int _target;
        private GameRoot _root;
        private UnityEngine.Transform _lever;
        private UnityEngine.Quaternion _leverRest;

        private void Awake()
        {
            // the final capsule model brings its own "Lever_Handle" (docs/art/ASSET_INTEGRATION_GUIDE.md); until then a
            // simple stand-in handle is built on the console (a placeholder, not final art)
            _lever = transform.Find("Lever_Handle");
            if (_lever == null)
            {
                var pivot = new UnityEngine.GameObject("Lever_Handle").transform;
                pivot.SetParent(transform, false);
                pivot.localPosition = new UnityEngine.Vector3(0.28f, 0.12f, -0.05f);
                var grip = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
                grip.name = "Lever_Grip_Placeholder";
                Destroy(grip.GetComponent<UnityEngine.Collider>());
                grip.transform.SetParent(pivot, false);
                grip.transform.localScale = new UnityEngine.Vector3(0.035f, 0.18f, 0.035f);
                grip.transform.localPosition = new UnityEngine.Vector3(0f, 0.09f, 0f);
                var r = grip.GetComponent<UnityEngine.Renderer>();
                if (r != null && ArtLibrary.Active != null && ArtLibrary.Active.Atlas != null)
                {
                    r.sharedMaterial = ArtLibrary.Active.Atlas;
                }

                _lever = pivot;
            }

            _leverRest = _lever.localRotation;
        }

        private void Update()
        {
            float target = 0f;
            if (_pulling)
            {
                float t = (UnityEngine.Time.unscaledTime - _pullStart) / LeverSeconds;
                target = UnityEngine.Mathf.Clamp01(t);
                if (t >= 1f)
                {
                    _pulling = false;
                    if (_root != null && _root.StartAutopilotTo(_target))
                    {
                        _readyAt = UnityEngine.Time.unscaledTime + RelaunchLockSeconds;
                    }
                }
            }

            // pulled with a firm ease-in, springs back slowly once the capsule is under way
            LeverPosition = _pulling ? target * target : UnityEngine.Mathf.MoveTowards(LeverPosition, 0f, UnityEngine.Time.unscaledDeltaTime * 1.2f);
            if (_lever != null)
            {
                _lever.localRotation = _leverRest * UnityEngine.Quaternion.Euler(-LeverAngle * LeverPosition, 0f, 0f);
            }
        }
    }
}