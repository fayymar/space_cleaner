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
