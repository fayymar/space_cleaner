using System.Text;
using SpaceCleaner.Core.V2;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The course screen on the airlock wall of the hall, opposite the oxygen bottles: lists the three sectors and opens the map
    /// with E. Refreshed twice a second and only while the camera is inside the ship, like the other hall screens.
    /// </summary>
    public sealed class V2CourseScreen : MonoBehaviour, IV2Interactable
    {
        public const string ObjectName = "CourseScreen";

        /// <summary>Between the corridor (1.5 m) and the side wall of the compact hall (3.5 m).</summary>
        public static readonly Vector3 LocalPosition = new Vector3(2.45f, 1.6f, 0.06f);
        private const float Width = 1.5f, Height = 0.95f, MetresPerUnit = 0.0015f;

        private static readonly Color Ink = new Color(0.62f, 0.88f, 1f);
        private static readonly Color Warm = new Color(1f, 0.8f, 0.5f);

        private V2Root _root;
        private ExteriorCulling _culling;
        private Canvas _canvas;
        private Text _title, _list;
        private float _next;
        private readonly StringBuilder _sb = new StringBuilder();

        public string ListText => _list != null ? _list.text : string.Empty;

        public static V2CourseScreen Create(Transform ship, V2Root root, PrototypeAssets assets)
        {
            var go = new GameObject(ObjectName);
            go.transform.SetParent(ship, false);
            go.transform.localPosition = LocalPosition;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(Width + 0.08f, Height + 0.08f, 0.1f);
            var plate = PrototypeWorldBuilder.Decor("Frame", go.transform, assets.HullDark, Vector3.zero, new Vector3(Width + 0.08f, Height + 0.08f, 0.08f));

            var s = go.AddComponent<V2CourseScreen>();
            s._root = root;
            s._culling = ship.GetComponent<ExteriorCulling>();
            if (s._culling != null && s._culling.InteriorRendererCount > 0)
            {
                s._culling.AddInteriorOnly(new[] { plate.GetComponent<Renderer>() });
            }

            var size = new Vector2(Width, Height) / MetresPerUnit;
            var canvasGo = new GameObject("Screen");
            canvasGo.transform.SetParent(go.transform, false);
            s._canvas = canvasGo.AddComponent<Canvas>();
            s._canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)canvasGo.transform;
            rt.sizeDelta = size;
            rt.localPosition = new Vector3(0f, 0f, 0.05f);
            rt.localRotation = Quaternion.Euler(0f, 180f, 0f); // read from the hall, looking at the airlock
            rt.localScale = Vector3.one * MetresPerUnit;
            var back = new GameObject("Back").AddComponent<Image>();
            back.transform.SetParent(rt, false);
            back.rectTransform.sizeDelta = size;
            back.color = new Color(0.015f, 0.05f, 0.09f);
            back.raycastTarget = false;
            s._title = NewText(rt, "Title", new Vector2(0f, size.y * 0.36f), new Vector2(size.x - 80f, 90f), 62, Warm, TextAnchor.MiddleCenter);
            s._list = NewText(rt, "List", new Vector2(0f, -size.y * 0.1f), new Vector2(size.x - 120f, size.y * 0.7f), 46, Ink, TextAnchor.MiddleLeft);
            return s;
        }

        private static Text NewText(Transform parent, string name, Vector2 pos, Vector2 size, int fontSize, Color color, TextAnchor anchor)
        {
            UiTheme.Ensure();
            var t = new GameObject(name).AddComponent<Text>();
            t.transform.SetParent(parent, false);
            t.rectTransform.anchoredPosition = pos;
            t.rectTransform.sizeDelta = size;
            t.font = UiTheme.Regular != null ? UiTheme.Regular : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = fontSize;
            t.color = color;
            t.alignment = anchor;
            t.lineSpacing = 1.3f;
            t.supportRichText = true;
            t.raycastTarget = false;
            return t;
        }

        public bool CanInteract(V2Root root) => root != null && root.Game != null && root.PlayerInAir;

        public string Prompt(V2Root root) => V2Text.MapPrompt;

        public void Interact(V2Root root) => root.SetMapOpen(true);

        private void Update()
        {
            bool visible = _culling == null || _culling.InteriorRendererCount == 0 || _culling.CameraInside;
            if (_canvas.enabled != visible)
            {
                _canvas.enabled = visible;
                _next = 0f;
            }

            if (!visible || Time.unscaledTime < _next || _root == null || _root.Game == null)
            {
                return;
            }

            _next = Time.unscaledTime + 0.5f;
            _title.text = V2Text.MapTitle;
            _list.text = List(_root.Game);
        }

        private string List(V2Game g)
        {
            if (g.Sectors == null)
            {
                return V2Text.MapOldRun;
            }

            _sb.Clear();
            for (int s = 0; s < V2SectorMap.Count; s++)
            {
                if (s > 0)
                {
                    _sb.Append('\n');
                }

                string tail = g.IsSectorOpen(s) ? (int)(100 * g.SectorShare(s) + 1e-9) + "%" : V2Text.SectorClosed;
                string line = V2Text.SectorName(s) + "  ·  " + tail;
                _sb.Append(s == g.CurrentSector ? "<color=#FFCC80>» " + line + "</color>" : g.IsSectorOpen(s) ? line : "<color=#6C8296>" + line + "</color>");
            }

            return _sb.ToString();
        }
    }

    /// <summary>The course map window (three sectors, "Fly there") and the blackout of the flight. Rules: V2Root.Sectors.cs.</summary>
    public sealed class V2CourseMap : MonoBehaviour
    {
        private const float RefH = 1080f;
        private const float Width = 1380f, Height = 660f, Pad = 34f, Gap = 24f;

        private V2Root _root;
        private GUIStyle _title, _name, _text, _muted, _value, _button, _box, _flight;

        public void Setup(V2Root root) => _root = root;

        private void Styles()
        {
            if (_title != null)
            {
                return;
            }

            UiTheme.Ensure();
            var skin = GUI.skin;
            _title = UiTheme.Label(skin.label, 36, true);
            _name = UiTheme.Label(skin.label, 28, true);
            _text = UiTheme.Label(skin.label, 20);
            _text.wordWrap = true;
            _text.alignment = TextAnchor.UpperLeft;
            _muted = UiTheme.Label(skin.label, 19);
            _muted.wordWrap = true;
            _muted.normal.textColor = UiTheme.TextMuted;
            _value = UiTheme.Label(skin.label, 20, true);
            _value.alignment = TextAnchor.MiddleRight;
            _button = UiTheme.Button(skin.button, 22);
            _box = UiTheme.Box(skin.box);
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
            Fill(new Rect(0f, 0f, w, h), UiTheme.Dim);
            var r = new Rect((w - Width) * 0.5f, (h - Height) * 0.5f, Width, Height);
            GUI.Box(r, GUIContent.none, _box);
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
            Fill(r, here ? UiTheme.Orange : UiTheme.PanelBorder);
            Fill(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f), new Color(0.05f, 0.06f, 0.08f, 1f));
            float x = r.x + 22f, w = r.width - 44f;
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, open ? 1f : 0.55f);
            GUI.Label(new Rect(x, r.y + 18f, w, 40f), V2Text.SectorName(s), _name);
            GUI.Label(new Rect(x, r.y + 68f, w, 110f), V2Text.SectorAbout(s), _text);
            GUI.color = old;

            float y = r.y + 190f;
            GUI.Label(new Rect(x, y, w, 30f), V2Text.MapCleared, _muted);
            GUI.Label(new Rect(x, y, w, 30f), V2Text.Percent(g.SectorBurned(s), g.Sectors.Size[s]), _value);
            var bar = new Rect(x, y + 36f, w, 12f);
            Fill(bar, UiTheme.PanelBorder);
            Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01((float)g.SectorShare(s)), bar.height), UiTheme.Cyan);
            GUI.Label(new Rect(x, y + 56f, w, 30f), V2Text.N(g.SectorBurned(s)) + " / " + V2Text.N(g.Sectors.Size[s]), _muted);

            var foot = new Rect(x, r.yMax - 76f, w, 56f);
            if (here)
            {
                GUI.Label(foot, V2Text.MapHere, _value);
                return false;
            }

            if (!open)
            {
                GUI.Label(foot, V2Text.MapUnlock(s), _muted);
                return false;
            }

            return GUI.Button(foot, V2Text.MapFly, _button);
        }
    }
}
