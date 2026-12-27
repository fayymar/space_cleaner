using System;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// How the shop answers a click (presentation only: no prices, no rules). After a purchase the credits run down, the new
    /// value and the new level mark light up and the picture of the item flashes; a refused purchase shakes the button and
    /// lights the missing sum. Every reaction ends within <see cref="Longest"/> and none of them blocks the next purchase.
    /// Pure so that the timing is tested without Unity.
    /// </summary>
    public sealed class V2ShopFeel
    {
        /// <summary>No reaction lasts longer than this, seconds.</summary>
        public const double Longest = 0.6;
        public const double CreditsSeconds = 0.45, FlashSeconds = 0.5, LevelSeconds = 0.35, ShakeSeconds = 0.3;

        /// <summary>Flashes start at most three times a second, however fast the player buys.</summary>
        public const double FlashGap = 1.0 / 3.0;

        private const double Never = -99;
        private double _now, _boughtAt = Never, _flashAt = Never, _refusedAt = Never, _creditsAt = Never;
        private double _creditsLeft;

        /// <summary>The item and the level of the last purchase.</summary>
        public string BoughtItem { get; private set; }

        public int BoughtLevel { get; private set; }

        /// <summary>The last purchase was the first level of a new tool: it is marked more strongly than an upgrade.</summary>
        public bool NewTool { get; private set; }

        public string RefusedItem { get; private set; }

        public void Tick(double dt) => _now += Math.Max(0, dt);

        /// <summary>First level of an item that unlocks a hand tool.</summary>
        public static bool IsNewTool(V2ShopItem item, int level) =>
            item != null && level == 1 && item.Category == V2ShopCategory.Tools && item.RequiresItem == null;

        public void Bought(V2ShopItem item, int level, long spentCents)
        {
            _creditsLeft = CreditsLeft + Math.Max(0, spentCents);
            _creditsAt = _now;
            BoughtItem = item.Id;
            BoughtLevel = level;
            NewTool = IsNewTool(item, level);
            _boughtAt = _now;
            _refusedAt = Never;
            if (_now - _flashAt >= FlashGap)
            {
                _flashAt = _now;
            }
        }

        public void Refused(string itemId)
        {
            if (itemId == RefusedItem && _now - _refusedAt < Longest)
            {
                return; // hammering the button does not make it tremble or blink all the time
            }

            RefusedItem = itemId;
            _refusedAt = _now;
        }

        private double CreditsLeft
        {
            get
            {
                double k = Share(_creditsAt, CreditsSeconds);
                return _creditsLeft * (1 - k) * (1 - k);
            }
        }

        /// <summary>The sum to show: the real one plus the part of the price that has not run down yet.</summary>
        public long CreditsShown(long actualCents) => actualCents + (long)Math.Round(CreditsLeft);

        /// <summary>1 … 0: the picture and the new value of the item just bought (0 for every other item).</summary>
        public double Flash(string itemId) => itemId == BoughtItem ? 1 - Share(_flashAt, FlashSeconds) : 0;

        /// <summary>0 … 1: how far the newest level mark of the item is filled (1 when nothing is moving).</summary>
        public double LevelFill(string itemId) => itemId == BoughtItem ? Share(_boughtAt, LevelSeconds) : 1;

        /// <summary>1 … 0: the frame and the caption of a new tool.</summary>
        public double NewToolGlow(string itemId) => NewTool && itemId == BoughtItem ? 1 - Share(_boughtAt, Longest) : 0;

        /// <summary>-1 … 1: sideways offset of the buy button after a refusal (two and a half swings that die out).</summary>
        public double Shake(string itemId)
        {
            double k = itemId == RefusedItem ? Share(_refusedAt, ShakeSeconds) : 1;
            return k >= 1 ? 0 : Math.Sin(k * Math.PI * 5) * (1 - k);
        }

        /// <summary>1 … 0: light on the missing sum after a refusal.</summary>
        public double Missing(string itemId) => itemId == RefusedItem ? 1 - Share(_refusedAt, Longest) : 0;

        private double Share(double since, double seconds) => Math.Min(1, Math.Max(0, (_now - since) / seconds));
    }
}
