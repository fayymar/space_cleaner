using System.Collections;
using System.Globalization;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The terminal's icons and letters are made on first use, which froze the first opening of the shop for a quarter of a
    /// second. They are prepared here instead, one small step per frame, while the title or the first seconds of play run.
    /// </summary>
    public sealed partial class V2Hud
    {
        private const string Letters = "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя"
            + "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,:;!?%/+-—–×·()[]<>«»\"'₂²→\u00A0";

        private IEnumerator _warmUp;

        private const float LetterBudgetMs = 2f;

        private IEnumerator _letters;
        private int _rehearsed;
        private float _shopMs;

        /// <summary>Time spent drawing the shop in the previous frame, ms (benchmark).</summary>
        public float ShopDrawMs { get; private set; }

        /// <summary>Slowest hidden rehearsal of a shop tab, ms (benchmark); 0 until the first one.</summary>
        public float RehearsalMs { get; private set; }

        /// <summary>What each preparation step cost: the letters (slowest frame, total), then every tab, ms (benchmark).</summary>
        public string RehearsalLog { get; private set; } = "";

        /// <summary>Every tab was drawn once off screen.</summary>
        public bool Rehearsed => _rehearsed >= Tabs.Length;

        private float _letterMax, _letterSum, _fontMs;
        private bool _lettersReady, _fontsReady;
        private string _letterSlowest = "";
        private int _letterStep;

        /// <summary>
        /// The menu text of Unity 6 has its own glyph atlas, which Font.RequestCharactersInTexture does not fill: only drawing
        /// the letters does. A few letters at a time, up to <see cref="LetterBudgetMs"/> per frame. False when all are done.
        /// </summary>
        private bool DrawLetters()
        {
            _letters ??= LetterSteps();
            double t0 = Time.realtimeSinceStartupAsDouble;
            bool more;
            float ms = 0f, before, slowest = 0f;
            int at = 0;
            do
            {
                before = ms;
                more = _letters.MoveNext();
                _letterStep++;
                ms = (float)((Time.realtimeSinceStartupAsDouble - t0) * 1000.0);
                if (ms - before > slowest)
                {
                    slowest = ms - before;
                    at = _letterStep;
                }
            }
            while (more && ms < LetterBudgetMs);
            if (ms > _letterMax)
            {
                _letterMax = ms;
                _letterSlowest = " (step " + at + ")";
            }

            _letterSum += ms;
            return more;
        }

        private IEnumerator LetterSteps()
        {
            const int n = 4;
            var r = new Rect(0f, 0f, 600f, 80f);
            foreach (var style in new[] { _label, _small, _big, _button, _tab, _s20, _s20B, _s22, _s22B, _s28B })
            {
                for (int bold = 0; bold < (style == _label || style == _small || style == _s20 ? 2 : 1); bold++)
                {
                    for (int i = 0; i < Letters.Length; i += n)
                    {
                        string s = Letters.Substring(i, Mathf.Min(n, Letters.Length - i));
                        GUI.Label(r, bold == 1 ? "<b>" + s + "</b>" : s, style);
                        yield return null;
                    }
                }
            }
        }

        /// <summary>
        /// Draws each tab once beyond the right edge of the screen, one per frame, after the icons and letters are ready: the
        /// first real opening then repeats work that was done before. Repaint only, so no control can react to the mouse.
        /// </summary>
        private void RehearseShop(float w)
        {
            if (_rehearsed >= Tabs.Length || Event.current.type != EventType.Repaint || (!WarmedUp && _fontsReady))
            {
                return;
            }

            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Translate(new Vector3(Screen.width * 2f, 0f, 0f)) * matrix;
            if (!_fontsReady)
            {
                // the first letter of a font opens the font file: in the very first frame, which is part of the loading
                _fontsReady = true;
                double f0 = Time.realtimeSinceStartupAsDouble;
                GUI.Label(new Rect(0f, 0f, 600f, 80f), "А<b>А</b>₂²→", _label); // the rare signs come from a fallback font, also slow to find
                GUI.Label(new Rect(0f, 0f, 600f, 80f), "А", _big);
                _fontMs = (float)((Time.realtimeSinceStartupAsDouble - f0) * 1000.0);
                GUI.matrix = matrix;
                return;
            }

            if (!_lettersReady)
            {
                _lettersReady = !DrawLetters();
                GUI.matrix = matrix;
                if (_lettersReady)
                {
                    RehearsalLog = "fonts=" + _fontMs.ToString("0.0", CultureInfo.InvariantCulture) + " letters max=" + _letterMax.ToString("0.0", CultureInfo.InvariantCulture) + _letterSlowest + " sum=" + _letterSum.ToString("0", CultureInfo.InvariantCulture) + " tabs=";
                }

                return;
            }

            var tab = _tab0;
            string selected = _selectedItem;
            double t0 = Time.realtimeSinceStartupAsDouble;
            _tab0 = Tabs[_rehearsed++];
            _selectedItem = null;
            DrawShop(w);
            GUI.matrix = matrix;
            _tab0 = tab;
            _selectedItem = selected;
            float ms = (float)((Time.realtimeSinceStartupAsDouble - t0) * 1000.0);
            RehearsalMs = Mathf.Max(RehearsalMs, ms);
            RehearsalLog += ms.ToString("0.0", CultureInfo.InvariantCulture) + " ";
        }

        /// <summary>Everything the shop draws is ready (tests, benchmark).</summary>
        public bool WarmedUp { get; private set; }

        private void WarmUp()
        {
            if (WarmedUp || _label == null)
            {
                return; // the styles exist after the first OnGUI
            }

            _warmUp ??= WarmUpSteps();
            WarmedUp = !_warmUp.MoveNext();
        }

        private IEnumerator WarmUpSteps()
        {
            foreach (var it in _root.Game.Catalog.Items)
            {
                if (HudIconTexture.Prepare(IconOf(it), 64))
                {
                    yield return null;
                }

                if (HudIconTexture.Prepare(IconOf(it), 256))
                {
                    yield return null;
                }
            }

            // the hologram: its texture and shader, then each model once, one per frame
            string last = null;
            foreach (var it in _root.Game.Catalog.Items)
            {
                string role = V2ShopHologram.RoleOf(it.Id);
                if (role != last && _hologram.Draw(0, it.Id, 0f, 0f))
                {
                    yield return null;
                }

                last = role;
            }

            while (PrepareSmallPicture())
            {
                yield return null; // the row of tools, containers and drones
            }
        }
    }
}
