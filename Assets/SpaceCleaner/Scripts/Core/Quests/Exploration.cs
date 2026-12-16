using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>M21 radio signal categories (master plan §7).</summary>
    public enum SignalCategory
    {
        /// <summary>Exact coordinates.</summary>
        Corporate = 0,

        /// <summary>An approximate search area.</summary>
        Sos = 1,

        /// <summary>Found by signal strength (hot / cold).</summary>
        Unknown = 2,

        /// <summary>Needs a decryption technology first.</summary>
        Encrypted = 3,

        /// <summary>Old recordings (no place to go, a story log).</summary>
        Archive = 4,

        /// <summary>Story chains.</summary>
        Mysterious = 5,
    }

    public enum SignalStatus
    {
        NotHeard = 0,

        /// <summary>Intercepted by the helmet: a sound, a notice, a PDA entry. The search may wait.</summary>
        Intercepted = 1,

        /// <summary>Coordinates known: the site is on the map and in the log.</summary>
        Located = 2,

        /// <summary>The site was reached (or the archive heard to the end).</summary>
        Resolved = 3,
    }

    /// <summary>M22 kinds of exploration sites.</summary>
    public enum SiteKind
    {
        EscapePod = 0,
        SmallFreighter = 1,
        LargeShip = 2,
        Station = 3,
        SecretLab = 4,
        StorySite = 5,
    }

    /// <summary>
    /// M22: the systems of a derelict are independent (restoring power does not restore gravity or air by itself).
    /// </summary>
    [Flags]
    public enum SiteSystems
    {
        None = 0,
        Power = 1,
        Lights = 2,
        Gravity = 4,
        Pressure = 8,
        LifeSupport = 16,
    }

    public sealed class SignalDefinition
    {
        public string Id;
        public SignalCategory Category;
        public string TitleRu, TitleEn;

        /// <summary>The site the signal leads to (null for an archive recording).</summary>
        public string SiteId;

        /// <summary>Heard once this quest is completed (null = at once once its sector is open).</summary>
        public string AfterQuestId;

        /// <summary>Encrypted signals: decoded once this tech is researched.</summary>
        public string DecryptTechId;

        /// <summary>SOS: search radius around the true position (metres); Unknown: the strength falls off over this range.</summary>
        public float SearchRadius = 120f;
    }

    /// <summary>A system a player can bring back, and what it needs first (power before lights and life support).</summary>
    public sealed class SiteRepair
    {
        public SiteSystems System;
        public SiteSystems Needs;

        /// <summary>A component spent on the repair (null = none). Spent once.</summary>
        public string ComponentId;
    }

    public sealed class SiteFind
    {
        public string Id;
        public string TitleRu, TitleEn;
        public long Credits;
        public string ComponentId;
        public int ComponentCount;

        /// <summary>A story document: kept in the archive, never recyclable.</summary>
        public bool StoryItem;

        /// <summary>Reachable only with these systems on (e.g. a sealed lab needs power).</summary>
        public SiteSystems Needs;
    }

    public sealed class SiteDefinition
    {
        public string Id;
        public SiteKind Kind;
        public string TitleRu, TitleEn;
        public string SectorId;
        public float X, Y, Z;

        /// <summary>What still works when found (usually nothing: a dark, weightless hulk).</summary>
        public SiteSystems Initial;

        public readonly List<SiteRepair> Repairs = new List<SiteRepair>();
        public readonly List<SiteFind> Finds = new List<SiteFind>();
    }

    /// <summary>
    /// M21/M22 content: signals and the sites they lead to. The first vertical slice is ONE complete site (the escape pod
    /// "Kestrel-4"); the master plan's 19 sites are a hypothesis to scale to only after it is tested.
    /// </summary>
    public sealed class ExplorationCatalog
    {
        public const int DataVersion = 1;

        public readonly List<SignalDefinition> Signals = new List<SignalDefinition>();
        public readonly List<SiteDefinition> Sites = new List<SiteDefinition>();

        public SignalDefinition FindSignal(string id) => Signals.Find(s => s.Id == id);

        public SiteDefinition FindSite(string id) => Sites.Find(s => s.Id == id);

        public static ExplorationCatalog CreateDefaults()
        {
            var c = new ExplorationCatalog();
            var pod = new SiteDefinition
            {
                Id = "site_kestrel_pod", Kind = SiteKind.EscapePod, SectorId = "satellite_belt", X = 1380f, Y = -60f, Z = 1430f,
                TitleRu = "Спасательная капсула «Пустельга-4»", TitleEn = "Escape pod Kestrel-4",
                Initial = SiteSystems.None,
            };
            pod.Repairs.Add(new SiteRepair { System = SiteSystems.Power, Needs = SiteSystems.None, ComponentId = "energy_core" });
            pod.Repairs.Add(new SiteRepair { System = SiteSystems.Lights, Needs = SiteSystems.Power });
            pod.Repairs.Add(new SiteRepair { System = SiteSystems.Pressure, Needs = SiteSystems.Power });
            pod.Finds.Add(new SiteFind { Id = "find_kestrel_log", TitleRu = "Бортовой журнал «Пустельги-4»", TitleEn = "Kestrel-4 flight log", StoryItem = true });
            pod.Finds.Add(new SiteFind { Id = "find_kestrel_locker", TitleRu = "Аварийный шкафчик", TitleEn = "Emergency locker", Credits = 2_500, ComponentId = "hydraulic_drive", ComponentCount = 1, Needs = SiteSystems.Power });
            c.Sites.Add(pod);
            c.Signals.Add(new SignalDefinition
            {
                Id = "sig_kestrel_sos", Category = SignalCategory.Sos, SiteId = pod.Id, AfterQuestId = "q_story_belt", SearchRadius = 150f,
                TitleRu = "SOS: спасательная капсула", TitleEn = "SOS: an escape pod",
            });
            c.Signals.Add(new SignalDefinition
            {
                Id = "sig_archive_first_crew", Category = SignalCategory.Archive, AfterQuestId = "q_story_first_batch",
                TitleRu = "Архив: смена №1", TitleEn = "Archive: shift no. 1",
            });
            return c;
        }

        public List<string> Validate()
        {
            var problems = new List<string>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in Signals)
            {
                if (string.IsNullOrEmpty(s.Id) || !ids.Add(s.Id))
                {
                    problems.Add("Signal id empty or repeated: " + s.Id);
                }

                if (s.SiteId != null && FindSite(s.SiteId) == null)
                {
                    problems.Add("Signal " + s.Id + " leads to an unknown site " + s.SiteId + ".");
                }

                if (s.Category == SignalCategory.Encrypted && string.IsNullOrEmpty(s.DecryptTechId))
                {
                    problems.Add("Encrypted signal " + s.Id + " has no decryption tech.");
                }
            }

            foreach (var site in Sites)
            {
                if (string.IsNullOrEmpty(site.Id) || !ids.Add(site.Id))
                {
                    problems.Add("Site id empty or repeated: " + site.Id);
                }

                foreach (var f in site.Finds)
                {
                    if (string.IsNullOrEmpty(f.Id) || !ids.Add(f.Id))
                    {
                        problems.Add("Find id empty or repeated: " + f.Id);
                    }
                }
            }

            return problems;
        }
    }

    public enum SiteOutcome
    {
        Ok = 0,
        Unknown = 1,
        NotFound = 2,
        AlreadyDone = 3,
        NeedsSystem = 4,
        NeedsComponent = 5,
    }
}
