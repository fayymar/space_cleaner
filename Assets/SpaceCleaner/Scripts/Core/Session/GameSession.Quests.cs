using System;
using System.Collections.Generic;
using System.Globalization;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M21 quests. States: Locked → Available (contracts wait for an answer; story quests are accepted at once) → Active
    /// → Completed (the reward is paid exactly once, in the same step). A declined contract has no penalty and can be
    /// taken later. Progress is read from authoritative state; nothing respawns for a quest, and a contract the world can
    /// no longer satisfy is not offered (or is closed as Impossible, without a penalty).
    /// One primary tracked quest and up to three secondary ones.
    /// </summary>
    public sealed partial class GameSession
    {
        public const int MaxSecondaryTracked = 3;

        private QuestCatalog _questCatalog = QuestCatalog.CreateDefaults();
        private readonly Dictionary<string, QuestRecord> _quests = new Dictionary<string, QuestRecord>(StringComparer.Ordinal);
        private string _primaryQuest;
        private readonly List<string> _secondaryQuests = new List<string>();

        private sealed class QuestRecord
        {
            public QuestStatus Status;

            /// <summary>Counter value at acceptance (progress counted from here unless earlier progress counts).</summary>
            public long Baseline;
        }

        public QuestCatalog QuestCatalog => _questCatalog;

        /// <summary>A quest changed state (offered, accepted, completed, impossible).</summary>
        public event Action<QuestDefinition, QuestStatus> QuestChanged;

        public string PrimaryQuest => _primaryQuest;

        public IReadOnlyList<string> SecondaryQuests => _secondaryQuests;

        public void SetQuestCatalog(QuestCatalog catalog)
        {
            _questCatalog = catalog ?? QuestCatalog.CreateDefaults();
            _quests.Clear();
            _primaryQuest = null;
            _secondaryQuests.Clear();
        }

        public QuestStatus GetQuestStatus(string id) => _quests.TryGetValue(id ?? string.Empty, out var r) ? r.Status : QuestStatus.Locked;

        /// <summary>Progress and target of a quest (for the PDA): current never exceeds the target.</summary>
        public (long current, long target) GetQuestProgress(string id)
        {
            var q = _questCatalog.Find(id);
            if (q == null)
            {
                return (0, 0);
            }

            long target = Target(q);
            _quests.TryGetValue(id, out var rec);
            long baseline = rec != null && !q.CountsEarlierProgress && UsesBaseline(q) ? rec.Baseline : 0;
            long now = Math.Max(0, Counter(q) - baseline);
            return (Math.Min(now, target), target);
        }

        /// <summary>
        /// Moves every quest along: unlocks offers, auto-accepts story quests, completes finished ones (paying once) and
        /// closes contracts the world can no longer satisfy. Cheap; called a few times a second.
        /// </summary>
        public void TickQuests()
        {
            foreach (var q in _questCatalog.Quests)
            {
                var status = GetQuestStatus(q.Id);
                switch (status)
                {
                    case QuestStatus.Locked:
                        if (Unlocked(q) && Achievable(q, false, 0))
                        {
                            SetQuest(q, QuestStatus.Available, 0);
                            if (q.Category == QuestCategory.Story)
                            {
                                AcceptQuest(q.Id);
                            }
                        }

                        break;
                    case QuestStatus.Active:
                        var (cur, target) = GetQuestProgress(q.Id);
                        if (cur >= target)
                        {
                            Complete(q);
                        }
                        else if (!Achievable(q, true, _quests[q.Id].Baseline))
                        {
                            Untrack(q.Id);
                            SetQuest(q, QuestStatus.Impossible, _quests[q.Id].Baseline);
                        }

                        break;
                    case QuestStatus.Available:
                    case QuestStatus.Declined:
                        if (!Achievable(q, false, 0))
                        {
                            SetQuest(q, QuestStatus.Impossible, 0);
                        }

                        break;
                }
            }
        }

        /// <summary>Takes an offered or previously declined quest. It becomes tracked if a slot is free.</summary>
        public QuestOutcome AcceptQuest(string id)
        {
            var q = _questCatalog.Find(id);
            if (q == null)
            {
                return QuestOutcome.Unknown;
            }

            var s = GetQuestStatus(id);
            if (s != QuestStatus.Available && s != QuestStatus.Declined)
            {
                return QuestOutcome.WrongState;
            }

            SetQuest(q, QuestStatus.Active, Counter(q));
            if (_primaryQuest == null)
            {
                _primaryQuest = id;
            }
            else if (_secondaryQuests.Count < MaxSecondaryTracked)
            {
                _secondaryQuests.Add(id);
            }

            return QuestOutcome.Ok;
        }

        /// <summary>Declines an offered contract (no penalty; it stays in the list and can be taken later).</summary>
        public QuestOutcome DeclineQuest(string id)
        {
            var q = _questCatalog.Find(id);
            if (q == null)
            {
                return QuestOutcome.Unknown;
            }

            if (q.Category == QuestCategory.Story || GetQuestStatus(id) != QuestStatus.Available)
            {
                return QuestOutcome.WrongState;
            }

            SetQuest(q, QuestStatus.Declined, 0);
            return QuestOutcome.Ok;
        }

        /// <summary>Makes an active quest the primary tracked one (the previous primary becomes secondary if room).</summary>
        public QuestOutcome TrackQuest(string id, bool primary)
        {
            if (GetQuestStatus(id) != QuestStatus.Active)
            {
                return QuestOutcome.WrongState;
            }

            if (primary)
            {
                _secondaryQuests.Remove(id);
                if (_primaryQuest != null && _primaryQuest != id && _secondaryQuests.Count < MaxSecondaryTracked)
                {
                    _secondaryQuests.Insert(0, _primaryQuest);
                }

                _primaryQuest = id;
                return QuestOutcome.Ok;
            }

            if (_primaryQuest == id || _secondaryQuests.Contains(id))
            {
                return QuestOutcome.Ok;
            }

            if (_secondaryQuests.Count >= MaxSecondaryTracked)
            {
                return QuestOutcome.TrackLimit;
            }

            _secondaryQuests.Add(id);
            return QuestOutcome.Ok;
        }

        public void Untrack(string id)
        {
            _secondaryQuests.Remove(id);
            if (_primaryQuest == id)
            {
                _primaryQuest = _secondaryQuests.Count > 0 ? _secondaryQuests[0] : null;
                if (_primaryQuest != null)
                {
                    _secondaryQuests.RemoveAt(0);
                }
            }
        }

        /// <summary>Quests of one status in catalogue order (PDA lists).</summary>
        public void QuestsWithStatus(QuestStatus status, List<QuestDefinition> into)
        {
            into.Clear();
            foreach (var q in _questCatalog.Quests)
            {
                if (GetQuestStatus(q.Id) == status)
                {
                    into.Add(q);
                }
            }
        }

        // ------------------------------------------------------------------ rules

        private bool Unlocked(QuestDefinition q)
        {
            if (q.RequiresQuestId != null && GetQuestStatus(q.RequiresQuestId) != QuestStatus.Completed)
            {
                return false;
            }

            if (q.RequiresTechId != null && !IsTechResearched(q.RequiresTechId))
            {
                return false;
            }

            if (q.RequiresSectorId != null)
            {
                int s = QuestSector(q.RequiresSectorId);
                if (s < 0 || !IsSectorUnlocked(s))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool UsesBaseline(QuestDefinition q) => q.Objective == QuestObjectiveKind.RecycleUnits || q.Objective == QuestObjectiveKind.RecycleInSector;

        private long Target(QuestDefinition q)
        {
            switch (q.Objective)
            {
                case QuestObjectiveKind.ResearchTech:
                case QuestObjectiveKind.ReachSector:
                case QuestObjectiveKind.InvestigateSignal:
                case QuestObjectiveKind.SurveySite:
                case QuestObjectiveKind.RestoreSystem:
                case QuestObjectiveKind.RecoverFind:
                    return 1;
                default:
                    return Math.Max(1, q.Amount);
            }
        }

        /// <summary>The authoritative counter an objective reads.</summary>
        private long Counter(QuestDefinition q)
        {
            switch (q.Objective)
            {
                case QuestObjectiveKind.RecycleUnits:
                    return Ledger.RecycledUnits;
                case QuestObjectiveKind.RecycleInSector:
                    int rs = QuestSector(q.SectorId);
                    return rs >= 0 ? GetSectorRecycledUnits(rs) : 0;
                case QuestObjectiveKind.CleanSector:
                    int cs = QuestSector(q.SectorId);
                    return cs >= 0 ? (long)Math.Floor(GetSectorCleanedFraction(cs) * 1000.0) : 0;
                case QuestObjectiveKind.HoldComponents:
                    return GetComponentCount(q.TargetId);
                case QuestObjectiveKind.ResearchTech:
                    return IsTechResearched(q.TargetId) ? 1 : 0;
                case QuestObjectiveKind.ReachSector:
                    int ss = QuestSector(q.SectorId);
                    return ss >= 0 && IsSectorUnlocked(ss) ? 1 : 0;
                case QuestObjectiveKind.HaveFuel:
                    return Wallet.Fuel;
                case QuestObjectiveKind.InvestigateSignal:
                    return GetSignalStatus(q.TargetId) == SignalStatus.Resolved ? 1 : 0;
                case QuestObjectiveKind.SurveySite:
                    return IsSiteFound(q.TargetId) ? 1 : 0;
                case QuestObjectiveKind.RestoreSystem:
                    var need = (SiteSystems)q.Amount;
                    return need != SiteSystems.None && (GetSiteSystems(q.TargetId) & need) == need ? 1 : 0;
                case QuestObjectiveKind.RecoverFind:
                    return IsFindTaken(q.TargetId) ? 1 : 0;
                default:
                    return 0;
            }
        }

        /// <summary>
        /// Can the world still satisfy it? Recycling quests need enough debris left that is not recycled yet (nothing
        /// respawns); the others can always be reached (components come from caches, fuel from recycling).
        /// </summary>
        private bool Achievable(QuestDefinition q, bool accepted, long baseline)
        {
            switch (q.Objective)
            {
                case QuestObjectiveKind.RecycleUnits:
                case QuestObjectiveKind.RecycleInSector:
                    long left;
                    if (q.Objective == QuestObjectiveKind.RecycleInSector)
                    {
                        int s = QuestSector(q.SectorId);
                        if (s < 0)
                        {
                            return false;
                        }

                        left = GetSectorTotalUnits(s) - GetSectorRecycledUnits(s);
                    }
                    else
                    {
                        left = Ledger.TotalUnits - Ledger.RecycledUnits;
                    }

                    long progress = q.CountsEarlierProgress ? Counter(q) : accepted ? Counter(q) - baseline : 0;
                    long missing = Target(q) - Math.Max(0, progress);
                    return missing <= 0 || left >= missing;
                case QuestObjectiveKind.CleanSector:
                case QuestObjectiveKind.ReachSector:
                    return QuestSector(q.SectorId) >= 0;
                case QuestObjectiveKind.InvestigateSignal:
                    var sig = _exploration.FindSignal(q.TargetId);
                    return sig != null && (sig.SiteId != null || sig.Category == SignalCategory.Archive);
                case QuestObjectiveKind.SurveySite:
                case QuestObjectiveKind.RestoreSystem:
                    return _exploration.FindSite(q.TargetId) != null;
                case QuestObjectiveKind.RecoverFind:
                    return FindExists(q.TargetId);
                default:
                    return true;
            }
        }
        private bool FindExists(string findId)
        {
            foreach (var site in _exploration.Sites)
            {
                if (site.Finds.Exists(f => f.Id == findId))
                {
                    return true;
                }
            }

            return false;
        }

        private int QuestSector(string id)
        {
            if (string.IsNullOrEmpty(id) || id == StoryDatabase.LandingSectorId)
            {
                return 0;
            }

            return FindSector(id);
        }

        private void Complete(QuestDefinition q)
        {
            // checked before anything changes: a reward that does not fit keeps the quest active (no partial payment)
            if (!Wallet.CanAdd(ResourceKind.Credits, q.RewardCredits) || !Wallet.CanAdd(ResourceKind.Fuel, q.RewardFuel))
            {
                return;
            }

            Wallet.TryAdd(ResourceKind.Credits, q.RewardCredits);
            Wallet.TryAdd(ResourceKind.Fuel, q.RewardFuel);
            if (!string.IsNullOrEmpty(q.RewardComponentId) && q.RewardComponentCount > 0)
            {
                int i = Research.FindComponentIndex(q.RewardComponentId);
                if (i >= 0)
                {
                    _components[i] += q.RewardComponentCount;
                }
            }

            Untrack(q.Id);
            SetQuest(q, QuestStatus.Completed, _quests[q.Id].Baseline);
            RaiseNewUnlocks();
        }

        private void SetQuest(QuestDefinition q, QuestStatus status, long baseline)
        {
            if (!_quests.TryGetValue(q.Id, out var r))
            {
                r = new QuestRecord();
                _quests[q.Id] = r;
            }

            bool changed = r.Status != status;
            r.Status = status;
            r.Baseline = baseline;
            if (changed)
            {
                QuestChanged?.Invoke(q, status);
            }
        }

        // ------------------------------------------------------------------ save

        private void WriteQuests(List<string> records)
        {
            foreach (var pair in _quests)
            {
                if (pair.Value.Status != QuestStatus.Locked)
                {
                    records.Add("quest." + pair.Key + "=" + ((int)pair.Value.Status).ToString(CultureInfo.InvariantCulture) + ";" + pair.Value.Baseline.ToString(CultureInfo.InvariantCulture));
                }
            }

            records.Add("quests.tracked=" + (_primaryQuest ?? "-") + ";" + string.Join(",", _secondaryQuests));
        }

        private void RestoreQuests(Dictionary<string, string> records)
        {
            _quests.Clear();
            _primaryQuest = null;
            _secondaryQuests.Clear();
            foreach (var pair in records)
            {
                if (!pair.Key.StartsWith("quest.", StringComparison.Ordinal))
                {
                    continue;
                }

                var q = _questCatalog.Find(pair.Key.Substring("quest.".Length));
                var f = pair.Value.Split(';');
                if (q == null || f.Length != 2
                    || !int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int st) || st < 0 || st > (int)QuestStatus.Impossible
                    || !long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long baseline))
                {
                    continue; // unknown or damaged: the quest starts over from Locked (its reward was never paid twice)
                }

                _quests[q.Id] = new QuestRecord { Status = (QuestStatus)st, Baseline = Math.Max(0, baseline) };
            }

            if (records.TryGetValue("quests.tracked", out string tracked))
            {
                var f = tracked.Split(';');
                if (f.Length == 2)
                {
                    if (f[0] != "-" && GetQuestStatus(f[0]) == QuestStatus.Active)
                    {
                        _primaryQuest = f[0];
                    }

                    foreach (string id in f[1].Split(','))
                    {
                        if (id.Length > 0 && id != _primaryQuest && GetQuestStatus(id) == QuestStatus.Active && _secondaryQuests.Count < MaxSecondaryTracked)
                        {
                            _secondaryQuests.Add(id);
                        }
                    }
                }
            }
        }
    }
}
