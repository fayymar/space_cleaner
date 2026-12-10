using System;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// Overflow-aware arithmetic for logical quantities. Quantities in the game can grow to
    /// billions (and later beyond), so every add/multiply on counters goes through here
    /// instead of silently wrapping around.
    /// </summary>
    public static class SafeMath
    {
        public static bool TryAdd(long a, long b, out long result)
        {
            try
            {
                result = checked(a + b);
                return true;
            }
            catch (OverflowException)
            {
                result = 0;
                return false;
            }
        }

        public static bool TryMultiply(long a, long b, out long result)
        {
            try
            {
                result = checked(a * b);
                return true;
            }
            catch (OverflowException)
            {
                result = 0;
                return false;
            }
        }

        public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        /// <summary>Clamps a double into [min, max]; NaN collapses to <paramref name="min"/>.</summary>
        public static double ClampFinite(double value, double min, double max)
        {
            if (double.IsNaN(value))
            {
                return min;
            }

            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }
    }
}
