using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2.Sim
{
    /// <summary>Player behaviours of the V2.2 economy study (prompt 15.5).</summary>
    public enum V2SimStrategy
    {
        Normal = 0,
        Novice = 1,
        Efficient = 2,
        ToolFocused = 3,
        AutomationFocused = 4,
        Suboptimal = 5,
        // V2.3 study (owner list): backpack first, furnace yield first, gravity collector first, and a player who leaves the
        // rare finds alone (they never pick them up themselves; drones still may)
        BackpackFirst = 6,
        YieldFirst = 7,
        GravityFirst = 8,
        NoRares = 9,
    }

    /// <summary>
    /// Behaviour model of the simulated player (calibration parameters, documented in docs/V22_ECONOMY.md). The rules themselves —
    /// field, ledger, furnace, shop, drones, buoys, containers — are the game's own Core code; only the player's hands and eyes
    /// are modelled here (how long an aim, a click or a manoeuvre takes).
    /// </summary>
    public sealed class V2SimConfig
    {
        /// <summary>Base jetpack cruise speed with boost (V1 flight model: 6 m/s x 2.2).</summary>
        public double CruiseMps = 13.2;
        /// <summary>Effective speed when moving between neighbouring objects (accelerate, brake, turn, aim).</summary>
        public double LocalMps = 2.5;
        /// <summary>Aim + click of the Robo Hand per object (the pickup itself is instant).</summary>
        public double HandActSec = 1.0;
        public double MagnetAimSec = 0.8;
        /// <summary>Share of the sphere of magnet range a skilled aim covers (cone of ~25 degrees, aimed at clusters).</summary>
        public double MagnetConeShare = 0.14;
        public double NetAimSec = 0.9;
        public double NetFlightMps = 30;
        /// <summary>Gravity collector: how fast the player sweeps through the field while holding the button.</summary>
        public double GravitySweepMps = 2.5;
        public double GrabberAimSec = 1.0;
        public double UnloadSec = 3.0;
        /// <summary>Walking to the terminal, reading, buying and back to the airlock (only on visits with a purchase).</summary>
        public double ShopVisitSec = 18;
        public double AirlockSec = 6;
        /// <summary>Oxygen kept for the way back (seconds of air at the moment of turning home), plus a margin factor on the flight.</summary>
        public double OxygenReserveSec = 12;
        public double ReturnMargin = 1.25;
        /// <summary>Strategy scales: action time multiplier and share of idle time (breaks, looking around).</summary>
        public double ActScale = 1.0;
        public double IdleShare = 0.05;
        public double MaxHours = 12;
        /// <summary>Simulation step for the world (drones, buoys, clock) in seconds.</summary>
        public double WorldStep = 1.0;
        /// <summary>V2.3: the field to simulate (layout version and size layers); null = the game's current field.</summary>
        public V2FieldConfig Field;

        public V2SimConfig Clone() => (V2SimConfig)MemberwiseClone();

        public static V2SimConfig For(V2SimStrategy s)
        {
            var c = new V2SimConfig();
            switch (s)
            {
                case V2SimStrategy.Novice:
                    c.ActScale = 1.45;
                    c.LocalMps = 2.3;
                    c.IdleShare = 0.15;
                    c.OxygenReserveSec = 30;
                    break;
                case V2SimStrategy.Efficient:
                    c.ActScale = 0.8;
                    c.LocalMps = 3.6;
                    c.IdleShare = 0.02;
                    c.OxygenReserveSec = 8;
                    break;
                case V2SimStrategy.Suboptimal:
                    c.ActScale = 1.15;
                    c.IdleShare = 0.08;
                    break;
            }

            return c;
        }
    }

    /// <summary>One purchase in the run's log.</summary>
    public sealed class V2SimPurchase
    {
        public string Item;
        public int Level;
        public long PriceCredits;
        public double Minute;
        public double ClearedPercent;
        /// <summary>Credits per minute in the 10 minutes before and after the purchase (payback estimate).</summary>
        public double IncomeBefore, IncomeAfter;
    }

    /// <summary>Everything one simulated run reports (one CSV row plus time series).</summary>
    public sealed class V2SimResult
    {
        public string Variant;
        public V2SimStrategy Strategy;
        public ulong Seed;
        public bool Finished;
        public bool DeadEnd;
        public string DeadEndReason;
        public double FinishMinutes = -1;
        public double FirstPurchaseMinutes = -1;
        public double MagnetMinutes = -1, NetMinutes = -1, GravityMinutes = -1, GrabberMinutes = -1;
        public double CollectorMinutes = -1, TransporterMinutes = -1, HeavyMinutes = -1, BuoyMinutes = -1, ContainerMinutes = -1;
        public double TankFullMinutes = -1;
        /// <summary>V2.3 start metrics: first object taken, backpack first full, first delivery at the furnace (minutes).</summary>
        public double FirstPickupMinutes = -1, FirstFullMinutes = -1, FirstDeliveryMinutes = -1;
        public double LastPurchaseMinutes = -1;
        public double LastPurchaseClearedPercent = -1;
        public double LongestPurchaseGapMinutes;
        public long CreditsEarned, CreditsSpent, CreditsLeft, RareBonusCredits, OverflowCredits;
        public int Purchases;
        public int ManualOriginals, AutomatedOriginals;
        /// <summary>Automation share of the originals finished in the last 60 minutes of the run.</summary>
        public double LateAutomationShare;
        public double[] AutomationShareByHour = new double[V2Game.HourBuckets];
        /// <summary>Per 10-minute bucket: credits earned, credits spent, originals cleared (cumulative %), automation share.</summary>
        public readonly List<double[]> Timeline = new List<double[]>();
        public readonly List<V2SimPurchase> Log = new List<V2SimPurchase>();
        public double[] DroneIdleShare = new double[3];
        public long PlayerOriginalsByTool0, PlayerOriginalsByTool1, PlayerOriginalsByTool2, PlayerOriginalsByTool3, PlayerOriginalsByTool4;
    }

    /// <summary>
    /// V2.2 economy simulator: a discrete-event model of one player in the REAL field (100 000 placed objects, the game's ledger,
    /// furnace, shop catalog, drone fleet, buoys and containers from Core). The player flies out from the furnace, collects with
    /// the best owned tool (Robo Hand, electromagnet, impulse net, gravity collector, industrial grabber), returns before the oxygen
    /// runs out or when the holds are full, delivers, and buys by a strategy. Drones, buoys and containers run their own Core code
    /// on the same clock, so automation share, idle time and the last-percent cleanup emerge from the same rules as in the game.
    /// Deterministic for (catalog, strategy, seed, config).
    /// </summary>
    public sealed class V2EconomySim
    {
        private const int PlayerOwner = 1;
        private const int GravityHold = 1;
        private const int GrabberHold = 3;

        private readonly V2Game _g;
        private readonly V2FieldLayout _f;
        private readonly V2BuoyField _buoys;
        private readonly V2ContainerField _containers;
        private readonly V2DroneFleet _fleet;
        private readonly V2SimConfig _c;
        private readonly V2SimStrategy _s;
        private readonly DeterministicRandom _rng;
        private readonly V2SimResult _r = new V2SimResult();

        private float _px, _py, _pz;
        private double _oxygen;
        private readonly List<int> _backpack = new List<int>();
        private readonly List<int> _gravity = new List<int>();
        private readonly List<int> _grabber = new List<int>();
        private readonly List<int> _scratch = new List<int>();
        private double _worldDebt;
        private double _lastPurchaseAt;
        private double _bucketCredits, _bucketSpent;
        private int _bucketManual, _bucketAuto;
        private double _nextBucket = 600;
        private readonly List<double> _incomeHistory = new List<double>(); // credits per 10-minute bucket
        private readonly Dictionary<int, int> _toolOf = new Dictionary<int, int>();
        private readonly long[] _byTool = new long[5];
        private int _idleTrips;

        // search scratch
        private readonly Func<int, bool> _accept;
        private V2SizeClass _qMax;
        private bool _qMetalOnly;

        private V2EconomySim(V2ShopCatalog catalog, V2SimStrategy strategy, ulong seed, V2SimConfig config, int totalCount)
        {
            var world = V2WorldConfig.Default(seed);
            if (totalCount > 0 && totalCount != world.TotalCount)
            {
                ScaleWorld(world, totalCount);
            }

            _g = new V2Game(world, 0, catalog);
            _f = V2FieldLayout.Build(world, _g.Specs, config?.Field ?? V2FieldConfig.Default()); // V2.3: layout variants for the studies
            _f.BindLedger(_g.Ledger);
            _buoys = new V2BuoyField(_g, _f);
            _containers = new V2ContainerField(_g);
            _fleet = new V2DroneFleet(_g, _f, _buoys, _containers);
            _c = config ?? V2SimConfig.For(strategy);
            _s = strategy;
            _rng = DeterministicRandom.Derive(seed, 0x51A2B3C4UL + (ulong)strategy);
            _accept = Accept;
            _r.Strategy = strategy;
            _r.Seed = seed;
            _px = _f.Config.FurnaceX;
            _py = _f.Config.FurnaceY;
            _pz = _f.Config.FurnaceZ;
        }

        /// <summary>QA helper: proportionally smaller worlds for fast tests (the real game is always 100 000).</summary>
        public static void ScaleWorld(V2WorldConfig cfg, int total)
        {
            var weights = new long[cfg.Categories.Count];
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = cfg.Categories[i].Count;
            }

            long[] counts = V2Units.Apportion(total, weights, true);
            for (int i = 0; i < weights.Length; i++)
            {
                cfg.Categories[i].Count = (int)counts[i];
            }

            cfg.RareCount = Math.Max(4, (int)((long)cfg.RareCount * total / cfg.TotalCount));
            cfg.TotalCount = total;
            cfg.FuelTankCapacityMilli = -1;
        }

        public static V2SimResult Run(V2ShopCatalog catalog, V2SimStrategy strategy, ulong seed, V2SimConfig config = null, int totalCount = 0)
        {
            var sim = new V2EconomySim(catalog, strategy, seed, config, totalCount);
            sim.RunLoop();
            sim._r.Variant = catalog.BalanceVersion;
            return sim._r;
        }

        private double Now => _g.PlaySeconds;
        private V2StatBlock St => _g.Stats;
        private double Act(double sec) => sec * _c.ActScale;

        // ------------------------------------------------------------------ world clock

        /// <summary>The player spends <paramref name="sec"/> seconds; the world (drones, buoys, clock, oxygen) runs with it.</summary>
        private void Spend(double sec, bool outside)
        {
            if (!(sec > 0))
            {
                return;
            }

            sec *= 1.0 + _c.IdleShare;
            if (outside)
            {
                _oxygen -= sec;
            }

            _worldDebt += sec;
            while (_worldDebt >= _c.WorldStep)
            {
                StepWorld(_c.WorldStep);
                _worldDebt -= _c.WorldStep;
            }
        }

        private long _bucketEarnedAt;
        private int _bucketManualAt, _bucketAutoAt;

        private void StepWorld(double dt)
        {
            _buoys.Tick(dt);
            _fleet.Tick(dt);
            _g.Advance(dt);
            // bucket totals from the cumulative counters (the player's own deliveries happen outside this step)
            _bucketCredits = (_g.Wallet.TotalEarnedCents - _bucketEarnedAt) / 100.0;
            _bucketManual = _g.ManualOriginalsBurned - _bucketManualAt;
            _bucketAuto = _g.AutomatedOriginalsBurned - _bucketAutoAt;
            if (_g.Tank.IsFull && _r.TankFullMinutes < 0)
            {
                _r.TankFullMinutes = Now / 60.0;
            }

            if (Now >= _nextBucket)
            {
                double cleared = 100.0 * _g.Ledger.BurnedOriginals / _g.Ledger.OriginalCount;
                int n = _bucketManual + _bucketAuto;
                _r.Timeline.Add(new[] { _nextBucket / 60.0, _bucketCredits, _bucketSpent, cleared, n > 0 ? (double)_bucketAuto / n : 0,
                    _g.ManualOriginalsBurned, _g.AutomatedOriginalsBurned, _g.Wallet.WholeCredits });
                _incomeHistory.Add(_bucketCredits);
                _bucketEarnedAt = _g.Wallet.TotalEarnedCents;
                _bucketManualAt = _g.ManualOriginalsBurned;
                _bucketAutoAt = _g.AutomatedOriginalsBurned;
                _bucketSpent = 0;
                _nextBucket += 600;
            }
        }

        // ------------------------------------------------------------------ main loop

        private void RunLoop()
        {
            double limit = _c.MaxHours * 3600;
            double lastProgressAt = 0;
            int lastBurned = 0;
            _oxygen = St[V2Stat.OxygenSec];
            while (Now < limit)
            {
                if (_g.Endgame.State == V2EndState.Ready)
                {
                    _r.Finished = true;
                    _r.FinishMinutes = Now / 60.0;
                    break;
                }

                Shop();
                PlaceEquipment();
                int got = Trip();
                if (got == 0)
                {
                    _idleTrips++;
                    if (_idleTrips > 3)
                    {
                        // nothing the player can take: let the automation work (and keep buying) instead of spinning
                        Spend(30, false);
                    }
                }
                else
                {
                    _idleTrips = 0;
                }

                if (_g.Ledger.BurnedOriginals > lastBurned)
                {
                    lastBurned = _g.Ledger.BurnedOriginals;
                    lastProgressAt = Now;
                }
                else if (Now - lastProgressAt > 1800)
                {
                    _r.DeadEnd = true;
                    _r.DeadEndReason = DescribeStall();
                    break;
                }
            }

            Finish();
        }

        private string DescribeStall()
        {
            var alive = _f.AliveBySize();
            return "no progress for 30 min: free S/M/L/H = " + alive[0] + "/" + alive[1] + "/" + alive[2] + "/" + alive[3]
                   + ", credits " + _g.Wallet.WholeCredits;
        }

        private void Finish()
        {
            var w = _g.Wallet;
            _r.CreditsEarned = w.TotalEarnedCents / 100;
            _r.CreditsSpent = w.TotalSpentCents / 100;
            _r.CreditsLeft = w.WholeCredits;
            _r.RareBonusCredits = _g.RareBonusPaidCents / 100;
            _r.OverflowCredits = _g.OverflowCreditsCents / 100;
            _r.Purchases = _g.Shop.TotalPurchases;
            _r.ManualOriginals = _g.ManualOriginalsBurned;
            _r.AutomatedOriginals = _g.AutomatedOriginalsBurned;
            for (int h = 0; h < V2Game.HourBuckets; h++)
            {
                int n = _g.ManualByHour[h] + _g.AutomatedByHour[h];
                _r.AutomationShareByHour[h] = n > 0 ? (double)_g.AutomatedByHour[h] / n : -1;
            }

            // last 60 minutes: cumulative player / automation counts now minus those one hour before the end
            double manualThen = 0, autoThen = 0;
            for (int i = _r.Timeline.Count - 1; i >= 0; i--)
            {
                if (_r.Timeline[i][0] <= Now / 60.0 - 60.0)
                {
                    manualThen = _r.Timeline[i][5];
                    autoThen = _r.Timeline[i][6];
                    break;
                }
            }

            double manual = _g.ManualOriginalsBurned - manualThen, auto = _g.AutomatedOriginalsBurned - autoThen;
            _r.LateAutomationShare = manual + auto > 0 ? auto / (manual + auto) : 0;
            _r.DroneIdleShare = _fleet.IdleShare();
            _r.PlayerOriginalsByTool0 = _byTool[0];
            _r.PlayerOriginalsByTool1 = _byTool[1];
            _r.PlayerOriginalsByTool2 = _byTool[2];
            _r.PlayerOriginalsByTool3 = _byTool[3];
            _r.PlayerOriginalsByTool4 = _byTool[4];
            foreach (var p in _r.Log)
            {
                p.IncomeAfter = IncomeAround(p.Minute, +1);
            }
        }

        private double IncomeAround(double minute, int dir)
        {
            int bucket = (int)(minute / 10.0) + (dir > 0 ? 1 : -1);
            return bucket >= 0 && bucket < _incomeHistory.Count ? _incomeHistory[bucket] / 10.0 : 0;
        }

        // ------------------------------------------------------------------ shopping

        private double Weight(V2ShopItem it) => Weight(it, _g.Shop.LevelOf(it.Id), _s);

        /// <summary>
        /// The purchase the strategy wants next (the cheapest by price / weight among available lines), or null when nothing is left.
        /// Shared with the Unity autoplayer so the game run follows the same plan as the model.
        /// </summary>
        public static V2ShopItem Wanted(V2Game g, V2SimStrategy strategy)
        {
            V2ShopItem pick = null;
            double best = double.MaxValue;
            foreach (var it in g.Catalog.Items)
            {
                long cents = g.Catalog.NextPriceCents(it, g.Shop);
                if (cents < 0 || !g.Catalog.PrerequisiteMet(it, g.Shop))
                {
                    continue;
                }

                if (it.Id.StartsWith("transporter", StringComparison.Ordinal) && g.Stats[V2Stat.ContainerCount] == 0 && g.Stats[V2Stat.BuoyCount] == 0)
                {
                    continue;
                }

                double score = cents / Weight(it, g.Shop.LevelOf(it.Id), strategy);
                if (score < best)
                {
                    best = score;
                    pick = it;
                }
            }

            return pick;
        }

        private static double Weight(V2ShopItem it, int level, V2SimStrategy strategy)
        {
            bool unlock = it.Effects[0][0].Stat == V2Stat.MagnetUnlocked || it.Effects[0][0].Stat == V2Stat.NetUnlocked
                          || it.Effects[0][0].Stat == V2Stat.GravityUnlocked || it.Effects[0][0].Stat == V2Stat.GrabberUnlocked;
            switch (strategy)
            {
                case V2SimStrategy.ToolFocused:
                    return it.Category == V2ShopCategory.Tools ? (unlock && level == 0 ? 4.0 : 2.0)
                        : it.Category == V2ShopCategory.Gear ? 1.3 : it.Category == V2ShopCategory.Furnace ? 0.8 : 0.35;
                case V2SimStrategy.AutomationFocused:
                    return it.Category == V2ShopCategory.Automation ? 3.0 : it.Category == V2ShopCategory.Equipment ? 2.0
                        : it.Category == V2ShopCategory.Gear ? 1.0 : unlock && level == 0 ? 1.2 : 0.7;
                case V2SimStrategy.Efficient:
                    if (it.Id == "collector_count" && level == 0)
                    {
                        return 3.0;
                    }

                    return unlock && level == 0 ? 3.5 : it.Category == V2ShopCategory.Furnace ? 1.6 : it.Category == V2ShopCategory.Gear ? 1.3
                        : it.Category == V2ShopCategory.Automation ? 1.4 : 1.0;
                case V2SimStrategy.Novice:
                    return 1.0;
                case V2SimStrategy.BackpackFirst:
                    return it.Id.StartsWith("backpack", StringComparison.Ordinal) ? 4.0 : Weight(it, level, V2SimStrategy.Normal);
                case V2SimStrategy.YieldFirst:
                    return it.Category == V2ShopCategory.Furnace ? 4.0 : Weight(it, level, V2SimStrategy.Normal);
                case V2SimStrategy.GravityFirst:
                    return it.Id.StartsWith("gravity", StringComparison.Ordinal) ? (unlock && level == 0 ? 6.0 : 3.0) : Weight(it, level, V2SimStrategy.Normal);
                default:
                    if (it.Id == "collector_count" && level == 0)
                    {
                        return 3.0;
                    }

                    return unlock && level == 0 ? 2.5 : it.Category == V2ShopCategory.Gear ? 1.3
                        : it.Category == V2ShopCategory.Furnace ? 1.1 : it.Category == V2ShopCategory.Automation ? 1.2 : 1.0;
            }
        }

        /// <summary>An upgrade that cannot help right now is never bought (except by the sub-optimal player).</summary>
        private bool Useful(V2ShopItem it)
        {
            if (_s == V2SimStrategy.Suboptimal)
            {
                return true;
            }

            // oxygen beyond what the way out and back needs, and the jetpack once flights are short, still help; keep simple
            if (it.Id.StartsWith("transporter", StringComparison.Ordinal) && _containers.Owned == 0 && _buoys.Owned == 0)
            {
                return false;
            }

            return true;
        }

        private void Shop()
        {
            bool bought = false;
            for (int guard = 0; guard < 40; guard++)
            {
                V2ShopItem pick = null;
                double best = double.MaxValue;
                var affordable = new List<V2ShopItem>();
                foreach (var it in _g.Catalog.Items)
                {
                    long cents = _g.Catalog.NextPriceCents(it, _g.Shop);
                    if (cents < 0 || !_g.Catalog.PrerequisiteMet(it, _g.Shop) || !Useful(it))
                    {
                        continue;
                    }

                    if (cents <= _g.Wallet.CreditsCents)
                    {
                        affordable.Add(it);
                    }

                    double score = cents / Weight(it);
                    if (score < best)
                    {
                        best = score;
                        pick = it;
                    }
                }

                if (_s == V2SimStrategy.Suboptimal || _s == V2SimStrategy.Novice)
                {
                    // the sub-optimal player buys at random among what it can afford; the novice buys the cheapest affordable item
                    if (affordable.Count == 0)
                    {
                        break;
                    }

                    if (_s == V2SimStrategy.Suboptimal)
                    {
                        pick = affordable[_rng.Range(0, affordable.Count)];
                    }
                    else
                    {
                        affordable.Sort((a, b) => _g.Catalog.NextPriceCents(a, _g.Shop).CompareTo(_g.Catalog.NextPriceCents(b, _g.Shop)));
                        pick = affordable[0];
                    }
                }

                if (pick == null || _g.Catalog.NextPriceCents(pick, _g.Shop) > _g.Wallet.CreditsCents)
                {
                    break; // save up for the wanted item
                }

                int level = _g.Shop.LevelOf(pick.Id);
                long price = _g.Catalog.NextPriceCents(pick, _g.Shop) / 100;
                if (_g.TryBuy(pick.Id) != V2PurchaseResult.Ok)
                {
                    break;
                }

                bought = true;
                _bucketSpent += price;
                double minute = Now / 60.0;
                if (_r.FirstPurchaseMinutes < 0)
                {
                    _r.FirstPurchaseMinutes = minute;
                }

                if (_lastPurchaseAt > 0 || _r.Log.Count > 0)
                {
                    _r.LongestPurchaseGapMinutes = Math.Max(_r.LongestPurchaseGapMinutes, minute - _lastPurchaseAt / 60.0);
                }

                _lastPurchaseAt = Now;
                double cleared = 100.0 * _g.Ledger.BurnedOriginals / _g.Ledger.OriginalCount;
                _r.LastPurchaseMinutes = minute;
                _r.LastPurchaseClearedPercent = cleared;
                _r.Log.Add(new V2SimPurchase { Item = pick.Id, Level = level + 1, PriceCredits = price, Minute = minute, ClearedPercent = cleared, IncomeBefore = IncomeAround(minute, -1) });
                Mark(pick.Id, minute);
            }

            if (bought)
            {
                Spend(_c.ShopVisitSec, false);
            }
        }

        private void Mark(string id, double minute)
        {
            void Set(ref double field)
            {
                if (field < 0)
                {
                    field = minute;
                }
            }

            switch (id)
            {
                case "magnet": Set(ref _r.MagnetMinutes); break;
                case "net": Set(ref _r.NetMinutes); break;
                case "gravity": Set(ref _r.GravityMinutes); break;
                case "grabber": Set(ref _r.GrabberMinutes); break;
                case "collector_count": Set(ref _r.CollectorMinutes); break;
                case "transporter_count": Set(ref _r.TransporterMinutes); break;
                case "heavy_count": Set(ref _r.HeavyMinutes); break;
                case "buoy_count": Set(ref _r.BuoyMinutes); break;
                case "container_count": Set(ref _r.ContainerMinutes); break;
            }
        }

        // ------------------------------------------------------------------ equipment placement

        /// <summary>
        /// Anchors storage containers around the ship at about half the collectors' radius (so collectors use them and transporters
        /// empty them), keeping one on the tow line while there are no transporters; places buoys in the richest metal patches nearby
        /// and moves a buoy whose patch is used up.
        /// </summary>
        private void PlaceEquipment()
        {
            var items = _containers.Items;
            bool haveTransport = St[V2Stat.TransporterCount] > 0;
            for (int i = 0; i < items.Count; i++)
            {
                var c = items[i];
                bool tow = i == 0 && !haveTransport;
                if (tow)
                {
                    _containers.SetMode(c, V2ContainerMode.Towed);
                    continue;
                }

                if (!haveTransport)
                {
                    continue; // nobody would empty an anchored container: the extra ones stay parked at the furnace
                }

                if (c.Mode != V2ContainerMode.Anchored)
                {
                    double ang = i * 2.399963; // golden angle around the ship
                    float rad = (float)Math.Max(40, St[V2Stat.CollectorRadiusM] * 0.55);
                    _containers.SetPosition(c, (float)(Math.Cos(ang) * rad), (float)(Math.Sin(ang) * rad), (float)((i % 3 - 1) * 20));
                    _containers.SetMode(c, V2ContainerMode.Anchored);
                }
            }

            foreach (var b in _buoys.Buoys)
            {
                bool depleted = b.Placed && b.PiecesCaptured > 0 && b.Count == 0 && b.SearchCooldown > 0.5;
                if (!b.Placed || depleted)
                {
                    // the next metal-rich spot: the nearest free metal object a bit away from the ship, in a direction per buoy
                    double ang = b.Index * 1.7 + Now / 900.0;
                    float rad = (float)(45 + (Now / 3600.0) * 25);
                    float x = (float)(Math.Cos(ang) * rad), y = (float)(Math.Sin(ang) * rad), z = (float)((b.Index % 3 - 1) * 15);
                    _qMax = V2SizeClass.Medium;
                    _qMetalOnly = true;
                    int id = _f.Nearest(x, y, z, 120f, _accept, V2SizeClass.Small, V2SizeClass.Medium);
                    if (id >= 0)
                    {
                        _buoys.Place(_f.X[id], _f.Y[id], _f.Z[id], b.Index);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ one trip out of the airlock

        private bool Accept(int id)
        {
            var l = _g.Ledger;
            return l.StateOf(id) == V2PieceState.InWorld && l.SizeOf(id) <= _qMax && (!_qMetalOnly || l.IsMetal(id))
                   && (_s != V2SimStrategy.NoRares || l.RareOf(id) == V2Rare.None);
        }

        private int Room => (int)St[V2Stat.BackpackCap] - _backpack.Count + TowRoom;

        private int TowRoom
        {
            get
            {
                var t = _containers.Towed;
                return t != null ? _containers.Free(t) : 0;
            }
        }

        private double DistToFurnace() => Dist(_px, _py, _pz, _f.Config.FurnaceX, _f.Config.FurnaceY, _f.Config.FurnaceZ);

        private static double Dist(float ax, float ay, float az, float bx, float by, float bz)
        {
            double dx = ax - bx, dy = ay - by, dz = az - bz;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        private double Cruise => _c.CruiseMps * St[V2Stat.JetpackSpeedK];
        private double Local => _c.LocalMps * Math.Sqrt(St[V2Stat.JetpackSpeedK]);

        private bool MustReturn() => _oxygen <= _c.OxygenReserveSec + DistToFurnace() / Cruise * _c.ReturnMargin;

        /// <summary>The biggest size class any owned tool can take (drives where the player goes).</summary>
        private V2SizeClass PlayerMaxSize()
        {
            var m = St.Size(V2Stat.HandMaxSize);
            if (St[V2Stat.MagnetUnlocked] > 0 && St.Size(V2Stat.MagnetMaxSize) > m)
            {
                m = St.Size(V2Stat.MagnetMaxSize);
            }

            if (St[V2Stat.NetUnlocked] > 0 && St.Size(V2Stat.NetMaxSize) > m)
            {
                m = St.Size(V2Stat.NetMaxSize);
            }

            if (St[V2Stat.GravityUnlocked] > 0 && St.Size(V2Stat.GravityMaxSize) > m)
            {
                m = St.Size(V2Stat.GravityMaxSize);
            }

            if (St[V2Stat.GrabberUnlocked] > 0 && St.Size(V2Stat.GrabberMaxSize) > m)
            {
                m = St.Size(V2Stat.GrabberMaxSize);
            }

            return m;
        }

        private int Trip()
        {
            _oxygen = St[V2Stat.OxygenSec];
            Spend(_c.AirlockSec, false);
            int taken = 0;
            // fly to the nearest object the player can take (search from the furnace outwards)
            _qMax = PlayerMaxSize();
            _qMetalOnly = false;
            int first = _f.Nearest(_px, _py, _pz, 400f, _accept, V2SizeClass.Small, _qMax);
            if (first < 0)
            {
                return 0;
            }

            double d = Dist(_px, _py, _pz, _f.X[first], _f.Y[first], _f.Z[first]);
            if (d / Cruise * 2 * _c.ReturnMargin + _c.OxygenReserveSec + 10 > _oxygen)
            {
                return 0; // out of reach with this oxygen tank
            }

            EmptyBuoyFirst();
            MoveTo(_f.X[first], _f.Y[first], _f.Z[first], Math.Max(0, d - 3), true);
            for (int guard = 0; guard < 2000 && !MustReturn(); guard++)
            {
                int got = WorkStep();
                if (got < 0)
                {
                    break; // full or nothing reachable
                }

                taken += got;
            }

            // back to the furnace, unload everything
            MoveTo(_f.Config.FurnaceX, _f.Config.FurnaceY, _f.Config.FurnaceZ, DistToFurnace(), true);
            Unload();
            return taken;
        }

        /// <summary>Without transporters the player empties the fullest buoy (when it is worth the detour) at the start of a trip.</summary>
        private void EmptyBuoyFirst()
        {
            if (St[V2Stat.TransporterCount] > 0)
            {
                return;
            }

            var b = _buoys.Fullest(Math.Max(5, _buoys.Capacity / 3));
            if (b == null)
            {
                return;
            }

            double d = Dist(_px, _py, _pz, b.X, b.Y, b.Z);
            if (d / Cruise * 2 * _c.ReturnMargin + _c.OxygenReserveSec + 20 > _oxygen)
            {
                return;
            }

            MoveTo(b.X, b.Y, b.Z, Math.Max(0, d - 3), true);
            Spend(Act(1.5), true);
            _scratch.Clear();
            _buoys.TakeFrom(b, PlayerOwner, Room, _scratch);
            var tow = _containers.Towed;
            foreach (int p in _scratch)
            {
                if (_backpack.Count < (int)St[V2Stat.BackpackCap])
                {
                    _backpack.Add(p);
                }
                else if (tow == null || !_containers.TryStore(tow, p, PlayerOwner))
                {
                    _g.Ledger.TryDrop(p, PlayerOwner); // cannot happen: Room bounded the take
                }
            }
        }

        private void MoveTo(float x, float y, float z, double dist, bool cruise)
        {
            double sec = dist / (cruise ? Cruise : Local);
            double len = Dist(_px, _py, _pz, x, y, z);
            double k = len > 1e-6 ? Math.Min(1.0, dist / len) : 1.0;
            _px += (float)((x - _px) * k);
            _py += (float)((y - _py) * k);
            _pz += (float)((z - _pz) * k);
            Spend(sec, true);
        }

        private void Unload()
        {
            Spend(_c.UnloadSec, false);
            _scratch.Clear();
            _scratch.AddRange(_backpack);
            _backpack.Clear();
            Take(_gravity, GravityHold);
            Take(_grabber, GrabberHold);
            var tow = _containers.Towed;
            if (tow != null)
            {
                _containers.TakeFrom(tow, PlayerOwner, int.MaxValue, _scratch);
            }

            // the parked containers beside the furnace are emptied with the player as well
            foreach (var c in _containers.Items)
            {
                if (c.Mode == V2ContainerMode.Parked && c.Count > 0)
                {
                    _containers.TakeFrom(c, PlayerOwner, int.MaxValue, _scratch);
                }
            }

            foreach (int p in _scratch)
            {
                if (_toolOf.TryGetValue(p, out int tool))
                {
                    _toolOf.Remove(p);
                    _byTool[tool]++;
                }
            }

            if (_r.FirstDeliveryMinutes < 0 && _scratch.Count > 0)
            {
                _r.FirstDeliveryMinutes = Now / 60.0;
            }

            _g.DeliverAll(_scratch, PlayerOwner);
        }

        private void Take(List<int> hold, int containerId)
        {
            foreach (int p in hold)
            {
                if (_g.Ledger.TryTakeFromContainer(p, containerId, PlayerOwner))
                {
                    _scratch.Add(p);
                }
            }

            hold.Clear();
        }

        /// <summary>Puts a piece the player just took into the backpack (or the towed container); false when there is no room.</summary>
        private bool Stow(int piece, int tool)
        {
            if (!_g.Ledger.TryPickUp(piece, PlayerOwner))
            {
                return false;
            }

            _toolOf[piece] = tool;
            if (_r.FirstPickupMinutes < 0)
            {
                _r.FirstPickupMinutes = Now / 60.0;
            }

            if (_backpack.Count < (int)St[V2Stat.BackpackCap])
            {
                _backpack.Add(piece);
                if (_r.FirstFullMinutes < 0 && _backpack.Count >= (int)St[V2Stat.BackpackCap])
                {
                    _r.FirstFullMinutes = Now / 60.0;
                }

                return true;
            }

            var tow = _containers.Towed;
            if (tow != null && _containers.TryStore(tow, piece, PlayerOwner))
            {
                return true;
            }

            _g.Ledger.TryDrop(piece, PlayerOwner);
            _toolOf.Remove(piece);
            return false;
        }

        private bool StowIn(List<int> hold, int containerId, int piece, int tool)
        {
            if (!_g.Ledger.TryPickUp(piece, PlayerOwner) || !_g.Ledger.TryStoreInContainer(piece, PlayerOwner, containerId))
            {
                _g.Ledger.TryDrop(piece, PlayerOwner);
                return false;
            }

            _toolOf[piece] = tool;
            hold.Add(piece);
            return true;
        }

        /// <summary>One action with the best tool for the spot. Returns objects taken, or -1 when the trip should end.</summary>
        private int WorkStep()
        {
            bool grabber = St[V2Stat.GrabberUnlocked] > 0 && _grabber.Count < (int)St[V2Stat.GrabberCapacity];
            bool gravity = St[V2Stat.GravityUnlocked] > 0 && _gravity.Count < (int)St[V2Stat.GravityCapacity];
            int room = Room;

            if (grabber)
            {
                _qMax = St.Size(V2Stat.GrabberMaxSize);
                _qMetalOnly = false;
                float range = (float)St[V2Stat.GrabberRangeM];
                int id = _f.Nearest(_px, _py, _pz, range, _accept, V2SizeClass.Large, _qMax);
                if (id >= 0)
                {
                    Spend(Act(_c.GrabberAimSec) + St[V2Stat.GrabberCycleSec], true);
                    return StowIn(_grabber, GrabberHold, id, 4) ? 1 : 0;
                }
            }

            if (gravity)
            {
                return GravityStep();
            }

            if (room <= 0)
            {
                return -1;
            }

            if (St[V2Stat.NetUnlocked] > 0 && room >= 3)
            {
                int n = NetStep(room);
                if (n > 0)
                {
                    return n;
                }
            }

            if (St[V2Stat.MagnetUnlocked] > 0 && room >= 2)
            {
                int n = MagnetStep(room);
                if (n > 0)
                {
                    return n;
                }
            }

            return HandStep();
        }

        private int HandStep()
        {
            _qMax = St.Size(V2Stat.HandMaxSize);
            _qMetalOnly = false;
            int id = _f.Nearest(_px, _py, _pz, 60f, _accept, V2SizeClass.Small, _qMax);
            if (id < 0)
            {
                return LeaveForNextPatch();
            }

            double d = Dist(_px, _py, _pz, _f.X[id], _f.Y[id], _f.Z[id]);
            double reach = St[V2Stat.HandReachM];
            if (d > reach)
            {
                MoveTo(_f.X[id], _f.Y[id], _f.Z[id], d - reach * 0.8, d > 25);
            }

            Spend(Act(_c.HandActSec), true);
            return Stow(id, 0) ? 1 : -1;
        }

        /// <summary>Nothing for the hands within 60 m: fly on to the nearest takeable object (any distance), or end the trip.</summary>
        private int LeaveForNextPatch()
        {
            _qMax = PlayerMaxSize();
            _qMetalOnly = false;
            int id = _f.Nearest(_px, _py, _pz, 400f, _accept, V2SizeClass.Small, _qMax);
            if (id < 0)
            {
                return -1;
            }

            double d = Dist(_px, _py, _pz, _f.X[id], _f.Y[id], _f.Z[id]);
            if (d / Cruise + DistToFurnace() / Cruise * _c.ReturnMargin + _c.OxygenReserveSec > _oxygen)
            {
                return -1;
            }

            MoveTo(_f.X[id], _f.Y[id], _f.Z[id], Math.Max(0, d - 2), true);
            return 0;
        }

        private readonly List<int> _near = new List<int>();
        private readonly List<float> _nearD = new List<float>();

        /// <summary>Free accepted originals within <paramref name="radius"/> of a point, nearest first (at most <paramref name="max"/>).</summary>
        private void Gather(float cx, float cy, float cz, float radius, int max, V2SizeClass maxSize, bool metal)
        {
            _near.Clear();
            _nearD.Clear();
            _qMax = maxSize;
            _qMetalOnly = metal;
            _f.QuerySphere(cx, cy, cz, radius, id =>
            {
                if (Accept(id))
                {
                    float dx = _f.X[id] - cx, dy = _f.Y[id] - cy, dz = _f.Z[id] - cz;
                    _near.Add(id);
                    _nearD.Add(dx * dx + dy * dy + dz * dz);
                }
            });
            if (_near.Count > max)
            {
                var idx = new int[_near.Count];
                for (int i = 0; i < idx.Length; i++)
                {
                    idx[i] = i;
                }

                Array.Sort(idx, (a, b) => _nearD[a].CompareTo(_nearD[b]));
                var keep = new List<int>(max);
                for (int i = 0; i < max; i++)
                {
                    keep.Add(_near[idx[i]]);
                }

                _near.Clear();
                _near.AddRange(keep);
            }
        }

        private int MagnetStep(int room)
        {
            float range = (float)St[V2Stat.MagnetRangeM];
            var size = St.Size(V2Stat.MagnetMaxSize);
            Gather(_px, _py, _pz, range, int.MaxValue, size, true);
            int inCone = (int)Math.Round(_near.Count * _c.MagnetConeShare);
            int k = Math.Min(Math.Min(inCone, (int)St[V2Stat.MagnetPullCount]), room);
            if (k < 2)
            {
                return 0;
            }

            Gather(_px, _py, _pz, range, k, size, true);
            Spend(Act(_c.MagnetAimSec) + range * 0.7 / St[V2Stat.MagnetPullSpeedMps], true);
            int got = 0;
            foreach (int id in _near)
            {
                if (Stow(id, 1))
                {
                    got++;
                }
            }

            return got;
        }

        private int NetStep(int room)
        {
            float range = (float)St[V2Stat.NetRangeM];
            var size = St.Size(V2Stat.NetMaxSize);
            _qMax = size;
            _qMetalOnly = false;
            int aim = _f.Nearest(_px, _py, _pz, range, _accept, V2SizeClass.Small, size);
            if (aim < 0)
            {
                return 0;
            }

            int k = Math.Min((int)St[V2Stat.NetMaxPieces], room);
            Gather(_f.X[aim], _f.Y[aim], _f.Z[aim], (float)St[V2Stat.NetSpreadM], k, size, false);
            if (_near.Count < 3)
            {
                return 0; // not worth a shot: the hands are faster for single pieces
            }

            double flight = Dist(_px, _py, _pz, _f.X[aim], _f.Y[aim], _f.Z[aim]) / _c.NetFlightMps;
            Spend(Math.Max(St[V2Stat.NetCooldownSec], Act(_c.NetAimSec) + 2 * flight), true);
            int got = 0;
            foreach (int id in _near)
            {
                if (Stow(id, 2))
                {
                    got++;
                }
            }

            return got;
        }

        private double _gravityCarry;

        private int GravityStep()
        {
            float r = (float)St[V2Stat.GravityRadiusM];
            var size = St.Size(V2Stat.GravityMaxSize);
            // the field is projected ahead of the suit: take the free objects around the point one radius ahead (towards the nearest)
            _qMax = size;
            _qMetalOnly = false;
            int ahead = _f.Nearest(_px, _py, _pz, 80f, _accept, V2SizeClass.Small, size);
            if (ahead < 0)
            {
                return LeaveForNextPatch();
            }

            double d = Dist(_px, _py, _pz, _f.X[ahead], _f.Y[ahead], _f.Z[ahead]);
            if (d > r)
            {
                MoveTo(_f.X[ahead], _f.Y[ahead], _f.Z[ahead], d - r * 0.6, d > 30);
            }

            _gravityCarry += St[V2Stat.GravityRatePps] * 1.0;
            int want = Math.Min((int)_gravityCarry, (int)St[V2Stat.GravityCapacity] - _gravity.Count);
            Gather(_px, _py, _pz, r, want, size, false);
            Spend(1.0, true);
            // the sweep moves the player on through the field
            MoveTo(_f.X[ahead], _f.Y[ahead], _f.Z[ahead], Math.Min(_c.GravitySweepMps, Dist(_px, _py, _pz, _f.X[ahead], _f.Y[ahead], _f.Z[ahead])), false);
            int got = 0;
            foreach (int id in _near)
            {
                if (StowIn(_gravity, GravityHold, id, 3))
                {
                    got++;
                }
            }

            _gravityCarry -= got;
            if (_near.Count < want)
            {
                _gravityCarry = Math.Min(_gravityCarry, St[V2Stat.GravityRatePps]); // nothing more in reach: no stored-up burst
            }

            if (_gravity.Count >= (int)St[V2Stat.GravityCapacity] && Room <= 0)
            {
                return -1;
            }

            if (_gravity.Count >= (int)St[V2Stat.GravityCapacity])
            {
                // the gravity container is full: go on with the hands/net/magnet into the backpack
                int n = St[V2Stat.NetUnlocked] > 0 ? NetStep(Room) : 0;
                return got + Math.Max(0, n > 0 ? n : HandStep());
            }

            return got;
        }
    }
}
