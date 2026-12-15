using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M12: the scanner part of the helmet HUD.
    /// <list type="bullet">
    /// <item>bottom left: "[F] SCANNER Mk II" with its state (ready / scanning / recharge N s / N valuable signals) and a
    /// small segmented recharge bar;</item>
    /// <item>markers over valuable finds as the pulse front reaches them: category icon, the component name and the
    /// distance when the scanner generation allows; labels are limited (tracked find and components first), the rest
    /// are icons only; never markers for ordinary debris (those get contours from the highlighter);</item>
    /// <item>the tracked find (Mk VI) gets an arrow at the screen edge when it is off screen;</item>
    /// <item>a soft cyan ring from the centre when a pulse starts (not with reduced flashes).</item>
    /// </list>
    /// Pooled views, text changes only when a value changes; follows the HUD scale and opacity.
    /// </summary>
    public sealed class ScannerHud : MonoBehaviour
    {
        public static readonly Color Violet = new Color(0.62f, 0.45f, 1f, 1f);

        private const int Pool = 24;

        private sealed class MarkerView
        {
            public RectTransform Root;
            public VectorIcon Icon;
            public VectorIcon Ring;
            public Text Label;
            public Text Sub;
            public string LastLabel, LastSub;
        }

        private GameRoot _root;
        private RectTransform _layer;
        private CanvasGroup _layerGroup;
        private RectTransform _indicator;
        private Text _name, _state, _key;
        private SegmentedBarGauge _bar;
        private VectorIcon _icon;
        private FrameGraphic _frame;
        private readonly List<MarkerView> _views = new List<MarkerView>();
        private readonly List<int> _order = new List<int>();
        private RectTransform _edge;
        private VectorIcon _edgeIcon;
        private SegmentedArcGauge _flash;
        private string _lastState;
        private int _lastTier = -1;

        public int VisibleMarkers { get; private set; }
        public int VisibleLabels { get; private set; }

        public void Build(GameRoot root, RectTransform safe, RectTransform full, List<RectTransform> scaled)
        {
            _root = root;
            // M14.1 HUD layout: a compact indicator right next to the oxygen bar (bottom left), never over other elements
            // owner's mock-up: one compact line "[F] SCANNER Mk I · ready" right above the oxygen bar, no panel
            _indicator = UiKit.At("Scanner", safe, new Vector2(0f, 0f), new Vector2(48f, 104f), new Vector2(430f, 26f), new Vector2(0f, 0f));
            scaled.Add(_indicator);
            _frame = UiKit.Frame(_indicator, HudPalette.WithAlpha(HudPalette.EmissiveCyan, 0f), 0f, 4f, 0f);
            _frame.enabled = false; // no panel in the mock-up
            _key = UiKit.Label(_indicator, "K", 16, HudPalette.EmissiveCyan, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(34f, 22f), bold: true);
            _key.rectTransform.pivot = new Vector2(0f, 0.5f);
            _key.text = "[F]";
            _icon = UiKit.Icon(_indicator, "Icon", HudIcon.Scanner, new Vector2(0f, 0.5f), new Vector2(-200f, 0f), 1f, HudPalette.EmissiveCyan);
            _icon.enabled = false;
            _name = UiKit.Label(_indicator, "Name", 16, HudPalette.EmissiveCyan, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(36f, 0f), new Vector2(190f, 22f), bold: true);
            _name.rectTransform.pivot = new Vector2(0f, 0.5f);
            _state = UiKit.Label(_indicator, "State", 16, HudPalette.EmissiveCyan, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(214f, 0f), new Vector2(220f, 22f));
            _state.rectTransform.pivot = new Vector2(0f, 0.5f);
            var barRt = UiKit.At("Bar", _indicator, new Vector2(0f, 0f), new Vector2(36f, -2f), new Vector2(170f, 3f), new Vector2(0f, 0f));
            _bar = barRt.gameObject.AddComponent<SegmentedBarGauge>();
            _bar.Vertical = false;
            _bar.Segments = 12;
            _bar.Gap = 2f;
            _bar.Brackets = false;
            _bar.Fill = HudPalette.EmissiveCyan;
            _bar.raycastTarget = false;

            // markers (whole screen, own opacity group)
            _layer = UiKit.Rect("ScanMarkers", full, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiKit.Stretch(_layer);
            _layerGroup = _layer.gameObject.AddComponent<CanvasGroup>();
            _layerGroup.interactable = false;
            _layerGroup.blocksRaycasts = false;
            for (int i = 0; i < Pool; i++)
            {
                var r = UiKit.At("Marker" + i, _layer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30f, 30f), new Vector2(0.5f, 0.5f));
                var v = new MarkerView { Root = r };
                v.Ring = UiKit.Icon(r, "Ring", HudIcon.Diamond, new Vector2(0.5f, 0.5f), Vector2.zero, 30f, HudPalette.HazardYellow);
                v.Icon = UiKit.Icon(r, "Icon", HudIcon.Components, new Vector2(0.5f, 0.5f), new Vector2(0f, 26f), 16f, HudPalette.HazardYellow);
                v.Label = UiKit.Label(r, "Label", 16, HudPalette.OffWhite, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(22f, 8f), new Vector2(420f, 20f), bold: true);
                v.Label.rectTransform.pivot = new Vector2(0f, 0.5f);
                v.Sub = UiKit.Label(r, "Sub", 14, HudPalette.Neutral, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(22f, -11f), new Vector2(420f, 18f));
                v.Sub.rectTransform.pivot = new Vector2(0f, 0.5f);
                AddShadow(v.Label);
                AddShadow(v.Sub);
                r.gameObject.SetActive(false);
                _views.Add(v);
            }

            _edge = UiKit.At("TrackArrow", _layer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(34f, 34f), new Vector2(0.5f, 0.5f));
            _edgeIcon = _edge.gameObject.AddComponent<VectorIcon>();
            _edgeIcon.Icon = HudIcon.Arrow;
            _edgeIcon.Tone = HudPalette.HazardYellow;
            _edgeIcon.Stroke = 2.4f;
            _edgeIcon.raycastTarget = false;
            _edge.gameObject.SetActive(false);

            var flashRt = UiKit.At("Flash", _layer, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f), new Vector2(0.5f, 0.5f));
            _flash = flashRt.gameObject.AddComponent<SegmentedArcGauge>();
            _flash.SpanDegrees = 360f;
            _flash.Segments = 72;
            _flash.Thickness = 3f;
            _flash.Value = 1f;
            _flash.Fill = HudPalette.EmissiveCyan;
            _flash.raycastTarget = false;
            flashRt.gameObject.SetActive(false);
        }

        private static void AddShadow(Text t)
        {
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0.02f, 0.05f, 0.85f);
            sh.effectDistance = new Vector2(1.2f, -1.2f);
        }

        public static Color KindColor(ScanTargetKind k)
        {
            switch (k)
            {
                case ScanTargetKind.Experimental: return Violet;
                case ScanTargetKind.WreckComponent: return HudPalette.SafetyOrange;
                case ScanTargetKind.Story: return HudPalette.OffWhite;
                case ScanTargetKind.Hazard: return HudPalette.WarningRed;
                default: return HudPalette.HazardYellow;
            }
        }

        private static HudIcon KindIcon(ScanTargetKind k)
        {
            switch (k)
            {
                case ScanTargetKind.Story: return HudIcon.Data;
                case ScanTargetKind.Hazard: return HudIcon.Warning;
                case ScanTargetKind.WreckComponent: return HudIcon.Cutter;
                default: return HudIcon.Components;
            }
        }

        /// <summary>Called by the HUD every frame while it is visible.</summary>
        public void Tick(bool visible)
        {
            var s = _root != null ? _root.Session : null;
            var scanner = _root != null ? _root.Scanner : null;
            bool on = visible && s != null && scanner != null;
            _indicator.gameObject.SetActive(on);
            _layer.gameObject.SetActive(on);
            if (!on)
            {
                return;
            }

            _layerGroup.alpha = GameSettings.HudOpacity;
            UpdateIndicator(s, scanner);
            UpdateMarkers(s, scanner);
            UpdateFlash(scanner);
        }

        private void UpdateIndicator(GameSession s, ScannerController scanner)
        {
            if (_lastTier != s.ScannerTier)
            {
                _lastTier = s.ScannerTier;
                _name.text = UiText.ScannerName + "  " + UiText.Mk(s.ScannerTier);
            }

            string state;
            Color tone;
            int found = scanner.ValuableCount;
            if (scanner.Scanning)
            {
                state = UiText.ScannerScanning;
                tone = HudPalette.EmissiveCyan;
            }
            else if (found > 0)
            {
                state = UiText.ScannerFound(found) + (s.ScannerReady ? string.Empty : "  ·  " + Mathf.CeilToInt((float)s.ScannerCooldown) + (UiText.En ? " s" : " с"));
                tone = HudPalette.HazardYellow;
            }
            else if (!s.ScannerReady)
            {
                state = UiText.ScannerCharging((float)s.ScannerCooldown);
                tone = HudPalette.Neutral;
            }
            else
            {
                state = UiText.ScannerReady;
                tone = HudPalette.EmissiveCyan;
            }

            if (state != _lastState)
            {
                _lastState = state;
                _state.text = "· " + state;
            }

            _state.color = tone;
            float cd = s.ScannerCooldownSeconds;
            _bar.Value = cd > 0f ? 1f - Mathf.Clamp01((float)s.ScannerCooldown / cd) : 1f;
            _bar.Fill = s.ScannerReady ? HudPalette.EmissiveCyan : HudPalette.WithAlpha(HudPalette.EmissiveCyan, 0.55f);
            _frame.Tone = HudPalette.WithAlpha(s.ScannerReady ? HudPalette.EmissiveCyan : HudPalette.OffWhite, s.ScannerReady ? 0.55f : 0.25f);
            _icon.Tone = s.ScannerReady ? HudPalette.EmissiveCyan : HudPalette.Neutral;
        }

        private void UpdateMarkers(GameSession s, ScannerController scanner)
        {
            var cam = Camera.main;
            var markers = scanner.Markers;
            float now = Time.time;
            VisibleMarkers = VisibleLabels = 0;
            _edge.gameObject.SetActive(false);
            if (cam == null)
            {
                HideFrom(0);
                return;
            }

            // priority: tracked, then valuable by distance, then hazards
            _order.Clear();
            for (int i = 0; i < markers.Count; i++)
            {
                if (now >= markers[i].RevealAt)
                {
                    _order.Add(i);
                }
            }

            Vector3 eye = cam.transform.position;
            _order.Sort((a, b) =>
            {
                var ma = markers[a];
                var mb = markers[b];
                if (ma.Tracked != mb.Tracked)
                {
                    return ma.Tracked ? -1 : 1;
                }

                if (ma.Valuable != mb.Valuable)
                {
                    return ma.Valuable ? -1 : 1;
                }

                return (ma.Position - eye).sqrMagnitude.CompareTo((mb.Position - eye).sqrMagnitude);
            });

            int maxLabels = s.Research.Scanner != null ? s.Research.Scanner.MaxLabels : 6;
            var rect = _layer.rect;
            int used = 0;
            foreach (int index in _order)
            {
                if (used >= _views.Count)
                {
                    break;
                }

                var m = markers[index];
                if (!m.Tracked && (m.Position - eye).sqrMagnitude < 16f)
                {
                    continue; // within reach the crosshair prompt explains it: no marker on top of it
                }

                Vector3 sp = cam.WorldToScreenPoint(m.Position);
                bool front = sp.z > 0f;
                Vector2 local = new Vector2((sp.x / Screen.width - 0.5f) * rect.width, (sp.y / Screen.height - 0.5f) * rect.height);
                bool inside = front && Mathf.Abs(local.x) < rect.width * 0.5f - 20f && Mathf.Abs(local.y) < rect.height * 0.5f - 20f;
                if (!inside)
                {
                    if (m.Tracked)
                    {
                        ShowEdge(local, front, rect, KindColor(m.Kind));
                    }

                    continue;
                }

                var v = _views[used++];
                v.Root.gameObject.SetActive(true);
                v.Root.anchoredPosition = local;
                float age = now - m.RevealAt;
                float pop = Mathf.Clamp01(age / 0.25f);
                float fade = m.Tracked ? 1f : Mathf.Clamp01((m.ExpiresAt - now) / 1.5f);
                v.Root.localScale = Vector3.one * Mathf.Lerp(1.6f, 1f, pop);
                Color c = KindColor(m.Kind);
                v.Ring.Tone = HudPalette.WithAlpha(c, (m.Tracked ? 1f : 0.85f) * fade);
                v.Ring.Icon = m.Tracked ? HudIcon.Map : HudIcon.Diamond;
                v.Icon.Icon = KindIcon(m.Kind);
                v.Icon.Tone = HudPalette.WithAlpha(c, fade);
                bool label = VisibleLabels < maxLabels;
                v.Label.enabled = label;
                v.Sub.enabled = false;
                VisibleMarkers++;
                if (!label)
                {
                    continue;
                }

                VisibleLabels++;
                string title = Title(s, scanner, m);
                float dist = Vector3.Distance(eye, m.Position);
                string sub = m.Kind == ScanTargetKind.Hazard ? null
                    : s.ScannerShowsDistance ? UiText.Metres(dist) + (m.Tracked ? "  ·  " + UiText.MarkerTracked : string.Empty)
                    : null;
                string how = scanner.MarkerHow(m);
                if (how != null)
                {
                    sub = sub != null ? sub + "  ·  " + how : how;
                }

                if (title != v.LastLabel)
                {
                    v.LastLabel = title;
                    v.Label.text = title;
                }

                v.Label.color = HudPalette.WithAlpha(m.Kind == ScanTargetKind.Hazard ? HudPalette.WarningRed : HudPalette.OffWhite, fade);
                if (sub != null)
                {
                    v.Sub.enabled = true;
                    if (sub != v.LastSub)
                    {
                        v.LastSub = sub;
                        v.Sub.text = sub;
                    }

                    v.Sub.color = HudPalette.WithAlpha(c, 0.9f * fade);
                }
            }

            HideFrom(used);
        }

        private static string Title(GameSession s, ScannerController scanner, ScanMarker m)
        {
            switch (m.Kind)
            {
                case ScanTargetKind.Story: return UiText.MarkerBlackBox;
                case ScanTargetKind.Hazard: return UiText.MarkerHazardStream;
                case ScanTargetKind.WreckComponent:
                {
                    string what = scanner.MarkerTitle(m.Source);
                    return s.ScannerIdentifies ? what : UiText.MarkerInsideWreck(UiText.MarkerComponentSignal);
                }

                default: return scanner.MarkerTitle(m.Source);
            }
        }

        private void HideFrom(int used)
        {
            for (int i = used; i < _views.Count; i++)
            {
                if (_views[i].Root.gameObject.activeSelf)
                {
                    _views[i].Root.gameObject.SetActive(false);
                }
            }
        }

        private void ShowEdge(Vector2 local, bool front, Rect rect, Color c)
        {
            if (!front)
            {
                local = -local; // behind: point the other way
            }

            if (local.sqrMagnitude < 1f)
            {
                local = Vector2.down;
            }

            Vector2 dir = local.normalized;
            float hx = rect.width * 0.5f - 60f, hy = rect.height * 0.5f - 60f;
            float k = Mathf.Min(hx / Mathf.Max(0.001f, Mathf.Abs(dir.x)), hy / Mathf.Max(0.001f, Mathf.Abs(dir.y)));
            _edge.gameObject.SetActive(true);
            _edge.anchoredPosition = dir * k;
            _edge.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
            _edgeIcon.Tone = c;
        }

        private void UpdateFlash(ScannerController scanner)
        {
            float t = scanner.SincePulse;
            bool show = !GameSettings.ReducedFlashes && GameSettings.ScanEffectIntensity > 0.01f && t >= 0f && t < 0.7f;
            if (_flash.gameObject.activeSelf != show)
            {
                _flash.gameObject.SetActive(show);
            }

            if (!show)
            {
                return;
            }

            float k = t / 0.7f;
            _flash.Radius = Mathf.Lerp(60f, 900f, Mathf.Sqrt(k));
            ((RectTransform)_flash.transform).anchoredPosition = new Vector2(0f, -_flash.Radius); // the arc's centre sits one radius above its pivot
            _flash.Thickness = Mathf.Lerp(4f, 1.5f, k);
            _flash.Fill = HudPalette.WithAlpha(HudPalette.EmissiveCyan, (1f - k) * 0.35f * GameSettings.ScanEffectIntensity);
        }
    }
}
