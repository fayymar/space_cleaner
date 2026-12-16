using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>M18: the processing modules of the ship's recycling bay.</summary>
    public enum ProcessingModuleKind
    {
        /// <summary>Material separator: valuable fractions are extracted before burning (credits).</summary>
        Separator = 0,

        /// <summary>Plasma furnace: alloys recovered from slag (credits).</summary>
        PlasmaFurnace = 1,

        /// <summary>Fuel condenser: volatile fractions condensed into fuel (fuel).</summary>
        FuelCondenser = 2,

        /// <summary>Catalytic reactor: the condensate is cracked into more fuel (fuel).</summary>
        CatalyticReactor = 3,

        /// <summary>Spectral sorter: precise sorting, less material lost in mixed batches (credits).</summary>
        SpectralSorter = 4,

        /// <summary>Improved processing chamber: the station processes faster (throughput, not money per unit).</summary>
        ImprovedChamber = 5,
    }

    /// <summary>One module: data only (cost, prerequisite, effect). Numbers are M18 hypotheses for playtest.</summary>
    public sealed class ProcessingModuleDefinition
    {
        public string Id;
        public ProcessingModuleKind Kind;
        public long CostCredits;

        /// <summary>Module that must be installed first (null = none).</summary>
        public string RequiresModuleId;

        /// <summary>Upgrade that must be owned first (e.g. the station for the chamber), null = none.</summary>
        public string RequiresUpgradeId;

        /// <summary>Extra credits per recycled unit, percent of the base payout.</summary>
        public int CreditsPercent;

        /// <summary>Extra fuel per recycled unit, percent of the base payout.</summary>
        public int FuelPercent;

        /// <summary>Extra processing speed of the station, percent.</summary>
        public int ThroughputPercent;
    }

    /// <summary>
    /// M18 module catalogue. Kept apart from <see cref="GameBalance"/> on purpose: the modules are a new, separately
    /// versioned data set (its own <see cref="DataVersion"/>), so adding or tuning them never rewrites the pinned balance
    /// defaults that old balance assets migrate from.
    /// </summary>
    public sealed class ProcessingModuleCatalog
    {
        public const int DataVersion = 1;

        public readonly List<ProcessingModuleDefinition> Modules = new List<ProcessingModuleDefinition>();

        /// <summary>Hypothesis values (see docs/M18_INDUSTRIAL.md): +35 % credits and +35 % fuel with every module.</summary>
        public static ProcessingModuleCatalog CreateDefaults()
        {
            var c = new ProcessingModuleCatalog();
            c.Modules.Add(new ProcessingModuleDefinition { Id = "mod_separator", Kind = ProcessingModuleKind.Separator, CostCredits = 8_000, CreditsPercent = 8 });
            c.Modules.Add(new ProcessingModuleDefinition { Id = "mod_condenser", Kind = ProcessingModuleKind.FuelCondenser, CostCredits = 10_000, FuelPercent = 15 });
            c.Modules.Add(new ProcessingModuleDefinition { Id = "mod_furnace", Kind = ProcessingModuleKind.PlasmaFurnace, CostCredits = 18_000, CreditsPercent = 12, RequiresModuleId = "mod_separator" });
            c.Modules.Add(new ProcessingModuleDefinition { Id = "mod_chamber", Kind = ProcessingModuleKind.ImprovedChamber, CostCredits = 25_000, ThroughputPercent = 40, RequiresUpgradeId = "station_1" });
            c.Modules.Add(new ProcessingModuleDefinition { Id = "mod_reactor", Kind = ProcessingModuleKind.CatalyticReactor, CostCredits = 30_000, FuelPercent = 20, RequiresModuleId = "mod_condenser" });
            c.Modules.Add(new ProcessingModuleDefinition { Id = "mod_sorter", Kind = ProcessingModuleKind.SpectralSorter, CostCredits = 45_000, CreditsPercent = 15, RequiresModuleId = "mod_furnace" });
            return c;
        }

        public ProcessingModuleDefinition Find(string id)
        {
            foreach (var m in Modules)
            {
                if (m.Id == id)
                {
                    return m;
                }
            }

            return null;
        }

        /// <summary>Problems in the data (empty = valid).</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in Modules)
            {
                if (string.IsNullOrEmpty(m.Id) || m.Id.IndexOfAny(new[] { ',', '=', ';', '\n' }) >= 0)
                {
                    problems.Add("Module id is empty or contains a save separator.");
                    continue;
                }

                if (!seen.Add(m.Id))
                {
                    problems.Add("Module " + m.Id + " is listed twice.");
                }

                if (m.CostCredits < 0 || m.CreditsPercent < 0 || m.FuelPercent < 0 || m.ThroughputPercent < 0
                    || m.CreditsPercent > 500 || m.FuelPercent > 500 || m.ThroughputPercent > 1000)
                {
                    problems.Add("Module " + m.Id + " has a negative or absurd value.");
                }

                if (m.RequiresModuleId != null && Find(m.RequiresModuleId) == null)
                {
                    problems.Add("Module " + m.Id + " requires an unknown module " + m.RequiresModuleId + ".");
                }
            }

            return problems;
        }
    }

    public enum ModuleOutcome
    {
        Installed = 0,
        Unknown = 1,
        AlreadyInstalled = 2,
        NeedsModule = 3,
        NeedsUpgrade = 4,
        NotEnoughCredits = 5,
    }

    /// <summary>Where a piece was recycled (one payout formula for all of them).</summary>
    public enum RecycleChannel
    {
        Capsule = 0,
        Container = 1,
        Station = 2,
        Hauler = 3,
        Drone = 4,
    }

    /// <summary>What recycling a number of units pays, computed once, before anything changes.</summary>
    public readonly struct RecyclePayout
    {
        public readonly long Units;
        public readonly long Credits;
        public readonly long Fuel;
        public readonly bool Ok;

        public RecyclePayout(long units, long credits, long fuel, bool ok)
        {
            Units = units;
            Credits = credits;
            Fuel = fuel;
            Ok = ok;
        }
    }
}
