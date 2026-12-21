using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2.Sim
{
    /// <summary>
    /// Tunable assumptions of the economy model. Everything that is a GUESS about play (not a fixed requirement) lives here
    /// so that it can be calibrated against Unity measurements later (M3/M4/M5/M6/M9) without touching the model code.
    /// </summary>
    public sealed class V2SimConfig
    {
        // Geometry of the single field: a slab of length L (distance from the ship along its axis) and volume V.
        public double FieldLengthM = 300.0;
        public double FieldVolumeM3 = 8.0e6;
        /// <summary>Share of IDs the frontier sweep leaves scattered behind it (hard to see, awkward positions). They are the "last 1%" search.</summary>
        public double SkipShare = 0.06;

        public double CruiseMps = 6.0;      // existing FlightSettings.MaxSpeed
        public double BoostMps = 13.2;      // 6 * 2.2 existing boost multiplier
        public double TripFixedSec = 6.0;   // leave the lock, aim, come back
        public double O2RefillSec = 4.0;    // 120 s tank at 30/s inside the ship
        public double ShopVisitSec = 15.0;  // walking to the terminal and buying
        public double UnloadFixedSec = 3.0;

        public double MagnetActSec = 1.5;
        public double MagnetLps = 250.0;
        public double GravityActSec = 4.0;
        public double GravityLps = 500.0;

        /// <summary>
        /// Extra seconds the Robo Hand needs per piece of each category to take it apart (small .. high-value large).
        /// Magnet and gravity pull whole pieces and ignore it. This is the "complex junk is slower with weak tools" rule:
        /// every type stays reachable from minute 0, the hand is just slow on valuable pieces.
        /// </summary>
        public double[] HandDifficultySec = { 0.0, 0.6, 12.0, 40.0, 110.0, 300.0 };

        public double DroneGrabSec = 0.4;   // V2DroneFleet.PickupSeconds
        public double DroneDropSec = 0.0;   // V2.1: delivery is instant
        public double TransporterLoadSec = 0.4;
        /// <summary>Real collectors hop farther than the ideal nearest neighbour (reservations, size limits): fitted to drone-bench.</summary>
        public double DroneHopFactor = 1.6;

        /// <summary>The player's share of time actually collecting once drones exist (micromanagement, relocation, shopping).</summary>
        public double AttentionWithDrones = 0.85;
        /// <summary>How strongly the player prefers valuable-per-second categories (0 = takes whatever is next, 2 = very greedy).</summary>
        public double Theta = 1.0;
        /// <summary>Scanner highlight: how much more likely the player is to take a rare ID than an ordinary one next to it.</summary>
        public double RareSeekManual = 3.0;

        /// <summary>Seconds to fly to a buoy and take its hold (on top of the normal trip home).</summary>
        public double BuoyVisitSec = 8.0;
        /// <summary>Largest share of the player's attention buoy runs can take (the player still hunts junk with tools).</summary>
        public double BuoyMaxAttention = 0.6;
        /// <summary>How often the player moves a buoy to a fresh patch (its pool is only refilled by relocation).</summary>
        public double BuoyRelocateSec = 90.0;

        public double PatienceSec = 150.0;
        public double DtSec = 5.0;
        public double MaxHours = 14.0;
        /// <summary>Per-run multiplier on all human-driven rates (skill / attention), 1 = nominal.</summary>
        public double PlayerSkill = 1.0;
        public string Strategy = "greedy";
        public ulong RunSeed = 1UL;
    }

    public sealed class V2SimPurchase
    {
        public double TimeSec;
        public string Item;
        public int Level;
        public long PriceCredits;
        public double CreditsPerSecAfter;
    }

    public sealed class V2SimSample
    {
        public double Minute;
        public double Cleared;
        public double CreditsWallet;
        public double CreditsEarned;
        public double CreditsPerMin;
        public double IdsPerMin;
        public double DroneIdsPerMin;
        public double FuelPercent;
        public double ProgressPercent;
        public int Drones;
        public double QueueLimitedPercent;
    }

    public sealed class V2SimResult
    {
        public bool Finished;
        public double FinishMinutes;
        public double FirstPurchaseMin = -1;
        public double FirstCollectorMin = -1;
        public double FirstTransporterMin = -1;
        public double FirstDismantlerMin = -1;
        public double TankFullMin = -1;
        public double Min1Pct = -1, Min10Pct = -1, Min50Pct = -1, Min90Pct = -1, Min99Pct = -1;
        public double TankFullAtProgressPercent = -1;
        public double AutomationShareOverall;
        public double AutomationShareLastQuarter;
        public double AutomationShareLastHour;
        public double TotalEarnedCredits;
        public double TotalSpentCredits;
        public double RareBonusCredits;
        public double RareBonusShare;
        public double RareFoundFirst30Min;
        public double RareFoundFirst60Min;
        public double FuelOverflowUnits;
        /// <summary>V2.1: credits from overflow fuel conversion.</summary>
        public double OverflowCredits;
        /// <summary>Rare bonus credits actually earned in this run (with the furnace yield at the time).</summary>
        public double RareCreditsEarned;
        public int Purchases;
        public double LastPurchaseMin = -1;
        /// <summary>Share of the 100 000 IDs cleared when the last purchase happened (target: late, about 90–95 %).</summary>
        public double LastPurchaseProgressPercent = -1;
        public double BuoyIdsShare;
        public double WalletAtEnd;
        public readonly List<V2SimPurchase> Log = new List<V2SimPurchase>();
        public readonly List<V2SimSample> Samples = new List<V2SimSample>();
        public readonly Dictionary<string, int> FinalLevels = new Dictionary<string, int>();
        public string Strategy;
        public ulong Seed;
    }

    /// <summary>
    /// Fluid (expected-value) model of a full playthrough on a specific generated world.
    /// It is a PLANNING model, not a playtest: it lets many seeds/strategies be compared cheaply and shows bottlenecks.
    /// It never creates or removes value: every credit and fuel unit comes from burning the world's own IDs.
    /// </summary>
    public sealed class V2EconomySim
    {
        private const int Cat = 6;

        private readonly V2WorldConfig _world;
        private readonly V2WorldSummary _summary;
        private readonly V2ShopCatalog _catalog;
        private readonly V2SimConfig _cfg;
        private readonly DeterministicRandom _rng;

        // per-category constants (from the generated world, so every seed differs a little)
        private readonly double[] _credits = new double[Cat]; // average credits per ID
        private readonly double[] _fuel = new double[Cat];    // average fuel units per ID
        private readonly double[] _liters = new double[Cat];  // average liters per ID

        // state
        private readonly double[] _rem = new double[Cat];
        private readonly double[] _rareRem = new double[5];
        private readonly V2ShopState _shop = new V2ShopState();
        private V2StatBlock _stats;
        private double _n0;
        private double _clearedTotal;
        private double _clearedByDrones;
        private double _wallet;
        private double _earned;
        private double _spent;
        private double _fuelTankUnits;
        private double _fuelProducedUnits;
        private double _fuelOverflowUnits;
        private double _tankCapacityUnits;
        private double _time;
        private double _idleUntil;
        private readonly double _overflowCreditsPerUnit;
        private double _overflowCredits;
        private double _rareCredits;
        private double _lastRareRate;

        // per-tick scratch
        private readonly double[] _manualIds = new double[Cat];
        private readonly double[] _droneIds = new double[Cat];
        private readonly double[] _tau = new double[Cat];
        private readonly double[] _share = new double[Cat];
        private readonly double[] _buoyShare = new double[Cat];
        private double _lastBuoyIdsPerSec;
        private double _buoyIdsTotal;

        private sealed class TickRates
        {
            public double ManualIdsPerSec;
            public double DroneIdsPerSec;
            public double CreditsPerSec;
            public double FuelUnitsPerSec;
            public double Scale = 1.0;
            public double FurnaceUtilization;
        }

        public V2EconomySim(V2WorldConfig world, V2WorldSummary summary, V2ShopCatalog catalog, V2SimConfig cfg)
        {
            _world = world;
            _summary = summary;
            _catalog = catalog;
            _cfg = cfg;
            _rng = new DeterministicRandom(cfg.RunSeed * 7919UL + 13UL);
            for (int c = 0; c < Cat; c++)
            {
                double n = summary.CategoryCount[c];
                _credits[c] = summary.CategoryCreditsCents[c] / 100.0 / n;
                _fuel[c] = summary.CategoryFuelMilli[c] / 1000.0 / n;
                _liters[c] = summary.CategoryVolumeLiters[c] / n;
                _rem[c] = n;
                _n0 += n;
            }

            for (int t = 1; t < 5; t++)
            {
                _rareRem[t] = summary.RareCount[t];
            }

            _tankCapacityUnits = world.ResolveFuelTankCapacityMilli() / 1000.0;
            _overflowCreditsPerUnit = world.OverflowCentsPerFuelMilli * V2Units.FuelMilliPerUnit / (double)V2Units.CreditCentsPerCredit;
            _stats = catalog.BuildStats(_shop);
        }

        public V2ShopState Shop => _shop;

        /// <summary>
        /// Model estimate of the drones alone (no player) for a stat block on the untouched field, IDs per second.
        /// Used to calibrate the fluid drone formula against the real Core fleet (Economy Lab "drone-bench").
        /// </summary>
        public double ProbeDroneIdsPerSec(V2StatBlock st)
        {
            double skill = _cfg.PlayerSkill;
            _cfg.PlayerSkill = 0;
            var r = Compute(st, false);
            _cfg.PlayerSkill = skill;
            return r.DroneIdsPerSec;
        }

        /// <summary>
        /// The purchase order the model's player follows on this world (the "golden path" of a strategy). The Unity autoplayer
        /// buys in exactly this order, so a runtime run and the model can be compared purchase by purchase.
        /// </summary>
        public static List<string> PlanPurchaseOrder(V2WorldConfig world, V2ShopCatalog catalog, V2SimConfig cfg)
        {
            var summary = V2WorldGenerator.Summarize(V2WorldGenerator.Generate(world), world);
            var r = new V2EconomySim(world, summary, catalog, cfg).Run();
            var order = new List<string>(r.Log.Count);
            foreach (var p in r.Log)
            {
                order.Add(p.Item);
            }

            return order;
        }
        public double TankCapacityUnits => _tankCapacityUnits;

        // ------------------------------------------------------------------------------------------------
        // Rates
        // ------------------------------------------------------------------------------------------------

        private static double Sphere(double r) => 4.0 / 3.0 * Math.PI * r * r * r;

        private double RemainingTotal()
        {
            double s = 0;
            for (int c = 0; c < Cat; c++)
            {
                s += _rem[c];
            }

            return s;
        }

        private TickRates Compute(V2StatBlock st, bool fillScratch)
        {
            var cfg = _cfg;
            double nRem = Math.Max(1.0, RemainingTotal());
            double cleared = _n0 - nRem;
            double frontierTarget = (1.0 - cfg.SkipShare) * _n0;
            bool phaseB = cleared >= frontierTarget - 1e-9;
            double phi = Math.Min(1.0, cleared / frontierTarget);
            double xFront = Math.Max(10.0, phi * cfg.FieldLengthM);
            double dist = phaseB ? cfg.FieldLengthM * 0.5 : xFront;
            double rhoLoc = phaseB ? nRem / cfg.FieldVolumeM3 : _n0 / cfg.FieldVolumeM3;
            double dnn = 0.554 * Math.Pow(1.0 / Math.Max(rhoLoc, 1e-9), 1.0 / 3.0);

            double yieldMul = st[V2Stat.FurnaceCreditBp] / V2Units.BasisPoints;
            // V2.1: the furnace processes any delivery instantly and without limits; it is never a bottleneck in the model.
            const double queueL = double.MaxValue;
            const double furnaceLps = double.MaxValue;

            double carry = st[V2Stat.CarryLiters];
            if (st[V2Stat.ContainerCapacityL] > 0)
            {
                carry += st[V2Stat.ContainerCapacityL] * st[V2Stat.CompressorRatio];
            }

            double o2 = st[V2Stat.OxygenSec];
            double tripBase = 2.0 * dist / cfg.BoostMps + cfg.TripFixedSec + cfg.O2RefillSec + cfg.UnloadFixedSec;
            double hand = st[V2Stat.HandRateLps];
            double grab = st[V2Stat.HandGrabSec];
            double reach = st[V2Stat.HandReachM];
            bool magnet = st[V2Stat.MagnetUnlocked] > 0;
            bool cutter = st[V2Stat.CutterUnlocked] > 0;
            bool gravity = st[V2Stat.GravityUnlocked] > 0;

            // eligible shares for batch tools (by count) given size limits
            double eligMagnet = 0, eligGravity = 0;
            for (int c = 0; c < Cat; c++)
            {
                if (_liters[c] <= st[V2Stat.MagnetMaxLiters])
                {
                    eligMagnet += _rem[c];
                }

                if (_liters[c] <= st[V2Stat.GravityMaxLiters])
                {
                    eligGravity += _rem[c];
                }
            }

            eligMagnet /= nRem;
            eligGravity /= nRem;

            double weightSum = 0;
            double[] w = _share;
            for (int c = 0; c < Cat; c++)
            {
                double v = _liters[c];
                double best = double.MaxValue;
                double bestCarry = carry;

                // Robo Hand: always works (slow path for any size), one piece at a time
                double findHand = Math.Max(0.3, dnn - reach) / cfg.CruiseMps;
                double tHand = grab + findHand + v / hand + cfg.HandDifficultySec[c];
                best = Eval(tHand, v, carry, tripBase, o2, queueL, furnaceLps, cfg, out bestCarry);

                if (magnet)
                {
                    double maxM = st[V2Stat.MagnetMaxLiters];
                    double b = Math.Max(1.0, Math.Min(st[V2Stat.MagnetPull], rhoLoc * eligMagnet * Sphere(st[V2Stat.MagnetRadiusM])));
                    double findCl = dnn * Math.Pow(b, 1.0 / 3.0) / cfg.CruiseMps;
                    double perPiece = (findCl + cfg.MagnetActSec) / b;
                    if (v <= maxM)
                    {
                        TryMethod(perPiece + v / cfg.MagnetLps, v, carry, tripBase, o2, queueL, furnaceLps, cfg, ref best, ref bestCarry);
                    }
                    else if (cutter && v <= st[V2Stat.CutterMaxLiters])
                    {
                        double parts = Math.Ceiling(v / maxM);
                        double tCut = (parts - 1.0) * st[V2Stat.CutterCooldownSec] + parts * perPiece + v / cfg.MagnetLps;
                        TryMethod(tCut, v, carry, tripBase, o2, queueL, furnaceLps, cfg, ref best, ref bestCarry);
                    }
                }

                if (gravity)
                {
                    double maxG = st[V2Stat.GravityMaxLiters];
                    double gcap = st[V2Stat.GravityCapacityL];
                    double vEl = Math.Max(1.0, v);
                    double b = Math.Max(1.0, Math.Min(gcap / vEl, rhoLoc * eligGravity * Sphere(st[V2Stat.GravityRadiusM])));
                    double findCl = dnn * Math.Pow(b, 1.0 / 3.0) / cfg.CruiseMps;
                    double perPiece = (findCl + cfg.GravityActSec) / b;
                    double gCarry = Math.Max(carry, gcap);
                    if (v <= maxG)
                    {
                        TryMethod(perPiece + v / cfg.GravityLps, v, gCarry, tripBase, o2, queueL, furnaceLps, cfg, ref best, ref bestCarry);
                    }
                    else if (cutter && v <= st[V2Stat.CutterMaxLiters])
                    {
                        double parts = Math.Ceiling(v / maxG);
                        double tCut = (parts - 1.0) * st[V2Stat.CutterCooldownSec] + parts * perPiece + v / cfg.GravityLps;
                        TryMethod(tCut, v, gCarry, tripBase, o2, queueL, furnaceLps, cfg, ref best, ref bestCarry);
                    }
                }

                if (cutter && v <= st[V2Stat.CutterMaxLiters])
                {
                    // Cut to pieces the carried volume can hold, then use the hand on the parts (saves hauling a piece in many slow loads).
                    double parts = Math.Max(1.0, Math.Ceiling(v / Math.Max(1.0, carry * 0.5)));
                    double tCutHand = (parts - 1.0) * st[V2Stat.CutterCooldownSec] + parts * (grab + findHand) + v / hand + 0.5 * cfg.HandDifficultySec[c];
                    TryMethod(tCutHand, v, carry, tripBase, o2, queueL, furnaceLps, cfg, ref best, ref bestCarry);
                }

                _tau[c] = best;
                double g = (_credits[c] * yieldMul) / best;
                w[c] = _rem[c] * Math.Pow(Math.Max(g, 1e-9), cfg.Theta);
                weightSum += w[c];
            }

            double meanTau = 0;
            for (int c = 0; c < Cat; c++)
            {
                w[c] = weightSum > 0 ? w[c] / weightSum : 0;
                meanTau += w[c] * _tau[c];
            }

            bool drones = st[V2Stat.CollectorCount] > 0;
            double attention = (drones ? cfg.AttentionWithDrones : 1.0) * cfg.PlayerSkill;
            if (_time < _idleUntil)
            {
                attention = 0.0;
            }

            double manualIds = meanTau > 0 ? attention / meanTau : 0;

            // ----- drones -----
            double[] dIds = _droneIds;
            Array.Clear(dIds, 0, Cat);
            double droneTotal = 0;
            double transporterSpareLps = 0;
            if (drones)
            {
                double nC = st[V2Stat.CollectorCount];
                double capC = st[V2Stat.CollectorCapacityL];
                double vC = st[V2Stat.CollectorSpeedMps];
                double rC = st[V2Stat.CollectorRadiusM];
                double nT = st[V2Stat.TransporterCount];
                double nD = st[V2Stat.DismantlerCount];

                // eligible categories (fit a collector) and big ones (need a dismantler first)
                double eligCount = 0, eligLiters = 0;
                for (int c = 0; c < Cat; c++)
                {
                    if (_liters[c] <= capC)
                    {
                        eligCount += _rem[c];
                        eligLiters += _rem[c] * _liters[c];
                    }
                }

                // V2.1: mirrors the real Core fleet (calibrated with the Economy Lab "drone-bench" on the 100 000-ID field):
                // a collector flies from its drop point to the nearest uncleared piece inside its radius (measured from the ship),
                // hops piece to piece (pickup 0.4 s each) until its hold is full and flies back; delivery is instant.
                double hemi = 0.5 * Sphere(rC);                       // the ship sits at the edge: the reachable part is a half-ball
                double poolFrac = Math.Min(1.0, hemi / cfg.FieldVolumeM3);
                double clearedShare = Math.Min(1.0, cleared / _n0);
                // the region near the ship is cleared first (by the player and by the drones themselves)
                double clearedHemiM3 = clearedShare * cfg.FieldVolumeM3;
                double front = Math.Pow(clearedHemiM3 * 3.0 / (2.0 * Math.PI), 1.0 / 3.0);
                double reachM3 = Math.Max(0.0, Math.Min(hemi, cfg.FieldVolumeM3) - Math.Min(clearedHemiM3, hemi));
                // remaining eligible pieces are spread over the uncleared part of the field
                double rhoPool = eligCount / Math.Max(1.0, cfg.FieldVolumeM3 * (1.0 - clearedShare));
                double nPool = rhoPool * reachM3;
                double utilC = 1.0 - Math.Exp(-nPool / Math.Max(1.0, 6.0 * nC));
                double vMean = eligCount > 0 ? eligLiters / eligCount : 100.0;
                // the last piece of a trip must fit the remaining hold: about 0.7 pieces of capacity stay unused on average
                double nPerTrip = Math.Max(1.0, capC / Math.Max(1.0, vMean) - 0.7);
                double hop = cfg.DroneHopFactor * 0.554 * Math.Pow(1.0 / Math.Max(rhoPool, 1e-9), 1.0 / 3.0);
                double dReturn = Math.Max(8.0, Math.Min(rC, front) + hop);
                int depots = (int)Math.Min(nT, 5);
                if (depots > 0)
                {
                    dReturn = Math.Min(dReturn, cfg.FieldLengthM / (2.0 * (depots + 1)) + 10.0);
                }

                double cycle = 2.0 * dReturn / vC + nPerTrip * (hop / vC + cfg.DroneGrabSec) + cfg.DroneDropSec;
                double collectorLps = poolFrac > 0 ? nC * (nPerTrip * vMean) / cycle * utilC : 0; // liters per second the collectors move

                double dismantleLps = 0;
                double bigLiters = 0;
                if (nD > 0)
                {
                    double rD = st[V2Stat.DismantlerRadiusM];
                    double bigRem = 0;
                    for (int c = 0; c < Cat; c++)
                    {
                        if (_liters[c] > capC)
                        {
                            bigRem += _rem[c];
                            bigLiters += _rem[c] * _liters[c];
                        }
                    }

                    double poolBig = bigRem * Math.Min(1.0, Sphere(rD) / cfg.FieldVolumeM3);
                    double utilD = 1.0 - Math.Exp(-poolBig / 10.0);
                    dismantleLps = nD * st[V2Stat.DismantlerRateLps] * utilD;
                }

                // collectors pick whatever is nearest, so dismantled parts and whole small pieces share their capacity by volume
                double bigShare = bigLiters + eligLiters > 0 ? bigLiters / (bigLiters + eligLiters) : 0;
                double bigFlow = Math.Min(dismantleLps, collectorLps * bigShare);
                double smallFlow = Math.Max(0.0, collectorLps - bigFlow);

                // transporters cap the whole chain when they are the link to the furnace (depots sit along the field axis)
                if (nT > 0)
                {
                    // collectors closer to the ship than to the first depot deliver straight to the furnace (depot 0 is the ship)
                    double firstDepot = cfg.FieldLengthM / (depots + 1);
                    double viaDepots = Math.Max(0.0, Math.Min(1.0, (front - firstDepot * 0.5) / Math.Max(1.0, cfg.FieldLengthM * 0.5)));
                    double depotDist = cfg.FieldLengthM * 0.5;
                    double qT = nT * st[V2Stat.TransporterCapacityL] / (2.0 * depotDist / st[V2Stat.TransporterSpeedMps] + cfg.TransporterLoadSec);
                    double total = bigFlow + smallFlow;
                    double relayed = total * viaDepots;
                    if (relayed > qT && relayed > 0)
                    {
                        double f = (total - relayed + qT) / total;
                        bigFlow *= f;
                        smallFlow *= f;
                    }

                    transporterSpareLps = Math.Max(0.0, qT - relayed);
                }

                for (int c = 0; c < Cat; c++)
                {
                    if (_liters[c] <= capC)
                    {
                        dIds[c] = eligLiters > 0 ? smallFlow * (_rem[c] * _liters[c] / eligLiters) / _liters[c] : 0;
                    }
                    else
                    {
                        dIds[c] = bigLiters > 0 ? bigFlow * (_rem[c] * _liters[c] / bigLiters) / _liters[c] : 0;
                    }

                    droneTotal += dIds[c];
                }
            }

            // ----- magnetic buoys: a remote patch is pulled into a hold; the player (or spare transporter capacity) carries it home -----
            double buoyPlayerIds = 0, buoyDroneIds = 0;
            double nB = st[V2Stat.BuoyCount];
            double[] bShare = _buoyShare;
            Array.Clear(bShare, 0, Cat);
            if (nB > 0)
            {
                double capB = st[V2Stat.BuoyCapacityL];
                double eligB = 0, eligBL = 0;
                for (int c = 0; c < Cat; c++)
                {
                    if (_liters[c] <= capB)
                    {
                        eligB += _rem[c];
                        eligBL += _rem[c] * _liters[c];
                    }
                }

                if (eligB > 0)
                {
                    double poolB = rhoLoc * (eligB / nRem) * Sphere(st[V2Stat.BuoyRadiusM]);
                    double utilB = 1.0 - Math.Exp(-poolB / 8.0);
                    double vB = eligBL / eligB;
                    // a buoy empties its own patch quickly; new junk only comes when the player moves it (measured in the
                    // Unity build: 4 buoys at 10 m captured 41 pieces in 40 min without relocation)
                    double perRelocation = poolB * vB / Math.Max(1.0, cfg.BuoyRelocateSec);
                    double supplyL = nB * Math.Min(st[V2Stat.BuoyRateLps] * utilB, perRelocation);
                    double droneL = Math.Min(supplyL, transporterSpareLps);
                    double playerL = supplyL - droneL;
                    // one visit per load: fly to the buoy, take, then the usual trip home (only the trip: no search, no hand work)
                    double load = Math.Max(1.0, Math.Min(carry, capB));
                    double tauL = (tripBase + cfg.BuoyVisitSec) / load;
                    double f = Math.Min(attention * cfg.BuoyMaxAttention, playerL * tauL);
                    double usedL = tauL > 0 ? f / tauL : 0;
                    buoyPlayerIds = usedL / vB;
                    buoyDroneIds = droneL / vB;
                    manualIds *= attention > 0 ? Math.Max(0.0, 1.0 - f / attention) : 0;
                    for (int c = 0; c < Cat; c++)
                    {
                        bShare[c] = _liters[c] <= capB ? _rem[c] / eligB : 0;
                    }
                }
            }

            if (fillScratch)
            {
                _lastBuoyIdsPerSec = buoyPlayerIds + buoyDroneIds;
            }

            // ----- merge flows (V2.1: the furnace takes everything instantly, so there is no final bottleneck) -----
            double[] mIds = _manualIds;
            for (int c = 0; c < Cat; c++)
            {
                mIds[c] = manualIds * w[c] + buoyPlayerIds * bShare[c];
                dIds[c] += buoyDroneIds * bShare[c];
                double f = mIds[c] + dIds[c];
                // never process more than exists
                double maxPerSec = _rem[c] / Math.Max(1.0, cfg.DtSec);
                if (f > maxPerSec && f > 0)
                {
                    double k = maxPerSec / f;
                    mIds[c] *= k;
                    dIds[c] *= k;
                }
            }

            var r = new TickRates { Scale = 1.0, FurnaceUtilization = 0.0 };
            double credits = 0, fuel = 0, ids = 0, dro = 0;
            for (int c = 0; c < Cat; c++)
            {
                double f = mIds[c] + dIds[c];
                ids += mIds[c];
                dro += dIds[c];
                credits += f * _credits[c] * yieldMul;
                fuel += f * _fuel[c];
            }

            r.ManualIdsPerSec = ids;
            r.DroneIdsPerSec = dro;
            double rareRate = RareBonusRate(yieldMul);
            if (fillScratch)
            {
                _lastRareRate = rareRate;
            }

            r.CreditsPerSec = credits + rareRate;
            r.FuelUnitsPerSec = fuel;
            _ = fillScratch;
            return r;
        }

        /// <summary>Expected bonus credits per second from the rare IDs inside the current burn flows (scanner makes the player seek them).</summary>
        private double RareBonusRate(double yieldMul)
        {
            double sum = 0;
            for (int t = 1; t < 5; t++)
            {
                var def = _world.RareDef((V2Rare)t);
                int h = (int)def.HomeCategory;
                if (_rem[h] <= 0 || _rareRem[t] <= 0)
                {
                    continue;
                }

                double rho = Math.Min(1.0, _rareRem[t] / _rem[h]);
                double s = _cfg.RareSeekManual;
                double manualFrac = s * rho / (1.0 + (s - 1.0) * rho);
                sum += (_manualIds[h] * manualFrac + _droneIds[h] * rho) * (def.BonusCents / 100.0) * yieldMul;
            }

            return sum;
        }

        private static double Eval(double perPieceSec, double v, double carry, double tripBase, double o2, double queueL, double furnaceLps,
            V2SimConfig cfg, out double usedCarry)
        {
            usedCarry = carry;
            return perPieceSec + v * LoadOverheadPerLiter(perPieceSec, v, carry, tripBase, o2, queueL, furnaceLps);
        }

        private static void TryMethod(double perPieceSec, double v, double carry, double tripBase, double o2, double queueL, double furnaceLps,
            V2SimConfig cfg, ref double best, ref double bestCarry)
        {
            double total = perPieceSec + v * LoadOverheadPerLiter(perPieceSec, v, carry, tripBase, o2, queueL, furnaceLps);
            if (total < best)
            {
                best = total;
                bestCarry = carry;
            }
        }

        /// <summary>Extra seconds per liter spent commuting: one trip carries <c>carry</c> liters, but never more than the oxygen allows.</summary>
        private static double LoadOverheadPerLiter(double perPieceSec, double v, double carry, double tripBase, double o2, double queueL, double furnaceLps)
        {
            double workPerLiter = perPieceSec / Math.Max(1.0, v);
            double workBudget = Math.Max(5.0, 0.85 * o2 - tripBase);
            double litersByOxygen = workBudget / Math.Max(1e-9, workPerLiter);
            double litersPerTrip = Math.Max(1.0, Math.Min(carry, litersByOxygen));
            // V2.1: unloading is instant (no furnace queue, no waiting); only the trip itself and the fixed unload time remain.
            _ = queueL;
            _ = furnaceLps;
            return tripBase / litersPerTrip;
        }

        // ------------------------------------------------------------------------------------------------
        // Purchases
        // ------------------------------------------------------------------------------------------------

        private double Bias(V2ShopItem item)
        {
            string s = _cfg.Strategy;
            bool automation = item.Category == V2ShopCategory.Automation;
            switch (s)
            {
                case "early_automation":
                    return automation ? 4.0 : 1.0;
                case "furnace_first":
                    return item.Category == V2ShopCategory.Furnace ? 3.0 : 1.0;
                case "container_first":
                    return item.Id == "container" || item.Id == "compressor" || item.Id == "carry" ? 3.0 : 1.0;
                case "manual_only":
                    return automation ? 0.0 : 1.0;
                case "tools_first":
                    return item.Category == V2ShopCategory.Tools ? 3.0 : 1.0;
                default:
                    return 1.0;
            }
        }

        private void TryBuy()
        {
            if (_time < _idleUntil)
            {
                return;
            }

            double cheapest = double.MaxValue;
            for (int i = 0; i < _catalog.Items.Count; i++)
            {
                var it = _catalog.Items[i];
                int lv = _shop.LevelOf(it.Id);
                if (lv < it.MaxLevel && _catalog.PrerequisiteMet(it, _shop) && Bias(it) > 0)
                {
                    cheapest = Math.Min(cheapest, it.Prices[lv]);
                }
            }

            if (_wallet < cheapest)
            {
                return;
            }

            double baseRate = Compute(_stats, false).CreditsPerSec;

            // V2.1: players buy their first drone as soon as they can afford it (the long-awaited automation milestone);
            // without this rule the greedy ratio made the first drone flip between ~32 and ~60 min from seed to seed.
            var door = _catalog.Find("collector_count");
            if (door != null && _shop.LevelOf(door.Id) == 0 && Bias(door) > 0 && _cfg.Strategy != "wasteful" && _wallet >= door.Prices[0])
            {
                Commit(door, baseRate);
                return;
            }

            {
                V2ShopItem pick = null;
                double bestRatio = -1.0;
                double bestAffordableRatio = -1.0;
                V2ShopItem bestAffordable = null;
                var candidates = new List<V2ShopItem>();
                for (int i = 0; i < _catalog.Items.Count; i++)
                {
                    var item = _catalog.Items[i];
                    int level = _shop.LevelOf(item.Id);
                    if (level >= item.MaxLevel || !_catalog.PrerequisiteMet(item, _shop))
                    {
                        continue;
                    }

                    double bias = Bias(item);
                    if (bias <= 0)
                    {
                        continue;
                    }

                    double price = item.Prices[level];
                    var trial = _stats.Clone();
                    foreach (var e in item.Effects[level])
                    {
                        trial[e.Stat] = e.Value;
                    }

                    double gain = Compute(trial, false).CreditsPerSec - baseRate;
                    double ratio = (gain > 1e-9 ? gain : 1e-9 * bias) * bias / price;
                    if (_cfg.Strategy == "wasteful")
                    {
                        ratio = 1.0 / price;
                    }

                    if (ratio > bestRatio)
                    {
                        bestRatio = ratio;
                        pick = item;
                    }

                    if (price <= _wallet && ratio > bestAffordableRatio)
                    {
                        bestAffordableRatio = ratio;
                        bestAffordable = item;
                    }

                    candidates.Add(item);
                }

                if (bestAffordable == null)
                {
                    return;
                }

                V2ShopItem buy = bestAffordable;
                if (_cfg.Strategy == "wasteful")
                {
                    var afford = new List<V2ShopItem>();
                    foreach (var it in candidates)
                    {
                        if (it.Prices[_shop.LevelOf(it.Id)] <= _wallet)
                        {
                            afford.Add(it);
                        }
                    }

                    buy = afford[_rng.Range(0, afford.Count)];
                }
                else if (bestAffordableRatio < 0.35 * bestRatio && pick != null && !ReferenceEquals(pick, bestAffordable))
                {
                    // Saving up for something much better beats buying a poor item now, but only while the wait is short.
                    double waitSec = (pick.Prices[_shop.LevelOf(pick.Id)] - _wallet) / Math.Max(0.05, baseRate);
                    if (waitSec <= _cfg.PatienceSec)
                    {
                        return;
                    }
                }

                Commit(buy, baseRate);
            }
        }

        private void Commit(V2ShopItem buy, double baseRate)
        {
            _ = baseRate;
            int lvl = _shop.LevelOf(buy.Id);
            long price2 = buy.Prices[lvl];
            _wallet -= price2;
            _spent += price2;
            _shop.Set(buy.Id, lvl + 1);
            _stats = _catalog.BuildStats(_shop);
            var rate = Compute(_stats, false).CreditsPerSec;
            _idleUntil = _time + _cfg.ShopVisitSec;
            _result.Log.Add(new V2SimPurchase { TimeSec = _time, Item = buy.Id, Level = lvl + 1, PriceCredits = price2, CreditsPerSecAfter = rate });
            _result.Purchases++;
            _result.LastPurchaseMin = _time / 60.0;
            _result.LastPurchaseProgressPercent = _clearedTotal / _n0 * 100.0;
            if (_result.FirstPurchaseMin < 0)
            {
                _result.FirstPurchaseMin = _time / 60.0;
            }

            if (buy.Id == "collector_count" && _result.FirstCollectorMin < 0)
            {
                _result.FirstCollectorMin = _time / 60.0;
            }

            if (buy.Id == "transporter_count" && _result.FirstTransporterMin < 0)
            {
                _result.FirstTransporterMin = _time / 60.0;
            }

            if (buy.Id == "dismantler_count" && _result.FirstDismantlerMin < 0)
            {
                _result.FirstDismantlerMin = _time / 60.0;
            }
        }
        // ------------------------------------------------------------------------------------------------
        // Run
        // ------------------------------------------------------------------------------------------------

        private V2SimResult _result;

        public V2SimResult Run()
        {
            _result = new V2SimResult { Strategy = _cfg.Strategy, Seed = _world.Seed };
            double dt = _cfg.DtSec;
            double maxT = _cfg.MaxHours * 3600.0;
            double nextSample = 0;
            double lastEarned = 0, lastCleared = 0, lastDrone = 0;
            double rareFound = 0;
            var checkpoints = new List<double[]>(); // time, cleared, droneCleared
            while (_time < maxT)
            {
                TryBuy();
                var r = Compute(_stats, true);

                // apply one tick
                double burnedTick = 0;
                for (int c = 0; c < Cat; c++)
                {
                    double d = (_manualIds[c] + _droneIds[c]) * dt;
                    d = Math.Min(d, _rem[c]);
                    // rare IDs leave with the burn (expected value)
                    for (int t = 1; t < 5; t++)
                    {
                        var def = _world.RareDef((V2Rare)t);
                        if ((int)def.HomeCategory != c || _rem[c] <= 0 || _rareRem[t] <= 0)
                        {
                            continue;
                        }

                        double rho = Math.Min(1.0, _rareRem[t] / _rem[c]);
                        double s = _cfg.RareSeekManual;
                        double manualFrac = s * rho / (1.0 + (s - 1.0) * rho);
                        double found = Math.Min(_rareRem[t], (_manualIds[c] * manualFrac + _droneIds[c] * rho) * dt);
                        _rareRem[t] -= found;
                        rareFound += found;
                    }

                    _rem[c] -= d;
                    burnedTick += d;
                    _clearedByDrones += _droneIds[c] * dt <= d ? _droneIds[c] * dt : d;
                }

                _clearedTotal += burnedTick;
                double dCred = r.CreditsPerSec * dt;
                _wallet += dCred;
                _earned += dCred;
                double fuelBurn = r.FuelUnitsPerSec * dt;
                double room = _tankCapacityUnits - _fuelTankUnits;
                double fit = Math.Min(room, fuelBurn);
                _fuelTankUnits += fit;
                _fuelProducedUnits += fuelBurn;
                _fuelOverflowUnits += fuelBurn - fit;
                // V2.1: overflow fuel is paid out at the world's fixed rate (furnace yield not applied)
                double overflowCredits = (fuelBurn - fit) * _overflowCreditsPerUnit;
                _wallet += overflowCredits;
                _earned += overflowCredits;
                _overflowCredits += overflowCredits;
                _rareCredits += _lastRareRate * dt;
                _buoyIdsTotal += _lastBuoyIdsPerSec * dt;

                _time += dt;
                double progress = _clearedTotal / _n0 * 100.0;
                double min = _time / 60.0;
                MarkProgress(progress, min);
                if (_result.TankFullMin < 0 && _fuelTankUnits >= _tankCapacityUnits - 1e-6)
                {
                    _result.TankFullMin = min;
                    _result.TankFullAtProgressPercent = progress;
                }

                if (min >= 30 && _result.RareFoundFirst30Min == 0)
                {
                    _result.RareFoundFirst30Min = rareFound;
                }

                if (min >= 60 && _result.RareFoundFirst60Min == 0)
                {
                    _result.RareFoundFirst60Min = rareFound;
                }

                checkpoints.Add(new[] { _time, _clearedTotal, _clearedByDrones });

                if (_time >= nextSample)
                {
                    nextSample += 60.0;
                    double idsMin = (_clearedTotal - lastCleared);
                    var s = new V2SimSample
                    {
                        Minute = min,
                        Cleared = _clearedTotal,
                        CreditsWallet = _wallet,
                        CreditsEarned = _earned,
                        CreditsPerMin = _earned - lastEarned,
                        IdsPerMin = idsMin,
                        DroneIdsPerMin = _clearedByDrones - lastDrone,
                        FuelPercent = _fuelTankUnits / _tankCapacityUnits * 100.0,
                        ProgressPercent = progress,
                        Drones = (int)(_stats[V2Stat.CollectorCount] + _stats[V2Stat.TransporterCount] + _stats[V2Stat.DismantlerCount]),
                        QueueLimitedPercent = Math.Min(100.0, r.FurnaceUtilization * 100.0),
                    };
                    lastEarned = _earned;
                    lastCleared = _clearedTotal;
                    lastDrone = _clearedByDrones;
                    _result.Samples.Add(s);
                }

                if (_n0 - _clearedTotal < 0.5)
                {
                    _result.Finished = true;
                    break;
                }
            }

            _result.FinishMinutes = _time / 60.0;
            _result.TotalEarnedCredits = _earned;
            _result.TotalSpentCredits = _spent;
            _result.WalletAtEnd = _wallet;
            _result.FuelOverflowUnits = _fuelOverflowUnits;
            _result.OverflowCredits = _overflowCredits;
            _result.RareCreditsEarned = _rareCredits;
            _result.BuoyIdsShare = _clearedTotal > 0 ? Math.Min(1.0, _buoyIdsTotal / _clearedTotal) : 0;
            double rareBase = 0;
            for (int t = 1; t < 5; t++)
            {
                rareBase += _summary.RareCount[t] * _world.RareDef((V2Rare)t).BonusCents / 100.0;
            }

            _result.RareBonusCredits = rareBase;
            _result.RareBonusShare = _summary.TotalCreditsCents / 100.0 > 0 ? rareBase / (_summary.TotalCreditsCents / 100.0) : 0;
            _result.AutomationShareOverall = _clearedTotal > 0 ? _clearedByDrones / _clearedTotal : 0;
            ComputeWindowShares(checkpoints);
            foreach (var kv in _shop.All)
            {
                _result.FinalLevels[kv.Key] = kv.Value;
            }

            return _result;
        }

        private void MarkProgress(double progress, double min)
        {
            if (_result.Min1Pct < 0 && progress >= 1)
            {
                _result.Min1Pct = min;
            }

            if (_result.Min10Pct < 0 && progress >= 10)
            {
                _result.Min10Pct = min;
            }

            if (_result.Min50Pct < 0 && progress >= 50)
            {
                _result.Min50Pct = min;
            }

            if (_result.Min90Pct < 0 && progress >= 90)
            {
                _result.Min90Pct = min;
            }

            if (_result.Min99Pct < 0 && progress >= 99)
            {
                _result.Min99Pct = min;
            }
        }

        private void ComputeWindowShares(List<double[]> cps)
        {
            if (cps.Count == 0)
            {
                return;
            }

            double total = _clearedTotal;
            double qStart = 0.75 * total;
            double hourStart = Math.Max(0.0, cps[cps.Count - 1][0] - 3600.0);
            double qC = 0, qD = 0, hC = 0, hD = 0;
            double prevC = 0, prevD = 0;
            foreach (var p in cps)
            {
                double dC = p[1] - prevC;
                double dD = p[2] - prevD;
                prevC = p[1];
                prevD = p[2];
                if (p[1] >= qStart)
                {
                    qC += dC;
                    qD += dD;
                }

                if (p[0] >= hourStart)
                {
                    hC += dC;
                    hD += dD;
                }
            }

            _result.AutomationShareLastQuarter = qC > 0 ? qD / qC : 0;
            _result.AutomationShareLastHour = hC > 0 ? hD / hC : 0;
        }
    }
}