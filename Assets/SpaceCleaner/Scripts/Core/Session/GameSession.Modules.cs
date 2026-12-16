using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M18: processing modules of the ship's recycling bay and the ONE payout formula every recycler uses.
    ///
    /// Rule: a payout is computed once, when a piece is recycled (ledger → Recycled), from the modules installed at that
    /// moment. Gathering, carrying, hauling and buffering never touch money, so no bonus can apply twice. Bonuses are
    /// percentages that ADD (modules + the station's own bonus), they never multiply each other.
    /// Compression changes the volume a piece takes, never its logical units, so it does not change the payout.
    /// </summary>
    public sealed partial class GameSession
    {
        private ProcessingModuleCatalog _moduleCatalog = ProcessingModuleCatalog.CreateDefaults();
        private readonly HashSet<string> _modules = new HashSet<string>(StringComparer.Ordinal);

        public ProcessingModuleCatalog ModuleCatalog => _moduleCatalog;

        public event Action<ProcessingModuleDefinition> ModuleInstalled;

        public bool IsModuleInstalled(string id) => id != null && _modules.Contains(id);

        public int InstalledModuleCount => _modules.Count;

        /// <summary>Tests and tuning: another catalogue (installed modules it does not know are dropped).</summary>
        public void SetModuleCatalog(ProcessingModuleCatalog catalog)
        {
            _moduleCatalog = catalog ?? ProcessingModuleCatalog.CreateDefaults();
            _modules.RemoveWhere(id => _moduleCatalog.Find(id) == null);
        }

        /// <summary>The install rule, without side effects (the terminal, the PDA and the purchase all use it).</summary>
        public ModuleOutcome CheckModule(string id)
        {
            var m = _moduleCatalog.Find(id);
            if (m == null)
            {
                return ModuleOutcome.Unknown;
            }

            if (_modules.Contains(id))
            {
                return ModuleOutcome.AlreadyInstalled;
            }

            if (!string.IsNullOrEmpty(m.RequiresModuleId) && !_modules.Contains(m.RequiresModuleId))
            {
                return ModuleOutcome.NeedsModule;
            }

            if (!string.IsNullOrEmpty(m.RequiresUpgradeId) && !Upgrades.IsOwned(m.RequiresUpgradeId))
            {
                return ModuleOutcome.NeedsUpgrade;
            }

            return Wallet.Credits >= m.CostCredits ? ModuleOutcome.Installed : ModuleOutcome.NotEnoughCredits;
        }

        /// <summary>Buys and installs a module (at the ship's industrial terminal). Pays nothing back, never twice.</summary>
        public ModuleOutcome TryInstallModule(string id)
        {
            var outcome = CheckModule(id);
            if (outcome != ModuleOutcome.Installed)
            {
                return outcome;
            }

            var m = _moduleCatalog.Find(id);
            if (!Wallet.TrySpend(ResourceKind.Credits, m.CostCredits))
            {
                return ModuleOutcome.NotEnoughCredits;
            }

            _modules.Add(id);
            ModuleInstalled?.Invoke(m);
            return ModuleOutcome.Installed;
        }

        public int ModuleCreditsPercent => SumModules(m => m.CreditsPercent);

        public int ModuleFuelPercent => SumModules(m => m.FuelPercent);

        public int ModuleThroughputPercent => SumModules(m => m.ThroughputPercent);

        private int SumModules(Func<ProcessingModuleDefinition, int> pick)
        {
            int sum = 0;
            foreach (var m in _moduleCatalog.Modules)
            {
                if (_modules.Contains(m.Id))
                {
                    sum += Math.Max(0, pick(m));
                }
            }

            return sum;
        }

        /// <summary>
        /// THE payout formula: base (units × per-unit rate) plus the summed percentages, rounded down; checked for overflow
        /// before anything changes. The station adds its own tier bonus to credits.
        /// </summary>
        public RecyclePayout QuotePayout(long units, RecycleChannel channel)
        {
            if (units < 0
                || !SafeMath.TryMultiply(units, _balance.CreditsPerUnit, out long credits)
                || !SafeMath.TryMultiply(units, _balance.FuelPerUnit, out long fuel))
            {
                return new RecyclePayout(units, 0, 0, false);
            }

            int creditsPct = ModuleCreditsPercent + (channel == RecycleChannel.Station ? Math.Max(0, StationBonusPercent) : 0);
            int fuelPct = ModuleFuelPercent;
            if (!Percent(credits, creditsPct, out credits) || !Percent(fuel, fuelPct, out fuel))
            {
                return new RecyclePayout(units, 0, 0, false);
            }

            return new RecyclePayout(units, credits, fuel, true);
        }

        private static bool Percent(long value, int percent, out long result)
        {
            result = value;
            if (percent <= 0)
            {
                return true;
            }

            if (!SafeMath.TryMultiply(value, 100 + percent, out long scaled))
            {
                return false;
            }

            result = scaled / 100;
            return true;
        }

        /// <summary>Pays a quote into the wallet. False (nothing paid) when the wallet could not hold it.</summary>
        private bool Pay(in RecyclePayout p)
        {
            if (!p.Ok || !Wallet.CanAdd(ResourceKind.Credits, p.Credits) || !Wallet.CanAdd(ResourceKind.Fuel, p.Fuel))
            {
                return false;
            }

            Wallet.TryAdd(ResourceKind.Credits, p.Credits);
            Wallet.TryAdd(ResourceKind.Fuel, p.Fuel);
            return true;
        }

        private void WriteModules(List<string> records)
        {
            if (_modules.Count > 0)
            {
                var ids = new List<string>(_modules);
                ids.Sort(StringComparer.Ordinal);
                records.Add("modules=" + string.Join(";", ids));
            }
        }

        private void RestoreModules(Dictionary<string, string> records)
        {
            _modules.Clear();
            if (records.TryGetValue("modules", out string list) && !string.IsNullOrEmpty(list))
            {
                foreach (string id in list.Split(';'))
                {
                    if (_moduleCatalog.Find(id) != null)
                    {
                        _modules.Add(id); // an id this build does not know is dropped (never paid for twice)
                    }
                }
            }
        }
    }
}
