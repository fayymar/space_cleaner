using UnityEngine;
using UnityEngine.UI;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>The PDA hologram: building its canvas, the card "new letter" and the light from the projector.</summary>
    public sealed partial class V2PdaScreen
    {
        // layout in canvas units from the upper left corner
        private const float Margin = 30f, TabsTop = 66f, TabHeight = 70f, ContentTop = 152f, ContentBottom = 592f;
        private const float ListWidth = 372f, RowHeight = 62f, RowStep = 70f, AnswerX = 428f, AnswerHeight = 42f, AnswerStep = 50f, BodyTop = 222f;
        private const float RightWidth = Width - Margin - AnswerX, TableRowStep = 38f;

        private static RectTransform At(string name, RectTransform parent, float x, float y, float w, float h)
            => UiKit.Rect(name, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y), new Vector2(w, h), new Vector2(0f, 1f));

        private static Text Label(RectTransform parent, string name, float x, float y, float w, float h, int size, Color color,
            TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = false, bool wrap = false)
        {
            var t = UiKit.Label(parent, name, size, color, anchor, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -y), new Vector2(w, h), bold, wrap);
            t.rectTransform.pivot = new Vector2(0f, 1f);
            t.rectTransform.anchoredPosition = new Vector2(x, -y);
            return t;
        }

        /// <summary>One line that is cut at its right end instead of running over its neighbour.</summary>
        private static Text Cut(Text t)
        {
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        private HoloPlate Panel(RectTransform r)
        {
            var p = r.gameObject.AddComponent<HoloPlate>();
            p.raycastTarget = false;
            p.Glow = GameSettings.HudGlow;
            return p;
        }

        private Canvas WorldCanvas(string name, float w, float h, Vector2 pivot, out RectTransform rect, out CanvasGroup group)
        {
            var go = new GameObject(name, typeof(RectTransform));
            rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.pivot = pivot;
            rect.sizeDelta = new Vector2(w, h);
            rect.localScale = Vector3.one * (Metres / Width);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 20;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f; // sharp letters at 1440p and 4K
            group = go.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;
            return canvas;
        }

        private void BuildScreen()
        {
            _canvas = WorldCanvas("Hologram", Width, Height, new Vector2(0.5f, 0f), out _canvasRect, out _group);
            _canvasRect.localPosition = LowerEdge;
            var plate = Panel(UiKit.Rect("Plate", _canvasRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero));
            plate.Body = Plate;
            plate.Lines = true;
            plate.Chamfer = 46f;
            plate.Stroke = 3f;
            plate.GlowWidth = 12f;
            plate.Set(Cyan, 0f, HoloPlate.Shape.Cut);

            _header = Label(_canvasRect, "Header", Margin, 20f, 640f, 36f, 27, Cyan, bold: true);
            _oxygen = Label(_canvasRect, "Oxygen", Width - 300f - 60f, 20f, 300f, 36f, 27, Color.white, TextAnchor.MiddleRight, true);

            var icons = new[] { HudIcon.Mail, HudIcon.LifeSupport, HudIcon.Magnet, HudIcon.Map, HudIcon.Statistics };
            float step = (Width - 2f * Margin + 10f) / PageCount;
            for (int i = 0; i < PageCount; i++)
            {
                int page = i;
                var r = At("Tab" + i, _canvasRect, Margin + i * step, TabsTop, step - 10f, TabHeight);
                _tabPlates[i] = Panel(r);
                _tabIcons[i] = UiKit.Icon(r, "Icon", icons[i], new Vector2(0.5f, 1f), new Vector2(0f, -23f), 30f, Cyan);
                _tabTexts[i] = Label(r, "Text", 0f, 42f, step - 10f, 24f, 20, Cyan, TextAnchor.MiddleCenter);
                _hot.Add(new Hot
                {
                    Rect = r,
                    Plate = _tabPlates[i],
                    Click = () =>
                    {
                        _root.Play(SfxKind.Click, 0.5f);
                        Show((Page)page);
                    },
                });
            }

            _tabDot = UiKit.Fill(At("Unread", (RectTransform)_tabPlates[0].transform, step * 0.5f + 16f, 8f, 12f, 12f), Orange);

            _lettersPage = At("Letters", _canvasRect, 0f, 0f, Width, Height);
            BuildLetters(_lettersPage);
            _tablePage = At("Table", _canvasRect, 0f, 0f, Width, Height);
            for (int i = 0; i < TableRows; i++)
            {
                float y = ContentTop + 2f + i * TableRowStep;
                _names[i] = Label(_tablePage, "Name" + i, Margin + 8f, y, 640f, TableRowStep - 4f, 22, HudPalette.OffWhite);
                _values[i] = Label(_tablePage, "Value" + i, Width - Margin - 8f - 420f, y, 420f, TableRowStep - 4f, 22, Color.white, TextAnchor.MiddleRight, true);
                _rules[i] = UiKit.Fill(At("Rule" + i, _tablePage, Margin, y + TableRowStep - 3f, Width - 2f * Margin, 1f), new Color(Cyan.r, Cyan.g, Cyan.b, 0.22f));
            }

            _advice = Cut(Label(_canvasRect, "Advice", Margin + 40f, ContentBottom + 10f, 700f, 34f, 18, Cyan));
            var close = At("Close", _canvasRect, Width - Margin - 200f, ContentBottom + 8f, 200f, 36f);
            var closePlate = Panel(close);
            closePlate.Set(Cyan, 0.08f, HoloPlate.Shape.Frame);
            _close = Label(close, "Text", 0f, 0f, 200f, 36f, 19, Cyan, TextAnchor.MiddleCenter);
            _hot.Add(new Hot { Rect = close, Plate = closePlate, Click = () => _root.SetStatsOpen(false) });
        }

        private void BuildLetters(RectTransform page)
        {
            for (int i = 0; i < LetterRows; i++)
            {
                int index = i;
                var r = At("Row" + i, page, Margin, ContentTop + i * RowStep, ListWidth, RowHeight);
                var row = new LetterRow
                {
                    Rect = r,
                    Plate = Panel(r),
                    Dot = UiKit.Fill(At("Dot", r, 12f, 24f, 12f, 12f), Color.clear),
                    From = Cut(Label(r, "From", 36f, 6f, ListWidth - 44f, 28f, 20, Color.white, bold: true)),
                    Title = Cut(Label(r, "Title", 36f, 33f, ListWidth - 44f, 25f, 18, Soft)),
                };
                _rows[i] = row;
                _hot.Add(new Hot
                {
                    Rect = r,
                    Plate = row.Plate,
                    Click = () =>
                    {
                        if (_firstRow + index < _letters.Count)
                        {
                            _root.Play(SfxKind.Click, 0.5f);
                            Select(_letters[_firstRow + index]);
                            Refresh();
                        }
                    },
                });
            }

            UiKit.Fill(At("Divider", page, AnswerX - 18f, ContentTop, 2f, ContentBottom - ContentTop), new Color(Cyan.r, Cyan.g, Cyan.b, 0.28f));
            _empty = Label(page, "Empty", Margin, ContentTop + 6f, ListWidth, 40f, 22, Soft);
            _letterTitle = Cut(Label(page, "LetterTitle", AnswerX, ContentTop - 4f, RightWidth, 38f, 28, Color.white, bold: true));
            _letterFrom = Cut(Label(page, "LetterFrom", AnswerX, ContentTop + 34f, RightWidth, 28f, 20, Orange));
            _letterBody = Label(page, "LetterBody", AnswerX, BodyTop, RightWidth, ContentBottom - BodyTop, 24, HudPalette.OffWhite, TextAnchor.UpperLeft, wrap: true);
            _letterBody.lineSpacing = 1.06f;
            _letterBody.verticalOverflow = VerticalWrapMode.Truncate;
            _letterBody.resizeTextForBestFit = true; // the contract amendment is the longest; letters with answers stay large
            _letterBody.resizeTextMinSize = MinBodySize;
            _letterBody.resizeTextMaxSize = 24;
            _answered = Label(page, "Answered", AnswerX, ContentBottom - 54f, RightWidth, 54f, 19, Cyan, wrap: true);
            for (int i = 0; i < MaxAnswers; i++)
            {
                int index = i;
                var r = At("Answer" + i, page, AnswerX, ContentBottom - AnswerHeight, RightWidth, AnswerHeight);
                _answerPlates[i] = Panel(r);
                _answerTexts[i] = Cut(Label(r, "Text", 14f, 0f, RightWidth - 28f, AnswerHeight, 20, Cyan));
                _hot.Add(new Hot { Rect = r, Plate = _answerPlates[i], Click = () => Answer(index) });
            }
        }

        /// <summary>The smallest letters a text may shrink to.</summary>
        public const int MinBodySize = 17;

        private void BuildCard()
        {
            _card = WorldCanvas("LetterCard", CardWidth, CardHeight, new Vector2(0.5f, 0.5f), out _cardRect, out _cardGroup);
            var plate = Panel(UiKit.Rect("Plate", _cardRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero));
            plate.Body = new Color(0.07f, 0.05f, 0.035f, 0.9f);
            plate.Chamfer = 18f;
            plate.Stroke = 2.4f;
            plate.GlowWidth = 10f;
            plate.Set(Orange, 0f, HoloPlate.Shape.Cut);
            UiKit.Icon(_cardRect, "Icon", HudIcon.Mail, new Vector2(0f, 1f), new Vector2(52f, -52f), 62f, Orange).Stroke = 4f;
            _cardHead = Label(_cardRect, "Head", 102f, 12f, CardWidth - 116f, 26f, 19, Orange);
            _cardFrom = Cut(Label(_cardRect, "From", 102f, 38f, CardWidth - 116f, 34f, 25, Color.white, bold: true));
            _cardTitle = Cut(Label(_cardRect, "Title", 102f, 72f, CardWidth - 116f, 28f, 19, HudPalette.OffWhite));
            _cardKey = Label(_cardRect, "Key", 102f, 106f, CardWidth - 116f, 30f, 20, Cyan, bold: true);
        }

        private void BuildBeam()
        {
            _beamMesh = new Mesh { name = "PdaBeam", hideFlags = HideFlags.DontSave };
            _beamMesh.MarkDynamic();
            _beamMesh.vertices = _beamCorners;
            _beamMesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            _beamMesh.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 }; // seen from both sides
            _beam = HoloMeshes.Part("Beam", transform, _beamMesh, HoloMeshes.Holo, ToolViewModel.ViewModelLayer);
        }
    }

    /// <summary>A flat piece of the hologram: body colour, outline and, for the large one, thin scan lines.</summary>
    public sealed class HoloPlate : HudGraphic
    {
        public enum Shape
        {
            Frame,
            /// <summary>Two corners cut off: upper right and lower left.</summary>
            Cut,
            /// <summary>Only the lower line (tabs, rows).</summary>
            Underline,
        }

        private Color _tone = Color.white, _body = Color.clear;
        private float _fill;
        private Shape _shape;
        private bool _hover;

        public float Chamfer { get; set; } = 10f;
        public float Stroke { get; set; } = 2f;
        public bool Lines { get; set; }

        /// <summary>Colour of the body; clear = the outline's colour at the strength given to <see cref="Set"/>.</summary>
        public Color Body { get => _body; set => SetDirty(ref _body, value); }

        /// <summary>The mouse is on it.</summary>
        public bool Hover { get => _hover; set => SetDirty(ref _hover, value); }

        public void Set(Color tone, float fill, Shape shape)
        {
            SetDirty(ref _tone, tone);
            SetDirty(ref _fill, fill);
            SetDirty(ref _shape, shape);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            float c = _shape == Shape.Cut ? Mathf.Min(Chamfer, Mathf.Min(r.width, r.height) * 0.4f) : 0f;
            var p = new[]
            {
                new Vector2(r.xMin + c, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax - c),
                new Vector2(r.xMax - c, r.yMax), new Vector2(r.xMin, r.yMax), new Vector2(r.xMin, r.yMin + c),
            };
            float fill = Mathf.Clamp01(_fill + (_hover ? 0.14f : 0f));
            var body = _body.a > 0f ? _body : HudPalette.WithAlpha(_tone, fill);
            if (body.a > 0.001f)
            {
                var col = Tint(body);
                int first = vh.currentVertCount;
                var v = UIVertex.simpleVert;
                v.color = col;
                v.uv0 = Solid;
                foreach (var q in p)
                {
                    v.position = q;
                    vh.AddVert(v);
                }

                for (int i = 1; i + 1 < p.Length; i++)
                {
                    vh.AddTriangle(first, first + i + 1, first + i);
                }
            }

            if (Lines)
            {
                var dark = Tint(new Color(0f, 0f, 0f, 0.16f));
                for (float y = r.yMin + c; y < r.yMax - c; y += 5f)
                {
                    Rect(vh, new Rect(r.xMin, y, r.width, 2f), dark);
                }
            }

            int edges = _shape == Shape.Underline ? 1 : p.Length; // the first edge is the lower one
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < edges; i++)
                {
                    var a = p[i];
                    var b = p[(i + 1) % p.Length];
                    if ((b - a).sqrMagnitude < 1e-4f)
                    {
                        continue;
                    }

                    if (pass == 0)
                    {
                        GlowLine(vh, a, b, Stroke, _tone);
                    }
                    else
                    {
                        Line(vh, a, b, Stroke, Tint(_tone));
                    }
                }
            }
        }
    }
}
