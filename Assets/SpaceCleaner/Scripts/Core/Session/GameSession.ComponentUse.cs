using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>Owner requirement 9: where a component is still needed (from the existing research and site data, no second ledger).</summary>
    public enum ComponentUseKind
    {
        /// <summary>A research not finished yet (the ship's lab).</summary>
        Research = 0,

        /// <summary>A repair of a derelict's system (M22).</summary>
        SiteRepair = 1,
    }

    public readonly struct ComponentUse
    {
        public readonly ComponentUseKind Kind;

        /// <summary>Tech id or site id.</summary>
        public readonly string TargetId;

        /// <summary>Russian display name of the tech / site title (the UI may localise ids itself).</summary>
        public readonly string Name;

        public readonly int Needed;

        public ComponentUse(ComponentUseKind kind, string targetId, string name, int needed)
        {
            Kind = kind;
            TargetId = targetId;
            Name = name;
            Needed = needed;
        }
    }

    public sealed partial class GameSession
    {
        /// <summary>Every open use of <paramref name="componentId"/>: unfinished, not running research and site repairs not done yet.</summary>
        public void ComponentUses(string componentId, List<ComponentUse> into)
        {
            into.Clear();
            foreach (var tech in Research.Techs)
            {
                if (IsTechResearched(tech) || IsResearchRunning(tech.Id))
                {
                    continue;
                }

                foreach (var c in tech.Components)
                {
                    if (c.ComponentId == componentId && c.Count > 0)
                    {
                        into.Add(new ComponentUse(ComponentUseKind.Research, tech.Id, tech.DisplayName, c.Count));
                    }
                }
            }

            foreach (var site in _exploration.Sites)
            {
                var have = GetSiteSystems(site.Id);
                foreach (var r in site.Repairs)
                {
                    if (r.ComponentId == componentId && (have & r.System) == 0)
                    {
                        into.Add(new ComponentUse(ComponentUseKind.SiteRepair, site.Id, site.TitleRu, 1));
                    }
                }
            }
        }

        private bool IsResearchRunning(string techId)
        {
            foreach (var j in ActiveResearch)
            {
                if (j.TechId == techId)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
