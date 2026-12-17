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
            ExtractRare(p.Units);
            return true;
        }

        /// <summary>Debug/test aid: pays <paramref name="units"/> through the one payout formula, as the capsule incinerator would.</summary>
        public bool DebugRecycleUnits(long units) => Pay(QuotePayout(units, RecycleChannel.Capsule));

        private readonly Dictionary<string, long> _rareProgress = new Dictionary<string, long>(StringComparer.Ordinal);

        /// <summary>Owner requirement 15: components made by extraction modules so far (statistics and tests).</summary>
        public long RareComponentsExtracted { get; private set; }

        /// <summary>Units processed towards the next extracted component of a module (0 when none).</summary>
        public long RareProgress(string moduleId) => _rareProgress.TryGetValue(moduleId ?? string.Empty, out long v) ? v : 0;

        /// <summary>
        /// Owner requirement 15: installed extraction modules turn processed units into components — a fixed number of units per
        /// component, the remainder carried to the next batch (and saved), so batch sizes never change the yield and nothing is lost.
        /// Called once per payout, i.e. once per recycled unit, by every recycling channel.
        /// </summary>
        private void ExtractRare(long units)
        {
            if (units <= 0)
            {
                return;
            }

            foreach (var m in _moduleCatalog.Modules)
            {
                if (m.UnitsPerComponent <= 0 || !_modules.Contains(m.Id))
                {
                    continue;
                }

                int index = Research.FindComponentIndex(m.ComponentId);
                if (index < 0)
                {
                    continue;
                }

                long progress = RareProgress(m.Id) + units;
                long made = progress / m.UnitsPerComponent;
                _rareProgress[m.Id] = progress % m.UnitsPerComponent;
                if (made > 0)
                {
                    _components[index] += made;
                    RareComponentsExtracted += made;
                }
            }
        }

        private void WriteModules(List<string> records)
        {
            if (_modules.Count > 0)
            {
                var ids = new List<string>(_modules);
                ids.Sort(StringComparer.Ordinal);
                records.Add("modules=" + string.Join(";", ids));
            }

            var rare = new List<string>();
            foreach (var pair in _rareProgress)
            {
                if (pair.Value > 0)
                {
                    rare.Add(pair.Key + ":" + pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }

            if (rare.Count > 0)
            {
                rare.Sort(StringComparer.Ordinal);
                records.Add("modules.rare=" + string.Join(";", rare));
            }
        }

        private void RestoreModules(Dictionary<string, string> records)
        {
            _rareProgress.Clear();
            if (records.TryGetValue("modules.rare", out string rare) && !string.IsNullOrEmpty(rare))
            {
                foreach (string pair in rare.Split(';'))
                {
                    int colon = pair.IndexOf(':');
                    var def = colon > 0 ? _moduleCatalog.Find(pair.Substring(0, colon)) : null;
                    if (def != null && def.UnitsPerComponent > 0
                        && long.TryParse(pair.Substring(colon + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long v))
                    {
                        _rareProgress[def.Id] = Math.Min(v, def.UnitsPerComponent - 1); // never a free component from an edited save
                    }
                }
            }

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
