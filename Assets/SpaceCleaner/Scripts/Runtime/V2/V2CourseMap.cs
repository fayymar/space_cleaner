using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The course map window (three sectors, "Fly there") and the blackout of the flight. Rules: V2Root.Sectors.cs. Drawn like the
    /// shop: dark ground, cyan hologram frames and a turning hologram of the sector's junk on every card.
    /// </summary>
    public sealed class V2CourseMap : MonoBehaviour
    {
        private const float RefH = 1080f;
        private const float Width = 1560f, Height = 860f, Pad = 40f, Gap = 28f;
        private static readonly Color Ground = new Color(0.043f, 0.059f, 0.075f, 0.9f), Track = new Color(0.169f, 0.208f, 0.247f);

        private readonly V2ShopHologram _hologram = new V2ShopHologram();
        private static readonly string[] Emblems = System.Array.ConvertAll(V2SectorLook.EmblemRoles, r => V2ShopHologram.RoleMark + r);

        private V2Root _root;
        private GUIStyle _title, _name, _text, _muted, _value, _button, _flight, _here;
        private double[] _mean;
        private V2Game _meanOf;

        /// <summary>Pictures drawn so far (tests: none while the map is closed).</summary>
        public int Drawn => _hologram.Drawn;

        public void Setup(V2Root root) => _root = root;

        private void OnDestroy() => _hologram.Dispose();

        private void Update()
        {
            if (_root == null || _root.Game == null || !_root.MapOpen || _root.Game.Sectors == null)
            {
                return;
            }

            for (int s = 0; s < Emblems.Length && s < V2ShopHologram.Views; s++)
            {
                _hologram.Draw(s, Emblems[s], Time.unscaledDeltaTime, 0f, false);
            }
        }

        private void Styles()
        {
            if (_title != null)
            {
                return;
            }

            UiTheme.Ensure();
            var skin = GUI.skin;
            _title = UiTheme.Label(skin.label, 36, true);
            _title.normal.textColor = UiTheme.Cyan;
            _name = UiTheme.Label(skin.label, 30, true);
            _text = UiTheme.Label(skin.label, 20);
            _text.wordWrap = true;
            _text.alignment = TextAnchor.UpperLeft;
            _muted = UiTheme.Label(skin.label, 19);
            _muted.wordWrap = true;
            _muted.normal.textColor = UiTheme.TextMuted;
            _value = UiTheme.Label(skin.label, 20, true);
            _value.alignment = TextAnchor.MiddleRight;
            _here = UiTheme.Label(skin.label, 22, true);
            _here.alignment = TextAnchor.MiddleCenter;
            _here.normal.textColor = UiTheme.Yellow; // orange text reads as an error
            _button = new GUIStyle(UiTheme.Button(skin.button, 22)) { border = UiTheme.HoloSlice, overflow = new RectOffset(6, 6, 6, 6) };
            _button.normal.background = UiTheme.HoloTabIdle;
            _button.hover.background = UiTheme.HoloTabHot;
            _button.focused.background = UiTheme.HoloTabHot;
            _button.active.background = UiTheme.HoloTabActive;
            _flight = UiTheme.Label(skin.label, 44, true);
            _flight.alignment = TextAnchor.MiddleCenter;
        }

        private void OnGUI()
        {
            if (_root == null || _root.Game == null || (!_root.MapOpen && !_root.Flying))
            {
                return;
            }

            Styles();
            float scale = Mathf.Min(Screen.height / RefH, Screen.width / (Width + 40f));
            float w = Screen.width / scale, h = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            if (_root.Flying)
            {
                GUI.depth = -50; // above the HUD
                float k = _root.FlightFade;
                Fill(new Rect(0f, 0f, w, h), new Color(0f, 0f, 0f, k));
                var old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, k);
                GUI.Label(new Rect(0f, h * 0.5f - 40f, w, 80f), V2Text.FlightTo(_root.FlightSector), _flight);
                GUI.color = old;
                return;
            }

            DrawMap(w, h);
        }

        private static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private void DrawMap(float w, float h)
        {
            var g = _root.Game;
            Fill(new Rect(0f, 0f, w, h), Ground);
            var r = new Rect((w - Width) * 0.5f, (h - Height) * 0.5f, Width, Height);
            UiTheme.DrawHolo(r, UiTheme.HoloFrame, Color.white);
            UiTheme.DrawScanlines(new Rect(r.x + 8f, r.y + 8f, r.width - 16f, r.height - 16f), 0.045f);
            float x = r.x + Pad, inner = r.width - Pad * 2f, top = r.y + 24f, bottom = r.yMax - Pad - 52f;
            GUI.Label(new Rect(x, top, inner, 48f), V2Text.MapTitle, _title);
            if (GUI.Button(new Rect(r.xMax - Pad - 240f, bottom, 240f, 52f), V2Text.MapClose, _button))
            {
                _root.SetMapOpen(false);
                return;
            }

            if (g.Sectors == null)
            {
                GUI.Label(new Rect(x, top + 80f, inner, 80f), V2Text.MapOldRun, _text);
                return;
            }

            GUI.Label(new Rect(x, bottom, inner - 270f, 52f), V2Text.MapNote, _muted);
            float cw = (inner - Gap * 2f) / 3f, cy = top + 70f, ch = bottom - cy - 24f;
            for (int s = 0; s < V2SectorMap.Count; s++)
            {
                if (Card(new Rect(x + s * (cw + Gap), cy, cw, ch), g, s))
                {
                    _root.TryFlyTo(s);
                    return;
                }
            }
        }

        private bool Card(Rect r, V2Game g, int s)
        {
            bool open = g.IsSectorOpen(s), here = s == g.CurrentSector;
            UiTheme.DrawHolo(r, UiTheme.HoloInset, here ? UiTheme.Orange : open ? Color.white : new Color(1f, 1f, 1f, 0.5f));
            float x = r.x + 24f, w = r.width - 48f;
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, open ? 1f : 0.45f);
            if (Event.current.type == EventType.Repaint && _hologram.Shows(s, Emblems[s]))
            {
                const float size = 270f;
                GUI.DrawTexture(new Rect(r.center.x - size * 0.5f, r.y + 8f, size, size), _hologram.Picture(s), ScaleMode.StretchToFill, true);
            }

            float y = r.y + 282f;
            GUI.Label(new Rect(x, y, w, 40f), V2Text.SectorName(s), _name);
            GUI.Label(new Rect(x, y + 44f, w, 84f), V2Text.SectorAbout(s), _text);
            GUI.Label(new Rect(x, y + 132f, w, 28f), V2Text.MapMeanValue, _muted);
            GUI.Label(new Rect(x, y + 132f, w, 28f), MeanValue(g, s).ToString("0"), _value);
            GUI.color = old;

            GUI.Label(new Rect(x, y + 164f, w, 28f), V2Text.MapCleared + "  " + V2Text.N(g.SectorBurned(s)) + " / " + V2Text.N(g.Sectors.Size[s]), _muted);
            GUI.Label(new Rect(x, y + 164f, w, 28f), V2Text.Percent(g.SectorBurned(s), g.Sectors.Size[s]), _value);
            var bar = new Rect(x, y + 198f, w, 10f);
            Fill(bar, Track);
            Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01((float)g.SectorShare(s)), bar.height), here ? UiTheme.Orange : UiTheme.Cyan);

            var foot = new Rect(x, r.yMax - 76f, w, 54f);
            if (here)
            {
                GUI.Label(foot, V2Text.MapHere, _here);
                return false;
            }

            if (!open)
            {
                GUI.Label(foot, V2Text.MapUnlock(s), _muted);
                return false;
            }

            return GUI.Button(foot, V2Text.MapFly, _button);
        }

        /// <summary>Credits an average object of the sector is worth before upgrades: the reason to fly on.</summary>
        private double MeanValue(V2Game g, int sector)
        {
            if (_meanOf != g)
            {
                _meanOf = g;
                _mean = new double[V2SectorMap.Count];
                for (int id = 0; id < g.Specs.Length; id++)
                {
                    _mean[g.Sectors.SectorOf[id]] += g.Specs[id].BaseCreditsCents / (double)V2Units.CreditCentsPerCredit;
                }

                for (int s = 0; s < _mean.Length; s++)
                {
                    _mean[s] /= System.Math.Max(1, g.Sectors.Size[s]);
                }
            }

            return _mean[sector];
        }
    }
}
