using UnityEngine;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The large screen of the upgrade station and the small gauge of the oxygen station (V2.4 hall). They repeat what the HUD
    /// already knows (credits, cleared share, fuel, suit oxygen); no new information or rules. Updated twice a second and only
    /// while the camera is inside the ship.
    /// </summary>
    public sealed class V24HallScreens : MonoBehaviour
    {
        private const float Refresh = 0.5f;

        private static readonly Color Ink = new Color(0.62f, 0.88f, 1f);
        private static readonly Color Warm = new Color(1f, 0.8f, 0.5f);

        private V2Root _root;
        private ExteriorCulling _culling;
        private Canvas _station, _oxygen;
        private Text _title, _values, _hint, _o2;
        private float _next;

        public string StationText => _values != null ? _values.text : string.Empty;

        public static V24HallScreens Create(Transform ship, V2Root root)
        {
            var hall = ship.Find(V24HallArt.RootName);
            if (hall == null)
            {
                return null;
            }

            var s = hall.gameObject.AddComponent<V24HallScreens>();
            s._root = root;
            s._culling = ship.GetComponent<ExteriorCulling>();
            s._station = NewCanvas("StationScreen", hall, new Vector3(0f, 2.15f, ShipLayout.CompactLength - 0.235f), Quaternion.identity, new Vector2(1200f, 500f), 0.0034f);
            var size = new Vector2(1200f, 500f);
            if (V24HallArt.StationScreen(out var centre, out var metres))
            {
                // STATION-01 A: the readout sits on the middle screen of the console
                size = new Vector2(1000f, 1000f * metres.y / metres.x);
                var rt = (RectTransform)s._station.transform;
                rt.sizeDelta = size;
                rt.localPosition = centre;
                rt.localScale = Vector3.one * (metres.x / size.x);
            }

            var back = new GameObject("Back").AddComponent<Image>();
            back.transform.SetParent(s._station.transform, false);
            back.rectTransform.sizeDelta = size;
            back.color = new Color(0.015f, 0.05f, 0.09f);
            back.raycastTarget = false;
            s._title = NewText(s._station.transform, "Title", new Vector2(0f, size.y * 0.37f), new Vector2(size.x - 60f, 80f), 54, Warm);
            s._values = NewText(s._station.transform, "Values", new Vector2(0f, 10f), new Vector2(size.x - 60f, 280f), 58, Ink);
            s._hint = NewText(s._station.transform, "Hint", new Vector2(0f, -size.y * 0.39f), new Vector2(size.x - 60f, 90f), 34, new Color(0.5f, 0.68f, 0.8f));
            s._oxygen = NewCanvas("OxygenGauge", hall, new Vector3(V24HallArt.OxygenX, 2.16f, 0.11f), Quaternion.Euler(0f, 180f, 0f), new Vector2(400f, 120f), 0.002f);
            s._o2 = NewText(s._oxygen.transform, "Value", Vector2.zero, new Vector2(400f, 120f), 76, Ink);
            return s;
        }

        private static Canvas NewCanvas(string name, Transform parent, Vector3 pos, Quaternion rot, Vector2 size, float scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.localPosition = pos;
            rt.localRotation = rot;
            rt.localScale = Vector3.one * scale;
            return c;
        }

        private static Text NewText(Transform parent, string name, Vector2 pos, Vector2 size, int fontSize, Color color)
        {
            UiTheme.Ensure();
            var t = new GameObject(name).AddComponent<Text>();
            t.transform.SetParent(parent, false);
            t.rectTransform.anchoredPosition = pos;
            t.rectTransform.sizeDelta = size;
            t.font = UiTheme.Regular != null ? UiTheme.Regular : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = fontSize;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.lineSpacing = 1.15f;
            t.raycastTarget = false;
            return t;
        }

        private void Update()
        {
            bool visible = _culling == null || _culling.InteriorRendererCount == 0 || _culling.CameraInside;
            if (_station.enabled != visible)
            {
                _station.enabled = visible;
                _oxygen.enabled = visible;
                _next = 0f;
            }

            if (!visible || Time.unscaledTime < _next || _root == null || _root.Game == null)
            {
                return;
            }

            _next = Time.unscaledTime + Refresh;
            var g = _root.Game;
            _title.text = V2Text.StationTitle;
            _hint.text = g.Endgame.State == Core.V2.V2EndState.Ready ? V2Text.TerminalReady : V2Text.StationHint;
            _values.text = V2Text.StationValues(g.Wallet.CreditsCents / 100, g.Ledger.BurnedOriginals, g.Ledger.OriginalCount, (int)(100 * g.Tank.ContentMilli / g.Tank.CapacityMilli));
            float o2 = _root.Oxygen != null ? (float)_root.Oxygen.Fraction : 1f;
            _o2.text = "O₂ " + Mathf.FloorToInt(o2 * 100f + 0.001f) + "%";
            _o2.color = o2 >= 0.999f ? Ink : Warm;
        }
    }
}
