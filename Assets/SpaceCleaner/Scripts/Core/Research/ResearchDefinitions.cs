using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>M12: the six directions of the technology tree (display order).</summary>
    public enum TechBranch
    {
        LifeSupport = 0,
        Mobility = 1,
        Logistics = 2,
        Salvage = 3,
        Automation = 4,
        ScanningDefense = 5,
    }

    /// <summary>
    /// M12: level of a technology. Basic technologies need no research (credits only); the others need a
    /// research in the lab first. The durations per tier are hypotheses (see <see cref="TechDefinition.ResearchSeconds"/>).
    /// </summary>
    public enum TechTier
    {
        Basic = 0,
        AdvancedI = 1,
        AdvancedII = 2,
        Industrial = 3,
        Experimental = 4,
        Final = 5,
    }

    /// <summary>Rarity of a research component (colour of its marker, scanner category).</summary>
    public enum ComponentRarity
    {
        Common = 0,
        Rare = 1,
        Experimental = 2,
    }

    /// <summary>M12: a kind of research component (satellite processor, magnetic coil…). Pure data.</summary>
    [Serializable]
    public sealed class ComponentDefinition
    {
        /// <summary>Stable id used by saves and the art ("component:&lt;id&gt;"): lowercase latin letters, digits, '_'.</summary>
        public string Id = "component";
        public string DisplayName = "Компонент";
        public ComponentRarity Rarity = ComponentRarity.Common;

        public ComponentDefinition Clone() => (ComponentDefinition)MemberwiseClone();
    }

    /// <summary>A number of components of one kind (a research requirement or a find).</summary>
    [Serializable]
    public sealed class ComponentAmount
    {
        public string ComponentId = string.Empty;
        public int Count = 1;

        public ComponentAmount Clone() => (ComponentAmount)MemberwiseClone();
    }

    /// <summary>
    /// M12: one node of the technology tree. It usually unlocks one existing shop upgrade (<see cref="UpgradeId"/>,
    /// bought for its credit price once the technology is researched); a node without an upgrade is research only.
    /// Prices of the upgrades themselves stay in <see cref="GameBalance.Upgrades"/>.
    /// </summary>
    [Serializable]
    public sealed class TechDefinition
    {
        public string Id = "tech";
        public string DisplayName = "Технология";

        /// <summary>One or two sentences: what the technology is.</summary>
        public string Description = string.Empty;

        public TechBranch Branch = TechBranch.Logistics;
        public TechTier Tier = TechTier.Basic;

        /// <summary>Optional sub-branch inside the branch (M12 scanner: "scanner"). Empty = the main line.</summary>
        public string Subtree = string.Empty;

        /// <summary>Equipment bought for credits after the research (id in <see cref="GameBalance.Upgrades"/>), or empty.</summary>
        public string UpgradeId = string.Empty;

        /// <summary>Technologies that must be researched (and their equipment bought, see <see cref="RequiresOwnedUpgrades"/>) first.</summary>
        public List<string> RequiresTechIds = new List<string>();

        /// <summary>Components used up when the research starts.</summary>
        public List<ComponentAmount> Components = new List<ComponentAmount>();

        /// <summary>Game seconds of research (0 = basic: no research, only the credit price).</summary>
        public double ResearchSeconds;

        /// <summary>Column and row of the node in the tree view (column = tier, row inside the branch).</summary>
        public int Column;
        public int Row;

        public bool NeedsResearch => ResearchSeconds > 0;

        public TechDefinition Clone()
        {
            var copy = (TechDefinition)MemberwiseClone();
            copy.RequiresTechIds = new List<string>(RequiresTechIds ?? new List<string>());
            copy.Components = new List<ComponentAmount>();
            foreach (var c in Components ?? new List<ComponentAmount>())
            {
                copy.Components.Add(c?.Clone());
            }

            return copy;
        }
    }

    /// <summary>Where a component source lies.</summary>
    public enum ComponentSourceKind
    {
        /// <summary>Inside a large wreck: released when the wreck is fully dismantled (cutter).</summary>
        Wreck = 0,

        /// <summary>A technical container floating in the sector: opened with E, no tool needed.</summary>
        Container = 1,
    }

    /// <summary>
    /// M12: a rule that places a finite number of component sources in one sector. Sources are generated
    /// deterministically from the world seed (like the debris), so a save stores only which ones were taken.
    /// </summary>
    [Serializable]
    public sealed class ComponentSourceRule
    {
        /// <summary>Sector id ("" = the landing zone).</summary>
        public string SectorId = string.Empty;

        public ComponentSourceKind Kind = ComponentSourceKind.Container;

        /// <summary>Wreck kind holding the components (Kind = Wreck). Every wreck of this kind in the sector gets one entry of <see cref="Contents"/>, in turn.</summary>
        public string WreckTypeId = string.Empty;

        /// <summary>Number of containers (Kind = Container).</summary>
        public int Count;

        /// <summary>
        /// What the sources hold, used in turn: source i gets Contents[i % Contents.Count]. One entry is
        /// "id" or "id+id" (several components in one source).
        /// </summary>
        public List<string> Contents = new List<string>();

        public ComponentSourceRule Clone()
        {
            var copy = (ComponentSourceRule)MemberwiseClone();
            copy.Contents = new List<string>(Contents ?? new List<string>());
            return copy;
        }
    }

    /// <summary>
    /// M12: the suit scanner. Numbers per generation (Mk I = index 0). Mk I is part of the suit from the start;
    /// Mk II… are the "ScannerTier" upgrades.
    /// </summary>
    [Serializable]
    public sealed class ScannerSettings
    {
        /// <summary>Radius of a pulse per generation, metres.</summary>
        public float[] RadiusByTier = { 30f, 50f, 80f, 120f, 170f, 240f };

        /// <summary>Seconds before the next pulse per generation.</summary>
        public float[] CooldownByTier = { 15f, 12f, 10f, 7f, 5f, 3f };

        /// <summary>How long found targets stay marked per generation, seconds.</summary>
        public float[] HighlightByTier = { 8f, 12f, 18f, 25f, 40f, 60f };

        /// <summary>Speed of the pulse front, metres per second (markers appear as it passes).</summary>
        public float WaveSpeed = 80f;

        /// <summary>From this generation on: distance to found components is shown.</summary>
        public int DistanceTier = 2;

        /// <summary>From this generation on: the kind of a found component (and how to get it) is shown.</summary>
        public int IdentifyTier = 3;

        /// <summary>From this generation on: components inside large wrecks are found (the wreck is marked).</summary>
        public int DeepTier = 4;

        /// <summary>From this generation on: experimental (rare) components are found.</summary>
        public int RareTier = 5;

        /// <summary>From this generation on: one find can be tracked until it is taken.</summary>
        public int TrackTier = 6;

        /// <summary>At most this many labelled markers on screen.</summary>
        public int MaxLabels = 6;

        public int Generations => Math.Min(RadiusByTier?.Length ?? 0, Math.Min(CooldownByTier?.Length ?? 0, HighlightByTier?.Length ?? 0));

        public ScannerSettings Clone()
        {
            var copy = (ScannerSettings)MemberwiseClone();
            copy.RadiusByTier = (float[])RadiusByTier?.Clone();
            copy.CooldownByTier = (float[])CooldownByTier?.Clone();
            copy.HighlightByTier = (float[])HighlightByTier?.Clone();
            return copy;
        }
    }

    /// <summary>M12: research components, the technology tree, where components are found, the lab and the scanner.</summary>
    [Serializable]
    public sealed class ResearchSettings
    {
        public List<ComponentDefinition> Components = new List<ComponentDefinition>();
        public List<TechDefinition> Techs = new List<TechDefinition>();
        public List<ComponentSourceRule> Sources = new List<ComponentSourceRule>();

        /// <summary>Research slots of the lab before any expansion.</summary>
        public int BaseLabSlots = 1;

        /// <summary>
        /// Upgrades the player must be able to afford before anything else (M12 fix of audit D1): while one of
        /// them is not owned, a purchase that would leave too few credits for it (counting the debris still
        /// collectable without it) is refused with an explanation.
        /// </summary>
        public List<string> EssentialUpgradeIds = new List<string>();

        public ScannerSettings Scanner = new ScannerSettings();

        public bool IsEmpty => (Techs == null || Techs.Count == 0) && (Components == null || Components.Count == 0);

        public ResearchSettings Clone()
        {
            var copy = (ResearchSettings)MemberwiseClone();
            copy.Components = new List<ComponentDefinition>();
            foreach (var c in Components ?? new List<ComponentDefinition>())
            {
                copy.Components.Add(c?.Clone());
            }

            copy.Techs = new List<TechDefinition>();
            foreach (var t in Techs ?? new List<TechDefinition>())
            {
                copy.Techs.Add(t?.Clone());
            }

            copy.Sources = new List<ComponentSourceRule>();
            foreach (var s in Sources ?? new List<ComponentSourceRule>())
            {
                copy.Sources.Add(s?.Clone());
            }

            copy.EssentialUpgradeIds = new List<string>(EssentialUpgradeIds ?? new List<string>());
            copy.Scanner = Scanner?.Clone();
            return copy;
        }

        public ComponentDefinition FindComponent(string id)
        {
            foreach (var c in Components ?? new List<ComponentDefinition>())
            {
                if (c != null && c.Id == id)
                {
                    return c;
                }
            }

            return null;
        }

        public int FindComponentIndex(string id)
        {
            for (int i = 0; i < (Components?.Count ?? 0); i++)
            {
                if (Components[i] != null && Components[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        public TechDefinition FindTech(string id)
        {
            foreach (var t in Techs ?? new List<TechDefinition>())
            {
                if (t != null && t.Id == id)
                {
                    return t;
                }
            }

            return null;
        }

        /// <summary>The technology that sells an upgrade, or null (an upgrade outside the tree is bought freely).</summary>
        public TechDefinition TechForUpgrade(string upgradeId)
        {
            if (string.IsNullOrEmpty(upgradeId))
            {
                return null;
            }

            foreach (var t in Techs ?? new List<TechDefinition>())
            {
                if (t != null && t.UpgradeId == upgradeId)
                {
                    return t;
                }
            }

            return null;
        }

        /// <summary>Parses a source content entry ("a+b+a") into component ids. Unknown ids are returned too (validation reports them).</summary>
        public static List<string> SplitContents(string entry)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(entry))
            {
                return result;
            }

            foreach (string part in entry.Split('+'))
            {
                string id = part.Trim();
                if (id.Length > 0)
                {
                    result.Add(id);
                }
            }

            return result;
        }

        /// <summary>Research time defaults per tier (seconds): the hypotheses from the M12 brief.</summary>
        public static double DefaultSeconds(TechTier tier)
        {
            switch (tier)
            {
                case TechTier.AdvancedI: return 150;      // 2–3 min
                case TechTier.AdvancedII: return 300;     // 5 min
                case TechTier.Industrial: return 600;     // 10 min
                case TechTier.Experimental: return 1050;  // 15–20 min
                case TechTier.Final: return 1650;         // 25–30 min
                default: return 0;
            }
        }
    }
}
