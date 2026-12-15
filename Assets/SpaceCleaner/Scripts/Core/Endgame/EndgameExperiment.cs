using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M15 experiment (feature flag, NOT in the main progression): the optional fourth sector "Great Orbital Junkyard"
    /// holding most of the orbit's billion logical units as large <see cref="DebrisAggregate"/>s — megaclumps of stations,
    /// hulls and industrial structures processed in bulk by deployable harvester rigs. No GameObject, no ledger record per
    /// unit: an aggregate is a stable id with a remaining amount. The sector is added to a copy of the balance only when
    /// the flag is on; returning home never needs it.
    /// </summary>
    public sealed class EndgameSettings
    {
        /// <summary>Logical units of all aggregates together.</summary>
        public long TotalUnits = 1_000_000_000;

        public int AggregateCount = 60;

        /// <summary>Units processed per second by one rig, per rig tier (the endgame production ladder).</summary>
        public double[] RigRateByTier = { 2_500, 6_000, 12_500 };

        /// <summary>Rigs bought / research levels: number of rigs the player may deploy, per stage.</summary>
        public int[] RigCountByStage = { 2, 4, 6, 8 };

        public long[] RigCostByTier = { 100_000, 300_000, 600_000 };

        /// <summary>
        /// Economy split (9.5): bulk-processed scrap is worth far less per unit than hand-sorted debris, so a billion units
        /// do not print a billion credits. Credits and fuel per 1 000 units.
        /// </summary>
        public double CreditsPerThousand = 5.0;

        public double FuelPerThousand = 0.0;

        /// <summary>Seconds a rig needs to move to another aggregate (the player chooses; no automatic re-targeting).</summary>
        public double RelocateSeconds = 20;

        public EndgameSettings Clone()
        {
            var c = (EndgameSettings)MemberwiseClone();
            c.RigRateByTier = (double[])RigRateByTier.Clone();
            c.RigCountByStage = (int[])RigCountByStage.Clone();
            c.RigCostByTier = (long[])RigCostByTier.Clone();
            return c;
        }
    }

    /// <summary>One megaclump of the Great Orbital Junkyard: stable id, place, size, remaining units, who works it.</summary>
    public sealed class DebrisAggregate
    {
        public int Id;
        public Float3 Center;
        public float Radius;
        public long TotalUnits;
        public long RemainingUnits;
        public ReservationOwner ReservedBy;

        /// <summary>Fractional units carried between ticks (exact long accounting, no drift).</summary>
        internal double Pending;

        public double RemainingFraction => TotalUnits > 0 ? (double)RemainingUnits / TotalUnits : 0;
    }

    /// <summary>A deployed harvester rig: works one aggregate at its tier's rate.</summary>
    public sealed class HarvesterRig
    {
        public int Tier = 1;
        public int Aggregate = -1;
        public double RelocateLeft;
        public long ProcessedUnits;
    }

    /// <summary>
    /// The endgame state: aggregates, rigs, the units processed and paid. Pure logic, deterministic, saved as a few lines.
    /// Conservation: for every aggregate Total = Remaining + Processed, never negative, never restored after cleaning.
    /// </summary>
    public sealed class EndgameState
    {
        public const string SectorId = EndgameExperiment.SectorId;

        public EndgameSettings Settings { get; }
        public List<DebrisAggregate> Aggregates { get; } = new List<DebrisAggregate>();
        public List<HarvesterRig> Rigs { get; } = new List<HarvesterRig>();
        public long ProcessedUnits { get; private set; }
        public long PaidCredits { get; private set; }
        public long PaidFuel { get; private set; }
        public int Stage { get; set; }
        private double _creditRemainder, _fuelRemainder;

        public EndgameState(EndgameSettings settings, Float3 sectorCenter, float sectorRadius, ulong seed)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            var rng = DeterministicRandom.Derive(seed, 0x454E44UL); // "END"
            long left = settings.TotalUnits;
            int n = Math.Max(1, settings.AggregateCount);
            double weightSum = 0;
            var weights = new double[n];
            for (int i = 0; i < n; i++)
            {
                weights[i] = 0.4 + rng.NextDouble() * rng.NextDouble() * 3.0; // a few giants, many mid-size
                weightSum += weights[i];
            }

            for (int i = 0; i < n; i++)
            {
                long units = i == n - 1 ? left : (long)Math.Round(settings.TotalUnits * weights[i] / weightSum);
                units = Math.Max(1, Math.Min(units, left - (n - 1 - i)));
                left -= units;
                var dir = rng.OnUnitSphere();
                float k = (float)Math.Pow(rng.NextDouble(), 1.0 / 3.0) * 0.85f;
                Aggregates.Add(new DebrisAggregate
                {
                    Id = i,
                    Center = sectorCenter + new Float3(dir.X * sectorRadius * k, dir.Y * sectorRadius * 0.35f * k, dir.Z * sectorRadius * k),
                    Radius = (float)(25 + 45 * Math.Pow(weights[i] / 3.4, 0.5)),
                    TotalUnits = units,
                    RemainingUnits = units,
                });
            }
        }

        public long TotalUnits
        {
            get
            {
                long t = 0;
                foreach (var a in Aggregates)
                {
                    t += a.TotalUnits;
                }

                return t;
            }
        }

        public long RemainingUnits
        {
            get
            {
                long r = 0;
                foreach (var a in Aggregates)
                {
                    r += a.RemainingUnits;
                }

                return r;
            }
        }

        public int RigLimit => Settings.RigCountByStage[Math.Max(0, Math.Min(Stage, Settings.RigCountByStage.Length - 1))];

        /// <summary>Deploys a rig on an aggregate (a reservation: one aggregate, one rig). False when no rig is left or the aggregate is taken / empty.</summary>
        public bool TryDeployRig(int aggregate, int tier)
        {
            if (Rigs.Count >= RigLimit || !TryReserve(aggregate))
            {
                return false;
            }

            Rigs.Add(new HarvesterRig { Tier = Math.Max(1, Math.Min(tier, Settings.RigRateByTier.Length)), Aggregate = aggregate });
            return true;
        }

        /// <summary>The player moves a rig to another aggregate; it travels <see cref="EndgameSettings.RelocateSeconds"/>.</summary>
        public bool TryRelocateRig(int rig, int aggregate)
        {
            if (rig < 0 || rig >= Rigs.Count || !TryReserve(aggregate))
            {
                return false;
            }

            var r = Rigs[rig];
            Release(r.Aggregate);
            r.Aggregate = aggregate;
            r.RelocateLeft = Settings.RelocateSeconds;
            return true;
        }

        private bool TryReserve(int aggregate)
        {
            if (aggregate < 0 || aggregate >= Aggregates.Count)
            {
                return false;
            }

            var a = Aggregates[aggregate];
            if (a.ReservedBy != ReservationOwner.None || a.RemainingUnits <= 0)
            {
                return false;
            }

            a.ReservedBy = ReservationOwner.Vessel;
            return true;
        }

        private void Release(int aggregate)
        {
            if (aggregate >= 0 && aggregate < Aggregates.Count)
            {
                Aggregates[aggregate].ReservedBy = ReservationOwner.None;
            }
        }

        /// <summary>
        /// Processes for <paramref name="seconds"/> of game time (only while the game runs: no income when it is closed).
        /// Returns the units processed. An emptied aggregate frees its rig, which then waits for the player.
        /// </summary>
        public long Tick(double seconds)
        {
            if (!(seconds > 0) || double.IsInfinity(seconds))
            {
                return 0;
            }

            long done = 0;
            foreach (var r in Rigs)
            {
                if (r.Aggregate < 0)
                {
                    continue;
                }

                double work = seconds;
                if (r.RelocateLeft > 0)
                {
                    double t = Math.Min(r.RelocateLeft, work);
                    r.RelocateLeft -= t;
                    work -= t;
                }

                if (work <= 0)
                {
                    continue;
                }

                var a = Aggregates[r.Aggregate];
                a.Pending += Settings.RigRateByTier[r.Tier - 1] * work;
                long take = (long)Math.Min(a.RemainingUnits, Math.Floor(a.Pending));
                a.Pending -= take;
                a.RemainingUnits -= take;
                r.ProcessedUnits += take;
                done += take;
                if (a.RemainingUnits == 0)
                {
                    a.Pending = 0;
                    a.ReservedBy = ReservationOwner.None;
                    r.Aggregate = -1; // idle: the player picks the next one
                }
            }

            ProcessedUnits += done;
            _creditRemainder += done * Settings.CreditsPerThousand / 1000.0;
            _fuelRemainder += done * Settings.FuelPerThousand / 1000.0;
            long c = (long)Math.Floor(_creditRemainder), f = (long)Math.Floor(_fuelRemainder);
            _creditRemainder -= c;
            _fuelRemainder -= f;
            PaidCredits += c;
            PaidFuel += f;
            LastPayout = (c, f);
            return done;
        }

        /// <summary>Credits and fuel earned by the last tick (the session adds them to the wallet).</summary>
        public (long credits, long fuel) LastPayout { get; private set; }

        public bool CheckInvariants(out string problem)
        {
            long processedByRigs = 0;
            foreach (var r in Rigs)
            {
                processedByRigs += r.ProcessedUnits;
            }

            long removed = 0;
            foreach (var a in Aggregates)
            {
                if (a.RemainingUnits < 0 || a.RemainingUnits > a.TotalUnits)
                {
                    problem = "aggregate " + a.Id + " out of range";
                    return false;
                }

                removed += a.TotalUnits - a.RemainingUnits;
            }

            problem = removed == ProcessedUnits && processedByRigs == ProcessedUnits ? null : "processed units do not add up";
            return problem == null;
        }

        /// <summary>One line: "stage;processed;credits;fuel|remaining,..|tier:aggregate:relocate:processed,..".</summary>
        public string Serialize()
        {
            var sb = new StringBuilder();
            sb.Append(Stage.ToString(CultureInfo.InvariantCulture)).Append(';').Append(ProcessedUnits.ToString(CultureInfo.InvariantCulture)).Append(';')
                .Append(PaidCredits.ToString(CultureInfo.InvariantCulture)).Append(';').Append(PaidFuel.ToString(CultureInfo.InvariantCulture)).Append('|');
            for (int i = 0; i < Aggregates.Count; i++)
            {
                sb.Append(i > 0 ? "," : string.Empty).Append(Aggregates[i].RemainingUnits.ToString(CultureInfo.InvariantCulture));
            }

            sb.Append('|');
            for (int i = 0; i < Rigs.Count; i++)
            {
                var r = Rigs[i];
                sb.Append(i > 0 ? "," : string.Empty).Append(r.Tier).Append(':').Append(r.Aggregate).Append(':')
                    .Append(r.RelocateLeft.ToString("R", CultureInfo.InvariantCulture)).Append(':').Append(r.ProcessedUnits.ToString(CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        /// <summary>Restores what <see cref="Serialize"/> wrote over a freshly generated state of the same seed. False on a mismatch.</summary>
        public bool TryRestore(string text)
        {
            try
            {
                var parts = text.Split('|');
                var head = parts[0].Split(';');
                var remaining = parts[1].Length == 0 ? new string[0] : parts[1].Split(',');
                if (remaining.Length != Aggregates.Count)
                {
                    return false;
                }

                for (int i = 0; i < remaining.Length; i++)
                {
                    long v = long.Parse(remaining[i], CultureInfo.InvariantCulture);
                    if (v < 0 || v > Aggregates[i].TotalUnits)
                    {
                        return false;
                    }

                    Aggregates[i].RemainingUnits = v; // a cleaned aggregate stays cleaned
                    Aggregates[i].ReservedBy = ReservationOwner.None;
                }

                Rigs.Clear();
                if (parts.Length > 2 && parts[2].Length > 0)
                {
                    foreach (string rig in parts[2].Split(','))
                    {
                        var f = rig.Split(':');
                        var r = new HarvesterRig
                        {
                            Tier = int.Parse(f[0], CultureInfo.InvariantCulture),
                            Aggregate = int.Parse(f[1], CultureInfo.InvariantCulture),
                            RelocateLeft = double.Parse(f[2], CultureInfo.InvariantCulture),
                            ProcessedUnits = long.Parse(f[3], CultureInfo.InvariantCulture),
                        };
                        if (r.Aggregate >= 0)
                        {
                            Aggregates[r.Aggregate].ReservedBy = ReservationOwner.Vessel;
                        }

                        Rigs.Add(r);
                    }
                }

                Stage = int.Parse(head[0], CultureInfo.InvariantCulture);
                ProcessedUnits = long.Parse(head[1], CultureInfo.InvariantCulture);
                PaidCredits = long.Parse(head[2], CultureInfo.InvariantCulture);
                PaidFuel = long.Parse(head[3], CultureInfo.InvariantCulture);
                return CheckInvariants(out _);
            }
            catch (Exception e) when (e is FormatException || e is OverflowException || e is IndexOutOfRangeException)
            {
                return false;
            }
        }
    }

    /// <summary>Feature flag and sector definition of the experiment.</summary>
    public static class EndgameExperiment
    {
        public const string SectorId = "great_junkyard";

        /// <summary>A copy of the balance with the experimental fourth sector (dense clusters around the aggregates' area).</summary>
        public static GameBalance WithSector(GameBalance source)
        {
            var b = source.Clone();
            if (b.Sectors.Exists(s => s.Id == SectorId))
            {
                return b;
            }

            var belt = b.Sectors.Find(s => s.Id == "satellite_belt") ?? b.Sectors[b.Sectors.Count - 1];
            var s4 = belt.Clone();
            s4.Id = SectorId;
            s4.DisplayName = "Великая орбитальная свалка";
            s4.CenterX = belt.CenterX + 2600f;
            s4.CenterZ = belt.CenterZ + 900f;
            s4.RadiusMeters = 260f;
            s4.HalfHeightMeters = 90f;
            s4.UnlockCleanFraction = 0.25;
            s4.TintR = 0.9f;
            s4.TintG = 0.45f;
            s4.TintB = 0.9f;
            b.Sectors.Add(s4);
            return b;
        }

        /// <summary>Hours to process <paramref name="units"/> at an average rate.</summary>
        public static double HoursAt(long units, double unitsPerSecond) => unitsPerSecond > 0 ? units / unitsPerSecond / 3600.0 : double.PositiveInfinity;
    }
}
