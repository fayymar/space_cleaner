using System.Collections.Generic;
using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.2: the APPROVED V1 HUD (docs/ORBITAL_COMPASS.md, the owner's SVG mock-up), built from the same widgets with the same
    /// positions, sizes, fonts and colours, fed with V2 data. No minimap and no radar (owner, 21.12.2026). Layout:
    /// <list type="bullet">
    /// <item>top centre: the horizontal Orbital Compass at 88 % (ship, recycler, containers; the last objects after 95 %);</item>
    /// <item>top left: credits (count-up on rewards), credits per minute;</item>
    /// <item>top right: junkyard cleanup "25 000 / 100 000 — 25.00%", bar, objects per minute, automation share;</item>
    /// <item>right: fuel for the trip home (value, "/ tank", short bar);</item>
    /// <item>bottom left: "[F] SCANNER · READY" over the large "O₂", seconds and the segmented bar;</item>
    /// <item>bottom centre: tool slots 1–6 with line icons, orange active frame, lock marks, the recharge ring of the selected slot (HUD-02 A); the tool's own hold above them;</item>
    /// <item>bottom right: the backpack in PIECES "18 / 50 шт." and its segmented bar;</item>
    /// <item>centre: the thin corner crosshair and the frameless prompt (name, key cap, action, reason);</item>
    /// <item>notifications top right (cards, at most two), critical lane under the compass, the hint / tutorial line low in the centre.</item>
    /// </list>
    /// Settings (scale, opacity, glow, hidden by F2) are the V1 ones.
    /// </summary>
    public sealed class V2HudCanvas : MonoBehaviour
    {
        private const float RefW = 1920f, RefH = 1080f;

        private V2Root _root;
        private RectTransform _safe;
        private CanvasGroup _group, _criticalGroup;
        private Font _font, _bold;
        private readonly List<HudGraphic> _graphics = new List<HudGraphic>();
        private readonly List<RectTransform> _scaled = new List<RectTransform>();
        private OrbitalCompass _compass;
        private float _appliedScale = -1f, _appliedGlow = -1f;

        // oxygen
        private SegmentedBarGauge _o2Bar;
        private Text _o2Label, _o2Text, _o2Warning, _scanLine;
        private float _o2Shown = 1f;
        // backpack
        private SegmentedBarGauge _packGauge;
        private Text _packLabel, _packValue, _packWarning;
        private float _packShown;
        // fuel
        private SegmentedBarGauge _fuelGauge;
        private Text _fuelLabel, _fuelValue, _fuelNote;
        private float _fuelShown;
        // progress
        private Text _progressLabel, _progressValue, _progressPercent;
        private SegmentedBarGauge _progressBar;
        private readonly List<Text> _statusLines = new List<Text>();
        private float _progressShown;
        // economy
        private Text _creditsLabel, _creditsValue, _creditsRate, _ticker, _pickupNumber;
        private double _tickerShown, _tickerFuelShown;
        private VectorIcon _creditsIcon;
        private double _creditsShown = -1;
        private long _creditsTarget;
        private float _creditsFlash;
        // tools
        private sealed class Slot
        {
            public RectTransform Root;
            public FrameGraphic Frame;
            public VectorIcon Icon;
            public Text Key, Name, Seconds;
            public CooldownRing Ring;
            public int ShownSeconds = -1;
            public float Selected;
        }

        private readonly List<Slot> _slots = new List<Slot>();
        private RectTransform _toolbar;
        private Text _toolStatus;
        private SegmentedBarGauge _toolGauge;
        // centre
        private CrosshairGraphic _crosshair;
        private Text _promptTitle, _promptDetail, _promptKey, _promptAction, _promptReason;
        private RectTransform _promptRow;
        private FrameGraphic _keyCap;
        private float _aimBlend;
        // notifications
        private RectTransform _notes;
        private readonly List<Text> _noteLines = new List<Text>();
        private readonly List<(FrameGraphic frame, Image mark)> _noteCards = new List<(FrameGraphic, Image)>();
        private FrameGraphic _criticalCard;
        private Text _criticalNote, _hintLine;
        private int _statusUsed;

        // cached strings (rebuilt only when the value changes: the HUD must not allocate every frame)
        private int _cBurned = -1, _cTotal = -1, _cPack = -1, _cPackCap = -1, _cO2 = -1;
        private long _cCpm = -1, _cIdsMin = -1, _cFuel = -1;
        private bool _cEn;

        public const float NoteWidth = 520f;
        public const float CriticalWidth = 680f;
        public const float PromptTopY = -64f;

        /// <summary>Tests and captures read these.</summary>
        public OrbitalCompass Compass => _compass;
        public Text ProgressValue => _progressValue;
        public Text BackpackValue => _packValue;
        public Text HintLine => _hintLine;
        public Text PromptAction => _promptAction;
        public bool ContentVisible => _safe != null && _safe.gameObject.activeSelf;

        public static V2HudCanvas Create(V2Root root, Transform parent)
        {
            var go = new GameObject("V2HudCanvas");
            go.transform.SetParent(parent, false);
            var hud = go.AddComponent<V2HudCanvas>();
            hud.Build(root);
            return hud;
        }

        // ------------------------------------------------------------------ building

        private void Build(V2Root root)
        {
            _root = root;
            UiTheme.Ensure();
            _font = UiTheme.Regular != null ? UiTheme.Regular : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _bold = UiTheme.Bold != null ? UiTheme.Bold : _font;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -10; // IMGUI modal screens draw on top
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RefW, RefH);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            var all = Rect("Hud", (RectTransform)transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            Stretch(all);
            _safe = Rect("Safe", all, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(RefW, 0f));
            _group = _safe.gameObject.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;

            BuildOxygen();
            BuildBackpack();
            BuildFuel();
            BuildProgress();
            BuildEconomy();
            BuildTools();
            BuildCentre();
            BuildNotifications();
            _compass = gameObject.AddComponent<OrbitalCompass>();
            _compass.Build(new V2CompassSource(root), _safe, _scaled);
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
            var g = Group("Oxygen", new Vector2(0f, 0f), new Vector2(48f, 36f));
            // mock-up: "[F] SCANNER · READY" above, a large cyan "O₂" on the left, the seconds on the right, the segmented bar
            _scanLine = Label("Scanner", g, 15, HudPalette.EmissiveCyan, TextAnchor.MiddleLeft);
            Place(_scanLine.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 82f), new Vector2(360f, 20f), new Vector2(0f, 0.5f));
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

            var crit = Rect("Critical", _safe, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -196f), Vector2.zero);
            _scaled.Add(crit);
            _criticalGroup = crit.gameObject.AddComponent<CanvasGroup>();
            _criticalGroup.ignoreParentGroups = true;
            _criticalGroup.interactable = false;
            _criticalGroup.blocksRaycasts = false;
            _o2Warning = Label("O2Warning", crit, 22, HudPalette.WarningRed, TextAnchor.MiddleCenter, bold: true);
            Place(_o2Warning.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(760f, 30f));
        }

        private void BuildBackpack()
        {
            var g = Group("Backpack", new Vector2(1f, 0f), new Vector2(-48f, 36f));
            Icon("Icon", g, HudIcon.Cargo, new Vector2(1f, 0f), new Vector2(-318f, 44f), 18f);
            _packLabel = Label("Label", g, 16, HudPalette.SafetyOrange, TextAnchor.MiddleLeft, bold: true);
            Place(_packLabel.rectTransform, new Vector2(1f, 0f), new Vector2(-300f, 44f), new Vector2(160f, 22f), new Vector2(0f, 0.5f));
            _packValue = Label("Value", g, 24, HudPalette.OffWhite, TextAnchor.MiddleRight, bold: true);
            Place(_packValue.rectTransform, new Vector2(1f, 0f), new Vector2(0f, 44f), new Vector2(240f, 30f), new Vector2(1f, 0.5f));
            var gaugeRt = Rect("Gauge", g, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0f, 14f), new Vector2(328f, 12f));
            gaugeRt.pivot = new Vector2(1f, 0.5f);
            _packGauge = Add<SegmentedBarGauge>(gaugeRt);
            _packGauge.Vertical = false;
            _packGauge.Segments = 24;
            _packGauge.Gap = 3f;
            _packGauge.Fill = HudPalette.SafetyOrange;
            _packWarning = Label("Full", g, 17, HudPalette.SafetyOrange, TextAnchor.MiddleRight, bold: true);
            Place(_packWarning.rectTransform, new Vector2(1f, 0f), new Vector2(0f, 74f), new Vector2(460f, 22f), new Vector2(1f, 0.5f));
        }

        private void BuildFuel()
        {
            var g = Group("Fuel", new Vector2(1f, 0.5f), new Vector2(-58f, 10f));
            _fuelLabel = Label("Label", g, 17, HudPalette.OffWhite, TextAnchor.MiddleRight, bold: true);
            Place(_fuelLabel.rectTransform, new Vector2(1f, 0.5f), new Vector2(0f, 14f), new Vector2(300f, 22f), new Vector2(1f, 0.5f));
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
            _progressValue = Label("Count", g, 19, HudPalette.OffWhite, TextAnchor.MiddleLeft);
            Place(_progressValue.rectTransform, new Vector2(1f, 1f), new Vector2(-w, -24f), new Vector2(w - 110f, 34f), new Vector2(0f, 1f));
            _progressPercent = Label("Percent", g, 30, HudPalette.SafetyOrange, TextAnchor.MiddleRight, bold: true);
            Place(_progressPercent.rectTransform, new Vector2(1f, 1f), new Vector2(0f, -22f), new Vector2(200f, 36f), new Vector2(1f, 1f));
            var barRt = Rect("Bar", g, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -64f), new Vector2(w, 7f));
            barRt.pivot = new Vector2(1f, 1f);
            _progressBar = Add<SegmentedBarGauge>(barRt);
            _progressBar.Vertical = false;
            _progressBar.Segments = 40;
            _progressBar.Gap = 2f;
            _progressBar.Brackets = false;
            _progressBar.Fill = HudPalette.SafetyOrange;
            for (int i = 0; i < 5; i++)
            {
                var t = Label("Status" + i, g, 16, HudPalette.Neutral, TextAnchor.MiddleRight);
                Place(t.rectTransform, new Vector2(1f, 1f), new Vector2(0f, -80f - i * 22f), new Vector2(560f, 20f), new Vector2(1f, 1f));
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
            _creditsRate = Label("Rate", g, 16, HudPalette.Neutral, TextAnchor.MiddleLeft);
            Place(_creditsRate.rectTransform, new Vector2(0f, 1f), new Vector2(0f, -66f), new Vector2(380f, 22f), new Vector2(0f, 1f));
            _ticker = Label("Ticker", g, 17, new Color(0.45f, 0.86f, 0.5f), TextAnchor.MiddleLeft, bold: true);
            Place(_ticker.rectTransform, new Vector2(0f, 1f), new Vector2(0f, -90f), new Vector2(420f, 22f), new Vector2(0f, 1f));
        }

        public static HudIcon IconFor(V2Tool t)
        {
            switch (t)
            {
                case V2Tool.Gravity: return HudIcon.Gravity;
                case V2Tool.Net: return HudIcon.Net;
                case V2Tool.Graviton: return HudIcon.Graviton;
                case V2Tool.Phase: return HudIcon.PhaseNet;
                case V2Tool.Relay: return HudIcon.Relay;
                default: return HudIcon.Hands;
            }
        }

        private void BuildTools()
        {
            _toolbar = Group("Tools", new Vector2(0.5f, 0f), new Vector2(0f, 34f));
            const int slots = V2Root.ToolCount;
            const float w = SlotWidth, h = 70f, gap = SlotGap;
            for (int i = 0; i < slots; i++)
            {
                var v = new Slot();
                v.Root = Rect("Slot" + (i + 1), _toolbar, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 26f), new Vector2(w, h));
                v.Root.pivot = new Vector2(0.5f, 0f);
                v.Frame = Add<FrameGraphic>(v.Root);
                v.Frame.FillAlpha = 0.28f;
                v.Icon = Icon("Icon", v.Root, IconFor((V2Tool)i), new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), 36f);
                v.Ring = Add<CooldownRing>(Rect("Cooldown", v.Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(60f, 60f)));
                v.Ring.gameObject.SetActive(false);
                v.Seconds = Label("Seconds", v.Root, 20, HudPalette.OffWhite, TextAnchor.MiddleCenter, bold: true);
                Place(v.Seconds.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(60f, 26f));
                v.Seconds.enabled = false;
                v.Key = Label("Key", v.Root, 14, HudPalette.Neutral, TextAnchor.MiddleLeft, bold: true);
                Place(v.Key.rectTransform, new Vector2(0f, 1f), new Vector2(8f, -4f), new Vector2(30f, 18f), new Vector2(0f, 1f));
                v.Name = Label("Name", v.Root, 15, HudPalette.OffWhite, TextAnchor.MiddleCenter);
                Place(v.Name.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -22f), new Vector2(w + gap, 20f), new Vector2(0.5f, 0.5f));
                _slots.Add(v);
            }

            // the tool in hand's own hold or reload (only that tool's numbers) and its gauge
            _toolStatus = Label("ToolStatus", _toolbar, 17, HudPalette.EmissiveCyan, TextAnchor.MiddleCenter);
            Place(_toolStatus.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, h + 52f), new Vector2(900f, 24f), new Vector2(0.5f, 0.5f));
            _toolGauge = Add<SegmentedBarGauge>(Rect("ToolGauge", _toolbar, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, h + 36f), new Vector2(240f, 6f)));
            _toolGauge.Segments = 20;
            _toolGauge.Gap = 2f;
            _toolGauge.Fill = HudPalette.EmissiveCyan;
        }

        private void BuildCentre()
        {
            var c = Rect("Centre", _safe, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _scaled.Add(c);
            var ch = Rect("Crosshair", c, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10f, 10f));
            _crosshair = Add<CrosshairGraphic>(ch);
            _crosshair.GlowWidth = 4f;
            _promptTitle = Label("Title", c, 17, HudPalette.OffWhite, TextAnchor.MiddleCenter, bold: true);
            Place(_promptTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -46f), new Vector2(900f, 24f));
            _promptDetail = Label("Detail", c, 15, HudPalette.WithAlpha(HudPalette.OffWhite, 0.72f), TextAnchor.MiddleCenter);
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
            _promptAction = Label("Text", _promptRow, 16, HudPalette.EmissiveCyan, TextAnchor.MiddleLeft);
            Place(_promptAction.rectTransform, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(700f, 24f), new Vector2(0f, 0.5f));
            _pickupNumber = Label("PickupNumber", c, 26, HudPalette.OffWhite, TextAnchor.MiddleLeft, bold: true);
            Place(_pickupNumber.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(46f, 30f), new Vector2(120f, 24f), new Vector2(0f, 0.5f));
            _pickupNumber.enabled = false;
            _promptReason = Label("Reason", c, 15, HudPalette.WithAlpha(HudPalette.OffWhite, 0.72f), TextAnchor.MiddleCenter);
            Place(_promptReason.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -94f), new Vector2(900f, 22f));
        }

        private void BuildNotifications()
        {
            _notes = Rect("Notifications", _safe, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -150f), Vector2.zero);
            _notes.pivot = new Vector2(1f, 1f);
            _scaled.Add(_notes);
            for (int i = 0; i < V2Messages.MaxVisible; i++)
            {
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
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
                t.lineSpacing = 1.05f;
                _noteLines.Add(t);
            }

            var crit = (RectTransform)_o2Warning.transform.parent;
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

            var sub = Rect("Subtitle", _safe, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 190f), Vector2.zero);
            _scaled.Add(sub);
            _hintLine = Label("Hint", sub, 18, HudPalette.EmissiveCyan, TextAnchor.LowerCenter);
            Place(_hintLine.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(900f, 26f), new Vector2(0.5f, 0f));
            _hintLine.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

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

        // ------------------------------------------------------------------ per frame

        private static readonly Unity.Profiling.ProfilerMarker LateMarker = new Unity.Profiling.ProfilerMarker("SC.V2HudCanvas.LateUpdate");

        private void LateUpdate()
        {
            using var m = LateMarker.Auto();
            if (_root == null || _root.Game == null)
            {
                return;
            }

            if (_root.Input != null && _root.Input.Frame.HideHudPressed)
            {
                GameSettings.HudHidden = !GameSettings.HudHidden;
            }

            bool visible = !_root.IsModalOpen && !GameSettings.HudHidden;
            if (_safe.gameObject.activeSelf != visible)
            {
                _safe.gameObject.SetActive(visible);
            }

            if (!visible)
            {
                return;
            }

            float canvasW = ((RectTransform)transform).rect.width, canvasH = ((RectTransform)transform).rect.height;
            _safe.sizeDelta = new Vector2(Mathf.Min(canvasW, canvasH * HudCanvas.MaxAspect), 0f);
            ApplySettings(false);
            float dt = Time.unscaledDeltaTime;
            bool anim = GameSettings.HudAnimations;
            if (UiText.En != _cEn)
            {
                _cEn = UiText.En;
                _cBurned = _cPack = _cO2 = -1;
                _cCpm = _cIdsMin = _cFuel = -1;
            }

            UpdateOxygen(dt, anim);
            UpdateBackpack(dt, anim);
            UpdateFuel(dt, anim);
            UpdateProgress(dt, anim);
            UpdateEconomy(dt, anim);
            UpdateTools(dt, anim);
            UpdateCentre(dt, anim);
            UpdateNotifications();
            _compass.Tick(_safe.rect.width, dt, anim);
        }

        private static float Approach(float shown, float target, float dt, bool anim, float speed = 6f)
            => anim ? Mathf.Lerp(shown, target, 1f - Mathf.Exp(-dt * speed)) : target;

        private static float Pulse(bool anim, float hz = 2.2f) => anim ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * hz * Mathf.PI * 2f) : 1f;

        private void UpdateOxygen(float dt, bool anim)
        {
            var ox = _root.Oxygen;
            var status = ox.Status;
            _o2Shown = Approach(_o2Shown, (float)ox.Fraction, dt, anim, 5f);
            _o2Bar.Value = _o2Shown;
            _o2Label.text = V2Text.OxygenLabel;
            bool outside = !_root.PlayerInAir;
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
            int sec = Mathf.CeilToInt((float)ox.Current);
            if (sec != _cO2)
            {
                _cO2 = sec;
                _o2Text.text = UiText.HudSeconds(ox.Current);
            }

            _o2Text.color = status == OxygenStatus.Normal ? HudPalette.OffWhite : tone;
            _scanLine.text = V2Hud.ScanReady ? (UiText.En ? "[F] SCANNER · READY" : "[F] СКАНЕР · ГОТОВ") : (UiText.En ? "[F] SCANNER" : "[F] СКАНЕР");
            _scanLine.color = V2Hud.ScanReady ? HudPalette.EmissiveCyan : HudPalette.Neutral;
            string warning = null;
            if (outside && (status == OxygenStatus.Critical || status == OxygenStatus.Depleted))
            {
                warning = UiText.En ? "RETURN TO THE SHIP" : "ВЕРНИТЕСЬ В КОРАБЛЬ";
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

        private void UpdateBackpack(float dt, bool anim)
        {
            int used = _root.BackpackCount, cap = _root.BackpackCapacity;
            float k = cap > 0 ? Mathf.Clamp01((float)used / cap) : 0f;
            _packShown = Approach(_packShown, k, dt, anim, 8f);
            _packGauge.Value = _packShown;
            bool full = used >= cap;
            _packGauge.Pulse = full ? Pulse(anim, 1.2f) * 0.6f : 0f;
            _packLabel.text = V2Text.BackpackLabel;
            if (used != _cPack || cap != _cPackCap)
            {
                _cPack = used;
                _cPackCap = cap;
                _packValue.text = V2Text.Pieces(used, cap);
            }

            var tow = _root.TowedContainer;
            _packWarning.enabled = full || tow != null;
            if (tow != null)
            {
                _packWarning.text = V2Text.Towed + " " + V2Text.Pieces(tow.Count, _root.Containers.Capacity);
                _packWarning.color = _root.TowedFree == 0 ? HudPalette.SafetyOrange : HudPalette.OffWhite;
            }
            else if (full)
            {
                _packWarning.text = V2Text.BackpackFull;
                _packWarning.color = HudPalette.WithAlpha(HudPalette.SafetyOrange, 0.7f + 0.3f * Pulse(anim, 1.2f));
            }
        }

        private void UpdateFuel(float dt, bool anim)
        {
            var tank = _root.Game.Tank;
            _fuelShown = Approach(_fuelShown, (float)tank.Fraction, dt, anim, 4f);
            _fuelGauge.Value = _fuelShown;
            _fuelLabel.text = V2Text.FuelLabel;
            long fuel = tank.ContentMilli / 1000;
            if (fuel != _cFuel)
            {
                _cFuel = fuel;
                _fuelValue.text = V2Text.N(fuel);
                _fuelNote.text = tank.IsFull ? V2Text.FuelFull : "/ " + V2Text.N(tank.CapacityMilli / 1000);
            }

            _fuelNote.color = tank.IsFull ? HudPalette.EmissiveCyan : HudPalette.Neutral;
        }

        private int _cSectorPercent = -1, _cSector = -1;
        private bool _cSectorEn;
        private string _sectorLine;

        private void UpdateProgress(float dt, bool anim)
        {
            var g = _root.Game;
            int burned = g.Ledger.BurnedOriginals, total = g.Ledger.OriginalCount;
            float k = total > 0 ? (float)burned / total : 0f;
            _progressShown = Approach(_progressShown, k, dt, anim, 4f);
            _progressBar.Value = _progressShown;
            _progressLabel.text = V2Text.ProgressLabel;
            if (burned != _cBurned || total != _cTotal)
            {
                // "25 000 / 100 000 — 25.00%" (hundredths, rounded down: 100.00% only at the very end)
                _cBurned = burned;
                _cTotal = total;
                _progressValue.text = V2Text.N(burned) + " / " + V2Text.N(total);
                _progressPercent.text = V2Text.Percent(burned, total);
            }

            int line = 0;
            long ids = (long)g.Meter.IdsPerMinute(g.PlaySeconds);
            if (ids != _cIdsMin)
            {
                _cIdsMin = ids;
                _statusLines[0].text = V2Text.N(ids) + " " + V2Text.IdsPerMinute;
            }

            _statusLines[line++].enabled = true;
            int h = Mathf.Min(V2Game.HourBuckets - 1, (int)(g.PlaySeconds / 3600));
            int done = g.ManualByHour[h] + g.AutomatedByHour[h];
            int drones = _root.Fleet.CollectorCount;
            if (drones > 0)
            {
                int share = done > 0 ? g.AutomatedByHour[h] * 100 / done : 0;
                SetStatus(line++, V2Text.Drones + " " + drones + " · " + V2Text.Automation + " " + share + "%", HudPalette.OffWhite);
                bool charged = g.DronesCharged;
                SetStatus(line++, V2Text.DroneChargeLine(g.DroneCharge, g.DroneChargeCapacity), charged ? HudPalette.OffWhite : HudPalette.HazardYellow);
            }

            if (g.Sectors != null)
            {
                int percent = (int)(100 * g.SectorShare(g.CurrentSector) + 1e-9);
                if (percent != _cSectorPercent || g.CurrentSector != _cSector || UiText.En != _cSectorEn)
                {
                    _cSectorPercent = percent;
                    _cSector = g.CurrentSector;
                    _cSectorEn = UiText.En;
                    _sectorLine = V2Text.SectorName(g.CurrentSector) + " · " + percent + "%";
                }

                SetStatus(line++, _sectorLine, HudPalette.OffWhite);
            }

            var rem = _root.Remaining;
            if (rem != null && rem.Active)
            {
                SetStatus(line++, V2Text.LastObjects(rem.Total), HudPalette.HazardYellow);
            }

            _statusUsed = line;
            for (; line < _statusLines.Count; line++)
            {
                _statusLines[line].enabled = false;
            }
        }

        private void SetStatus(int i, string text, Color color)
        {
            var t = _statusLines[i];
            t.enabled = true;
            if (t.text != text)
            {
                t.text = text;
            }

            t.color = color;
        }

        private void UpdateEconomy(float dt, bool anim)
        {
            var g = _root.Game;
            _creditsLabel.text = V2Text.CreditsLabel;
            long credits = g.Wallet.WholeCredits;
            if (_creditsShown < 0 || !anim)
            {
                _creditsShown = credits;
            }
            else if (credits > _creditsTarget)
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
            long cpm = (long)g.Meter.CreditsPerMinute(g.PlaySeconds);
            if (cpm != _cCpm)
            {
                _cCpm = cpm;
                _creditsRate.text = "+" + V2Text.N(cpm) + V2Text.PerMinute;
            }

            bool tick = _root.TickerAge < 2.5f;
            _ticker.enabled = tick;
            if (tick)
            {
                // the sum runs up to its value (about 0.4 s) instead of jumping
                float run = anim ? 1f - Mathf.Exp(-dt * 9f) : 1f;
                _tickerShown = Run(_tickerShown, _root.TickerCreditsCents, run, 100);
                _tickerFuelShown = Run(_tickerFuelShown, _root.TickerFuelMilli, run, 100);
                _ticker.text = "+" + V2Text.Credits((long)_tickerShown) + (UiText.En ? " cr  +" : " кр  +") + V2Text.Fuel((long)_tickerFuelShown) + (UiText.En ? " fuel" : " топл.");
                _ticker.color = HudPalette.WithAlpha(new Color(0.45f, 0.86f, 0.5f), Mathf.Clamp01(2.5f - _root.TickerAge));
            }
            else
            {
                _tickerShown = _tickerFuelShown = 0;
            }

            // the "+N" beside the crosshair: one number for everything that arrives together
            var feel = _root.Feel;
            bool number = GameSettings.PickupNumbers && feel.LabelVisible && !_root.PlayerInAir;
            _pickupNumber.enabled = number;
            if (number)
            {
                float age = (float)(feel.LabelAge / V2PickupFeel.LabelSeconds);
                if (feel.LabelCount != _pickupShown)
                {
                    _pickupShown = feel.LabelCount;
                    _pickupNumber.text = "+" + V2Text.N(_pickupShown);
                }

                _pickupNumber.color = HudPalette.WithAlpha(HudPalette.OffWhite, 1f - age * age * age * age);
                _pickupNumber.rectTransform.anchoredPosition = new Vector2(46f, 30f + (anim ? 14f * age : 0f));
            }
        }

        private int _pickupShown = -1;

        /// <summary>The "+N" on screen (tests), or null.</summary>
        public string PickupNumber => _pickupNumber.enabled ? _pickupNumber.text : null;

        private static double Run(double shown, double target, float share, double snap)
        {
            shown = target < shown ? target : shown + (target - shown) * share; // a new batch starts lower: no counting backwards
            return target - shown < snap ? target : shown;
        }

        private const float SlotWidth = 88f, SlotGap = 14f;
        private int _ownedMask = -1;

        /// <summary>Tools not bought yet are not shown at all; the owned ones stay centred and keep their own number keys.</summary>
        private void LayoutOwnedTools()
        {
            int mask = 0, owned = 0;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_root.Owns((V2Tool)i))
                {
                    mask |= 1 << i;
                    owned++;
                }
            }

            if (mask == _ownedMask)
            {
                return;
            }

            _ownedMask = mask;
            float x = -(owned * SlotWidth + (owned - 1) * SlotGap) * 0.5f + SlotWidth * 0.5f;
            for (int i = 0; i < _slots.Count; i++)
            {
                bool show = (mask & (1 << i)) != 0;
                _slots[i].Root.gameObject.SetActive(show);
                if (show)
                {
                    _slots[i].Root.anchoredPosition = new Vector2(x, 26f);
                    x += SlotWidth + SlotGap;
                }
            }
        }

        /// <summary>The tool's slot is on the screen (tests).</summary>
        public bool SlotVisible(V2Tool tool) => _slots[(int)tool].Root.gameObject.activeSelf;

        private void UpdateTools(float dt, bool anim)
        {
            LayoutOwnedTools();
            for (int i = 0; i < _slots.Count; i++)
            {
                var v = _slots[i];
                var tool = (V2Tool)i;
                if (!v.Root.gameObject.activeSelf)
                {
                    continue;
                }

                bool selected = _root.SelectedTool == tool;
                v.Selected = anim ? Mathf.MoveTowards(v.Selected, selected ? 1f : 0f, dt * 6f) : (selected ? 1f : 0f);
                v.Frame.Tone = Color.Lerp(HudPalette.Neutral, HudPalette.SafetyOrange, v.Selected);
                v.Frame.Stroke = Mathf.Lerp(1.3f, 2.2f, v.Selected);
                v.Frame.Accent = v.Selected;
                v.Icon.Tone = selected ? HudPalette.OffWhite : HudPalette.WithAlpha(HudPalette.OffWhite, 0.75f);
                v.Key.text = (i + 1).ToString();
                v.Key.color = selected ? HudPalette.SafetyOrange : HudPalette.Neutral;
                v.Name.text = V2Text.ToolName(tool);
                v.Name.color = selected ? HudPalette.OffWhite : HudPalette.Neutral;
                // HUD-02 A: ring and seconds only in the selected slot and only for tools that recharge (not the gloves' short click gate)
                float cd = selected && tool != V2Tool.Hands ? _root.CooldownLeft(tool) : 0f;
                bool recharging = cd > 0.01f;
                if (v.Ring.gameObject.activeSelf != recharging)
                {
                    v.Ring.gameObject.SetActive(recharging);
                    v.Seconds.enabled = recharging;
                }

                if (recharging)
                {
                    v.Icon.Tone = HudPalette.WithAlpha(HudPalette.OffWhite, 0.2f); // the seconds stay readable over the icon
                    v.Ring.Fill = 1f - _root.CooldownFraction(tool);
                    int left = Mathf.CeilToInt(cd);
                    if (left != v.ShownSeconds)
                    {
                        v.ShownSeconds = left;
                        v.Seconds.text = left.ToString();
                    }
                }
            }

            // one status line: the Graviton's hold, or how much the tool in hand takes at once
            string status = null;
            float gauge = -1f;
            var held = _root.SelectedTool;
            var st = _root.Game.Stats;
            switch (held)
            {
                case V2Tool.Gravity:
                    status = V2Text.ToolFullName(held) + V2Text.PulledAtOnce(_root.GravityMaxPulled);
                    break;
                case V2Tool.Graviton:
                    status = V2Text.ToolFullName(held) + ": " + V2Text.Pieces(_root.GravitonCount, _root.GravitonCapacity);
                    gauge = (float)_root.GravitonCount / Mathf.Max(1, _root.GravitonCapacity);
                    break;
                case V2Tool.Net:
                case V2Tool.Phase:
                case V2Tool.Relay:
                    var max = held == V2Tool.Net ? V2Stat.NetMaxPieces : held == V2Tool.Phase ? V2Stat.PhaseMaxPieces : V2Stat.RelayMaxPieces;
                    status = V2Text.ToolFullName(held) + (UiText.En ? ": up to " : ": до ") + (int)st[max] + " " + V2Text.Pcs;
                    break;
            }

            if (_root.PlayerInAir)
            {
                status = null;
                gauge = -1f;
            }

            _toolStatus.enabled = !string.IsNullOrEmpty(status);
            if (_toolStatus.enabled && _toolStatus.text != status)
            {
                _toolStatus.text = status;
            }

            _toolGauge.gameObject.SetActive(gauge >= 0f);
            if (gauge >= 0f)
            {
                _toolGauge.Value = gauge;
                _toolGauge.Fill = gauge > 0.95f ? HudPalette.SafetyOrange : HudPalette.EmissiveCyan;
            }
        }

        private void UpdateCentre(float dt, bool anim)
        {
            string title = null, detail = null, key = null, action = null, reason = null;
            bool valuable = false;
            if (_root.AimInteractable != null)
            {
                string prompt = _root.AimInteractable.Prompt(_root);
                SplitPrompt(prompt, out key, out action);
            }
            else if (_root.AimPiece >= 0 && !_root.PlayerInAir)
            {
                int piece = _root.AimPiece;
                var spec = _root.Game.Specs[_root.Game.Ledger.RootOf(piece)];
                valuable = spec.Rare != V2Rare.None;
                title = valuable ? V2Text.RareName(spec.Rare) : V2Text.CategoryName(spec.Category);
                var size = _root.Game.Ledger.SizeOf(piece);
                detail = V2Text.SizeName(size);
                var tool = _root.SelectedTool;
                bool fits = V2ToolRules.Fits(_root.ReachOf(tool), size); // the shared rule (scanner, tools, bot)
                float range = AimRange(tool, piece);
                if (!fits)
                {
                    reason = V2Text.TooBig(size, _root.BestToolFor(size));
                }
                else if (_root.AimDistance > range)
                {
                    reason = V2Text.TooFar;
                }
                else
                {
                    string p = tool == V2Tool.Hands ? V2Text.HandPrompt : tool == V2Tool.Net || tool == V2Tool.Phase ? V2Text.NetPrompt
                        : tool == V2Tool.Relay ? V2Text.RelayPrompt : V2Text.GravityPrompt;
                    SplitPrompt(p, out key, out action);
                    bool intoBackpack = tool != V2Tool.Graviton && tool != V2Tool.Relay;
                    if (intoBackpack && _root.PickupRoom <= 0)
                    {
                        key = action = null;
                        reason = V2Text.BackpackFull;
                    }
                }
            }

            bool aim = title != null || action != null || reason != null;
            _aimBlend = anim ? Mathf.MoveTowards(_aimBlend, aim ? 1f : 0f, dt * 8f) : (aim ? 1f : 0f);
            Color tone = action != null ? Color.white : reason != null ? HudPalette.SafetyOrange : new Color(1f, 1f, 1f, 0.55f);
            var held = _root.SelectedTool;
            _crosshair.Spread = Mathf.Lerp(9f, 14f, _aimBlend);
            _crosshair.Tone = Color.Lerp(new Color(1f, 1f, 1f, 0.55f), tone, _aimBlend);
            _crosshair.Ring = _root.PullCount > 0 && (held == V2Tool.Gravity || held == V2Tool.Graviton) ? 0.35f + 0.65f * Pulse(anim, 1.5f) : 0f;
            _crosshair.Progress = 0f;

            float y = PromptTopY;
            _promptTitle.enabled = title != null;
            if (title != null)
            {
                _promptTitle.text = title;
                _promptTitle.color = valuable ? HudPalette.HazardYellow : HudPalette.OffWhite;
                _promptTitle.rectTransform.anchoredPosition = new Vector2(0f, y);
                y -= 22f;
            }

            _promptDetail.enabled = detail != null;
            if (detail != null)
            {
                _promptDetail.text = detail;
                _promptDetail.rectTransform.anchoredPosition = new Vector2(0f, y);
                y -= 22f;
            }

            y -= 4f;
            bool hasAction = action != null;
            _promptRow.gameObject.SetActive(hasAction);
            if (hasAction)
            {
                bool hasKey = !string.IsNullOrEmpty(key);
                _keyCap.gameObject.SetActive(hasKey);
                _promptKey.text = key ?? string.Empty;
                _promptAction.text = action;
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

            _promptReason.enabled = reason != null;
            if (reason != null)
            {
                _promptReason.text = reason;
                _promptReason.color = HudPalette.SafetyOrange;
                _promptReason.rectTransform.anchoredPosition = new Vector2(0f, y);
            }
        }

        /// <summary>How far the tool in hand reaches the aimed object, metres.</summary>
        private float AimRange(V2Tool tool, int piece)
        {
            var s = _root.Game.Stats;
            switch (tool)
            {
                case V2Tool.Hands: return _root.HandReach(piece);
                case V2Tool.Net: return (float)s[V2Stat.NetRangeM];
                case V2Tool.Phase: return (float)s[V2Stat.PhaseRangeM];
                case V2Tool.Relay: return (float)s[V2Stat.RelayRangeM];
                case V2Tool.Graviton: return (float)s[V2Stat.GravitonRadiusM] * 1.8f;
                default: return (float)s[V2Stat.GravityRadiusM] * 1.8f;
            }
        }

        /// <summary>Captures and tests: the recharge ring of a slot is on screen.</summary>
        public bool RingVisible(V2Tool tool) => _slots[(int)tool].Ring.gameObject.activeSelf;

        /// <summary>Tests: the progress percentage as shown.</summary>
        public Text ProgressPercent => _progressPercent;

        /// <summary>"[E] Unload …" → key "E" and the action text (the V1 prompt shows the key in its own cap).</summary>
        private static void SplitPrompt(string prompt, out string key, out string action)
        {
            key = null;
            action = prompt;
            if (string.IsNullOrEmpty(prompt) || prompt[0] != '[')
            {
                return;
            }

            int end = prompt.IndexOf(']');
            if (end <= 1)
            {
                return;
            }

            key = prompt.Substring(1, end - 1);
            action = prompt.Substring(end + 1).TrimStart();
        }

        private void UpdateNotifications()
        {
            var all = _root.Messages.All;
            string critical = null;
            int column = 0;
            float y = 0f;
            _notes.anchoredPosition = new Vector2(-48f, -(38f + 80f + _statusUsed * 22f + 14f) * GameSettings.HudScale);
            for (int i = 0; i < all.Count && i < V2Messages.MaxVisible; i++)
            {
                var e = all[i];
                string text = e.Count > 1 ? e.Text + "  ×" + e.Count : e.Text;
                bool isCritical = e.Text == V2Text.OxygenLow || e.Text == V2Text.Died;
                if (isCritical && critical == null)
                {
                    critical = text;
                    continue;
                }

                if (column >= _noteLines.Count)
                {
                    break;
                }

                var t = _noteLines[column];
                t.enabled = true;
                if (t.text != text)
                {
                    t.text = text;
                }

                float a = Mathf.Clamp01(e.Left / 0.6f);
                var color = e.Important ? HudPalette.WarmAmber : HudPalette.OffWhite;
                var accent = e.Important ? HudPalette.WarmAmber : HudPalette.EmissiveCyan;
                t.color = HudPalette.WithAlpha(color, a);
                float h = Mathf.Max(24f, t.preferredHeight);
                t.rectTransform.sizeDelta = new Vector2(NoteWidth, h);
                t.rectTransform.anchoredPosition = new Vector2(0f, -y);
                var (frame, mark) = _noteCards[column];
                float w = Mathf.Min(NoteWidth, t.preferredWidth);
                frame.enabled = mark.enabled = true;
                frame.rectTransform.sizeDelta = new Vector2(w + 36f, h + 10f);
                frame.rectTransform.anchoredPosition = new Vector2(14f, -y + 5f);
                frame.Tone = HudPalette.WithAlpha(accent, 0.5f);
                frame.color = new Color(1f, 1f, 1f, a);
                mark.color = HudPalette.WithAlpha(accent, a);
                y += h + 16f;
                column++;
            }

            for (; column < _noteLines.Count; column++)
            {
                _noteLines[column].enabled = false;
                _noteCards[column].frame.enabled = false;
                _noteCards[column].mark.enabled = false;
            }

            _criticalNote.enabled = critical != null;
            _criticalCard.enabled = critical != null;
            if (critical != null)
            {
                _criticalNote.text = critical;
                float cw = Mathf.Min(CriticalWidth, _criticalNote.preferredWidth);
                float ch = Mathf.Max(28f, _criticalNote.preferredHeight);
                _criticalNote.rectTransform.sizeDelta = new Vector2(CriticalWidth, ch);
                _criticalCard.rectTransform.sizeDelta = new Vector2(cw + 40f, ch + 14f);
            }

            // the hint line: tutorial step (contextual, no modal window)
            string hint = GameSettings.HudHints ? _root.Tutorial.Current : null;
            _hintLine.enabled = !string.IsNullOrEmpty(hint);
            if (_hintLine.enabled && _hintLine.text != hint)
            {
                _hintLine.text = hint;
            }
        }

        // ------------------------------------------------------------------ helpers (the V1 HudCanvas ones)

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
            var outline = r.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0.02f, 0.05f, 0.45f);
            outline.effectDistance = new Vector2(1f, -1f);
            var sh = r.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0.02f, 0.05f, 0.75f);
            sh.effectDistance = new Vector2(1.5f, -1.5f);
            return t;
        }
    }
}
