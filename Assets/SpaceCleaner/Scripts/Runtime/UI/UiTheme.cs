using System.Collections.Generic;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art pass A8: the Space Cleaner UI design system for the immediate-mode HUD.
    /// One palette, one typeface (Play, SIL OFL - Art/Fonts), 9-slice panels and buttons with hover/pressed
    /// states, glossy rounded progress bars, icon glyphs and a reticle. Textures are generated in code once
    /// (no image assets to keep in sync) and are resolution independent thanks to 9-slicing.
    /// Purely visual: every screen keeps its layout logic and behaviour.
    /// </summary>
    public static class UiTheme
    {
        // ---- palette (approved art palette, tuned for dark translucent panels)
        public static readonly Color Text = new Color(0.91f, 0.9f, 0.87f);
        public static readonly Color TextMuted = new Color(0.62f, 0.66f, 0.71f);
        public static readonly Color Orange = new Color(0.957f, 0.467f, 0.129f);
        public static readonly Color Cyan = new Color(0.22f, 0.867f, 0.922f);
        public static readonly Color Yellow = new Color(0.957f, 0.741f, 0.216f);
        public static readonly Color Red = new Color(0.906f, 0.302f, 0.302f);
        /// <summary>Art Bible palette #FFBA63: process amber, the active element of holograms.</summary>
        public static readonly Color Amber = new Color(1f, 0.729f, 0.388f);
        public static readonly Color Green = new Color(0.45f, 0.86f, 0.5f);
        public static readonly Color PanelFill = new Color(0.065f, 0.075f, 0.095f, 0.86f);
        public static readonly Color PanelBorder = new Color(0.27f, 0.3f, 0.35f, 1f);
        public static readonly Color Dim = new Color(0.01f, 0.015f, 0.03f, 0.72f);

        public static Font Regular { get; private set; }
        public static Font Bold { get; private set; }
        public static Texture2D Panel { get; private set; }
        public static Texture2D PanelHeader { get; private set; }
        public static Texture2D ButtonNormal { get; private set; }
        public static Texture2D ButtonHover { get; private set; }
        public static Texture2D ButtonActive { get; private set; }
        public static Texture2D Slot { get; private set; }
        public static Texture2D SlotSelected { get; private set; }
        public static Texture2D BarTrack { get; private set; }
        public static Texture2D BarFill { get; private set; }
        public static Texture2D BarGloss { get; private set; }
        public static Texture2D Reticle { get; private set; }
        public static Texture2D ReticleActive { get; private set; }
        public static Texture2D Knob { get; private set; }
        public static Texture2D Check { get; private set; }
        public static Texture2D ToggleOff { get; private set; }
        public static Texture2D ToggleOn { get; private set; }
        public static Texture2D Gradient { get; private set; }
        public static Texture2D IconOxygen { get; private set; }
        public static Texture2D IconCargo { get; private set; }
        public static Texture2D IconCredits { get; private set; }
        public static Texture2D IconFuel { get; private set; }
        public static Texture2D IconRadiation { get; private set; }

        public static readonly RectOffset NineSlice = new RectOffset(14, 14, 14, 14);

        private static bool _built;

        public static void Ensure()
        {
            if (_built)
            {
                return;
            }

            _built = true;
            var art = ArtLibrary.Active;
            Regular = art != null ? art.UiFont : null;
            Bold = art != null && art.UiFontBold != null ? art.UiFontBold : Regular;
            Panel = RoundRect(48, 12, PanelFill, PanelBorder, 1.5f, 0.06f);
            PanelHeader = RoundRect(48, 12, new Color(0.1f, 0.11f, 0.14f, 0.95f), Orange * new Color(1, 1, 1, 0.9f), 2f, 0.1f);
            ButtonNormal = RoundRect(48, 10, new Color(0.13f, 0.145f, 0.175f, 0.95f), new Color(0.32f, 0.35f, 0.41f), 1.5f, 0.12f);
            ButtonHover = RoundRect(48, 10, new Color(0.17f, 0.19f, 0.23f, 0.98f), Orange, 2f, 0.14f);
            ButtonActive = RoundRect(48, 10, Orange, new Color(1f, 0.7f, 0.45f), 2f, 0.2f);
            Slot = RoundRect(48, 8, new Color(0.05f, 0.06f, 0.075f, 0.78f), new Color(0.3f, 0.33f, 0.38f, 0.9f), 1.5f, 0.08f);
            SlotSelected = RoundRect(48, 8, new Color(0.2f, 0.12f, 0.06f, 0.92f), Orange, 3f, 0.15f);
            BarTrack = RoundRect(32, 7, new Color(0.02f, 0.025f, 0.035f, 0.85f), new Color(0.25f, 0.28f, 0.32f, 0.9f), 1f, 0f);
            BarFill = RoundRect(32, 6, Color.white, Color.white, 0f, 0f);
            BarGloss = VerticalGloss(32);
            Reticle = Ring(64, 0.62f, 0.07f, true);
            ReticleActive = Ring(64, 0.7f, 0.1f, false);
            Knob = Disc(32, Color.white, Orange);
            Check = RoundRect(32, 6, Orange, Color.white, 0f, 0.2f);
            ToggleOff = ToggleTex(false);
            ToggleOn = ToggleTex(true);
            ToggleHover = ToggleHoverTex();
            // M16 PDA hologram: dark translucent glass, cyan edge (reference pack 07_pda_hud)
            HoloPanel = RoundRect(48, 12, new Color(0.02f, 0.07f, 0.1f, 0.84f), new Color(Cyan.r, Cyan.g, Cyan.b, 0.85f), 1.5f, 0.08f);
            HoloTab = RoundRect(48, 8, new Color(0.03f, 0.12f, 0.16f, 0.82f), new Color(Cyan.r, Cyan.g, Cyan.b, 0.45f), 1.5f, 0.1f);
            HoloTabHover = RoundRect(48, 8, new Color(0.05f, 0.2f, 0.25f, 0.9f), Cyan, 2f, 0.12f);
            // Art V1 wave B (approved board 13): chamfered hologram glass with a soft outer glow, amber active state
            HoloFrame = Chamfer(64, 14f, new Color(0.015f, 0.075f, 0.105f, 0.80f), new Color(Cyan.r, Cyan.g, Cyan.b, 0.95f), 2f, 0.55f);
            HoloInset = Chamfer(64, 10f, new Color(0.02f, 0.1f, 0.13f, 0.55f), new Color(Cyan.r, Cyan.g, Cyan.b, 0.35f), 1.5f, 0f);
            HoloTabIdle = Chamfer(64, 10f, new Color(0.02f, 0.11f, 0.15f, 0.72f), new Color(Cyan.r, Cyan.g, Cyan.b, 0.45f), 1.5f, 0f);
            HoloTabHot = Chamfer(64, 10f, new Color(0.04f, 0.19f, 0.24f, 0.85f), Cyan, 2f, 0.35f);
            HoloTabActive = Chamfer(64, 10f, new Color(0.36f, 0.17f, 0.04f, 0.62f), new Color(1f, 0.62f, 0.2f, 1f), 2f, 0.6f);
            HoloAction = Chamfer(64, 10f, new Color(0.62f, 0.28f, 0.06f, 0.85f), new Color(1f, 0.74f, 0.4f, 1f), 2.5f, 0.8f);
            HoloPressed = Chamfer(64, 10f, new Color(1f, 0.6f, 0.24f, 0.96f), new Color(1f, 0.85f, 0.62f, 1f), 2f, 0.2f);
            HoloOff = Chamfer(64, 10f, new Color(0.09f, 0.1f, 0.12f, 0.6f), new Color(0.4f, 0.44f, 0.49f, 0.5f), 1.5f, 0f);
            HoloMenu = Chamfer(64, 14f, new Color(0.012f, 0.05f, 0.07f, 0.9f), new Color(Cyan.r, Cyan.g, Cyan.b, 0.85f), 2f, 0.45f);
            HoloScanlines = Scanlines();
            HoloBeam = Beam(64);
            Gradient = VerticalFade(64);
            IconOxygen = Icon(IconKind.Oxygen);
            IconCargo = Icon(IconKind.Cargo);
            IconCredits = Icon(IconKind.Credits);
            IconFuel = Icon(IconKind.Fuel);
            IconRadiation = Icon(IconKind.Radiation);
        }

        /// <summary>Applies the theme to a label style (font, colour).</summary>
        public static GUIStyle Label(GUIStyle baseStyle, int size, bool bold = false)
        {
            Ensure();
            var s = new GUIStyle(baseStyle) { fontSize = size, wordWrap = true, richText = true };
            var f = bold ? Bold : Regular;
            if (f != null)
            {
                s.font = f;
                s.fontStyle = FontStyle.Normal;
            }
            else if (bold)
            {
                s.fontStyle = FontStyle.Bold;
            }

            s.normal.textColor = Text;
            return s;
        }

        public static GUIStyle Box(GUIStyle baseStyle)
        {
            Ensure();
            var s = new GUIStyle(baseStyle);
            // Art V1 wave B (board 14): every window and card is hologram glass (chamfered, cyan edge, soft glow drawn in
            // the overflow margin so the logical rect and every layout stay exactly where they were)
            s.normal.background = HoloMenu;
            s.border = HoloSlice;
            s.overflow = new RectOffset((int)HoloGlow, (int)HoloGlow, (int)HoloGlow, (int)HoloGlow);
            s.padding = new RectOffset(baseStyle.padding.left, baseStyle.padding.right, baseStyle.padding.top, baseStyle.padding.bottom);
            return s;
        }

        public static GUIStyle Button(GUIStyle baseStyle, int size)
        {
            Ensure();
            var s = new GUIStyle(baseStyle) { fontSize = size, alignment = TextAnchor.MiddleCenter, richText = true };
            if (Bold != null)
            {
                s.font = Bold;
            }

            // Art V1 wave B (board 14): hologram plates. Idle: cyan outline on dark glass; hover/focus: bright cyan;
            // pressed and selected (tabs, toggles): amber. Text stays light on every state (no dark-on-orange fill any
            // more). The glow lives in the overflow margin, so button rects and layouts are unchanged.
            s.border = HoloSlice;
            s.overflow = new RectOffset((int)HoloGlow, (int)HoloGlow, (int)HoloGlow, (int)HoloGlow);
            s.padding = new RectOffset(10, 10, 4, 4);
            s.margin = new RectOffset(4, 4, 3, 3);
            s.normal.background = HoloTabIdle;
            s.hover.background = HoloTabHot;
            s.focused.background = HoloTabHot;
            s.active.background = HoloTabActive;
            s.onNormal.background = HoloTabActive;
            s.onHover.background = HoloTabActive;
            // M15.1: tab/selector buttons are GUILayout.Toggle; without these the "on" + pressed/focused states
            // fell back to the default Unity skin art for a frame.
            s.onActive.background = HoloTabActive;
            s.onFocused.background = HoloTabActive;
            var light = new Color(0.86f, 0.97f, 1f);
            s.normal.textColor = light;
            s.hover.textColor = Color.white;
            s.focused.textColor = Color.white;
            s.active.textColor = Color.white;
            s.onNormal.textColor = Color.white;
            s.onHover.textColor = Color.white;
            s.onActive.textColor = Color.white;
            s.onFocused.textColor = Color.white;
            return s;
        }

        /// <summary>Art V1 wave B: menu window glass (a little denser than the PDA hologram for long reading).</summary>
        public static Texture2D HoloMenu { get; private set; }

        public static GUIStyle Toggle(GUIStyle baseStyle, int size)
        {
            Ensure();
            var s = new GUIStyle(baseStyle) { fontSize = size };
            if (Regular != null)
            {
                s.font = Regular;
            }

            s.normal.textColor = Text;
            s.onNormal.textColor = Text;
            s.hover.textColor = Color.white;
            s.onHover.textColor = Color.white;
            s.active.textColor = Color.white;
            s.onActive.textColor = Color.white;
            s.focused.textColor = Color.white;
            s.onFocused.textColor = Color.white;
            // M15.1: the style draws text only. The box used to be a 9-sliced strip (border 38/1/15/15 on a
            // 40x32 texture): in a 40 px row its two middle rows stretched, so the box grew taller than wide and
            // the check mark smeared into a thin "√". The base skin's focused/onFocused states also kept Unity's
            // default checkbox art. The square box is now drawn separately by DrawCheckBox at a fixed size.
            s.normal.background = null;
            s.hover.background = null;
            s.active.background = null;
            s.focused.background = null;
            s.onNormal.background = null;
            s.onHover.background = null;
            s.onActive.background = null;
            s.onFocused.background = null;
            s.border = new RectOffset(0, 0, 0, 0);
            s.overflow = new RectOffset(0, 0, 0, 0);
            s.padding = new RectOffset(CheckBoxSize + 16, 0, 0, 0);
            s.fixedHeight = 0;
            s.alignment = TextAnchor.MiddleLeft;
            s.imagePosition = ImagePosition.TextOnly;
            return s;
        }

        /// <summary>Box side in GUI pixels (square, never stretched).</summary>
        public const int CheckBoxSize = 26;

        /// <summary>Square check box at the left of a toggle row; hover gets an orange outline and a faint row tint.</summary>
        public static void DrawCheckBox(Rect row, bool on, bool hover)
        {
            Ensure();
            if (hover)
            {
                GUI.DrawTexture(new Rect(row.x - 4, row.y + 2, row.width + 8, row.height - 4), BarFill, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, 0.05f), 0f, 6f);
            }

            var box = new Rect(row.x + 4, row.y + Mathf.Round((row.height - CheckBoxSize) * 0.5f), CheckBoxSize, CheckBoxSize);
            GUI.DrawTexture(box, on ? ToggleOn : ToggleOff, ScaleMode.StretchToFill, true);
            if (hover && !on)
            {
                GUI.DrawTexture(box, ToggleHover, ScaleMode.StretchToFill, true);
            }
        }

        public static Texture2D ToggleHover { get; private set; }
        public static Texture2D HoloPanel { get; private set; }
        public static Texture2D HoloTab { get; private set; }
        public static Texture2D HoloTabHover { get; private set; }

        // Art V1 wave B: holographic PDA (board 13)
        public static Texture2D HoloFrame { get; private set; }
        public static Texture2D HoloInset { get; private set; }
        public static Texture2D HoloTabIdle { get; private set; }
        public static Texture2D HoloTabHot { get; private set; }
        public static Texture2D HoloTabActive { get; private set; }
        /// <summary>The main action under the mouse, any button held down, a button that cannot be used now.</summary>
        public static Texture2D HoloAction { get; private set; }
        public static Texture2D HoloPressed { get; private set; }
        public static Texture2D HoloOff { get; private set; }
        public static Texture2D HoloScanlines { get; private set; }
        public static Texture2D HoloBeam { get; private set; }

        /// <summary>9-slice border of the chamfered hologram textures (cut + glow margin).</summary>
        public static readonly RectOffset HoloSlice = new RectOffset(22, 22, 22, 22);

        /// <summary>Glow margin baked around the chamfered textures (drawn outside the logical rect).</summary>
        public const float HoloGlow = 6f;

        private static readonly Dictionary<string, Texture2D> UiIcons = new Dictionary<string, Texture2D>();

        /// <summary>White line icon from Resources/UI/Icons (tinted when drawn); null when missing (text only).</summary>
        public static Texture2D UiIcon(string name)
        {
            if (!UiIcons.TryGetValue(name, out var t))
            {
                t = Resources.Load<Texture2D>("UI/Icons/" + name);
                UiIcons[name] = t;
            }

            return t;
        }

        /// <summary>Draws a 9-sliced hologram texture so its baked glow falls outside <paramref name="r"/>.</summary>
        public static void DrawHolo(Rect r, Texture2D tex, Color tint)
        {
            Ensure();
            if (Event.current.type != EventType.Repaint || tex == null)
            {
                return;
            }

            if (!HoloStyles.TryGetValue(tex, out var style))
            {
                style = new GUIStyle { border = HoloSlice };
                style.normal.background = tex;
                HoloStyles[tex] = style;
            }

            var outer = new Rect(r.x - HoloGlow, r.y - HoloGlow, r.width + 2 * HoloGlow, r.height + 2 * HoloGlow);
            var prev = GUI.color;
            GUI.color = prev * tint;
            style.Draw(outer, false, false, false, false);
            GUI.color = prev;
        }

        private static readonly Dictionary<Texture2D, GUIStyle> HoloStyles = new Dictionary<Texture2D, GUIStyle>();

        /// <summary>Faint horizontal scanlines over a rect (tiled every 4 GUI pixels).</summary>
        public static void DrawScanlines(Rect r, float alpha)
        {
            Ensure();
            var c = GUI.color;
            GUI.color = new Color(c.r, c.g, c.b, c.a * alpha);
            GUI.DrawTextureWithTexCoords(r, HoloScanlines, new Rect(0f, 0f, 1f, r.height / 4f), true);
            GUI.color = c;
        }

        /// <summary>Themes the shared skin parts drawn by GUILayout without explicit styles (sliders, scrollbars).</summary>
        public static void ThemeSkin(GUISkin skin)
        {
            Ensure();
            skin.horizontalSlider.normal.background = BarTrack;
            skin.horizontalSlider.border = new RectOffset(8, 8, 8, 8);
            skin.horizontalSlider.fixedHeight = 14;
            skin.horizontalSliderThumb.normal.background = Knob;
            skin.horizontalSliderThumb.hover.background = Knob;
            skin.horizontalSliderThumb.active.background = Knob;
            skin.horizontalSliderThumb.fixedWidth = 24;
            skin.horizontalSliderThumb.fixedHeight = 24;
            skin.horizontalSliderThumb.margin = new RectOffset(0, 0, -5, 0);
            skin.verticalScrollbar.normal.background = BarTrack;
            skin.verticalScrollbar.border = new RectOffset(6, 6, 6, 6);
            skin.verticalScrollbar.fixedWidth = 12;
            skin.verticalScrollbarThumb.normal.background = ButtonHover;
            skin.verticalScrollbarThumb.border = new RectOffset(6, 6, 6, 6);
            skin.verticalScrollbarThumb.fixedWidth = 12;
            if (Regular != null)
            {
                skin.font = Regular;
            }
        }

        /// <summary>Rounded progress bar with track, gradient fill, gloss, end cap and an optional icon.</summary>
        public static void Bar(Rect r, float fraction, Color color, Texture2D icon = null)
        {
            Ensure();
            var c = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, BarTrack, ScaleMode.StretchToFill, true, 0f, Color.white * c, Vector4.one * 0f, new Vector4(7, 7, 7, 7));
            float f = Mathf.Clamp01(fraction);
            if (f > 0.001f)
            {
                var fill = new Rect(r.x + 2, r.y + 2, Mathf.Max(10f, (r.width - 4) * f), r.height - 4);
                // darker fill keeps the white label readable on bright colours (cyan oxygen)
                var fc = new Color(color.r * 0.62f, color.g * 0.62f, color.b * 0.62f, c.a);
                GUI.DrawTexture(fill, BarFill, ScaleMode.StretchToFill, true, 0f, fc, 0f, 6f);
                GUI.DrawTexture(new Rect(fill.xMax - 4, fill.y, 4, fill.height), BarFill, ScaleMode.StretchToFill, true, 0f, color * new Color(1, 1, 1, c.a), 0f, 2f);
                GUI.DrawTexture(fill, BarGloss, ScaleMode.StretchToFill, true, 0f, new Color(1, 1, 1, 0.35f * c.a), 0f, 6f);
            }

            // tick marks every 10 % for a "gauge" read
            for (int i = 1; i < 10; i++)
            {
                float x = r.x + r.width * i / 10f;
                GUI.DrawTexture(new Rect(x, r.y + r.height - 6, 1, 4), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0, 0, 0, 0.45f * c.a), 0f, 0f);
            }

            if (icon != null)
            {
                GUI.DrawTexture(new Rect(r.x - r.height - 6, r.y, r.height, r.height), icon, ScaleMode.ScaleToFit, true, 0f, color * new Color(1, 1, 1, c.a), 0f, 0f);
            }
        }

        // ---------------------------------------------------------------- texture generation

        private static Texture2D New(int w, int h)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
        }

        /// <summary>Rounded rectangle with anti-aliased border and a subtle top-to-bottom sheen.</summary>
        private static Texture2D RoundRect(int size, float radius, Color fill, Color border, float borderWidth, float sheen)
        {
            var t = New(size, size);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = RoundRectDistance(x + 0.5f, y + 0.5f, size, size, radius);
                    float inside = Mathf.Clamp01(0.5f - d);
                    float edge = borderWidth > 0f ? Mathf.Clamp01(1f - Mathf.Abs(d + borderWidth * 0.5f) / (borderWidth * 0.5f + 0.5f)) : 0f;
                    float sh = 1f + sheen * (y / (float)size - 0.5f);
                    var c = new Color(fill.r * sh, fill.g * sh, fill.b * sh, fill.a);
                    c = Color.Lerp(c, border, edge * border.a);
                    c.a = Mathf.Max(c.a * inside, edge * border.a * inside);
                    px[y * size + x] = c;
                }
            }

            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }

        /// <summary>
        /// Chamfered (cut-corner) hologram plate: translucent fill with a faint top sheen, a crisp edge line, a thin
        /// inner echo line and an outer glow baked into a <see cref="HoloGlow"/>-wide transparent margin.
        /// </summary>
        private static Texture2D Chamfer(int size, float cut, Color fill, Color edge, float edgeWidth, float glow)
        {
            var t = New(size, size);
            var px = new Color[size * size];
            float m = HoloGlow;
            float hx = size * 0.5f - m, hy = size * 0.5f - m;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - size * 0.5f) - hx;
                    float qy = Mathf.Abs(y + 0.5f - size * 0.5f) - hy;
                    float d = Mathf.Max(Mathf.Max(qx, qy), (qx + qy + cut) * 0.70710678f); // < 0 inside
                    float inside = Mathf.Clamp01(0.5f - d);
                    float line = Mathf.Clamp01(1f - Mathf.Abs(d + edgeWidth * 0.5f) / (edgeWidth * 0.5f + 0.5f));
                    float echo = Mathf.Clamp01(1f - Mathf.Abs(d + 5f) / 0.9f) * 0.35f;
                    float halo = d > 0f ? glow * Mathf.Exp(-d / 2.2f) : 0f;
                    float sh = 1f + 0.35f * (y / (float)size - 0.5f);
                    var c = new Color(fill.r * sh, fill.g * sh, fill.b * sh, fill.a * inside);
                    float l = Mathf.Max(line, echo) * edge.a;
                    c = new Color(Mathf.Lerp(c.r, edge.r, l), Mathf.Lerp(c.g, edge.g, l), Mathf.Lerp(c.b, edge.b, l), Mathf.Max(c.a, l * inside));
                    if (halo > c.a)
                    {
                        c = new Color(edge.r, edge.g, edge.b, Mathf.Max(c.a, halo * 0.6f));
                    }

                    px[y * size + x] = c;
                }
            }

            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }

        /// <summary>1×4 tile: one bright line, three clear (wraps vertically).</summary>
        private static Texture2D Scanlines()
        {
            var t = New(1, 4);
            t.wrapMode = TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Point;
            t.SetPixels(new[] { new Color(0.6f, 1f, 1f, 1f), new Color(1f, 1f, 1f, 0f), new Color(1f, 1f, 1f, 0f), new Color(1f, 1f, 1f, 0f) });
            t.Apply(false, true);
            return t;
        }

        /// <summary>
        /// Projection beam (v = 0 at the wrist emitter, bottom centre; v = 1 at the panel edge): a soft symmetric fan
        /// that widens from a narrow source to the full width, brightest at the source, cyan-white.
        /// </summary>
        private static Texture2D Beam(int n)
        {
            var t = New(n, n);
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            {
                float v = (y + 0.5f) / n; // texture rows go bottom → top
                float left = Mathf.Lerp(0.45f, 0f, v);
                float right = Mathf.Lerp(0.55f, 1f, v);
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n;
                    float w = right - left;
                    float k = (u - left) / Mathf.Max(0.001f, w); // 0..1 across the fan
                    float across = k < 0f || k > 1f ? 0f : Mathf.Sin(k * Mathf.PI);
                    float a = Mathf.Pow(across, 0.7f) * Mathf.Lerp(0.55f, 0.12f, v);
                    px[y * n + x] = new Color(0.55f, 0.95f, 1f, a);
                }
            }

            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }

        private static float RoundRectDistance(float x, float y, float w, float h, float r)
        {
            float qx = Mathf.Abs(x - w * 0.5f) - (w * 0.5f - r);
            float qy = Mathf.Abs(y - h * 0.5f) - (h * 0.5f - r);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        /// <summary>
        /// Square check box, 64 px (drawn at 26 px, so it stays crisp at large UI scales). On: orange fill with a
        /// dark anti-aliased check mark made of two capsule strokes; off: dark fill with a grey outline.
        /// </summary>
        private static Texture2D ToggleTex(bool on)
        {
            const int n = 64;
            var t = New(n, n);
            var px = new Color[n * n];
            var ink = new Color(0.08f, 0.06f, 0.04f);
            // texture row 0 is the bottom: points are (u right, v up) in 0..1
            var p0 = new Vector2(0.24f, 0.52f);
            var p1 = new Vector2(0.42f, 0.30f);
            var p2 = new Vector2(0.77f, 0.72f);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = RoundRectDistance(x + 0.5f, y + 0.5f, n, n, 13f);
                    float inside = Mathf.Clamp01(0.5f - d);
                    float edge = Mathf.Clamp01(1f - Mathf.Abs(d + 2f) / 2.5f);
                    var c = on ? Orange : new Color(0.06f, 0.07f, 0.09f, 0.95f);
                    c = Color.Lerp(c, on ? new Color(1f, 0.75f, 0.5f) : PanelBorder, edge);
                    if (on)
                    {
                        var p = new Vector2((x + 0.5f) / n, (y + 0.5f) / n);
                        float s = Mathf.Min(SegmentDistance(p, p0, p1), SegmentDistance(p, p1, p2)) * n;
                        float mark = Mathf.Clamp01(4.6f - s);
                        c = Color.Lerp(c, ink, mark);
                    }

                    c.a *= inside;
                    px[y * n + x] = c;
                }
            }

            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }

        /// <summary>Orange outline only, laid over an empty box while hovered.</summary>
        private static Texture2D ToggleHoverTex()
        {
            const int n = 64;
            var t = New(n, n);
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = RoundRectDistance(x + 0.5f, y + 0.5f, n, n, 13f);
                    float edge = Mathf.Clamp01(1f - Mathf.Abs(d + 2.5f) / 3f);
                    px[y * n + x] = new Color(Orange.r, Orange.g, Orange.b, edge);
                }
            }

            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - a - ab * h).magnitude;
        }

        private static Texture2D VerticalGloss(int size)
        {
            var t = New(4, size);
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)(size - 1);
                float a = v > 0.55f ? Mathf.SmoothStep(0f, 1f, (v - 0.55f) / 0.45f) * 0.8f : 0f;
                for (int x = 0; x < 4; x++)
                {
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            }

            t.Apply(false, true);
            return t;
        }

        private static Texture2D VerticalFade(int size)
        {
            var t = New(4, size);
            for (int y = 0; y < size; y++)
            {
                // GUI draws texture row 0 at the BOTTOM of the rect: opaque bottom, transparent top.
                float v = 1f - y / (float)(size - 1);
                for (int x = 0; x < 4; x++)
                {
                    t.SetPixel(x, y, new Color(1, 1, 1, v));
                }
            }

            t.Apply(false, true);
            return t;
        }

        private static Texture2D Ring(int size, float radius, float width, bool ticks)
        {
            var t = New(size, size);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(r - radius) / width);
                    float a = Mathf.Atan2(v, u);
                    if (ticks)
                    {
                        // four short gaps (N/E/S/W) make it read as a reticle, centre dot
                        float gap = Mathf.Abs(Mathf.Sin(a * 2f));
                        ring *= Mathf.SmoothStep(0.1f, 0.35f, gap);
                        ring = Mathf.Max(ring, Mathf.Clamp01(1f - r / 0.12f));
                    }

                    t.SetPixel(x, y, new Color(1, 1, 1, ring));
                }
            }

            t.Apply(false, true);
            return t;
        }

        private static Texture2D Disc(int size, Color fill, Color border)
        {
            var t = New(size, size);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Clamp01((1f - r) * size * 0.5f);
                    var c = Color.Lerp(fill, border, Mathf.SmoothStep(0.55f, 0.75f, r));
                    c.a = a;
                    t.SetPixel(x, y, c);
                }
            }

            t.Apply(false, true);
            return t;
        }

        private enum IconKind { Oxygen, Cargo, Credits, Fuel, Radiation }

        /// <summary>Simple white glyphs (tinted when drawn) built from signed distances.</summary>
        private static Texture2D Icon(IconKind kind)
        {
            const int n = 64;
            var t = New(n, n);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float d;
                    switch (kind)
                    {
                        case IconKind.Oxygen: // bottle: rounded body + neck
                            d = Mathf.Min(RoundRectDistance((u + 1) * 32, (v + 1) * 32, 64, 64, 0) * 0f + Box(u, v + 0.15f, 0.42f, 0.62f, 0.3f), Box(u, v - 0.7f, 0.16f, 0.14f, 0.05f));
                            break;
                        case IconKind.Cargo: // crate with a band
                            d = Box(u, v, 0.78f, 0.7f, 0.12f);
                            d = Mathf.Max(d, -Box(u, v, 0.9f, 0.08f, 0f));
                            break;
                        case IconKind.Credits: // hex coin with a hole
                            d = Mathf.Max(Hex(u, v, 0.82f), -(Mathf.Sqrt(u * u + v * v) - 0.28f));
                            break;
                        case IconKind.Fuel: // drop
                            d = Mathf.Min(Mathf.Sqrt(u * u + (v + 0.2f) * (v + 0.2f)) - 0.55f, Mathf.Max(Mathf.Abs(u) * 1.6f + (v - 0.15f) - 0.7f, -(v + 0.2f)));
                            break;
                        default: // radiation trefoil
                            float r = Mathf.Sqrt(u * u + v * v);
                            float a = Mathf.Atan2(v, u);
                            float blade = Mathf.Cos(a * 3f) > 0.35f ? 0f : 1f;
                            d = Mathf.Max(Mathf.Max(r - 0.85f, 0.3f - r), blade - 0.5f);
                            d = Mathf.Min(d, r - 0.18f);
                            break;
                    }

                    float alpha = Mathf.Clamp01(0.5f - d * n * 0.5f);
                    t.SetPixel(x, y, new Color(1, 1, 1, alpha));
                }
            }

            t.Apply(false, true);
            return t;
        }

        private static float Box(float u, float v, float hw, float hh, float r)
        {
            float qx = Mathf.Abs(u) - hw + r, qy = Mathf.Abs(v) - hh + r;
            return new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
        }

        private static float Hex(float u, float v, float r)
        {
            u = Mathf.Abs(u);
            v = Mathf.Abs(v);
            return Mathf.Max(u * 0.866f + v * 0.5f, v) - r;
        }
    }
}
