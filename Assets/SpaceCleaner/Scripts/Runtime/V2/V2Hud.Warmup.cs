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
