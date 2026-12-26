using System.Collections;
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

        private int _rehearsed;
        private float _shopMs;

        /// <summary>Time spent drawing the shop in the previous frame, ms (benchmark).</summary>
        public float ShopDrawMs { get; private set; }

        /// <summary>Slowest hidden rehearsal of a shop tab, ms (benchmark); 0 until the first one.</summary>
        public float RehearsalMs { get; private set; }

        /// <summary>
        /// Draws each tab once beyond the right edge of the screen, one per frame, after the icons and letters are ready: the
        /// first real opening then repeats work that was done before. Repaint only, so no control can react to the mouse.
        /// </summary>
        private void RehearseShop(float w)
        {
            if (!WarmedUp || _rehearsed >= Tabs.Length || Event.current.type != EventType.Repaint)
            {
                return;
            }

            var tab = _tab0;
            string selected = _selectedItem;
            var scroll = _scroll;
            var matrix = GUI.matrix;
            double t0 = Time.realtimeSinceStartupAsDouble;
            _tab0 = Tabs[_rehearsed++];
            _selectedItem = null;
            GUI.matrix = Matrix4x4.Translate(new Vector3(Screen.width * 2f, 0f, 0f)) * matrix;
            DrawShop(w);
            GUI.matrix = matrix;
            _tab0 = tab;
            _selectedItem = selected;
            _scroll = scroll;
            RehearsalMs = Mathf.Max(RehearsalMs, (float)((Time.realtimeSinceStartupAsDouble - t0) * 1000.0));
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

            foreach (var style in new[] { _label, _small, _big, _title, _button, _tab, _right })
            {
                if (style.font == null || !style.font.dynamic)
                {
                    continue;
                }

                style.font.RequestCharactersInTexture(Letters, style.fontSize, style.fontStyle);
                yield return null;
                if (style.richText)
                {
                    style.font.RequestCharactersInTexture(Letters, style.fontSize, FontStyle.Bold); // the <b> parts
                    yield return null;
                }
            }
        }
    }
}
