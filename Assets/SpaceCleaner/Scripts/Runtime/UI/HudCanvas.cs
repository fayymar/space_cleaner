using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// A11, step 1 of the IMGUI → uGUI migration: the in-game HUD (status card, reticle and prompts, tool
    /// slots, cutter/magnet status, messages, low-oxygen vignette and contextual control hints) is a uGUI
    /// canvas built from code. Same data, same texts (<see cref="UiText"/>) and the same visibility rules as
    /// the old IMGUI HUD; modal screens (shop, map, cargo, journal, pause, settings, title, ending, debug)
    /// stay in <see cref="HudView"/> for now. The long permanent controls text at the bottom is replaced by
    /// short context hints; the full controls list lives in the pause menu.
    /// </summary>
    public sealed class HudCanvas : MonoBehaviour
    {
        private const float RefW = 1920f, RefH = 1080f;
        private const float CardW = 400f;

        private GameRoot _root;
        private Canvas _canvas;
        private RectTransform _hud;
        private Font _font, _bold;

        // status card
        private RectTransform _card;
        private BarView _oxygen, _cargo, _radiation, _cleaned;
        private Text _credits, _fuel, _wrecks, _drones, _storm, _journal, _zone;
        // centre
        private RawImage _reticle, _knob, _magnetH, _magnetV;
        private Text _prompt, _toolPrompt, _magnetText;
        private BarView _cut;
        // hotbar
        private readonly List<SlotView> _slots = new List<SlotView>();
        private RectTransform _hotbar;
        // messages + hints + vignette
        private readonly List<Text> _messages = new List<Text>();
        private RectTransform _hints;
        private readonly List<Text> _hintLines = new List<Text>();
        private RawImage _vignette;

        private readonly HintTracker _hintTracker = new HintTracker();

        public static HudCanvas Create(GameRoot root, Transform parent)
        {
            var go = new GameObject("HudCanvas");
            go.transform.SetParent(parent, false);
            var hud = go.AddComponent<HudCanvas>();
            hud.Build(root);
            return hud;
        }

        private sealed class BarView
        {
            public RectTransform Root;
            public Image Fill;
            public Text Label;
            public RawImage Icon;

            public void Set(float fraction, Color color, string text)
            {
                Fill.fillAmount = Mathf.Clamp01(fraction);
                Fill.color = color;
                Label.text = text;
            }
        }

        private sealed class SlotView
        {
            public Image Back;
            public Text Number;
            public Text Name;
            public Image Underline;
        }

        private void Build(GameRoot root)
        {
            _root = root;
            UiTheme.Ensure();
            _font = UiTheme.Regular != null ? UiTheme.Regular : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _bold = UiTheme.Bold != null ? UiTheme.Bold : _font;

            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = -10; // IMGUI modal screens draw on top
            _canvas.pixelPerfect = false;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RefW, RefH);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f; // like the IMGUI HUD: scale with height, ultrawide gets more room

            _hud = Rect("Hud", (RectTransform)transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            _vignette = Raw("OxygenVignette", _hud, Vignette(), new Color(1f, 0f, 0f, 0f));
            Stretch(_vignette.rectTransform);
            _vignette.raycastTarget = false;

            BuildCard();
            BuildCentre();
            BuildHotbar();
            BuildMessages();
            BuildHints();
        }

        // ------------------------------------------------------------------ building

        private void BuildCard()
        {
            _card = Rect("StatusCard", _hud, new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -24), new Vector2(CardW, 200));
            _card.pivot = new Vector2(0, 1);
            var bg = _card.gameObject.AddComponent<Image>();
            bg.sprite = Sliced(UiTheme.Panel, 14);
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.92f);
            var accent = Img("Accent", _card, null, UiTheme.Orange);
            Place(accent.rectTransform, 16, 0, 72, 3);

            _oxygen = Bar("Oxygen", _card, UiTheme.IconOxygen, UiTheme.Cyan, thin: true);
            _cargo = Bar("Cargo", _card, UiTheme.IconCargo, UiTheme.Green, thin: true);
            _credits = IconText("Credits", _card, UiTheme.IconCredits, UiTheme.Yellow);
            _fuel = IconText("Fuel", _card, UiTheme.IconFuel, UiTheme.Cyan);
            _cleaned = Bar("Cleaned", _card, null, UiTheme.Orange, thin: true);
            _wrecks = Label("Wrecks", _card, 18, UiTheme.TextMuted);
            _drones = Label("Drones", _card, 18, UiTheme.Text);
            _radiation = Bar("Radiation", _card, UiTheme.IconRadiation, UiTheme.Green, thin: true);
            _storm = Label("Storm", _card, 18, UiTheme.Text);
            _journal = Label("Journal", _card, 18, UiTheme.Text);
            _zone = Label("Zone", _card, 18, new Color(0.5f, 0.9f, 1f));
        }

        private void BuildCentre()
        {
            var c = Rect("Centre", _hud, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, 10));
            _reticle = Raw("Reticle", c, UiTheme.Reticle, Color.white);
            _knob = Raw("Knob", c, UiTheme.Knob, Color.white);
            _magnetH = Raw("MagnetH", c, Texture2D.whiteTexture, new Color(0.5f, 0.85f, 1f, 0.8f));
            _magnetV = Raw("MagnetV", c, Texture2D.whiteTexture, new Color(0.5f, 0.85f, 1f, 0.8f));
            Center(_knob.rectTransform, 0, 0, 6, 6);
            _prompt = Label("Prompt", c, 24, UiTheme.Text, TextAnchor.MiddleCenter, shadow: true);
            _toolPrompt = Label("ToolPrompt", c, 24, UiTheme.Text, TextAnchor.MiddleCenter, shadow: true);
            _magnetText = Label("MagnetStatus", c, 22, new Color(0.7f, 0.92f, 1f), TextAnchor.MiddleCenter, shadow: true);
            Center(_prompt.rectTransform, 0, -48, 900, 36);
            Center(_toolPrompt.rectTransform, 0, -48, 900, 36);
            Center(_magnetText.rectTransform, 0, -126, 900, 34);
            _cut = Bar("CutProgress", c, null, new Color(1f, 0.55f, 0.15f));
            Center(_cut.Root, 0, -88, 440, 26);
        }

        private void BuildHotbar()
        {
            _hotbar = Rect("Hotbar", _hud, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 34), new Vector2(10, 56));
            _hotbar.pivot = new Vector2(0.5f, 0);
            var bar = GameSession.Hotbar;
            const float w = 210f, gap = 8f;
            float total = bar.Length * w + (bar.Length - 1) * gap;
            for (int i = 0; i < bar.Length; i++)
            {
                var slot = new SlotView();
                var r = Rect("Slot" + (i + 1), _hotbar, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-total * 0.5f + i * (w + gap) + w * 0.5f, 0), new Vector2(w, 50));
                r.pivot = new Vector2(0.5f, 0);
                slot.Back = r.gameObject.AddComponent<Image>();
                slot.Back.sprite = Sliced(UiTheme.Slot, 10);
                slot.Back.type = Image.Type.Sliced;
                slot.Number = Label("Key", r, 17, UiTheme.TextMuted, TextAnchor.MiddleCenter, bold: true);
                Place(slot.Number.rectTransform, 8, 13, 24, 24);
                var keyBg = Img("KeyBack", r, Sliced(UiTheme.BarTrack, 6), new Color(1, 1, 1, 0.9f));
                keyBg.type = Image.Type.Sliced;
                Place(keyBg.rectTransform, 8, 13, 24, 24);
                keyBg.transform.SetSiblingIndex(0);
                slot.Name = Label("Name", r, 19, UiTheme.Text, TextAnchor.MiddleLeft);
                Place(slot.Name.rectTransform, 40, 0, w - 46, 50);
                slot.Underline = Img("Underline", r, null, UiTheme.Orange);
                Place(slot.Underline.rectTransform, 12, 46, w - 24, 3);
                _slots.Add(slot);
            }
        }

        private void BuildMessages()
        {
            for (int i = 0; i < 6; i++)
            {
                var t = Label("Message" + i, _hud, 24, UiTheme.Text, TextAnchor.MiddleCenter, shadow: true);
                var r = t.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
                r.pivot = new Vector2(0.5f, 1f);
                r.anchoredPosition = new Vector2(0, -28 - i * 34);
                r.sizeDelta = new Vector2(1000, 34);
                _messages.Add(t);
            }
        }

        private void BuildHints()
        {
            _hints = Rect("Hints", _hud, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-28, 34), new Vector2(560, 10));
            _hints.pivot = new Vector2(1, 0);
            for (int i = 0; i < 3; i++)
            {
                var t = Label("Hint" + i, _hints, 18, UiTheme.Text, TextAnchor.MiddleRight, shadow: true);
                var r = t.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(1, 0);
                r.pivot = new Vector2(1, 0);
                r.anchoredPosition = new Vector2(0, i * 28);
                r.sizeDelta = new Vector2(560, 26);
                _hintLines.Add(t);
            }
        }

        // ------------------------------------------------------------------ per-frame update

        private void LateUpdate()
        {
            var s = _root != null ? _root.Session : null;
            bool visible = s != null && !_root.TitleOpen;
            _hud.gameObject.SetActive(visible);
            if (!visible)
            {
                _hintTracker.ResetClock();
                return;
            }

            bool modal = _root.ShopOpen || _root.NavigationOpen || _root.IsPaused || _root.JournalOpen || _root.EndingOpen;
            UpdateVignette(s);
            UpdateCard(s);
            UpdateCentre(s, modal);
            _hotbar.gameObject.SetActive(!modal && !_root.IsTraveling);
            if (_hotbar.gameObject.activeSelf)
            {
                UpdateHotbar(s);
            }

            UpdateMessages();
            UpdateHints(s, modal);
        }

        private static bool Blink() => Mathf.Repeat(Time.unscaledTime, 0.6f) < 0.3f;

        private void UpdateVignette(GameSession s)
        {
            float a = 0f;
            if (s.Oxygen.Status == OxygenStatus.Critical && !_root.PlayerInOxygenZone)
            {
                a = 0.45f + 0.3f * Mathf.Sin(Time.unscaledTime * 6f);
            }

            _vignette.color = new Color(1f, 0.05f, 0.05f, a);
            _vignette.enabled = a > 0f;
        }

        private void UpdateCard(GameSession s)
        {
            Color oxygenColor;
            switch (s.Oxygen.Status)
            {
                case OxygenStatus.Critical:
                case OxygenStatus.Depleted:
                    oxygenColor = Blink() ? new Color(1f, 0.2f, 0.2f) : new Color(0.6f, 0.1f, 0.1f);
                    break;
                case OxygenStatus.Warning:
                    oxygenColor = new Color(1f, 0.7f, 0.15f);
                    break;
                default:
                    oxygenColor = new Color(0.35f, 0.8f, 1f);
                    break;
            }

            float y = 16f;
            _oxygen.Set((float)s.Oxygen.Fraction, oxygenColor, UiText.Oxygen(s.Oxygen.Current));
            Row(_oxygen.Root, ref y, 40);
            float cargo = s.Inventory.CapacityUnits > 0 ? (float)s.Inventory.UsedUnits / s.Inventory.CapacityUnits : 0f;
            _cargo.Set(cargo, s.Inventory.IsFull ? UiTheme.Orange : UiTheme.Green, UiText.Cargo(s.Inventory.UsedUnits, s.Inventory.CapacityUnits, s.CargoSpeedFactor));
            Row(_cargo.Root, ref y, 42);
            _credits.text = UiText.Credits(s.Wallet.Credits);
            Row((RectTransform)_credits.transform.parent, ref y, 26);
            _fuel.text = UiText.Fuel(s.Wallet.Fuel, s.Balance.FuelReturnTarget);
            Row((RectTransform)_fuel.transform.parent, ref y, 30);

            int sector = _root.CurrentSector >= 0 ? _root.CurrentSector : _root.CapsulePlace >= 0 ? _root.CapsulePlace : 0;
            var (_, wreckCount) = s.GetSectorWrecks(sector);
            _cleaned.Set((float)s.GetSectorCleanedFraction(sector), UiTheme.Orange, UiText.SectorCleaned(s.GetSectorName(sector), s.GetSectorCleanedFraction(sector)));
            Row(_cleaned.Root, ref y, 38);
            _wrecks.text = UiText.Wrecks(s.DestroyedWreckCountIn(sector), wreckCount);
            Row(_wrecks.rectTransform, ref y, 24);

            bool drones = s.DroneCount > 0;
            _drones.gameObject.SetActive(drones);
            if (drones)
            {
                _drones.text = UiText.DroneStatus(s.BusyDroneCount, s.DroneCount, s.DronesCanWork, _root.IsTraveling, s.DroneDeliveredUnits);
                Row(_drones.rectTransform, ref y, 24);
            }

            int hazardSector = _root.CurrentSector;
            var hazardDef = s.GetSectorHazards(hazardSector);
            bool radiation = s.RadiationDose > 0 || (hazardDef != null && hazardDef.RadiationPerSecond > 0);
            _radiation.Root.gameObject.SetActive(radiation);
            if (radiation)
            {
                var radColor = s.RadiationWarning ? (Blink() ? new Color(0.9f, 1f, 0.2f) : new Color(0.5f, 0.6f, 0.1f)) : new Color(0.55f, 0.9f, 0.3f);
                _radiation.Set((float)s.RadiationDose, radColor, UiText.Radiation(s.RadiationDose));
                Row(_radiation.Root, ref y, 42);
            }

            bool storms = hazardDef != null && hazardDef.HasStorms;
            _storm.gameObject.SetActive(storms);
            if (storms)
            {
                var storm = s.GetStormState(hazardSector);
                _storm.color = storm.Phase == StormPhase.Active ? new Color(1f, 0.45f, 0.3f) : storm.Phase == StormPhase.Warning ? new Color(1f, 0.8f, 0.3f) : UiTheme.Text;
                _storm.text = UiText.StormStatus(storm);
                Row(_storm.rectTransform, ref y, 24);
            }

            var story = _root.Story;
            bool journal = story != null && s.Story.Delivered.Count > 0;
            _journal.gameObject.SetActive(journal);
            if (journal)
            {
                bool pending = story.PendingChoice != null;
                int unread = story.UnreadCount;
                _journal.color = pending || unread > 0 ? (Blink() ? new Color(1f, 0.85f, 0.35f) : new Color(1f, 0.7f, 0.2f)) : UiTheme.TextMuted;
                _journal.text = UiText.JournalStatus(unread, pending);
                Row(_journal.rectTransform, ref y, 24);
            }

            var zone = _root.CurrentOxygenZone;
            _zone.gameObject.SetActive(zone != null);
            if (zone != null)
            {
                _zone.text = UiText.InZone(zone.Label);
                Row(_zone.rectTransform, ref y, 24);
            }

            _card.sizeDelta = new Vector2(CardW, y + 10f);
        }

        private static void Row(RectTransform r, ref float y, float height)
        {
            r.anchorMin = r.anchorMax = new Vector2(0, 1);
            r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(16, -y);
            r.sizeDelta = new Vector2(CardW - 32, height - 6);
            y += height;
        }

        private void UpdateCentre(GameSession s, bool modal)
        {
            var target = _root.Interactor != null ? _root.Interactor.Target : null;
            bool aim = target != null;
            _reticle.texture = aim ? UiTheme.ReticleActive : UiTheme.Reticle;
            _reticle.color = aim ? UiTheme.Orange : new Color(1f, 1f, 1f, 0.75f);
            float size = aim ? 34f : 26f;
            Center(_reticle.rectTransform, 0, 0, size, size);
            _knob.enabled = aim;

            var tools = _root.Tools;
            var point = tools != null ? tools.AimedPoint : null;
            bool pointPrompt = point != null && !s.IsPointCut(point.WreckId, point.PointIndex);
            _prompt.enabled = aim;
            if (aim)
            {
                _prompt.text = target.GetPrompt(_root);
                Center(_prompt.rectTransform, 0, pointPrompt ? -126 : -48, 900, 36);
            }

            bool toolUi = !modal && !_root.IsTraveling && tools != null;
            _toolPrompt.enabled = toolUi && pointPrompt;
            _cut.Root.gameObject.SetActive(false);
            if (_toolPrompt.enabled)
            {
                _toolPrompt.text = s.SelectedTool == ToolKind.Cutter ? UiText.CutterCutPrompt
                    : s.OwnsTool(ToolKind.Cutter) ? UiText.CutterTakePrompt : UiText.CutterBuyPrompt;
                double progress = s.GetCutProgress(point.WreckId, point.PointIndex);
                if (s.SelectedTool == ToolKind.Cutter && progress > 0)
                {
                    double left = (1.0 - progress) * s.CutSecondsFor(point.WreckId);
                    _cut.Root.gameObject.SetActive(true);
                    _cut.Set((float)progress, new Color(1f, 0.55f, 0.15f), UiText.CutProgress(progress, left));
                }
            }

            bool magnet = toolUi && tools.IsMagnetActive;
            _magnetH.enabled = _magnetV.enabled = _magnetText.enabled = magnet;
            if (magnet)
            {
                float ring = 46f + 6f * Mathf.Sin(Time.unscaledTime * 10f);
                Center(_magnetH.rectTransform, 0, 0, ring, 2);
                Center(_magnetV.rectTransform, 0, 0, 2, ring);
                _magnetText.text = UiText.MagnetStatus(tools.PulledCount);
            }
        }

        private void UpdateHotbar(GameSession s)
        {
            var bar = GameSession.Hotbar;
            for (int i = 0; i < bar.Length && i < _slots.Count; i++)
            {
                var tool = bar[i];
                var slot = _slots[i];
                bool owned = s.OwnsTool(tool);
                bool selected = s.SelectedTool == tool;
                slot.Back.sprite = Sliced(selected ? UiTheme.SlotSelected : UiTheme.Slot, 10);
                slot.Back.rectTransform.anchoredPosition = new Vector2(slot.Back.rectTransform.anchoredPosition.x, selected ? 6f : 0f);
                slot.Number.text = (i + 1).ToString();
                slot.Number.color = selected ? UiTheme.Orange : UiTheme.TextMuted;
                slot.Name.text = UiText.ToolName(tool) + (owned ? string.Empty : "  · " + UiText.ToolLocked);
                slot.Name.color = selected ? Color.white : owned ? UiTheme.Text : new Color(1f, 1f, 1f, 0.4f);
                slot.Underline.enabled = selected;
            }
        }

        private void UpdateMessages()
        {
            var msgs = _root.Messages;
            for (int i = 0; i < _messages.Count; i++)
            {
                bool on = i < msgs.Count;
                _messages[i].enabled = on;
                if (on)
                {
                    _messages[i].text = msgs[i].Text;
                    _messages[i].color = msgs[i].Important ? new Color(1f, 0.85f, 0.4f) : UiTheme.Text;
                }
            }
        }

        private void UpdateHints(GameSession s, bool modal)
        {
            var player = _root.Player;
            bool walking = player != null && player.IsGrounded;
            bool seated = player != null && player.IsSeated;
            bool eva = player != null && !_root.PlayerInOxygenZone && !walking && !seated;
            bool hasTools = s.OwnsTool(ToolKind.Magnet) || s.OwnsTool(ToolKind.Cutter);
            _hintTracker.Tick(Time.unscaledDeltaTime);
            _hintTracker.Set(HintKind.Menu, true);
            _hintTracker.Set(HintKind.Eva, eva);
            _hintTracker.Set(HintKind.Walk, walking);
            _hintTracker.Set(HintKind.Tools, eva && hasTools);
            _hintTracker.Set(HintKind.CargoFull, s.Inventory.IsFull);

            int line = 0;
            if (!modal && !_root.IsTraveling)
            {
                foreach (var kind in _hintTracker.Visible())
                {
                    if (line >= _hintLines.Count)
                    {
                        break;
                    }

                    var t = _hintLines[line++];
                    t.enabled = true;
                    t.text = UiText.ContextHint(kind);
                    t.color = new Color(UiTheme.Text.r, UiTheme.Text.g, UiTheme.Text.b, _hintTracker.Alpha(kind));
                }
            }

            for (; line < _hintLines.Count; line++)
            {
                _hintLines[line].enabled = false;
            }
        }

        // ------------------------------------------------------------------ helpers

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

        private static void Place(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = new Vector2(0, 1);
            r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
        }

        private static void Center(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = new Vector2(x, y);
            r.sizeDelta = new Vector2(w, h);
        }

        private static Image Img(string name, RectTransform parent, Sprite sprite, Color color)
        {
            var r = Rect(name, parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            var img = r.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static RawImage Raw(string name, RectTransform parent, Texture tex, Color color)
        {
            var r = Rect(name, parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            var img = r.gameObject.AddComponent<RawImage>();
            img.texture = tex;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private Text Label(string name, RectTransform parent, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool shadow = false, bool bold = false)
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
            if (shadow)
            {
                var sh = r.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
                sh.effectDistance = new Vector2(2f, -2f);
            }

            return t;
        }

        private BarView Bar(string name, RectTransform parent, Texture2D icon, Color color, bool thin = false)
        {
            var bar = new BarView { Root = Rect(name, parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero) };
            float left = icon != null ? 34f : 0f;
            if (icon != null)
            {
                bar.Icon = Raw("Icon", bar.Root, icon, color);
                var ir = bar.Icon.rectTransform;
                ir.anchorMin = new Vector2(0, 0.5f);
                ir.anchorMax = new Vector2(0, 0.5f);
                ir.pivot = new Vector2(0, 0.5f);
                ir.anchoredPosition = new Vector2(0, 0);
                ir.sizeDelta = new Vector2(22, 22);
            }

            var track = Img("Track", bar.Root, Sliced(UiTheme.BarTrack, 8), Color.white);
            track.type = Image.Type.Sliced;
            var tr = track.rectTransform;
            tr.anchorMin = new Vector2(0, thin ? 0f : 0f);
            tr.anchorMax = new Vector2(1, thin ? 0f : 1f);
            tr.pivot = new Vector2(0, 0);
            tr.offsetMin = new Vector2(left, 0);
            tr.offsetMax = new Vector2(0, thin ? 8 : 0);

            bar.Fill = Img("Fill", tr, FillSprite(), color);
            bar.Fill.type = Image.Type.Filled;
            bar.Fill.fillMethod = Image.FillMethod.Horizontal;
            bar.Fill.fillOrigin = 0;
            var fr = bar.Fill.rectTransform;
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = Vector2.one;
            fr.offsetMin = new Vector2(2, 2);
            fr.offsetMax = new Vector2(-2, -2);
            var gloss = Raw("Gloss", fr, UiTheme.BarGloss, new Color(1f, 1f, 1f, 0.35f));
            Stretch(gloss.rectTransform);

            bar.Label = Label("Label", bar.Root, thin ? 18 : 19, UiTheme.Text, TextAnchor.MiddleLeft, shadow: true);
            var lr = bar.Label.rectTransform;
            lr.anchorMin = new Vector2(0, thin ? 0 : 0);
            lr.anchorMax = new Vector2(1, 1);
            lr.offsetMin = new Vector2(left + (thin ? 0 : 10), thin ? 10 : 0);
            lr.offsetMax = new Vector2(-6, 0);
            return bar;
        }

        private Text IconText(string name, RectTransform parent, Texture2D icon, Color iconColor)
        {
            var row = Rect(name, parent, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            var ic = Raw("Icon", row, icon, iconColor);
            var ir = ic.rectTransform;
            ir.anchorMin = ir.anchorMax = new Vector2(0, 0.5f);
            ir.pivot = new Vector2(0, 0.5f);
            ir.sizeDelta = new Vector2(20, 20);
            ir.anchoredPosition = new Vector2(1, 0);
            var t = Label("Text", row, 19, UiTheme.Text);
            var tr = t.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(34, 0);
            tr.offsetMax = Vector2.zero;
            return t;
        }

        private static readonly Dictionary<Texture2D, Sprite> SpriteCache = new Dictionary<Texture2D, Sprite>();
        private static Sprite _fill;

        private static Sprite Sliced(Texture2D tex, float border)
        {
            if (tex == null)
            {
                return null;
            }

            if (!SpriteCache.TryGetValue(tex, out var sp) || sp == null)
            {
                sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                    new Vector4(border, border, border, border));
                SpriteCache[tex] = sp;
            }

            return sp;
        }

        private static Sprite FillSprite()
        {
            if (_fill == null)
            {
                var tex = Texture2D.whiteTexture;
                _fill = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }

            return _fill;
        }

        private static Texture2D _vignetteTex;

        private static Texture2D Vignette()
        {
            if (_vignetteTex != null)
            {
                return _vignetteTex;
            }

            const int n = 128;
            _vignetteTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "HudVignette" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)) * 0.6f + new Vector2(u, v).magnitude * 0.4f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 1.08f, d));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            }

            _vignetteTex.SetPixels32(px);
            _vignetteTex.Apply();
            return _vignetteTex;
        }
    }

    public enum HintKind
    {
        Menu,
        Eva,
        Walk,
        Tools,
        CargoFull,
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

        private readonly float[] _shownFor = new float[5];
        private readonly float[] _cooldown = new float[5];
        private readonly bool[] _active = new bool[5];
        private readonly bool[] _was = new bool[5];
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
