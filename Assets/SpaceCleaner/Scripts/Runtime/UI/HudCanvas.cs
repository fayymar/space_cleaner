using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// A12 "Helmet HUD without a helmet frame": the in-game HUD is a thin digital projection on the visor — no
    /// frame, no dark corners, no big opaque panels, the centre of the screen stays free. uGUI canvas built from
    /// code, every element is a live component bound to the real game data:
    /// <list type="bullet">
    /// <item>bottom left (M14.1, owner's mock-up): "O₂", seconds and a segmented bar (<see cref="SegmentedBarGauge"/>); the return-to-capsule warning under the compass;</item>
    /// <item>left: cargo hold, vertical segmented Safety-Orange gauge, used / capacity, jetpack load;</item>
    /// <item>right: fuel for the trip home, vertical segmented Emissive-Cyan gauge, fuel / target;</item>
    /// <item>top right: sector cleanup progress (adaptive precision), whole-orbit line, drones / hazards / journal status;</item>
    /// <item>top left: credits (and components when the player has any) with a count-up on rewards;</item>
    /// <item>bottom centre: tool slots with line icons, orange active highlight, lock marks (data-driven: <see cref="GameSession.Hotbar"/>);</item>
    /// <item>centre: thin corner crosshair; under it the context prompt from <see cref="AimAdvisor"/> (name, key, action or reason);</item>
    /// <item>below centre: notifications (game messages), context hints and the first-time tutorial.</item>
    /// </list>
    /// Settings: scale, opacity, glow, animations, hints, hidden (F2). Modal screens stay in <see cref="HudView"/> (IMGUI).
    /// </summary>
    public sealed class HudCanvas : MonoBehaviour
    {
        private const float RefW = 1920f, RefH = 1080f;

        /// <summary>The HUD never spreads wider than this aspect (21:9-ish), so on 32:9 it stays near the view centre.</summary>
        public const float MaxAspect = 2.4f;

        private GameRoot _root;
        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _safe;
        private CanvasGroup _group;
        private CanvasGroup _criticalGroup;
        private Font _font, _bold;
        private readonly List<HudGraphic> _graphics = new List<HudGraphic>();
        private readonly List<RectTransform> _scaled = new List<RectTransform>();

        // oxygen (M14.1: horizontal bar, bottom left)
        private SegmentedBarGauge _o2Bar;
        private Text _o2Label, _o2Text, _o2Warning;
        private VectorIcon _o2Icon;
        private OrbitalCompass _compass;

        /// <summary>M14.1: the horizontal navigation compass at the top centre.</summary>
        public OrbitalCompass Compass => _compass;
        private float _o2Shown = 1f;
        // cargo / fuel
        private SegmentedBarGauge _cargoGauge, _fuelGauge;
        private Text _cargoLabel, _cargoValue, _cargoNote, _cargoWarning;
        private Text _fuelLabel, _fuelValue, _fuelNote;
        private VectorIcon _cargoIcon, _fuelIcon;
        private float _cargoShown, _fuelShown;
        // progress
        private Text _progressLabel, _sectorName, _sectorPercent, _orbitLine;
        private SegmentedBarGauge _progressBar;
        private float _progressShown;
        private readonly List<Text> _statusLines = new List<Text>();
        // economy
        private Text _creditsLabel, _creditsValue, _componentsValue;
        private VectorIcon _creditsIcon, _componentsIcon;
        private RectTransform _componentsRow;
        private double _creditsShown = -1;
        private long _creditsTarget;
        private float _creditsFlash;
        // tools
        private readonly List<ToolSlotView> _slots = new List<ToolSlotView>();
        private RectTransform _toolbar;
        // centre
        private CrosshairGraphic _crosshair;
        private RectTransform _promptRow;
        private Text _promptTitle, _promptDetail, _promptKey, _promptAction, _promptReason;
        private FrameGraphic _keyCap;

        /// <summary>M15.1: the prompt has no shared frame; only the key cap is boxed. Tests read the layout.</summary>
        public Text PromptTitle => _promptTitle;
        public Text PromptDetail => _promptDetail;
        public Text PromptAction => _promptAction;
        public Text PromptReason => _promptReason;
        public RectTransform PromptRow => _promptRow;
        private float _aimBlend;
        // notifications
        private RectTransform _notes;
        private readonly List<Text> _noteLines = new List<Text>();

        private readonly HintTracker _hintTracker = new HintTracker();
        private ScannerHud _scannerHud;

        /// <summary>M12: scanner indicator and markers.</summary>
        public ScannerHud ScannerHud => _scannerHud;
        private TutorialTracker _tutorial;
        private float _lookAccum;
        private Vector3 _lastFlyPos;
        private float _flown;
        private bool _collectedOnce, _recycledOnce;
        private long _lastUsedUnits;
        private long _lastFuel = -1;
        private float _appliedScale = -1f, _appliedGlow = -1f;

        /// <summary>True while the HUD content is visible (not hidden by F2 / a modal / the title screen).</summary>
        public bool ContentVisible => _safe != null && _safe.gameObject.activeSelf;

        public static HudCanvas Create(GameRoot root, Transform parent)
        {
            var go = new GameObject("HudCanvas");
            go.transform.SetParent(parent, false);
            var hud = go.AddComponent<HudCanvas>();
            hud.Build(root);
            return hud;
        }

        private sealed class ToolSlotView
        {
            public ToolKind Tool;
            public RectTransform Root;
            public FrameGraphic Frame;
            public VectorIcon Icon;
            public VectorIcon Lock;
            public Text Key;
            public Text Name;
            public float Selected;

            /// <summary>M13: cooldown / charge strip at the bottom of the slot.</summary>
            public SegmentedBarGauge Cooldown;
        }

        // ------------------------------------------------------------------ building

        private void Build(GameRoot root)
        {
            _root = root;
            UiTheme.Ensure();
            _font = UiTheme.Regular != null ? UiTheme.Regular : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _bold = UiTheme.Bold != null ? UiTheme.Bold : _font;
            _tutorial = new TutorialTracker(GameSettings.TutorialDone);

            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = -10; // IMGUI modal screens draw on top
            _canvas.pixelPerfect = false;
            _scaler = gameObject.AddComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(RefW, RefH);
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            _scaler.matchWidthOrHeight = 1f; // scale with height; wide screens get more room (clamped by _safe)

            var all = Rect("Hud", (RectTransform)transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Stretch(all);
            _safe = Rect("Safe", all, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(RefW, 0f));
            _group = _safe.gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;

            BuildOxygen();
            BuildCargo();
            BuildFuel();
            BuildProgress();
            BuildEconomy();
            BuildTools();
            BuildCentre();
            BuildNotifications();
            _compass = gameObject.AddComponent<OrbitalCompass>();
            _compass.Build(root, _safe, _scaled);
            _scannerHud = gameObject.AddComponent<ScannerHud>();
            _scannerHud.Build(root, _safe, all, _scaled);
            ApplySettings(true);
        }

        private RectTransform Group(string name, Vector2 anchor, Vector2 pos)
        {
            var g = Rect(name, _safe, anchor, anchor, pos, Vector2.zero);
            g.pivot = anchor;
            _scaled.Add(g);
            return g;
        }

        private void BuildOxygen()
        {
            // M14.1 approved layout: oxygen bottom left — label, seconds, horizontal segmented bar
            var g = Group("Oxygen", new Vector2(0f, 0f), new Vector2(48f, 36f));
            // owner's mock-up: a large cyan "O₂" on the left, the seconds on the right, the segmented bar under them
            _o2Icon = Icon("Icon", g, HudIcon.LifeSupport, new Vector2(0f, 0f), new Vector2(-400f, 44f), 1f);
            _o2Icon.enabled = false;
            _o2Label = Label("Label", g, 28, HudPalette.EmissiveCyan, TextAnchor.MiddleLeft, bold: true);
            Place(_o2Label.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 48f), new Vector2(180f, 34f), new Vector2(0f, 0.5f));
            _o2Text = Label("O2Value", g, 26, HudPalette.OffWhite, TextAnchor.MiddleRight);
            Place(_o2Text.rectTransform, new Vector2(0f, 0f), new Vector2(328f, 48f), new Vector2(200f, 32f), new Vector2(1f, 0.5f));
            var barRt = Rect("O2Bar", g, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 14f), new Vector2(328f, 12f));
            barRt.pivot = new Vector2(0f, 0.5f);
            _o2Bar = Add<SegmentedBarGauge>(barRt);
            _o2Bar.Vertical = false;
            _o2Bar.Segments = 24;
            _o2Bar.Gap = 3f;
            _o2Bar.Fill = HudPalette.EmissiveCyan;

            // critical warnings live in their own group under the compass: readable with a transparent HUD or hints off
            var crit = Rect("Critical", _safe, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -196f), Vector2.zero);
            _scaled.Add(crit);
            _criticalGroup = crit.gameObject.AddComponent<CanvasGroup>();
            _criticalGroup.ignoreParentGroups = true;
            _criticalGroup.interactable = false;
            _criticalGroup.blocksRaycasts = false;
            _o2Warning = Label("O2Warning", crit, 22, HudPalette.WarningRed, TextAnchor.MiddleCenter, bold: true);
            Place(_o2Warning.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(760f, 30f));
        }

        private void BuildCargo()
        {
            // M14.1 approved layout: cargo bottom right — label, used / capacity, horizontal segmented bar; notes above
            var g = Group("Cargo", new Vector2(1f, 0f), new Vector2(-48f, 36f));
            _cargoIcon = Icon("Icon", g, HudIcon.Cargo, new Vector2(1f, 0f), new Vector2(-318f, 44f), 18f);
            _cargoLabel = Label("Label", g, 16, HudPalette.OffWhite, TextAnchor.MiddleLeft, bold: true);
            Place(_cargoLabel.rectTransform, new Vector2(1f, 0f), new Vector2(-300f, 44f), new Vector2(160f, 22f), new Vector2(0f, 0.5f));
            _cargoValue = Label("Value", g, 24, HudPalette.OffWhite, TextAnchor.MiddleRight, bold: true);
            Place(_cargoValue.rectTransform, new Vector2(1f, 0f), new Vector2(0f, 44f), new Vector2(240f, 30f), new Vector2(1f, 0.5f));
            var gaugeRt = Rect("Gauge", g, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0f, 14f), new Vector2(328f, 12f));
            gaugeRt.pivot = new Vector2(1f, 0.5f);
            _cargoGauge = Add<SegmentedBarGauge>(gaugeRt);
            _cargoGauge.Vertical = false;
            _cargoGauge.Segments = 24;
            _cargoGauge.Gap = 3f;
            _cargoGauge.Fill = HudPalette.SafetyOrange;
            _cargoNote = Label("Jetpack", g, 15, HudPalette.Neutral, TextAnchor.MiddleRight);
            Place(_cargoNote.rectTransform, new Vector2(1f, 0f), new Vector2(0f, 72f), new Vector2(420f, 20f), new Vector2(1f, 0.5f));
            _cargoWarning = Label("Full", g, 17, HudPalette.SafetyOrange, TextAnchor.MiddleRight, bold: true);
            Place(_cargoWarning.rectTransform, new Vector2(1f, 0f), new Vector2(0f, 94f), new Vector2(460f, 22f), new Vector2(1f, 0.5f));
        }

        private void BuildFuel()
        {
            var g = Group("Fuel", new Vector2(1f, 0.5f), new Vector2(-58f, 10f));
            _fuelIcon = Icon("Icon", g, HudIcon.Fuel, new Vector2(1f, 0.5f), new Vector2(-400f, 14f), 1f);
            _fuelIcon.enabled = false;
            _fuelLabel = Label("Label", g, 17, HudPalette.OffWhite, TextAnchor.MiddleRight, bold: true);
            Place(_fuelLabel.rectTransform, new Vector2(1f, 0.5f), new Vector2(0f, 14f), new Vector2(300f, 22f), new Vector2(1f, 0.5f));
            // owner's mock-up: label, the current amount large, "/ needed" small, a short horizontal bar
            var gaugeRt = Rect("Gauge", g, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -78f), new Vector2(190f, 8f));
            gaugeRt.pivot = new Vector2(1f, 0.5f);
            _fuelGauge = Add<SegmentedBarGauge>(gaugeRt);
            _fuelGauge.Vertical = false;
            _fuelGauge.Segments = 12;
            _fuelGauge.Gap = 3f;
            _fuelGauge.Brackets = false;
            _fuelGauge.Fill = HudPalette.EmissiveCyan;
            _fuelValue = Label("Value", g, 26, HudPalette.OffWhite, TextAnchor.MiddleRight);
            Place(_fuelValue.rectTransform, new Vector2(1f, 0.5f), new Vector2(0f, -18f), new Vector2(420f, 32f), new Vector2(1f, 0.5f));
            _fuelNote = Label("Note", g, 17, HudPalette.Neutral, TextAnchor.MiddleRight);
            Place(_fuelNote.rectTransform, new Vector2(1f, 0.5f), new Vector2(0f, -50f), new Vector2(420f, 22f), new Vector2(1f, 0.5f));
        }

        private void BuildProgress()
        {
            var g = Group("Progress", new Vector2(1f, 1f), new Vector2(-48f, -38f));
            const float w = 400f;
            _progressLabel = Label("Label", g, 15, HudPalette.Neutral, TextAnchor.MiddleRight, bold: true);
            Place(_progressLabel.rectTransform, new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(w, 20f), new Vector2(1f, 1f));
            _sectorName = Label("Sector", g, 19, HudPalette.OffWhite, TextAnchor.MiddleLeft);
            Place(_sectorName.rectTransform, new Vector2(1f, 1f), new Vector2(-w, -24f), new Vector2(w - 120f, 34f), new Vector2(0f, 1f));
            _sectorPercent = Label("Percent", g, 30, HudPalette.SafetyOrange, TextAnchor.MiddleRight, bold: true);
            Place(_sectorPercent.rectTransform, new Vector2(1f, 1f), new Vector2(0f, -22f), new Vector2(200f, 36f), new Vector2(1f, 1f));
            var barRt = Rect("Bar", g, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -64f), new Vector2(w, 7f));
            barRt.pivot = new Vector2(1f, 1f);
            _progressBar = Add<SegmentedBarGauge>(barRt);
            _progressBar.Vertical = false;
            _progressBar.Segments = 40;
            _progressBar.Gap = 2f;
            _progressBar.Brackets = false;
            _progressBar.Fill = HudPalette.SafetyOrange;
            _orbitLine = Label("Orbit", g, 15, HudPalette.Neutral, TextAnchor.MiddleRight);
            Place(_orbitLine.rectTransform, new Vector2(1f, 1f), new Vector2(0f, -78f), new Vector2(w, 20f), new Vector2(1f, 1f));
            for (int i = 0; i < 5; i++)
            {
                var t = Label("Status" + i, g, 17, HudPalette.OffWhite, TextAnchor.MiddleRight);
                Place(t.rectTransform, new Vector2(1f, 1f), new Vector2(0f, -108f - i * 24f), new Vector2(560f, 22f), new Vector2(1f, 1f));
                _statusLines.Add(t);
            }
        }

        private void BuildEconomy()
        {
            var g = Group("Economy", new Vector2(0f, 1f), new Vector2(48f, -38f));
            _creditsLabel = Label("Label", g, 15, HudPalette.Neutral, TextAnchor.MiddleLeft, bold: true);
            Place(_creditsLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(300f, 20f), new Vector2(0f, 1f));
            _creditsIcon = Icon("Icon", g, HudIcon.Credits, new Vector2(0f, 1f), new Vector2(11f, -42f), 22f);
            _creditsIcon.Tone = HudPalette.HazardYellow;
            _creditsValue = Label("Value", g, 30, HudPalette.OffWhite, TextAnchor.MiddleLeft, bold: true);
            Place(_creditsValue.rectTransform, new Vector2(0f, 1f), new Vector2(32f, -24f), new Vector2(380f, 36f), new Vector2(0f, 1f));
            _componentsRow = Rect("Components", g, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -66f), new Vector2(380f, 26f));
            _componentsRow.pivot = new Vector2(0f, 1f);
            _componentsIcon = Icon("Icon", _componentsRow, HudIcon.Components, new Vector2(0f, 1f), new Vector2(11f, -13f), 18f);
            _componentsIcon.Tone = HudPalette.WarmAmber;
            _componentsValue = Label("Value", _componentsRow, 19, HudPalette.OffWhite, TextAnchor.MiddleLeft);
            Place(_componentsValue.rectTransform, new Vector2(0f, 1f), new Vector2(32f, 0f), new Vector2(340f, 26f), new Vector2(0f, 1f));
        }

        private void BuildTools()
        {
            _toolbar = Group("Tools", new Vector2(0.5f, 0f), new Vector2(0f, 34f));
            const int slots = 4; // M13: key 1 = hands, keys 2–4 = the loadout (the session fills them every frame)
            const float w = 88f, h = 70f, gap = 14f;
            float total = slots * w + (slots - 1) * gap;
            for (int i = 0; i < slots; i++)
            {
                var v = new ToolSlotView { Tool = i == 0 ? ToolKind.Hands : ToolKind.Hands };
                v.Root = Rect("Slot" + (i + 1), _toolbar, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(-total * 0.5f + i * (w + gap) + w * 0.5f, 26f), new Vector2(w, h));
                v.Root.pivot = new Vector2(0.5f, 0f);
                v.Frame = Add<FrameGraphic>(v.Root);
                v.Frame.FillAlpha = 0.28f;
                v.Icon = Icon("Icon", v.Root, HudIcon.Hands, new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), 36f);
                v.Cooldown = Add<SegmentedBarGauge>(Rect("Cooldown", v.Root, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 5f), new Vector2(-14f, 4f)));
                v.Cooldown.Segments = 8;
                v.Cooldown.Gap = 2f;
                v.Cooldown.Fill = HudPalette.EmissiveCyan;
                v.Lock = Icon("Lock", v.Root, HudIcon.Lock, new Vector2(1f, 1f), new Vector2(-14f, -14f), 13f);
                v.Lock.Stroke = 1.6f;
                v.Key = Label("Key", v.Root, 14, HudPalette.Neutral, TextAnchor.MiddleLeft, bold: true);
                Place(v.Key.rectTransform, new Vector2(0f, 1f), new Vector2(8f, -4f), new Vector2(30f, 18f), new Vector2(0f, 1f));
                v.Name = Label("Name", v.Root, 15, HudPalette.OffWhite, TextAnchor.MiddleCenter);
                Place(v.Name.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -22f), new Vector2(w + gap, 20f), new Vector2(0.5f, 0.5f));
                _slots.Add(v);
            }

            // M13: one status line of the tool in hand (only that tool's numbers, never all at once) and its gauge
            _toolStatus = Label("ToolStatus", _toolbar, 17, HudPalette.EmissiveCyan, TextAnchor.MiddleCenter);
            Place(_toolStatus.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, h + 52f), new Vector2(900f, 24f), new Vector2(0.5f, 0.5f));
            _toolGauge = Add<SegmentedBarGauge>(Rect("ToolGauge", _toolbar, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, h + 36f), new Vector2(240f, 6f)));
            _toolGauge.Segments = 20;
            _toolGauge.Gap = 2f;
            _toolGauge.Fill = HudPalette.EmissiveCyan;
            _containerLine = Label("Container", _toolbar, 16, HudPalette.OffWhite, TextAnchor.MiddleCenter);
            Place(_containerLine.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, h + 76f), new Vector2(700f, 22f), new Vector2(0.5f, 0.5f));

            // M14: one compact counter for mass collection instead of a message per piece
            _burstLine = Label("CollectBurst", _toolbar, 18, HudPalette.EmissiveCyan, TextAnchor.MiddleCenter, bold: true);
            Place(_burstLine.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, h + 100f), new Vector2(500f, 24f), new Vector2(0.5f, 0.5f));
        }

        private Text _burstLine;

        private void UpdateBurst()
        {
            int n = _root.CollectBurst;
            bool show = n >= 3; // single pickups keep the quiet look
            _burstLine.enabled = show;
            if (show)
            {
                _burstLine.text = UiText.CollectBurst(n, _root.CollectBurstUnits);
                var c = HudPalette.EmissiveCyan;
                c.a = _root.CollectBurstAlpha;
                _burstLine.color = c;
            }
        }

        private Text _toolStatus;
        private SegmentedBarGauge _toolGauge;
        private Text _containerLine;

        private ToolModule FindModule(ToolKind tool)
        {
            foreach (var m in _root.Tools.Modules)
            {
                if (m.Kind == tool)
                {
                    return m;
                }
            }

            return null;
        }

        private void UpdateToolStatus(GameSession s)
        {
            UpdateBurst();
            var current = _root.Tools != null ? _root.Tools.Current : null;
            var winch = _root.Tools != null ? _root.Tools.Module<WinchTool>() : null;
            string status = current != null && current.Kind != ToolKind.Magnet ? current.HudStatus : null; // the magnet keeps its own centre line
            if (status == null && winch != null && winch.IsHooked && current != winch)
            {
                status = winch.HudStatus; // towing while another tool is in hand
            }

            _toolStatus.enabled = !string.IsNullOrEmpty(status);
            _toolStatus.text = status ?? string.Empty;
            float gauge = current != null ? current.HudGauge : -1f;
            if (gauge < 0f && winch != null && winch.IsHooked)
            {
                gauge = winch.HudGauge;
            }

            _toolGauge.gameObject.SetActive(gauge >= 0f);
            if (gauge >= 0f)
            {
                _toolGauge.Value = gauge;
                _toolGauge.Fill = gauge > 0.85f && current is WinchTool ? HudPalette.SafetyOrange : HudPalette.EmissiveCyan;
            }

            // the container line only while it is in use (on the cable or close by)
            var c = s.Container;
            bool show = c != null && c.Place == ContainerPlace.InSpace && _root.Industry != null && _root.Industry.Container != null
                        && (c.Feeding || (winch != null && winch.IsTowingContainer)
                            || (_root.Player != null && Vector3.Distance(_root.Player.transform.position, _root.Industry.Container.transform.position) < 25f));
            _containerLine.enabled = show;
            if (show)
            {
                _containerLine.text = UiText.ContainerHud(c.Hold.UsedUnits, c.Hold.CapacityUnits, c.Feeding);
                _containerLine.color = c.Hold.IsFull ? HudPalette.SafetyOrange : HudPalette.OffWhite;
            }
        }

        private static HudIcon IconFor(ToolKind tool)
        {
            switch (tool)
            {
                case ToolKind.Magnet: return HudIcon.Magnet;
                case ToolKind.Cutter: return HudIcon.Cutter;
                case ToolKind.Winch: return HudIcon.Winch;
                case ToolKind.GravityCollector: return HudIcon.Gravity;
                case ToolKind.CaptureNet: return HudIcon.Net;
                case ToolKind.Shredder: return HudIcon.Shredder;
                default: return HudIcon.Hands;
            }
        }

        private void BuildCentre()
        {
            var c = Rect("Centre", _safe, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _scaled.Add(c);
            // M15.1: no shared frame behind the prompt (owner feedback). Readability over bright hulls comes from
            // the labels' outline + shadow; only the key cap keeps a small box.
            var ch = Rect("Crosshair", c, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            _crosshair = Add<CrosshairGraphic>(ch);
            _crosshair.GlowWidth = 4f;
            _promptTitle = Label("Title", c, PromptTitleSize, HudPalette.OffWhite, TextAnchor.MiddleCenter, bold: true);
            Place(_promptTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -46f), new Vector2(900f, 24f));
            _promptDetail = Label("Detail", c, PromptSmallSize, PromptMuted, TextAnchor.MiddleCenter);
            Place(_promptDetail.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -68f), new Vector2(900f, 20f));
            _promptRow = Rect("Action", c, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -94f), new Vector2(10f, 24f));
            var capRt = Rect("KeyCap", _promptRow, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(24f, 22f));
            capRt.pivot = new Vector2(0f, 0.5f);
            _keyCap = Add<FrameGraphic>(capRt);
            _keyCap.Chamfer = 3f;
            _keyCap.FillAlpha = 0.5f;
            _keyCap.GlowWidth = 2f;
            _promptKey = Label("Key", capRt, 14, HudPalette.OffWhite, TextAnchor.MiddleCenter, bold: true);
            Stretch(_promptKey.rectTransform);
            _promptAction = Label("Text", _promptRow, PromptActionSize, HudPalette.EmissiveCyan, TextAnchor.MiddleLeft);
            Place(_promptAction.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(700f, 24f), new Vector2(0f, 0.5f));
            _promptReason = Label("Reason", c, PromptSmallSize, PromptMuted, TextAnchor.MiddleCenter);
            Place(_promptReason.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -94f), new Vector2(900f, 22f));
        }

        /// <summary>M15.1 prompt typography (smaller than the A12 20/19/18 px).</summary>
        public const int PromptTitleSize = 17, PromptActionSize = 16, PromptSmallSize = 15;
        public static Color PromptMuted => HudPalette.WithAlpha(HudPalette.OffWhite, 0.72f);

        /// <summary>
        /// M15.1 notification layout (master plan): ordinary messages top right under the sector block (at most two,
        /// queued and merged by <see cref="NotificationQueue"/>); critical ones (death, oxygen, radiation) in the centre
        /// under the compass, next to the O₂ warning; the hint / tutorial line low in the centre like a subtitle.
        /// Persistent indicators (unread mail, purchasable upgrades) sit under the credits, top left.
        /// </summary>
        private void BuildNotifications()
        {
            _notes = Rect("Notifications", _safe, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -150f), Vector2.zero);
            _notes.pivot = new Vector2(1f, 1f);
            _scaled.Add(_notes);
            for (int i = 0; i < NotificationQueue.MaxVisible; i++)
            {
                // Art V1 wave B (board 12): every message sits on a small card (dark glass, thin edge in the message's
                // colour, a type mark on the left) so it stays readable over the bright capsule walls and the Earth.
                // Created before its line so it is drawn under it; sized to the text in UpdateNotifications.
                var card = Rect("Card" + i, _notes, Vector2.one, Vector2.one, Vector2.zero, Vector2.zero);
                card.pivot = Vector2.one;
                var frame = Add<FrameGraphic>(card);
                frame.Chamfer = 8f;
                frame.Stroke = 1.2f;
                frame.FillAlpha = 0.62f;
                frame.GlowWidth = 3f;
                var mark = Rect("Mark", card, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(7f, 0f), new Vector2(3f, -12f));
                mark.pivot = new Vector2(0f, 0.5f);
                var markImage = mark.gameObject.AddComponent<Image>();
                markImage.raycastTarget = false;
                _noteCards.Add((frame, markImage));

                var t = Label("Line" + i, _notes, 18, HudPalette.OffWhite, TextAnchor.UpperRight);
                Place(t.rectTransform, new Vector2(1f, 1f), new Vector2(0f, -i * 30f), new Vector2(NoteWidth, 24f), new Vector2(1f, 1f));
                t.horizontalOverflow = HorizontalWrapMode.Wrap; // long radio lines wrap inside the column
                t.lineSpacing = 1.05f;
                _noteLines.Add(t);
            }

            // critical lane: under the O₂ warning in the critical group (visible with hints off / a transparent HUD)
            var crit = (RectTransform)_o2Warning.transform.parent;
            // Art V1 (board 12): the critical message gets a dark card with a red edge, and the lane is 760 wide (was 900)
            // so it no longer runs under the top-right message column at 1080p
            var critCard = Rect("CriticalCard", crit, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -28f), Vector2.zero);
            critCard.pivot = new Vector2(0.5f, 1f);
            _criticalCard = Add<FrameGraphic>(critCard);
            _criticalCard.Chamfer = 10f;
            _criticalCard.Stroke = 1.6f;
            _criticalCard.FillAlpha = 0.72f;
            _criticalCard.Tone = HudPalette.WarningRed;
            _criticalNote = Label("CriticalNote", crit, 21, HudPalette.WarningRed, TextAnchor.UpperCenter, bold: true);
            Place(_criticalNote.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(CriticalWidth, 28f), new Vector2(0.5f, 1f));
            _criticalNote.horizontalOverflow = HorizontalWrapMode.Wrap;

            // subtitle lane: the hint / tutorial line, low in the centre above the tool slots
            var sub = Rect("Subtitle", _safe, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 190f), Vector2.zero);
            _scaled.Add(sub);
            _hintLine = Label("Hint", sub, 18, HudPalette.EmissiveCyan, TextAnchor.LowerCenter);
            Place(_hintLine.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(900f, 26f), new Vector2(0.5f, 0f));
            _hintLine.horizontalOverflow = HorizontalWrapMode.Wrap;

            // persistent indicators under the credits / components (top left)
            var economy = (RectTransform)_creditsValue.transform.parent;
            _mailBadge = Label("MailBadge", economy, 17, HudPalette.WarmAmber, TextAnchor.MiddleLeft, bold: true);
            Place(_mailBadge.rectTransform, new Vector2(0f, 1f), new Vector2(0f, -100f), new Vector2(420f, 22f), new Vector2(0f, 1f));
            _shopBadge = Label("ShopBadge", economy, 16, HudPalette.EmissiveCyan, TextAnchor.MiddleLeft);
            Place(_shopBadge.rectTransform, new Vector2(0f, 1f), new Vector2(0f, -124f), new Vector2(420f, 22f), new Vector2(0f, 1f));
        }

        public const float NoteWidth = 520f;

        /// <summary>
        /// Art V1: critical lane text width. Its card (text + 40) spans 600..1320 px at 1080p, the message column's cards
        /// start at 1330 px (520 + 36 wide from the 48 px margin), so the two never touch.
        /// </summary>
        public const float CriticalWidth = 680f;

        private readonly List<(FrameGraphic frame, Image mark)> _noteCards = new List<(FrameGraphic, Image)>();
        private FrameGraphic _criticalCard;
        private Text _criticalNote, _hintLine, _mailBadge, _shopBadge;
        private int _statusUsed;
        private float _badgeTimer;
        private int _purchasable;

        /// <summary>M15.1 tests: the indicator and lane labels.</summary>
        public Text MailBadge => _mailBadge;
        public Text ShopBadge => _shopBadge;
        public Text CriticalNote => _criticalNote;
        public Text HintLine => _hintLine;
        public RectTransform NotesColumn => _notes;

        // ------------------------------------------------------------------ settings

        private void ApplySettings(bool force)
        {
            float scale = GameSettings.HudScale;
            float glow = GameSettings.HudGlow;
            if (force || !Mathf.Approximately(scale, _appliedScale))
            {
                _appliedScale = scale;
                foreach (var r in _scaled)
                {
                    r.localScale = Vector3.one * scale;
                }
            }

            if (force || !Mathf.Approximately(glow, _appliedGlow))
            {
                _appliedGlow = glow;
                foreach (var g in _graphics)
                {
                    g.Glow = glow;
                }
            }

            _group.alpha = GameSettings.HudOpacity;
            _criticalGroup.alpha = Mathf.Max(0.9f, GameSettings.HudOpacity);
        }

        // ------------------------------------------------------------------ per-frame update

        // full pass D: profiler marker (development players only)
        private static readonly Unity.Profiling.ProfilerMarker PdLateMarker = new Unity.Profiling.ProfilerMarker("SC.HudCanvas.LateUpdate");

        private void LateUpdate()
        {
            using var pdLate = PdLateMarker.Auto();
            var s = _root != null ? _root.Session : null;
            if (s != null && _root.Input != null && _root.Input.Frame.HideHudPressed)
            {
                GameSettings.HudHidden = !GameSettings.HudHidden;
            }

            bool modal = _root == null || _root.IsModalOpen || _root.IsPaused;
            bool visible = s != null && !_root.TitleOpen && !modal && !GameSettings.HudHidden;
            if (_safe.gameObject.activeSelf != visible)
            {
                _safe.gameObject.SetActive(visible);
            }

            if (s == null || _root.TitleOpen || _root.IntroOpen)
            {
                _hintTracker.ResetClock(); // owner requirement 4: the tutorial starts after the intro cards
                return;
            }

            TrackTutorial(s);
            _scannerHud.Tick(visible);
            if (!visible)
            {
                return;
            }

            // keep the HUD inside a ≤ 21:9 band on very wide screens
            float canvasW = ((RectTransform)transform).rect.width;
            float canvasH = ((RectTransform)transform).rect.height;
            _safe.sizeDelta = new Vector2(Mathf.Min(canvasW, canvasH * MaxAspect), 0f);

            ApplySettings(false);
            float dt = Time.unscaledDeltaTime;
            bool anim = GameSettings.HudAnimations;
            UpdateOxygen(s, dt, anim);
            UpdateCargoFuel(s, dt, anim);
            UpdateProgress(s, dt, anim);
            UpdateEconomy(s, dt, anim);
            bool tools = !_root.IsTraveling && (_root.Player == null || !_root.Player.IsSeated);
            _toolbar.gameObject.SetActive(tools);
            if (tools)
            {
                UpdateTools(s, dt, anim);
                UpdateToolStatus(s);
            }

            UpdateCentre(s, dt, anim, tools);
            UpdateNotifications(s);
            _compass.Tick(_safe.rect.width, dt, anim);
        }

        private static float Approach(float shown, float target, float dt, bool anim, float speed = 6f)
            => anim ? Mathf.Lerp(shown, target, 1f - Mathf.Exp(-dt * speed)) : target;

        private static float Pulse(bool anim, float hz = 2.2f) => anim ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * hz * Mathf.PI * 2f) : 1f;

        private void UpdateOxygen(GameSession s, float dt, bool anim)
        {
            var status = s.Oxygen.Status;
            _o2Shown = Approach(_o2Shown, (float)s.Oxygen.Fraction, dt, anim, 5f);
            _o2Bar.Value = _o2Shown;
            _o2Label.text = "O₂";
            bool outside = !_root.PlayerInOxygenZone;
            Color tone;
            float pulse = 0f;
            switch (status)
            {
                case OxygenStatus.Critical:
                case OxygenStatus.Depleted:
                    tone = HudPalette.WarningRed;
                    pulse = outside ? Pulse(anim, 1.6f) : 0f;
                    break;
                case OxygenStatus.Warning:
                    tone = HudPalette.HazardYellow;
                    break;
                default:
                    tone = HudPalette.EmissiveCyan;
                    break;
            }

            _o2Bar.Fill = tone;
            _o2Bar.Pulse = pulse;
            _o2Label.color = tone;
            _o2Text.text = UiText.HudSeconds(s.Oxygen.Current);
            _o2Text.color = status == OxygenStatus.Normal ? HudPalette.OffWhite : tone;

            string warning = null;
            if (outside && (status == OxygenStatus.Critical || status == OxygenStatus.Depleted))
            {
                warning = UiText.HudReturnToCapsule;
            }
            else if (outside && status == OxygenStatus.Warning)
            {
                warning = UiText.HudOxygenLow;
            }

            _o2Warning.enabled = warning != null;
            if (warning != null)
            {
                _o2Warning.text = warning;
                _o2Warning.color = HudPalette.WithAlpha(tone, status == OxygenStatus.Warning ? 0.9f : 0.65f + 0.35f * Pulse(anim, 1.6f));
            }
        }

        private void UpdateCargoFuel(GameSession s, float dt, bool anim)
        {
            long used = s.Inventory.UsedUnits, cap = s.Inventory.CapacityUnits;
            float cargo = cap > 0 ? Mathf.Clamp01((float)((double)used / cap)) : 0f;
            _cargoShown = Approach(_cargoShown, cargo, dt, anim, 8f);
            _cargoGauge.Value = _cargoShown;
            bool full = s.Inventory.IsFull || (cap > 0 && used >= cap);
            _cargoGauge.Pulse = full ? Pulse(anim, 1.2f) * 0.6f : 0f;
            _cargoLabel.text = UiText.HudCargo;
            _cargoValue.text = UiText.HudCargoValue(used, cap);
            double factor = s.CargoSpeedFactor;
            _cargoNote.enabled = factor < 0.995;
            if (_cargoNote.enabled)
            {
                _cargoNote.text = UiText.HudJetpackLoad(factor);
            }

            _cargoWarning.enabled = full;
            if (full)
            {
                _cargoWarning.text = UiText.HudCargoFull;
                _cargoWarning.color = HudPalette.WithAlpha(HudPalette.SafetyOrange, 0.7f + 0.3f * Pulse(anim, 1.2f));
            }

            long fuel = s.Wallet.Fuel, target = s.Balance.FuelReturnTarget;
            float f = target > 0 ? Mathf.Clamp01((float)((double)fuel / target)) : 0f;
            _fuelShown = Approach(_fuelShown, f, dt, anim, 4f);
            _fuelGauge.Value = _fuelShown;
            _fuelLabel.text = UiText.HudFuel;
            // mock-up: "145 000" large, "/ 550 000" small under it (or the ready note)
            _fuelValue.text = fuel.ToString("N0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');
            bool ready = target > 0 && fuel >= target;
            _fuelNote.enabled = true;
            _fuelNote.text = ready ? UiText.HudFuelReady : "/ " + target.ToString("N0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');
            _fuelNote.color = ready ? HudPalette.EmissiveCyan : HudPalette.Neutral;
        }

        private void UpdateProgress(GameSession s, float dt, bool anim)
        {
            int sector = _root.CurrentSector >= 0 ? _root.CurrentSector : _root.CapsulePlace >= 0 ? _root.CapsulePlace : 0;
            double cleaned = s.GetSectorCleanedFraction(sector);
            _progressShown = Approach(_progressShown, (float)cleaned, dt, anim, 4f);
            _progressBar.Value = _progressShown;
            _progressLabel.text = UiText.HudSectorProgress;
            _sectorName.text = s.GetSectorName(sector);
            _sectorPercent.text = UiText.PercentAdaptive(cleaned);
            _orbitLine.text = UiText.HudOrbitProgress(s.CleanedFraction);

            int line = 0;
            var (_, wreckCount) = s.GetSectorWrecks(sector);
            if (wreckCount > 0)
            {
                SetStatus(line++, UiText.Wrecks(s.DestroyedWreckCountIn(sector), wreckCount), HudPalette.Neutral);
            }

            if (s.DroneCount > 0)
            {
                SetStatus(line++, UiText.DroneStatus(s.BusyDroneCount, s.DroneCount, s.DronesCanWork, _root.IsTraveling, s.DroneDeliveredUnits), HudPalette.OffWhite);
            }

            // owner requirement 11: the tracked (primary) assignment and its progress, always in view
            string tracker = UiText.QuestTracker(s);
            if (tracker != null)
            {
                SetStatus(line++, tracker, HudPalette.OffWhite);
            }

            int hazardSector = _root.CurrentSector;
            var hazardDef = s.GetSectorHazards(hazardSector);
            if (s.RadiationDose > 0 || (hazardDef != null && hazardDef.RadiationPerSecond > 0))
            {
                SetStatus(line++, UiText.Radiation(s.RadiationDose), s.RadiationWarning ? HudPalette.HazardYellow : HudPalette.OffWhite);
            }

            if (hazardDef != null && hazardDef.HasStorms)
            {
                var storm = s.GetStormState(hazardSector);
                SetStatus(line++, UiText.StormStatus(storm), storm.Phase == StormPhase.Active ? HudPalette.WarningRed : storm.Phase == StormPhase.Warning ? HudPalette.HazardYellow : HudPalette.OffWhite);
            }

            // M15.1: unread mail moved to a persistent badge under the credits (UpdateBadges)
            _statusUsed = line;
            for (; line < _statusLines.Count; line++)
            {
                _statusLines[line].enabled = false;
            }
        }

        private void SetStatus(int i, string text, Color color)
        {
            if (i >= _statusLines.Count)
            {
                return;
            }

            var t = _statusLines[i];
            t.enabled = true;
            t.text = text;
            t.color = color;
        }

        private void UpdateEconomy(GameSession s, float dt, bool anim)
        {
            _creditsLabel.text = UiText.HudCredits;
            long credits = s.Wallet.Credits;
            if (_creditsShown < 0 || !anim)
            {
                _creditsShown = credits;
            }
            else if (credits != _creditsTarget && credits > _creditsTarget)
            {
                _creditsFlash = 1f;
            }

            _creditsTarget = credits;
            double diff = credits - _creditsShown;
            if (System.Math.Abs(diff) < 0.5)
            {
                _creditsShown = credits;
            }
            else
            {
                _creditsShown += diff * (1.0 - System.Math.Exp(-dt * 7.0)) + System.Math.Sign(diff) * 0.5;
                if (System.Math.Sign(credits - _creditsShown) != System.Math.Sign(diff))
                {
                    _creditsShown = credits;
                }
            }

            _creditsFlash = Mathf.MoveTowards(_creditsFlash, 0f, dt * 1.6f);
            _creditsValue.text = UiText.Number((long)System.Math.Round(_creditsShown));
            _creditsValue.color = Color.Lerp(HudPalette.OffWhite, HudPalette.HazardYellow, _creditsFlash);
            long components = s.Wallet.Components + s.TotalResearchComponents; // M12: research components in the ship's storage
            _componentsRow.gameObject.SetActive(components > 0);
            if (components > 0)
            {
                _componentsValue.text = UiText.HudComponents + "  " + UiText.Number(components);
            }
        }

        private void UpdateTools(GameSession s, float dt, bool anim)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                var v = _slots[i];
                v.Tool = s.HotbarTool(i + 1);
                bool empty = i > 0 && v.Tool == ToolKind.Hands;
                v.Root.gameObject.SetActive(i < s.HotbarSize);
                v.Icon.Icon = IconFor(v.Tool);
                v.Icon.enabled = !empty;
                bool owned = !empty && s.OwnsTool(v.Tool);
                bool selected = !empty && s.SelectedTool == v.Tool;
                var module = !empty && _root.Tools != null ? FindModule(v.Tool) : null;
                float cd = module != null ? module.CooldownLeft : 0f;
                float total = module != null ? Mathf.Max(0.01f, s.ToolCooldown(v.Tool)) : 1f;
                v.Cooldown.gameObject.SetActive(cd > 0.01f);
                if (cd > 0.01f)
                {
                    v.Cooldown.Value = 1f - Mathf.Clamp01(cd / total);
                }
                v.Selected = anim ? Mathf.MoveTowards(v.Selected, selected ? 1f : 0f, dt * 6f) : (selected ? 1f : 0f);
                var neutral = owned ? HudPalette.Neutral : HudPalette.WithAlpha(HudPalette.OffWhite, 0.22f);
                v.Frame.Tone = Color.Lerp(neutral, HudPalette.SafetyOrange, v.Selected);
                v.Frame.Stroke = Mathf.Lerp(1.3f, 2.2f, v.Selected);
                v.Frame.Accent = v.Selected;
                v.Icon.Tone = selected ? HudPalette.OffWhite : owned ? HudPalette.WithAlpha(HudPalette.OffWhite, 0.75f) : HudPalette.WithAlpha(HudPalette.OffWhite, 0.28f);
                v.Lock.enabled = !owned;
                v.Lock.Tone = HudPalette.WithAlpha(HudPalette.OffWhite, 0.55f);
                v.Key.text = (i + 1).ToString();
                v.Key.color = selected ? HudPalette.SafetyOrange : HudPalette.Neutral;
                v.Name.text = empty ? string.Empty : UiText.ToolName(v.Tool);
                if (empty)
                {
                    v.Frame.Tone = HudPalette.WithAlpha(HudPalette.OffWhite, 0.15f);
                    v.Lock.enabled = false;
                }
                v.Name.color = selected ? HudPalette.OffWhite : owned ? HudPalette.Neutral : HudPalette.WithAlpha(HudPalette.OffWhite, 0.3f);
            }
        }

        private void UpdateCentre(GameSession s, float dt, bool anim, bool toolsVisible)
        {
            var info = toolsVisible ? AimAdvisor.Evaluate(_root) : default;
            var tools = _root.Tools;
            bool aim = info.State != AimState.None;
            _aimBlend = anim ? Mathf.MoveTowards(_aimBlend, aim ? 1f : 0f, dt * 8f) : (aim ? 1f : 0f);
            Color tone = info.State == AimState.Available ? Color.white
                : info.State == AimState.Blocked ? HudPalette.SafetyOrange
                : info.State == AimState.Info ? HudPalette.EmissiveCyan
                : new Color(1f, 1f, 1f, 0.55f);
            _crosshair.Spread = Mathf.Lerp(9f, 14f, _aimBlend);
            _crosshair.Tone = Color.Lerp(new Color(1f, 1f, 1f, 0.55f), tone, _aimBlend);
            _crosshair.gameObject.SetActive(toolsVisible);

            // cutter progress ring and magnet cone ring
            float progress = 0f;
            var point = tools != null ? tools.AimedPoint : null;
            if (toolsVisible && point != null && s.SelectedTool == ToolKind.Cutter && !s.IsPointCut(point.WreckId, point.PointIndex))
            {
                progress = (float)s.GetCutProgress(point.WreckId, point.PointIndex);
            }

            _crosshair.Progress = progress;
            bool magnet = toolsVisible && tools != null && tools.IsMagnetActive;
            _crosshair.Ring = magnet ? 0.35f + 0.65f * Pulse(anim, 1.5f) : 0f;

            // M15.1 lines under the crosshair, top to bottom, no frame: title (white / gold valuable / red hazard),
            // detail (muted, smaller), key cap + action (cyan), reason (muted) or cut progress (orange).
            float y = PromptTopY; // owner requirement 10: lower, clear of the centre of the view
            _promptTitle.enabled = aim && !string.IsNullOrEmpty(info.Title);
            _promptTitle.text = info.Title ?? string.Empty;
            _promptTitle.color = info.Tone == AimTone.Valuable ? HudPalette.HazardYellow
                : info.Tone == AimTone.Hazard ? HudPalette.WarningRed : HudPalette.OffWhite;
            if (_promptTitle.enabled)
            {
                _promptTitle.rectTransform.anchoredPosition = new Vector2(0f, y);
                y -= 22f;
            }

            _promptDetail.enabled = aim && !string.IsNullOrEmpty(info.Detail);
            _promptDetail.text = info.Detail ?? string.Empty;
            if (_promptDetail.enabled)
            {
                _promptDetail.rectTransform.anchoredPosition = new Vector2(0f, y);
                y -= 22f;
            }

            y -= 4f;
            bool action = aim && info.State == AimState.Available && !string.IsNullOrEmpty(info.Action);
            _promptRow.gameObject.SetActive(action);
            if (action)
            {
                bool hasKey = !string.IsNullOrEmpty(info.Key);
                _keyCap.gameObject.SetActive(hasKey);
                _promptKey.text = info.Key ?? string.Empty;
                _promptAction.text = info.Action;
                float capW = hasKey ? Mathf.Max(22f, _promptKey.preferredWidth + 12f) : 0f;
                ((RectTransform)_keyCap.transform).sizeDelta = new Vector2(capW, 22f);
                _keyCap.Tone = HudPalette.WithAlpha(HudPalette.OffWhite, 0.85f);
                float textW = Mathf.Min(700f, _promptAction.preferredWidth);
                float gap = hasKey ? 8f : 0f;
                _promptRow.sizeDelta = new Vector2(capW + gap + textW, 24f);
                _promptAction.rectTransform.anchoredPosition = new Vector2(capW + gap, 0f);
                _promptRow.anchoredPosition = new Vector2(0f, y);
                y -= 26f;
            }

            string reason = aim && info.State != AimState.Available ? info.Reason : null;
            if (progress > 0f)
            {
                reason = UiText.CutProgress(progress, (1.0 - progress) * s.CutSecondsFor(point.WreckId));
                _promptReason.color = HudPalette.SafetyOrange;
            }
            else
            {
                // unavailable / explanation: muted; a hazard target is the only red line
                _promptReason.color = info.Tone == AimTone.Hazard ? HudPalette.WarningRed : PromptMuted;
            }

            _promptReason.enabled = !string.IsNullOrEmpty(reason);
            _promptReason.text = reason ?? string.Empty;
            _promptReason.rectTransform.anchoredPosition = new Vector2(0f, y);
        }

        /// <summary>First prompt line under the crosshair (reference pixels at 1080p); was −46 before the owner's requirement 10.</summary>
        public const float PromptTopY = -64f;

        private readonly List<(string text, Color color, Color accent)> _lines = new List<(string, Color, Color)>();
        public const int MaxNoteLines = NotificationQueue.MaxVisible + 1; // two messages + one hint

        /// <summary>Lines on screen in the last frame (tests: never more than two messages plus one hint).</summary>
        public IReadOnlyList<string> NoteLinesShown => _shownLines;
        private readonly List<string> _shownLines = new List<string>();

        private void UpdateNotifications(GameSession s)
        {
            _lines.Clear();
            _shownLines.Clear();
            float now = Time.unscaledTime;
            // 1. game messages: the queue shows at most two. Critical ones (death, oxygen, radiation) take the centre
            // lane under the compass; the others stack in the top-right column, important ones in amber.
            var notes = _root.Notifications;
            notes.Tick(now);
            string critical = null;
            float criticalAlpha = 0f;
            foreach (var n in notes.Visible)
            {
                float a = NotificationQueue.Alpha(n, now);
                if (n.Critical && critical == null)
                {
                    critical = NotificationQueue.Display(n);
                    criticalAlpha = a;
                    continue;
                }

                _lines.Add((NotificationQueue.Display(n), HudPalette.WithAlpha(n.Important ? HudPalette.WarmAmber : HudPalette.OffWhite, a),
                    HudPalette.WithAlpha(n.Important ? HudPalette.WarmAmber : HudPalette.EmissiveCyan, a)));
            }

            _criticalNote.enabled = critical != null;
            _criticalCard.enabled = critical != null;
            if (critical != null)
            {
                _criticalNote.text = critical;
                _criticalNote.color = HudPalette.WithAlpha(HudPalette.WarningRed, criticalAlpha);
                _shownLines.Add(critical);
                float cw = Mathf.Min(CriticalWidth, _criticalNote.preferredWidth);
                float ch = Mathf.Max(28f, _criticalNote.preferredHeight);
                _criticalNote.rectTransform.sizeDelta = new Vector2(CriticalWidth, ch);
                _criticalCard.rectTransform.sizeDelta = new Vector2(cw + 40f, ch + 14f);
                _criticalCard.color = new Color(1f, 1f, 1f, criticalAlpha);
            }

            // the column starts under the sector block's status lines (their count changes with hazards, drones…)
            _notes.anchoredPosition = new Vector2(-48f, -(38f + 108f + _statusUsed * 24f + 10f) * GameSettings.HudScale);
            int column = 0;
            float y = 0f;
            for (; column < _lines.Count && column < _noteLines.Count; column++)
            {
                var t = _noteLines[column];
                t.enabled = true;
                t.text = _lines[column].text;
                t.color = _lines[column].color;
                float h = Mathf.Max(24f, t.preferredHeight);
                var r = t.rectTransform;
                r.sizeDelta = new Vector2(NoteWidth, h);
                r.anchoredPosition = new Vector2(0f, -y);

                // the card hugs the text: 14 px past its right edge, 22 px before its left edge (the type mark sits there)
                var (frame, mark) = _noteCards[column];
                var tone = _lines[column].accent;
                float a = tone.a;
                float w = Mathf.Min(NoteWidth, t.preferredWidth);
                frame.enabled = mark.enabled = true;
                frame.rectTransform.sizeDelta = new Vector2(w + 36f, h + 10f);
                frame.rectTransform.anchoredPosition = new Vector2(14f, -y + 5f);
                frame.Tone = HudPalette.WithAlpha(tone, 0.5f);
                frame.color = new Color(1f, 1f, 1f, a);
                mark.color = tone;
                y += h + 16f;
                _shownLines.Add(t.text);
            }

            for (; column < _noteLines.Count; column++)
            {
                _noteLines[column].enabled = false;
                _noteCards[column].frame.enabled = false;
                _noteCards[column].mark.enabled = false;
            }

            UpdateBadges(s);

            // 2. one hint line under the messages: magnet feedback > tutorial step > the newest context hint
            string hint = null;
            Color hintColor = HudPalette.EmissiveCyan;
            var tools = _root.Tools;
            if (tools != null && tools.IsMagnetActive && !_root.IsTraveling)
            {
                hint = UiText.MagnetStatus(tools.PulledCount);
                hintColor = HudPalette.WithAlpha(HudPalette.EmissiveCyan, 0.9f);
            }
            else if (GameSettings.HudHints)
            {
                UpdateHintTracker(s);
                var step = _tutorial.Current;
                if (step != TutorialStep.Done)
                {
                    hint = UiText.TutorialLine(step);
                }
                else
                {
                    HintKind? newest = null;
                    foreach (var kind in _hintTracker.Visible())
                    {
                        if (kind != HintKind.Menu || newest == null)
                        {
                            newest = kind; // the situation hint wins over the general "Esc — menu" one
                        }
                    }

                    if (newest.HasValue)
                    {
                        hint = UiText.ContextHint(newest.Value);
                        hintColor = HudPalette.WithAlpha(HudPalette.Neutral, _hintTracker.Alpha(newest.Value) * 0.95f);
                    }
                }
            }

            _hintLine.enabled = !string.IsNullOrEmpty(hint);
            if (_hintLine.enabled)
            {
                _hintLine.text = hint;
                _hintLine.color = hintColor;
                _shownLines.Add(hint);
            }
        }

        /// <summary>
        /// M15.1 persistent indicators: unread mail / an answer waiting (J opens the journal) and how many shop upgrades
        /// could be bought now (bought only at the ship). The purchase count is refreshed 4× a second, not per frame.
        /// </summary>
        private void UpdateBadges(GameSession s)
        {
            var story = _root.Story;
            bool mail = story != null && s.Story.Delivered.Count > 0 && (story.UnreadCount > 0 || story.PendingChoice != null);
            _mailBadge.enabled = mail;
            if (mail)
            {
                _mailBadge.text = UiText.HudMailBadge(story.UnreadCount, story.PendingChoice != null);
                float pulse = GameSettings.HudAnimations && !GameSettings.ReducedFlashes ? 0.75f + 0.25f * Pulse(true, 0.8f) : 1f;
                // owner requirement 7: an unread story / important letter shows in safety orange, ordinary mail in amber
                _mailBadge.color = HudPalette.WithAlpha(story.UnreadImportantCount > 0 ? HudPalette.SafetyOrange : HudPalette.WarmAmber, pulse);
            }

            _badgeTimer -= Time.unscaledDeltaTime;
            if (_badgeTimer <= 0f)
            {
                _badgeTimer = 0.25f;
                _purchasable = s.CountPurchasableUpgrades();
            }

            _shopBadge.enabled = _purchasable > 0;
            if (_purchasable > 0)
            {
                _shopBadge.text = UiText.HudShopBadge(_purchasable, _root.CapsulePlace == GameRoot.ShipDestination);
            }

            // the badges sit under the components row when it is shown
            float top = _componentsRow.gameObject.activeSelf ? -100f : -72f;
            _mailBadge.rectTransform.anchoredPosition = new Vector2(0f, top);
            _shopBadge.rectTransform.anchoredPosition = new Vector2(0f, mail ? top - 24f : top);
        }

        private void UpdateHintTracker(GameSession s)
        {
            var player = _root.Player;
            bool walking = player != null && player.IsGrounded;
            bool seated = player != null && player.IsSeated;
            bool eva = player != null && !_root.PlayerInOxygenZone && !walking && !seated;
            bool hasTools = s.OwnsTool(ToolKind.Magnet) || s.OwnsTool(ToolKind.Cutter);
            _hintTracker.Tick(Time.unscaledDeltaTime);
            _hintTracker.Set(HintKind.Menu, true);
            _hintTracker.Set(HintKind.Eva, eva && _tutorial.Current == TutorialStep.Done);
            _hintTracker.Set(HintKind.Walk, walking);
            _hintTracker.Set(HintKind.Tools, eva && hasTools);
            _hintTracker.Set(HintKind.CargoFull, false); // the cargo gauge shows the full-hold warning itself
            _hintTracker.Set(HintKind.Scanner, eva && _tutorial.Current == TutorialStep.Done);
            _hintTracker.Set(HintKind.ShipHub, walking && _root.CapsulePlace == GameRoot.ShipDestination);
        }

        private void TrackTutorial(GameSession s)
        {
            if (_tutorial.Current == TutorialStep.Done || _root.Player == null)
            {
                return;
            }

            if (!_tutorialChecked)
            {
                // a player continuing a run that already burned debris does not need the first-time tutorial
                _tutorialChecked = true;
                if (_root.LoadedFromSave && s.Ledger.RecycledUnits > 0)
                {
                    _tutorial.CompleteAll();
                    GameSettings.TutorialDone = _tutorial.DoneMask;
                    return;
                }
            }

            var p = _root.Player;
            var look = p.Look;
            _lookAccum += Mathf.Abs(Mathf.DeltaAngle(look.Yaw, _lastYaw)) + Mathf.Abs(look.Pitch - _lastPitch);
            _lastYaw = look.Yaw;
            _lastPitch = look.Pitch;
            Vector3 pos = p.transform.position;
            bool outside = !_root.PlayerInOxygenZone && !p.IsSeated && !_root.IsTraveling;
            if (outside && (pos - _lastFlyPos).sqrMagnitude < 25f)
            {
                _flown += (pos - _lastFlyPos).magnitude;
            }

            _lastFlyPos = pos;
            long used = s.Inventory.UsedUnits;
            if (used > _lastUsedUnits)
            {
                _collectedOnce = true;
            }

            if (_lastUsedUnits > 0 && used == 0 && s.Wallet.Fuel != _lastFuel && _lastFuel >= 0)
            {
                _recycledOnce = true;
            }

            _lastUsedUnits = used;
            _lastFuel = s.Wallet.Fuel;
            var signals = new TutorialTracker.Signals
            {
                LookDegrees = _lookAccum,
                OutsideVessels = outside,
                FlownMetres = _flown,
                Collected = _collectedOnce,
                Recycled = _recycledOnce,
            };
            if (_tutorial.Update(signals))
            {
                GameSettings.TutorialDone = _tutorial.DoneMask;
            }
        }

        private float _lastYaw, _lastPitch;
        private bool _tutorialChecked;

        // ------------------------------------------------------------------ helpers

        private T Add<T>(RectTransform r) where T : HudGraphic
        {
            var g = r.gameObject.AddComponent<T>();
            g.raycastTarget = false;
            _graphics.Add(g);
            return g;
        }

        private VectorIcon Icon(string name, RectTransform parent, HudIcon icon, Vector2 anchor, Vector2 pos, float size)
        {
            var r = Rect(name, parent, anchor, anchor, pos, new Vector2(size, size));
            r.pivot = new Vector2(0.5f, 0.5f);
            var i = Add<VectorIcon>(r);
            i.Icon = icon;
            i.Stroke = size >= 30f ? 2.4f : 1.8f;
            i.GlowWidth = 4f;
            return i;
        }

        private static RectTransform Rect(string name, RectTransform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = aMin;
            r.anchorMax = aMax;
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            return r;
        }

        private static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        private static void Place(RectTransform r, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            r.anchorMin = r.anchorMax = anchor;
            r.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            r.anchoredPosition = pos;
            r.sizeDelta = size;
        }

        private Text Label(string name, RectTransform parent, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = false)
        {
            var r = Rect(name, parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            var t = r.gameObject.AddComponent<Text>();
            t.font = bold ? _bold : _font;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = false;
            // soft dark halo instead of a panel: readable over the bright Earth, invisible over space
            // plus a thin, faint outline: the labels stay readable over the bright cabin walls and the Sun
            var outline = r.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0.02f, 0.05f, 0.45f);
            outline.effectDistance = new Vector2(1f, -1f);
            var sh = r.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0.02f, 0.05f, 0.75f);
            sh.effectDistance = new Vector2(1.5f, -1.5f);
            return t;
        }
    }

    public enum HintKind
    {
        Menu,
        Eva,
        Walk,
        Tools,
        CargoFull,

        /// <summary>M12: first time outside with the scanner (F tap / hold).</summary>
        Scanner,

        /// <summary>M12: on the ship: the strategic table and the lab.</summary>
        ShipHub,
    }

    /// <summary>
    /// Contextual control hints: a hint appears when its situation starts (e.g. first time outside), stays a
    /// few seconds and fades; it comes back only after a long cooldown. Pure presentation logic (testable).
    /// </summary>
    public sealed class HintTracker
    {
        public const float ShowSeconds = 9f;
        public const float FadeSeconds = 1.2f;
        public const float CooldownSeconds = 240f;
        public const float MenuHintSeconds = 25f;
        private static readonly int KindCount = System.Enum.GetValues(typeof(HintKind)).Length;

        private readonly float[] _shownFor = new float[KindCount];
        private readonly float[] _cooldown = new float[KindCount];
        private readonly bool[] _active = new bool[KindCount];
        private readonly bool[] _was = new bool[KindCount];
        private float _clock;

        public void ResetClock() => _clock = 0f;

        public void Tick(float dt)
        {
            _clock += dt;
            for (int i = 0; i < _shownFor.Length; i++)
            {
                if (_shownFor[i] > 0f)
                {
                    _shownFor[i] -= dt;
                }

                if (_cooldown[i] > 0f)
                {
                    _cooldown[i] -= dt;
                }
            }
        }

        public void Set(HintKind kind, bool condition)
        {
            int i = (int)kind;
            if (kind == HintKind.Menu)
            {
                _active[i] = _clock < MenuHintSeconds;
                _shownFor[i] = _active[i] ? Mathf.Max(_shownFor[i], FadeSeconds + 0.01f) : _shownFor[i];
                return;
            }

            if (condition && !_was[i] && _cooldown[i] <= 0f)
            {
                _shownFor[i] = ShowSeconds;
                _cooldown[i] = CooldownSeconds;
            }

            _was[i] = condition;
            _active[i] = condition && _shownFor[i] > 0f;
        }

        public bool IsVisible(HintKind kind) => _active[(int)kind];

        public float Alpha(HintKind kind) => Mathf.Clamp01(_shownFor[(int)kind] / FadeSeconds);

        public IEnumerable<HintKind> Visible()
        {
            for (int i = 0; i < _active.Length; i++)
            {
                if (_active[i])
                {
                    yield return (HintKind)i;
                }
            }
        }
    }
}
