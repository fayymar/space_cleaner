using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M16 Personal Data Assistant, game-state side. The PDA only READS the authoritative systems (shop rules via
    /// <see cref="CheckPurchase"/>, story mail, components, research); the only state it owns is the player's list of
    /// favourite (tracked) catalogue items, saved additively. It never buys: purchases stay at the ship's shop.
    /// </summary>
    public sealed partial class GameSession
    {
        private readonly List<string> _pdaFavorites = new List<string>();

        /// <summary>Favourite catalogue items in the order they were marked.</summary>
        public IReadOnlyList<string> PdaFavorites => _pdaFavorites;

        public bool IsPdaFavorite(string upgradeId) => upgradeId != null && _pdaFavorites.Contains(upgradeId);

        /// <summary>Marks or unmarks a catalogue item. Unknown ids are refused. Returns the new state.</summary>
        public bool SetPdaFavorite(string upgradeId, bool favorite)
        {
            if (!IsCatalogId(upgradeId))
            {
                return false;
            }

            bool has = _pdaFavorites.Contains(upgradeId);
            if (favorite && !has)
            {
                _pdaFavorites.Add(upgradeId);
            }
            else if (!favorite && has)
            {
                _pdaFavorites.Remove(upgradeId);
            }

            return favorite;
        }

        /// <summary>The whole catalogue in config order, with the shop's verdict for each item.</summary>
        public void BuildPdaCatalog(List<PdaCatalogEntry> into)
        {
            into.Clear();
            var levels = new Dictionary<UpgradeEffectKind, int>();
            var totals = new Dictionary<UpgradeEffectKind, int>();
            foreach (var u in _balance.Upgrades)
            {
                totals.TryGetValue(u.Effect, out int t);
                totals[u.Effect] = t + 1;
            }

            foreach (var u in _balance.Upgrades)
            {
                levels.TryGetValue(u.Effect, out int level);
                levels[u.Effect] = ++level;
                var check = CheckPurchase(u.Id);
                var tech = Research.TechForUpgrade(u.Id);
                into.Add(new PdaCatalogEntry
                {
                    Id = u.Id,
                    Name = u.DisplayName,
                    Effect = u.Effect,
                    EffectValue = u.EffectValue,
                    Cost = u.CostCredits,
                    Level = level,
                    Levels = totals[u.Effect],
                    Status = ToCatalogStatus(check),
                    MissingCredits = check == PurchaseOutcome.NotEnoughCredits ? Math.Max(0, u.CostCredits - Wallet.Credits) : 0,
                    RequiredTech = check == PurchaseOutcome.ResearchRequired && tech != null ? tech.DisplayName : null,
                    RequiredUpgrade = check == PurchaseOutcome.MissingPrerequisite ? u.RequiresUpgradeId : null,
                    Favorite = _pdaFavorites.Contains(u.Id),
                });
            }

            // owner requirement 3: the last owned level of a branch reads "max level"
            for (int i = 0; i < into.Count; i++)
            {
                var e = into[i];
                if (e.Status == PdaItemStatus.Owned && e.Levels > 1 && e.Level == e.Levels)
                {
                    e.Status = PdaItemStatus.MaxLevel;
                    into[i] = e;
                }
            }

            // M18: processing modules (bought at the ship's equipment terminal) follow the shop items
            int moduleIndex = 0;
            foreach (var m in _moduleCatalog.Modules)
            {
                var check = CheckModule(m.Id);
                into.Add(new PdaCatalogEntry
                {
                    Id = m.Id,
                    Name = m.Id,
                    IsModule = true,
                    ModuleKind = m.Kind,
                    Cost = m.CostCredits,
                    Level = ++moduleIndex,
                    Levels = _moduleCatalog.Modules.Count,
                    Status = ToCatalogStatus(check),
                    MissingCredits = check == ModuleOutcome.NotEnoughCredits ? Math.Max(0, m.CostCredits - Wallet.Credits) : 0,
                    RequiredUpgrade = check == ModuleOutcome.NeedsUpgrade ? m.RequiresUpgradeId : check == ModuleOutcome.NeedsModule ? m.RequiresModuleId : null,
                    Favorite = _pdaFavorites.Contains(m.Id),
                });
            }
        }

        private bool IsCatalogId(string id) => id != null && (_balance.FindUpgrade(id) != null || _moduleCatalog.Find(id) != null);

        public static PdaItemStatus ToCatalogStatus(ModuleOutcome check)
        {
            switch (check)
            {
                case ModuleOutcome.Installed: return PdaItemStatus.Available;
                case ModuleOutcome.AlreadyInstalled: return PdaItemStatus.Owned;
                case ModuleOutcome.NotEnoughCredits: return PdaItemStatus.NotEnoughCredits;
                case ModuleOutcome.NeedsModule:
                case ModuleOutcome.NeedsUpgrade: return PdaItemStatus.PreviousLevelFirst;
                default: return PdaItemStatus.Unavailable;
            }
        }

        public static PdaItemStatus ToCatalogStatus(PurchaseOutcome check)
        {
            switch (check)
            {
                case PurchaseOutcome.Purchased: return PdaItemStatus.Available;
                case PurchaseOutcome.AlreadyOwned: return PdaItemStatus.Owned;
                case PurchaseOutcome.NotEnoughCredits: return PdaItemStatus.NotEnoughCredits;
                case PurchaseOutcome.ResearchRequired: return PdaItemStatus.ResearchRequired;
                case PurchaseOutcome.MissingPrerequisite: return PdaItemStatus.PreviousLevelFirst;
                case PurchaseOutcome.ReservedForEssential: return PdaItemStatus.ReservedForEssential;
                default: return PdaItemStatus.Unavailable;
            }
        }

        /// <summary>Favourites the shop would sell right now (the HUD notifies once when one becomes available).</summary>
        public void PurchasableFavorites(List<string> into)
        {
            into.Clear();
            foreach (string id in _pdaFavorites)
            {
                if (_moduleCatalog.Find(id) != null ? CheckModule(id) == ModuleOutcome.Installed : CheckPurchase(id) == PurchaseOutcome.Purchased)
                {
                    into.Add(id);
                }
            }
        }

        private void WritePda(SaveData d)
        {
            d.PdaFavorites = new List<string>(_pdaFavorites);
        }

        private void RestorePda(SaveData save)
        {
            _pdaFavorites.Clear();
            foreach (string id in save.PdaFavorites ?? new List<string>())
            {
                // ids that left the config are dropped; duplicates are merged
                if (IsCatalogId(id) && !_pdaFavorites.Contains(id))
                {
                    _pdaFavorites.Add(id);
                }
            }
        }
    }

    /// <summary>M16 catalogue states shown in the PDA (master plan §4).</summary>
    public enum PdaItemStatus
    {
        Available = 0,
        NotEnoughCredits = 1,
        ResearchRequired = 2,
        PreviousLevelFirst = 3,
        Owned = 4,
        ReservedForEssential = 5,
        Unavailable = 6,

        /// <summary>Owner requirement 3: owned, and it is the top level of its branch (nothing more to buy there).</summary>
        MaxLevel = 7,
    }

    public struct PdaCatalogEntry
    {
        public string Id;
        public string Name;
        public UpgradeEffectKind Effect;
        public long EffectValue;
        public long Cost;

        /// <summary>1-based level within its shop branch, of <see cref="Levels"/>.</summary>
        public int Level;
        public int Levels;
        public PdaItemStatus Status;
        public long MissingCredits;
        public string RequiredTech;
        public string RequiredUpgrade;
        public bool Favorite;

        /// <summary>M18: a processing module (bought at the equipment terminal), not a shop upgrade.</summary>
        public bool IsModule;
        public ProcessingModuleKind ModuleKind;
    }
}
