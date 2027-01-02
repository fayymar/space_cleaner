using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// Shortcuts of the developer menu. They only use the game's own operations (earn, buy, pick up, deliver), so a run that was
    /// jumped forward obeys the same rules, passes the same save checks and can be finished like any other run.
    /// </summary>
    public static class V2DevTools
    {
        /// <summary>Originals delivered between two rounds of purchases while a run is jumped forward.</summary>
        private const int ShoppingStep = 500;

        /// <summary>Adds whole credits as if they had been earned.</summary>
        public static bool AddCredits(V2Game game, long credits)
            => credits > 0 && credits <= long.MaxValue / V2Units.CreditCentsPerCredit && game.Wallet.TryAdd(credits * V2Units.CreditCentsPerCredit);

        /// <summary>Buys one level for free: exactly the price is added to the wallet and spent. The balance does not change.</summary>
        public static bool GrantLevel(V2Game game, V2ShopItem item)
        {
            if (!game.Catalog.PrerequisiteMet(item, game.Shop))
            {
                return false;
            }

            long price = game.Catalog.NextPriceCents(item, game.Shop);
            return price > 0 && game.Wallet.TryAdd(price) && game.TryBuy(item.Id) == V2PurchaseResult.Ok;
        }

        /// <summary>The first level of every tool, without its upgrades. Returns the number of levels granted.</summary>
        public static int GrantTools(V2Game game)
        {
            int granted = 0;
            foreach (var item in game.Catalog.Items)
            {
                if (item.Category == V2ShopCategory.Tools && string.IsNullOrEmpty(item.RequiresItem) && game.Shop.LevelOf(item.Id) == 0 && GrantLevel(game, item))
                {
                    granted++;
                }
            }

            return granted;
        }

        /// <summary>Every line of the shop to its last level. Returns the number of levels granted.</summary>
        public static int GrantEverything(V2Game game)
        {
            int granted = 0;
            bool any = true;
            while (any) // again while something was bought: a line may need another one first
            {
                any = false;
                foreach (var item in game.Catalog.Items)
                {
                    while (GrantLevel(game, item))
                    {
                        granted++;
                        any = true;
                    }
                }
            }

            return granted;
        }

        /// <summary>Originals that must be processed for this share of the field (0 to 1).</summary>
        public static int TargetFor(V2Game game, double share)
            => (int)Math.Ceiling(game.Ledger.OriginalCount * Math.Max(0.0, Math.Min(1.0, share)) - 1e-6);

        /// <summary>
        /// Processes free debris, sector by sector and the nearest to the ship first, until <paramref name="share"/> of all originals is done, and spends
        /// the income on the cheapest available levels on the way, so the equipment fits the stage. Never goes back. Debris held by
        /// someone is not touched: use a game restored from <see cref="WithoutCargo"/> to be able to reach 100 %.
        /// Returns the number of originals processed.
        /// </summary>
        public static int JumpTo(V2Game game, V2FieldLayout field, double share, int owner)
        {
            var ledger = game.Ledger;
            int target = TargetFor(game, share);
            int before = ledger.BurnedOriginals;
            if (before >= target)
            {
                return 0;
            }

            var ids = new List<int>();
            for (int p = 0; p < ledger.PieceCount; p++)
            {
                if (ledger.StateOf(p) == V2PieceState.InWorld)
                {
                    ids.Add(p);
                }
            }

            var order = ids.ToArray();
            var keys = new double[order.Length];
            for (int i = 0; i < order.Length; i++)
            {
                int root = ledger.RootOf(order[i]);
                double x = field.X[root], y = field.Y[root], z = field.Z[root];
                keys[i] = field.SectorOf(root) * 1e7 + x * x + y * y + z * z;
            }

            Array.Sort(keys, order);
            int sinceShopping = 0;
            for (int i = 0; i < order.Length && ledger.BurnedOriginals < target; i++)
            {
                if (ledger.TryPickUp(order[i], owner) && !game.Deliver(order[i], owner))
                {
                    ledger.TryDrop(order[i], owner);
                }

                if (++sinceShopping >= ShoppingStep)
                {
                    sinceShopping = 0;
                    BuyCheapest(game);
                }
            }

            BuyCheapest(game);
            game.FillDroneCharge(); // the jump stands for work the player did
            game.ClearReceipts();
            game.Meter.Clear(); // the jump is not income per minute
            return ledger.BurnedOriginals - before;
        }

        /// <summary>Buys the cheapest available level again and again while the wallet allows it. Returns the number of purchases.</summary>
        public static int BuyCheapest(V2Game game)
        {
            int bought = 0;
            while (true)
            {
                V2ShopItem best = null;
                long bestPrice = long.MaxValue;
                foreach (var item in game.Catalog.Items)
                {
                    long price = game.Catalog.NextPriceCents(item, game.Shop);
                    if (price > 0 && price < bestPrice && game.Catalog.PrerequisiteMet(item, game.Shop))
                    {
                        best = item;
                        bestPrice = price;
                    }
                }

                if (best == null || game.TryBuy(best.Id) != V2PurchaseResult.Ok)
                {
                    return bought;
                }

                bought++;
            }
        }

        /// <summary>
        /// A copy of the run in which everything held (backpack, tools, containers, drones) floats in the field again. Null when the
        /// state cannot be restored; the given game is never changed.
        /// </summary>
        public static V2Game WithoutCargo(V2Game game, out string error)
        {
            var data = game.CaptureSave();
            data.Ledger.Holders.Clear();
            return V2Game.TryRestore(data, out error, game.Catalog);
        }
    }
}
