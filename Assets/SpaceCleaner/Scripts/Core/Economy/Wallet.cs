using System;

namespace SpaceCleaner.Core
{
    public enum ResourceKind
    {
        Credits = 0,
        Fuel = 1,
        Components = 2,
    }

    /// <summary>
    /// Player resources. All operations validate input and never produce negative
    /// balances or overflow; a failed operation leaves the wallet unchanged.
    /// </summary>
    public sealed class Wallet
    {
        private readonly long[] _amounts = new long[3];

        public long Credits => _amounts[(int)ResourceKind.Credits];
        public long Fuel => _amounts[(int)ResourceKind.Fuel];
        public long Components => _amounts[(int)ResourceKind.Components];

        public event Action<ResourceKind, long> Changed;

        public long Get(ResourceKind kind) => _amounts[(int)kind];

        public bool CanAdd(ResourceKind kind, long amount)
        {
            return amount >= 0 && SafeMath.TryAdd(_amounts[(int)kind], amount, out _);
        }

        /// <summary>Adds a non-negative amount. Returns false (and changes nothing) on negative input or overflow.</summary>
        public bool TryAdd(ResourceKind kind, long amount)
        {
            if (amount < 0)
            {
                return false;
            }

            if (amount == 0)
            {
                return true;
            }

            if (!SafeMath.TryAdd(_amounts[(int)kind], amount, out long result))
            {
                return false;
            }

            _amounts[(int)kind] = result;
            Changed?.Invoke(kind, result);
            return true;
        }

        /// <summary>Spends a strictly positive amount if the balance is sufficient.</summary>
        public bool TrySpend(ResourceKind kind, long amount)
        {
            if (amount <= 0 || _amounts[(int)kind] < amount)
            {
                return false;
            }

            _amounts[(int)kind] -= amount;
            Changed?.Invoke(kind, _amounts[(int)kind]);
            return true;
        }

        /// <summary>Restores balances from a save. Negative values are rejected.</summary>
        internal void Restore(long credits, long fuel, long components)
        {
            if (credits < 0 || fuel < 0 || components < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(credits), "Saved balances must not be negative.");
            }

            _amounts[(int)ResourceKind.Credits] = credits;
            _amounts[(int)ResourceKind.Fuel] = fuel;
            _amounts[(int)ResourceKind.Components] = components;
        }
    }
}
