using System;
using System.Collections.Generic;
using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The PDA's screen: a hologram above the projector on the left forearm (owner, 02.01.2027: "hologram over the arm", instead
    /// of a flat menu). A world-space canvas of the view-model camera, so it belongs to the arm, keeps its size at every field of
    /// view and is lit and bloomed like the hands. Tabs: letters, suit, tools, sectors, statistics. Mouse: tabs, letters,
    /// answers. Keys: ← → tabs, ↑ ↓ letters, 1–3 answers, Tab or Esc closes. The world keeps running, so the oxygen stays in
    /// the header. The same class shows the card "new letter" beside the blinking wrist.
    /// </summary>
    [DefaultExecutionOrder(60)] // after ToolViewModel: the beam starts at the projector's place of this frame
    public sealed partial class V2PdaScreen : MonoBehaviour
    {
        public enum Page { Letters, Suit, Tools, Sectors, Statistics }

        public const int PageCount = 5;

        /// <summary>Canvas units; at 1080p one unit is about one pixel.</summary>
        public const float Width = 1040f, Height = 650f;

        /// <summary>Width of the hologram in head space, metres, and the middle of its lower edge.</summary>
        private const float Metres = 0.5f;
        private static readonly Vector3 LowerEdge = new Vector3(0f, -0.089f, 0.42f);

        /// <summary>The card beside the wrist.</summary>
        private static readonly Vector3 CardPlace = new Vector3(-0.285f, -0.055f, 0.42f);
        private const float CardSeconds = 8f, CardWidth = 440f, CardHeight = 150f;

        private const int LetterRows = 6, MaxAnswers = 3, TableRows = 14;
        private const float RefreshSeconds = 0.25f;

        private static readonly Color Cyan = HudPalette.EmissiveCyan;
        private static readonly Color Orange = new Color(1f, 0.56f, 0.2f);
        private static readonly Color Soft = new Color(0.66f, 0.9f, 0.88f, 0.85f);
        private static readonly Color Plate = new Color(0.012f, 0.1f, 0.125f, 0.86f);

        private sealed class Hot
        {
            public RectTransform Rect;
            public HoloPlate Plate;
            public Action Click;
        }

        private sealed class LetterRow
        {
            public RectTransform Rect;
            public HoloPlate Plate;
            public Image Dot;
            public Text From, Title;
        }

        private V2Root _root;
        private ToolViewModel _hands;
        private RectTransform _canvasRect, _cardRect;
        private Canvas _canvas, _card;
        private CanvasGroup _group, _cardGroup;
        private MeshRenderer _beam;
        private Mesh _beamMesh;
        private readonly Vector3[] _beamCorners = new Vector3[4];
        private MaterialPropertyBlock _block;

        private Text _header, _oxygen, _advice, _close;
        private readonly HoloPlate[] _tabPlates = new HoloPlate[PageCount];
        private readonly VectorIcon[] _tabIcons = new VectorIcon[PageCount];
        private readonly Text[] _tabTexts = new Text[PageCount];
        private Image _tabDot;
        private RectTransform _lettersPage, _tablePage;
        private readonly LetterRow[] _rows = new LetterRow[LetterRows];
        private Text _empty, _letterTitle, _letterFrom, _letterBody, _answered;
        private readonly HoloPlate[] _answerPlates = new HoloPlate[MaxAnswers];
        private readonly Text[] _answerTexts = new Text[MaxAnswers];
        private readonly Text[] _names = new Text[TableRows], _values = new Text[TableRows];
        private readonly Image[] _rules = new Image[TableRows];
        private Text _cardHead, _cardFrom, _cardTitle, _cardKey;

        private readonly List<Hot> _hot = new List<Hot>();
        private Hot _hovered;
        private readonly List<StoryMessage> _letters = new List<StoryMessage>(); // newest first
        private int _firstRow;
        private bool _open;
        private float _refresh;
        private StoryMessage _cardLetter;

        public Page Current { get; private set; } = Page.Suit;

        /// <summary>The letter on the screen, or null.</summary>
        public StoryMessage Selected { get; private set; }

        public bool Visible => _canvas.enabled;
        public bool CardVisible => _card.enabled;
        public Canvas Canvas => _canvas;
        public Text BodyText => _letterBody;
        public RectTransform AnswerRect(int i) => _answerPlates[i].rectTransform;
        public RectTransform TabRect(Page p) => _tabPlates[(int)p].rectTransform;

        public static V2PdaScreen Create(V2Root root, ToolViewModel hands)
        {
            var go = new GameObject("PdaScreen") { layer = ToolViewModel.ViewModelLayer };
            go.transform.SetParent(hands.transform, false);
            var s = go.AddComponent<V2PdaScreen>();
            s._root = root;
            s._hands = hands;
            s._block = new MaterialPropertyBlock();
            UiTheme.Ensure();
            s.BuildScreen();
            s.BuildCard();
            s.BuildBeam();
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = ToolViewModel.ViewModelLayer;
            }

            s._canvas.enabled = false;
            s._card.enabled = false;
            s._beam.enabled = false;
            return s;
        }

        private void OnDestroy()
        {
            if (_beamMesh != null)
            {
                Destroy(_beamMesh);
            }
        }

        // ------------------------------------------------------------------ frame

        private void LateUpdate()
        {
            if (_root == null || _root.Game == null || _hands == null)
            {
                return;
            }

            if (_root.StatsOpen != _open)
            {
                _open = _root.StatsOpen;
                if (_open)
                {
                    Opened();
                }
            }

            float raise = _hands.PdaRaise;
            bool show = raise > 0.01f && !_root.CutsceneRunning;
            if (_canvas.enabled != show)
            {
                _canvas.enabled = show;
                _beam.enabled = show;
            }

            UpdateCard();
            if (!show)
            {
                return;
            }

            // unfolds out of the projector's light
            float t = Mathf.SmoothStep(0f, 1f, raise);
            float scale = Metres / Width;
            _canvasRect.localScale = new Vector3(scale * Mathf.Lerp(0.55f, 1f, t), scale * Mathf.Lerp(0.04f, 1f, t), scale);
            _group.alpha = t;
            UpdateBeam(t);

            if (_open)
            {
                _refresh -= Time.unscaledDeltaTime;
                if (_refresh <= 0f)
                {
                    Refresh();
                }

                if (raise > 0.6f && !_root.Paused && !_root.SettingsOpen && !_root.DevMenuOpen)
                {
                    ReadInput();
                }
            }
        }

        /// <summary>A letter nobody has read comes first; otherwise the page that was open last time.</summary>
        private void Opened()
        {
            CollectLetters();
            var unread = _root.Mail?.NewestUnread;
            if (unread != null)
            {
                Current = Page.Letters;
                Select(unread);
            }
            else if (Selected != null && !_letters.Contains(Selected))
            {
                Selected = null; // another run or another language
            }

            Show(Current);
        }

        public void Show(Page page)
        {
            Current = page;
            if (page == Page.Letters)
            {
                CollectLetters();
                if (Selected == null && _letters.Count > 0)
                {
                    Select(_letters[0]);
                }
            }

            Refresh();
        }

        private void Step(int by)
        {
            _root.Play(SfxKind.Click, 0.5f);
            Show((Page)(((int)Current + by + PageCount) % PageCount));
        }

        private void CollectLetters()
        {
            _letters.Clear();
            if (_root.Mail != null)
            {
                _letters.AddRange(_root.Mail.Arrived());
                _letters.Reverse();
            }

            if (Selected != null)
            {
                Selected = _letters.Find(m => m.Id == Selected.Id);
            }
        }

        /// <summary>Opens a letter: it counts as read from now on.</summary>
        public void Select(StoryMessage letter)
        {
            Selected = letter;
            if (letter == null)
            {
                return;
            }

            _root.Mail.MarkRead(letter.Id);
            int i = _letters.IndexOf(letter);
            _firstRow = Mathf.Clamp(_firstRow, Mathf.Max(0, i - LetterRows + 1), Mathf.Max(0, i));
            _firstRow = Mathf.Clamp(_firstRow, 0, Mathf.Max(0, _letters.Count - LetterRows));
        }

        private void StepLetter(int by)
        {
            int i = _letters.IndexOf(Selected);
            int next = Mathf.Clamp(i + by, 0, _letters.Count - 1);
            if (Current == Page.Letters && _letters.Count > 0 && next != i)
            {
                _root.Play(SfxKind.Click, 0.5f);
                Select(_letters[next]);
                Refresh();
            }
        }

        public bool Answer(int index)
        {
            if (Current != Page.Letters || Selected == null || index < 0 || index >= Selected.Options.Count || _root.Mail.AnswerTo(Selected) != null)
            {
                return false;
            }

            bool done = _root.AnswerLetter(Selected.Id, Selected.Options[index].Id);
            Refresh();
            return done;
        }

        // ------------------------------------------------------------------ input

        private void ReadInput()
        {
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Hover(HotAt(mouse.position.ReadValue()));
                if (mouse.leftButton.wasPressedThisFrame && _hovered != null)
                {
                    _hovered.Click();
                }

                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f)
                {
                    StepLetter(wheel > 0f ? -1 : 1);
                }
            }

            var kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (kb.leftArrowKey.wasPressedThisFrame)
            {
                Step(-1);
            }
            else if (kb.rightArrowKey.wasPressedThisFrame)
            {
                Step(1);
            }
            else if (kb.upArrowKey.wasPressedThisFrame)
            {
                StepLetter(-1);
            }
            else if (kb.downArrowKey.wasPressedThisFrame)
            {
                StepLetter(1);
            }
            else if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)
            {
                Answer(0);
            }
            else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame)
            {
                Answer(1);
            }
            else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame)
            {
                Answer(2);
            }
        }

        private Hot HotAt(Vector2 screen)
        {
            foreach (var h in _hot)
            {
                if (h.Rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(h.Rect, screen, _hands.ViewCamera))
                {
                    return h;
                }
            }

            return null;
        }

        private void Hover(Hot h)
        {
            if (h == _hovered)
            {
                return;
            }

            if (_hovered != null)
            {
                _hovered.Plate.Hover = false;
            }

            _hovered = h;
            if (h != null)
            {
                h.Plate.Hover = true;
            }
        }

        /// <summary>A click at a point of the screen in pixels (tests use the same way as the mouse). False when nothing is there.</summary>
        public bool ClickAt(Vector2 screen)
        {
            var h = HotAt(screen);
            h?.Click();
            return h != null;
        }

        // ------------------------------------------------------------------ light and card

        private void UpdateBeam(float t)
        {
            var projector = _hands.Projector;
            if (projector == null)
            {
                _beam.enabled = false;
                return;
            }

            var from = transform.InverseTransformPoint(projector.LightCentre);
            var half = transform.InverseTransformVector(projector.LightHalf);
            float width = Metres * 0.47f * Mathf.Lerp(0.55f, 1f, t);
            _beamCorners[0] = from - half;
            _beamCorners[1] = from + half;
            _beamCorners[2] = LowerEdge + Vector3.right * width;
            _beamCorners[3] = LowerEdge + Vector3.left * width;
            _beamMesh.vertices = _beamCorners;
            _beamMesh.RecalculateBounds();
            HoloMeshes.Tint(_beam, _block, new Color(0.22f, 0.87f, 0.92f, 0.55f * t));
        }

        private void UpdateCard()
        {
            float age = Time.unscaledTime - _root.LastLetterAt;
            var letter = _root.LastLetter;
            bool show = letter != null && age < CardSeconds && !_root.IsModalOpen && _root.Mail != null && !_root.Mail.IsRead(letter.Id);
            if (_card.enabled != show)
            {
                _card.enabled = show;
            }

            if (!show)
            {
                _cardLetter = null;
                return;
            }

            if (_cardLetter != letter)
            {
                _cardLetter = letter;
                _cardHead.text = V2Text.LetterNew;
                _cardFrom.text = letter.From;
                _cardTitle.text = letter.Title;
                _cardKey.text = V2Text.LetterRead;
            }

            _cardGroup.alpha = Mathf.Clamp01(age / 0.25f) * Mathf.Clamp01((CardSeconds - age) / 0.6f);
            float aspect = _hands.ViewCamera != null ? Mathf.Clamp(_hands.ViewCamera.aspect / 1.7778f, 0.72f, 1.3f) : 1f;
            var at = CardPlace;
            at.x = at.x * aspect + (aspect < 1f ? 0.02f : 0f);
            _cardRect.localPosition = at;
        }

        // ------------------------------------------------------------------ contents

        private static void Put(Text t, string s)
        {
            if (t.text != s)
            {
                t.text = s;
            }
        }

        private static void Active(Component c, bool on)
        {
            if (c.gameObject.activeSelf != on)
            {
                c.gameObject.SetActive(on);
            }
        }

        /// <summary>Writes the open page (four times a second, and at once after every click).</summary>
        private void Refresh()
        {
            _refresh = RefreshSeconds;
            Put(_header, V2Text.PdaHeader + " · " + V2Text.PdaTab((int)Current).ToUpperInvariant());
            Put(_oxygen, UiText.PdaOxygen(_root.Oxygen.Current));
            var o2 = _root.Oxygen.Status;
            _oxygen.color = o2 == OxygenStatus.Critical || o2 == OxygenStatus.Depleted ? HudPalette.WarningRed : o2 == OxygenStatus.Warning ? HudPalette.HazardYellow : Color.white;
            Put(_close, V2Text.PdaClose);
            for (int i = 0; i < PageCount; i++)
            {
                bool on = i == (int)Current;
                var tone = on ? Orange : Cyan;
                Put(_tabTexts[i], V2Text.PdaTab(i));
                _tabTexts[i].color = tone;
                _tabIcons[i].Tone = tone;
                _tabPlates[i].Set(tone, on ? 0.2f : 0f, HoloPlate.Shape.Underline);
            }

            Active(_tabDot, _root.Mail != null && _root.Mail.UnreadCount > 0);
            var advice = _root.Advice;
            var item = advice.Cause == V2SlowdownCause.None ? null : _root.Game.Catalog.Find(advice.ItemId);
            Put(_advice, item == null ? string.Empty : V2Text.Advice(advice, item));

            Active(_lettersPage, Current == Page.Letters);
            Active(_tablePage, Current != Page.Letters);
            switch (Current)
            {
                case Page.Letters: FillLetters(); break;
                case Page.Suit: FillSuit(); break;
                case Page.Tools: FillTools(); break;
                case Page.Sectors: FillSectors(); break;
                default: FillStatistics(); break;
            }
        }

        private void FillLetters()
        {
            CollectLetters();
            for (int i = 0; i < LetterRows; i++)
            {
                int k = _firstRow + i;
                bool used = k < _letters.Count;
                var row = _rows[i];
                Active(row.Plate, used);
                if (!used)
                {
                    continue;
                }

                var m = _letters[k];
                bool on = m == Selected;
                bool waits = m.HasChoice && _root.Mail.AnswerTo(m) == null;
                bool unread = !_root.Mail.IsRead(m.Id);
                row.Plate.Set(on ? Cyan : new Color(Cyan.r, Cyan.g, Cyan.b, 0.28f), on ? 0.16f : 0f, on ? HoloPlate.Shape.Frame : HoloPlate.Shape.Underline);
                row.Dot.color = unread ? Orange : waits ? Cyan : Color.clear;
                Put(row.From, m.From);
                Put(row.Title, m.Title);
            }

            var s = Selected;
            Active(_empty, _letters.Count == 0);
            Put(_empty, V2Text.LettersEmpty);
            Put(_letterTitle, s != null ? s.Title : string.Empty);
            Put(_letterFrom, s != null ? V2Text.LetterFrom(s.From) : string.Empty);
            Put(_letterBody, s != null ? s.Text : string.Empty);
            var given = s != null ? _root.Mail.AnswerTo(s) : null;
            Put(_answered, given != null ? V2Text.LetterAnswered(given.Text) : string.Empty);
            int answers = s != null && given == null ? Mathf.Min(MaxAnswers, s.Options.Count) : 0;
            for (int i = 0; i < MaxAnswers; i++)
            {
                bool used = i < answers;
                Active(_answerPlates[i], used);
                if (used)
                {
                    // the last answer stands on the bottom line
                    _answerPlates[i].rectTransform.anchoredPosition = new Vector2(AnswerX, -(ContentBottom - (answers - i) * AnswerStep + (AnswerStep - AnswerHeight)));
                    _answerPlates[i].Set(i == 0 ? Orange : Cyan, 0.1f, HoloPlate.Shape.Frame);
                    _answerTexts[i].color = i == 0 ? Orange : Cyan;
                    Put(_answerTexts[i], "[" + (i + 1) + "]  " + s.Options[i].Text);
                }
            }

            float bottom = ContentBottom - (answers > 0 ? answers * AnswerStep + 6f : given != null ? 62f : 0f);
            _letterBody.rectTransform.sizeDelta = new Vector2(_letterBody.rectTransform.sizeDelta.x, bottom - BodyTop);
        }

        private int _line;

        private void Line(string name, string value)
        {
            if (_line < TableRows)
            {
                Put(_names[_line], name);
                Put(_values[_line], value);
                Active(_names[_line], true);
                Active(_values[_line], true);
                Active(_rules[_line], true);
                _line++;
            }
        }

        private void EndLines()
        {
            for (int i = _line; i < TableRows; i++)
            {
                Active(_names[i], false);
                Active(_values[i], false);
                Active(_rules[i], false);
            }

            _line = 0;
        }

        private void FillSuit()
        {
            var g = _root.Game;
            Line(V2Text.CreditsLabel, V2Text.Credits(g.Wallet.CreditsCents));
            Line(V2Text.BackpackLabel, V2Text.Pieces(_root.BackpackCount, _root.BackpackCapacity));
            Line(V2Text.FuelLabel, V2Text.Fuel(g.Tank.ContentMilli) + " / " + V2Text.Fuel(g.Tank.CapacityMilli));
            Line(V2Text.Drones, _root.Fleet.CollectorCount.ToString());
            if (_root.Fleet.CollectorCount > 0)
            {
                Line(V2Text.DroneChargeName, V2Text.N((long)g.DroneCharge) + " / " + V2Text.N((long)g.DroneChargeCapacity));
            }

            EndLines();
        }

        private void FillTools()
        {
            for (int i = 0; i < V2Root.ToolCount; i++)
            {
                var tool = (V2Tool)i;
                if (_root.Owns(tool))
                {
                    Line(V2Text.ToolFullName(tool), "[" + (i + 1) + "]");
                }
            }

            EndLines();
        }

        private void FillSectors()
        {
            var g = _root.Game;
            Line(V2Text.ProgressLabel, V2Text.Progress(g.Ledger.BurnedOriginals, g.Ledger.OriginalCount));
            for (int s = 0; g.Sectors != null && s < V2SectorMap.Count; s++)
            {
                string here = s == g.CurrentSector ? "  ·  " + V2Text.MapHere : string.Empty;
                Line(V2Text.SectorName(s) + here, g.IsSectorOpen(s) ? V2Text.Percent(g.SectorBurned(s), g.Sectors.Size[s]) : V2Text.SectorClosed);
            }

            EndLines();
        }

        private void FillStatistics()
        {
            var g = _root.Game;
            Line(V2Text.PlayTime, V2Text.Duration(g.PlaySeconds));
            Line(V2Text.ProgressLabel, V2Text.Progress(g.Ledger.BurnedOriginals, g.Ledger.OriginalCount));
            Line(V2Text.CreditsLabel + V2Text.PerMinute, V2Text.N((long)g.Meter.CreditsPerMinute(g.PlaySeconds)));
            Line(V2Text.IdsPerMinute, V2Text.N((long)g.Meter.IdsPerMinute(g.PlaySeconds)));
            int all = Mathf.Max(1, g.ManualOriginalsBurned + g.AutomatedOriginalsBurned);
            Line(V2Text.ManualShare, (g.ManualOriginalsBurned * 100 / all) + " % / " + (g.AutomatedOriginalsBurned * 100 / all) + " %");
            int h = Mathf.Min(V2Game.HourBuckets - 1, (int)(g.PlaySeconds / 3600));
            int hourAll = Mathf.Max(1, g.ManualByHour[h] + g.AutomatedByHour[h]);
            Line(V2Text.Automation + " (" + (h + 1) + (UiText.En ? " h" : " ч") + ")", (g.AutomatedByHour[h] * 100 / hourAll) + " %");
            Line(V2Text.FurnaceYield, "×" + (g.FurnaceStats.CreditYieldBp / 10000.0).ToString("0.00") + " / ×" + (g.FurnaceStats.FuelYieldBp / 10000.0).ToString("0.00"));
            Line(V2Text.Earned, V2Text.Credits(g.Wallet.TotalEarnedCents));
            Line(V2Text.Spent, V2Text.Credits(g.Wallet.TotalSpentCents));
            Line(V2Text.RareIncome, V2Text.Credits(g.RareBonusPaidCents));
            Line(V2Text.OverflowIncome, V2Text.Credits(g.OverflowCreditsCents));
            EndLines();
        }
    }
}
