using System;
using System.Collections.Generic;
using System.Globalization;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M21 radio signals and M22 exploration sites, game-state side. Signals are heard once (never duplicated, never
    /// dropped), located by their own rule (coordinates, a search area, signal strength, decryption), and lead to a
    /// finite site: its systems come back one by one (power does not bring gravity or air), and each find is taken once.
    /// Nothing here respawns; death and loading never hand a find out again.
    /// </summary>
    public sealed partial class GameSession
    {
        private ExplorationCatalog _exploration = ExplorationCatalog.CreateDefaults();
        private readonly Dictionary<string, SignalStatus> _signals = new Dictionary<string, SignalStatus>(StringComparer.Ordinal);
        private readonly Dictionary<string, SiteSystems> _siteSystems = new Dictionary<string, SiteSystems>(StringComparer.Ordinal);
        private readonly HashSet<string> _sitesFound = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _findsTaken = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> _archive = new List<string>();

        /// <summary>Metres from a site at which its interior counts as found (the player sees the hulk).</summary>
        public const float SiteDiscoverMeters = 45f;

        public ExplorationCatalog Exploration => _exploration;

        /// <summary>Story documents found (never recyclable), in the order found.</summary>
        public IReadOnlyList<string> Archive => _archive;

        public event Action<SignalDefinition, SignalStatus> SignalChanged;

        public event Action<SiteDefinition> SiteFound;

        public void SetExplorationCatalog(ExplorationCatalog catalog)
        {
            _exploration = catalog ?? ExplorationCatalog.CreateDefaults();
            _signals.Clear();
            _siteSystems.Clear();
            _sitesFound.Clear();
            _findsTaken.Clear();
            _archive.Clear();
        }

        public SignalStatus GetSignalStatus(string id) => _signals.TryGetValue(id ?? string.Empty, out var s) ? s : SignalStatus.NotHeard;

        public bool IsSiteFound(string id) => id != null && _sitesFound.Contains(id);

        public bool IsFindTaken(string id) => id != null && _findsTaken.Contains(id);

        public SiteSystems GetSiteSystems(string siteId)
        {
            var site = _exploration.FindSite(siteId);
            if (site == null)
            {
                return SiteSystems.None;
            }

            return _siteSystems.TryGetValue(siteId, out var s) ? s : site.Initial;
        }

        /// <summary>Hears new signals and decodes encrypted ones; called with the quests (a few times a second).</summary>
        public void TickSignals()
        {
            foreach (var sig in _exploration.Signals)
            {
                var status = GetSignalStatus(sig.Id);
                if (status == SignalStatus.NotHeard)
                {
                    if (sig.AfterQuestId != null && GetQuestStatus(sig.AfterQuestId) != QuestStatus.Completed)
                    {
                        continue;
                    }

                    var site = sig.SiteId != null ? _exploration.FindSite(sig.SiteId) : null;
                    if (site != null)
                    {
                        int sector = QuestSector(site.SectorId);
                        if (sector < 0 || !IsSectorUnlocked(sector))
                        {
                            continue; // not heard from a closed sector: hidden places stay hidden
                        }
                    }

                    SetSignal(sig, sig.Category == SignalCategory.Corporate ? SignalStatus.Located : SignalStatus.Intercepted);
                }
                else if (status == SignalStatus.Intercepted && sig.Category == SignalCategory.Encrypted && IsTechResearched(sig.DecryptTechId))
                {
                    SetSignal(sig, SignalStatus.Located);
                }
            }
        }

        /// <summary>An archive recording was listened to the end.</summary>
        public bool MarkArchiveHeard(string signalId)
        {
            var sig = _exploration.FindSignal(signalId);
            if (sig == null || sig.Category != SignalCategory.Archive || GetSignalStatus(signalId) == SignalStatus.NotHeard)
            {
                return false;
            }

            SetSignal(sig, SignalStatus.Resolved);
            return true;
        }

        /// <summary>
        /// SOS (and mysterious) signals: the centre of the search area shown on the map, offset from the true position by a
        /// fixed amount inside the radius (the same every time: the map never lies differently after a load).
        /// </summary>
        public Float3 SignalSearchCentre(string signalId)
        {
            var sig = _exploration.FindSignal(signalId);
            var site = sig != null && sig.SiteId != null ? _exploration.FindSite(sig.SiteId) : null;
            if (site == null)
            {
                return default;
            }

            int h = StableHash(sig.Id);
            double angle = (h & 0xFFFF) / 65536.0 * Math.PI * 2.0;
            double r = sig.SearchRadius * (0.35 + 0.4 * ((h >> 16) & 0xFF) / 255.0);
            return new Float3(site.X + (float)(Math.Cos(angle) * r), site.Y, site.Z + (float)(Math.Sin(angle) * r));
        }

        /// <summary>Unknown signals: strength 0..1 at a point (1 at the site, 0 beyond the search range or another sector).</summary>
        public float SignalStrength(string signalId, int sector, Float3 at)
        {
            var sig = _exploration.FindSignal(signalId);
            var site = sig != null && sig.SiteId != null ? _exploration.FindSite(sig.SiteId) : null;
            if (site == null || QuestSector(site.SectorId) != sector)
            {
                return 0f;
            }

            float d = (at - new Float3(site.X, site.Y, site.Z)).Magnitude;
            float range = Math.Max(1f, sig.SearchRadius * 6f);
            return Math.Max(0f, 1f - d / range);
        }

        /// <summary>
        /// The player is here: a searched-for site close enough becomes found (its signal located and resolved). Cheap: a
        /// handful of sites, called a few times a second.
        /// </summary>
        public void ReportExplorerPosition(int sector, Float3 at)
        {
            foreach (var sig in _exploration.Signals)
            {
                var status = GetSignalStatus(sig.Id);
                if (status == SignalStatus.NotHeard || status == SignalStatus.Resolved || sig.SiteId == null)
                {
                    continue;
                }

                var site = _exploration.FindSite(sig.SiteId);
                if (site == null || QuestSector(site.SectorId) != sector)
                {
                    continue;
                }

                if (status == SignalStatus.Intercepted && sig.Category == SignalCategory.Encrypted)
                {
                    continue; // not before it is decoded
                }

                float d = (at - new Float3(site.X, site.Y, site.Z)).Magnitude;
                if (d <= SiteDiscoverMeters)
                {
                    if (status == SignalStatus.Intercepted)
                    {
                        SetSignal(sig, SignalStatus.Located);
                    }

                    if (_sitesFound.Add(site.Id))
                    {
                        SiteFound?.Invoke(site);
                    }

                    SetSignal(sig, SignalStatus.Resolved);
                }
            }
        }

        /// <summary>The repair rule without side effects.</summary>
        public SiteOutcome CheckRepair(string siteId, SiteSystems system)
        {
            var site = _exploration.FindSite(siteId);
            var repair = site?.Repairs.Find(r => r.System == system);
            if (repair == null)
            {
                return SiteOutcome.Unknown;
            }

            if (!_sitesFound.Contains(siteId))
            {
                return SiteOutcome.NotFound;
            }

            var on = GetSiteSystems(siteId);
            if ((on & system) != 0)
            {
                return SiteOutcome.AlreadyDone;
            }

            if ((on & repair.Needs) != repair.Needs)
            {
                return SiteOutcome.NeedsSystem;
            }

            return string.IsNullOrEmpty(repair.ComponentId) || GetComponentCount(repair.ComponentId) > 0 ? SiteOutcome.Ok : SiteOutcome.NeedsComponent;
        }

        /// <summary>Brings ONE system back (power never switches the others on by itself). A component is spent once.</summary>
        public SiteOutcome TryRepair(string siteId, SiteSystems system)
        {
            var check = CheckRepair(siteId, system);
            if (check != SiteOutcome.Ok)
            {
                return check;
            }

            var repair = _exploration.FindSite(siteId).Repairs.Find(r => r.System == system);
            if (!string.IsNullOrEmpty(repair.ComponentId))
            {
                int i = Research.FindComponentIndex(repair.ComponentId);
                if (i < 0 || _components[i] <= 0)
                {
                    return SiteOutcome.NeedsComponent;
                }

                _components[i]--;
            }

            _siteSystems[siteId] = GetSiteSystems(siteId) | system;
            return SiteOutcome.Ok;
        }

        /// <summary>Takes a find (once, ever): credits and components are paid now, story items go to the archive.</summary>
        public SiteOutcome TryTakeFind(string siteId, string findId)
        {
            var site = _exploration.FindSite(siteId);
            var find = site?.Finds.Find(f => f.Id == findId);
            if (find == null)
            {
                return SiteOutcome.Unknown;
            }

            if (!_sitesFound.Contains(siteId))
            {
                return SiteOutcome.NotFound;
            }

            if (_findsTaken.Contains(findId))
            {
                return SiteOutcome.AlreadyDone;
            }

            if ((GetSiteSystems(siteId) & find.Needs) != find.Needs)
            {
                return SiteOutcome.NeedsSystem;
            }

            if (!Wallet.CanAdd(ResourceKind.Credits, find.Credits))
            {
                return SiteOutcome.NeedsSystem;
            }

            _findsTaken.Add(findId);
            Wallet.TryAdd(ResourceKind.Credits, find.Credits);
            if (!string.IsNullOrEmpty(find.ComponentId) && find.ComponentCount > 0)
            {
                int i = Research.FindComponentIndex(find.ComponentId);
                if (i >= 0)
                {
                    _components[i] += find.ComponentCount;
                }
            }

            if (find.StoryItem)
            {
                _archive.Add(findId);
            }

            return SiteOutcome.Ok;
        }

        private void SetSignal(SignalDefinition sig, SignalStatus status)
        {
            if (GetSignalStatus(sig.Id) == status)
            {
                return;
            }

            _signals[sig.Id] = status;
            SignalChanged?.Invoke(sig, status);
        }

        private static int StableHash(string s)
        {
            unchecked
            {
                int h = (int)2166136261;
                foreach (char ch in s)
                {
                    h = (h ^ ch) * 16777619;
                }

                return h & 0x7FFFFFFF;
            }
        }

        // ------------------------------------------------------------------ save

        private void WriteExploration(List<string> records)
        {
            foreach (var pair in _signals)
            {
                records.Add("signal." + pair.Key + "=" + ((int)pair.Value).ToString(CultureInfo.InvariantCulture));
            }

            foreach (var site in _exploration.Sites)
            {
                if (_sitesFound.Contains(site.Id) || _siteSystems.ContainsKey(site.Id))
                {
                    records.Add("site." + site.Id + "=" + (_sitesFound.Contains(site.Id) ? "1" : "0") + ";" + ((int)GetSiteSystems(site.Id)).ToString(CultureInfo.InvariantCulture));
                }
            }

            if (_findsTaken.Count > 0)
            {
                var ids = new List<string>(_findsTaken);
                ids.Sort(StringComparer.Ordinal);
                records.Add("finds=" + string.Join(";", ids));
            }

            if (_archive.Count > 0)
            {
                records.Add("archive=" + string.Join(";", _archive));
            }
        }

        private void RestoreExploration(Dictionary<string, string> records)
        {
            _signals.Clear();
            _siteSystems.Clear();
            _sitesFound.Clear();
            _findsTaken.Clear();
            _archive.Clear();
            foreach (var pair in records)
            {
                if (pair.Key.StartsWith("signal.", StringComparison.Ordinal))
                {
                    var sig = _exploration.FindSignal(pair.Key.Substring("signal.".Length));
                    if (sig != null && int.TryParse(pair.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int st) && st >= 0 && st <= (int)SignalStatus.Resolved)
                    {
                        _signals[sig.Id] = (SignalStatus)st;
                    }
                }
                else if (pair.Key.StartsWith("site.", StringComparison.Ordinal))
                {
                    var site = _exploration.FindSite(pair.Key.Substring("site.".Length));
                    var f = pair.Value.Split(';');
                    if (site != null && f.Length == 2 && int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int sys))
                    {
                        if (f[0] == "1")
                        {
                            _sitesFound.Add(site.Id);
                        }

                        _siteSystems[site.Id] = (SiteSystems)(sys & 31);
                    }
                }
            }

            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var site in _exploration.Sites)
            {
                foreach (var find in site.Finds)
                {
                    known.Add(find.Id);
                }
            }

            if (records.TryGetValue("finds", out string finds))
            {
                foreach (string id in finds.Split(';'))
                {
                    if (known.Contains(id))
                    {
                        _findsTaken.Add(id); // taken stays taken: a load never hands a find out again
                    }
                }
            }

            if (records.TryGetValue("archive", out string archive))
            {
                foreach (string id in archive.Split(';'))
                {
                    if (known.Contains(id) && _findsTaken.Contains(id) && !_archive.Contains(id))
                    {
                        _archive.Add(id);
                    }
                }
            }
        }
    }
}
