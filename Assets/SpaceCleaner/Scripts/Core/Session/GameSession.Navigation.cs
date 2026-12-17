using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// Owner requirement 1 (compass markers for goals): the objective targets the compass shows, read from authoritative state.
    /// <list type="bullet">
    /// <item>tracked active quests that point to another sector (reach / clean / recycle there): that sector's centre;</item>
    /// <item>intercepted SOS / mysterious signals of this sector: the fixed search-area centre (never the true position);</item>
    /// <item>located signals and found sites of this sector that still hold something: the site itself.</item>
    /// </list>
    /// Unknown signals (hot / cold) and encrypted ones before decryption give no direction, by design. Nothing hidden is revealed.
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>Appends the objective targets for <paramref name="sector"/>; <paramref name="pick"/> chooses the RU or EN text.</summary>
        public void CollectObjectiveTargets(int sector, List<NavTarget> into, Func<string, string, string> pick)
        {
            const long stride = 1L << 32;
            int qi = 0;
            foreach (string id in TrackedQuestIds())
            {
                var q = _questCatalog.Find(id);
                qi++;
                if (q == null || GetQuestStatus(id) != QuestStatus.Active)
                {
                    continue;
                }

                var siteForQuest = QuestSite(q);
                if (siteForQuest != null)
                {
                    int ss = QuestSector(siteForQuest.SectorId);
                    bool known = IsSiteFound(siteForQuest.Id) || SiteLocated(siteForQuest.Id);
                    if (ss == sector && !known)
                    {
                        continue; // here, but the place is not known yet: the signal marker (search area) guides instead
                    }

                    into.Add(new NavTarget
                    {
                        Kind = NavTargetKind.Quest, Key = (long)NavTargetKind.Quest * stride + qi,
                        Position = ss == sector ? new Float3(siteForQuest.X, siteForQuest.Y, siteForQuest.Z) : SectorCentre(ss),
                        Label = pick(q.TitleRu, q.TitleEn), Remaining = -1f, Urgent = id == _primaryQuest,
                    });
                    continue;
                }

                if (q.Objective != QuestObjectiveKind.ReachSector && q.Objective != QuestObjectiveKind.CleanSector && q.Objective != QuestObjectiveKind.RecycleInSector)
                {
                    continue;
                }

                int target = QuestSector(q.SectorId);
                if (target < 0 || target == sector)
                {
                    continue; // already there: the sector itself is the goal, no direction to give
                }

                into.Add(new NavTarget
                {
                    Kind = NavTargetKind.Quest, Key = (long)NavTargetKind.Quest * stride + qi, Position = SectorCentre(target),
                    Label = pick(q.TitleRu, q.TitleEn), Remaining = -1f, Urgent = id == _primaryQuest,
                });
            }

            int si = 0;
            foreach (var sig in _exploration.Signals)
            {
                si++;
                var site = sig.SiteId != null ? _exploration.FindSite(sig.SiteId) : null;
                if (site == null || QuestSector(site.SectorId) != sector)
                {
                    continue;
                }

                var status = GetSignalStatus(sig.Id);
                if (status == SignalStatus.Intercepted && !IsSiteFound(site.Id) && (sig.Category == SignalCategory.Sos || sig.Category == SignalCategory.Mysterious))
                {
                    into.Add(new NavTarget
                    {
                        Kind = NavTargetKind.Signal, Key = (long)NavTargetKind.Signal * stride + si, Position = SignalSearchCentre(sig.Id),
                        Label = pick(sig.TitleRu, sig.TitleEn), Remaining = -1f,
                    });
                }
            }

            int ki = 0;
            foreach (var site in _exploration.Sites)
            {
                ki++;
                if (QuestSector(site.SectorId) != sector || !SiteWorthVisiting(site))
                {
                    continue;
                }

                into.Add(new NavTarget
                {
                    Kind = NavTargetKind.Site, Key = (long)NavTargetKind.Site * stride + ki, Position = new Float3(site.X, site.Y, site.Z),
                    Label = pick(site.TitleRu, site.TitleEn), Remaining = -1f,
                });
            }
        }

        /// <summary>A site is shown once its position is known (found, or its signal located) and while a find is left in it.</summary>
        private bool SiteWorthVisiting(SiteDefinition site)
        {
            if (!IsSiteFound(site.Id) && !SiteLocated(site.Id))
            {
                return false;
            }

            foreach (var f in site.Finds)
            {
                if (!IsFindTaken(f.Id))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The derelict a field-work quest points to (survey / restore / recover / investigate), or null.</summary>
        private SiteDefinition QuestSite(QuestDefinition q)
        {
            switch (q.Objective)
            {
                case QuestObjectiveKind.SurveySite:
                case QuestObjectiveKind.RestoreSystem:
                    return _exploration.FindSite(q.TargetId);
                case QuestObjectiveKind.RecoverFind:
                    foreach (var site in _exploration.Sites)
                    {
                        if (site.Finds.Exists(f => f.Id == q.TargetId))
                        {
                            return site;
                        }
                    }

                    return null;
                case QuestObjectiveKind.InvestigateSignal:
                    var sig = _exploration.FindSignal(q.TargetId);
                    return sig != null && sig.SiteId != null ? _exploration.FindSite(sig.SiteId) : null;
                default:
                    return null;
            }
        }

        private bool SiteLocated(string siteId)
        {
            foreach (var sig in _exploration.Signals)
            {
                if (sig.SiteId == siteId && GetSignalStatus(sig.Id) == SignalStatus.Located)
                {
                    return true;
                }
            }

            return false;
        }

        private IEnumerable<string> TrackedQuestIds()
        {
            if (_primaryQuest != null)
            {
                yield return _primaryQuest;
            }

            foreach (string id in _secondaryQuests)
            {
                yield return id;
            }
        }

        /// <summary>The landing zone (0) has no layout; like <see cref="GetSectorCenter"/> it is the world origin.</summary>
        private Float3 SectorCentre(int sector) => GetSectorCenter(sector);
    }
}
