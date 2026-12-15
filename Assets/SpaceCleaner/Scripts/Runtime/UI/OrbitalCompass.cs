using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M14.1 Orbital Compass (owner-approved HUD "Option B" without the round radar): one continuous horizontal strip at
    /// the top centre of the helmet HUD. Heading in degrees of the sector frame (0° = sector +Z), from the player's yaw, so
    /// it never flips in vertical flight. Markers come from existing registries only (capsule, ship, debris clusters,
    /// wrecks, scanner finds, equipment, hazards), rebuilt four times a second — never a pass over the debris pieces.
    /// Shape + colour per kind, chevrons for above / below, pointers at the ends for important targets behind the player,
    /// crowded markers merge into "+N", labels only for important targets and never overlapping, smooth fades.
    /// </summary>
    public sealed class OrbitalCompass : MonoBehaviour
    {
        /// <summary>The owner's reference shows the whole circle (W … N … E … S … W): ±180° around the heading.</summary>
        public const float HalfSpan = 180f;
        private const int Pool = 16;
        private const int TickLabels = 13;
        private const int Letters = 9;
        private const float PanelH = 96f, TabH = 22f;

        private static readonly string[] Cardinal = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        private sealed class MarkerView
        {
            public RectTransform Root;
            public VectorIcon Icon;
            public VectorIcon Vertical;
            public VectorIcon Edge;
            public Text Label;
            public Text Sub;
            public Text Merged;
            public long Key = long.MinValue;
            public float Alpha;
            public string LastLabel, LastSub, LastMerged;
        }

        private GameRoot _root;
        private RectTransform _strip;
        private CompassStripGraphic _scale;
        private CompassFrameGraphic _frame;
        private CanvasGroup _group;
        private Text _heading;
        private readonly List<Text> _tickLabels = new List<Text>();
        private readonly List<Text> _letters = new List<Text>();
        private readonly List<MarkerView> _views = new List<MarkerView>();
        private readonly List<NavTarget> _targets = new List<NavTarget>();
        private readonly List<CompassPlacement> _placed = new List<CompassPlacement>();
        private float _rebuildTimer;
        private float _width = 1000f;
        private string _lastHeading;

        /// <summary>Markers drawn last frame (QA, tests).</summary>
        public int VisibleMarkers { get; private set; }

        public IReadOnlyList<CompassPlacement> Placed => _placed;

        public float Heading { get; private set; }

        public void Build(GameRoot root, RectTransform safe, List<RectTransform> scaled)
        {
            _root = root;
            // panel (frame + tab + heading box) on top; the marker band hangs below it
            _strip = UiKit.At("OrbitalCompass", safe, new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(_width, TabH + PanelH + 60f), new Vector2(0.5f, 1f));
            scaled.Add(_strip);
            _group = _strip.gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;

            var frameRt = UiKit.Rect("Frame", _strip, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(0f, TabH + PanelH + 22f), new Vector2(0.5f, 1f));
            _frame = frameRt.gameObject.AddComponent<CompassFrameGraphic>();
            _frame.TabHeight = TabH;
            _frame.PanelHeight = PanelH;
            var title = UiKit.Label(_strip, "Title", 12, HudPalette.OffWhite, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -TabH * 0.5f - 1f), new Vector2(260f, 16f), bold: true);
            title.text = "S P A C E   C L E A N E R";
            title.color = HudPalette.WithAlpha(HudPalette.OffWhite, 0.8f);

            // letters above the ticks, degrees below (reference layout)
            for (int i = 0; i < Letters; i++)
            {
                var l = UiKit.Label(_strip, "Dir" + i, 22, HudPalette.EmissiveCyan, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -TabH - 22f), new Vector2(60f, 26f), bold: true);
                _letters.Add(l);
            }

            var scaleRt = UiKit.Rect("Scale", _strip, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -TabH - 38f), new Vector2(-70f, 26f), new Vector2(0.5f, 1f));
            _scale = scaleRt.gameObject.AddComponent<CompassStripGraphic>();
            _scale.HalfSpan = HalfSpan;

            for (int i = 0; i < TickLabels; i++)
            {
                var t = UiKit.Label(_strip, "Deg" + i, 13, HudPalette.OffWhite, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -TabH - 72f), new Vector2(60f, 16f));
                _tickLabels.Add(t);
            }

            _heading = UiKit.Label(_strip, "Heading", 22, HudPalette.OffWhite, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -TabH - PanelH - 6f), new Vector2(120f, 26f), bold: true);
            AddShadow(_heading);

            for (int i = 0; i < Pool; i++)
            {
                var r = UiKit.At("Marker" + i, _strip, new Vector2(0.5f, 1f), new Vector2(0f, MarkerY), new Vector2(22f, 22f), new Vector2(0.5f, 0.5f));
                var v = new MarkerView { Root = r };
                v.Icon = UiKit.Icon(r, "Icon", HudIcon.Cluster, new Vector2(0.5f, 0.5f), Vector2.zero, 18f, HudPalette.SafetyOrange);
                v.Vertical = UiKit.Icon(r, "Vertical", HudIcon.ChevronUp, new Vector2(0.5f, 0.5f), new Vector2(0f, 15f), 9f, HudPalette.OffWhite);
                v.Vertical.Stroke = 2f;
                v.Edge = UiKit.Icon(r, "Edge", HudIcon.Arrow, new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), 12f, HudPalette.OffWhite);
                v.Label = UiKit.Label(r, "Label", 14, HudPalette.OffWhite, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -33f), new Vector2(220f, 18f), bold: true);
                v.Sub = UiKit.Label(r, "Sub", 13, HudPalette.Neutral, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -19f), new Vector2(160f, 16f));
                v.Merged = UiKit.Label(r, "Merged", 12, HudPalette.Neutral, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(26f, 2f), new Vector2(40f, 14f));
                AddShadow(v.Label);
                AddShadow(v.Sub);
                r.gameObject.SetActive(false);
                _views.Add(v);
            }
        }

        /// <summary>Marker band: just under the panel, left and right of the heading box.</summary>
        private const float MarkerY = -TabH - PanelH - 34f;
        private static void AddShadow(Text t)
        {
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0.02f, 0.05f, 0.85f);
            sh.effectDistance = new Vector2(1.2f, -1.2f);
        }

        /// <summary>Called by the HUD every visible frame.</summary>
        public void Tick(float safeWidth, float dt, bool anim)
        {
            var s = _root != null ? _root.Session : null;
            bool on = s != null && GameSettings.CompassEnabled && _root.Player != null && !_root.IsTraveling;
            if (_strip.gameObject.activeSelf != on)
            {
                _strip.gameObject.SetActive(on);
            }

            if (!on)
            {
                return;
            }

            // 50–60 % of the HUD band; the band itself is clamped to 21:9 on ultrawide screens
            float w = Mathf.Clamp(safeWidth * 0.5f, 640f, 1100f); // leaves the corner blocks free at 16:9
            if (!Mathf.Approximately(w, _width))
            {
                _width = w;
                _strip.sizeDelta = new Vector2(w, _strip.sizeDelta.y);
                _frame.SetVerticesDirty();
            }

            _strip.localScale = Vector3.one * GameSettings.HudScale * GameSettings.CompassScale;
            _group.alpha = GameSettings.CompassOpacity;

            Heading = CompassMath.Wrap360(_root.Player.Look.Yaw);
            _scale.Heading = Heading;
            string h = CompassMath.HeadingText(Heading);
            if (h != _lastHeading)
            {
                _lastHeading = h;
                _heading.text = h;
            }

            UpdateTickLabels();
            _rebuildTimer -= dt;
            Vector3 eye = _root.Player.Head != null ? _root.Player.Head.position : _root.Player.transform.position;
            if (_rebuildTimer <= 0f)
            {
                _rebuildTimer = 0.25f;
                NavigationTargets.Collect(_root, s, eye, _targets);
            }

            // placement every frame (cheap: a few dozen targets) so markers follow the turn smoothly
            // the heading box owns the centre of the marker band: markers within its width are lifted aside by the layout
            CompassMath.Place(eye.ToFloat3(), Heading, _targets, HalfSpan, GameSettings.CompassRange, 26f / ScaleHalfWidth, 230f / ScaleHalfWidth, 12, _placed);
            UpdateMarkers(dt, anim);
        }

        private float ScaleHalfWidth => (_width - 70f) * 0.5f;

        private void UpdateTickLabels()
        {
            float hw = ScaleHalfWidth;

            // degrees every 30° under the ticks, the full circle from one end to the other (both ends shown)
            int used = 0;
            float first = Mathf.Ceil((Heading - HalfSpan) / 30f) * 30f;
            for (float a = first; a <= Heading + HalfSpan + 0.01f && used < _tickLabels.Count; a += 30f)
            {
                float rel = a - Heading;
                var t = _tickLabels[used++];
                t.enabled = true;
                t.rectTransform.anchoredPosition = new Vector2(rel / HalfSpan * hw, -TabH - 72f);
                t.text = CompassMath.HeadingText(a);
                t.color = HudPalette.WithAlpha(HudPalette.OffWhite, 0.55f + 0.35f * (1f - Mathf.Abs(rel) / HalfSpan));
            }

            for (int i = used; i < _tickLabels.Count; i++)
            {
                _tickLabels[i].enabled = false;
            }

            // N NE E SE S SW W NW above the ticks: the sector's axes (N = sector +Z), main ones larger
            used = 0;
            first = Mathf.Ceil((Heading - HalfSpan) / 45f) * 45f;
            for (float a = first; a <= Heading + HalfSpan + 0.01f && used < _letters.Count; a += 45f)
            {
                float rel = a - Heading;
                int idx = Mathf.RoundToInt(CompassMath.Wrap360(a) / 45f) % 8;
                bool main = idx % 2 == 0;
                var l = _letters[used++];
                l.enabled = true;
                l.text = Cardinal[idx];
                l.fontSize = main ? 24 : 16;
                l.rectTransform.anchoredPosition = new Vector2(rel / HalfSpan * hw, -TabH - 22f);
                bool centre = Mathf.Abs(rel) < 6f;
                l.color = centre ? HudPalette.OffWhite : HudPalette.WithAlpha(main ? HudPalette.EmissiveCyan : HudPalette.OffWhite, 0.85f);
            }

            for (int i = used; i < _letters.Count; i++)
            {
                _letters[i].enabled = false;
            }
        }
        private void UpdateMarkers(float dt, bool anim)
        {
            // keep each target's widget (stable key) so it fades instead of popping
            foreach (var v in _views)
            {
                v.Key = v.Root.gameObject.activeSelf ? v.Key : long.MinValue;
            }

            VisibleMarkers = 0;
            var used = new bool[_views.Count];
            for (int i = 0; i < _placed.Count; i++)
            {
                var p = _placed[i];
                int slot = -1;
                for (int j = 0; j < _views.Count; j++)
                {
                    if (!used[j] && _views[j].Key == p.Target.Key)
                    {
                        slot = j;
                        break;
                    }
                }

                for (int j = 0; slot < 0 && j < _views.Count; j++)
                {
                    if (!used[j] && _views[j].Key == long.MinValue)
                    {
                        slot = j;
                    }
                }

                if (slot < 0)
                {
                    continue;
                }

                used[slot] = true;
                Show(_views[slot], p, dt, anim);
                VisibleMarkers++;
            }

            for (int j = 0; j < _views.Count; j++)
            {
                if (used[j])
                {
                    continue;
                }

                var v = _views[j];
                if (!v.Root.gameObject.activeSelf)
                {
                    continue;
                }

                v.Alpha = anim ? Mathf.MoveTowards(v.Alpha, 0f, dt * 5f) : 0f;
                SetAlpha(v, v.Alpha);
                if (v.Alpha <= 0.001f)
                {
                    v.Root.gameObject.SetActive(false);
                    v.Key = long.MinValue;
                }
            }
        }

        private void Show(MarkerView v, CompassPlacement p, float dt, bool anim)
        {
            if (!v.Root.gameObject.activeSelf)
            {
                v.Root.gameObject.SetActive(true);
                v.Alpha = 0f;
            }

            v.Key = p.Target.Key;
            float x = p.X * ScaleHalfWidth;
            v.Root.anchoredPosition = new Vector2(x, MarkerY);
            v.Icon.Icon = IconOf(p.Target.Kind);
            Color tone = ToneOf(p.Target.Kind);
            bool urgent = p.Target.Urgent;
            float pulse = urgent && anim ? 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 3.2f) : 1f;
            v.Icon.Tone = urgent ? HudPalette.WithAlpha(HudPalette.WarningRed, pulse) : tone;
            float size = p.Target.Kind == NavTargetKind.Capsule ? (urgent ? 28f : 22f) : p.Priority >= 70 ? 19f : 16f;
            v.Icon.rectTransform.sizeDelta = new Vector2(size, size);

            bool above = p.Elevation > CompassMath.VerticalThreshold, below = p.Elevation < -CompassMath.VerticalThreshold;
            v.Vertical.enabled = above || below;
            if (above || below)
            {
                v.Vertical.Icon = above ? HudIcon.ChevronUp : HudIcon.ChevronDown;
                v.Vertical.rectTransform.anchoredPosition = new Vector2(0f, above ? 15f : -15f);
                v.Vertical.Tone = tone;
            }

            v.Edge.enabled = p.Pinned;
            if (p.Pinned)
            {
                v.Edge.rectTransform.anchoredPosition = new Vector2(p.X < 0 ? -16f : 16f, 0f);
                v.Edge.rectTransform.localRotation = Quaternion.Euler(0f, 0f, p.X < 0 ? 90f : -90f);
                v.Edge.Tone = tone;
            }

            string label = p.ShowLabel ? p.Target.Label : null;
            Set(v.Label, ref v.LastLabel, label);
            v.Label.color = urgent ? HudPalette.WarningRed : HudPalette.OffWhite;
            bool centred = Mathf.Abs(p.X) < 0.07f;
            string sub = null;
            if (GameSettings.CompassDistances && (p.Priority >= 45 || centred))
            {
                sub = UiText.NavigationDistance(p.Distance);
                if (p.Target.Kind == NavTargetKind.Cluster && p.Target.Remaining >= 0f && centred)
                {
                    sub += " · " + UiText.CompassCleared(1f - p.Target.Remaining);
                }
            }

            Set(v.Sub, ref v.LastSub, sub);
            v.Label.rectTransform.anchoredPosition = new Vector2(0f, sub != null ? -33f : -19f);
            Set(v.Merged, ref v.LastMerged, p.Merged > 0 ? "+" + p.Merged : null);
            v.Alpha = anim ? Mathf.MoveTowards(v.Alpha, 1f, dt * 5f) : 1f;
            SetAlpha(v, v.Alpha);
        }

        private static void Set(Text t, ref string last, string value)
        {
            bool on = !string.IsNullOrEmpty(value);
            t.enabled = on;
            if (on && value != last)
            {
                last = value;
                t.text = value;
            }
        }

        private static void SetAlpha(MarkerView v, float a)
        {
            v.Icon.color = new Color(1f, 1f, 1f, a);
            v.Vertical.color = new Color(1f, 1f, 1f, a);
            v.Edge.color = new Color(1f, 1f, 1f, a);
            var c = v.Label.color;
            v.Label.color = new Color(c.r, c.g, c.b, a);
            var s = v.Sub.color;
            v.Sub.color = new Color(s.r, s.g, s.b, a * 0.85f);
            var m = v.Merged.color;
            v.Merged.color = new Color(m.r, m.g, m.b, a * 0.85f);
        }

        public static HudIcon IconOf(NavTargetKind k)
        {
            switch (k)
            {
                case NavTargetKind.Capsule: return HudIcon.Capsule;
                case NavTargetKind.MotherShip: return HudIcon.MotherShip;
                case NavTargetKind.Cluster: return HudIcon.Cluster;
                case NavTargetKind.Wreck: return HudIcon.Wreck;
                case NavTargetKind.Component: return HudIcon.Components;
                case NavTargetKind.Experimental: return HudIcon.Diamond;
                case NavTargetKind.Selected: return HudIcon.Target;
                case NavTargetKind.Beacon: return HudIcon.Beacon;
                case NavTargetKind.Station: return HudIcon.Station;
                case NavTargetKind.Vessel: return HudIcon.Vessel;
                case NavTargetKind.Hazard: return HudIcon.Warning;
                case NavTargetKind.Story: return HudIcon.Data;
                default: return HudIcon.Container;
            }
        }

        /// <summary>Colour system of the approved HUD: cyan navigation, orange debris, gold components, violet experimental, white selection, red danger.</summary>
        public static Color ToneOf(NavTargetKind k)
        {
            switch (k)
            {
                case NavTargetKind.Capsule:
                case NavTargetKind.MotherShip:
                case NavTargetKind.Beacon:
                case NavTargetKind.Station:
                case NavTargetKind.Vessel:
                case NavTargetKind.Container:
                    return HudPalette.EmissiveCyan;
                case NavTargetKind.Cluster:
                case NavTargetKind.Wreck:
                    return HudPalette.SafetyOrange;
                case NavTargetKind.Component:
                    return HudPalette.HazardYellow;
                case NavTargetKind.Experimental:
                    return ScannerHud.Violet;
                case NavTargetKind.Selected:
                case NavTargetKind.Story:
                    return HudPalette.OffWhite;
                default:
                    return HudPalette.WarningRed;
            }
        }
    }

    /// <summary>
    /// The scale (owner's reference): a fine dotted line, a long tick every 30°, a mid tick every 10°, a dot every 2.5°,
    /// and the centre bracket "( | )" marking where the player looks.
    /// </summary>
    public sealed class CompassStripGraphic : HudGraphic
    {
        private float _heading;

        public float HalfSpan { get; set; } = 180f;

        public float Heading { get => _heading; set => SetDirty(ref _heading, Mathf.Round(value * 4f) / 4f); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            float cx = r.center.x, w = r.width * 0.5f, mid = r.center.y;
            var tick = HudPalette.OffWhite;
            Line(vh, new Vector2(cx - w, mid), new Vector2(cx + w, mid), 1f, Tint(HudPalette.WithAlpha(tick, 0.35f)));

            float first = Mathf.Ceil((_heading - HalfSpan) / 2.5f) * 2.5f;
            for (float a = first; a <= _heading + HalfSpan + 0.01f; a += 2.5f)
            {
                float rel = a - _heading;
                float x = cx + rel / HalfSpan * w;
                float deg = CompassMath.Wrap360(a);
                bool major = Mathf.Abs(Mathf.Repeat(deg + 0.5f, 30f) - 0.5f) < 0.6f;
                bool minor = !major && Mathf.Abs(Mathf.Repeat(deg + 0.5f, 10f) - 0.5f) < 0.6f;
                float fade = 0.45f + 0.55f * (1f - Mathf.Abs(rel) / HalfSpan);
                if (major)
                {
                    Line(vh, new Vector2(x, mid - 10f), new Vector2(x, mid + 10f), 2f, Tint(HudPalette.WithAlpha(tick, 0.9f * fade)));
                }
                else if (minor)
                {
                    Line(vh, new Vector2(x, mid - 5f), new Vector2(x, mid + 5f), 1.4f, Tint(HudPalette.WithAlpha(tick, 0.7f * fade)));
                }
                else
                {
                    Line(vh, new Vector2(x, mid - 1.6f), new Vector2(x, mid + 1.6f), 1.4f, Tint(HudPalette.WithAlpha(tick, 0.55f * fade)));
                }
            }

            // centre: bright bar inside "( )" brackets
            var cyan = HudPalette.EmissiveCyan;
            GlowLine(vh, new Vector2(cx, mid - 13f), new Vector2(cx, mid + 13f), 3f, cyan);
            Line(vh, new Vector2(cx, mid - 13f), new Vector2(cx, mid + 13f), 3f, Tint(HudPalette.OffWhite));
            Bracket(vh, cx - 22f, mid, -1f, cyan);
            Bracket(vh, cx + 22f, mid, 1f, cyan);
        }

        private void Bracket(VertexHelper vh, float x, float y, float side, Color c)
        {
            var col = Tint(c);
            Line(vh, new Vector2(x - side * 6f, y + 16f), new Vector2(x, y + 10f), 2f, col);
            Line(vh, new Vector2(x, y + 10f), new Vector2(x, y - 10f), 2f, col);
            Line(vh, new Vector2(x, y - 10f), new Vector2(x - side * 6f, y - 16f), 2f, col);
        }
    }

    /// <summary>
    /// The compass panel of the owner's reference: a translucent chamfered plate with a raised title tab, glowing ends,
    /// a small hexagonal heading box hanging under the centre with a pointer, and a few accent dashes. Kept translucent
    /// (fill ≈ 0.3) so the space behind stays visible.
    /// </summary>
    public sealed class CompassFrameGraphic : HudGraphic
    {
        public float TabHeight { get; set; } = 22f;
        public float PanelHeight { get; set; } = 84f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            float cx = r.center.x, w = r.width * 0.5f, top = r.yMax;
            float pTop = top - TabHeight, pBot = pTop - PanelHeight;
            const float ch = 16f;
            var line = HudPalette.EmissiveCyan;
            var fill = Tint(new Color(0.02f, 0.16f, 0.2f, 0.32f));

            // panel fill (two quads keep the chamfers)
            SolidQuad(vh, new Vector2(cx - w + ch, pBot), new Vector2(cx - w, pBot + ch), new Vector2(cx + w, pBot + ch), new Vector2(cx + w - ch, pBot), fill);
            SolidQuad(vh, new Vector2(cx - w, pBot + ch), new Vector2(cx - w, pTop - ch), new Vector2(cx + w, pTop - ch), new Vector2(cx + w, pBot + ch), fill);
            SolidQuad(vh, new Vector2(cx - w, pTop - ch), new Vector2(cx - w + ch, pTop), new Vector2(cx + w - ch, pTop), new Vector2(cx + w, pTop - ch), fill);

            // outline with the raised title tab in the middle of the top edge
            float tabW = Mathf.Min(170f, w * 0.32f);
            var pts = new[]
            {
                new Vector2(cx - w + ch, pBot), new Vector2(cx - w, pBot + ch), new Vector2(cx - w, pTop - ch), new Vector2(cx - w + ch, pTop),
                new Vector2(cx - tabW - 22f, pTop), new Vector2(cx - tabW, top), new Vector2(cx + tabW, top), new Vector2(cx + tabW + 22f, pTop),
                new Vector2(cx + w - ch, pTop), new Vector2(cx + w, pTop - ch), new Vector2(cx + w, pBot + ch), new Vector2(cx + w - ch, pBot),
            };
            SolidQuad(vh, new Vector2(cx - tabW - 22f, pTop), new Vector2(cx - tabW, top), new Vector2(cx + tabW, top), new Vector2(cx + tabW + 22f, pTop), fill);
            for (int i = 0; i < pts.Length; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % pts.Length];
                GlowLine(vh, a, b, 1.6f, HudPalette.WithAlpha(line, 0.5f));
                Line(vh, a, b, 1.6f, Tint(HudPalette.WithAlpha(line, 0.85f)));
            }

            // glowing ends
            GlowLine(vh, new Vector2(cx - w + 3f, pBot + ch + 6f), new Vector2(cx - w + 3f, pTop - ch - 6f), 3f, line);
            GlowLine(vh, new Vector2(cx + w - 3f, pBot + ch + 6f), new Vector2(cx + w - 3f, pTop - ch - 6f), 3f, line);

            // heading box hanging under the centre (hexagon) with its pointer
            float hb = 58f, hh = 15f, hy = pBot - 6f;
            var hex = new[]
            {
                new Vector2(cx - hb, hy), new Vector2(cx - hb + 12f, hy + hh), new Vector2(cx + hb - 12f, hy + hh), new Vector2(cx + hb, hy),
                new Vector2(cx + hb - 12f, hy - hh), new Vector2(cx - hb + 12f, hy - hh),
            };
            var boxFill = Tint(new Color(0.02f, 0.16f, 0.2f, 0.55f));
            SolidQuad(vh, hex[0], hex[1], hex[2], hex[3], boxFill);
            SolidQuad(vh, hex[0], hex[3], hex[4], hex[5], boxFill);
            for (int i = 0; i < hex.Length; i++)
            {
                Line(vh, hex[i], hex[(i + 1) % hex.Length], 1.6f, Tint(line));
            }

            SolidQuad(vh, new Vector2(cx - 6f, hy + hh + 1f), new Vector2(cx, hy + hh + 8f), new Vector2(cx, hy + hh + 8f), new Vector2(cx + 6f, hy + hh + 1f), Tint(line));

            // accent dashes either side of the heading box and of the tab
            var dash = Tint(HudPalette.WithAlpha(line, 0.8f));
            for (int s = -1; s <= 1; s += 2)
            {
                float x0 = cx + s * (hb + 30f);
                Line(vh, new Vector2(x0, hy), new Vector2(x0 + s * 70f, hy), 3f, dash);
                Line(vh, new Vector2(x0 + s * 82f, hy), new Vector2(x0 + s * 130f, hy), 3f, dash);
                for (int k = 0; k < 3; k++)
                {
                    float tx = cx + s * (tabW + 40f + k * 9f);
                    Line(vh, new Vector2(tx, pTop + 4f), new Vector2(tx + 5f, pTop + 10f), 2.2f, dash);
                }
            }
        }
    }
}