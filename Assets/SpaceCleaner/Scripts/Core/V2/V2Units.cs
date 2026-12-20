using System;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// Fixed-point units of the V2 economy. Everything authoritative is an integer:
    /// credits are stored as cents (1/100 credit), fuel as milli-units (1/1000 unit),
    /// multipliers as basis points (1/10000). No floating point ever touches a balance.
    /// </summary>
    public static class V2Units
    {
        public const long CreditCentsPerCredit = 100;
        public const long FuelMilliPerUnit = 1000;
        public const int BasisPoints = 10000;

        /// <summary>
        /// floor(amount * bp / 10000) without intermediate overflow. Rounding is always DOWN, so
        /// splitting an object into parts and rewarding each part can never pay more than the
        /// unsplit object would (sum of floors is at most the floor of the sum).
        /// </summary>
        public static bool TryApplyBasisPoints(long amount, int bp, out long result)
        {
            result = 0;
            if (amount < 0 || bp < 0)
            {
                return false;
            }

            long q = amount / BasisPoints;
            long r = amount % BasisPoints;
            if (!SafeMath.TryMultiply(q, bp, out long hi))
            {
                return false;
            }

            long lo = (r * bp) / BasisPoints; // r < 10000 and bp is an int: cannot overflow a long
            return SafeMath.TryAdd(hi, lo, out result);
        }

        public static long ApplyBasisPoints(long amount, int bp)
        {
            if (!TryApplyBasisPoints(amount, bp, out long result))
            {
                throw new OverflowException("Basis point multiplication overflowed or got a negative input.");
            }

            return result;
        }

        public static long CreditsToCents(long credits) => checked(credits * CreditCentsPerCredit);

        /// <summary>Whole credits shown to the player (floor).</summary>
        public static long CentsToCredits(long cents) => cents / CreditCentsPerCredit;

        public static long FuelUnitsToMilli(long units) => checked(units * FuelMilliPerUnit);

        /// <summary>
        /// Splits <paramref name="total"/> into <c>weights.Length</c> non-negative integer parts proportional to the
        /// weights (largest remainder method, ties go to the lower index). The parts always sum to exactly
        /// <paramref name="total"/>. With <paramref name="atLeastOne"/> every part is at least 1 when
        /// <c>total &gt;= weights.Length</c>.
        /// </summary>
        public static long[] Apportion(long total, long[] weights, bool atLeastOne)
        {
            if (weights == null || weights.Length == 0)
            {
                throw new ArgumentException("At least one weight is required.", nameof(weights));
            }

            if (total < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(total));
            }

            int n = weights.Length;
            decimal weightSum = 0m;
            for (int i = 0; i < n; i++)
            {
                if (weights[i] < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(weights), "Weights must not be negative.");
                }

                weightSum += weights[i];
            }

            var w = new decimal[n];
            for (int i = 0; i < n; i++)
            {
                w[i] = weightSum > 0m ? weights[i] : 1m;
            }

            if (weightSum <= 0m)
            {
                weightSum = n;
            }

            // Proportional shares of the whole total first (so weights equal to the parts reproduce them exactly; the hand's
            // "break off exactly the free suit volume" relies on it), then the minimum of one is enforced by moving single
            // units from the largest parts. Earlier versions reserved one unit per part before sharing, which skewed exact splits.
            var parts = new long[n];
            long distributable = total;
            var remainder = new decimal[n];
            long assigned = 0;
            for (int i = 0; i < n; i++)
            {
                decimal exact = distributable * w[i] / weightSum;
                long floor = (long)decimal.Floor(exact);
                parts[i] += floor;
                remainder[i] = exact - floor;
                assigned += floor;
            }

            long left = distributable - assigned;
            var order = new int[n];
            for (int i = 0; i < n; i++)
            {
                order[i] = i;
            }

            Array.Sort(order, (a, b) =>
            {
                int c = remainder[b].CompareTo(remainder[a]);
                return c != 0 ? c : a.CompareTo(b);
            });

            for (long k = 0; k < left; k++)
            {
                parts[order[(int)k]] += 1;
            }

            if (atLeastOne && total >= n)
            {
                for (int i = 0; i < n; i++)
                {
                    while (parts[i] < 1)
                    {
                        int donor = -1;
                        for (int j = 0; j < n; j++)
                        {
                            if (parts[j] > 1 && (donor < 0 || parts[j] > parts[donor]))
                            {
                                donor = j;
                            }
                        }

                        parts[donor] -= 1; // a donor always exists: total >= n and part i holds less than one
                        parts[i] += 1;
                    }
                }
            }

            return parts;
        }
    }
}
