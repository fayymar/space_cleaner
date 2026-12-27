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
    /// <summary>
    /// V2.2: where the compass gets its heading and targets. The legacy game and V2 share the same approved compass widget
    /// (size 88 %, the owner's SVG mock-up); only this source differs.
    /// </summary>
    public interface ICompassSource
    {
        bool CompassActive { get; }
        float Yaw { get; }
        Vector3 Eye { get; }
        void CollectTargets(Vector3 eye, List<NavTarget> into);
    }

    /// <summary>The legacy game's compass source (unchanged behaviour).</summary>
    public sealed class GameRootCompassSource : ICompassSource
    {
        private readonly GameRoot _root;

        public GameRootCompassSource(GameRoot root) => _root = root;

        public bool CompassActive => _root != null && _root.Session != null && _root.Player != null && !_root.IsTraveling;
        public float Yaw => _root.Player.Look.Yaw;
        public Vector3 Eye => _root.Player.Head != null ? _root.Player.Head.position : _root.Player.transform.position;
        public void CollectTargets(Vector3 eye, List<NavTarget> into) => NavigationTargets.Collect(_root, _root.Session, eye, into);
    }

    public sealed class OrbitalCompass : MonoBehaviour
    {
        /// <summary>Owner's reference (SVG mock-up): ±60° around the heading, the ends fade out.</summary>
        public const float HalfSpan = 60f;

        /// <summary>
        /// M15.1: base size of the compass relative to the M14.1 layout (owner: "slightly smaller", 85–90 %).
        /// The settings slider (CompassScale) multiplies it, so 100 % in the menu is this new default. Reversible.
        /// </summary>
        public const float DefaultSize = 0.88f;
        private const int Pool = 16;
        private const int TickLabels = 6;

        /// <summary>Scale of the reference mock-up (720 px wide) to the 1920 px HUD.</summary>
        private const float K = 2.4f;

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

        private ICompassSource _source;
        private RectTransform _strip;
        private CompassStripGraphic _scale;
        private CanvasGroup _group;
        private Text _heading;
        private readonly List<Text> _tickLabels = new List<Text>();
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

        // reference geometry (SVG units relative to the plate top, scaled by K)
        private static float Y(float svgY) => -(svgY - 4f) * K;

        private static readonly Color LabelTone = new Color(0.843f, 0.906f, 0.933f, 1f); // #d7e7ee

        public void Build(GameRoot root, RectTransform safe, List<RectTransform> scaled) => Build(new GameRootCompassSource(root), safe, scaled);

        public void Build(ICompassSource source, RectTransform safe, List<RectTransform> scaled)
        {
            _source = source;
            _strip = UiKit.At("OrbitalCompass", safe, new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(_width, (94f - 4f) * K), new Vector2(0.5f, 1f));
            scaled.Add(_strip);
            _group = _strip.gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;

            var scaleRt = UiKit.Rect("Scale", _strip, new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, (77f - 4f) * K), new Vector2(0.5f, 1f));
            _scale = scaleRt.gameObject.AddComponent<CompassStripGraphic>();
            _scale.HalfSpan = HalfSpan;
            _scale.Unit = K;

            for (int i = 0; i < TickLabels; i++)
            {
                var t = UiKit.Label(_strip, "Deg" + i, 21, LabelTone, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, Y(22f)), new Vector2(80f, 24f));
                _tickLabels.Add(t);
            }

            // heading: orange readout above the orange pointer (reference: "035°" over a small down triangle)
            _heading = UiKit.Label(_strip, "Heading", 19, HudPalette.SafetyOrange, TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, Y(6f)), new Vector2(110f, 22f), bold: true);
            AddShadow(_heading);

            for (int i = 0; i < Pool; i++)
            {
                var r = UiKit.At("Marker" + i, _strip, new Vector2(0.5f, 1f), new Vector2(0f, MarkerY), new Vector2(24f, 24f), new Vector2(0.5f, 0.5f));
                var v = new MarkerView { Root = r };
                v.Icon = UiKit.Icon(r, "Icon", HudIcon.Cluster, new Vector2(0.5f, 0.5f), Vector2.zero, 22f, HudPalette.SafetyOrange);
                v.Icon.Stroke = 2f;
                v.Vertical = UiKit.Icon(r, "Vertical", HudIcon.ChevronUp, new Vector2(0.5f, 0.5f), new Vector2(17f, 9f), 9f, HudPalette.OffWhite);
                v.Vertical.Stroke = 2f;
                v.Edge = UiKit.Icon(r, "Edge", HudIcon.Arrow, new Vector2(0.5f, 0.5f), Vector2.zero, 12f, HudPalette.OffWhite);
                v.Sub = UiKit.Label(r, "Sub", 18, HudPalette.OffWhite, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -16f * K * 0.95f), new Vector2(160f, 22f));
                v.Label = UiKit.Label(r, "Label", 16, HudPalette.OffWhite, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -16f * K * 0.95f - 20f), new Vector2(220f, 20f), bold: true);
                v.Merged = UiKit.Label(r, "Merged", 14, HudPalette.Neutral, TextAnchor.MiddleLeft, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(28f, 2f), new Vector2(40f, 16f));
                AddShadow(v.Label);
                AddShadow(v.Sub);
                r.gameObject.SetActive(false);
                _views.Add(v);
            }
        }

        /// <summary>Marker band: right under the baseline (reference y 49).</summary>
        private static readonly float MarkerY = Y(49f);
        private static void AddShadow(Text t)
        {
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0.02f, 0.05f, 0.85f);
            sh.effectDistance = new Vector2(1.2f, -1.2f);
        }

        /// <summary>Called by the HUD every visible frame.</summary>
        public void Tick(float safeWidth, float dt, bool anim)
        {
            bool on = _source != null && _source.CompassActive && GameSettings.CompassEnabled;
            if (_strip.gameObject.activeSelf != on)
            {
                _strip.gameObject.SetActive(on);
            }

            if (!on)
            {
                return;
            }

            // 50–60 % of the HUD band; the band itself is clamped to 21:9 on ultrawide screens
            float w = Mathf.Clamp(safeWidth * 0.5f, 640f, 1000f); // reference: 60 % of the mock-up; the corners stay free at 16:9
            if (!Mathf.Approximately(w, _width))
            {
                _width = w;
                _strip.sizeDelta = new Vector2(w, _strip.sizeDelta.y);
            }

            _strip.localScale = Vector3.one * GameSettings.HudScale * GameSettings.CompassScale * DefaultSize;
            _group.alpha = GameSettings.CompassOpacity;

            Heading = CompassMath.Wrap360(_source.Yaw);
            _scale.Heading = Heading;
            string h = CompassMath.HeadingText(Heading);
            if (h != _lastHeading)
            {
                _lastHeading = h;
                _heading.text = h;
            }

            UpdateTickLabels();
            _rebuildTimer -= dt;
            Vector3 eye = _source.Eye;
            if (_rebuildTimer <= 0f)
            {
                _rebuildTimer = 0.25f;
                _source.CollectTargets(eye, _targets);
            }

            // placement every frame (cheap: a few dozen targets) so markers follow the turn smoothly
            // the heading box owns the centre of the marker band: markers within its width are lifted aside by the layout
            CompassMath.Place(eye.ToFloat3(), Heading, _targets, HalfSpan, GameSettings.CompassRange, 26f / ScaleHalfWidth, 230f / ScaleHalfWidth, 12, _placed);
            UpdateMarkers(dt, anim);
        }

        private float ScaleHalfWidth => _width * 0.5f;

        /// <summary>Reference fade at the ends: full up to ~48°, gone at 61°.</summary>
        public static float EdgeFade(float rel) => Mathf.Clamp01((61f - Mathf.Abs(rel)) / 12.5f);

        private void UpdateTickLabels()
        {
            float hw = ScaleHalfWidth;
            int used = 0;
            float first = Mathf.Ceil((Heading - HalfSpan) / 30f) * 30f;
            for (float a = first; a <= Heading + HalfSpan + 0.01f && used < _tickLabels.Count; a += 30f)
            {
                float rel = a - Heading;
                var t = _tickLabels[used++];
                t.enabled = true;
                t.rectTransform.anchoredPosition = new Vector2(rel / HalfSpan * hw, Y(22f));
                t.text = CompassMath.HeadingText(a).TrimEnd('°');
                t.color = HudPalette.WithAlpha(LabelTone, EdgeFade(rel));
            }

            for (int i = used; i < _tickLabels.Count; i++)
            {
                _tickLabels[i].enabled = false;
            }
        }
        private readonly List<int> _order = new List<int>();
        private readonly List<Vector2> _subX = new List<Vector2>();
        private System.Comparison<int> _byPriority;

        private void UpdateMarkers(float dt, bool anim)
        {
            // keep each target's widget (stable key) so it fades instead of popping
            foreach (var v in _views)
            {
                v.Key = v.Root.gameObject.activeSelf ? v.Key : long.MinValue;
            }

            VisibleMarkers = 0;
            var used = new bool[_views.Count];
            // M14.1: the most important targets claim their distance text first; a lower one next to it shows the icon only
            _order.Clear();
            for (int i = 0; i < _placed.Count; i++)
            {
                _order.Add(i);
            }

            _byPriority ??= (a, b) => _placed[b].Priority.CompareTo(_placed[a].Priority);
            _order.Sort(_byPriority);
            _subX.Clear();
            for (int oi = 0; oi < _order.Count; oi++)
            {
                var p = _placed[_order[oi]];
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
            float x = p.X * (ScaleHalfWidth - 16f);
            v.Root.anchoredPosition = new Vector2(x, MarkerY);
            v.Icon.Icon = IconOf(p.Target.Kind);
            Color tone = ToneOf(p.Target.Kind);
            bool urgent = p.Target.Urgent;
            float pulse = urgent && anim ? 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 3.2f) : 1f;
            v.Icon.Tone = urgent ? HudPalette.WithAlpha(HudPalette.WarningRed, pulse) : tone;
            float size = p.Target.Kind == NavTargetKind.Capsule ? (urgent ? 28f : 22f) : p.Priority >= 70 ? 21f : 19f;
            v.Icon.rectTransform.sizeDelta = new Vector2(size, size);

            bool above = p.Elevation > CompassMath.VerticalThreshold, below = p.Elevation < -CompassMath.VerticalThreshold;
            v.Vertical.enabled = above || below;
            if (above || below)
            {
                v.Vertical.Icon = above ? HudIcon.ChevronUp : HudIcon.ChevronDown;
                v.Vertical.rectTransform.anchoredPosition = new Vector2(17f, above ? 8f : -8f);
                v.Vertical.Tone = tone;
            }

            v.Edge.enabled = p.Pinned;
            if (p.Pinned)
            {
                v.Edge.rectTransform.anchoredPosition = new Vector2(p.X < 0 ? -16f : 16f, 0f);
                v.Edge.rectTransform.localRotation = Quaternion.Euler(0f, 0f, p.X < 0 ? 90f : -90f);
                v.Edge.Tone = tone;
            }

            // reference: icon + distance in the icon's colour; a name only for the selected target / an urgent capsule
            bool centred = Mathf.Abs(p.X) < 0.07f;
            string label = p.ShowLabel && (p.Target.Kind == NavTargetKind.Selected || urgent || centred) ? p.Target.Label : null;
            Set(v.Label, ref v.LastLabel, label);
            v.Label.color = urgent ? HudPalette.WarningRed : tone;
            string sub = null;
            if (GameSettings.CompassDistances)
            {
                sub = UiText.NavigationDistance(p.Distance);
                if (p.Target.Kind == NavTargetKind.Cluster && p.Target.Remaining >= 0f && centred)
                {
                    sub += " · " + UiText.CompassCleared(1f - p.Target.Remaining);
                }

                float half = centred ? 95f : 38f;
                foreach (var o in _subX)
                {
                    if (Mathf.Abs(o.x - x) < o.y + half + 6f)
                    {
                        sub = null;
                        break;
                    }
                }

                if (sub != null)
                {
                    _subX.Add(new Vector2(x, half));
                }
            }

            Set(v.Sub, ref v.LastSub, sub);
            v.Sub.color = urgent ? HudPalette.WarningRed : tone;
            v.Label.rectTransform.anchoredPosition = new Vector2(0f, sub != null ? -16f * K * 0.95f - 20f : -16f * K * 0.95f);
            Set(v.Merged, ref v.LastMerged, p.Merged > 0 ? "+" + p.Merged : null);
            v.Alpha = anim ? Mathf.MoveTowards(v.Alpha, 1f, dt * 5f) : 1f;
            SetAlpha(v, v.Alpha * (p.Pinned ? 1f : Mathf.Max(0.35f, EdgeFade(p.X * HalfSpan))));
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
                case NavTargetKind.Component: return HudIcon.Chip;
                case NavTargetKind.Experimental: return HudIcon.Diamond;
                case NavTargetKind.Selected: return HudIcon.Target;
                case NavTargetKind.Beacon: return HudIcon.Beacon;
                case NavTargetKind.Station: return HudIcon.Station;
                case NavTargetKind.Vessel: return HudIcon.Vessel;
                case NavTargetKind.Hazard: return HudIcon.Warning;
                case NavTargetKind.Story: return HudIcon.Data;
                case NavTargetKind.Quest: return HudIcon.Map;
                case NavTargetKind.Signal: return HudIcon.Scanner;
                case NavTargetKind.Site: return HudIcon.Diamond;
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
                case NavTargetKind.Quest:
                case NavTargetKind.Site:
                    return HudPalette.OffWhite;
                case NavTargetKind.Signal:
                    return HudPalette.EmissiveCyan;
                default:
                    return HudPalette.WarningRed;
            }
        }
    }

    /// <summary>
    /// The compass of the owner's SVG mock-up: a faint dark plate, a cyan baseline fading at both ends, a tick every 5°
    /// (taller every 15°, tallest every 30° with the degree label above), the ends fading out, and the orange heading
    /// pointer at the top centre. Geometry in mock-up units × <see cref="Unit"/>.
    /// </summary>
    public sealed class CompassStripGraphic : HudGraphic
    {
        private float _heading;

        public float HalfSpan { get; set; } = 60f;

        /// <summary>Pixels per mock-up unit.</summary>
        public float Unit { get; set; } = 2.4f;

        public float Heading { get => _heading; set => SetDirty(ref _heading, Mathf.Round(value * 4f) / 4f); }

        private static readonly Color Plate = new Color(0.02f, 0.047f, 0.082f, 0.65f);   // #050c15 @ .65
        private static readonly Color Major = new Color(0.8f, 0.89f, 0.93f, 1f);         // #cce3ed
        private static readonly Color Minor = new Color(0.384f, 0.49f, 0.565f, 1f);      // #627d90

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            float u = Unit, cx = r.center.x, w = r.width * 0.5f, top = r.yMax;
            float Y(float svgY) => top - (svgY - 4f) * u;

            // plate (rounded by a small chamfer), from y 12 to 77 of the mock-up
            float pt = Y(12f), pb = Y(77f), ch = 5f * u * 0.6f;
            var plate = Tint(Plate);
            SolidQuad(vh, new Vector2(cx - w + ch, pb), new Vector2(cx - w, pb + ch), new Vector2(cx + w, pb + ch), new Vector2(cx + w - ch, pb), plate);
            SolidQuad(vh, new Vector2(cx - w, pb + ch), new Vector2(cx - w, pt - ch), new Vector2(cx + w, pt - ch), new Vector2(cx + w, pb + ch), plate);
            SolidQuad(vh, new Vector2(cx - w, pt - ch), new Vector2(cx - w + ch, pt), new Vector2(cx + w - ch, pt), new Vector2(cx + w, pt - ch), plate);

            // baseline: cyan, transparent at the ends, 0.65 between 20 % and 80 %
            float by = Y(40f);
            int seg = 20;
            for (int i = 0; i < seg; i++)
            {
                float a0 = (float)i / seg, a1 = (float)(i + 1) / seg, m = (a0 + a1) * 0.5f;
                float alpha = m < 0.2f ? m / 0.2f * 0.65f : m > 0.8f ? (1f - m) / 0.2f * 0.65f : 0.65f;
                Line(vh, new Vector2(cx - w + a0 * 2f * w, by), new Vector2(cx - w + a1 * 2f * w, by), 0.6f * u, Tint(HudPalette.WithAlpha(HudPalette.EmissiveCyan, alpha)));
            }

            // ticks every 5°: 3 units, 7 every 15°, 10 every 30° (drawn upwards), faded towards the ends
            float first = Mathf.Ceil((_heading - HalfSpan) / 5f) * 5f;
            for (float a = first; a <= _heading + HalfSpan + 0.01f; a += 5f)
            {
                float rel = a - _heading;
                float x = cx + rel / HalfSpan * w;
                int deg = Mathf.RoundToInt(CompassMath.Wrap360(a)) % 360;
                bool major = deg % 30 == 0, mid = !major && deg % 15 == 0;
                float len = (major ? 10f : mid ? 7f : 3f) * u;
                var c = HudPalette.WithAlpha(major ? Major : Minor, OrbitalCompass.EdgeFade(rel));
                Line(vh, new Vector2(x, by), new Vector2(x, by + len), 0.55f * u, Tint(c)); // M15.1: thinner (was 0.8u)
            }

            // heading pointer: orange triangle pointing down at the centre (mock-up 356..364, 17..23)
            var orange = Tint(HudPalette.SafetyOrange);
            var p0 = new Vector2(cx - 4f * u, Y(17f));
            var p1 = new Vector2(cx + 4f * u, Y(17f));
            var p2 = new Vector2(cx, Y(23f));
            SolidQuad(vh, p0, p1, p2, p2, orange);
        }
    }
}