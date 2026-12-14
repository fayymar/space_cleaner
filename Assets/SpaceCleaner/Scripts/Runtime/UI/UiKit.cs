using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M12: building blocks for the interactive uGUI screens (strategic map, technology tree) in the helmet-HUD design
    /// system: palette of <see cref="HudPalette"/>, thin chamfered frames, line icons, the Play font. Built from code.
    /// </summary>
    public static class UiKit
    {
        public static Font Regular => UiTheme.Regular != null ? UiTheme.Regular : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        public static Font Bold => UiTheme.Bold != null ? UiTheme.Bold : Regular;

        /// <summary>uGUI needs an EventSystem for clicks, drags and the wheel; one is made on first use.</summary>
        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null)
            {
                return;
            }

            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
            Object.DontDestroyOnLoad(go);
        }

        public static Canvas ScreenCanvas(string name, Transform parent, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            // Expand: never smaller than 1920×1080 — wide screens get more width (scaled by height, as before),
            // narrow ones (16:10, 4:3, 5:4) more height (scaled by width), so the full-screen panels always fit across.
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        public static RectTransform Rect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = aMin;
            r.anchorMax = aMax;
            r.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            return r;
        }

        public static RectTransform At(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
            => Rect(name, parent, anchor, anchor, pos, size, pivot ?? anchor);

        public static void Stretch(RectTransform r, float inset = 0f)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(inset, inset);
            r.offsetMax = new Vector2(-inset, -inset);
        }

        /// <summary>
        /// A centred child of a full-screen rect that is never wider than <see cref="AspectBand.MaxAspect"/> (21:9-ish):
        /// on 32:9 screens the panels stay together in the middle, as the helmet HUD does; the parent keeps the backdrop.
        /// </summary>
        public static RectTransform Band(RectTransform fullScreen)
        {
            var band = Rect("Band", fullScreen, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1920f, 0f));
            band.gameObject.AddComponent<AspectBand>();
            return band;
        }

        public static Image Fill(RectTransform r, Color c, bool raycast = false)
        {
            var img = r.gameObject.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = raycast;
            return img;
        }

        public static Text Label(RectTransform parent, string name, int size, Color color, TextAnchor anchor, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 sizeDelta, bool bold = false, bool wrap = false)
        {
            var r = Rect(name, parent, aMin, aMax, pos, sizeDelta, new Vector2(aMin.x == aMax.x ? aMin.x : 0.5f, aMin.y == aMax.y ? aMin.y : 0.5f));
            var t = r.gameObject.AddComponent<Text>();
            t.font = bold ? Bold : Regular;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = false;
            return t;
        }

        public static FrameGraphic Frame(RectTransform r, Color tone, float fill = 0.6f, float chamfer = 10f, float stroke = 1.4f)
        {
            var f = r.gameObject.AddComponent<FrameGraphic>();
            f.Tone = tone;
            f.FillAlpha = fill;
            f.Chamfer = chamfer;
            f.Stroke = stroke;
            f.GlowWidth = 5f;
            f.Glow = GameSettings.HudGlow;
            f.raycastTarget = false;
            return f;
        }

        public static VectorIcon Icon(RectTransform parent, string name, HudIcon icon, Vector2 anchor, Vector2 pos, float size, Color tone)
        {
            var r = At(name, parent, anchor, pos, new Vector2(size, size), new Vector2(0.5f, 0.5f));
            var i = r.gameObject.AddComponent<VectorIcon>();
            i.Icon = icon;
            i.Tone = tone;
            i.Stroke = size >= 30f ? 2.2f : 1.7f;
            i.GlowWidth = 4f;
            i.Glow = GameSettings.HudGlow;
            i.raycastTarget = false;
            return i;
        }

        /// <summary>A chamfered button with a label; colours follow the palette (orange = primary).</summary>
        public sealed class UiButton
        {
            public Button Button;
            public FrameGraphic Frame;
            public Text Text;
            public RectTransform Rect;

            public bool Interactable
            {
                get => Button.interactable;
                set
                {
                    Button.interactable = value;
                    Text.color = value ? HudPalette.OffWhite : HudPalette.WithAlpha(HudPalette.OffWhite, 0.35f);
                }
            }
        }

        public static UiButton Button(RectTransform parent, string name, string text, Vector2 anchor, Vector2 pos, Vector2 size, Color tone, System.Action onClick, int fontSize = 20)
        {
            var r = At(name, parent, anchor, pos, size);
            var frame = Frame(r, tone, 0.75f, 7f, 1.6f);
            frame.raycastTarget = true;
            var b = r.gameObject.AddComponent<Button>();
            b.targetGraphic = frame;
            var colors = b.colors;
            colors.normalColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
            colors.selectedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
            colors.fadeDuration = 0.08f;
            b.colors = colors;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null)
            {
                b.onClick.AddListener(() => onClick());
            }

            var t = Label(r, "Text", fontSize, HudPalette.OffWhite, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, bold: true);
            t.rectTransform.offsetMin = new Vector2(8f, 0f);
            t.rectTransform.offsetMax = new Vector2(-8f, 0f);
            t.text = text;
            return new UiButton { Button = b, Frame = frame, Text = t, Rect = r };
        }

        /// <summary>Loads a component icon (Resources/Icons/Components/&lt;id&gt;.png), cached; null when missing.</summary>
        public static Texture2D ComponentIcon(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            if (!IconCache.TryGetValue(id, out var tex))
            {
                tex = Resources.Load<Texture2D>("Icons/Components/" + id);
                IconCache[id] = tex;
            }

            return tex;
        }

        private static readonly Dictionary<string, Texture2D> IconCache = new Dictionary<string, Texture2D>();
    }

    /// <summary>
    /// M12: a set of straight line segments with the HUD glow (links of the technology tree). Segments are set as a
    /// list; the mesh is rebuilt only when <see cref="SetLines"/> changes them.
    /// </summary>
    public sealed class LinesGraphic : HudGraphic
    {
        public struct Segment
        {
            public Vector2 A;
            public Vector2 B;
            public Color Color;
            public float Width;
        }

        private readonly List<Segment> _segments = new List<Segment>();

        public void SetLines(List<Segment> segments)
        {
            _segments.Clear();
            _segments.AddRange(segments);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var s in _segments)
                {
                    if (pass == 0)
                    {
                        GlowLine(vh, s.A, s.B, s.Width, s.Color);
                    }
                    else
                    {
                        Line(vh, s.A, s.B, s.Width, Tint(s.Color));
                    }
                }
            }
        }
    }
}
