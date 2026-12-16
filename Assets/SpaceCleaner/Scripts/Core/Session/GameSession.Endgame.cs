using System;

namespace SpaceCleaner.Core
{
    public enum RigOutcome
    {
        Ok = 0,
        NoEndgame = 1,
        BadTier = 2,
        LimitReached = 3,
        AggregateTaken = 4,
        NotEnoughCredits = 5,
        PreviousTierFirst = 6,
    }

    /// <summary>
    /// M24: buying and directing the harvester rigs of the Great Orbital Junkyard (still behind the M15 feature flag:
    /// <see cref="Endgame"/> exists only in a world built with the experimental sector). Prices and rates are the M15
    /// prototype values: hypotheses, not approved balance. The global billion-unit counter keeps its M15 semantics
    /// (aggregates only, no double counting with the regular sectors) until the owner decides otherwise.
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>The rig purchase rule without side effects.</summary>
        public RigOutcome CheckRig(int aggregate, int tier)
        {
            var eg = Endgame;
            if (eg == null)
            {
                return RigOutcome.NoEndgame;
            }

            if (tier < 1 || tier > eg.Settings.RigRateByTier.Length || tier > eg.Settings.RigCostByTier.Length)
            {
                return RigOutcome.BadTier;
            }

            if (tier > 1 && !HasRigOfTier(tier - 1))
            {
                return RigOutcome.PreviousTierFirst; // Mk II after a Mk I, Mk III after a Mk II
            }

            if (eg.Rigs.Count >= eg.RigLimit)
            {
                return RigOutcome.LimitReached;
            }

            if (aggregate < 0 || aggregate >= eg.Aggregates.Count || eg.Aggregates[aggregate].ReservedBy != ReservationOwner.None
                || eg.Aggregates[aggregate].RemainingUnits <= 0)
            {
                return RigOutcome.AggregateTaken;
            }

            return Wallet.Credits >= eg.Settings.RigCostByTier[tier - 1] ? RigOutcome.Ok : RigOutcome.NotEnoughCredits;
        }

        /// <summary>Buys a rig and puts it on an aggregate. Credits are taken only when the rig is really deployed.</summary>
        public RigOutcome TryBuyRig(int aggregate, int tier)
        {
            var check = CheckRig(aggregate, tier);
            if (check != RigOutcome.Ok)
            {
                return check;
            }

            long cost = Endgame.Settings.RigCostByTier[tier - 1];
            if (!Wallet.TrySpend(ResourceKind.Credits, cost))
            {
                return RigOutcome.NotEnoughCredits;
            }

            if (!Endgame.TryDeployRig(aggregate, tier))
            {
                Wallet.TryAdd(ResourceKind.Credits, cost); // cannot happen after the check; refunded to be safe
                return RigOutcome.AggregateTaken;
            }

            return RigOutcome.Ok;
        }

        private bool HasRigOfTier(int tier)
        {
            foreach (var r in Endgame.Rigs)
            {
                if (r.Tier >= tier)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Units per second of all working rigs (travelling rigs count, they arrive soon).</summary>
        public double EndgameRate()
        {
            var eg = Endgame;
            if (eg == null)
            {
                return 0;
            }

            double rate = 0;
            foreach (var r in eg.Rigs)
            {
                if (r.Aggregate >= 0)
                {
                    rate += eg.Settings.RigRateByTier[Math.Max(1, Math.Min(r.Tier, eg.Settings.RigRateByTier.Length)) - 1];
                }
            }

            return rate;
        }

        /// <summary>Hours of active play to clear what is left at the current rate (infinity with no working rig).</summary>
        public double EndgameForecastHours()
        {
            var eg = Endgame;
            if (eg == null)
            {
                return double.PositiveInfinity;
            }

            long left = 0;
            foreach (var a in eg.Aggregates)
            {
                left += a.RemainingUnits;
            }

            return EndgameExperiment.HoursAt(left, EndgameRate());
        }

        /// <summary>Hours until one aggregate is empty with its own rig (infinity without one).</summary>
        public double AggregateForecastHours(int aggregate)
        {
            var eg = Endgame;
            if (eg == null || aggregate < 0 || aggregate >= eg.Aggregates.Count)
            {
                return double.PositiveInfinity;
            }

            double rate = 0;
            foreach (var r in eg.Rigs)
            {
                if (r.Aggregate == aggregate)
                {
                    rate += eg.Settings.RigRateByTier[r.Tier - 1];
                }
            }

            return EndgameExperiment.HoursAt(eg.Aggregates[aggregate].RemainingUnits, rate);
        }
    }
}
