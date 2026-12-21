using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Core.V2.Sim;

namespace SpaceCleaner.EconomySim
{
    /// <summary>
    /// Usage: dotnet run -c Release --project Tools/DotNet/EconomySim -- &lt;mode&gt; [options]
    /// Modes: run | rare-sweep | strategies | monte-carlo | field-sweep
    /// Output goes to docs/economy/results (CSV). Results come from a MODEL, not from players.
    /// </summary>
    internal static class Program
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static string _out = DefaultOut();

        private static string DefaultOut()
        {
            // Walk up from the working directory to the repo root (the folder holding Assets/ and docs/).
            var dir = new System.IO.DirectoryInfo(System.IO.Directory.GetCurrentDirectory());
            while (dir != null)
            {
                if (System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "Assets")) &&
                    System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "docs")))
                {
                    return System.IO.Path.Combine(dir.FullName, "docs", "economy", "results");
                }

                dir = dir.Parent;
            }

            return "docs/economy/results";
        }

        private static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0] : "run";
            var opt = ParseOptions(args);
            if (opt.TryGetValue("out", out string o))
            {
                _out = o;
            }

            Directory.CreateDirectory(_out);
            _priceScale = D(opt, "price-scale", 1.0);
            switch (mode)
            {
                case "run": return Single(opt);
                case "catalog-cost":
                {
                    var cat = ScaledCatalog();
                    long total = 0;
                    foreach (var it in cat.Items)
                    {
                        long sum = it.Prices.Sum();
                        total += sum;
                        Console.WriteLine("{0,-22} {1,2} levels  {2,12:N0} credits", it.Id, it.Prices.Length, sum);
                    }

                    Console.WriteLine("TOTAL {0:N0} credits in {1} levels", total, cat.Items.Sum(i => i.Prices.Length));
                    return 0;
                }
                case "catalog-export":
                {
                    var cat = ScaledCatalog();
                    Directory.CreateDirectory(_out);
                    var path = Path.Combine(_out, "catalog.csv");
                    using (var w = new StreamWriter(path))
                    {
                        w.WriteLine("id,category,name_en,name_ru,level,price_credits,requires,effects");
                        foreach (var it in cat.Items)
                        {
                            for (int l = 0; l < it.Prices.Length; l++)
                            {
                                var eff = string.Join(";", it.Effects[l].Select(e => e.Stat + "=" + e.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                                w.WriteLine(string.Join(",", it.Id, it.Category, "\"" + it.NameEn + "\"", "\"" + it.NameRu + "\"", l + 1, it.Prices[l],
                                    it.RequiresItem == null ? "" : it.RequiresItem + ">=" + it.RequiresLevel, "\"" + eff + "\""));
                            }
                        }
                    }

                    Console.WriteLine("wrote " + path);
                    return 0;
                }
                case "v21": return V21(opt);
                case "drone-bench": return DroneBench(opt);
                case "upgrade-impact": return UpgradeImpact(opt);
                case "lab-eval": return LabEval(opt);
                case "density": return Density(opt);
                case "rare-sweep": return RareSweep(opt);
                case "strategies": return Strategies(opt);
                case "monte-carlo": return MonteCarlo(opt);
                case "field-sweep": return FieldSweep(opt);
                default:
                    Console.Error.WriteLine("unknown mode " + mode);
                    return 2;
            }
        }

        private static Dictionary<string, string> ParseOptions(string[] args)
        {
            var d = new Dictionary<string, string>();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i].StartsWith("--", StringComparison.Ordinal))
                {
                    string key = args[i].Substring(2);
                    string val = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "1";
                    d[key] = val;
                }
            }

            return d;
        }

        private static double D(Dictionary<string, string> o, string k, double def) => o.TryGetValue(k, out string v) ? double.Parse(v, Inv) : def;
        private static int I(Dictionary<string, string> o, string k, int def) => o.TryGetValue(k, out string v) ? int.Parse(v, Inv) : def;
        private static string S(Dictionary<string, string> o, string k, string def) => o.TryGetValue(k, out string v) ? v : def;

        private static double _priceScale = 1.0;

        private static V2ShopCatalog ScaledCatalog()
        {
            var c = V2ShopCatalog.CreateDefault();
            if (_priceScale != 1.0)
            {
                foreach (var it in c.Items)
                {
                    for (int i = 0; i < it.Prices.Length; i++)
                    {
                        it.Prices[i] = (long)Math.Max(1, Math.Round(it.Prices[i] * _priceScale));
                    }
                }
            }

            return c;
        }

        private static int Density(Dictionary<string, string> opt)
        {
            var world = V2WorldConfig.Default(1UL, 500);
            var specs = V2WorldGenerator.Generate(world);
            Directory.CreateDirectory(_out);
            var path = Path.Combine(_out, "density.csv");
            var dims = new[] { new[] { 150f, 160f, 160f }, new[] { 200f, 200f, 200f }, new[] { 300f, 160f, 160f }, new[] { 300f, 220f, 220f }, new[] { 400f, 200f, 200f }, new[] { 500f, 300f, 300f } };
            var ci = CultureInfo.InvariantCulture;
            using (var w = new StreamWriter(path))
            {
                w.WriteLine("length_m,width_m,height_m,volume_m3,cell_edge_m,nn_mean_m,nn_p05_m,nn_p50_m,nn_p95_m,chunk_mean,chunk_p10,chunk_p90,max_dist_ship_m,roundtrip_boost_s,roundtrip_walk_s,within60,within120,within200,visible_60m,screen_cov_pct,overlaps,build_ms");
                foreach (var d in dims)
                {
                    var cfg = new V2FieldConfig { LengthM = d[0], WidthM = d[1], HeightM = d[2] };
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var f = V2FieldLayout.Build(world, specs, cfg);
                    long ms = sw.ElapsedMilliseconds;
                    var r = V2DensityMetrics.Measure(f, specs);
                    string line = string.Join(",", new[]
                    {
                        d[0].ToString(ci), d[1].ToString(ci), d[2].ToString(ci), cfg.Volume.ToString("F0", ci), r.CellEdgeM.ToString("F2", ci),
                        r.MeanNnM.ToString("F2", ci), r.NnP05M.ToString("F2", ci), r.NnP50M.ToString("F2", ci), r.NnP95M.ToString("F2", ci),
                        r.ChunkMean.ToString("F1", ci), r.ChunkP10.ToString("F0", ci), r.ChunkP90.ToString("F0", ci), r.MaxDistanceFromShipM.ToString("F0", ci),
                        r.RoundTripBoostSec.ToString("F1", ci), r.RoundTripWalkSec.ToString("F1", ci), r.Within60mShare.ToString("F3", ci), r.Within120mShare.ToString("F3", ci),
                        r.Within200mShare.ToString("F3", ci), r.VisibleObjects60m.ToString(ci), r.ScreenCoveragePercent.ToString("F1", ci), r.OverlapPairs.ToString(ci), ms.ToString(ci),
                    });
                    w.WriteLine(line);
                    Console.WriteLine(line);
                }
            }

            Console.WriteLine("wrote " + path);
            return 0;
        }

        private static V2SimResult RunOne(ulong seed, int rare, string strategy, V2SimConfig tmpl, V2ShopCatalog catalog = null, double skill = 1.0)
        {
            var world = V2WorldConfig.Default(seed, rare);
            var summary = V2WorldGenerator.Summarize(V2WorldGenerator.Generate(world), world);
            var cfg = Clone(tmpl);
            cfg.Strategy = strategy;
            cfg.PlayerSkill = skill;
            cfg.RunSeed = seed;
            var sim = new V2EconomySim(world, summary, catalog ?? ScaledCatalog(), cfg);
            return sim.Run();
        }

        private static V2SimConfig Clone(V2SimConfig c) => (V2SimConfig)typeof(V2SimConfig).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(c, null);

        private static V2SimConfig Template(Dictionary<string, string> o)
        {
            var c = new V2SimConfig();
            c.FieldVolumeM3 = D(o, "volume", c.FieldVolumeM3);
            c.FieldLengthM = D(o, "length", c.FieldLengthM);
            c.Theta = D(o, "theta", c.Theta);
            c.SkipShare = D(o, "skip", c.SkipShare);
            c.MaxHours = D(o, "hours", c.MaxHours);
            return c;
        }

        private static string F(double v) => v < 0 ? "" : v.ToString("0.0", Inv);

        private static int Single(Dictionary<string, string> o)
        {
            ulong seed = (ulong)I(o, "seed", 1);
            int rare = I(o, "rare", 500);
            string strat = S(o, "strategy", "greedy");
            var r = RunOne(seed, rare, strat, Template(o));
            string tag = "run_s" + seed + "_r" + rare + "_" + strat;
            var sb = new StringBuilder("minute,cleared,progress_pct,wallet,earned,credits_per_min,ids_per_min,drone_ids_per_min,fuel_pct,drones,furnace_util_pct\n");
            foreach (var s in r.Samples)
            {
                sb.AppendLine(string.Join(",", s.Minute.ToString("0", Inv), s.Cleared.ToString("0", Inv), s.ProgressPercent.ToString("0.00", Inv), s.CreditsWallet.ToString("0", Inv),
                    s.CreditsEarned.ToString("0", Inv), s.CreditsPerMin.ToString("0", Inv), s.IdsPerMin.ToString("0.0", Inv), s.DroneIdsPerMin.ToString("0.0", Inv),
                    s.FuelPercent.ToString("0.0", Inv), s.Drones, s.QueueLimitedPercent.ToString("0", Inv)));
            }

            File.WriteAllText(Path.Combine(_out, tag + "_timeline.csv"), sb.ToString());
            var pb = new StringBuilder("minute,item,level,price_credits,credits_per_sec_after\n");
            foreach (var p in r.Log)
            {
                pb.AppendLine(string.Join(",", (p.TimeSec / 60.0).ToString("0.0", Inv), p.Item, p.Level, p.PriceCredits, p.CreditsPerSecAfter.ToString("0.00", Inv)));
            }

            File.WriteAllText(Path.Combine(_out, tag + "_purchases.csv"), pb.ToString());
            PrintSummary(r);
            return 0;
        }

        private static void PrintSummary(V2SimResult r)
        {
            Console.WriteLine("strategy={0} seed={1} finished={2} finish={3:0.0} min ({4:0.00} h)", r.Strategy, r.Seed, r.Finished, r.FinishMinutes, r.FinishMinutes / 60.0);
            Console.WriteLine("  first purchase {0} min | first collector {1} | transporter {2} | dismantler {3}", F(r.FirstPurchaseMin), F(r.FirstCollectorMin), F(r.FirstTransporterMin), F(r.FirstDismantlerMin));
            Console.WriteLine("  progress: 1% {0} | 10% {1} | 50% {2} | 90% {3} | 99% {4} min", F(r.Min1Pct), F(r.Min10Pct), F(r.Min50Pct), F(r.Min90Pct), F(r.Min99Pct));
            Console.WriteLine("  tank full {0} min at {1}% cleared", F(r.TankFullMin), F(r.TankFullAtProgressPercent));
            Console.WriteLine("  automation share: overall {0:P0}, last quarter {1:P0}, last hour {2:P0}", r.AutomationShareOverall, r.AutomationShareLastQuarter, r.AutomationShareLastHour);
            Console.WriteLine("  earned {0:N0} spent {1:N0} wallet at end {2:N0} purchases {3} last purchase at {4} min", r.TotalEarnedCredits, r.TotalSpentCredits, r.WalletAtEnd, r.Purchases, F(r.LastPurchaseMin));
        }

        private static int RareSweep(Dictionary<string, string> o)
        {
            var t = Template(o);
            int seeds = I(o, "seeds", 5);
            var counts = new[] { 100, 250, 500, 750, 1000 };
            var sb = new StringBuilder("rare_count,seed,finish_min,min_1pct,min_10pct,min_50pct,tank_full_min,first_purchase_min,first_collector_min,rare_first30,rare_first60,rare_bonus_share_pct,earned_total\n");
            foreach (int rc in counts)
            {
                for (ulong s = 1; s <= (ulong)seeds; s++)
                {
                    var r = RunOne(s, rc, "greedy", t);
                    sb.AppendLine(string.Join(",", rc, s, F(r.FinishMinutes), F(r.Min1Pct), F(r.Min10Pct), F(r.Min50Pct), F(r.TankFullMin), F(r.FirstPurchaseMin), F(r.FirstCollectorMin),
                        r.RareFoundFirst30Min.ToString("0.0", Inv), r.RareFoundFirst60Min.ToString("0.0", Inv), (r.RareBonusShare * 100).ToString("0.0", Inv), r.TotalEarnedCredits.ToString("0", Inv)));
                }
            }

            File.WriteAllText(Path.Combine(_out, "rare_sweep.csv"), sb.ToString());
            Console.WriteLine(sb.ToString());
            return 0;
        }

        private static int Strategies(Dictionary<string, string> o)
        {
            var t = Template(o);
            int rare = I(o, "rare", 500);
            var names = new[] { "greedy", "early_automation", "furnace_first", "tools_first", "greedy_nofuel", "fuel_heavy", "manual_only", "wasteful" };
            var sb = new StringBuilder("strategy,seed,finished,finish_min,first_purchase_min,first_collector_min,min_50pct,min_90pct,min_99pct,tank_full_min,tank_full_at_pct,auto_overall,auto_last_quarter,auto_last_hour,earned,spent\n");
            foreach (string n in names)
            {
                for (ulong s = 1; s <= 5; s++)
                {
                    var r = RunOne(s, rare, n, t);
                    sb.AppendLine(string.Join(",", n, s, r.Finished, F(r.FinishMinutes), F(r.FirstPurchaseMin), F(r.FirstCollectorMin), F(r.Min50Pct), F(r.Min90Pct), F(r.Min99Pct), F(r.TankFullMin),
                        F(r.TankFullAtProgressPercent), r.AutomationShareOverall.ToString("0.000", Inv), r.AutomationShareLastQuarter.ToString("0.000", Inv), r.AutomationShareLastHour.ToString("0.000", Inv),
                        r.TotalEarnedCredits.ToString("0", Inv), r.TotalSpentCredits.ToString("0", Inv)));
                }
            }

            File.WriteAllText(Path.Combine(_out, "strategies.csv"), sb.ToString());
            Console.WriteLine(sb.ToString());
            return 0;
        }

        private static double Pct(List<double> v, double p)
        {
            if (v.Count == 0)
            {
                return -1;
            }

            v.Sort();
            double idx = p * (v.Count - 1);
            int lo = (int)Math.Floor(idx);
            int hi = Math.Min(v.Count - 1, lo + 1);
            return v[lo] + (v[hi] - v[lo]) * (idx - lo);
        }

        private static int MonteCarlo(Dictionary<string, string> o)
        {
            var t = Template(o);
            int n = I(o, "runs", 300);
            int rare = I(o, "rare", 500);
            string strat = S(o, "strategy", "greedy");
            var results = new V2SimResult[n];
            Parallel.For(0, n, i =>
            {
                var rng = new DeterministicRandom(9000UL + (ulong)i);
                double skill = 0.8 + 0.4 * rng.NextDouble();
                results[i] = RunOne((ulong)(100 + i), rare, strat, t, null, skill);
            });
            var sb = new StringBuilder("run,seed,finished,finish_min,first_purchase_min,first_collector_min,min_50pct,tank_full_min,auto_last_quarter,auto_last_hour\n");
            for (int i = 0; i < n; i++)
            {
                var r = results[i];
                sb.AppendLine(string.Join(",", i, r.Seed, r.Finished, F(r.FinishMinutes), F(r.FirstPurchaseMin), F(r.FirstCollectorMin), F(r.Min50Pct), F(r.TankFullMin),
                    r.AutomationShareLastQuarter.ToString("0.000", Inv), r.AutomationShareLastHour.ToString("0.000", Inv)));
            }

            File.WriteAllText(Path.Combine(_out, "monte_carlo_" + strat + ".csv"), sb.ToString());
            var fin = results.Where(r => r.Finished).Select(r => r.FinishMinutes).ToList();
            var fp = results.Select(r => r.FirstPurchaseMin).Where(x => x >= 0).ToList();
            var fc = results.Select(r => r.FirstCollectorMin).Where(x => x >= 0).ToList();
            var aq = results.Select(r => r.AutomationShareLastQuarter).ToList();
            var ah = results.Select(r => r.AutomationShareLastHour).ToList();
            Console.WriteLine("runs={0} finished={1:P0} strategy={2}", n, (double)fin.Count / n, strat);
            Console.WriteLine("finish min: P10 {0:0} median {1:0} P90 {2:0}   (4-6h = 240-360 min)", Pct(fin, 0.1), Pct(fin, 0.5), Pct(fin, 0.9));
            Console.WriteLine("share of runs finishing in 240-360 min: {0:P0}", (double)fin.Count(m => m >= 240 && m <= 360) / n);
            Console.WriteLine("first purchase min: P10 {0:0.0} median {1:0.0} P90 {2:0.0}   (target 3-5)", Pct(fp, 0.1), Pct(fp, 0.5), Pct(fp, 0.9));
            Console.WriteLine("first collector min: P10 {0:0.0} median {1:0.0} P90 {2:0.0}   (target 45-60)", Pct(fc, 0.1), Pct(fc, 0.5), Pct(fc, 0.9));
            Console.WriteLine("automation share last quarter: P10 {0:P0} median {1:P0} P90 {2:P0}; last hour: median {3:P0}   (target 80-90%)", Pct(aq, 0.1), Pct(aq, 0.5), Pct(aq, 0.9), Pct(ah, 0.5));
            return 0;
        }

        // ================================================================================================
        // V2.1: three economy models (A/B/C), nine player strategies, 300+ runs per model, drone radius study
        // ================================================================================================

        /// <summary>The nine strategies of the V2.1 brief: name, purchase bias key, skill, greed (theta), patience, shop visit seconds.</summary>
        private static readonly (string Name, string Bias, double Skill, double Theta, double Patience, double Shop)[] Strategies21 =
        {
            ("tools_first", "tools_first", 1.0, 1.0, 150, 15),
            ("early_automation", "early_automation", 1.0, 1.0, 150, 15),
            ("furnace_first", "furnace_first", 1.0, 1.0, 150, 15),
            ("container_first", "container_first", 1.0, 1.0, 150, 15),
            ("mixed", "greedy", 1.0, 1.0, 150, 15),
            ("novice", "greedy", 0.7, 0.4, 60, 35),
            ("normal", "greedy", 0.9, 0.8, 120, 20),
            ("efficient", "greedy", 1.2, 1.5, 240, 10),
            ("wasteful", "wasteful", 0.9, 0.8, 120, 20),
        };

        private static V2SimConfig Strat(V2SimConfig tmpl, (string Name, string Bias, double Skill, double Theta, double Patience, double Shop) s, ulong seed)
        {
            var c = Clone(tmpl);
            c.Strategy = s.Bias;
            c.PlayerSkill = s.Skill;
            c.Theta = s.Theta;
            c.PatienceSec = s.Patience;
            c.ShopVisitSec = s.Shop;
            c.RunSeed = seed;
            return c;
        }

        private static V2SimResult RunWith(ulong seed, V2ShopCatalog cat, V2SimConfig cfg)
        {
            var world = V2WorldConfig.Default(seed);
            var summary = V2WorldGenerator.Summarize(V2WorldGenerator.Generate(world), world);
            return new V2EconomySim(world, summary, cat, cfg).Run();
        }

        private static V2ShopCatalog Scale(V2ShopCatalog c, double k)
        {
            foreach (var it in c.Items)
            {
                for (int i = 0; i < it.Prices.Length; i++)
                {
                    it.Prices[i] = Math.Max(1, (long)Math.Round(it.Prices[i] * k));
                }
            }

            return c;
        }

        private static string Tier(string id)
        {
            if (id.StartsWith("transporter") || id.StartsWith("dismantler"))
            {
                return "T4";
            }

            if (id.StartsWith("gravity") || id.StartsWith("collector"))
            {
                return "T3";
            }

            if (id.StartsWith("cutter") || id.StartsWith("container") || id == "compressor" || id.StartsWith("buoy"))
            {
                return "T2";
            }

            return "T1";
        }

        /// <summary>
        /// Model B ("tiered mining" / "incremental digging", Machinations community diagrams): no per-item tuning. Every line grows by
        /// the same factor per level and starts at its tier's base; tiers are a fixed ladder (x3.2 per tier) so higher equipment
        /// tiers overtake the starting income over time.
        /// </summary>
        private static V2ShopCatalog ModelB(double growth = 1.6)
        {
            // the same formula the game ships with (Core V2CatalogModel), before the two calibrated knobs are applied
            var raw = new V2TieredPrices { Growth = growth, AutomationFactor = 1.0, FirstCollectorPrice = (long)Math.Round(6100 * 1.6) };
            return V2CatalogModel.ApplyTiered(V2ShopCatalog.CreateHandTuned(), raw);
        }

        /// <summary>
        /// Model C (Pecorella, "The Math of Idle Games": buy by best income gain per cost; idle-balance timeToNext): every level is
        /// priced as payback x its marginal credits/s gain at the moment the model's player would buy it, with the payback target
        /// growing over the run (short early, long late), so each purchase is "worth it" for a similar share of the remaining time.
        /// Two fixed-point passes on seed 1, greedy. Levels the player never reaches keep model A's price.
        /// </summary>
        private static V2ShopCatalog ModelC(V2SimConfig tmpl, double paybackEarly = 150, double paybackLate = 1500, int passes = 2)
        {
            var c = V2ShopCatalog.CreateHandTuned();
            for (int pass = 0; pass < passes; pass++)
            {
                var cfg = Strat(tmpl, Strategies21[4], 1);
                var world = V2WorldConfig.Default(1);
                var summary = V2WorldGenerator.Summarize(V2WorldGenerator.Generate(world), world);
                var r = new V2EconomySim(world, summary, c, cfg).Run();
                double prevRate = 0;
                double end = Math.Max(1, r.FinishMinutes);
                foreach (var p in r.Log)
                {
                    double gain = Math.Max(0.01, p.CreditsPerSecAfter - prevRate);
                    prevRate = p.CreditsPerSecAfter;
                    double f = Math.Min(1.0, p.TimeSec / 60.0 / end);
                    double payback = paybackEarly + (paybackLate - paybackEarly) * f;
                    var it = c.Find(p.Item);
                    long priced = (long)Math.Round(gain * payback);
                    // keep prices increasing within a line and never more than 3x a jump from the previous level
                    long floor = p.Level > 1 ? (long)(it.Prices[p.Level - 2] * 1.15) : 100;
                    long ceil = p.Level > 1 ? it.Prices[p.Level - 2] * 3 : long.MaxValue;
                    it.Prices[p.Level - 1] = Math.Min(ceil, Math.Max(floor, priced));
                }

                foreach (var it in c.Items)
                {
                    // a first purchase must cost a few minutes of starting income (target 3–5 min), never pocket change
                    it.Prices[0] = Math.Max(it.Prices[0], FirstLevelFloor);
                    for (int i = 1; i < it.Prices.Length; i++)
                    {
                        if (it.Prices[i] <= it.Prices[i - 1])
                        {
                            it.Prices[i] = (long)Math.Ceiling(it.Prices[i - 1] * 1.15);
                        }
                    }
                }
            }

            return c;
        }

        private const long FirstLevelFloor = 560;

        private static V2ShopCatalog BuildModel(string m, V2SimConfig tmpl)
        {
            switch (m)
            {
                case "B": return ModelB();
                case "C": return ModelC(tmpl);
                case "S": return V2ShopCatalog.CreateDefault(); // the shipped catalog, no calibration
                default: return V2ShopCatalog.CreateHandTuned();
            }
        }

        private static V2ShopCatalog CloneCatalog(V2ShopCatalog src)
        {
            var c = V2ShopCatalog.CreateDefault();
            foreach (var it in c.Items)
            {
                var s = src.Find(it.Id);
                Array.Copy(s.Prices, it.Prices, it.Prices.Length);
            }

            return c;
        }

        /// <summary>Global price factor so the median first collector (normal player, 7 seeds) lands at <paramref name="targetMin"/>.</summary>
        private static double CalibrateScale(V2ShopCatalog baseCat, V2SimConfig tmpl, double targetMin)
        {
            double lo = 0.2, hi = 5.0;
            for (int it = 0; it < 14; it++)
            {
                double mid = Math.Sqrt(lo * hi);
                var cat = Scale(CloneCatalog(baseCat), mid);
                var firsts = new List<double>();
                var rs = new V2SimResult[7];
                Parallel.For(0, 7, i => rs[i] = RunWith((ulong)(500 + i), cat, Strat(tmpl, Strategies21[6], (ulong)(500 + i))));
                foreach (var r in rs)
                {
                    firsts.Add(r.FirstCollectorMin < 0 ? 999 : r.FirstCollectorMin);
                }

                double med = Pct(firsts, 0.5);
                if (med < targetMin)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            return Math.Sqrt(lo * hi);
        }

        /// <summary>Multiplies the prices of every automation line except the first collector (the door into automation).</summary>
        private static V2ShopCatalog ScaleAutomation(V2ShopCatalog c, double m)
        {
            foreach (var it in c.Items)
            {
                if (it.Category != V2ShopCategory.Automation)
                {
                    continue;
                }

                for (int i = it.Id == "collector_count" ? 1 : 0; i < it.Prices.Length; i++)
                {
                    it.Prices[i] = Math.Max(1, (long)Math.Round(it.Prices[i] * m));
                }

                for (int i = 1; i < it.Prices.Length; i++)
                {
                    it.Prices[i] = Math.Max(it.Prices[i], it.Prices[i - 1] + 1);
                }
            }

            return c;
        }

        private static void FixMonotonic(V2ShopCatalog c)
        {
            foreach (var it in c.Items)
            {
                for (int i = 1; i < it.Prices.Length; i++)
                {
                    it.Prices[i] = Math.Max(it.Prices[i], it.Prices[i - 1] + 1);
                }
            }
        }

        /// <summary>Price of the first collector so the median first drone of the normal player lands at <paramref name="targetMin"/>.</summary>
        private static long CalibrateDoor(V2ShopCatalog baseCat, V2SimConfig tmpl, double targetMin)
        {
            double lo = 300, hi = 2_000_000;
            for (int it = 0; it < 18; it++)
            {
                double mid = Math.Sqrt(lo * hi);
                var cat = CloneCatalog(baseCat);
                cat.Find("collector_count").Prices[0] = (long)mid;
                FixMonotonic(cat);
                var rs = new V2SimResult[9];
                Parallel.For(0, 9, i => rs[i] = RunWith((ulong)(500 + i), cat, Strat(tmpl, Strategies21[6], (ulong)(500 + i))));
                double med = Pct(rs.Select(r => r.FirstCollectorMin < 0 ? 999 : r.FirstCollectorMin).ToList(), 0.5);
                if (med < targetMin)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            return (long)Math.Sqrt(lo * hi);
        }

        /// <summary>Automation price factor so the median finish of the normal player lands at <paramref name="targetMin"/>.</summary>
        private static double CalibrateAutomation(V2ShopCatalog baseCat, V2SimConfig tmpl, double targetMin)
        {
            double lo = 0.3, hi = 30.0;
            for (int it = 0; it < 14; it++)
            {
                double mid = Math.Sqrt(lo * hi);
                var cat = ScaleAutomation(CloneCatalog(baseCat), mid);
                var rs = new V2SimResult[7];
                Parallel.For(0, 7, i => rs[i] = RunWith((ulong)(500 + i), cat, Strat(tmpl, Strategies21[6], (ulong)(500 + i))));
                double med = Pct(rs.Select(r => r.Finished ? r.FinishMinutes : 9999).ToList(), 0.5);
                if (med < targetMin)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            return Math.Sqrt(lo * hi);
        }

        private static int V21(Dictionary<string, string> o)
        {
            var tmpl = Template(o);
            int seeds = I(o, "seeds", 35);
            double target = D(o, "first-drone", 52);
            string only = S(o, "models", "A,B,C");
            var summary = new StringBuilder("model,scale,runs,finished_pct,finish_p10,finish_med,finish_p90,in_4_6h_pct,first_buy_med,first_drone_p10,first_drone_med,first_drone_p90,drone_45_60_pct,auto_last_hour_med,auto_last_quarter_med,last_buy_progress_med,last_buy_min_med,wallet_end_med,earned_med,rare_share_med,overflow_cr_med,wasteful_finish_med,novice_finish_med,efficient_finish_med\n");
            var runs = new StringBuilder("model,strategy,seed,finished,finish_min,first_purchase_min,first_collector_min,min_10pct,min_50pct,min_90pct,tank_full_min,tank_full_at_pct,auto_overall,auto_last_quarter,auto_last_hour,earned,spent,wallet_end,purchases,last_purchase_min,last_purchase_progress,rare_credits,overflow_credits\n");
            foreach (string m in only.Split(','))
            {
                var baseCat = BuildModel(m, tmpl);
                double k = 1.0, a = 1.0;
                long door = baseCat.Find("collector_count").Prices[0];
                for (int round = 0; round < (m == "S" ? 0 : 3); round++)
                {
                    // two knobs, alternated: the automation price factor sets the length, the price of the first collector
                    // (the door into automation) sets the first drone; every other price stays as the model built it
                    var withDoor = CloneCatalog(baseCat);
                    withDoor.Find("collector_count").Prices[0] = door;
                    a = CalibrateAutomation(withDoor, tmpl, D(o, "finish", 300));
                    door = CalibrateDoor(ScaleAutomation(CloneCatalog(baseCat), a), tmpl, target);
                }

                var cat = m == "S" ? CloneCatalog(baseCat) : ScaleAutomation(CloneCatalog(baseCat), a);
                cat.Find("collector_count").Prices[0] = door;
                FixMonotonic(cat);
                Console.WriteLine("model " + m + ": automation x" + a.ToString("0.000", Inv) + ", first collector " + door + " cr");
                File.WriteAllText(Path.Combine(_out, "v21_catalog_" + m + ".csv"), CatalogCsv(cat));
                WriteGolden(m, cat, tmpl);
                var list = new List<(string S, ulong Seed)>();
                foreach (var s in Strategies21)
                {
                    for (int i = 0; i < seeds; i++)
                    {
                        list.Add((s.Name, (ulong)(1000 + i)));
                    }
                }

                var res = new V2SimResult[list.Count];
                Parallel.For(0, list.Count, i =>
                {
                    var s = Array.Find(Strategies21, x => x.Name == list[i].S);
                    res[i] = RunWith(list[i].Seed, cat, Strat(tmpl, s, list[i].Seed));
                });
                for (int i = 0; i < res.Length; i++)
                {
                    var r = res[i];
                    runs.AppendLine(string.Join(",", m, list[i].S, list[i].Seed, r.Finished, F(r.FinishMinutes), F(r.FirstPurchaseMin), F(r.FirstCollectorMin), F(r.Min10Pct), F(r.Min50Pct), F(r.Min90Pct),
                        F(r.TankFullMin), F(r.TankFullAtProgressPercent), r.AutomationShareOverall.ToString("0.000", Inv), r.AutomationShareLastQuarter.ToString("0.000", Inv),
                        r.AutomationShareLastHour.ToString("0.000", Inv), r.TotalEarnedCredits.ToString("0", Inv), r.TotalSpentCredits.ToString("0", Inv), r.WalletAtEnd.ToString("0", Inv),
                        r.Purchases, F(r.LastPurchaseMin), F(r.LastPurchaseProgressPercent), r.RareCreditsEarned.ToString("0", Inv), r.OverflowCredits.ToString("0", Inv)));
                }

                var sensible = res.Where((r, i) => list[i].S != "wasteful" && list[i].S != "novice").ToList();
                var normal = res.Where((r, i) => list[i].S == "normal").ToList();
                List<double> Sel(IEnumerable<V2SimResult> rr, Func<V2SimResult, double> f) => rr.Select(f).Where(x => x >= 0).ToList();
                var fin = Sel(sensible.Where(r => r.Finished), r => r.FinishMinutes);
                var fd = Sel(normal, r => r.FirstCollectorMin);
                summary.AppendLine(string.Join(",", m, k.ToString("0.000", Inv), res.Length,
                    (100.0 * res.Count(r => r.Finished) / res.Length).ToString("0.0", Inv),
                    F(Pct(fin, 0.1)), F(Pct(fin, 0.5)), F(Pct(fin, 0.9)),
                    (100.0 * sensible.Count(r => r.Finished && r.FinishMinutes >= 240 && r.FinishMinutes <= 360) / Math.Max(1, sensible.Count)).ToString("0.0", Inv),
                    F(Pct(Sel(normal, r => r.FirstPurchaseMin), 0.5)), F(Pct(fd, 0.1)), F(Pct(fd, 0.5)), F(Pct(fd, 0.9)),
                    (100.0 * normal.Count(r => r.FirstCollectorMin >= 45 && r.FirstCollectorMin <= 60) / Math.Max(1, normal.Count)).ToString("0.0", Inv),
                    Pct(Sel(sensible, r => r.AutomationShareLastHour), 0.5).ToString("0.000", Inv), Pct(Sel(sensible, r => r.AutomationShareLastQuarter), 0.5).ToString("0.000", Inv),
                    F(Pct(Sel(normal, r => r.LastPurchaseProgressPercent), 0.5)), F(Pct(Sel(normal, r => r.LastPurchaseMin), 0.5)),
                    Pct(Sel(normal, r => r.WalletAtEnd), 0.5).ToString("0", Inv), Pct(Sel(normal, r => r.TotalEarnedCredits), 0.5).ToString("0", Inv),
                    Pct(Sel(normal, r => r.RareCreditsEarned / Math.Max(1, r.TotalEarnedCredits)), 0.5).ToString("0.000", Inv),
                    Pct(Sel(normal, r => r.OverflowCredits), 0.5).ToString("0", Inv),
                    F(Pct(Sel(res.Where((r, i) => list[i].S == "wasteful" && r.Finished), r => r.FinishMinutes), 0.5)),
                    F(Pct(Sel(res.Where((r, i) => list[i].S == "novice" && r.Finished), r => r.FinishMinutes), 0.5)),
                    F(Pct(Sel(res.Where((r, i) => list[i].S == "efficient" && r.Finished), r => r.FinishMinutes), 0.5))));
                Console.WriteLine("model " + m + " done, scale " + k.ToString("0.000", Inv));
            }

            File.WriteAllText(Path.Combine(_out, "v21_models_summary.csv"), summary.ToString());
            File.WriteAllText(Path.Combine(_out, "v21_runs.csv"), runs.ToString());
            Console.WriteLine(summary.ToString());
            return 0;
        }

        /// <summary>
        /// Measures the REAL drone code (Core V2DroneFleet on the real 100 000-ID field layout, the same code the Unity build runs)
        /// for a set of fleets: IDs and liters delivered per minute, search CPU cost and idle share. Also the start-radius study
        /// (45 / 60 / 75 / 100 m). Output: docs/economy/results/v21_drone_bench.csv.
        /// </summary>
        private static int DroneBench(Dictionary<string, string> o)
        {
            double minutes = D(o, "minutes", 20);
            var configs = new List<(string Name, string[] Buys, double StartRadius)>
            {
                ("radius45_1c", new[] { "collector_count" }, 45),
                ("radius60_1c", new[] { "collector_count" }, 60),
                ("radius75_1c", new[] { "collector_count" }, 75),
                ("radius100_1c", new[] { "collector_count" }, 100),
                ("radius45_3c", new[] { "collector_count", "collector_count", "collector_count" }, 45),
                ("radius75_3c", new[] { "collector_count", "collector_count", "collector_count" }, 75),
                ("mid_4c_1t", new[] { "collector_count", "collector_count", "collector_count", "collector_count", "transporter_count", "collector_radius", "collector_radius" }, 0),
                ("mid_4c_1t_cap", new[] { "collector_count", "collector_count", "collector_count", "collector_count", "transporter_count", "collector_radius", "collector_radius", "collector_capacity", "collector_capacity" }, 0),
                ("late_12c_10t_8d", null, 0),
            };
            var sb = new StringBuilder("config,start_radius_m,collectors,transporters,dismantlers,minutes,ids_per_min,liters_per_min,credits_per_min_base,ids_per_min_per_collector,searches,empty_search_pct,cpu_ms_per_tick,idle_collector_pct,reachable_ids\n");
            foreach (var c in configs)
            {
                var world = V2WorldConfig.Default(1);
                var g = new V2Game(world);
                if (c.StartRadius > 0)
                {
                    // the start radius is a catalog start value: emulate it by overriding the base stat block through a 1-level item
                    g.Catalog.Find("collector_radius").Effects[0][0].Value = c.StartRadius;
                }

                var field = V2FieldLayout.Build(g.World, g.Specs, V2FieldConfig.Default());
                g.Wallet.TryAdd(10_000_000_000L);
                var buys = c.Buys ?? LateBuys();
                foreach (var id in buys)
                {
                    g.TryBuy(id);
                }

                if (c.StartRadius > 0)
                {
                    // apply the emulated start radius
                    g.TryBuy("collector_radius");
                }

                int preclear = I(o, "preclear", 0);
                if (preclear > 0)
                {
                    // the player has already cleared the area around the airlock before the first drone arrives
                    var order = Enumerable.Range(0, field.Count).OrderBy(id => (double)field.X[id] * field.X[id] + field.Y[id] * field.Y[id] + field.Z[id] * field.Z[id]).Take(preclear);
                    foreach (int id in order)
                    {
                        g.Ledger.TryPickUp(id, 1);
                        g.Deliver(id, 1);
                    }
                }

                int burnedStart = g.Ledger.BurnedOriginals;
                long baseStart = g.Ledger.BaseCreditsBurnedCents;
                var fleet = new V2DroneFleet(g, field);
                double dt = 1.0 / 30.0;
                int ticks = (int)(minutes * 60 / dt);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                long idleTicks = 0, collectorTicks = 0;
                long litersBefore = 0;
                for (int i = 0; i < ticks; i++)
                {
                    fleet.Tick(dt);
                    g.Advance(dt);
                    foreach (var d in fleet.Collectors)
                    {
                        collectorTicks++;
                        if (d.State == V2DroneState.Idle && d.Load.Count == 0)
                        {
                            idleTicks++;
                        }
                    }
                }

                sw.Stop();
                double r = g.Stats[V2Stat.CollectorRadiusM];
                int reachable = 0;
                for (int id = 0; id < field.Count; id++)
                {
                    double d0 = Math.Sqrt((double)field.X[id] * field.X[id] + field.Y[id] * field.Y[id] + field.Z[id] * field.Z[id]);
                    if (d0 <= r)
                    {
                        reachable++;
                    }
                }

                _ = litersBefore;
                double ids = (g.Ledger.BurnedOriginals - burnedStart) / minutes;
                double liters = 0;
                for (int id = 0; id < g.Ledger.OriginalCount; id++)
                {
                    if (g.Ledger.StateOf(id) == V2PieceState.Burned)
                    {
                        liters += g.Specs[id].VolumeLiters;
                    }
                }

                reachable -= burnedStart;

                var probe = new V2EconomySim(g.World, V2WorldGenerator.Summarize(g.Specs, g.World), g.Catalog, new V2SimConfig());
                double model = probe.ProbeDroneIdsPerSec(g.Stats) * 60.0;
                Console.WriteLine("  model estimate ids/min " + model.ToString("0.0", Inv));
                sb.AppendLine(string.Join(",", c.Name + "|model=" + model.ToString("0.0", Inv), r.ToString("0", Inv), fleet.CollectorCount, fleet.TransporterCount, fleet.DismantlerCount, minutes.ToString("0", Inv),
                    ids.ToString("0.0", Inv), (liters / minutes).ToString("0", Inv), ((g.Ledger.BaseCreditsBurnedCents - baseStart) / 100.0 / minutes).ToString("0", Inv),
                    (ids / Math.Max(1, fleet.CollectorCount)).ToString("0.0", Inv), fleet.Searches, (100.0 * fleet.EmptySearches / Math.Max(1, fleet.Searches)).ToString("0.0", Inv),
                    (sw.Elapsed.TotalMilliseconds / ticks).ToString("0.000", Inv), (100.0 * idleTicks / Math.Max(1, collectorTicks)).ToString("0.0", Inv), reachable));
                Console.WriteLine(sb.ToString().Split('\n')[sb.ToString().Split('\n').Length - 2]);
            }

            File.WriteAllText(Path.Combine(_out, "v21_drone_bench" + S(o, "tag", "") + ".csv"), sb.ToString());
            return 0;
        }

        private static string[] LateBuys()
        {
            var l = new List<string>();
            for (int i = 0; i < 12; i++) { l.Add("collector_count"); }
            for (int i = 0; i < 10; i++) { l.Add("transporter_count"); }
            for (int i = 0; i < 8; i++) { l.Add("dismantler_count"); }
            for (int i = 0; i < 6; i++) { l.Add("collector_radius"); l.Add("collector_capacity"); l.Add("collector_speed"); l.Add("transporter_capacity"); l.Add("transporter_speed"); l.Add("dismantler_rate"); l.Add("dismantler_radius"); }
            return l.ToArray();
        }

        /// <summary>Golden path of the normal player on seed 1: per-minute timeline and purchase log (charts and the runtime comparison).</summary>
        private static void WriteGolden(string m, V2ShopCatalog cat, V2SimConfig tmpl)
        {
            var r = RunWith(1, cat, Strat(tmpl, Strategies21[6], 1));
            var sb = new StringBuilder("minute,cleared,progress_pct,wallet,earned,credits_per_min,ids_per_min,drone_ids_per_min,fuel_pct,drones\n");
            foreach (var s in r.Samples)
            {
                sb.AppendLine(string.Join(",", s.Minute.ToString("0", Inv), s.Cleared.ToString("0", Inv), s.ProgressPercent.ToString("0.00", Inv), s.CreditsWallet.ToString("0", Inv),
                    s.CreditsEarned.ToString("0", Inv), s.CreditsPerMin.ToString("0", Inv), s.IdsPerMin.ToString("0.0", Inv), s.DroneIdsPerMin.ToString("0.0", Inv),
                    s.FuelPercent.ToString("0.0", Inv), s.Drones));
            }

            File.WriteAllText(Path.Combine(_out, "v21_golden_" + m + "_timeline.csv"), sb.ToString());
            var pb = new StringBuilder("minute,item,level,price_credits,credits_per_sec_after\n");
            foreach (var p in r.Log)
            {
                pb.AppendLine(string.Join(",", (p.TimeSec / 60.0).ToString("0.0", Inv), p.Item, p.Level, p.PriceCredits, p.CreditsPerSecAfter.ToString("0.00", Inv)));
            }

            File.WriteAllText(Path.Combine(_out, "v21_golden_" + m + "_purchases.csv"), pb.ToString());
            PrintSummary(r);
        }

        /// <summary>
        /// Per-upgrade economics of the shipped catalog (normal player, 7 seeds): for every level the model player buys — price, effect,
        /// credits/min before and after, time to save up, payback, and for every line the change of the finish time when the line is
        /// removed from the shop ("leave one line out"). Output: v21_upgrade_levels.csv, v21_upgrade_lines.csv.
        /// </summary>
        private static int UpgradeImpact(Dictionary<string, string> o)
        {
            var tmpl = Template(o);
            int seeds = I(o, "seeds", 7);
            var cat = V2ShopCatalog.CreateDefault();
            var lv = new StringBuilder("seed,minute,progress_pct,item,level,price_credits,effect,credits_per_min_before,credits_per_min_after,delta_credits_per_min,save_up_min,payback_min\n");
            var baseFinish = new double[seeds];
            for (int s = 0; s < seeds; s++)
            {
                ulong seed = (ulong)(2000 + s);
                var r = RunWith(seed, cat, Strat(tmpl, Strategies21[6], seed));
                baseFinish[s] = r.FinishMinutes;
                double prev = 0;
                foreach (var p in r.Log)
                {
                    var it = cat.Find(p.Item);
                    double before = prev * 60, after = p.CreditsPerSecAfter * 60;
                    double delta = after - before;
                    string eff = string.Join(";", it.Effects[p.Level - 1].Select(e => e.Stat + "=" + e.Value.ToString(Inv)));
                    var sample = r.Samples.LastOrDefault(x => x.Minute <= p.TimeSec / 60.0);
                    lv.AppendLine(string.Join(",", seed, (p.TimeSec / 60.0).ToString("0.0", Inv), (sample != null ? sample.ProgressPercent : 0).ToString("0.00", Inv), p.Item, p.Level, p.PriceCredits,
                        "\"" + eff + "\"", before.ToString("0", Inv), after.ToString("0", Inv), delta.ToString("0", Inv),
                        (before > 0 ? p.PriceCredits / before : -1).ToString("0.0", Inv), (delta > 0 ? p.PriceCredits / delta : -1).ToString("0.0", Inv)));
                    prev = p.CreditsPerSecAfter;
                }
            }

            File.WriteAllText(Path.Combine(_out, "v21_upgrade_levels.csv"), lv.ToString());
            var lines = new StringBuilder("item,category,levels,total_price,finish_med_without_line_min,finish_med_with_min,finish_change_min\n");
            double withMed = Pct(baseFinish.ToList(), 0.5);
            var ids = cat.Items.Select(i => i.Id).ToList();
            var results = new double[ids.Count];
            Parallel.For(0, ids.Count, k =>
            {
                var c2 = V2ShopCatalog.CreateDefault();
                var item = c2.Find(ids[k]);
                for (int i = 0; i < item.Prices.Length; i++)
                {
                    item.Prices[i] = long.MaxValue / 4; // never affordable: the line is effectively removed
                }

                var fin = new List<double>();
                for (int s = 0; s < seeds; s++)
                {
                    ulong seed = (ulong)(2000 + s);
                    var r = RunWith(seed, c2, Strat(tmpl, Strategies21[6], seed));
                    fin.Add(r.Finished ? r.FinishMinutes : 14 * 60);
                }

                results[k] = Pct(fin, 0.5);
            });
            for (int k = 0; k < ids.Count; k++)
            {
                var it = cat.Find(ids[k]);
                lines.AppendLine(string.Join(",", it.Id, it.Category, it.MaxLevel, it.Prices.Sum(), results[k].ToString("0.0", Inv), withMed.ToString("0.0", Inv), (results[k] - withMed).ToString("0.0", Inv)));
            }

            File.WriteAllText(Path.Combine(_out, "v21_upgrade_lines.csv"), lines.ToString());
            Console.WriteLine(lines.ToString());
            return 0;
        }

        /// <summary>
        /// Evaluates an edited catalog (CSV with the columns of v21_catalog_*.csv: id, level, price_credits) with the nine strategies.
        /// This is how a designer sees the effect of a price change: edit the Catalog sheet, export it to CSV, run this mode.
        /// </summary>
        private static int LabEval(Dictionary<string, string> o)
        {
            var tmpl = Template(o);
            var cat = V2ShopCatalog.CreateDefault();
            if (o.TryGetValue("catalog", out string path))
            {
                foreach (var line in File.ReadAllLines(path).Skip(1))
                {
                    var cols = line.Split(',');
                    var it = cat.Find(cols[0]);
                    if (it != null && int.TryParse(cols[4], out int level) && long.TryParse(cols[5], out long price) && level >= 1 && level <= it.MaxLevel)
                    {
                        it.Prices[level - 1] = price;
                    }
                }
            }

            int seeds = I(o, "seeds", 15);
            var sb = new StringBuilder("strategy,finish_med,first_purchase_med,first_drone_med,auto_last_hour_med,last_buy_progress_med,finished_pct\n");
            foreach (var s in Strategies21)
            {
                var rs = new V2SimResult[seeds];
                Parallel.For(0, seeds, i => rs[i] = RunWith((ulong)(3000 + i), cat, Strat(tmpl, s, (ulong)(3000 + i))));
                List<double> Sel(Func<V2SimResult, double> f) => rs.Select(f).Where(x => x >= 0).ToList();
                sb.AppendLine(string.Join(",", s.Name, F(Pct(Sel(r => r.Finished ? r.FinishMinutes : -1), 0.5)), F(Pct(Sel(r => r.FirstPurchaseMin), 0.5)),
                    F(Pct(Sel(r => r.FirstCollectorMin), 0.5)), Pct(Sel(r => r.AutomationShareLastHour), 0.5).ToString("0.000", Inv),
                    F(Pct(Sel(r => r.LastPurchaseProgressPercent), 0.5)), (100.0 * rs.Count(r => r.Finished) / seeds).ToString("0", Inv)));
            }

            File.WriteAllText(Path.Combine(_out, "v21_lab_eval.csv"), sb.ToString());
            Console.WriteLine(sb.ToString());
            return 0;
        }

        private static string CatalogCsv(V2ShopCatalog cat)
        {
            var sb = new StringBuilder("id,category,name_en,name_ru,level,price_credits,requires,effects\n");
            foreach (var it in cat.Items)
            {
                for (int l = 0; l < it.Prices.Length; l++)
                {
                    var eff = string.Join(";", it.Effects[l].Select(e => e.Stat + "=" + e.Value.ToString(Inv)));
                    sb.AppendLine(string.Join(",", it.Id, it.Category, "\"" + it.NameEn + "\"", "\"" + it.NameRu + "\"", l + 1, it.Prices[l],
                        it.RequiresItem == null ? "" : it.RequiresItem + ">=" + it.RequiresLevel, "\"" + eff + "\""));
                }
            }

            return sb.ToString();
        }

        private static int FieldSweep(Dictionary<string, string> o)
        {
            var sb = new StringBuilder("volume_m3,length_m,finish_min,first_purchase_min,first_collector_min,auto_last_quarter\n");
            foreach (double vol in new[] { 2e6, 4e6, 8e6, 16e6, 32e6 })
            {
                foreach (double len in new[] { 150.0, 300.0, 450.0 })
                {
                    var t = Template(o);
                    t.FieldVolumeM3 = vol;
                    t.FieldLengthM = len;
                    var r = RunOne(1, 500, "greedy", t);
                    sb.AppendLine(string.Join(",", vol.ToString("0", Inv), len.ToString("0", Inv), F(r.FinishMinutes), F(r.FirstPurchaseMin), F(r.FirstCollectorMin), r.AutomationShareLastQuarter.ToString("0.000", Inv)));
                }
            }

            File.WriteAllText(Path.Combine(_out, "field_sweep.csv"), sb.ToString());
            Console.WriteLine(sb.ToString());
            return 0;
        }
    }
}
