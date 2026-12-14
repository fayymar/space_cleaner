using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    public enum PurchaseOutcome
    {
        Purchased = 0,
        UnknownUpgrade = 1,
        AlreadyOwned = 2,
        MissingPrerequisite = 3,
        NotEnoughCredits = 4,
        NotAvailableNow = 5,

        /// <summary>M12: the technology must be researched in the lab first.</summary>
        ResearchRequired = 6,

        /// <summary>M12 (audit D1): buying this now would leave too few credits for an essential tool (the cutter).</summary>
        ReservedForEssential = 7,
    }

    /// <summary>Which upgrades the player owns. Upgrades are permanent.</summary>
    public sealed class UpgradeState
    {
        private readonly HashSet<string> _owned = new HashSet<string>();
        private readonly List<string> _ordered = new List<string>();

        public IReadOnlyList<string> Owned => _ordered;

        public bool IsOwned(string id) => id != null && _owned.Contains(id);

        internal bool Add(string id)
        {
            if (string.IsNullOrEmpty(id) || !_owned.Add(id))
            {
                return false;
            }

            _ordered.Add(id);
            return true;
        }
    }
}
