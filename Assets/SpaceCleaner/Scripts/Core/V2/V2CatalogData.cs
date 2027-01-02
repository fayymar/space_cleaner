namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// V2 balance data: the ONE versioned source of every starting stat, upgrade line, level effect and equipment tier.
    /// Prices are not written here: <see cref="V2CatalogModel"/> derives them from the tier with one formula. The Unity build,
    /// the Core tests, the economy simulator and the exported CSV / XLSX tables are all generated from this class
    /// (`dotnet run --project Tools/DotNet/EconomySim -- export`); a test fails when an exported table no longer matches it.
    /// All numbers are working hypotheses calibrated by the simulator (docs/V24_ECONOMY.md).
    /// </summary>
    public static class V2CatalogData
    {
        /// <summary>Bump on every balance change (exported with the tables; the consistency test compares it).</summary>
        public const string Version = "v2.5.0"; // three sectors, later tools and automation dearer to keep the run length; drones work on a charge the player's tools give (owner decision of 2027-01-02); cheaper first purchases (EarlyBelow, EarlyCurve), later prices up a quarter to keep the run length; gravity collector into the backpack; no transporter drones, stronger collectors, later prices up to keep the 5.5 h run (docs/V24_ECONOMY.md)

        private const double S = (double)V2SizeClass.Small;
        private const double M = (double)V2SizeClass.Medium;
        private const double L = (double)V2SizeClass.Large;

        public static V2StatBlock StartStats()
        {
            var b = new V2StatBlock();
            b[V2Stat.BackpackCap] = 10;
            b[V2Stat.OxygenSec] = 120; // existing oxygen contract, three upgrade levels
            b[V2Stat.JetpackSpeedK] = 1.0;
            b[V2Stat.HandReachM] = 3.5;
            b[V2Stat.HandCooldownSec] = 0.18;
            b[V2Stat.HandMaxSize] = S;
            b[V2Stat.GravityRadiusM] = 5;
            b[V2Stat.GravityPullMps] = 3.0;
            b[V2Stat.GravityMaxPulled] = 4;
            b[V2Stat.GravityMaxSize] = M;
            b[V2Stat.NetRangeM] = 12;
            b[V2Stat.NetSpreadM] = 2.5;
            b[V2Stat.NetMaxPieces] = 6;
            b[V2Stat.NetMaxSize] = S;
            b[V2Stat.NetCooldownSec] = 3.0;
            b[V2Stat.GravitonRadiusM] = 10;
            b[V2Stat.GravitonRatePps] = 3.0;
            b[V2Stat.GravitonCapacity] = 120;
            b[V2Stat.GravitonMaxSize] = M;
            b[V2Stat.PhaseRangeM] = 25;
            b[V2Stat.PhaseSpreadM] = 6;
            b[V2Stat.PhaseMaxPieces] = 40;
            b[V2Stat.PhaseMaxSize] = M;
            b[V2Stat.PhaseCooldownSec] = 3.0;
            b[V2Stat.RelayRangeM] = 25;
            b[V2Stat.RelayRadiusM] = 5;
            b[V2Stat.RelayMaxPieces] = 20;
            b[V2Stat.RelayMaxSize] = L;
            b[V2Stat.RelayCooldownSec] = 45;
            b[V2Stat.FurnaceCreditBp] = V2Units.BasisPoints;
            b[V2Stat.FurnaceFuelBp] = V2Units.BasisPoints;
            b[V2Stat.ContainerCapacity] = 120;
            b[V2Stat.CollectorRadiusM] = 75; // V2.1 drone-bench study: 45 m idles once the area around the ship is cleared
            b[V2Stat.CollectorCapacity] = 6;
            b[V2Stat.CollectorSpeedMps] = 8;
            b[V2Stat.CollectorMaxSize] = S;
            return b;
        }

        /// <summary>
        /// Drone charge (v2.4.5): how many field objects the drones may fetch for each object the player takes, by
        /// (int)<see cref="V2Tool"/>. The stronger the tool, the more work it gives them.
        /// </summary>
        public static readonly double[] DroneChargePerPiece = { 1, 2, 3, 4, 5, 6 };
        /// <summary>The store holds this many objects plus <see cref="DroneChargeLoads"/> full holds of the whole fleet.</summary>
        public const double DroneChargeBase = 100;
        public const double DroneChargeLoads = 3;

        private static V2ShopItem Line(string id, string en, string ru, V2ShopCategory cat, int tier, V2Stat stat, params double[] values)
        {
            var item = new V2ShopItem { Id = id, NameEn = en, NameRu = ru, Category = cat, Tier = tier, Prices = new long[values.Length] };
            foreach (double v in values)
            {
                item.Effects.Add(new[] { new V2StatEffect(stat, v) });
            }

            return item;
        }

        private static V2ShopItem Multi(string id, string en, string ru, V2ShopCategory cat, int tier, V2Stat[] stats, params double[][] rows)
        {
            var item = new V2ShopItem { Id = id, NameEn = en, NameRu = ru, Category = cat, Tier = tier, Prices = new long[rows.Length] };
            foreach (var row in rows)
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

        /// <summary>A tool unlock line: level 1 unlocks the tool and sets the first value, the next levels improve it.</summary>
        private static V2ShopItem Unlock(string id, string en, string ru, int tier, V2Stat unlock, V2Stat stat, params double[] values)
        {
            var rows = new double[values.Length][];
            for (int i = 0; i < values.Length; i++)
            {
                rows[i] = new[] { 1.0, values[i] };
            }

            return Multi(id, en, ru, V2ShopCategory.Tools, tier, new[] { unlock, stat }, rows);
        }

        private static V2ShopItem Requires(V2ShopItem item, string id, int level = 1)
        {
            item.RequiresItem = id;
            item.RequiresLevel = level;
            return item;
        }

        private static double[] R(params double[] v) => v;

        /// <summary>Every line with its effects; prices are filled in by the price model.</summary>
        public static V2ShopCatalog CreateStructure()
        {
            var c = new V2ShopCatalog();
            var G = V2ShopCategory.Gear;
            var F = V2ShopCategory.Furnace;
            var E = V2ShopCategory.Equipment;
            var A = V2ShopCategory.Automation;

            // ---- suit: the backpack is the main early upgrade; oxygen keeps its three levels; the jetpack as in V1 ----
            c.Add(Line("backpack", "Backpack", "Рюкзак", G, 0, V2Stat.BackpackCap, 15, 20, 28, 38, 50, 65, 85, 110));
            c.Add(Line("oxygen", "Oxygen tank", "Баллон кислорода", G, 1, V2Stat.OxygenSec, 180, 240, 320));
            c.Add(Line("jetpack", "Jetpack thrust", "Тяга ранца", G, 1, V2Stat.JetpackSpeedK, 1.15, 1.3, 1.45, 1.6));

            // ---- gravity collector (first device, works like the V1 magnet): hold, everything ahead flies into the backpack ----
            c.Add(Unlock("gravity", "Gravity collector", "Гравитационный сборщик", 1, V2Stat.GravityUnlocked, V2Stat.GravityRadiusM, 5, 6, 7, 8, 9));
            c.Add(Requires(Line("gravity_capacity", "Objects pulled at once", "Объектов одновременно", V2ShopCategory.Tools, 1, V2Stat.GravityMaxPulled,
                5, 6, 7, 8), "gravity"));
            c.Add(Requires(Line("gravity_rate", "Gravity pull speed", "Скорость притяжения", V2ShopCategory.Tools, 1, V2Stat.GravityPullMps,
                3.3, 3.7, 4.1, 4.6), "gravity"));
            c.Add(Requires(Line("gravity_power", "Gravity power", "Мощность сборщика", V2ShopCategory.Tools, 2, V2Stat.GravityMaxSize, L), "gravity"));

            // ---- impulse net: one press, a group around the impact point ----
            c.Add(Unlock("net", "Impulse net", "Импульсная сеть", 2, V2Stat.NetUnlocked, V2Stat.NetRangeM, 12, 15, 19, 24, 30));
            c.Add(Requires(Line("net_spread", "Net capture zone", "Зона захвата сети", V2ShopCategory.Tools, 2, V2Stat.NetSpreadM,
                3.2, 4.0, 5.0, 6.2, 7.5), "net"));
            c.Add(Requires(Line("net_capacity", "Net load", "Объектов за выстрел", V2ShopCategory.Tools, 2, V2Stat.NetMaxPieces,
                9, 13, 18, 25, 35), "net"));
            c.Add(Requires(Multi("net_power", "Net power", "Мощность сети", V2ShopCategory.Tools, 2,
                new[] { V2Stat.NetMaxSize, V2Stat.NetCooldownSec }, R(M, 2.6), R(M, 2.2), R(M, 1.8), R(M, 1.5), R(M, 1.2)), "net"));

            // ---- Graviton: the strong continuous collector ----
            c.Add(Unlock("graviton", "Graviton", "Гравитон", 3, V2Stat.GravitonUnlocked, V2Stat.GravitonRadiusM, 10, 13, 16, 20, 25));
            c.Add(Requires(Line("graviton_capacity", "Graviton container", "Контейнер Гравитона", V2ShopCategory.Tools, 3, V2Stat.GravitonCapacity,
                170, 230, 310, 400), "graviton"));
            c.Add(Requires(Line("graviton_rate", "Graviton collection speed", "Скорость Гравитона", V2ShopCategory.Tools, 3, V2Stat.GravitonRatePps,
                3.3, 3.7, 4.1, 4.6), "graviton"));
            c.Add(Requires(Line("graviton_power", "Graviton power", "Мощность Гравитона", V2ShopCategory.Tools, 3, V2Stat.GravitonMaxSize, L), "graviton"));

            // ---- phase net: the strong area shot ----
            c.Add(Unlock("phase", "Phase net", "Фазовая сеть", 4, V2Stat.PhaseUnlocked, V2Stat.PhaseRangeM, 25, 31, 38, 46));
            c.Add(Requires(Line("phase_spread", "Phase net capture zone", "Зона фазовой сети", V2ShopCategory.Tools, 4, V2Stat.PhaseSpreadM,
                7.5, 9, 11), "phase"));
            c.Add(Requires(Line("phase_capacity", "Phase net load", "Объектов за фазовый выстрел", V2ShopCategory.Tools, 4, V2Stat.PhaseMaxPieces,
                48, 56, 65), "phase"));
            c.Add(Requires(Multi("phase_power", "Phase net power", "Мощность фазовой сети", V2ShopCategory.Tools, 4,
                new[] { V2Stat.PhaseMaxSize, V2Stat.PhaseCooldownSec }, R(L, 2.7), R(L, 2.4), R(L, 2.1)), "phase"));

            // ---- quantum relay: a group goes straight into the recycler; recharge by time ----
            c.Add(Unlock("relay", "Quantum relay", "Квантовый ретранслятор", 5, V2Stat.RelayUnlocked, V2Stat.RelayRangeM, 25, 33, 42, 55));
            c.Add(Requires(Line("relay_radius", "Relay beam radius", "Радиус луча ретранслятора", V2ShopCategory.Tools, 5, V2Stat.RelayRadiusM,
                6.5, 8.5, 11), "relay"));
            c.Add(Requires(Line("relay_capacity", "Relay group size", "Объектов за отправку", V2ShopCategory.Tools, 5, V2Stat.RelayMaxPieces,
                28, 38, 50), "relay"));
            c.Add(Requires(Line("relay_cooldown", "Relay recharge", "Перезарядка ретранслятора", V2ShopCategory.Tools, 5, V2Stat.RelayCooldownSec,
                36, 28, 20, 14), "relay"));

            // ---- molecular recycler: ONE line; every level raises credits (and the rare bonus) AND fuel. 10 levels incl. the base x1.0 ----
            c.Add(Multi("furnace_yield", "Recycler efficiency", "Эффективность переработчика", F, 1, new[] { V2Stat.FurnaceCreditBp, V2Stat.FurnaceFuelBp },
                R(12000, 10500), R(15000, 11000), R(18000, 11500), R(22000, 12000), R(27000, 12500), R(33000, 13000), R(40000, 13500), R(50000, 14000), R(60000, 15000)));

            // ---- equipment: the towed storage container ----
            c.Add(Line("container_count", "Storage container", "Накопительный контейнер", E, 2, V2Stat.ContainerCount, 1, 2, 3, 4, 5, 6));
            c.Add(Requires(Line("container_capacity", "Container capacity", "Вместимость контейнеров", E, 2, V2Stat.ContainerCapacity,
                200, 320, 500, 750, 1100), "container_count"));

            // ---- automation: the number of collector drones, then upgrades of the whole fleet ----
            c.Add(Line("collector_count", "Collector drone", "Дрон-сборщик", A, 3, V2Stat.CollectorCount, 1, 2, 4, 6, 8, 10, 12, 14, 16, 18, 19, 20));
            c.Add(Requires(Line("collector_radius", "Collector work radius", "Радиус сборщиков", A, 3, V2Stat.CollectorRadiusM,
                95, 120, 145, 170, 190), "collector_count"));
            c.Add(Requires(Line("collector_capacity", "Collector hold", "Вместимость сборщиков", A, 3, V2Stat.CollectorCapacity,
                12, 24, 40, 64, 100), "collector_count"));
            c.Add(Requires(Line("collector_speed", "Collector speed", "Скорость сборщиков", A, 3, V2Stat.CollectorSpeedMps,
                12, 17, 24, 32, 40), "collector_count"));
            c.Add(Requires(Line("collector_power", "Collector grip", "Мощность захвата сборщиков", A, 3, V2Stat.CollectorMaxSize, M, L), "collector_count"));
            return c;
        }
    }
}
