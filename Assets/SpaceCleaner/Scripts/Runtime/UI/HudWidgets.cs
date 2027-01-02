using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// A12 helmet HUD design tokens (approved SPACE CLEANER palette). Colours of the visor projection.
    /// </summary>
    public static class HudPalette
    {
        public static readonly Color OffWhite = Hex(0xDE, 0xDC, 0xD5);
        public static readonly Color SafetyOrange = Hex(0xF4, 0x77, 0x21);
        public static readonly Color Charcoal = Hex(0x30, 0x34, 0x3C);
        public static readonly Color HazardYellow = Hex(0xF4, 0xBD, 0x37);
        public static readonly Color SolarBlue = Hex(0x23, 0x4C, 0x82);
        public static readonly Color EmissiveCyan = Hex(0x38, 0xDD, 0xEB);
        public static readonly Color WarmAmber = Hex(0xFF, 0xBA, 0x63);
        public static readonly Color WarningRed = Hex(0xE7, 0x4D, 0x4D);

        /// <summary>Unlit segments / neutral outlines.</summary>
        public static Color Track => new Color(OffWhite.r, OffWhite.g, OffWhite.b, 0.16f);

        public static Color Neutral => new Color(OffWhite.r, OffWhite.g, OffWhite.b, 0.55f);

        public static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        private static Color Hex(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f, 1f);
    }

    /// <summary>
    /// A12: base of the procedural HUD graphics. Geometry is generated in <see cref="OnPopulateMesh"/> from a few
    /// numbers; setters only dirty the mesh when a value really changes, so a static HUD costs nothing per frame.
    /// Every shape can get a soft local glow (a wider, faded copy drawn first) whose strength is <see cref="Glow"/>.
    /// One shared 64×64 radial texture, no materials or textures are created per widget or per frame.
    /// </summary>
    public abstract class HudGraphic : MaskableGraphic
    {
        private static Texture2D _soft;
        private float _glow = 0.6f;

        /// <summary>Glow strength 0..1 (settings → HUD glow).</summary>
        public float Glow
        {
            get => _glow;
            set => SetDirty(ref _glow, Mathf.Clamp01(value));
        }

        /// <summary>Glow width in reference pixels.</summary>
        public float GlowWidth { get; set; } = 7f;

        public override Texture mainTexture => Soft;

        public static Texture2D Soft
        {
            get
            {
                if (_soft == null)
                {
                    const int n = 64;
                    _soft = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "HudSoft", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                    var px = new Color32[n * n];
                    for (int y = 0; y < n; y++)
                    {
                        for (int x = 0; x < n; x++)
                        {
                            float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                            float r = Mathf.Clamp01(Mathf.Sqrt(u * u + v * v));
                            float a = (1f - r) * (1f - r);
                            px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                        }
                    }

                    // the very centre is fully opaque so solid shapes sample (0.5, 0.5)
                    for (int y = n / 2 - 2; y < n / 2 + 2; y++)
                    {
                        for (int x = n / 2 - 2; x < n / 2 + 2; x++)
                        {
                            px[y * n + x] = new Color32(255, 255, 255, 255);
                        }
                    }

                    _soft.SetPixels32(px);
                    _soft.Apply(false, true);
                }

                return _soft;
            }
        }

        protected static readonly Vector2 Solid = new Vector2(0.5f, 0.5f);

        protected bool SetDirty<T>(ref T field, T value)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return false;
            }

            field = value;
            SetVerticesDirty();
            return true;
        }

        protected Color32 Tint(Color c) => new Color(c.r * color.r, c.g * color.g, c.b * color.b, c.a * color.a);

        protected static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 col, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD)
        {
            int i = vh.currentVertCount;
            var v = UIVertex.simpleVert;
            v.color = col;
            v.position = a; v.uv0 = uvA; vh.AddVert(v);
            v.position = b; v.uv0 = uvB; vh.AddVert(v);
            v.position = c; v.uv0 = uvC; vh.AddVert(v);
            v.position = d; v.uv0 = uvD; vh.AddVert(v);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }

        protected static void SolidQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 col)
            => Quad(vh, a, b, c, d, col, Solid, Solid, Solid, Solid);

        protected static void Rect(VertexHelper vh, Rect r, Color32 col)
            => SolidQuad(vh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin), col);

        /// <summary>Soft rounded-rectangle glow around <paramref name="r"/> (9-slice of the radial texture).</summary>
        protected void GlowRect(VertexHelper vh, Rect r, Color c)
        {
            if (_glow <= 0.001f || c.a <= 0.001f)
            {
                return;
            }

            float g = GlowWidth;
            var col = Tint(new Color(c.r, c.g, c.b, c.a * 0.42f * _glow));
            float[] xs = { r.xMin - g, r.xMin, r.xMax, r.xMax + g };
            float[] ys = { r.yMin - g, r.yMin, r.yMax, r.yMax + g };
            float[] us = { 0f, 0.5f, 0.5f, 1f };
            for (int iy = 0; iy < 3; iy++)
            {
                for (int ix = 0; ix < 3; ix++)
                {
                    Quad(vh,
                        new Vector2(xs[ix], ys[iy]), new Vector2(xs[ix], ys[iy + 1]), new Vector2(xs[ix + 1], ys[iy + 1]), new Vector2(xs[ix + 1], ys[iy]),
                        col,
                        new Vector2(us[ix], us[iy]), new Vector2(us[ix], us[iy + 1]), new Vector2(us[ix + 1], us[iy + 1]), new Vector2(us[ix + 1], us[iy]));
                }
            }
        }

        /// <summary>A thick line segment (core) — glow drawn separately with <see cref="GlowLine"/>.</summary>
        protected static void Line(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color32 col)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 1e-6f)
            {
                return;
            }

            Vector2 n = new Vector2(-d.y, d.x).normalized * (thickness * 0.5f);
            Vector2 e = d.normalized * (thickness * 0.5f); // square caps close the joints of polylines
            SolidQuad(vh, a - n - e, a + n - e, b + n + e, b - n + e, col);
        }

        protected void GlowLine(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color c)
        {
            if (_glow <= 0.001f || c.a <= 0.001f)
            {
                return;
            }

            Vector2 d = b - a;
            if (d.sqrMagnitude < 1e-6f)
            {
                return;
            }

            float w = thickness * 0.5f + GlowWidth;
            Vector2 n = new Vector2(-d.y, d.x).normalized * w;
            Vector2 e = d.normalized * (GlowWidth * 0.6f);
            var col = Tint(new Color(c.r, c.g, c.b, c.a * 0.38f * _glow));
            Quad(vh, a - n - e, a + n - e, b + n + e, b - n + e, col,
                new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f));
        }

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }
    }

    /// <summary>A12: curved segmented gauge (helmet oxygen arc). Fills from the left end to the right.</summary>
    public sealed class SegmentedArcGauge : HudGraphic
    {
        private float _value = 1f;
        private int _segments = 28;
        private float _radius = 300f;
        private float _thickness = 11f;
        private float _spanDegrees = 60f;
        private float _gapDegrees = 0.8f;
        private Color _fill = HudPalette.EmissiveCyan;
        private float _pulse;

        public float Value { get => _value; set => SetDirty(ref _value, Mathf.Clamp01(value)); }
        public int Segments { get => _segments; set => SetDirty(ref _segments, Mathf.Max(1, value)); }
        public float Radius { get => _radius; set => SetDirty(ref _radius, value); }
        public float Thickness { get => _thickness; set => SetDirty(ref _thickness, value); }
        public float SpanDegrees { get => _spanDegrees; set => SetDirty(ref _spanDegrees, value); }
        public Color Fill { get => _fill; set => SetDirty(ref _fill, value); }

        /// <summary>0..1 extra brightness of the lit segments (danger pulse).</summary>
        public float Pulse { get => _pulse; set => SetDirty(ref _pulse, Mathf.Round(Mathf.Clamp01(value) * 40f) / 40f); }

        /// <summary>Lit segments for a value (the last segment lights while anything is left).</summary>
        public static int LitSegments(float value, int segments) => value <= 0f ? 0 : Mathf.Clamp(Mathf.CeilToInt(value * segments - 0.001f), 1, segments);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            // circle centre above the arc: the arc bows down like the lower rim of a visor
            Vector2 centre = new Vector2(0f, _radius);
            float half = _spanDegrees * 0.5f;
            float step = _spanDegrees / _segments;
            int lit = LitSegments(_value, _segments);
            var fill = Color.Lerp(_fill, Color.white, _pulse * 0.35f);
            var track = HudPalette.Track;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < _segments; i++)
                {
                    bool on = i < lit;
                    float a0 = -90f - half + i * step + _gapDegrees * 0.5f;
                    float a1 = a0 + step - _gapDegrees;
                    // partial last segment: a lit segment is drawn whole (a segmented gauge), brightness shows the rest
                    var c = on ? fill : track;
                    if (pass == 0)
                    {
                        if (on)
                        {
                            Segment(vh, centre, a0, a1, _thickness + GlowWidth * 2f, c, glow: true);
                        }

                        continue;
                    }

                    Segment(vh, centre, a0, a1, _thickness, c, glow: false);
                }
            }

            // end ticks
            for (int s = -1; s <= 1; s += 2)
            {
                float a = (-90f + s * (half + 1.6f)) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Line(vh, centre + dir * (_radius - _thickness), centre + dir * (_radius + _thickness * 1.2f), 1.6f, Tint(HudPalette.Neutral));
            }
        }

        private void Segment(VertexHelper vh, Vector2 centre, float a0Deg, float a1Deg, float thickness, Color c, bool glow)
        {
            float a0 = a0Deg * Mathf.Deg2Rad, a1 = a1Deg * Mathf.Deg2Rad;
            Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)), d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
            float rin = _radius - thickness * 0.5f, rout = _radius + thickness * 0.5f;
            if (glow)
            {
                var col = Tint(new Color(c.r, c.g, c.b, c.a * 0.4f * Glow));
                if (Glow <= 0.001f)
                {
                    return;
                }

                Quad(vh, centre + d0 * rin, centre + d0 * rout, centre + d1 * rout, centre + d1 * rin, col,
                    new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f));
                return;
            }

            SolidQuad(vh, centre + d0 * rin, centre + d0 * rout, centre + d1 * rout, centre + d1 * rin, Tint(c));
        }
    }

    /// <summary>A12: straight segmented gauge (cargo, fuel, sector progress). Fills from the start (bottom / left).</summary>
    public sealed class SegmentedBarGauge : HudGraphic
    {
        private float _value;
        private int _segments = 20;
        private bool _vertical = true;
        private float _gap = 3f;
        private Color _fill = HudPalette.SafetyOrange;
        private bool _brackets = true;
        private float _pulse;

        public float Value { get => _value; set => SetDirty(ref _value, Mathf.Clamp01(value)); }
        public int Segments { get => _segments; set => SetDirty(ref _segments, Mathf.Max(1, value)); }
        public bool Vertical { get => _vertical; set => SetDirty(ref _vertical, value); }
        public float Gap { get => _gap; set => SetDirty(ref _gap, value); }
        public Color Fill { get => _fill; set => SetDirty(ref _fill, value); }
        public bool Brackets { get => _brackets; set => SetDirty(ref _brackets, value); }
        public float Pulse { get => _pulse; set => SetDirty(ref _pulse, Mathf.Round(Mathf.Clamp01(value) * 40f) / 40f); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            int lit = SegmentedArcGauge.LitSegments(_value, _segments);
            float len = _vertical ? r.height : r.width;
            float seg = (len - _gap * (_segments - 1)) / _segments;
            var fill = Color.Lerp(_fill, Color.white, _pulse * 0.35f);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < _segments; i++)
                {
                    float p0 = i * (seg + _gap), p1 = p0 + seg;
                    var s = _vertical
                        ? new Rect(r.xMin, r.yMin + p0, r.width, seg)
                        : new Rect(r.xMin + p0, r.yMin, seg, r.height);
                    bool on = i < lit;
                    if (pass == 0)
                    {
                        if (on)
                        {
                            GlowRect(vh, s, fill);
                        }

                        continue;
                    }

                    Rect(vh, s, Tint(on ? fill : HudPalette.Track));
                }
            }

            if (_brackets)
            {
                // thin corner brackets that frame the gauge (instrument look, no panel)
                var n = Tint(HudPalette.Neutral);
                float o = 5f, arm = Mathf.Min(14f, (_vertical ? r.width : r.height) + 6f);
                Corner(vh, new Vector2(r.xMin - o, r.yMin - o), 1, 1, arm, n);
                Corner(vh, new Vector2(r.xMax + o, r.yMin - o), -1, 1, arm, n);
                Corner(vh, new Vector2(r.xMin - o, r.yMax + o), 1, -1, arm, n);
                Corner(vh, new Vector2(r.xMax + o, r.yMax + o), -1, -1, arm, n);
            }
        }

        private static void Corner(VertexHelper vh, Vector2 p, int sx, int sy, float arm, Color32 c)
        {
            Line(vh, p, p + new Vector2(sx * arm, 0f), 1.4f, c);
            Line(vh, p, p + new Vector2(0f, sy * arm), 1.4f, c);
        }
    }

    /// <summary>A12: small technical crosshair — four thin corner brackets and a centre dot, plus optional progress ring.</summary>
    public sealed class CrosshairGraphic : HudGraphic
    {
        private float _spread = 11f;
        private float _arm = 6f;
        private float _thickness = 1.6f;
        private float _dot = 2.6f;
        private Color _tone = new Color(1f, 1f, 1f, 0.7f);
        private float _progress;
        private Color _progressColor = HudPalette.SafetyOrange;
        private float _ring;

        public float Spread { get => _spread; set => SetDirty(ref _spread, Mathf.Round(value * 4f) / 4f); }
        public Color Tone { get => _tone; set => SetDirty(ref _tone, value); }

        /// <summary>0..1 cutter progress drawn as a thin ring (0 = hidden).</summary>
        public float Progress { get => _progress; set => SetDirty(ref _progress, Mathf.Round(Mathf.Clamp01(value) * 100f) / 100f); }
        public Color ProgressColor { get => _progressColor; set => SetDirty(ref _progressColor, value); }

        /// <summary>0..1 magnet cone ring (pulsing dashed circle; 0 = hidden).</summary>
        public float Ring { get => _ring; set => SetDirty(ref _ring, Mathf.Round(Mathf.Clamp01(value) * 30f) / 30f); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var c = Tint(_tone);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        var p = new Vector2(sx * _spread, sy * _spread);
                        var a = p - new Vector2(sx * _arm, 0f);
                        var b = p - new Vector2(0f, sy * _arm);
                        if (pass == 0)
                        {
                            GlowLine(vh, a, p, _thickness, _tone);
                            GlowLine(vh, p, b, _thickness, _tone);
                        }
                        else
                        {
                            Line(vh, a, p, _thickness, c);
                            Line(vh, p, b, _thickness, c);
                        }
                    }
                }
            }

            float d = _dot * 0.5f;
            Rect(vh, new Rect(-d, -d, _dot, _dot), c);

            if (_progress > 0f)
            {
                Arc(vh, _spread + 9f, 2.4f, 0f, _progress, Tint(_progressColor), 48);
                Arc(vh, _spread + 9f, 2.4f, _progress, 1f, Tint(HudPalette.Track), 48);
            }

            if (_ring > 0f)
            {
                float r = _spread + 20f + 6f * _ring;
                var rc = Tint(HudPalette.WithAlpha(HudPalette.EmissiveCyan, 0.5f + 0.3f * _ring));
                for (int k = 0; k < 12; k++)
                {
                    Arc(vh, r, 1.4f, k / 12f + 0.01f, k / 12f + 0.05f, rc, 4);
                }
            }
        }

        /// <summary>Ring sector from <paramref name="from"/> to <paramref name="to"/> (fractions of a turn, clockwise from the top).</summary>
        internal static void Arc(VertexHelper vh, float radius, float thickness, float from, float to, Color32 c, int steps)
        {
            if (to <= from)
            {
                return;
            }

            int n = Mathf.Max(1, Mathf.CeilToInt(steps * (to - from)));
            for (int i = 0; i < n; i++)
            {
                float f0 = Mathf.Lerp(from, to, i / (float)n), f1 = Mathf.Lerp(from, to, (i + 1) / (float)n);
                float a0 = (90f - f0 * 360f) * Mathf.Deg2Rad, a1 = (90f - f1 * 360f) * Mathf.Deg2Rad;
                Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)), d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                float rin = radius - thickness * 0.5f, rout = radius + thickness * 0.5f;
                SolidQuad(vh, d0 * rin, d0 * rout, d1 * rout, d1 * rin, c);
            }
        }
    }

    /// <summary>
    /// V2.4 HUD-02 A: the ring around the icon of the selected tool slot. It fills clockwise from the top while the tool
    /// recharges; an empty track shows the part still missing. Hidden when the tool is ready.
    /// </summary>
    public sealed class CooldownRing : HudGraphic
    {
        private float _fill;
        private float _radius = 25f;
        private Color _tone = HudPalette.EmissiveCyan;

        /// <summary>0..1 share recharged.</summary>
        public float Fill { get => _fill; set => SetDirty(ref _fill, Mathf.Round(Mathf.Clamp01(value) * 120f) / 120f); }
        public float Radius { get => _radius; set => SetDirty(ref _radius, value); }
        public Color Tone { get => _tone; set => SetDirty(ref _tone, value); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            CrosshairGraphic.Arc(vh, _radius, 3f, _fill, 1f, Tint(HudPalette.Track), 48);
            CrosshairGraphic.Arc(vh, _radius, 3f, 0f, _fill, Tint(_tone), 48);
        }
    }

    public enum HudIcon
    {
        Hands,
        Magnet,
        Cutter,
        Credits,
        Components,
        Lock,
        Cargo,
        Fuel,

        // M12
        Scanner,
        Research,
        Map,
        Data,
        Warning,
        Diamond,
        LifeSupport,
        Mobility,
        Automation,
        Shield,
        Arrow,

        // M13
        Winch,
        Gravity,
        Net,
        Shredder,
        Container,
        Beacon,

        // V2.4 tools
        Graviton,
        PhaseNet,
        Relay,

        // M14.1 Orbital Compass markers (shape carries the meaning; colour only helps)
        Capsule,
        MotherShip,
        Cluster,
        Wreck,
        Station,
        Vessel,
        Target,
        ChevronUp,
        ChevronDown,
        Chip,

        // the PDA's tabs
        Mail,
        Statistics,
    }

    /// <summary>A12: crisp line icons (unit box −1..1, drawn with the HUD stroke and glow). Extensible: add a shape.</summary>
    public sealed class VectorIcon : HudGraphic
    {
        private HudIcon _icon;
        private float _stroke = 2.2f;
        private Color _tone = HudPalette.OffWhite;

        public HudIcon Icon { get => _icon; set => SetDirty(ref _icon, value); }
        public float Stroke { get => _stroke; set => SetDirty(ref _stroke, value); }
        public Color Tone { get => _tone; set => SetDirty(ref _tone, value); }

        /// <summary>The strokes of an icon in the -1..1 square (null when it has none).</summary>
        internal static Vector2[][] ShapeOf(HudIcon icon) => Shapes.TryGetValue(icon, out var s) ? s : null;

        private static readonly Dictionary<HudIcon, Vector2[][]> Shapes = new Dictionary<HudIcon, Vector2[][]>
        {
            [HudIcon.Hands] = new[]
            {
                // EVA glove: palm and cuff, four fingers, opposed thumb
                P(-0.55f, 0.05f, -0.55f, -0.45f, -0.3f, -0.72f, 0.32f, -0.72f, 0.55f, -0.45f, 0.55f, 0.15f),
                P(-0.4f, -0.95f, 0.42f, -0.95f),
                P(-0.38f, 0.05f, -0.38f, 0.62f), P(-0.13f, 0.1f, -0.13f, 0.86f), P(0.12f, 0.1f, 0.12f, 0.8f), P(0.37f, 0.12f, 0.37f, 0.6f),
                P(-0.55f, -0.15f, -0.82f, 0.18f, -0.78f, 0.36f),
            },
            [HudIcon.Magnet] = new[]
            {
                Arc(0f, -0.08f, 0.58f, 180f, 360f, 10, -0.58f, 0.78f, 0.58f, 0.78f),
                P(-0.82f, 0.78f, -0.34f, 0.78f), P(0.34f, 0.78f, 0.82f, 0.78f),
                P(-0.25f, 0.95f, -0.12f, 1.0f), P(0.12f, 1.0f, 0.25f, 0.95f),
            },
            [HudIcon.Cutter] = new[]
            {
                P(-0.85f, -0.75f, -0.45f, -0.2f),                              // grip
                P(-0.62f, -0.18f, 0.35f, 0.5f), P(-0.45f, -0.42f, 0.5f, 0.28f), // barrel
                P(0.35f, 0.5f, 0.5f, 0.28f),
                P(0.46f, 0.46f, 0.62f, 0.6f),                                  // nozzle
                P(0.72f, 0.7f, 0.98f, 0.96f), P(0.8f, 0.98f, 0.9f, 0.66f),     // plasma spark
            },
            [HudIcon.Credits] = new[]
            {
                Arc(0f, 0f, 0.82f, 0f, 360f, 20),
                Arc(0.05f, 0f, 0.42f, 45f, 315f, 12),
            },
            [HudIcon.Components] = new[]
            {
                Arc(0f, 0f, 0.5f, 0f, 360f, 16),
                P(0f, 0.55f, 0f, 0.9f), P(0f, -0.55f, 0f, -0.9f), P(0.55f, 0f, 0.9f, 0f), P(-0.55f, 0f, -0.9f, 0f),
                P(0.4f, 0.4f, 0.64f, 0.64f), P(-0.4f, 0.4f, -0.64f, 0.64f), P(0.4f, -0.4f, 0.64f, -0.64f), P(-0.4f, -0.4f, -0.64f, -0.64f),
            },
            [HudIcon.Lock] = new[]
            {
                P(-0.6f, -0.85f, -0.6f, 0.1f, 0.6f, 0.1f, 0.6f, -0.85f, -0.6f, -0.85f),
                Arc(0f, 0.1f, 0.38f, 0f, 180f, 8),
                P(0f, -0.25f, 0f, -0.52f),
            },
            [HudIcon.Cargo] = new[]
            {
                P(-0.8f, -0.7f, -0.8f, 0.55f, 0.8f, 0.55f, 0.8f, -0.7f, -0.8f, -0.7f),
                P(-0.8f, 0.55f, -0.5f, 0.85f, 0.5f, 0.85f, 0.8f, 0.55f),
                P(-0.25f, 0.55f, -0.25f, -0.7f), P(0.25f, 0.55f, 0.25f, -0.7f),
            },
            [HudIcon.Fuel] = new[]
            {
                Arc(0f, -0.25f, 0.55f, 150f, 390f, 14),
                P(-0.476f, 0.025f, 0f, 0.95f, 0.476f, 0.025f),
            },

            // M12: scanner (pulse arcs from a point), research (flask), map (orbit), data (black box), warning, find marker
            [HudIcon.Scanner] = new[]
            {
                Arc(0f, -0.7f, 0.45f, 45f, 135f, 6), Arc(0f, -0.7f, 0.9f, 50f, 130f, 8), Arc(0f, -0.7f, 1.35f, 55f, 125f, 10),
                P(-0.08f, -0.7f, 0.08f, -0.7f),
            },
            [HudIcon.Research] = new[]
            {
                P(-0.25f, 0.9f, 0.25f, 0.9f), P(-0.18f, 0.9f, -0.18f, 0.2f, -0.7f, -0.75f, 0.7f, -0.75f, 0.18f, 0.2f, 0.18f, 0.9f),
                P(-0.42f, -0.25f, 0.42f, -0.25f),
            },
            [HudIcon.Map] = new[]
            {
                Arc(0f, 0f, 0.35f, 0f, 360f, 14),
                Arc(0f, 0f, 0.85f, 0f, 360f, 24),
                P(0.6f, 0.6f, 0.72f, 0.48f, 0.6f, 0.36f, 0.48f, 0.48f, 0.6f, 0.6f),
            },
            [HudIcon.Data] = new[]
            {
                P(-0.75f, -0.55f, -0.75f, 0.55f, 0.75f, 0.55f, 0.75f, -0.55f, -0.75f, -0.55f),
                P(-0.45f, 0.2f, 0.45f, 0.2f), P(-0.45f, -0.15f, 0.2f, -0.15f),
            },
            [HudIcon.Warning] = new[]
            {
                P(0f, 0.9f, 0.9f, -0.75f, -0.9f, -0.75f, 0f, 0.9f),
                P(0f, 0.35f, 0f, -0.2f), P(0f, -0.42f, 0f, -0.5f),
            },
            [HudIcon.Mail] = new[]
            {
                P(-0.9f, -0.62f, -0.9f, 0.62f, 0.9f, 0.62f, 0.9f, -0.62f, -0.9f, -0.62f),
                P(-0.9f, 0.58f, 0f, -0.1f, 0.9f, 0.58f),
            },
            [HudIcon.Statistics] = new[]
            {
                P(-0.75f, -0.7f, -0.75f, 0f), P(-0.25f, -0.7f, -0.25f, 0.8f), P(0.25f, -0.7f, 0.25f, 0.35f), P(0.75f, -0.7f, 0.75f, -0.2f),
            },
            [HudIcon.Diamond] = new[]
            {
                P(0f, 0.9f, 0.7f, 0f, 0f, -0.9f, -0.7f, 0f, 0f, 0.9f),
                P(0f, 0.4f, 0.3f, 0f, 0f, -0.4f, -0.3f, 0f, 0f, 0.4f),
            },
            [HudIcon.LifeSupport] = new[]
            {
                P(0f, 0.9f, 0.55f, 0.05f), Arc(0f, -0.25f, 0.55f, 0f, -180f, 12), P(-0.55f, 0.05f, 0f, 0.9f),
                P(-0.25f, -0.2f, 0.25f, -0.2f), P(0f, -0.45f, 0f, 0.05f),
            },
            [HudIcon.Mobility] = new[]
            {
                P(-0.8f, -0.3f, 0.1f, -0.3f, 0.1f, -0.65f, 0.85f, 0f, 0.1f, 0.65f, 0.1f, 0.3f, -0.8f, 0.3f, -0.8f, -0.3f),
            },
            [HudIcon.Automation] = new[]
            {
                Arc(0f, 0f, 0.28f, 0f, 360f, 12),
                P(-0.28f, 0f, -0.85f, 0f), P(0.28f, 0f, 0.85f, 0f), Arc(-0.85f, 0.18f, 0.18f, 0f, 360f, 8), Arc(0.85f, 0.18f, 0.18f, 0f, 360f, 8),
                P(-0.2f, -0.2f, -0.45f, -0.7f), P(0.2f, -0.2f, 0.45f, -0.7f),
            },
            [HudIcon.Shield] = new[]
            {
                P(0f, 0.9f, 0.75f, 0.6f, 0.75f, 0f, 0f, -0.9f, -0.75f, 0f, -0.75f, 0.6f, 0f, 0.9f),
            },
            [HudIcon.Arrow] = new[]
            {
                P(-0.55f, -0.6f, 0f, 0.8f, 0.55f, -0.6f, 0f, -0.25f, -0.55f, -0.6f),
            },

            // M13: drum with cable to a three-prong harpoon
            [HudIcon.Winch] = new[]
            {
                Arc(-0.5f, -0.45f, 0.35f, 0f, 360f, 14), Arc(-0.5f, -0.45f, 0.12f, 0f, 360f, 8),
                P(-0.2f, -0.28f, 0.45f, 0.45f),
                P(0.45f, 0.45f, 0.85f, 0.85f), P(0.45f, 0.45f, 0.55f, 0.85f), P(0.45f, 0.45f, 0.85f, 0.55f),
            },

            // M13: funnel mouth with concentric field rings
            [HudIcon.Gravity] = new[]
            {
                P(-0.85f, 0.7f, -0.25f, 0.1f, -0.25f, -0.85f), P(0.85f, 0.7f, 0.25f, 0.1f, 0.25f, -0.85f),
                Arc(0f, 0.7f, 0.85f, 200f, 340f, 10), Arc(0f, 0.7f, 0.5f, 210f, 330f, 8), Arc(0f, 0.7f, 0.2f, 0f, 360f, 8),
            },

            // M13: net square with corner pods
            [HudIcon.Net] = new[]
            {
                P(-0.65f, -0.65f, 0.65f, -0.65f, 0.65f, 0.65f, -0.65f, 0.65f, -0.65f, -0.65f),
                P(-0.65f, 0f, 0.65f, 0f), P(0f, -0.65f, 0f, 0.65f), P(-0.65f, -0.65f, 0.65f, 0.65f), P(-0.65f, 0.65f, 0.65f, -0.65f),
                Arc(-0.72f, -0.72f, 0.14f, 0f, 360f, 6), Arc(0.72f, -0.72f, 0.14f, 0f, 360f, 6), Arc(0.72f, 0.72f, 0.14f, 0f, 360f, 6), Arc(-0.72f, 0.72f, 0.14f, 0f, 360f, 6),
            },

            // V2.4 Graviton: a heavy core with two crossed orbits
            [HudIcon.Graviton] = new[]
            {
                Arc(0f, 0f, 0.26f, 0f, 360f, 12), Arc(0f, 0f, 0.86f, 20f, 160f, 14), Arc(0f, 0f, 0.86f, 200f, 340f, 14),
                P(-0.95f, 0f, -0.45f, 0f), P(0.45f, 0f, 0.95f, 0f), P(-0.6f, 0.15f, -0.45f, 0f, -0.6f, -0.15f), P(0.6f, 0.15f, 0.45f, 0f, 0.6f, -0.15f),
            },

            // V2.4 Phase net: a hexagon net with a shifted second outline
            [HudIcon.PhaseNet] = new[]
            {
                P(-0.8f, 0f, -0.4f, 0.7f, 0.4f, 0.7f, 0.8f, 0f, 0.4f, -0.7f, -0.4f, -0.7f, -0.8f, 0f),
                P(-0.4f, 0.7f, 0.4f, -0.7f), P(0.4f, 0.7f, -0.4f, -0.7f), P(-0.8f, 0f, 0.8f, 0f),
                P(-0.52f, 0.92f, 0.52f, 0.92f, 1f, 0.1f),
            },

            // V2.4 quantum relay: two rings joined by the transfer beam
            [HudIcon.Relay] = new[]
            {
                Arc(-0.55f, -0.55f, 0.34f, 0f, 360f, 12), Arc(0.55f, 0.55f, 0.34f, 0f, 360f, 12),
                P(-0.28f, -0.28f, 0.28f, 0.28f), P(0.02f, 0.28f, 0.28f, 0.28f, 0.28f, 0.02f),
                P(-0.75f, 0.2f, -0.75f, 0.75f, -0.2f, 0.75f), P(0.75f, -0.2f, 0.75f, -0.75f, 0.2f, -0.75f),
            },

            // M13: two toothed rollers
            [HudIcon.Shredder] = new[]
            {
                Arc(-0.4f, 0.2f, 0.38f, 0f, 360f, 12), Arc(0.4f, 0.2f, 0.38f, 0f, 360f, 12),
                P(-0.4f, 0.58f, -0.4f, 0.75f), P(-0.78f, 0.2f, -0.92f, 0.2f), P(0.4f, 0.58f, 0.4f, 0.75f), P(0.78f, 0.2f, 0.92f, 0.2f),
                P(-0.3f, -0.4f, -0.15f, -0.85f), P(0f, -0.35f, 0f, -0.85f), P(0.3f, -0.4f, 0.15f, -0.85f),
            },

            // M13: container with a tow ring
            [HudIcon.Container] = new[]
            {
                P(-0.85f, -0.5f, 0.55f, -0.5f, 0.55f, 0.5f, -0.85f, 0.5f, -0.85f, -0.5f),
                P(-0.45f, -0.5f, -0.45f, 0.5f), P(0.15f, -0.5f, 0.15f, 0.5f),
                Arc(0.75f, 0f, 0.18f, 0f, 360f, 8),
            },

            // M14.1 (owner's mock-up): capsule = rounded body with a top handle and a hatch slit
            [HudIcon.Capsule] = new[]
            {
                P(-0.5f, 0.55f, 0.5f, 0.55f, 0.7f, 0.35f, 0.7f, -0.75f, 0.5f, -0.95f, -0.5f, -0.95f, -0.7f, -0.75f, -0.7f, 0.35f, -0.5f, 0.55f),
                P(-0.3f, 0.55f, -0.3f, 0.95f, 0.3f, 0.95f, 0.3f, 0.55f),
                P(-0.3f, -0.2f, 0.3f, -0.2f),
            },

            // M14.1: mother ship seen from above (long hull, side modules)
            [HudIcon.MotherShip] = new[]
            {
                P(0f, 0.95f, 0.3f, 0.45f, 0.3f, -0.85f, -0.3f, -0.85f, -0.3f, 0.45f, 0f, 0.95f),
                P(-0.3f, 0.05f, -0.85f, -0.3f, -0.85f, -0.6f, -0.3f, -0.45f), P(0.3f, 0.05f, 0.85f, -0.3f, 0.85f, -0.6f, 0.3f, -0.45f),
            },

            // M14.1 (owner's mock-up): debris cluster = diamond with a bar
            [HudIcon.Cluster] = new[]
            {
                P(0f, 0.95f, 0.95f, 0f, 0f, -0.95f, -0.95f, 0f, 0f, 0.95f),
                P(-0.38f, 0f, 0.38f, 0f),
            },

            // M14.1 (owner's mock-up): research component on the compass = chip with pins and a chevron above
            [HudIcon.Chip] = new[]
            {
                P(-0.5f, -0.6f, 0.5f, -0.6f, 0.5f, 0.3f, -0.5f, 0.3f, -0.5f, -0.6f),
                P(-0.8f, 0.05f, -0.5f, 0.05f), P(0.5f, 0.05f, 0.8f, 0.05f), P(-0.8f, -0.35f, -0.5f, -0.35f), P(0.5f, -0.35f, 0.8f, -0.35f),
                P(-0.4f, 0.65f, 0f, 0.98f, 0.4f, 0.65f),
            },

            // M14.1: wreck (broken girder: L-beam with a gap and a torn end)
            [HudIcon.Wreck] = new[]
            {
                P(-0.85f, 0.55f, -0.85f, -0.75f, -0.05f, -0.75f), P(0.2f, -0.75f, 0.85f, -0.75f, 0.6f, -0.45f, 0.8f, -0.2f),
                P(-0.85f, -0.05f, -0.35f, -0.75f), P(-0.85f, 0.55f, -0.5f, 0.85f),
            },

            // M14.1: recycling station (ring with two spokes and a core)
            [HudIcon.Station] = new[]
            {
                Arc(0f, 0f, 0.85f, 0f, 360f, 20), Arc(0f, 0f, 0.22f, 0f, 360f, 10),
                P(-0.85f, 0f, -0.22f, 0f), P(0.22f, 0f, 0.85f, 0f),
            },

            // M14.1: salvage vessel (wide intake mouth in front of a hull)
            [HudIcon.Vessel] = new[]
            {
                P(-0.85f, 0.85f, -0.4f, 0.3f, -0.4f, -0.85f, 0.4f, -0.85f, 0.4f, 0.3f, 0.85f, 0.85f),
                P(-0.4f, 0.3f, 0.4f, 0.3f),
            },

            // M14.1: selected target (four corner brackets)
            [HudIcon.Target] = new[]
            {
                P(-0.9f, 0.45f, -0.9f, 0.9f, -0.45f, 0.9f), P(0.45f, 0.9f, 0.9f, 0.9f, 0.9f, 0.45f),
                P(0.9f, -0.45f, 0.9f, -0.9f, 0.45f, -0.9f), P(-0.45f, -0.9f, -0.9f, -0.9f, -0.9f, -0.45f),
            },

            [HudIcon.ChevronUp] = new[] { P(-0.7f, -0.3f, 0f, 0.45f, 0.7f, -0.3f) },
            [HudIcon.ChevronDown] = new[] { P(-0.7f, 0.3f, 0f, -0.45f, 0.7f, 0.3f) },

            // M13: mast with coil rings and three legs
            [HudIcon.Beacon] = new[]
            {
                P(0f, -0.6f, 0f, 0.9f),
                P(-0.45f, 0.45f, 0.45f, 0.45f), P(-0.35f, 0.15f, 0.35f, 0.15f), P(-0.25f, -0.15f, 0.25f, -0.15f),
                P(0f, -0.6f, -0.7f, -0.9f), P(0f, -0.6f, 0.7f, -0.9f), P(0f, -0.6f, 0f, -0.9f),
            },
        };

        private static Vector2[] P(params float[] xy)
        {
            var pts = new Vector2[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++)
            {
                pts[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
            }

            return pts;
        }

        /// <summary>Circle arc (degrees, CCW from +x) followed by optional extra points.</summary>
        private static Vector2[] Arc(float cx, float cy, float r, float fromDeg, float toDeg, int steps, params float[] tail)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(fromDeg, toDeg, i / (float)steps) * Mathf.Deg2Rad;
                pts.Add(new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
            }

            if (tail.Length == 4)
            {
                // a U shape: legs from the tail points down to the arc ends
                pts.Insert(0, new Vector2(tail[0], tail[1]));
                pts.Add(new Vector2(tail[2], tail[3]));
            }

            return pts.ToArray();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!Shapes.TryGetValue(_icon, out var lines))
            {
                return;
            }

            var r = GetPixelAdjustedRect();
            float s = Mathf.Min(r.width, r.height) * 0.5f;
            Vector2 c = r.center;
            var col = Tint(_tone);
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var line in lines)
                {
                    for (int i = 0; i + 1 < line.Length; i++)
                    {
                        Vector2 a = c + line[i] * s, b = c + line[i + 1] * s;
                        if (pass == 0)
                        {
                            GlowLine(vh, a, b, _stroke, _tone);
                        }
                        else
                        {
                            Line(vh, a, b, _stroke, col);
                        }
                    }
                }
            }
        }
    }

    /// <summary>A12: thin outline frame with chamfered corners (tool slots, key caps). Optional bottom accent bar.</summary>
    public sealed class FrameGraphic : HudGraphic
    {
        private Color _tone = HudPalette.Neutral;
        private float _stroke = 1.4f;
        private float _chamfer = 6f;
        private float _accent;
        private Color _accentColor = HudPalette.SafetyOrange;
        private float _fillAlpha;

        public Color Tone { get => _tone; set => SetDirty(ref _tone, value); }
        public float Stroke { get => _stroke; set => SetDirty(ref _stroke, value); }
        public float Chamfer { get => _chamfer; set => SetDirty(ref _chamfer, value); }

        /// <summary>0..1 width of the bottom accent bar (animated on selection).</summary>
        public float Accent { get => _accent; set => SetDirty(ref _accent, Mathf.Round(Mathf.Clamp01(value) * 50f) / 50f); }
        public Color AccentColor { get => _accentColor; set => SetDirty(ref _accentColor, value); }

        /// <summary>Faint charcoal fill behind the frame for readability (0 = none).</summary>
        public float FillAlpha { get => _fillAlpha; set => SetDirty(ref _fillAlpha, value); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            float k = Mathf.Min(_chamfer, Mathf.Min(r.width, r.height) * 0.3f);
            var pts = new[]
            {
                new Vector2(r.xMin + k, r.yMin), new Vector2(r.xMax - k, r.yMin), new Vector2(r.xMax, r.yMin + k), new Vector2(r.xMax, r.yMax - k),
                new Vector2(r.xMax - k, r.yMax), new Vector2(r.xMin + k, r.yMax), new Vector2(r.xMin, r.yMax - k), new Vector2(r.xMin, r.yMin + k),
            };
            if (_fillAlpha > 0f)
            {
                var f = Tint(HudPalette.WithAlpha(HudPalette.Charcoal, _fillAlpha));
                for (int i = 1; i + 1 < pts.Length; i++)
                {
                    int vi = vh.currentVertCount;
                    var v = UIVertex.simpleVert;
                    v.color = f;
                    v.uv0 = Solid;
                    v.position = pts[0]; vh.AddVert(v);
                    v.position = pts[i]; vh.AddVert(v);
                    v.position = pts[i + 1]; vh.AddVert(v);
                    vh.AddTriangle(vi, vi + 1, vi + 2);
                }
            }

            var col = Tint(_tone);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < pts.Length; i++)
                {
                    var a = pts[i];
                    var b = pts[(i + 1) % pts.Length];
                    if (pass == 0)
                    {
                        GlowLine(vh, a, b, _stroke, _tone);
                    }
                    else
                    {
                        Line(vh, a, b, _stroke, col);
                    }
                }
            }

            if (_accent > 0f)
            {
                float w = (r.width - 2f * k) * _accent;
                var bar = new Rect(r.center.x - w * 0.5f, r.yMin + 3f, w, 3f);
                GlowRect(vh, bar, _accentColor);
                Rect(vh, bar, Tint(_accentColor));
            }
        }
    }
}
