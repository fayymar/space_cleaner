using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Core.V2.Sim;

namespace SpaceCleaner.EconomySim
{
    /// <summary>
    /// V2 Economy Lab runner (local only; no data leaves the machine). Every number comes from the game's Core:
    ///   export                 writes the catalog, start stats and world tables (docs/economy/v24_*.csv) from V2CatalogData
    ///   study [seeds] [out]    variants x strategies x seeds, all runs to CSV
    ///   afk [seeds]            what skipping the tools or the whole game is worth once the first drone is bought
    ///   one variant strategy seed [hours]   a single run with its purchase log (calibration)
    /// </summary>
    public static class Program
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0] : "study";
            string root = FindRepoRoot();
            string outDir = Path.Combine(root, "docs", "economy");
            Directory.CreateDirectory(outDir);
            switch (mode)
            {
                case "export":
                    Export(outDir);
                    return 0;
                case "one":
                    return One(args);
                case "afk":
                    Afk(outDir, args.Length > 1 ? int.Parse(args[1], Inv) : 12);
                    return 0;
                case "studies":
                    Studies(outDir, args.Length > 1 ? int.Parse(args[1], Inv) : 24);
                    return 0;
                case "layers":
                    Layers(outDir, args.Length > 1 ? int.Parse(args[1], Inv) : 10);
                    return 0;
                case "study":
                    int seeds = args.Length > 1 ? int.Parse(args[1], Inv) : 28;
                    string dir = args.Length > 2 ? args[2] : outDir;
                    Directory.CreateDirectory(dir);
                    RunStudy(seeds, dir);
                    return 0;
                default:
                    Console.Error.WriteLine("modes: export | afk [seeds] | study [seeds] [outDir] | one <variant> <strategy> <seed> [hours]");
                    return 2;
            }
        }

        private static void Afk(string dir, int seeds)
        {
            var cases = new (string name, V2SimAfterDrones after, double from)[]
            {
                ("plays_on", V2SimAfterDrones.PlaysOn, 0), ("no_new_tools", V2SimAfterDrones.NoNewTools, 0), ("idle_from_first_drone", V2SimAfterDrones.Idle, 0),
                ("idle_from_120_min", V2SimAfterDrones.Idle, 120), ("idle_from_200_min", V2SimAfterDrones.Idle, 200), ("idle_from_280_min", V2SimAfterDrones.Idle, 280),
            };
            var all = new V2SimResult[cases.Length, seeds];
            Parallel.For(0, cases.Length * seeds, i =>
            {
                var cfg = V2SimConfig.For(V2SimStrategy.Normal);
                cfg.AfterDrones = cases[i / seeds].after;
                cfg.MaxHours = 16;
                cfg.IdleFromMinute = cases[i / seeds].from;
                all[i / seeds, i % seeds] = V2EconomySim.Run(V2ShopCatalog.Create(VariantByName("v24")), V2SimStrategy.Normal, 1000UL + (ulong)(i % seeds), cfg);
            });
            var sb = new StringBuilder("balance_version,case,seed,finished,finish_min,first_drone_min,late_automation,idle_since_min,drones_stopped_after_min,stall\n");
            for (int c = 0; c < cases.Length; c++)
            {
                var rs = Enumerable.Range(0, seeds).Select(k => all[c, k]).ToList();
                foreach (var r in rs)
                {
                    double ran = r.DronesStoppedMinutes < 0 ? -1 : r.DronesStoppedMinutes - r.IdleSinceMinutes;
                    sb.AppendLine(string.Join(",", V2CatalogData.Version, cases[c].name, r.Seed, r.Finished ? 1 : 0, F(r.FinishMinutes), F(r.CollectorMinutes),
                        F(r.LateAutomationShare), F(r.IdleSinceMinutes), F(ran), Q(r.DeadEndReason)));
                }

                string Med(Func<V2SimResult, double> f) => F(rs.Select(f).OrderBy(x => x).ElementAt(rs.Count / 2));
                Console.WriteLine(cases[c].name + ": finished " + rs.Count(r => r.Finished) + "/" + seeds + " finish " + Med(r => r.FinishMinutes) + " first drone "
                    + Med(r => r.CollectorMinutes) + " late automation " + Med(r => r.LateAutomationShare) + " drones ran on for " + Med(r => r.DronesStoppedMinutes - r.IdleSinceMinutes)
                    + " min");
            }

            File.WriteAllText(Path.Combine(dir, "v24_afk.csv"), sb.ToString(), new UTF8Encoding(false));
        }

        private static string FindRepoRoot()
        {
            string d = AppContext.BaseDirectory;
            while (d != null && !Directory.Exists(Path.Combine(d, "Assets", "SpaceCleaner")))
            {
                d = Path.GetDirectoryName(d);
            }

            return d ?? Directory.GetCurrentDirectory();
        }

        private static V2TieredPrices VariantByName(string name) => V2CatalogModel.Variants().First(v => v.Name == name);

        private static string F(double v) => double.IsNaN(v) ? "" : v.ToString("0.###", Inv);

        // ------------------------------------------------------------------ export

        /// <summary>The single source exported as tables: the XLSX builder and the consistency test read these files.</summary>
        public static void Export(string dir)
        {
            var sb = new StringBuilder();
            sb.AppendLine("balance_version,variant,item,name_ru,name_en,category,tier,level,price,requires,effects");
            foreach (var v in V2CatalogModel.Variants())
            {
                var cat = V2ShopCatalog.Create(v);
                foreach (var it in cat.Items)
                {
                    for (int l = 0; l < it.MaxLevel; l++)
                    {
                        string fx = string.Join(";", it.Effects[l].Select(e => e.Stat + "=" + F(e.Value)));
                        sb.AppendLine(string.Join(",", V2CatalogData.Version, v.Name, it.Id, Q(it.NameRu), Q(it.NameEn), it.Category, it.Tier, l + 1,
                            it.Prices[l], it.RequiresItem ?? "", Q(fx)));
                    }
                }
            }

            File.WriteAllText(Path.Combine(dir, "v24_catalog.csv"), sb.ToString(), new UTF8Encoding(false));

            // the price model's parameters (the XLSX Model sheet recomputes the prices from them)
            var pm = new StringBuilder("balance_version,variant,parameter,index,value\n");
            foreach (var v in V2CatalogModel.Variants())
            {
                for (int i = 0; i < v.TierBase.Length; i++)
                {
                    pm.AppendLine(string.Join(",", V2CatalogData.Version, v.Name, "tier_base", i, F(v.TierBase[i])));
                }

                for (int i = 0; i < v.Growth.Length; i++)
                {
                    pm.AppendLine(string.Join(",", V2CatalogData.Version, v.Name, "growth", (V2ShopCategory)i, F(v.Growth[i])));
                }

                pm.AppendLine(string.Join(",", V2CatalogData.Version, v.Name, "unlock_factor", 0, F(v.UnlockFactor)));
                pm.AppendLine(string.Join(",", V2CatalogData.Version, v.Name, "early_below", 0, F(v.EarlyBelow)));
                pm.AppendLine(string.Join(",", V2CatalogData.Version, v.Name, "early_curve", 0, F(v.EarlyCurve)));
                pm.AppendLine(string.Join(",", V2CatalogData.Version, v.Name, "automation_factor", 0, F(v.AutomationFactor)));
                pm.AppendLine(string.Join(",", V2CatalogData.Version, v.Name, "first_collector", 0, v.FirstCollectorPrice));
                pm.AppendLine(string.Join(",", V2CatalogData.Version, v.Name, "first_container", 0, v.FirstContainerPrice));
            }

            File.WriteAllText(Path.Combine(dir, "v24_price_model.csv"), pm.ToString(), new UTF8Encoding(false));

            var st = new StringBuilder("balance_version,stat,start_value\n");
            var start = V2StatBlock.Start();
            for (int i = 0; i < (int)V2Stat.Count; i++)
            {
                st.AppendLine(V2CatalogData.Version + "," + (V2Stat)i + "," + F(start.Values[i]));
            }

            File.WriteAllText(Path.Combine(dir, "v24_start_stats.csv"), st.ToString(), new UTF8Encoding(false));

            var w = V2WorldConfig.Default();
            var ws = new StringBuilder("world_version,category,count,size,metal_share,min_credits,avg_credits,max_credits,min_fuel,max_fuel\n");
            foreach (var c in w.Categories)
            {
                ws.AppendLine(string.Join(",", w.Version, c.Category, c.Count, c.Size, F(c.MetalShareBp / 10000.0), c.MinCredits, F(c.AvgCredits), c.MaxCredits,
                    F(c.MinFuelMilli / 1000.0), F(c.MaxFuelMilli / 1000.0)));
            }

            ws.AppendLine();
            ws.AppendLine("rare,home,count,bonus_credits");
            var counts = w.RareCountsByType();
            for (int i = 0; i < w.Rares.Count; i++)
            {
                ws.AppendLine(string.Join(",", w.Rares[i].Type, w.Rares[i].HomeCategory, counts[i], w.Rares[i].BonusCents / 100));
            }

            ws.AppendLine();
            ws.AppendLine("tank_units,overflow_credits_per_unit,fuel_lower_bound_units");
            ws.AppendLine(string.Join(",", w.ResolveFuelTankCapacityMilli() / 1000, w.OverflowCentsPerFuelMilli * 1000 / 100, w.FuelLowerBoundMilli() / 1000));
            File.WriteAllText(Path.Combine(dir, "v24_world.csv"), ws.ToString(), new UTF8Encoding(false));

            var f = V2FieldConfig.Default();
            File.WriteAllText(Path.Combine(dir, "v24_field.csv"),
                "length_m,width_m,height_m,clear_radius_m,max_distance_from_ship_m\n" + string.Join(",", F(f.LengthM), F(f.WidthM), F(f.HeightM), F(f.ClearRadiusM), F(f.MaxDistanceFromShipM)) + "\n",
                new UTF8Encoding(false));
            Console.WriteLine("exported " + V2CatalogData.Version + " to " + dir);
        }

        private static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";

        // ------------------------------------------------------------------ one run

        private static int One(string[] args)
        {
            var v = VariantByName(args[1]);
            var s = (V2SimStrategy)Enum.Parse(typeof(V2SimStrategy), args[2]);
            ulong seed = ulong.Parse(args[3], Inv);
            var cfg = V2SimConfig.For(s);
            if (args.Length > 4)
            {
                cfg.MaxHours = double.Parse(args[4], Inv);
            }

            var sw = Stopwatch.StartNew();
            var r = V2EconomySim.Run(V2ShopCatalog.Create(v), s, seed, cfg);
            Console.WriteLine($"{v.Name} {s} seed {seed}: finished={r.Finished} dead={r.DeadEnd} {r.DeadEndReason} finish={F(r.FinishMinutes)} min " +
                              $"first={F(r.FirstPurchaseMinutes)} gravity={F(r.GravityMinutes)} net={F(r.NetMinutes)} graviton={F(r.GravitonMinutes)} phase={F(r.PhaseMinutes)} relay={F(r.RelayMinutes)} " +
                              $"collector={F(r.CollectorMinutes)} late_auto={F(r.LateAutomationShare)} " +
                              $"graveyard={F(r.GraveyardMinutes)} belt={F(r.BeltMinutes)} tank_full={F(r.TankFullMinutes)} last_buy={F(r.LastPurchaseMinutes)}@{F(r.LastPurchaseClearedPercent)}% earned={r.CreditsEarned} left={r.CreditsLeft} ({sw.Elapsed.TotalSeconds:0.0}s)");
            foreach (var p in r.Log)
            {
                Console.WriteLine($"  {F(p.Minute),7} min  {p.Item} L{p.Level}  {p.PriceCredits} cr  cleared {F(p.ClearedPercent)}%");
            }

            foreach (var t in r.Timeline)
            {
                Console.WriteLine($"  t={F(t[0])} earned={F(t[1])} spent={F(t[2])} cleared={F(t[3])}% auto={F(t[4])} wallet={F(t[7])}");
            }

            Console.WriteLine("by hour automation: " + string.Join(" ", r.AutomationShareByHour.Select(F)));
            Console.WriteLine("player tools (hands/gravity/net/graviton/phase/relay): " + string.Join("/", r.PlayerOriginalsByTool) + "  fuel made/over: " + r.FuelProducedUnits + "/" + r.FuelOverflowUnits + " overflow cr " + r.OverflowCredits);
            Console.WriteLine("drone idle share: " + F(r.DroneIdleShare));
            return 0;
        }

        // ------------------------------------------------------------------ fleet size and drone radius studies (prompt 14.7, 14.8)

        /// <summary>Sets the maximum count of a count line (truncating, or extending with the line's own growth).</summary>
        private static void SetMaxCount(V2ShopCatalog c, string id, V2Stat stat, int max)
        {
            var it = c.Find(id);
            var prices = new List<long>(it.Prices);
            var effects = new List<V2StatEffect[]>(it.Effects);
            while (prices.Count > max)
            {
                prices.RemoveAt(prices.Count - 1);
                effects.RemoveAt(effects.Count - 1);
            }

            double g = prices.Count >= 2 ? (double)prices[prices.Count - 1] / prices[prices.Count - 2] : 1.85;
            while (prices.Count < max)
            {
                prices.Add((long)Math.Round(prices[prices.Count - 1] * g / 10.0) * 10);
                effects.Add(new[] { new V2StatEffect(stat, prices.Count) });
            }

            it.Prices = prices.ToArray();
            it.Effects.Clear();
            it.Effects.AddRange(effects);
        }

        private static void Studies(string dir, int seeds)
        {
            var strategies = new[] { V2SimStrategy.Normal, V2SimStrategy.AutomationFocused };
            var fleets = new (string name, int levels)[] { ("8 drones", 5), ("14 drones", 8), ("20 drones (shipped)", 12) };
            var sb = new StringBuilder("study,config,strategy,runs,finish_median,finish_p10,finish_p90,late_automation_median,last_purchase_cleared_median,collector_idle_median,left_median\n");
            void Add(string study, string cfgName, V2SimStrategy s, List<V2SimResult> rs)
            {
                List<double> Col(Func<V2SimResult, double> f) => rs.Select(f).Where(x => x >= 0).ToList();
                sb.AppendLine(string.Join(",", study, Q(cfgName), s, rs.Count, F(Pct(Col(r => r.FinishMinutes), 0.5)), F(Pct(Col(r => r.FinishMinutes), 0.1)),
                    F(Pct(Col(r => r.FinishMinutes), 0.9)), F(Pct(rs.Select(r => r.LateAutomationShare).ToList(), 0.5)), F(Pct(Col(r => r.LastPurchaseClearedPercent), 0.5)),
                    F(Pct(Col(r => r.DroneIdleShare), 0.5)),
                    F(Pct(rs.Select(r => (double)r.CreditsLeft).ToList(), 0.5))));
                Console.WriteLine(study + " " + cfgName + " " + s + " done");
            }

            foreach (var fl in fleets)
            {
                foreach (var s in strategies)
                {
                    var rs = new V2SimResult[seeds];
                    Parallel.For(0, seeds, i =>
                    {
                        var c = V2ShopCatalog.CreateDefault();
                        SetMaxCount(c, "collector_count", V2Stat.CollectorCount, fl.levels);
                        rs[i] = V2EconomySim.Run(c, s, 2000UL + (ulong)i);
                    });
                    Add("fleet", fl.name, s, rs.ToList());
                }
            }

            foreach (int radius in new[] { 45, 60, 75, 100 })
            {
                foreach (var s in strategies)
                {
                    var rs = new V2SimResult[seeds];
                    Parallel.For(0, seeds, i =>
                    {
                        var c = V2ShopCatalog.CreateDefault();
                        var first = c.Find("collector_count").Effects[0];
                        var withRadius = new List<V2StatEffect>(first) { new V2StatEffect(V2Stat.CollectorRadiusM, radius) };
                        c.Find("collector_count").Effects[0] = withRadius.ToArray(); // the start radius of the first collector
                        rs[i] = V2EconomySim.Run(c, s, 3000UL + (ulong)i);
                    });
                    Add("start_radius", radius + " m", s, rs.ToList());
                }
            }

            File.WriteAllText(Path.Combine(dir, "v24_fleet_radius_study.csv"), sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine(sb.ToString());
        }

        // ------------------------------------------------------------------ V2.3 size layers

        private static V2FieldConfig LayerConfig(string variant)
        {
            if (variant == "V2.2")
            {
                return V2FieldConfig.For(1);
            }

            var c = V2FieldConfig.Default();
            c.Layers = V2SizeLayer.Variant(variant);
            return c;
        }

        /// <summary>
        /// docs/V23_DEBRIS_DISTRIBUTION.md: the V2.2 layout and the three layer variants on the same seeds. Geometry (objects,
        /// sizes and density per layer, hand-takeable objects near the furnace, greedy hand route) and the start of a game
        /// (Normal and Suboptimal players of the simulator: first pickup, full backpack, first delivery, first purchase, magnet).
        /// </summary>
        private static void Layers(string dir, int seeds)
        {
            var variants = new[] { "V2.2", "A", "B", "C" };
            var geo = new StringBuilder("variant,seed,layer,outer_m,objects,small,medium,large,huge,volume_m3,density_per_1000m3\n");
            var start = new StringBuilder("variant,seed,small_within_15m,small_within_25m,small_within_40m,hand_route_step_m,layer_violations\n");
            var sim = new StringBuilder("variant,strategy,seed,first_pickup_min,first_full_min,first_delivery_min,first_purchase_min,gravity_min,net_min,collector_min,cleared_30,cleared_60,cleared_90,dead_end\n");
            foreach (string v in variants)
            {
                var cfg = LayerConfig(v);
                for (int i = 0; i < seeds; i++)
                {
                    ulong seed = 5000UL + (ulong)i;
                    var w = V2WorldConfig.Default(seed);
                    var specs = V2WorldGenerator.Generate(w);
                    var f = V2FieldLayout.Build(w, specs, cfg);
                    // layer volumes by Monte Carlo over the box (outside the clear sphere)
                    var layers = cfg.LayoutVersion >= 2 ? cfg.Layers : new[] { new V2SizeLayer("all", float.MaxValue, 0, 0, 0, 0) };
                    var vol = new double[layers.Length];
                    var rng = new Random((int)seed);
                    const int samples = 400_000;
                    for (int k = 0; k < samples; k++)
                    {
                        double x = cfg.MinX + rng.NextDouble() * cfg.LengthM, y = cfg.MinY + rng.NextDouble() * cfg.WidthM, z = cfg.MinZ + rng.NextDouble() * cfg.HeightM;
                        double d = Math.Sqrt(x * x + y * y + z * z) - cfg.ClearRadiusM;
                        if (d < 0)
                        {
                            continue;
                        }

                        int l = 0;
                        while (l < layers.Length - 1 && d >= layers[l].OuterM)
                        {
                            l++;
                        }

                        vol[l] += cfg.Volume / samples;
                    }

                    var counts = new int[layers.Length, 4];
                    for (int id = 0; id < f.Count; id++)
                    {
                        int l = f.LayerOf != null ? f.LayerOf[id] : 0;
                        counts[l, (int)specs[id].Size]++;
                    }

                    for (int l = 0; l < layers.Length; l++)
                    {
                        int all = counts[l, 0] + counts[l, 1] + counts[l, 2] + counts[l, 3];
                        geo.AppendLine(string.Join(",", v, seed, layers[l].Name, layers[l].OuterM >= 1e6f ? "inf" : F(layers[l].OuterM), all,
                            counts[l, 0], counts[l, 1], counts[l, 2], counts[l, 3], F(Math.Round(vol[l])), F(all / Math.Max(1, vol[l]) * 1000)));
                    }

                    // hand-takeable (small) objects near the furnace and a greedy hand route (30 nearest-next steps)
                    float fx = cfg.FurnaceX, fy = cfg.FurnaceY, fz = cfg.FurnaceZ;
                    int Near(float r)
                    {
                        int n = 0;
                        f.QuerySphere(fx, fy, fz, r, id =>
                        {
                            if (specs[id].Size == V2SizeClass.Small)
                            {
                                n++;
                            }
                        });
                        return n;
                    }

                    var taken = new HashSet<int>();
                    float px = fx, py = fy, pz = fz;
                    double route = 0;
                    for (int s = 0; s < 30; s++)
                    {
                        int id = f.Nearest(px, py, pz, 400f, q => specs[q].Size == V2SizeClass.Small && !taken.Contains(q));
                        if (id < 0)
                        {
                            break;
                        }

                        double dx = f.X[id] - px, dy = f.Y[id] - py, dz = f.Z[id] - pz;
                        double step = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                        if (s > 0)
                        {
                            route += step; // the first step is the flight out from the furnace
                        }

                        taken.Add(id);
                        px = f.X[id];
                        py = f.Y[id];
                        pz = f.Z[id];
                    }

                    start.AppendLine(string.Join(",", v, seed, Near(15f), Near(25f), Near(40f), F(route / 29.0), f.LayerViolations));
                }

                foreach (var s in new[] { V2SimStrategy.Normal, V2SimStrategy.Suboptimal })
                {
                    var rs = new V2SimResult[seeds];
                    Parallel.For(0, seeds, i =>
                    {
                        var c = V2SimConfig.For(s);
                        c.Field = cfg;
                        c.MaxHours = 1.6;
                        rs[i] = V2EconomySim.Run(V2ShopCatalog.CreateDefault(), s, 5000UL + (ulong)i, c);
                    });
                    foreach (var r in rs)
                    {
                        double At(double minute)
                        {
                            var p = r.Timeline.LastOrDefault(t => t[0] <= minute + 1e-6); // [minute, credits, spent, cleared %, ...]
                            return p != null ? p[3] : 0;
                        }

                        sim.AppendLine(string.Join(",", v, s, r.Seed, F(r.FirstPickupMinutes), F(r.FirstFullMinutes), F(r.FirstDeliveryMinutes), F(r.FirstPurchaseMinutes),
                            F(r.GravityMinutes), F(r.NetMinutes), F(r.CollectorMinutes), F(At(30)), F(At(60)), F(At(90)), r.DeadEnd ? 1 : 0));
                    }
                }

                Console.WriteLine("layers " + v + " done");
            }

            File.WriteAllText(Path.Combine(dir, "v24_layers_geometry.csv"), geo.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "v24_layers_start.csv"), start.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, "v24_layers_sim.csv"), sim.ToString(), new UTF8Encoding(false));
        }

        // ------------------------------------------------------------------ the study

        private static void RunStudy(int seeds, string dir)
        {
            var variants = V2CatalogModel.Variants();
            var strategies = (V2SimStrategy[])Enum.GetValues(typeof(V2SimStrategy));
            var jobs = new List<(V2TieredPrices v, V2SimStrategy s, ulong seed)>();
            foreach (var v in variants)
            {
                foreach (var s in strategies)
                {
                    for (int i = 0; i < seeds; i++)
                    {
                        jobs.Add((v, s, 1000UL + (ulong)i));
                    }
                }
            }

            var results = new V2SimResult[jobs.Count];
            var sw = Stopwatch.StartNew();
            int done = 0;
            Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, i =>
            {
                var j = jobs[i];
                results[i] = V2EconomySim.Run(V2ShopCatalog.Create(j.v), j.s, j.seed);
                results[i].Variant = j.v.Name;
                int n = Interlocked.Increment(ref done);
                if (n % 50 == 0)
                {
                    Console.WriteLine($"{n}/{jobs.Count} runs, {sw.Elapsed.TotalMinutes:0.0} min");
                }
            });

            WriteRuns(results, Path.Combine(dir, "v24_runs.csv"));
            WritePurchases(results, Path.Combine(dir, "v24_purchases.csv"));
            WriteTimeline(results, Path.Combine(dir, "v24_timeline.csv"));
            WriteSummary(results, Path.Combine(dir, "v24_summary.csv"));
            Console.WriteLine($"{results.Length} runs in {sw.Elapsed.TotalMinutes:0.0} min -> {dir}");
        }

        private static void WriteRuns(V2SimResult[] rs, string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("balance_version,variant,strategy,seed,finished,dead_end,finish_min,first_purchase_min,gravity_min,net_min,graviton_min,phase_min,relay_min," +
                          "collector_min,container_min,tank_full_min,last_purchase_min,last_purchase_cleared_pct," +
                          "longest_purchase_gap_min,purchases,credits_earned,credits_spent,credits_left,rare_bonus,overflow_credits,manual_originals," +
                          "automated_originals,late_automation_share,auto_h1,auto_h2,auto_h3,auto_h4,auto_h5,auto_h6,idle_collector," +
                          "by_hands,by_gravity,by_net,by_graviton,by_phase,by_relay,fuel_produced,fuel_overflow,dead_end_reason");
            foreach (var r in rs)
            {
                sb.AppendLine(string.Join(",", V2CatalogData.Version, r.Variant, r.Strategy, r.Seed, r.Finished ? 1 : 0, r.DeadEnd ? 1 : 0, F(r.FinishMinutes),
                    F(r.FirstPurchaseMinutes), F(r.GravityMinutes), F(r.NetMinutes), F(r.GravitonMinutes), F(r.PhaseMinutes), F(r.RelayMinutes), F(r.CollectorMinutes),
                    F(r.ContainerMinutes), F(r.TankFullMinutes), F(r.LastPurchaseMinutes),
                    F(r.LastPurchaseClearedPercent), F(r.LongestPurchaseGapMinutes), r.Purchases, r.CreditsEarned, r.CreditsSpent, r.CreditsLeft,
                    r.RareBonusCredits, r.OverflowCredits, r.ManualOriginals, r.AutomatedOriginals, F(r.LateAutomationShare),
                    F(r.AutomationShareByHour[0]), F(r.AutomationShareByHour[1]), F(r.AutomationShareByHour[2]), F(r.AutomationShareByHour[3]),
                    F(r.AutomationShareByHour[4]), F(r.AutomationShareByHour[5]), F(r.DroneIdleShare),
                    string.Join(",", r.PlayerOriginalsByTool), r.FuelProducedUnits, r.FuelOverflowUnits,
                    Q(r.DeadEndReason)));
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static void WritePurchases(V2SimResult[] rs, string path)
        {
            var sb = new StringBuilder("variant,strategy,seed,minute,item,level,price,cleared_pct,income_before_cpm,income_after_cpm,payback_min\n");
            foreach (var r in rs)
            {
                foreach (var p in r.Log)
                {
                    double gain = p.IncomeAfter - p.IncomeBefore;
                    sb.AppendLine(string.Join(",", r.Variant, r.Strategy, r.Seed, F(p.Minute), p.Item, p.Level, p.PriceCredits, F(p.ClearedPercent),
                        F(p.IncomeBefore), F(p.IncomeAfter), gain > 0 ? F(p.PriceCredits / gain) : ""));
                }
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static void WriteTimeline(V2SimResult[] rs, string path)
        {
            var sb = new StringBuilder("variant,strategy,seed,minute,credits_earned,credits_spent,cleared_pct,automation_share,wallet\n");
            foreach (var r in rs)
            {
                foreach (var t in r.Timeline)
                {
                    sb.AppendLine(string.Join(",", r.Variant, r.Strategy, r.Seed, F(t[0]), F(t[1]), F(t[2]), F(t[3]), F(t[4]), F(t[7])));
                }
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static double Pct(List<double> xs, double p)
        {
            if (xs.Count == 0)
            {
                return double.NaN;
            }

            xs.Sort();
            double k = (xs.Count - 1) * p;
            int lo = (int)Math.Floor(k), hi = (int)Math.Ceiling(k);
            return xs[lo] + (xs[hi] - xs[lo]) * (k - lo);
        }

        private static void WriteSummary(V2SimResult[] rs, string path)
        {
            var sb = new StringBuilder("variant,strategy,runs,finished_share,dead_ends,finish_p10,finish_median,finish_p90,share_4_6h,first_purchase_median," +
                                       "gravity_median,net_median,graviton_median,phase_median,relay_median,collector_median,collector_share_45_60," +
                                       "late_automation_median,last_purchase_cleared_median,longest_gap_median,earned_median,left_median,rare_bonus_median,overflow_credits_median,tank_full_median\n");
            foreach (var g in rs.GroupBy(r => (r.Variant, r.Strategy)).Concat(rs.GroupBy(r => (r.Variant, (V2SimStrategy)(-1)))))
            {
                var list = g.ToList();
                var fin = list.Where(r => r.Finished).ToList();
                List<double> Col(Func<V2SimResult, double> f) => list.Select(f).Where(x => x >= 0).ToList();
                var finish = fin.Select(r => r.FinishMinutes).ToList();
                double in46 = finish.Count == 0 ? 0 : finish.Count(m => m >= 240 && m <= 360) / (double)list.Count;
                var col = Col(r => r.CollectorMinutes);
                double c4560 = list.Count == 0 ? 0 : list.Count(r => r.CollectorMinutes >= 45 && r.CollectorMinutes <= 60) / (double)list.Count;
                string strat = (int)g.Key.Item2 < 0 ? "ALL" : g.Key.Item2.ToString();
                sb.AppendLine(string.Join(",", g.Key.Variant, strat, list.Count, F(fin.Count / (double)list.Count), list.Count(r => r.DeadEnd),
                    F(Pct(finish, 0.1)), F(Pct(finish, 0.5)), F(Pct(finish, 0.9)), F(in46), F(Pct(Col(r => r.FirstPurchaseMinutes), 0.5)),
                    F(Pct(Col(r => r.GravityMinutes), 0.5)), F(Pct(Col(r => r.NetMinutes), 0.5)), F(Pct(Col(r => r.GravitonMinutes), 0.5)), F(Pct(Col(r => r.PhaseMinutes), 0.5)), F(Pct(Col(r => r.RelayMinutes), 0.5)),
                    F(Pct(col, 0.5)), F(c4560),
                    F(Pct(fin.Select(r => r.LateAutomationShare).ToList(), 0.5)), F(Pct(Col(r => r.LastPurchaseClearedPercent), 0.5)),
                    F(Pct(Col(r => r.LongestPurchaseGapMinutes), 0.5)), F(Pct(list.Select(r => (double)r.CreditsEarned).ToList(), 0.5)),
                    F(Pct(list.Select(r => (double)r.CreditsLeft).ToList(), 0.5)), F(Pct(list.Select(r => (double)r.RareBonusCredits).ToList(), 0.5)),
                    F(Pct(list.Select(r => (double)r.OverflowCredits).ToList(), 0.5)), F(Pct(Col(r => r.TankFullMinutes), 0.5))));
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine(sb.ToString());
        }
    }
}
