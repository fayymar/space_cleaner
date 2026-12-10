using System;

namespace SpaceCleaner.Core
{
    public enum OxygenStatus
    {
        Normal = 0,
        Warning = 1,
        Critical = 2,
        Depleted = 3,
    }

    /// <summary>
    /// Suit oxygen in seconds. The value is always kept within [0, Capacity] and is never NaN.
    /// Drains outside the capsule and refills inside it.
    /// </summary>
    public sealed class OxygenTank
    {
        private readonly double _warningFraction;
        private readonly double _criticalFraction;

        public OxygenTank(double capacitySeconds, double warningFraction, double criticalFraction)
        {
            if (!(capacitySeconds > 0) || !SafeMath.IsFinite(capacitySeconds))
            {
                throw new ArgumentOutOfRangeException(nameof(capacitySeconds));
            }

            Capacity = capacitySeconds;
            Current = capacitySeconds;
            _warningFraction = warningFraction;
            _criticalFraction = criticalFraction;
        }

        public double Capacity { get; private set; }
        public double Current { get; private set; }
        public double Fraction => Current / Capacity;
        public bool IsDepleted => Current <= 0.0;

        public OxygenStatus Status
        {
            get
            {
                if (Current <= 0.0)
                {
                    return OxygenStatus.Depleted;
                }

                double f = Fraction;
                if (f <= _criticalFraction)
                {
                    return OxygenStatus.Critical;
                }

                return f <= _warningFraction ? OxygenStatus.Warning : OxygenStatus.Normal;
            }
        }

        /// <summary>Consumes oxygen. Invalid (negative, NaN, infinite) inputs are ignored.</summary>
        public void Drain(double deltaSeconds, double ratePerSecond)
        {
            if (!IsValidStep(deltaSeconds, ratePerSecond))
            {
                return;
            }

            Current = SafeMath.ClampFinite(Current - deltaSeconds * ratePerSecond, 0.0, Capacity);
        }

        /// <summary>Restores oxygen. Invalid inputs are ignored.</summary>
        public void Refill(double deltaSeconds, double ratePerSecond)
        {
            if (!IsValidStep(deltaSeconds, ratePerSecond))
            {
                return;
            }

            Current = SafeMath.ClampFinite(Current + deltaSeconds * ratePerSecond, 0.0, Capacity);
        }

        public void FillToMax() => Current = Capacity;

        /// <summary>Sets the current value (used by saves and debug tools); clamped to [0, Capacity].</summary>
        public void SetCurrent(double seconds) => Current = SafeMath.ClampFinite(seconds, 0.0, Capacity);

        /// <summary>Changes the tank size (upgrade). The current amount is clamped to the new size.</summary>
        public void SetCapacity(double capacitySeconds)
        {
            if (!(capacitySeconds > 0) || !SafeMath.IsFinite(capacitySeconds))
            {
                throw new ArgumentOutOfRangeException(nameof(capacitySeconds));
            }

            Capacity = capacitySeconds;
            Current = SafeMath.ClampFinite(Current, 0.0, Capacity);
        }

        private static bool IsValidStep(double delta, double rate)
        {
            return delta > 0 && rate >= 0 && SafeMath.IsFinite(delta) && SafeMath.IsFinite(rate);
        }
    }
}
