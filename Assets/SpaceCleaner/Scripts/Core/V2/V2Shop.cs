using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>Every tunable number the shop can change. The catalog is the only place that maps purchases to stats.</summary>
    public enum V2Stat
    {
        // Suit / hands
        HandRateLps, HandGrabSec, HandReachM, CarryLiters, OxygenSec,
        // Magnet
        MagnetUnlocked, MagnetRadiusM, MagnetPull, MagnetMaxLiters,
        // Cutter
        CutterUnlocked, CutterCooldownSec, CutterMaxLiters,
        // Gravity collector
        GravityUnlocked, GravityRadiusM, GravityCapacityL, GravityMaxLiters,
        // Towed container + compressor
        ContainerUnlocked, ContainerCapacityL, CompressorRatio,
        // Furnace (V2.1): the credit yield is the ONLY furnace stat; processing is instant and unlimited
        FurnaceCreditBp,
        // Magnetic buoys: placed in the field, they pull nearby debris into their own hold until someone empties them
        BuoyCount, BuoyRadiusM, BuoyRateLps, BuoyCapacityL,
        // Drones: three types, each bought per piece and upgraded per type
        CollectorCount, CollectorRadiusM, CollectorCapacityL, CollectorSpeedMps,
        TransporterCount, TransporterCapacityL, TransporterSpeedMps,
        DismantlerCount, DismantlerRateLps, DismantlerRadiusM,
        Count,
    }

    public enum V2ShopCategory
    {
        Tools = 0,
        Gear = 1,
        Furnace = 2,
        Automation = 3,
    }

    /// <summary>All stats of the player's current setup. Plain numbers, so the simulator and the game read the same values.</summary>
    public sealed class V2StatBlock
    {
        public readonly double[] Values = new double[(int)V2Stat.Count];

        public double this[V2Stat s]
        {
            get => Values[(int)s];
            set => Values[(int)s] = value;
        }

        public V2StatBlock Clone()
        {
            var c = new V2StatBlock();
            Array.Copy(Values, c.Values, Values.Length);
            return c;
        }

        /// <summary>Level 0 of everything: Robo Hand only, the furnace as installed, no drones. Everything is reachable from here.</summary>
        public static V2StatBlock Start()
        {
            var b = new V2StatBlock();
            b[V2Stat.HandRateLps] = 50;
            b[V2Stat.HandGrabSec] = 1.0;
            b[V2Stat.HandReachM] = 2.0;
            b[V2Stat.CarryLiters] = 500;
            b[V2Stat.OxygenSec] = 120; // existing oxygen contract, unchanged
            b[V2Stat.MagnetMaxLiters] = 600;
            b[V2Stat.CompressorRatio] = 1.0;
            b[V2Stat.FurnaceCreditBp] = V2Units.BasisPoints;
            b[V2Stat.BuoyRadiusM] = 10;
            b[V2Stat.BuoyRateLps] = 40;
            b[V2Stat.BuoyCapacityL] = 2000;
            b[V2Stat.CollectorRadiusM] = 75; // V2.1: chosen by the drone-bench radius study (45 m idles once the airlock area is cleared)
            b[V2Stat.CollectorCapacityL] = 400;
            b[V2Stat.CollectorSpeedMps] = 8;
            b[V2Stat.TransporterCapacityL] = 1500;
            b[V2Stat.TransporterSpeedMps] = 10;
            b[V2Stat.DismantlerRateLps] = 30;
            b[V2Stat.DismantlerRadiusM] = 75;
            return b;
        }
    }

    public sealed class V2StatEffect
    {
        public V2Stat Stat;
        public double Value;

        public V2StatEffect(V2Stat stat, double value)
        {
            Stat = stat;
            Value = value;
        }
    }

    /// <summary>One purchasable line: an ordered list of levels. Price and effect of level n are plain data.</summary>
    public sealed class V2ShopItem
    {
        public string Id;
        public string NameEn;
        public string NameRu;
        public V2ShopCategory Category;
        /// <summary>Price in whole credits per level (index 0 = first purchase).</summary>
        public long[] Prices;
        /// <summary>Stat assignments applied when the level is bought (absolute values, not deltas).</summary>
        public List<V2StatEffect[]> Effects = new List<V2StatEffect[]>();
        /// <summary>Equipment prerequisite only (never a prerequisite on a debris category): item id and minimum level.</summary>
        public string RequiresItem;
        public int RequiresLevel;

        public int MaxLevel => Prices.Length;
    }

    public enum V2PurchaseResult
    {
        Ok = 0,
        UnknownItem,
        MaxLevel,
        PrerequisiteMissing,
        InsufficientFunds,
    }

    /// <summary>Purchased levels. Pure state, serialisable as id=level pairs.</summary>
    public sealed class V2ShopState
    {
        private readonly Dictionary<string, int> _levels = new Dictionary<string, int>();

        public int LevelOf(string id) => _levels.TryGetValue(id, out int l) ? l : 0;

        public IEnumerable<KeyValuePair<string, int>> All => _levels;

        internal void Set(string id, int level) => _levels[id] = level;

        public int TotalPurchases
        {
            get
            {
                int n = 0;
                foreach (var kv in _levels)
                {
                    n += kv.Value;
                }

                return n;
            }
        }
    }

    public sealed class V2ShopCatalog
    {
        public readonly List<V2ShopItem> Items = new List<V2ShopItem>();
        private readonly Dictionary<string, V2ShopItem> _byId = new Dictionary<string, V2ShopItem>();

        public V2ShopItem Find(string id) => _byId.TryGetValue(id, out var it) ? it : null;

        public void Add(V2ShopItem item)
        {
            if (_byId.ContainsKey(item.Id))
            {
                throw new ArgumentException("Duplicate shop item " + item.Id);
            }

            if (item.Prices.Length != item.Effects.Count)
            {
                throw new ArgumentException(item.Id + ": prices and effects must have the same number of levels.");
            }

            Items.Add(item);
            _byId[item.Id] = item;
        }

        /// <summary>Stats after applying every owned level (later levels overwrite earlier ones; levels are applied in order).</summary>
        public V2StatBlock BuildStats(V2ShopState state)
        {
            var stats = V2StatBlock.Start();
            for (int i = 0; i < Items.Count; i++)
            {
                var item = Items[i];
                int level = state.LevelOf(item.Id);
                for (int l = 0; l < level; l++)
                {
                    foreach (var e in item.Effects[l])
                    {
                        stats[e.Stat] = e.Value;
                    }
                }
            }

            return stats;
        }

        public bool PrerequisiteMet(V2ShopItem item, V2ShopState state)
        {
            return string.IsNullOrEmpty(item.RequiresItem) || state.LevelOf(item.RequiresItem) >= item.RequiresLevel;
        }

        /// <summary>Price in cents of the next level, or -1 when maxed.</summary>
        public long NextPriceCents(V2ShopItem item, V2ShopState state)
        {
            int level = state.LevelOf(item.Id);
            return level >= item.MaxLevel ? -1 : item.Prices[level] * V2Units.CreditCentsPerCredit;
        }

        /// <summary>
        /// Atomic purchase: the price is charged once and the level applied once, or nothing changes.
        /// There is no experience, no talent point, no research timer and no second currency.
        /// </summary>
        public V2PurchaseResult TryPurchase(string id, V2ShopState state, V2Wallet wallet)
        {
            var item = Find(id);
            if (item == null)
            {
                return V2PurchaseResult.UnknownItem;
            }

            int level = state.LevelOf(id);
            if (level >= item.MaxLevel)
            {
                return V2PurchaseResult.MaxLevel;
            }

            if (!PrerequisiteMet(item, state))
            {
                return V2PurchaseResult.PrerequisiteMissing;
            }

            if (!wallet.TrySpend(item.Prices[level] * V2Units.CreditCentsPerCredit))
            {
                return V2PurchaseResult.InsufficientFunds;
            }

            state.Set(id, level + 1);
            return V2PurchaseResult.Ok;
        }

        // ------------------------------------------------------------------------------------------------
        // Default catalog: STARTING HYPOTHESES tuned by the M1 simulation (docs/V2_ECONOMY.md). All numbers are data.
        // ------------------------------------------------------------------------------------------------

        private static long[] Geometric(long basePrice, double growth, int levels)
        {
            var p = new long[levels];
            for (int i = 0; i < levels; i++)
            {
                p[i] = (long)Math.Round(basePrice * Math.Pow(growth, i));
            }

            return p;
        }

        private static V2ShopItem Chain(string id, string en, string ru, V2ShopCategory cat, long basePrice, double growth,
            V2Stat stat, params double[] values)
        {
            var item = new V2ShopItem { Id = id, NameEn = en, NameRu = ru, Category = cat, Prices = Geometric(basePrice, growth, values.Length) };
            foreach (double v in values)
            {
                item.Effects.Add(new[] { new V2StatEffect(stat, v) });
            }

            return item;
        }

        private static V2ShopItem Multi(string id, string en, string ru, V2ShopCategory cat, long basePrice, double growth,
            V2Stat[] stats, double[][] valuesPerLevel)
        {
            var item = new V2ShopItem { Id = id, NameEn = en, NameRu = ru, Category = cat, Prices = Geometric(basePrice, growth, valuesPerLevel.Length) };
            foreach (var row in valuesPerLevel)
            {
                var e = new V2StatEffect[stats.Length];
                for (int i = 0; i < stats.Length; i++)
                {
                    e[i] = new V2StatEffect(stats[i], row[i]);
                }

                item.Effects.Add(e);
            }

            return item;
        }

        private static V2ShopItem Requires(V2ShopItem item, string id, int level)
        {
            item.RequiresItem = id;
            item.RequiresLevel = level;
            return item;
        }

        /// <summary>
        /// The game's catalog (V2.1): the item structure and effects below with the prices of the selected economy model
        /// (model B, "tiered equipment", chosen by the Economy Lab over 945 simulated runs; see docs/V2_ECONOMY.md).
        /// The Economy Lab, Core and the Unity build all read prices from here, so they cannot drift apart.
        /// </summary>
        public static V2ShopCatalog CreateDefault() => V2CatalogModel.ApplyTiered(CreateHandTuned(), V2CatalogModel.Selected);

        /// <summary>Model A of the Economy Lab: the same items with the hand-tuned starting prices of M1 (kept for comparison).</summary>
        public static V2ShopCatalog CreateHandTuned()
        {
            var c = new V2ShopCatalog();
            var G = V2ShopCategory.Gear;
            var T = V2ShopCategory.Tools;
            var F = V2ShopCategory.Furnace;
            var A = V2ShopCategory.Automation;

            // ---- Gear (suit and hands; the oxygen contract itself is unchanged, only the existing tank upgrades remain) ----
            c.Add(Chain("carry", "Carry volume", "Переносимый объём", G, 510, 1.5, V2Stat.CarryLiters, 650, 1000, 1500, 2300, 3500, 5500, 8500, 13000));
            c.Add(Chain("hand_speed", "Hand work speed", "Скорость работы руки", G, 600, 1.55, V2Stat.HandRateLps, 55, 75, 100, 135, 180, 240));
            c.Add(Chain("hand_reach", "Hand reach", "Дальность руки", G, 680, 1.6, V2Stat.HandReachM, 2.6, 3.2, 4.0, 5.0, 6.0));
            c.Add(Chain("oxygen", "Oxygen tank", "Баллон кислорода", G, 760, 3, V2Stat.OxygenSec, 180, 240, 320));

            // ---- Tools: every purchased tool stays available for switching ----
            c.Add(Multi("magnet", "Magnetic collector", "Магнитный сборщик", T, 680, 1.6, new[] { V2Stat.MagnetUnlocked, V2Stat.MagnetRadiusM },
                new[] { new[] { 1.0, 8 }, new[] { 1.0, 11 }, new[] { 1.0, 14 }, new[] { 1.0, 18 }, new[] { 1.0, 23 }, new[] { 1.0, 30 } }));
            c.Add(Requires(Chain("magnet_power", "Magnet pull strength", "Мощность магнита", T, 1280, 1.7, V2Stat.MagnetPull, 4, 6, 9, 13, 19, 27, 40), "magnet", 1));
            c.Add(Multi("cutter", "Cutter", "Резак", T, 3060, 1.7, new[] { V2Stat.CutterUnlocked, V2Stat.CutterCooldownSec },
                new[] { new[] { 1.0, 3.0 }, new[] { 1.0, 2.4 }, new[] { 1.0, 1.9 }, new[] { 1.0, 1.5 }, new[] { 1.0, 1.2 }, new[] { 1.0, 0.9 } }));
            c.Add(Requires(Chain("cutter_size", "Cutter max size", "Предельный размер резака", T, 2380, 1.65, V2Stat.CutterMaxLiters,
                1500, 3000, 6000, 10000, 16000, 24000, 40000), "cutter", 1));
            c.Add(Multi("gravity", "Gravity collector", "Гравитационный сборщик", T, 16320, 1.74, new[] { V2Stat.GravityUnlocked, V2Stat.GravityRadiusM },
                new[] { new[] { 1.0, 12 }, new[] { 1.0, 18 }, new[] { 1.0, 26 }, new[] { 1.0, 36 }, new[] { 1.0, 50 }, new[] { 1.0, 70 } }));
            c.Add(Requires(Chain("gravity_capacity", "Gravity container volume", "Объём гравитационного контейнера", T, 13770, 1.64, V2Stat.GravityCapacityL,
                3000, 6000, 12000, 25000, 50000, 100000, 200000), "gravity", 1));
            c.Add(Requires(Chain("gravity_size", "Gravity max object size", "Предельный размер гравитации", T, 16320, 1.74, V2Stat.GravityMaxLiters,
                1200, 2500, 5000, 10000, 20000, 40000), "gravity", 1));
            c.Add(Chain("container", "Towed container", "Буксируемый контейнер", T, 7140, 1.74, V2Stat.ContainerCapacityL,
                8000, 15000, 27000, 48000, 85000, 150000));
            c.Add(Requires(Chain("compressor", "Container compressor", "Компрессор контейнера", T, 11900, 1.79, V2Stat.CompressorRatio, 1.3, 1.7, 2.2, 2.8, 3.5), "container", 1));

            // ---- Furnace (V2.1): ONE branch, the credit yield (also scales the rare bonus, never fuel). 10 levels incl. the base x1.0 ----
            c.Add(Chain("furnace_yield", "Furnace yield", "Доходность печи", F, 850, 2, V2Stat.FurnaceCreditBp,
                12000, 15000, 18000, 22000, 27000, 33000, 40000, 50000, 60000));

            // ---- Magnetic buoys: first purchase places a buoy; more buoys and per-type upgrades follow ----
            // V2.1: buoys are a strong late tool (the player's main share of late cleaning), priced one tier up (CatalogModel tier 3)
            // after the Unity build run showed cheap strong buoys clearing 21 % by minute 90
            c.Add(Chain("buoy_count", "Magnetic buoy", "Магнитный буй", T, 5000, 1.6, V2Stat.BuoyCount, 1, 2, 3, 4, 5, 6));
            c.Add(Requires(Chain("buoy_radius", "Buoy field radius", "Радиус буёв", T, 4000, 1.7, V2Stat.BuoyRadiusM,
                13, 16, 20, 25, 31, 38), "buoy_count", 1));
            c.Add(Requires(Multi("buoy_power", "Buoy pull and hold", "Сила и трюм буёв", T, 4500, 1.7, new[] { V2Stat.BuoyRateLps, V2Stat.BuoyCapacityL },
                new[] { new[] { 70.0, 3500 }, new[] { 120.0, 6000 }, new[] { 200.0, 10000 }, new[] { 330.0, 17000 }, new[] { 550.0, 28000 }, new[] { 900.0, 45000 } }),
                "buoy_count", 1));

            // ---- Automation: instances per type, then upgrades of the whole type ----
            c.Add(Chain("collector_count", "Collector drone", "Дрон-сборщик", A, 3660, 1.46, V2Stat.CollectorCount, 1, 2, 3, 4, 5, 6, 7, 8));
            c.Add(Requires(Chain("collector_radius", "Collector search radius", "Радиус поиска сборщиков", A, 2680, 1.65, V2Stat.CollectorRadiusM,
                100, 140, 190, 260, 330), "collector_count", 1));
            c.Add(Requires(Chain("collector_capacity", "Collector capacity", "Ёмкость сборщиков", A, 2980, 1.65, V2Stat.CollectorCapacityL,
                650, 1000, 1500, 2300, 3400, 5000), "collector_count", 1));
            c.Add(Requires(Chain("collector_speed", "Collector speed", "Скорость сборщиков", A, 2820, 1.65, V2Stat.CollectorSpeedMps,
                10, 12.5, 15.5, 19, 23, 28), "collector_count", 1));
            c.Add(Chain("transporter_count", "Transporter drone", "Дрон-транспортировщик", A, 5360, 1.48, V2Stat.TransporterCount, 1, 2, 3, 4, 5, 6));
            c.Add(Requires(Chain("transporter_capacity", "Transporter capacity", "Ёмкость транспортировщиков", A, 4160, 1.65, V2Stat.TransporterCapacityL,
                3000, 5500, 10000, 18000, 32000), "transporter_count", 1));
            c.Add(Requires(Chain("transporter_speed", "Transporter speed", "Скорость транспортировщиков", A, 3570, 1.65, V2Stat.TransporterSpeedMps,
                14, 19, 25, 32, 40, 50), "transporter_count", 1));
            c.Add(Chain("dismantler_count", "Dismantler drone", "Дрон-демонтажник", A, 7650, 1.5, V2Stat.DismantlerCount, 1, 2, 3, 4, 5));
            c.Add(Requires(Chain("dismantler_rate", "Dismantler work rate", "Скорость демонтажников", A, 5360, 1.7, V2Stat.DismantlerRateLps,
                55, 90, 150, 250, 420), "dismantler_count", 1));
            c.Add(Requires(Chain("dismantler_radius", "Dismantler radius", "Радиус демонтажников", A, 4460, 1.7, V2Stat.DismantlerRadiusM,
                100, 140, 190, 260, 330), "dismantler_count", 1));
            return c;
        }
    }
}
