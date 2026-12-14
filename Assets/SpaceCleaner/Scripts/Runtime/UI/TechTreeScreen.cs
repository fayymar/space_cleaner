using System.Collections.Generic;
using System.Text;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M12: the technology tree of the lab terminal. Six branch tabs; each branch is a graph of node cards (column =
    /// tier, links = requirements) that can be zoomed (wheel) and moved (drag). A node shows its name, tier and status;
    /// the detail panel shows description, effect, the components needed (with the ones in storage), research time,
    /// required technologies, the equipment price, and the Research / Buy buttons. The lab slots and the component
    /// storage are always visible. Everything comes from the session (no copy of the rules here).
    /// </summary>
    public sealed class TechTreeScreen : MonoBehaviour
    {
        private const float NodeW = 214f, NodeH = 108f, ColStep = 246f, RowStep = 136f;

        private sealed class NodeView
        {
            public TechDefinition Tech;
            public RectTransform Rect;
            public FrameGraphic Frame;
            public VectorIcon Icon;
            public Text Name, Tier, Status;
            public SegmentedBarGauge Bar;
        }

        private GameRoot _root;
        private Canvas _canvas;
        private RectTransform _viewport, _content;
        private LinesGraphic _links;
        private readonly List<NodeView> _nodes = new List<NodeView>();
        private readonly List<UiKit.UiButton> _tabs = new List<UiKit.UiButton>();
        private readonly List<(RawImage icon, Text count)> _storage = new List<(RawImage, Text)>();
        private Text _title, _slots, _credits, _hint;
        private Text _dName, _dTier, _dStatus, _dDesc, _dEffect, _dNeeds, _dRequires, _dTime, _dEquip;
        private readonly List<(RawImage icon, Text text)> _dComponents = new List<(RawImage, Text)>();
        private UiKit.UiButton _research, _buy, _close;
        private TechBranch _branch = TechBranch.Logistics;
        private TechDefinition _selected;
        private float _zoom = 1f;
        private Vector2 _pan;
        private float _refresh;
        private bool _wasOpen;
        private readonly List<LinesGraphic.Segment> _segments = new List<LinesGraphic.Segment>();

        public TechBranch Branch => _branch;
        public TechDefinition SelectedTech => _selected;

        public static TechTreeScreen Create(GameRoot root, Transform parent)
        {
            var go = new GameObject("TechTreeScreen");
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<TechTreeScreen>();
            s.Build(root);
            return s;
        }

        private static HudIcon BranchIcon(TechBranch b)
        {
            switch (b)
            {
                case TechBranch.LifeSupport: return HudIcon.LifeSupport;
                case TechBranch.Mobility: return HudIcon.Mobility;
                case TechBranch.Logistics: return HudIcon.Cargo;
                case TechBranch.Salvage: return HudIcon.Cutter;
                case TechBranch.Automation: return HudIcon.Automation;
                default: return HudIcon.Shield;
            }
        }

        public static Color StatusColor(TechStatus s)
        {
            switch (s)
            {
                case TechStatus.Available: return HudPalette.EmissiveCyan;
                case TechStatus.MissingComponents: return HudPalette.HazardYellow;
                case TechStatus.Researching: return HudPalette.EmissiveCyan;
                case TechStatus.Researched: return HudPalette.OffWhite;
                case TechStatus.AvailableToBuy: return HudPalette.SafetyOrange;
                case TechStatus.Purchased: return HudPalette.WithAlpha(HudPalette.OffWhite, 0.8f);
                case TechStatus.MaxLevel: return HudPalette.WarmAmber;
                default: return HudPalette.WithAlpha(HudPalette.OffWhite, 0.32f);
            }
        }

        private void Build(GameRoot root)
        {
            _root = root;
            UiTheme.Ensure();
            _canvas = UiKit.ScreenCanvas("TechCanvas", transform, 30);
            var all = UiKit.Rect("Root", _canvas.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiKit.Stretch(all);
            UiKit.Fill(all, new Color(0.01f, 0.02f, 0.035f, 0.9f), raycast: true);
            all = UiKit.Band(all); // ≤ 21:9 in the middle of 32:9 screens; the backdrop stays full-screen

            UiKit.Icon(all, "TitleIcon", HudIcon.Research, new Vector2(0f, 1f), new Vector2(46f, -46f), 26f, HudPalette.EmissiveCyan);
            _title = UiKit.Label(all, "Title", 30, HudPalette.OffWhite, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(70f, -26f), new Vector2(600f, 40f), bold: true); // title box −26…−66: clear of the status line
            _credits = UiKit.Label(all, "Credits", 22, HudPalette.HazardYellow, TextAnchor.MiddleRight, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-46f, -36f), new Vector2(500f, 32f), bold: true);
            _slots = UiKit.Label(all, "Slots", 17, HudPalette.EmissiveCyan, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(46f, -76f), new Vector2(860f, 56f), wrap: true);

            // component storage strip (top right, under the credits), its label to the left of the icons
            var storage = UiKit.At("Storage", all, new Vector2(1f, 1f), new Vector2(-46f, -66f), new Vector2(9 * 86f, 46f));
            var storageLabel = UiKit.Label(storage, "Label", 13, HudPalette.Neutral, TextAnchor.MiddleRight, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-12f, 0f), new Vector2(300f, 18f), bold: true);
            storageLabel.rectTransform.pivot = new Vector2(1f, 0.5f);
            storageLabel.text = UiText.TreeStorage.ToUpperInvariant();
            for (int i = 0; i < 9; i++)
            {
                var cell = UiKit.At("C" + i, storage, new Vector2(0f, 0.5f), new Vector2(i * 86f, 0f), new Vector2(82f, 44f), new Vector2(0f, 0.5f));
                UiKit.Frame(cell, HudPalette.WithAlpha(HudPalette.OffWhite, 0.2f), 0.5f, 6f, 1f);
                var ir = UiKit.At("Icon", cell, new Vector2(0f, 0.5f), new Vector2(2f, 0f), new Vector2(42f, 42f), new Vector2(0f, 0.5f));
                var img = ir.gameObject.AddComponent<RawImage>();
                img.raycastTarget = false;
                var cnt = UiKit.Label(cell, "Count", 18, HudPalette.OffWhite, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(46f, 0f), new Vector2(40f, 26f), bold: true);
                _storage.Add((img, cnt));
            }

            // branch tabs
            var tabs = UiKit.At("Tabs", all, new Vector2(0f, 1f), new Vector2(46f, -146f), new Vector2(1800f, 48f));
            int b = 0;
            foreach (TechBranch branch in System.Enum.GetValues(typeof(TechBranch)))
            {
                var captured = branch;
                var tab = UiKit.Button(tabs, "Tab" + b, "", new Vector2(0f, 0.5f), new Vector2(b * 258f, 0f), new Vector2(248f, 46f), HudPalette.Neutral, () => SetBranch(captured), 16);
                tab.Rect.pivot = new Vector2(0f, 0.5f);
                tab.Rect.anchoredPosition = new Vector2(b * 258f, 0f);
                tab.Text.alignment = TextAnchor.MiddleLeft;
                tab.Text.rectTransform.offsetMin = new Vector2(40f, 0f);
                UiKit.Icon(tab.Rect, "Icon", BranchIcon(branch), new Vector2(0f, 0.5f), new Vector2(22f, 0f), 20f, HudPalette.OffWhite);
                _tabs.Add(tab);
                b++;
            }

            // graph viewport
            _viewport = UiKit.Rect("Viewport", all, new Vector2(0.025f, 0.08f), new Vector2(0.655f, 0.8f), Vector2.zero, Vector2.zero);
            _viewport.offsetMin = _viewport.offsetMax = Vector2.zero;
            UiKit.Fill(_viewport, new Color(0.03f, 0.05f, 0.08f, 0.55f), raycast: true);
            _viewport.gameObject.AddComponent<Mask>().showMaskGraphic = true; // stencil mask (RectMask2D trips over the procedural graphics)
            var input = _viewport.gameObject.AddComponent<TreeViewportInput>();
            input.Screen = this;
            var vf = UiKit.Rect("Frame", _viewport, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiKit.Stretch(vf);
            UiKit.Frame(vf, HudPalette.WithAlpha(HudPalette.EmissiveCyan, 0.35f), 0f, 12f, 1.2f);
            _content = UiKit.Rect("Content", _viewport, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(2600f, 900f), new Vector2(0f, 1f));
            var linksRt = UiKit.Rect("Links", _content, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(2600f, 900f), new Vector2(0f, 1f));
            _links = linksRt.gameObject.AddComponent<LinesGraphic>();
            _links.raycastTarget = false;
            _links.GlowWidth = 5f;
            _hint = UiKit.Label(all, "Hint", 15, HudPalette.Neutral, TextAnchor.MiddleLeft, Vector2.zero, Vector2.zero, new Vector2(46f, 36f), new Vector2(1200f, 22f));

            BuildDetails(all);
            Show(false);
        }

        private void BuildDetails(RectTransform all)
        {
            var p = UiKit.Rect("Details", all, new Vector2(0.675f, 0.08f), new Vector2(0.975f, 0.8f), Vector2.zero, Vector2.zero);
            p.offsetMin = p.offsetMax = Vector2.zero;
            UiKit.Frame(p, HudPalette.WithAlpha(HudPalette.OffWhite, 0.35f), 0.78f, 14f, 1.3f);
            Vector2 tl = new Vector2(0f, 1f);
            _dName = UiKit.Label(p, "Name", 26, HudPalette.OffWhite, TextAnchor.UpperLeft, tl, tl, new Vector2(26f, -22f), new Vector2(500f, 34f), bold: true, wrap: true);
            _dTier = UiKit.Label(p, "Tier", 15, HudPalette.Neutral, TextAnchor.UpperLeft, tl, tl, new Vector2(26f, -60f), new Vector2(500f, 20f), bold: true);
            _dStatus = UiKit.Label(p, "Status", 18, HudPalette.EmissiveCyan, TextAnchor.UpperLeft, tl, tl, new Vector2(26f, -84f), new Vector2(500f, 22f), bold: true);
            _dDesc = UiKit.Label(p, "Desc", 17, HudPalette.OffWhite, TextAnchor.UpperLeft, tl, tl, new Vector2(26f, -116f), new Vector2(500f, 46f), wrap: true);
            _dEffect = UiKit.Label(p, "Effect", 17, HudPalette.EmissiveCyan, TextAnchor.UpperLeft, tl, tl, new Vector2(26f, -168f), new Vector2(500f, 46f), wrap: true);
            _dNeeds = UiKit.Label(p, "NeedsHead", 14, HudPalette.Neutral, TextAnchor.UpperLeft, tl, tl, new Vector2(26f, -222f), new Vector2(500f, 18f), bold: true);
            for (int i = 0; i < 4; i++)
            {
                var row = UiKit.At("Comp" + i, p, tl, new Vector2(26f, -246f - i * 46f), new Vector2(500f, 44f), tl);
                var ir = UiKit.At("Icon", row, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(42f, 42f), new Vector2(0f, 0.5f));
                var img = ir.gameObject.AddComponent<RawImage>();
                img.raycastTarget = false;
                var t = UiKit.Label(row, "Text", 17, HudPalette.OffWhite, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(52f, 0f), new Vector2(440f, 26f));
                _dComponents.Add((img, t));
            }

            _dTime = UiKit.Label(p, "Time", 17, HudPalette.OffWhite, TextAnchor.UpperLeft, tl, tl, new Vector2(26f, -436f), new Vector2(500f, 24f));
            _dRequires = UiKit.Label(p, "Requires", 16, HudPalette.OffWhite, TextAnchor.UpperLeft, tl, tl, new Vector2(26f, -466f), new Vector2(500f, 44f), wrap: true);
            _dEquip = UiKit.Label(p, "Equip", 17, HudPalette.OffWhite, TextAnchor.UpperLeft, tl, tl, new Vector2(26f, -518f), new Vector2(500f, 24f));
            _research = UiKit.Button(p, "Research", "", new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(420f, 50f), HudPalette.EmissiveCyan, OnResearch, 21);
            _buy = UiKit.Button(p, "Buy", "", new Vector2(0.5f, 0f), new Vector2(0f, 92f), new Vector2(420f, 50f), HudPalette.SafetyOrange, OnBuy, 21);
            _close = UiKit.Button(p, "Close", "", new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(420f, 42f), HudPalette.Neutral, () => _root.SetResearchOpen(false), 17);
        }

        private void Update()
        {
            bool open = _root != null && _root.ResearchOpen && _root.Session != null;
            if (open != _wasOpen)
            {
                _wasOpen = open;
                Show(open);
                if (open)
                {
                    UiKit.EnsureEventSystem();
                    _title.text = UiText.TreeTitle;
                    _hint.text = UiText.TreeHint;
                    _close.Text.text = UiText.TreeClose;
                    if (_selected == null)
                    {
                        SelectFirstOpen();
                    }

                    RebuildGraph();
                    _refresh = 0f;
                }
            }

            if (!open)
            {
                return;
            }

            _content.localScale = Vector3.one * _zoom;
            _content.anchoredPosition = _pan;
            if ((_refresh -= Time.unscaledDeltaTime) <= 0f)
            {
                _refresh = 0.25f;
                Refresh();
            }
        }

        /// <summary>Hidden by switching the canvas off (deactivating the object right after building it trips a uGUI RectMask2D bug).</summary>
        private void Show(bool on)
        {
            _canvas.enabled = on;
            _canvas.GetComponent<GraphicRaycaster>().enabled = on;
        }

        private void SelectFirstOpen()
        {
            var s = _root.Session;
            foreach (var t in s.Research.Techs)
            {
                var st = s.GetTechStatus(t);
                if (st == TechStatus.Available || st == TechStatus.AvailableToBuy || st == TechStatus.Researching)
                {
                    _branch = t.Branch;
                    _selected = t;
                    return;
                }
            }

            _selected = null;
        }

        public void SetBranch(TechBranch branch)
        {
            if (_branch == branch && _nodes.Count > 0)
            {
                return;
            }

            _branch = branch;
            _selected = null;
            _pan = Vector2.zero;
            RebuildGraph();
            _refresh = 0f;
            _root.PlaySound(SfxKind.Click, 1f);
        }

        public void Select(TechDefinition t)
        {
            _selected = t;
            if (t != null && t.Branch != _branch)
            {
                _branch = t.Branch;
                RebuildGraph();
            }

            _refresh = 0f;
        }

        // ---------------------------------------------------------------- input

        public void Pan(Vector2 delta) => _pan += delta / Mathf.Max(0.01f, _canvas.scaleFactor);

        public void Zoom(float wheel)
        {
            _zoom = Mathf.Clamp(_zoom * (wheel > 0f ? 1.1f : 0.9f), 0.55f, 1.6f);
        }

        // ---------------------------------------------------------------- graph

        private Vector2 NodePos(TechDefinition t) => new Vector2(36f + t.Column * ColStep, -36f - t.Row * RowStep);

        private void RebuildGraph()
        {
            foreach (var n in _nodes)
            {
                Destroy(n.Rect.gameObject);
            }

            _nodes.Clear();
            var s = _root.Session;
            int maxCol = 0, maxRow = 0;
            foreach (var t in s.Research.Techs)
            {
                if (t == null || t.Branch != _branch || !ResearchValidation.IsActive(s.Balance, t))
                {
                    continue;
                }

                maxCol = Mathf.Max(maxCol, t.Column);
                maxRow = Mathf.Max(maxRow, t.Row);
                var r = UiKit.At("Node_" + t.Id, _content, new Vector2(0f, 1f), NodePos(t), new Vector2(NodeW, NodeH), new Vector2(0f, 1f));
                var frame = UiKit.Frame(r, HudPalette.Neutral, 0.82f, 9f, 1.6f);
                frame.raycastTarget = true;
                var button = r.gameObject.AddComponent<Button>();
                button.targetGraphic = frame;
                button.transition = Selectable.Transition.None;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                var captured = t;
                button.onClick.AddListener(() =>
                {
                    Select(captured);
                    _root.PlaySound(SfxKind.Click, 1f);
                });
                var view = new NodeView { Tech = t, Rect = r, Frame = frame };
                view.Icon = UiKit.Icon(r, "Icon", BranchIcon(t.Branch), new Vector2(0f, 1f), new Vector2(24f, -26f), 22f, HudPalette.OffWhite);
                view.Name = UiKit.Label(r, "Name", 17, HudPalette.OffWhite, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(46f, -12f), new Vector2(NodeW - 56f, 44f), bold: true, wrap: true);
                view.Tier = UiKit.Label(r, "Tier", 13, HudPalette.Neutral, TextAnchor.LowerLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(14f, 34f), new Vector2(NodeW - 24f, 18f));
                view.Status = UiKit.Label(r, "Status", 14, HudPalette.OffWhite, TextAnchor.LowerLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(14f, 12f), new Vector2(NodeW - 24f, 20f), bold: true);
                var barRt = UiKit.At("Bar", r, new Vector2(0f, 0f), new Vector2(12f, 5f), new Vector2(NodeW - 24f, 5f), new Vector2(0f, 0f));
                view.Bar = barRt.gameObject.AddComponent<SegmentedBarGauge>();
                view.Bar.Vertical = false;
                view.Bar.Segments = 20;
                view.Bar.Gap = 2f;
                view.Bar.Brackets = false;
                view.Bar.Fill = HudPalette.EmissiveCyan;
                view.Bar.raycastTarget = false;
                _nodes.Add(view);
            }

            _content.sizeDelta = new Vector2(72f + (maxCol + 1) * ColStep, 72f + (maxRow + 1) * RowStep);
            ((RectTransform)_links.transform).sizeDelta = _content.sizeDelta;
            // fit the branch to the viewport (readable minimum); the wheel and drag still work
            Canvas.ForceUpdateCanvases();
            var viewSize = _viewport.rect.size;
            _zoom = Mathf.Clamp(Mathf.Min(viewSize.x / _content.sizeDelta.x, viewSize.y / _content.sizeDelta.y), 0.72f, 1f);
            _pan = Vector2.zero;
            if (_selected == null || _selected.Branch != _branch)
            {
                _selected = _nodes.Count > 0 ? FirstInteresting() : null;
            }

            Refresh();
        }

        private TechDefinition FirstInteresting()
        {
            var s = _root.Session;
            foreach (var n in _nodes)
            {
                var st = s.GetTechStatus(n.Tech);
                if (st == TechStatus.Available || st == TechStatus.AvailableToBuy || st == TechStatus.Researching || st == TechStatus.MissingComponents)
                {
                    return n.Tech;
                }
            }

            return _nodes[0].Tech;
        }

        private void Refresh()
        {
            var s = _root.Session;
            for (int i = 0; i < _tabs.Count; i++)
            {
                var branch = (TechBranch)i;
                _tabs[i].Text.text = UiText.BranchName(branch);
                bool on = branch == _branch;
                _tabs[i].Frame.Tone = on ? HudPalette.SafetyOrange : HudPalette.Neutral;
                _tabs[i].Frame.Accent = on ? 1f : 0f;
            }

            _credits.text = UiText.Credits(s.Wallet.Credits);
            var sb = new StringBuilder();
            sb.Append(UiText.TreeSlots(s.ActiveResearch.Count, s.LabSlots));
            foreach (var j in s.ActiveResearch)
            {
                var t = s.Research.FindTech(j.TechId);
                sb.Append("   ·   ").Append(t != null ? t.DisplayName : UiText.UnknownEntry).Append(" — ").Append(UiText.TreeRunning(j.Remaining));
            }

            _slots.text = sb.ToString();
            var comps = s.Research.Components;
            for (int i = 0; i < _storage.Count; i++)
            {
                bool has = i < comps.Count;
                _storage[i].icon.enabled = has;
                _storage[i].count.enabled = has;
                if (has)
                {
                    _storage[i].icon.texture = UiKit.ComponentIcon(comps[i].Id);
                    long n = s.GetComponentCount(i);
                    _storage[i].count.text = n.ToString();
                    _storage[i].count.color = n > 0 ? HudPalette.OffWhite : HudPalette.WithAlpha(HudPalette.OffWhite, 0.35f);
                    _storage[i].icon.color = n > 0 ? Color.white : new Color(1f, 1f, 1f, 0.35f);
                }
            }

            // nodes and links
            _segments.Clear();
            foreach (var n in _nodes)
            {
                var st = s.GetTechStatus(n.Tech);
                var col = StatusColor(st);
                bool sel = n.Tech == _selected;
                n.Frame.Tone = sel ? HudPalette.OffWhite : col;
                n.Frame.Stroke = sel ? 2.6f : 1.6f;
                n.Frame.Accent = st == TechStatus.AvailableToBuy || st == TechStatus.Available ? 1f : 0f;
                n.Frame.AccentColor = col;
                n.Icon.Tone = st == TechStatus.Locked ? HudPalette.WithAlpha(HudPalette.OffWhite, 0.3f) : col;
                n.Name.text = n.Tech.DisplayName;
                n.Name.color = st == TechStatus.Locked ? HudPalette.WithAlpha(HudPalette.OffWhite, 0.45f) : HudPalette.OffWhite;
                n.Tier.text = UiText.TierName(n.Tech.Tier).ToUpperInvariant();
                n.Status.text = UiText.StatusName(st);
                n.Status.color = col;
                var job = s.FindJob(n.Tech.Id);
                n.Bar.gameObject.SetActive(job != null);
                if (job != null)
                {
                    n.Bar.Value = (float)job.Progress;
                }

                foreach (string req in n.Tech.RequiresTechIds)
                {
                    var from = FindNode(req);
                    if (from == null)
                    {
                        continue;
                    }

                    var fromStatus = s.GetTechStatus(from.Tech);
                    bool done = fromStatus == TechStatus.Purchased || fromStatus == TechStatus.MaxLevel || fromStatus == TechStatus.Researched;
                    var c = done ? HudPalette.WithAlpha(HudPalette.EmissiveCyan, 0.75f) : HudPalette.WithAlpha(HudPalette.OffWhite, 0.22f);
                    if (from.Tech.Column == n.Tech.Column)
                    {
                        // same tier (basic chains): straight down from the card above
                        Vector2 top = NodePos(from.Tech) + new Vector2(NodeW * 0.5f, -NodeH);
                        Add(top, NodePos(n.Tech) + new Vector2(NodeW * 0.5f, 0f), c);
                        continue;
                    }

                    Vector2 a = NodePos(from.Tech) + new Vector2(NodeW, -NodeH * 0.5f);
                    Vector2 b = NodePos(n.Tech) + new Vector2(0f, -NodeH * 0.5f);
                    float midX = (a.x + b.x) * 0.5f;
                    Add(a, new Vector2(midX, a.y), c);
                    Add(new Vector2(midX, a.y), new Vector2(midX, b.y), c);
                    Add(new Vector2(midX, b.y), b, c);
                }
            }

            _links.SetLines(_segments);
            RefreshDetails(s);
        }

        private void Add(Vector2 a, Vector2 b, Color c) => _segments.Add(new LinesGraphic.Segment { A = a, B = b, Color = c, Width = 2f });

        private NodeView FindNode(string id)
        {
            foreach (var n in _nodes)
            {
                if (n.Tech.Id == id)
                {
                    return n;
                }
            }

            return null;
        }

        private void RefreshDetails(GameSession s)
        {
            var t = _selected;
            bool any = t != null;
            _research.Rect.gameObject.SetActive(any);
            _buy.Rect.gameObject.SetActive(any);
            if (!any)
            {
                _dName.text = UiText.TreeTitle;
                _dTier.text = _dStatus.text = _dDesc.text = _dEffect.text = _dNeeds.text = _dTime.text = _dRequires.text = _dEquip.text = string.Empty;
                foreach (var c in _dComponents)
                {
                    c.icon.enabled = false;
                    c.text.text = string.Empty;
                }

                return;
            }

            var st = s.GetTechStatus(t);
            _dName.text = t.DisplayName;
            _dTier.text = (UiText.TierName(t.Tier) + "  ·  " + UiText.BranchName(t.Branch)).ToUpperInvariant();
            _dStatus.text = UiText.StatusName(st);
            _dStatus.color = StatusColor(st);
            _dDesc.text = t.Description;
            _dEffect.text = UiText.TreeEffect + ": " + UiText.TechEffect(t, s.Balance);
            _dNeeds.text = UiText.TreeNeeds.ToUpperInvariant();
            for (int i = 0; i < _dComponents.Count; i++)
            {
                var row = _dComponents[i];
                bool has = i < t.Components.Count;
                row.icon.enabled = has;
                row.text.enabled = has || i == 0;
                if (!has)
                {
                    row.text.text = i == 0 ? (t.NeedsResearch ? UiText.TreeNothing : UiText.TreeNoResearch) : string.Empty;
                    row.text.color = HudPalette.Neutral;
                    continue;
                }

                var need = t.Components[i];
                var def = s.Research.FindComponent(need.ComponentId);
                long have = s.GetComponentCount(need.ComponentId);
                row.icon.texture = UiKit.ComponentIcon(need.ComponentId);
                row.text.text = (def != null ? def.DisplayName : UiText.UnknownEntry) + "    " + UiText.TreeHave(have, need.Count);
                row.text.color = have >= need.Count ? HudPalette.OffWhite : HudPalette.HazardYellow;
            }

            var job = s.FindJob(t.Id);
            _dTime.text = UiText.TreeResearchTime + ": " + (t.NeedsResearch ? (job != null ? UiText.TreeRunning(job.Remaining) : UiText.Duration(t.ResearchSeconds)) : UiText.TreeNoResearch);
            var reqs = new StringBuilder();
            foreach (string id in t.RequiresTechIds)
            {
                var r = s.Research.FindTech(id);
                if (r == null)
                {
                    continue;
                }

                var rs = s.GetTechStatus(r);
                bool ok = rs == TechStatus.Purchased || rs == TechStatus.MaxLevel || rs == TechStatus.Researched;
                if (reqs.Length > 0)
                {
                    reqs.Append(",  ");
                }

                reqs.Append(ok ? "✓ " : "✗ ").Append(r.DisplayName);
            }

            _dRequires.text = UiText.TreeRequires + ": " + (reqs.Length > 0 ? reqs.ToString() : UiText.TreeNoPrerequisites);
            var upgrade = s.Balance.FindUpgrade(t.UpgradeId);
            _dEquip.text = upgrade != null ? UiText.TreeEquipment + ": " + upgrade.DisplayName + " — " + UiText.Number(upgrade.CostCredits) + (UiText.En ? " cr" : " кр.") : string.Empty;

            _research.Rect.gameObject.SetActive(t.NeedsResearch && !s.IsTechResearched(t));
            _research.Text.text = job != null ? UiText.StatusName(TechStatus.Researching)
                : st == TechStatus.Available && s.FreeLabSlots == 0 ? UiText.TreeSlotsBusy
                : UiText.TreeResearch + "  (" + UiText.Duration(t.ResearchSeconds) + ")";
            _research.Interactable = st == TechStatus.Available && s.FreeLabSlots > 0;
            bool buyable = upgrade != null && !s.Upgrades.IsOwned(upgrade.Id);
            _buy.Rect.gameObject.SetActive(buyable);
            if (buyable)
            {
                _buy.Text.text = UiText.TreeBuy(upgrade.CostCredits);
                _buy.Interactable = st == TechStatus.AvailableToBuy && s.Wallet.Credits >= upgrade.CostCredits
                                    && (string.IsNullOrEmpty(upgrade.RequiresUpgradeId) || s.Upgrades.IsOwned(upgrade.RequiresUpgradeId));
            }
        }

        private void OnResearch()
        {
            if (_selected != null)
            {
                _root.StartResearch(_selected.Id);
                _refresh = 0f;
            }
        }

        private void OnBuy()
        {
            if (_selected != null)
            {
                _root.BuyTech(_selected);
                _refresh = 0f;
            }
        }
    }

    /// <summary>Drag / wheel on the tree viewport.</summary>
    public sealed class TreeViewportInput : MonoBehaviour, IDragHandler, IScrollHandler
    {
        public TechTreeScreen Screen;
        public void OnDrag(PointerEventData e) => Screen.Pan(e.delta);
        public void OnScroll(PointerEventData e) => Screen.Zoom(e.scrollDelta.y);
    }
}
