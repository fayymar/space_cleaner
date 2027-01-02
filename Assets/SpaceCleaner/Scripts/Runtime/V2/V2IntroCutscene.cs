using System;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The opening cutscene of a new run (one minute, Esc skips it): the Orbitex advert, the flight to the junk field, Mira's
    /// line, the silence, VEGA's call about the cancelled flight home, the whole field, then the player wakes up in the hall.
    /// Times and texts are <see cref="V2IntroScript"/>; here are the camera, the ship, the engines and the subtitles, all with the
    /// real ship and the real field. Presentation only: the run does not advance, and watching or skipping ends the same way.
    /// Cameras stay in the clear sphere around the ship or outside the field, so no junk can be in front of the lens.
    /// </summary>
    public sealed class V2IntroCutscene : MonoBehaviour
    {
        private const float CutFade = 0.35f;
        private const float SkipWakeSeconds = 0.8f;
        private const float RefH = 1080f;
        private const float Bar = 110f; // the black bars above and below the picture, at 1080 lines
        private const float LowerBar = 170f; // holds the subtitles: bright junk behind the letters made them hard to read

        private static readonly Vector3 HullCentre = V2Space.FieldOrigin - V2Space.ShipPosition; // ship-local
        private static Vector3 ToEarth => (PrototypeWorldBuilder.EarthPosition - V2Space.FieldOrigin).normalized;

        /// <summary>Tests and captures: runs the scene faster.</summary>
        public static float Speed = 1f;

        private V2Cutscene _ending; // owns the ship and the engine glow
        private V2EngineFlame _flame;
        private V2Root _root;
        private Action _done;
        private float _t;
        private float _wake = -1f, _wakeSeconds;
        private int _shot;
        private Camera _cam;
        private Transform _camParent;
        private Vector3 _camLocalPos;
        private Quaternion _camLocalRot;
        private float _camFov;
        private Vector3 _shipPos;
        private Quaternion _shipRot;
        private GUIStyle _line, _speaker, _slogan, _brand, _small;

        public bool Running { get; private set; }

        /// <summary>The flames of the ship, null without the approved hull (tests).</summary>
        public V2EngineFlame Flame => _flame;
        public float SceneTime => _t;
        public int Shot => _shot;

        /// <summary>The player's own view is back in the hall and the eyes open.</summary>
        public bool Waking => _wake >= 0f;

        public void Setup(V2Cutscene ending) => _ending = ending;

        public void Play(V2Root root, Action done)
        {
            if (Running || root.ViewCamera == null || _ending == null || _ending.Ship == null)
            {
                done?.Invoke();
                return;
            }

            _root = root;
            _done = done;
            _t = 0f;
            _wake = -1f;
            _shot = -1;
            Running = true;
            _cam = root.ViewCamera;
            _camFov = _cam.fieldOfView;
            _camParent = _cam.transform.parent;
            _camLocalPos = _cam.transform.localPosition;
            _camLocalRot = _cam.transform.localRotation;
            _cam.transform.SetParent(null, true);
            _shipPos = _ending.Ship.position;
            _shipRot = _ending.Ship.rotation;
            if (_flame == null && _ending.NoseForward)
            {
                _flame = V2EngineFlame.Create(_ending.Ship);
            }

            if (root.Player != null)
            {
                root.Player.gameObject.SetActive(false);
            }

            Apply();
        }

        private void Update()
        {
            if (!Running)
            {
                return;
            }

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f) * Speed; // a long first frame must not eat the advert
            if (Waking)
            {
                _wake += dt;
                if (_wake >= _wakeSeconds)
                {
                    Running = false;
                    var done = _done;
                    _done = null;
                    done?.Invoke();
                }

                return;
            }

            _t += dt;
            bool skip = _root.Input != null && _root.Input.Frame.PausePressed;
            if (skip || _t >= V2IntroScript.WakeAt)
            {
                WakeUp(skip ? SkipWakeSeconds : V2IntroScript.Duration - V2IntroScript.WakeAt);
                return;
            }

            Apply();
        }

        /// <summary>Puts the ship and the player's camera back where they were; only the opening eyes are still drawn.</summary>
        private void WakeUp(float seconds)
        {
            _wake = 0f;
            _wakeSeconds = seconds;
            _shot = V2IntroScript.ShotCount - 1;
            Engines(0f);
            _ending.Ship.SetPositionAndRotation(_shipPos, _shipRot);
            _cam.transform.SetParent(_camParent, false);
            _cam.transform.localPosition = _camLocalPos;
            _cam.transform.localRotation = _camLocalRot;
            _cam.fieldOfView = _camFov;
            if (_root.Player != null)
            {
                _root.Player.gameObject.SetActive(true);
            }
        }

        private void OnDestroy()
        {
            if (Running && !Waking && _cam != null)
            {
                Destroy(_cam.gameObject); // the scene went away in the middle: the camera is not under it just now
            }
        }

        // ------------------------------------------------------------------ the shots

        private void Apply()
        {
            int shot = V2IntroScript.ShotAt(_t);
            if (shot != _shot)
            {
                _shot = shot;
                OnShot(shot);
            }

            float k = V2IntroScript.ShotProgress(_t);
            float smooth = Mathf.SmoothStep(0f, 1f, k);
            var centre = V2Space.FieldOrigin;
            var course = -ToEarth; // from the Earth to the field
            var parked = Quaternion.identity;
            switch (shot)
            {
                case 0: // the advert: skimming the top of the field, the Earth ahead; the ship is not here yet
                {
                    _ending.Ship.position = course * 2500f;
                    var from = centre + Vector3.Lerp(new Vector3(-34f, 47f, 62f), new Vector3(2f, 45f, 48f), k);
                    Look(from, from + ToEarth * 100f + Vector3.up * 8f, 50f);
                    Engines(0f);
                    break;
                }

                case 1: // beside the ship, engines on, the Earth falling behind
                {
                    var at = centre + ToEarth * Mathf.Lerp(700f, 500f, k);
                    var flight = Quaternion.LookRotation(course, Vector3.up);
                    PlaceShip(at, _ending.NoseForward ? flight : Quaternion.LookRotation(-course, Vector3.up));
                    Look(at + flight * Vector3.Lerp(new Vector3(-24f, 9f, 28f), new Vector3(-30f, 6f, 20f), smooth), at, 55f);
                    Engines(1f);
                    break;
                }

                case 2: // the ship slows down in its clearing, the Earth far behind it
                {
                    float left = 1f - k;
                    var at = centre + new Vector3(0f, 0f, -11f * left * left);
                    PlaceShip(at, parked);
                    Look(centre + Vector3.Lerp(new Vector3(-8f, 12f, 25f), new Vector3(-5f, 11f, 26f), smooth), at, 60f);
                    Engines(Mathf.Lerp(0.9f, 0.5f, k));
                    break;
                }

                case 3: // the engines die, dark and quiet
                    PlaceShip(centre, parked);
                    Look(centre + Vector3.Lerp(new Vector3(-20f, 4f, -20f), new Vector3(-22f, 5f, -17f), smooth), centre, 55f);
                    Engines(0.5f * (1f - Mathf.Clamp01(k * 4f)));
                    break;

                case 4: // VEGA calls, the camera comes closer
                    PlaceShip(centre, parked);
                    Look(centre + Vector3.Lerp(new Vector3(21f, 8f, 18f), new Vector3(18f, 5f, 15f), smooth), centre + new Vector3(0f, 0f, 8f), 62f);
                    Engines(0f);
                    break;

                default: // junk from edge to edge: the camera is above the field and too close to see where it ends
                {
                    PlaceShip(centre, parked);
                    float a = Mathf.Lerp(-30f, 10f, smooth) * Mathf.Deg2Rad;
                    Look(centre + new Vector3(Mathf.Sin(a) * 62f, 58f, Mathf.Cos(a) * 62f), centre + new Vector3(0f, 0f, 6f), 34f); // aimed at the nose: the lower bar is the taller one
                    Engines(0f);
                    break;
                }
            }
        }

        private void OnShot(int shot)
        {
            switch (shot)
            {
                case 0: _root.Play(SfxKind.Ending, 0.5f); break; // the slow rising chord as the advert's jingle
                case 1: _root.Play(SfxKind.HatchMotor, 0.5f); break;
                case 2: _root.Play(SfxKind.Radio, 0.35f); break;
                case 3: _root.Play(SfxKind.HatchLock, 0.6f); break;
                case 4: _root.Play(SfxKind.Radio, 0.7f); break;
            }
        }

        private void Engines(float power)
        {
            _ending.SetEngines(power, false);
            if (_flame != null)
            {
                _flame.Draw(power, _cam.transform.position, _t);
            }
        }

        /// <summary>Places the ship by the centre of its hull.</summary>
        private void PlaceShip(Vector3 hullCentre, Quaternion rotation) =>
            _ending.Ship.SetPositionAndRotation(hullCentre - rotation * HullCentre, rotation);

        private void Look(Vector3 from, Vector3 at, float fov)
        {
            _cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from, Vector3.up));
            _cam.fieldOfView = fov;
        }

        // ------------------------------------------------------------------ bars, fades, text

        private float Black()
        {
            float start = V2IntroScript.ShotStarts[_shot], end = V2IntroScript.ShotEnd(_shot);
            float fadeIn = _shot == 0 ? 1f : CutFade;
            return Mathf.Max(1f - Mathf.Clamp01((_t - start) / fadeIn), 1f - Mathf.Clamp01((end - _t) / CutFade));
        }

        private void OnGUI()
        {
            if (!Running || Event.current.type != EventType.Repaint)
            {
                return;
            }

            Styles();
            float scale = Screen.height / RefH;
            float w = Screen.width / scale;
            var matrix = GUI.matrix;
            var color = GUI.color;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            if (Waking)
            {
                DrawEyes(w);
            }
            else
            {
                Fill(new Rect(0f, 0f, w, Bar), 1f);
                Fill(new Rect(0f, RefH - LowerBar, w, LowerBar), 1f);
                Fill(new Rect(0f, Bar, w, RefH - Bar - LowerBar), Black());
                DrawCues(w);
                GUI.color = new Color(1f, 1f, 1f, 0.6f);
                GUI.Label(new Rect(w - 520f, 40f, 480f, 40f), UiText.IntroSkip, _small);
            }

            GUI.color = color;
            GUI.matrix = matrix;
        }

        /// <summary>Two lids: they part a little, close again, then open.</summary>
        private void DrawEyes(float w)
        {
            float k = Mathf.Clamp01(_wake / _wakeSeconds);
            float open = k < 0.3f ? Mathf.SmoothStep(0f, 0.22f, k / 0.3f)
                : k < 0.5f ? Mathf.SmoothStep(0.22f, 0.04f, (k - 0.3f) / 0.2f)
                : Mathf.SmoothStep(0.04f, 1f, (k - 0.5f) / 0.5f);
            float lid = RefH * 0.5f * (1f - open);
            Fill(new Rect(0f, 0f, w, lid), 1f);
            Fill(new Rect(0f, RefH - lid, w, lid), 1f);
            Fill(new Rect(0f, lid, w, RefH - lid * 2f), 0.6f * (1f - open));
        }

        private void DrawCues(float w)
        {
            foreach (var c in V2IntroScript.Cues)
            {
                if (_t < c.Start || _t > c.End)
                {
                    continue;
                }

                float a = Mathf.Min(Mathf.Clamp01((_t - c.Start) / 0.4f), Mathf.Clamp01((c.End - _t) / 0.4f));
                string text = UiText.En ? c.En : c.Ru;
                switch (c.Style)
                {
                    case V2IntroStyle.Brand:
                        Text(new Rect(0f, 200f, w, 110f), text, _brand, a);
                        break;
                    case V2IntroStyle.Slogan:
                        Fill(new Rect(0f, 460f, w, 140f), a * 0.55f);
                        Text(new Rect(w * 0.05f, 440f, w * 0.9f, 180f), text, _slogan, a);
                        break;
                    case V2IntroStyle.SmallPrint:
                        Text(new Rect(w - 760f, RefH - 70f, 720f, 36f), text, _small, a * 0.7f);
                        break;
                    default:
                        if (c.Style == V2IntroStyle.Speech)
                        {
                            Text(new Rect(w * 0.15f, RefH - LowerBar + 12f, w * 0.7f, 40f), UiText.En ? c.SpeakerEn : c.SpeakerRu, _speaker, a);
                        }

                        Text(new Rect(w * 0.15f, RefH - LowerBar + 52f, w * 0.7f, 110f), text, _line, a);
                        break;
                }
            }
        }

        private static void Text(Rect r, string text, GUIStyle style, float alpha)
        {
            GUI.color = new Color(0f, 0f, 0f, alpha * 0.85f);
            var ink = style.normal.textColor;
            style.normal.textColor = Color.white; // tinted black by GUI.color: the shadow keeps the text readable over the Earth
            GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, style);
            style.normal.textColor = ink;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(r, text, style);
        }

        private static void Fill(Rect r, float alpha)
        {
            if (alpha > 0f && r.height > 0f)
            {
                GUI.color = new Color(0f, 0f, 0f, alpha);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
            }
        }

        private void Styles()
        {
            if (_line != null)
            {
                return;
            }

            UiTheme.Ensure();
            _line = Style(34, false, TextAnchor.UpperCenter, UiTheme.Text);
            _speaker = Style(26, true, TextAnchor.UpperCenter, UiTheme.Cyan);
            _slogan = Style(58, true, TextAnchor.MiddleCenter, UiTheme.Text);
            _brand = Style(84, true, TextAnchor.MiddleCenter, UiTheme.Orange);
            _small = Style(20, false, TextAnchor.MiddleRight, UiTheme.Text);
        }

        private static GUIStyle Style(int size, bool bold, TextAnchor anchor, Color color)
        {
            var s = UiTheme.Label(GUI.skin.label, size, bold);
            s.alignment = anchor;
            s.wordWrap = true;
            s.normal.textColor = color;
            return s;
        }
    }
}
