using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// Assumptions of the M13 progression model about a typical player (not the config: these describe behaviour, not rules).
    /// Rates are per minute of active work in a sector, before travel and oxygen limits.
    /// </summary>
    public sealed class PlayerModelSettings
    {
        /// <summary>Pieces per minute picked up by hand in a cluster (aim, fly 2–4 m, grab).</summary>
        public double HandsPiecesPerMinute = 9;

        /// <summary>Multiplier of the piece rate per tool, at its tier 1 (the next tiers add <see cref="TierBonus"/> each).</summary>
        public double MagnetFactor = 4.0;
        public double GravityFactor = 6.0;
        public double NetFactor = 5.0;
        public double TierBonus = 0.35;

        /// <summary>Share of active time spent on wrecks with the cutter while wrecks remain (they hold 15–20 % of the units).</summary>
        public double WreckTimeShare = 0.25;

        /// <summary>Overhead of one sortie: flying back to the capsule, burning, flying out, seconds (plus oxygen refill).</summary>
        public double TripOverheadSeconds = 45;

        /// <summary>Seconds per round trip between the ship and a sector (autopilot + docking + shop visit).</summary>
        public double ShipVisitSeconds = 120;

        /// <summary>Share of the playtime the player is actually working (menus, story, exploring, idling excluded).</summary>
        public double ActiveShare = 0.8;

        /// <summary>M14: pieces per minute grow in dense clusters (less flying between pieces) compared with an even field.</summary>
        public double ClusteredRateFactor = 1.8;

        /// <summary>
        /// M14.1: share of the nominal rate the real equipment chain delivers (1 = the old nominal assumption). Measured by
        /// EconomyValidationTests: beacon Mk I ≈ 1.0, Mk III ≈ 0.42–0.54 (runs out of pieces in reach), vessel ≈ 0.12–0.16.
        /// </summary>
        public double BeaconEfficiency = 1.0;
        public double VesselEfficiency = 1.0;
    }

    /// <summary>One line of the simulated timeline.</summary>
    public readonly struct ProgressionEvent
    {
        public readonly double Minutes;
        public readonly string What;

        public ProgressionEvent(double minutes, string what)
        {
            Minutes = minutes;
            What = what;
        }

        public override string ToString() => Minutes.ToString("0", CultureInfo.InvariantCulture) + " min: " + What;
    }

    /// <summary>
    /// M13.12: a deterministic, coarse model of a playthrough on a balance config. It is NOT a measurement of real players:
    /// it combines the config's real numbers (prices, capacities, research times, component supply, automation rates,
    /// world size) with explicit assumptions about manual collection (<see cref="PlayerModelSettings"/>). It answers: is
    /// every item reachable (no dead ends) for different purchase orders, and roughly when do the milestones happen.
    /// </summary>
    public static class ProgressionModel
    {
        public enum Strategy
        {
            /// <summary>Hold capacity and hand tools first, automation when affordable.</summary>
            ManualFirst = 0,

            /// <summary>Automation as soon as possible (drones, beacons, haulers, station, vessel).</summary>
            AutomationFirst = 1,

            /// <summary>Cheapest available item first (any order).</summary>
            Cheapest = 2,

            /// <summary>M14.1: logistics first (holds, container, compactor, haulers).</summary>
            Logistics = 3,

            /// <summary>M14.1: research first (scanner generations, lab slots), then the essentials.</summary>
            ResearchFirst = 4,

            /// <summary>M14.1: poor choices first (armour, lamp, shields, jetpack before holds and tools).</summary>
            Suboptimal = 5,

            /// <summary>M14.1: only what the way home needs (holds, magnet, cutter, oxygen); the rest much later.</summary>
            RushHome = 6,

            /// <summary>M14.1: buys every item in shop order as soon as it is affordable (completionist).</summary>
            Completionist = 7,
        }

        /// <summary>One hourly snapshot of a run.</summary>
        public readonly struct Checkpoint
        {
            public readonly double Minutes, Credits, Fuel, Recycled;
            public readonly int Researched, Bought;

            public Checkpoint(double minutes, double credits, double fuel, double recycled, int researched, int bought)
            {
                Minutes = minutes;
                Credits = credits;
                Fuel = fuel;
                Recycled = recycled;
                Researched = researched;
                Bought = bought;
            }
        }

        public sealed class Result
        {
            public readonly List<ProgressionEvent> Events = new List<ProgressionEvent>();

            /// <summary>M14.1: credits in hand, fuel, recycled units, research and purchases every hour.</summary>
            public readonly List<Checkpoint> Hourly = new List<Checkpoint>();
            public double FuelGoalMinutes = double.NaN;
            public double AllBoughtMinutes = double.NaN;
            public double FullCleanMinutes = double.NaN;
            public long TotalUnits;
            public int Bought;
            public int Upgrades;
            public readonly List<string> Stuck = new List<string>();

            /// <summary>Units recycled per source over the whole run (manual, drones, beacons, vessel…).</summary>
            public readonly Dictionary<string, double> BySource = new Dictionary<string, double>();

            public string Report()
            {
                var sb = new StringBuilder();
                foreach (var e in Events)
                {
                    sb.Append(e).Append('\n');
                }

                return sb.ToString();
            }
        }

        /// <summary>Runs the model for at most <paramref name="maxHours"/> of play.</summary>
        public static Result Run(GameBalance b, Strategy strategy, PlayerModelSettings p = null, double maxHours = 40)
        {
            p = p ?? new PlayerModelSettings();
            var r = new Result { Upgrades = b.Upgrades.Count };
            var s = GameSession.CreateNew(b);
            var eq = s.Equip;

            // world, per sector: total units, wreck units, average piece units
            int sectors = s.SectorCount;
            var left = new double[sectors];
            var wreckLeft = new double[sectors];
            var pieceUnits = new double[sectors];
            for (int k = 0; k < sectors; k++)
            {
                long total = s.GetSectorTotalUnits(k);
                var (first, count) = s.GetSectorWrecks(k);
                long wrecks = 0;
                for (int w = first; w < first + count; w++)
                {
                    wrecks += s.Wrecks[w].Units;
                }

                left[k] = total;
                wreckLeft[k] = wrecks;
                r.TotalUnits += total;
                var layout = s.GetSectorLayout(k);
                pieceUnits[k] = layout != null ? (double)layout.UnitsPerChunk / Math.Max(1, layout.PiecesPerChunk) : (double)b.ComputeSmallDebrisUnits() / Math.Max(1, b.DebrisCount);
            }

            // components: the world's finite supply becomes available as the sectors are cleaned (containers are found while
            // working; wreck sources come with the dismantled wrecks)
            var supply = new Dictionary<string, double[]>();
            foreach (var src in s.ComponentSources)
            {
                foreach (int c in src.Components)
                {
                    string id = b.Research.Components[c].Id;
                    if (!supply.TryGetValue(id, out var arr))
                    {
                        supply[id] = arr = new double[sectors];
                    }

                    arr[src.Sector] += 1;
                }
            }

            var used = new Dictionary<string, double>();
            var researched = new HashSet<string>();
            var researchDone = new Dictionary<string, double>(); // tech id → minute it completes
            double credits = 0, fuel = 0, minutes = 0, recycled = 0;
            const double dt = 0.5; // minutes per step
            var owned = new HashSet<string>();
            bool fuelLogged = false, allLogged = false;
            int lastUnlocked = 0;
            r.Events.Add(new ProgressionEvent(0, "start: hands only, landing zone"));

            double Unlocked(int k) => k == 0 ? 1 : (1 - left[k - 1] / Math.Max(1, s.GetSectorTotalUnits(k - 1)) >= b.Sectors[k - 1].UnlockCleanFraction - 1e-9 ? 1 : 0);
            int Tier(UpgradeEffectKind e)
            {
                long best = 0;
                foreach (var u in b.Upgrades)
                {
                    if (u.Effect == e && owned.Contains(u.Id))
                    {
                        best = Math.Max(best, u.EffectValue);
                    }
                }

                return (int)best;
            }

            double ComponentsAvailable(string id)
            {
                if (!supply.TryGetValue(id, out var arr))
                {
                    return 0;
                }

                double got = 0;
                for (int k = 0; k < sectors; k++)
                {
                    double cleaned = 1 - left[k] / Math.Max(1, s.GetSectorTotalUnits(k));
                    got += arr[k] * Math.Min(1, (0.25 + cleaned * 3) * Unlocked(k)); // the scanner finds containers ahead of the cleaning
                }

                return got - (used.TryGetValue(id, out double u) ? u : 0);
            }

            while (minutes < maxHours * 60)
            {
                minutes += dt;

                // ---- research completes
                foreach (var pair in new List<KeyValuePair<string, double>>(researchDone))
                {
                    if (pair.Value <= minutes)
                    {
                        researched.Add(pair.Key);
                        researchDone.Remove(pair.Key);
                    }
                }

                // ---- where the player works: the most valuable open sector that still has debris
                int sector = 0;
                for (int k = sectors - 1; k >= 0; k--)
                {
                    if (Unlocked(k) > 0 && left[k] > 1)
                    {
                        sector = k;
                        break;
                    }
                }

                if (sector != lastUnlocked)
                {
                    lastUnlocked = sector;
                    r.Events.Add(new ProgressionEvent(minutes, "works in sector " + sector));
                }

                // ---- manual collection with the best hand tool, limited by the hold and oxygen (trips)
                double rate = p.HandsPiecesPerMinute;
                double best = 1;
                int mt = Tier(UpgradeEffectKind.MagnetTier), gt = Tier(UpgradeEffectKind.GravityTier), nt = Tier(UpgradeEffectKind.NetTier);
                if (mt > 0) best = Math.Max(best, p.MagnetFactor * (1 + p.TierBonus * (mt - 1)));
                if (gt > 0) best = Math.Max(best, p.GravityFactor * (1 + p.TierBonus * (gt - 1)));
                if (nt > 0) best = Math.Max(best, p.NetFactor * (1 + p.TierBonus * (nt - 1)));
                var lay = s.GetSectorLayout(sector);
                double piecesPerMin = rate * best * (lay != null && lay.IsClustered ? p.ClusteredRateFactor : 1.0);
                double unitsPerMin = piecesPerMin * pieceUnits[sector];

                long hold = b.InventoryBaseCapacityUnits;
                foreach (var u in b.Upgrades)
                {
                    if (u.Effect == UpgradeEffectKind.InventoryCapacity && owned.Contains(u.Id))
                    {
                        hold = Math.Max(hold, u.EffectValue);
                    }
                }

                int ct = Tier(UpgradeEffectKind.CompactorTier);
                double holdEff = hold * (ct > 0 ? eq.Compactor.RatioByTier[Math.Min(ct, eq.Compactor.RatioByTier.Length) - 1] : 1);
                int ctr = Tier(UpgradeEffectKind.ContainerTier);
                if (ctr > 0)
                {
                    holdEff += eq.Container.CapacityByTier[Math.Min(ctr, eq.Container.CapacityByTier.Length) - 1];
                }

                double oxygen = b.OxygenCapacitySeconds;
                foreach (var u in b.Upgrades)
                {
                    if (u.Effect == UpgradeEffectKind.OxygenCapacity && owned.Contains(u.Id))
                    {
                        oxygen = Math.Max(oxygen, u.EffectValue);
                    }
                }

                // one sortie: work until the hold is full or the oxygen runs low, then the overhead
                double workSec = Math.Min(holdEff / Math.Max(1e-6, unitsPerMin) * 60, oxygen * 0.8);
                double sortieUnits = Math.Min(holdEff, unitsPerMin * workSec / 60);
                double manualPerMin = sortieUnits / ((workSec + p.TripOverheadSeconds) / 60) * p.ActiveShare;

                // wrecks need the cutter; without it their share of the work is lost
                bool cutter = Tier(UpgradeEffectKind.CutterTier) > 0;
                double wreckShare = wreckLeft[sector] > 0 ? p.WreckTimeShare : 0;
                double manual = manualPerMin * dt;
                double fromWrecks = cutter ? manual * wreckShare : 0;
                double fromSmall = manual * (1 - wreckShare);

                // ---- automation (config rates, aggregated), working in the same sector
                double auto = 0;
                int drones = Tier(UpgradeEffectKind.DroneCount);
                if (drones > 0)
                {
                    int dtier = Math.Max(1, Tier(UpgradeEffectKind.DroneTier));
                    double speed = b.Drones.SpeedByTier[Math.Min(dtier, b.Drones.SpeedByTier.Length) - 1];
                    double range = b.Drones.RangeByTier[Math.Min(dtier, b.Drones.RangeByTier.Length) - 1];
                    double trip = 2 * (range * 0.6) / speed + b.Drones.PickupSeconds;
                    int holdPieces = eq.DroneRoles.CollectorHoldPiecesByTier[Math.Min(dtier, eq.DroneRoles.CollectorHoldPiecesByTier.Length) - 1];
                    double perDrone = holdPieces * pieceUnits[sector] / trip * 60;
                    auto += drones * perDrone * dt * 0.7; // reach and the parked capsule limit them (~70 % of the time)
                    Add(r, "collector drones", drones * perDrone * dt * 0.7);
                }

                int beacons = Tier(UpgradeEffectKind.BeaconCount);
                if (beacons > 0)
                {
                    int bt = Math.Max(1, Tier(UpgradeEffectKind.BeaconTier));
                    double perBeacon = eq.Beacon.UnitsPerSecondByTier[Math.Min(bt, eq.Beacon.UnitsPerSecondByTier.Length) - 1] * s.SectorUnitScale(sector) * 60;
                    // without haulers a beacon stops when full and the player empties it now and then (half the time)
                    double duty = Tier(UpgradeEffectKind.HaulerDroneCount) > 0 ? 1 : 0.5;
                    duty *= p.BeaconEfficiency;
                    auto += beacons * perBeacon * dt * duty;
                    Add(r, "beacons", beacons * perBeacon * dt * duty);
                }

                int vt = Tier(UpgradeEffectKind.VesselTier);
                if (vt > 0)
                {
                    double v = eq.Vessel.UnitsPerSecondByTier[Math.Min(vt, eq.Vessel.UnitsPerSecondByTier.Length) - 1] * s.SectorUnitScale(sector) * 60;
                    double duty = Tier(UpgradeEffectKind.StationTier) > 0 ? 0.9 : 0.4; // without a station it waits for unloading
                    duty *= p.VesselEfficiency;
                    auto += v * dt * duty;
                    Add(r, "salvage vessel", v * dt * duty);
                }

                int dism = Tier(UpgradeEffectKind.DismantlerDroneCount);
                if (dism > 0 && wreckLeft[sector] > 0)
                {
                    double perWreck = 4 * 2.8 / eq.DroneRoles.DismantlerCutSpeedByTier[0]; // seconds per wreck, ~4 points
                    double units = dism * 60.0 / perWreck * (s.GetSectorTotalUnits(sector) > 0 ? wreckLeft[sector] / Math.Max(1, CountWrecks(s, sector)) : 0) * dt * 0.5;
                    fromWrecks += units;
                    Add(r, "dismantler drones", units);
                }

                // the station adds its explicit bonus on what it processes (automation goes through it when there is one)
                int st = Tier(UpgradeEffectKind.StationTier);
                double bonus = st > 0 ? eq.Station.BonusCreditsPercentByTier[Math.Min(st, eq.Station.BonusCreditsPercentByTier.Length) - 1] / 100.0 : 0;

                fromWrecks = Math.Min(fromWrecks, wreckLeft[sector]);
                wreckLeft[sector] -= fromWrecks;
                double gained = Math.Min(left[sector], fromSmall + fromWrecks + auto);
                left[sector] -= gained;
                recycled += gained;
                credits += gained * b.CreditsPerUnit + auto * bonus * b.CreditsPerUnit;
                fuel += gained * b.FuelPerUnit;
                if (minutes >= (r.Hourly.Count + 1) * 60.0)
                {
                    r.Hourly.Add(new Checkpoint(minutes, credits, fuel, recycled, researched.Count, r.Bought));
                }
                Add(r, "manual", fromSmall + Math.Min(fromWrecks, manual * wreckShare));

                // the current sector is done: move on (counted in the next step)
                if (!fuelLogged && fuel >= b.FuelReturnTarget)
                {
                    fuelLogged = true;
                    r.FuelGoalMinutes = minutes;
                    r.Events.Add(new ProgressionEvent(minutes, "fuel for the way home collected (main story can end)"));
                }

                // ---- research: start every candidate whose components are there, while lab slots are free
                foreach (var cand in Candidates(b, owned, researched, strategy))
                {
                    var tech = b.Research.TechForUpgrade(cand.Id);
                    if (tech == null || !tech.NeedsResearch || researched.Contains(tech.Id) || researchDone.ContainsKey(tech.Id))
                    {
                        continue;
                    }

                    if (researchDone.Count >= LabSlots(b, owned))
                    {
                        break;
                    }

                    bool haveAll = true;
                    foreach (var c in tech.Components)
                    {
                        haveAll &= ComponentsAvailable(c.ComponentId) >= c.Count;
                    }

                    if (!haveAll)
                    {
                        continue; // not yet: the player keeps cleaning (no forced idle) and researches something else
                    }

                    foreach (var c in tech.Components)
                    {
                        used[c.ComponentId] = (used.TryGetValue(c.ComponentId, out double u) ? u : 0) + c.Count;
                    }

                    researchDone[tech.Id] = minutes + tech.ResearchSeconds / 60.0;
                }

                // ---- purchases: the best item that is for sale now; the player saves up for it when it is too expensive
                for (int buys = 0; buys < 4; buys++)
                {
                    UpgradeDefinition next = null;
                    foreach (var cand in Candidates(b, owned, researched, strategy))
                    {
                        var tech = b.Research.TechForUpgrade(cand.Id);
                        if (tech == null || !tech.NeedsResearch || researched.Contains(tech.Id))
                        {
                            next = cand;
                            break;
                        }
                    }

                    if (next == null || credits < next.CostCredits)
                    {
                        break;
                    }

                    credits -= next.CostCredits;
                    owned.Add(next.Id);
                    r.Bought++;
                    minutes += p.ShipVisitSeconds / 60.0 / 4; // a shop visit, shared by the purchases of one trip
                    if (IsMilestone(next))
                    {
                        r.Events.Add(new ProgressionEvent(minutes, "buys " + next.DisplayName + " (" + next.Id + ")"));
                    }
                }
                if (!allLogged && owned.Count == b.Upgrades.Count)
                {
                    allLogged = true;
                    r.AllBoughtMinutes = minutes;
                    r.Events.Add(new ProgressionEvent(minutes, "everything bought"));
                }

                double remaining = 0;
                foreach (double l in left)
                {
                    remaining += l;
                }

                if (remaining < 1 && double.IsNaN(r.FullCleanMinutes))
                {
                    r.FullCleanMinutes = minutes;
                    r.Events.Add(new ProgressionEvent(minutes, "the whole orbit is clean"));
                }

                if (!double.IsNaN(r.FullCleanMinutes) && allLogged)
                {
                    break; // clean and everything bought (after a clean orbit only the shop and the lab keep going)
                }
            }

            foreach (var u in b.Upgrades)
            {
                if (!owned.Contains(u.Id))
                {
                    r.Stuck.Add(u.Id);
                }
            }

            return r;
        }

        private static void Add(Result r, string key, double units) => r.BySource[key] = (r.BySource.TryGetValue(key, out double v) ? v : 0) + units;

        private static int CountWrecks(GameSession s, int sector) => Math.Max(1, s.GetSectorWrecks(sector).count);

        private static int LabSlots(GameBalance b, HashSet<string> owned)
        {
            long slots = Math.Max(1, b.Research.BaseLabSlots);
            foreach (var u in b.Upgrades)
            {
                if (u.Effect == UpgradeEffectKind.LabSlots && owned.Contains(u.Id))
                {
                    slots = Math.Max(slots, u.EffectValue);
                }
            }

            return (int)slots;
        }

        private static bool IsMilestone(UpgradeDefinition u)
            => EquipmentDefaults.IsEquipmentEffect(u.Effect) && (u.Id.EndsWith("_1", StringComparison.Ordinal) || u.Effect == UpgradeEffectKind.VesselTier || u.Effect == UpgradeEffectKind.StationTier)
               || u.Effect == UpgradeEffectKind.MagnetTier && u.EffectValue == 1 || u.Effect == UpgradeEffectKind.CutterTier && u.EffectValue == 1
               || u.Effect == UpgradeEffectKind.DroneCount && u.EffectValue == 1;

        /// <summary>Items the strategy wants, best first: prerequisites owned (research may still be needed).</summary>
        private static List<UpgradeDefinition> Candidates(GameBalance b, HashSet<string> owned, HashSet<string> researched, Strategy strategy)
        {
            var list = new List<(UpgradeDefinition u, double score)>();
            foreach (var u in b.Upgrades)
            {
                if (owned.Contains(u.Id) || (!string.IsNullOrEmpty(u.RequiresUpgradeId) && !owned.Contains(u.RequiresUpgradeId)))
                {
                    continue;
                }

                var tech = b.Research.TechForUpgrade(u.Id);
                if (tech != null)
                {
                    bool prereq = true;
                    foreach (string req in tech.RequiresTechIds)
                    {
                        var rt = b.Research.FindTech(req);
                        prereq &= rt == null || !rt.NeedsResearch || researched.Contains(req) || (rt.UpgradeId.Length > 0 && owned.Contains(rt.UpgradeId));
                        if (rt != null && rt.UpgradeId.Length > 0 && !owned.Contains(rt.UpgradeId))
                        {
                            prereq = false; // the prerequisite's equipment must be bought too (M12 rule)
                        }
                    }

                    if (!prereq)
                    {
                        continue;
                    }
                }

                bool automation = u.Effect == UpgradeEffectKind.DroneCount || u.Effect == UpgradeEffectKind.DroneTier || u.Effect == UpgradeEffectKind.BeaconCount
                                  || u.Effect == UpgradeEffectKind.BeaconTier || u.Effect == UpgradeEffectKind.HaulerDroneCount || u.Effect == UpgradeEffectKind.DismantlerDroneCount
                                  || u.Effect == UpgradeEffectKind.StationTier || u.Effect == UpgradeEffectKind.VesselTier;
                bool essential = u.Effect == UpgradeEffectKind.InventoryCapacity || u.Effect == UpgradeEffectKind.CutterTier || u.Effect == UpgradeEffectKind.MagnetTier
                                 || u.Effect == UpgradeEffectKind.OxygenCapacity;
                bool logistics = u.Effect == UpgradeEffectKind.InventoryCapacity || u.Effect == UpgradeEffectKind.ContainerTier
                                 || u.Effect == UpgradeEffectKind.CompactorTier || u.Effect == UpgradeEffectKind.HaulerDroneCount;
                bool research = u.Effect == UpgradeEffectKind.ScannerTier || u.Effect == UpgradeEffectKind.LabSlots;
                bool poor = u.Effect == UpgradeEffectKind.ArmorTier || u.Effect == UpgradeEffectKind.FlashlightTier
                            || u.Effect == UpgradeEffectKind.RadiationShieldTier || u.Effect == UpgradeEffectKind.JetpackSpeedPercent;
                double score = u.CostCredits;
                switch (strategy)
                {
                    case Strategy.ManualFirst:
                        score *= essential ? 0.3 : automation ? 2.0 : 1.0;
                        break;
                    case Strategy.AutomationFirst:
                        score *= automation ? 0.25 : essential ? 0.6 : 1.5;
                        break;
                    case Strategy.Logistics:
                        score *= logistics ? 0.2 : essential ? 0.5 : 1.5;
                        break;
                    case Strategy.ResearchFirst:
                        score *= research ? 0.15 : essential ? 0.6 : 1.4;
                        break;
                    case Strategy.Suboptimal:
                        score *= poor ? 0.1 : essential ? 3.0 : 1.0;
                        break;
                    case Strategy.RushHome:
                        score *= essential ? 0.2 : 20.0;
                        break;
                    case Strategy.Completionist:
                        score = b.Upgrades.IndexOf(u);
                        break;
                }

                list.Add((u, score));
            }

            list.Sort((x, y) => x.score.CompareTo(y.score));
            return list.ConvertAll(x => x.u);
        }
    }
}
