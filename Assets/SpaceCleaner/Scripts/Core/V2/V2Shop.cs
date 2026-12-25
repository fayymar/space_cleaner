using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// Every tunable number the shop can change (V2.2). Capacities are in PIECES (one original object = one unit whatever its
    /// size); a "MaxSize" stat is the largest <see cref="V2SizeClass"/> a tool or drone can take whole. The catalog is the only
    /// place that maps purchases to stats; Core, the Unity build, the economy simulator and the exported tables all read it.
    /// </summary>
    public enum V2Stat
    {
        // Suit
        BackpackCap, OxygenSec, JetpackSpeedK,
        // Robo Hand (always owned): one click = one object, instant
        HandReachM, HandCooldownSec, HandMaxSize,
        // Gravity collector (first device, V1 model): hold, continuous pull of a small sphere ahead into its own container
        GravityUnlocked, GravityRadiusM, GravityRatePps, GravityCapacity, GravityMaxSize,
        // Impulse net (V1 model): one press, captures a group around the impact point into the backpack
        NetUnlocked, NetRangeM, NetSpreadM, NetMaxPieces, NetMaxSize, NetCooldownSec,
        // Graviton: the big brother of the gravity collector, own container
        GravitonUnlocked, GravitonRadiusM, GravitonRatePps, GravitonCapacity, GravitonMaxSize,
        // Phase net: the big brother of the impulse net, into the backpack
        PhaseUnlocked, PhaseRangeM, PhaseSpreadM, PhaseMaxPieces, PhaseMaxSize, PhaseCooldownSec,
        // Quantum relay: one press sends a whole group straight into the recycler, then recharges by time
        RelayUnlocked, RelayRangeM, RelayRadiusM, RelayMaxPieces, RelayMaxSize, RelayCooldownSec,
        // Molecular recycler: one upgrade line raises both yields; processing is instant and unlimited
        FurnaceCreditBp, FurnaceFuelBp,
        // Storage containers: anchored in the field or towed; the player and collectors unload into them, transporters empty them
        ContainerCount, ContainerCapacity,
        // Drones (whole fleet per type)
        CollectorCount, CollectorRadiusM, CollectorCapacity, CollectorSpeedMps, CollectorMaxSize,
        TransporterCount, TransporterCapacity, TransporterSpeedMps, TransporterRadiusM,
        Count,
    }

    public enum V2ShopCategory
    {
        Tools = 0,
        Gear = 1,
        Furnace = 2,
        Automation = 3,
        Equipment = 4,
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

        public V2SizeClass Size(V2Stat s) => (V2SizeClass)(int)Math.Round(this[s]);

        /// <summary>Level 0 of everything: the Robo Hand and the backpack, the furnace as installed, nothing else.</summary>
        public static V2StatBlock Start() => V2CatalogData.StartStats();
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
        /// <summary>Equipment tier of the price model (0 = first purchases … 5 = the quantum relay).</summary>
        public int Tier;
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

        /// <summary>Version of the balance data this catalog was built from (exported with every table).</summary>
        public string BalanceVersion = V2CatalogData.Version;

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

        /// <summary>The game's catalog: the V2.2 structure (V2CatalogData) priced by the selected model (V2CatalogModel).</summary>
        public static V2ShopCatalog CreateDefault() => V2CatalogModel.Apply(V2CatalogData.CreateStructure(), V2CatalogModel.Selected);

        /// <summary>The same structure priced by another variant of the price model (economy comparison).</summary>
        public static V2ShopCatalog Create(V2TieredPrices prices) => V2CatalogModel.Apply(V2CatalogData.CreateStructure(), prices);
    }
}
