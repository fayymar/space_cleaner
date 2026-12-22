namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// V2.2 balance data: the ONE versioned source of every starting stat, upgrade line, level effect and equipment tier.
    /// Prices are not written here: <see cref="V2CatalogModel"/> derives them from the tier with one formula. The Unity build,
    /// the Core tests, the economy simulator and the exported CSV / XLSX tables are all generated from this class
    /// (`dotnet run --project Tools/DotNet/EconomySim -- export`); a test fails when an exported table no longer matches it.
    /// All numbers are working hypotheses calibrated by the simulator (docs/V22_ECONOMY.md).
    /// </summary>
    public static class V2CatalogData
    {
        /// <summary>Bump on every balance change (exported with the tables; the consistency test compares it).</summary>
        public const string Version = "v2.3.1"; // V2.3: price model "v23" on the layered field; 2.3.1: heavy drone base radius 115 m (docs/V23_ECONOMY.md)

        private const double S = (double)V2SizeClass.Small;
        private const double M = (double)V2SizeClass.Medium;
        private const double L = (double)V2SizeClass.Large;
        private const double H = (double)V2SizeClass.Huge;

        public static V2StatBlock StartStats()
        {
            var b = new V2StatBlock();
            b[V2Stat.BackpackCap] = 10;
            b[V2Stat.OxygenSec] = 120; // existing oxygen contract, three upgrade levels
            b[V2Stat.JetpackSpeedK] = 1.0;
            b[V2Stat.HandReachM] = 3.5;
            b[V2Stat.HandCooldownSec] = 0.18;
            b[V2Stat.HandMaxSize] = S;
            b[V2Stat.MagnetRangeM] = 12;
            b[V2Stat.MagnetPullCount] = 3;
            b[V2Stat.MagnetPullSpeedMps] = 6;
            b[V2Stat.MagnetMaxSize] = S;
            b[V2Stat.NetRangeM] = 12;
            b[V2Stat.NetSpreadM] = 2.5;
            b[V2Stat.NetMaxPieces] = 6;
            b[V2Stat.NetMaxSize] = S;
            b[V2Stat.NetCooldownSec] = 3.0;
            b[V2Stat.GravityRadiusM] = 8;
            b[V2Stat.GravityRatePps] = 2.5;
            b[V2Stat.GravityCapacity] = 60;
            b[V2Stat.GravityMaxSize] = M;
            b[V2Stat.GrabberRangeM] = 20;
            b[V2Stat.GrabberCycleSec] = 3.0;
            b[V2Stat.GrabberCapacity] = 3;
            b[V2Stat.GrabberMaxSize] = L;
            b[V2Stat.FurnaceCreditBp] = V2Units.BasisPoints;
            b[V2Stat.BuoyRadiusM] = 12;
            b[V2Stat.BuoyRatePps] = 0.5;
            b[V2Stat.BuoyCapacity] = 40;
            b[V2Stat.ContainerCapacity] = 120;
            b[V2Stat.CollectorRadiusM] = 75; // V2.1 drone-bench study: 45 m idles once the area around the ship is cleared
            b[V2Stat.CollectorCapacity] = 6;
            b[V2Stat.CollectorSpeedMps] = 8;
            b[V2Stat.CollectorMaxSize] = S;
            b[V2Stat.TransporterCapacity] = 60;
            b[V2Stat.TransporterSpeedMps] = 12;
            b[V2Stat.TransporterRadiusM] = 100;
            b[V2Stat.HeavyRadiusM] = 115; // V2.3: large objects start ~95 m from the ship on the layered field; 75 m left a new heavy drone idle
            b[V2Stat.HeavySpeedMps] = 7;
            b[V2Stat.HeavyCycleSec] = 4.0;
            b[V2Stat.HeavyMaxSize] = L;
            b[V2Stat.HeavyCapacity] = 1;
            return b;
        }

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

            // ---- electromagnet (first mass tool): metal only, several objects at once from a cone ahead ----
            c.Add(Unlock("magnet", "Electromagnet", "Электромагнит", 1, V2Stat.MagnetUnlocked, V2Stat.MagnetRangeM, 12, 15, 19, 24, 30));
            c.Add(Requires(Multi("magnet_power", "Magnet power", "Мощность магнита", V2ShopCategory.Tools, 1,
                new[] { V2Stat.MagnetPullCount, V2Stat.MagnetMaxSize }, R(4, M), R(6, M), R(8, M), R(11, M), R(15, M)), "magnet"));
            c.Add(Requires(Line("magnet_speed", "Magnet pull speed", "Скорость притяжения", V2ShopCategory.Tools, 1, V2Stat.MagnetPullSpeedMps,
                8, 10, 13, 16, 20), "magnet"));

            // ---- impulse net: one press, a group around the impact point, any material ----
            c.Add(Unlock("net", "Impulse net", "Импульсная сеть", 2, V2Stat.NetUnlocked, V2Stat.NetRangeM, 12, 15, 19, 24, 30));
            c.Add(Requires(Line("net_spread", "Net capture zone", "Зона захвата сети", V2ShopCategory.Tools, 2, V2Stat.NetSpreadM,
                3.2, 4.0, 5.0, 6.2, 7.5), "net"));
            c.Add(Requires(Line("net_capacity", "Net load", "Объектов за выстрел", V2ShopCategory.Tools, 2, V2Stat.NetMaxPieces,
                9, 13, 18, 25, 35), "net"));
            c.Add(Requires(Multi("net_power", "Net power", "Мощность сети", V2ShopCategory.Tools, 2,
                new[] { V2Stat.NetMaxSize, V2Stat.NetCooldownSec }, R(M, 2.6), R(M, 2.2), R(M, 1.8), R(M, 1.5), R(M, 1.2)), "net"));

            // ---- gravity collector: hold, continuous mass collection into its own container ----
            c.Add(Unlock("gravity", "Gravity collector", "Гравитационный сборщик", 3, V2Stat.GravityUnlocked, V2Stat.GravityRadiusM, 8, 10, 13, 16, 20, 25));
            c.Add(Requires(Line("gravity_capacity", "Gravity container", "Контейнер сборщика", V2ShopCategory.Tools, 3, V2Stat.GravityCapacity,
                100, 160, 250, 400, 600), "gravity"));
            c.Add(Requires(Line("gravity_rate", "Gravity collection speed", "Скорость сбора", V2ShopCategory.Tools, 3, V2Stat.GravityRatePps,
                3.2, 4, 5, 6.2, 7.5), "gravity"));
            c.Add(Requires(Line("gravity_power", "Gravity power", "Мощность сборщика", V2ShopCategory.Tools, 3, V2Stat.GravityMaxSize, L), "gravity"));

            // ---- industrial grabber: large objects whole (no cutting, no towing) ----
            c.Add(Unlock("grabber", "Industrial grabber", "Промышленный захват", 4, V2Stat.GrabberUnlocked, V2Stat.GrabberRangeM, 20, 26, 33, 42, 55));
            c.Add(Requires(Line("grabber_power", "Grabber power", "Мощность захвата", V2ShopCategory.Tools, 4, V2Stat.GrabberMaxSize, H), "grabber"));
            c.Add(Requires(Line("grabber_rate", "Grabber speed", "Скорость захвата", V2ShopCategory.Tools, 4, V2Stat.GrabberCycleSec,
                2.4, 1.9, 1.5, 1.2), "grabber"));
            c.Add(Requires(Line("grabber_capacity", "Grabber hold", "Трюм захвата", V2ShopCategory.Tools, 4, V2Stat.GrabberCapacity,
                5, 8, 12, 18), "grabber"));

            // ---- furnace: ONE branch, the credit yield (also scales the rare bonus, never fuel). 10 levels incl. the base x1.0 ----
            c.Add(Line("furnace_yield", "Furnace yield", "Доходность печи", F, 1, V2Stat.FurnaceCreditBp,
                12000, 15000, 18000, 22000, 27000, 33000, 40000, 50000, 60000));

            // ---- equipment: magnetic buoys and storage containers ----
            c.Add(Line("buoy_count", "Magnetic buoy", "Магнитный буй", E, 3, V2Stat.BuoyCount, 1, 2, 3, 4, 5, 6));
            c.Add(Requires(Line("buoy_radius", "Buoy field radius", "Радиус буёв", E, 3, V2Stat.BuoyRadiusM, 15, 19, 24, 30, 37), "buoy_count"));
            c.Add(Requires(Multi("buoy_power", "Buoy pull and hold", "Сила и трюм буёв", E, 3, new[] { V2Stat.BuoyRatePps, V2Stat.BuoyCapacity },
                R(0.7, 60), R(1.0, 90), R(1.4, 130), R(1.9, 180), R(2.5, 250)), "buoy_count"));
            c.Add(Line("container_count", "Storage container", "Накопительный контейнер", E, 2, V2Stat.ContainerCount, 1, 2, 3, 4, 5, 6));
            c.Add(Requires(Line("container_capacity", "Container capacity", "Вместимость контейнеров", E, 2, V2Stat.ContainerCapacity,
                200, 320, 500, 750, 1100), "container_count"));

            // ---- automation: instances per type, then upgrades of the whole type ----
            c.Add(Line("collector_count", "Collector drone", "Дрон-сборщик", A, 3, V2Stat.CollectorCount, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12));
            c.Add(Requires(Line("collector_radius", "Collector work radius", "Радиус сборщиков", A, 3, V2Stat.CollectorRadiusM,
                95, 120, 145, 170, 190), "collector_count"));
            c.Add(Requires(Line("collector_capacity", "Collector hold", "Вместимость сборщиков", A, 3, V2Stat.CollectorCapacity,
                8, 10, 13, 17, 22), "collector_count"));
            c.Add(Requires(Line("collector_speed", "Collector speed", "Скорость сборщиков", A, 3, V2Stat.CollectorSpeedMps,
                9.5, 11, 12.5, 14.5, 17), "collector_count"));
            c.Add(Requires(Line("collector_power", "Collector grip", "Мощность захвата сборщиков", A, 3, V2Stat.CollectorMaxSize, M), "collector_count"));
            c.Add(Line("transporter_count", "Transporter drone", "Дрон-транспортировщик", A, 3, V2Stat.TransporterCount, 1, 2, 3, 4, 5, 6, 7, 8));
            c.Add(Requires(Line("transporter_capacity", "Transporter hold", "Вместимость транспортировщиков", A, 3, V2Stat.TransporterCapacity,
                90, 130, 180, 250), "transporter_count"));
            c.Add(Requires(Line("transporter_speed", "Transporter speed", "Скорость транспортировщиков", A, 3, V2Stat.TransporterSpeedMps,
                14, 16.5, 19, 22, 25), "transporter_count"));
            c.Add(Requires(Line("transporter_radius", "Transporter service radius", "Радиус обслуживания", A, 3, V2Stat.TransporterRadiusM,
                130, 160, 190), "transporter_count"));
            c.Add(Line("heavy_count", "Heavy collector drone", "Тяжёлый дрон-сборщик", A, 4, V2Stat.HeavyCount, 1, 2, 3, 4, 5));
            c.Add(Requires(Line("heavy_power", "Heavy drone power", "Мощность тяжёлых дронов", A, 4, V2Stat.HeavyMaxSize, H), "heavy_count"));
            c.Add(Requires(Line("heavy_speed", "Heavy drone speed", "Скорость тяжёлых дронов", A, 4, V2Stat.HeavySpeedMps,
                9, 11.5, 14, 17), "heavy_count"));
            c.Add(Requires(Line("heavy_rate", "Heavy drone work speed", "Производительность тяжёлых дронов", A, 4, V2Stat.HeavyCycleSec,
                3.2, 2.5, 1.9, 1.4), "heavy_count"));
            c.Add(Requires(Line("heavy_radius", "Heavy drone radius", "Радиус тяжёлых дронов", A, 4, V2Stat.HeavyRadiusM,
                135, 155, 175, 190), "heavy_count"));
            c.Add(Requires(Line("heavy_capacity", "Heavy drone hold", "Вместимость тяжёлых дронов", A, 4, V2Stat.HeavyCapacity, 2, 3), "heavy_count"));
            return c;
        }
    }
}
