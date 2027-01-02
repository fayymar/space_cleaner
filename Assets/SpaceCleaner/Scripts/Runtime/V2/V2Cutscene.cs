using System;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The short return-to-Earth cutscene (about 14 s, skippable with Esc / E / click after the first second).
    /// The camera leaves the player, the ship's engines light up and the ship leaves the cleared junkyard towards Earth,
    /// then the screen fades. Presentation only: the victory is already recorded (Endgame = Launching) before it starts,
    /// so a skip, a crash or closing the game never loses the result.
    /// </summary>
    public sealed class V2Cutscene : MonoBehaviour
    {
        public const float Duration = 14f;

        [SerializeField] private Transform ship;
        [SerializeField] private Transform engines;
        [SerializeField] private Light[] engineLights;
        [SerializeField] private Renderer[] engineGlows;

        private V2Root _root;
        private Action _done;
        private float _t;
        private Camera _cam;
        private Transform _camParent;
        private Vector3 _camLocalPos;
        private Quaternion _camLocalRot;
        private Vector3 _shipStart;
        private MaterialPropertyBlock _mpb;
        private Texture2D _black;

        public bool Running { get; private set; }
        public float Progress => Mathf.Clamp01(_t / Duration);

        public void Setup(Transform shipRoot, Transform engineGroup, Light[] lights, Renderer[] glows)
        {
            ship = shipRoot;
            engines = engineGroup;
            engineLights = lights;
            engineGlows = glows;
            SetEngines(0f);
        }

        /// <summary>V2.3: the ship model's nose points to local +Z (the approved Cargo Spaceship); false = the V2.2 hull (corridor first).</summary>
        public bool NoseForward;

        public void Play(V2Root root, Action done)
        {
            _root = root;
            _done = done;
            _t = 0f;
            Running = true;
            _cam = root.ViewCamera;
            if (_cam != null)
            {
                _camParent = _cam.transform.parent;
                _camLocalPos = _cam.transform.localPosition;
                _camLocalRot = _cam.transform.localRotation;
                _cam.transform.SetParent(null, true);
            }

            _shipStart = ship != null ? ship.position : Vector3.zero;
            if (root.Player != null)
            {
                root.Player.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (!Running)
            {
                return;
            }

            _t += Time.unscaledDeltaTime;
            var f = _root != null && _root.Input != null ? _root.Input.Frame : default;
            bool skip = _t > 1f && (f.PausePressed || f.InteractPressed || f.PrimaryPressed);
            float k = Progress;
            SetEngines(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.3f, k)));
            if (ship != null)
            {
                // ignition, then acceleration along the ship's -Z (corridor first) towards Earth
                float travel = Mathf.Max(0f, k - 0.28f);
                var dir = (PrototypeWorldBuilder.EarthPosition - _shipStart).normalized;
                ship.position = _shipStart + dir * (travel * travel * 2600f);
                // V2.3: the approved hull's nose is at +Z, so that ship flies nose first (engines at the cargo-door end)
                ship.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.LookRotation(NoseForward ? dir : -dir, Vector3.up), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.5f, k)));
            }

            if (_cam != null && ship != null)
            {
                var side = new Vector3(55f, 18f, 40f);
                var chase = NoseForward ? new Vector3(0f, 12f, -70f) : new Vector3(0f, 12f, 70f); // behind the ship either way
                var pos = Vector3.Lerp(_shipStart + side, ship.position + ship.rotation * chase, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.85f, k)));
                _cam.transform.position = Vector3.Lerp(_cam.transform.position, pos, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 3f));
                var look = Vector3.Lerp(ship.position, PrototypeWorldBuilder.EarthPosition, Mathf.InverseLerp(0.55f, 1f, k) * 0.6f);
                _cam.transform.rotation = Quaternion.Slerp(_cam.transform.rotation, Quaternion.LookRotation(look - _cam.transform.position), 1f - Mathf.Exp(-Time.unscaledDeltaTime * 4f));
            }

            if (k >= 1f || skip)
            {
                Finish();
            }
        }

        /// <summary>The ship and its engines are shared with the opening cutscene (<see cref="V2IntroCutscene"/>).</summary>
        public Transform Ship => ship;

        /// <param name="discs">The glow discs are made to be seen from straight behind; the opening scene uses the light only.</param>
        public void SetEngines(float power, bool discs = true)
        {
            if (engines != null)
            {
                engines.gameObject.SetActive(true);
            }

            if (engineLights != null)
            {
                foreach (var l in engineLights)
                {
                    if (l != null)
                    {
                        l.intensity = power * 8f;
                    }
                }
            }

            if (engineGlows != null)
            {
                _mpb ??= new MaterialPropertyBlock();
                foreach (var r in engineGlows)
                {
                    if (r == null)
                    {
                        continue;
                    }

                    r.enabled = discs && power > 0.01f; // V2.3: a cold engine shows no glow disc (the new hull carries them on its face)
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor("_EmissionColor", new Color(0.6f, 1.4f, 3.2f) * (0.15f + power * 2.5f));
                    r.SetPropertyBlock(_mpb);
                }
            }
        }

        private void Finish()
        {
            Running = false;
            SetEngines(0f);
            if (ship != null)
            {
                ship.position = _shipStart;
                ship.rotation = Quaternion.identity;
            }

            if (_cam != null)
            {
                _cam.transform.SetParent(_camParent, false);
                _cam.transform.localPosition = _camLocalPos;
                _cam.transform.localRotation = _camLocalRot;
            }

            if (_root != null && _root.Player != null)
            {
                _root.Player.gameObject.SetActive(true);
            }

            var done = _done;
            _done = null;
            done?.Invoke();
        }

        private void OnGUI()
        {
            if (!Running)
            {
                return;
            }

            float k = Progress;
            float a = Mathf.Max(Mathf.InverseLerp(0.82f, 1f, k), 1f - Mathf.InverseLerp(0f, 0.06f, k));
            if (a <= 0f)
            {
                return;
            }

            if (_black == null)
            {
                _black = Texture2D.blackTexture;
            }

            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, a);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
