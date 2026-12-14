using System;
using System.Collections.Generic;
using System.Globalization;

namespace SpaceCleaner.Core
{
    /// <summary>M12: what the technology tree shows for one node.</summary>
    public enum TechStatus
    {
        /// <summary>Required technologies are not done yet.</summary>
        Locked = 0,

        /// <summary>Can be researched now.</summary>
        Available = 1,

        /// <summary>Requirements met, but components are missing.</summary>
        MissingComponents = 2,

        Researching = 3,

        /// <summary>Researched; a research-only node (no equipment to buy).</summary>
        Researched = 4,

        /// <summary>Researched (or basic): its equipment can be bought for credits.</summary>
        AvailableToBuy = 5,

        /// <summary>Equipment bought; later levels exist.</summary>
        Purchased = 6,

        /// <summary>Equipment bought and nothing builds on it: the end of its line.</summary>
        MaxLevel = 7,
    }

    public enum ResearchOutcome
    {
        Started = 0,
        UnknownTech = 1,
        AlreadyResearched = 2,
        AlreadyRunning = 3,
        Locked = 4,
        MissingComponents = 5,
        NoFreeSlot = 6,

        /// <summary>A basic technology: nothing to research, buy its equipment.</summary>
        NoResearchNeeded = 7,
    }

    /// <summary>M12: can the capsule autopilot fly there now (one rule for the console, the tests and the HUD)?</summary>
    public enum FlightCheck
    {
        Allowed = 0,
        AlreadyThere = 1,

        /// <summary>At the ship, but no sector was chosen on the strategic table.</summary>
        NoDestination = 2,

        /// <summary>The chosen sector is closed (or gone from the config).</summary>
        DestinationLocked = 3,

        /// <summary>At the ship the capsule only flies to the sector chosen on the table.</summary>
        NotTheDestination = 4,

        /// <summary>From a sector the capsule only flies back to the ship.</summary>
        OnlyToShip = 5,

        UnknownTarget = 6,
    }

    public enum DestinationOutcome
    {
        Set = 0,
        UnknownSector = 1,
        SectorLocked = 2,
        AlreadySet = 3,
    }

    public enum OpenContainerOutcome
    {
        Opened = 0,
        Unknown = 1,
        AlreadyTaken = 2,
        NotAContainer = 3,
        SectorLocked = 4,
    }

    /// <summary>One running research.</summary>
    public sealed class ResearchJob
    {
        public string TechId;
        public double Remaining;
        public double Duration;

        public double Progress => Duration > 0 ? Math.Max(0, Math.Min(1, 1 - Remaining / Duration)) : 1;
    }

    /// <summary>Components taken from one source.</summary>
    public readonly struct ComponentFind
    {
        public readonly int SourceIndex;
        public readonly int[] Components;
        public readonly ComponentSourceKind Kind;

        public ComponentFind(int sourceIndex, int[] components, ComponentSourceKind kind)
        {
            SourceIndex = sourceIndex;
            Components = components;
            Kind = kind;
        }
    }

    public sealed partial class GameSession
    {
        /// <summary>Autopilot target code of the mother ship (sectors are 0, 1, 2…). Same as GameRoot.ShipDestination.</summary>
        public const int ShipTarget = -1;

        /// <summary>No destination chosen on the strategic table.</summary>
        public const int NoDestination = -1;

        private long[] _components = Array.Empty<long>();
        private readonly HashSet<string> _researched = new HashSet<string>();
        private readonly List<ResearchJob> _jobs = new List<ResearchJob>();
        private ComponentSource[] _sources = Array.Empty<ComponentSource>();
        private bool[] _sourceTaken = Array.Empty<bool>();
        private readonly Dictionary<int, int> _sourceByWreck = new Dictionary<int, int>();

        public event Action<TechDefinition> ResearchStarted;
        public event Action<TechDefinition> ResearchCompleted;
        public event Action<ComponentFind> ComponentsFound;
        public event Action<int> DestinationChanged;

        public ResearchSettings Research => _balance.Research ?? EmptyResearch;

        private static readonly ResearchSettings EmptyResearch = new ResearchSettings();

        /// <summary>True when the config has a technology tree.</summary>
        public bool HasTechTree => Research.Techs != null && Research.Techs.Count > 0;

        public IReadOnlyList<ComponentSource> ComponentSources => _sources;

        public IReadOnlyList<ResearchJob> ActiveResearch => _jobs;

        /// <summary>Research slots of the lab (base + bought expansions).</summary>
        public int LabSlots => Math.Max(Math.Max(1, Research.BaseLabSlots), LabSlotsBought);

        public int FreeLabSlots => Math.Max(0, LabSlots - _jobs.Count);

        private int LabSlotsBought { get; set; }

        /// <summary>Sector chosen on the strategic table (<see cref="NoDestination"/> = none).</summary>
        public int DestinationSector { get; private set; } = 0;

        private void InitResearch()
        {
            _components = new long[Research.Components?.Count ?? 0];
            _sources = ComponentSourceGenerator.Generate(_balance, _wrecks, _layouts);
            _sourceTaken = new bool[_sources.Length];
            _sourceByWreck.Clear();
            foreach (var s in _sources)
            {
                if (s.Kind == ComponentSourceKind.Wreck && !_sourceByWreck.ContainsKey(s.WreckId))
                {
                    _sourceByWreck[s.WreckId] = s.Index;
                }
            }
        }

        // ---------------------------------------------------------------- components

        public long GetComponentCount(int componentIndex) => componentIndex >= 0 && componentIndex < _components.Length ? _components[componentIndex] : 0;

        public long GetComponentCount(string id) => GetComponentCount(Research.FindComponentIndex(id));

        public long TotalResearchComponents
        {
            get
            {
                long n = 0;
                foreach (long c in _components)
                {
                    n += c;
                }

                return n;
            }
        }

        public bool IsSourceTaken(int index) => index >= 0 && index < _sourceTaken.Length && _sourceTaken[index];

        public int TakenSourceCount
        {
            get
            {
                int n = 0;
                foreach (bool t in _sourceTaken)
                {
                    n += t ? 1 : 0;
                }

                return n;
            }
        }

        /// <summary>Component source hidden inside a wreck (-1 if none).</summary>
        public int SourceOfWreck(int wreckId) => _sourceByWreck.TryGetValue(wreckId, out int s) ? s : -1;

        /// <summary>Sources not taken yet in one sector (what the strategic table reports, without positions).</summary>
        public int RemainingSourcesIn(int sector, out int componentsLeft)
        {
            int n = 0;
            componentsLeft = 0;
            foreach (var s in _sources)
            {
                if (s.Sector == sector && !_sourceTaken[s.Index])
                {
                    n++;
                    componentsLeft += s.Components.Length;
                }
            }

            return n;
        }

        /// <summary>Opens a technical container: its components go straight to the ship's storage (kept on death).</summary>
        public OpenContainerOutcome TryOpenContainer(int sourceIndex)
        {
            if (sourceIndex < 0 || sourceIndex >= _sources.Length)
            {
                return OpenContainerOutcome.Unknown;
            }

            var s = _sources[sourceIndex];
            if (s.Kind != ComponentSourceKind.Container)
            {
                return OpenContainerOutcome.NotAContainer;
            }

            if (_sourceTaken[sourceIndex])
            {
                return OpenContainerOutcome.AlreadyTaken;
            }

            if (!IsSectorUnlocked(s.Sector))
            {
                return OpenContainerOutcome.SectorLocked;
            }

            TakeSource(sourceIndex, true);
            return OpenContainerOutcome.Opened;
        }

        private void TakeSource(int index, bool credit)
        {
            if (_sourceTaken[index])
            {
                return;
            }

            _sourceTaken[index] = true;
            var s = _sources[index];
            if (credit)
            {
                foreach (int c in s.Components)
                {
                    if (c >= 0 && c < _components.Length && _components[c] < long.MaxValue)
                    {
                        _components[c]++;
                    }
                }

                ComponentsFound?.Invoke(new ComponentFind(index, s.Components, s.Kind));
            }

            if (TrackedSource == index)
            {
                TrackedSource = -1;
            }
        }

        /// <summary>Called when a wreck falls apart: the components inside it are salvaged.</summary>
        private void ReleaseWreckComponents(int wreckId)
        {
            int source = SourceOfWreck(wreckId);
            if (source >= 0)
            {
                TakeSource(source, true);
            }
        }

        // ---------------------------------------------------------------- technologies

        public bool IsTechResearched(TechDefinition t) => t != null && (!t.NeedsResearch || _researched.Contains(t.Id));

        public bool IsTechResearched(string id) => IsTechResearched(Research.FindTech(id));

        public int ResearchedCount => _researched.Count;

        public bool IsResearching(string techId) => FindJob(techId) != null;

        public ResearchJob FindJob(string techId)
        {
            foreach (var j in _jobs)
            {
                if (j.TechId == techId)
                {
                    return j;
                }
            }

            return null;
        }

        /// <summary>A required technology is done when it is researched (or basic) and its equipment is bought.</summary>
        public bool TechPrerequisitesMet(TechDefinition t)
        {
            if (t == null)
            {
                return false;
            }

            if (_debugAllTech)
            {
                return true;
            }

            foreach (string id in t.RequiresTechIds ?? new List<string>())
            {
                var req = Research.FindTech(id);
                if (req != null && !ResearchValidation.IsActive(_balance, req))
                {
                    continue; // its upgrade was removed from the config: the node is gone
                }

                if (req == null || !IsTechResearched(req) || (!string.IsNullOrEmpty(req.UpgradeId) && !Upgrades.IsOwned(req.UpgradeId)))
                {
                    return false;
                }
            }

            return true;
        }

        public bool HasComponentsFor(TechDefinition t)
        {
            foreach (var c in t?.Components ?? new List<ComponentAmount>())
            {
                if (GetComponentCount(c.ComponentId) < c.Count)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The equipment of a technology may be bought now (researched or basic, requirements met).</summary>
        public bool IsTechUnlockedForPurchase(TechDefinition t) => t != null && IsTechResearched(t) && TechPrerequisitesMet(t);

        public TechStatus GetTechStatus(TechDefinition t)
        {
            if (t == null)
            {
                return TechStatus.Locked;
            }

            if (!string.IsNullOrEmpty(t.UpgradeId) && Upgrades.IsOwned(t.UpgradeId))
            {
                return IsEndOfLine(t) ? TechStatus.MaxLevel : TechStatus.Purchased;
            }

            if (IsResearching(t.Id))
            {
                return TechStatus.Researching;
            }

            if (IsTechResearched(t))
            {
                if (string.IsNullOrEmpty(t.UpgradeId))
                {
                    return TechStatus.Researched;
                }

                return TechPrerequisitesMet(t) ? TechStatus.AvailableToBuy : TechStatus.Locked;
            }

            if (!TechPrerequisitesMet(t))
            {
                return TechStatus.Locked;
            }

            return HasComponentsFor(t) ? TechStatus.Available : TechStatus.MissingComponents;
        }

        private bool IsEndOfLine(TechDefinition t)
        {
            foreach (var other in Research.Techs ?? new List<TechDefinition>())
            {
                if (other != null && other.Branch == t.Branch && other.Subtree == t.Subtree && other.RequiresTechIds != null && other.RequiresTechIds.Contains(t.Id))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Starts a research: the components are taken from the storage in one step (all or nothing), the research
        /// takes its time in a free lab slot and goes on wherever the player is, but not while the game is paused or closed.
        /// </summary>
        public ResearchOutcome TryStartResearch(string techId)
        {
            var t = Research.FindTech(techId);
            if (t == null)
            {
                return ResearchOutcome.UnknownTech;
            }

            if (!t.NeedsResearch)
            {
                return ResearchOutcome.NoResearchNeeded;
            }

            if (_researched.Contains(t.Id))
            {
                return ResearchOutcome.AlreadyResearched;
            }

            if (IsResearching(t.Id))
            {
                return ResearchOutcome.AlreadyRunning;
            }

            if (!TechPrerequisitesMet(t))
            {
                return ResearchOutcome.Locked;
            }

            if (!HasComponentsFor(t))
            {
                return ResearchOutcome.MissingComponents;
            }

            if (FreeLabSlots <= 0)
            {
                return ResearchOutcome.NoFreeSlot;
            }

            foreach (var c in t.Components ?? new List<ComponentAmount>())
            {
                _components[Research.FindComponentIndex(c.ComponentId)] -= c.Count;
            }

            _jobs.Add(new ResearchJob { TechId = t.Id, Remaining = t.ResearchSeconds, Duration = t.ResearchSeconds });
            ResearchStarted?.Invoke(t);
            return ResearchOutcome.Started;
        }

        /// <summary>Advances the lab and the scanner by game time (called from <see cref="Tick(double, bool, int)"/>).</summary>
        private void TickResearch(double deltaSeconds)
        {
            ScannerCooldown = Math.Max(0, ScannerCooldown - deltaSeconds);
            if (_jobs.Count == 0)
            {
                return;
            }

            List<ResearchJob> done = null;
            foreach (var j in _jobs)
            {
                j.Remaining -= deltaSeconds;
                if (j.Remaining <= 0)
                {
                    j.Remaining = 0;
                    (done ?? (done = new List<ResearchJob>())).Add(j);
                }
            }

            if (done == null)
            {
                return;
            }

            foreach (var j in done)
            {
                _jobs.Remove(j);
                if (_researched.Add(j.TechId))
                {
                    var t = Research.FindTech(j.TechId);
                    if (t != null)
                    {
                        ResearchCompleted?.Invoke(t);
                    }
                }
            }
        }

        private bool _debugAllTech;

        /// <summary>
        /// Debug/test aid: researches every technology at once and ignores their requirements (no components used),
        /// like <see cref="ForceUnlockAllSectors"/>. Not saved, not a game feature.
        /// </summary>
        public void DebugCompleteAllResearch()
        {
            _debugAllTech = true;
            foreach (var t in Research.Techs ?? new List<TechDefinition>())
            {
                if (t != null && t.NeedsResearch)
                {
                    _researched.Add(t.Id);
                }
            }

            _jobs.Clear();
        }

        /// <summary>Debug/perf aid: the scanner is ready again at once.</summary>
        public void DebugResetScanner() => ScannerCooldown = 0;

        /// <summary>Debug/test aid: adds components to the storage.</summary>
        public void DebugAddComponents(string id, int count)
        {
            int i = Research.FindComponentIndex(id);
            if (i >= 0 && count > 0)
            {
                _components[i] += count;
            }
        }

        // ---------------------------------------------------------------- essentials (audit D1)

        /// <summary>
        /// Credits the player will still be able to earn without new tools: debris floating in the open sectors and
        /// what is in the cargo hold (wreck parts still attached need a cutter and are not counted).
        /// </summary>
        public long CollectableCreditsNow()
        {
            long units = Ledger.CarriedUnits;
            for (int k = 0; k < SectorCount; k++)
            {
                if (IsSectorUnlocked(k))
                {
                    SafeMath.TryAdd(units, Ledger.GetGroupUnits(k, DebrisLocation.World), out units);
                }
            }

            return SafeMath.TryMultiply(units, _balance.CreditsPerUnit, out long credits) ? credits : long.MaxValue;
        }

        /// <summary>
        /// The essential upgrade a purchase would make unaffordable for good (null if none): buying <paramref name="def"/>
        /// leaves less than the essential's price even after collecting everything still collectable.
        /// </summary>
        public UpgradeDefinition EssentialStarvedBy(UpgradeDefinition def)
        {
            var essentials = Research.EssentialUpgradeIds;
            if (def == null || essentials == null || essentials.Count == 0)
            {
                return null;
            }

            long income = -1;
            foreach (string id in essentials)
            {
                var essential = _balance.FindUpgrade(id);
                if (essential == null || Upgrades.IsOwned(id) || IsInChainOf(def, essential))
                {
                    continue;
                }

                long need = 0;
                for (var u = essential; u != null; u = string.IsNullOrEmpty(u.RequiresUpgradeId) ? null : _balance.FindUpgrade(u.RequiresUpgradeId))
                {
                    if (!Upgrades.IsOwned(u.Id) && !SafeMath.TryAdd(need, u.CostCredits, out need))
                    {
                        return essential;
                    }
                }

                if (income < 0)
                {
                    income = CollectableCreditsNow();
                }

                long after = Wallet.Credits - def.CostCredits;
                if (!SafeMath.TryAdd(after, income, out long reachable) || reachable >= need)
                {
                    continue;
                }

                return essential;
            }

            return null;
        }

        private bool IsInChainOf(UpgradeDefinition def, UpgradeDefinition essential)
        {
            var seen = new HashSet<string>();
            for (var u = essential; u != null && seen.Add(u.Id); u = string.IsNullOrEmpty(u.RequiresUpgradeId) ? null : _balance.FindUpgrade(u.RequiresUpgradeId))
            {
                if (u.Id == def.Id)
                {
                    return true;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- destination (strategic table)

        /// <summary>Chooses the sector the capsule flies to from the ship. Closed or unknown sectors are refused.</summary>
        public DestinationOutcome TrySetDestination(int sector)
        {
            if (!IsValidSector(sector))
            {
                return DestinationOutcome.UnknownSector;
            }

            if (!IsSectorUnlocked(sector))
            {
                return DestinationOutcome.SectorLocked;
            }

            if (DestinationSector == sector)
            {
                return DestinationOutcome.AlreadySet;
            }

            DestinationSector = sector;
            DestinationChanged?.Invoke(sector);
            return DestinationOutcome.Set;
        }

        /// <summary>Clears the destination (tests, config changes).</summary>
        public void ClearDestination()
        {
            if (DestinationSector != NoDestination)
            {
                DestinationSector = NoDestination;
                DestinationChanged?.Invoke(NoDestination);
            }
        }

        /// <summary>
        /// M12 navigation rule. From a sector the capsule flies only back to the ship; from the ship only to the sector
        /// chosen on the strategic table. <paramref name="target"/> is <see cref="ShipTarget"/> or a sector index.
        /// </summary>
        public FlightCheck CheckFlight(int target)
        {
            if (target != ShipTarget && !IsValidSector(target))
            {
                return FlightCheck.UnknownTarget;
            }

            bool atShip = CapsuleLocation == CapsuleLocation.MotherShip;
            if ((atShip && target == ShipTarget) || (!atShip && target == CapsuleSector))
            {
                return FlightCheck.AlreadyThere;
            }

            if (!atShip)
            {
                return target == ShipTarget ? FlightCheck.Allowed : FlightCheck.OnlyToShip;
            }

            if (DestinationSector == NoDestination || !IsValidSector(DestinationSector))
            {
                return FlightCheck.NoDestination;
            }

            if (!IsSectorUnlocked(DestinationSector))
            {
                return FlightCheck.DestinationLocked;
            }

            return target == DestinationSector ? FlightCheck.Allowed : FlightCheck.NotTheDestination;
        }

        /// <summary>Where the autopilot may fly from where the capsule is now: the ship, or the chosen sector (-2 = nowhere).</summary>
        public int NextFlightTarget
        {
            get
            {
                if (CapsuleLocation != CapsuleLocation.MotherShip)
                {
                    return ShipTarget;
                }

                return CheckFlight(DestinationSector) == FlightCheck.Allowed ? DestinationSector : -2;
            }
        }

        // ---------------------------------------------------------------- scanner

        /// <summary>Scanner generation: Mk I (1) is built into the suit.</summary>
        public int ScannerTier => Math.Max(1, Math.Min(ScannerTierBought, Math.Max(1, Research.Scanner?.Generations ?? 1)));

        private int ScannerTierBought { get; set; } = 1;

        /// <summary>Seconds until the next pulse (0 = ready). Saved.</summary>
        public double ScannerCooldown { get; private set; }

        public bool ScannerReady => ScannerCooldown <= 0;

        public float ScannerRadius => TierValue(Research.Scanner?.RadiusByTier, ScannerTier);
        public float ScannerCooldownSeconds => TierValue(Research.Scanner?.CooldownByTier, ScannerTier);
        public float ScannerHighlightSeconds => TierValue(Research.Scanner?.HighlightByTier, ScannerTier);

        public bool ScannerShowsDistance => ScannerTier >= (Research.Scanner?.DistanceTier ?? 99);
        public bool ScannerIdentifies => ScannerTier >= (Research.Scanner?.IdentifyTier ?? 99);
        public bool ScannerSeesInsideWrecks => ScannerTier >= (Research.Scanner?.DeepTier ?? 99);
        public bool ScannerClassifiesRare => ScannerTier >= (Research.Scanner?.RareTier ?? 99);
        public bool ScannerCanTrack => ScannerTier >= (Research.Scanner?.TrackTier ?? 99);

        /// <summary>Source the scanner keeps marking until it is taken (-1 = none). Needs <see cref="ScannerCanTrack"/>.</summary>
        public int TrackedSource { get; private set; } = -1;

        /// <summary>
        /// Fires a pulse if the scanner is ready (no oxygen, credits or fuel are used). The caller then asks
        /// <see cref="FindScanTargets"/> what the pulse reaches. Returns false while recharging.
        /// </summary>
        public bool TryScanPulse()
        {
            if (!ScannerReady)
            {
                return false;
            }

            ScannerCooldown = ScannerCooldownSeconds;
            return true;
        }

        /// <summary>
        /// Component sources a pulse from <paramref name="origin"/> detects: untaken containers in open sectors within the
        /// radius, and from the deep generation on the wrecks that hold components. Few sources exist (tens), so a
        /// linear pass is cheap; the billions of ordinary debris are never scanned here.
        /// </summary>
        public void FindScanTargets(Float3 origin, float radius, List<int> result)
        {
            result.Clear();
            float r2 = radius * radius;
            bool deep = ScannerSeesInsideWrecks;
            foreach (var s in _sources)
            {
                if (_sourceTaken[s.Index] || !IsSectorUnlocked(s.Sector) || (s.Kind == ComponentSourceKind.Wreck && !deep))
                {
                    continue;
                }

                if ((s.Position - origin).SqrMagnitude <= r2)
                {
                    result.Add(s.Index);
                }
            }
        }

        /// <summary>True when a source holds an experimental component (violet marker from <see cref="ScannerClassifiesRare"/> on).</summary>
        public bool SourceIsExperimental(int index)
        {
            if (index < 0 || index >= _sources.Length)
            {
                return false;
            }

            foreach (int c in _sources[index].Components)
            {
                if (c >= 0 && c < (Research.Components?.Count ?? 0) && Research.Components[c].Rarity == ComponentRarity.Experimental)
                {
                    return true;
                }
            }

            return false;
        }

        public bool TrySetTrackedSource(int index)
        {
            if (!ScannerCanTrack || index < -1 || index >= _sources.Length || (index >= 0 && _sourceTaken[index]))
            {
                return false;
            }

            TrackedSource = index;
            return true;
        }

        // ---------------------------------------------------------------- save / restore

        private void WriteResearch(SaveData d)
        {
            d.HasDestination = DestinationSector != NoDestination;
            d.DestinationSectorId = DestinationSector > 0 ? _layouts[DestinationSector].Definition.Id : string.Empty;
            d.ResearchComponents = new List<string>();
            for (int i = 0; i < _components.Length; i++)
            {
                if (_components[i] > 0)
                {
                    d.ResearchComponents.Add(Research.Components[i].Id + ":" + _components[i].ToString(CultureInfo.InvariantCulture));
                }
            }

            d.ResearchDone = new List<string>(_researched);
            d.ResearchDone.Sort(string.CompareOrdinal);
            d.ResearchActive = new List<string>();
            foreach (var j in _jobs)
            {
                d.ResearchActive.Add(j.TechId + ":" + j.Remaining.ToString("R", CultureInfo.InvariantCulture));
            }

            var taken = new List<int>();
            for (int i = 0; i < _sourceTaken.Length; i++)
            {
                if (_sourceTaken[i])
                {
                    taken.Add(i);
                }
            }

            d.SourcesTaken = IdRangeCodec.Encode(taken);
            d.SourcesFingerprint = ComponentSourceGenerator.Fingerprint(_sources);
            d.ScannerCooldown = ScannerCooldown;
            d.ScannerTracked = TrackedSource;
        }

        /// <summary>
        /// Restores the M12 state. Saves from before M12 (schema &lt; 6) are migrated: every upgrade already owned counts
        /// as researched (with the technologies leading to it), so nothing bought is ever locked again; components
        /// inside wrecks that were already dismantled are salvaged; the destination is the sector the capsule last
        /// served. Returns an error for impossible data.
        /// </summary>
        private string RestoreResearch(SaveData save)
        {
            bool legacy = save.SchemaVersion < 6;

            // Technologies behind everything already owned (also for new saves: a config may have moved an upgrade).
            foreach (string id in Upgrades.Owned)
            {
                MarkResearchedWithRequirements(Research.TechForUpgrade(id));
            }

            if (!legacy)
            {
                foreach (string pair in save.ResearchComponents ?? new List<string>())
                {
                    int colon = pair.IndexOf(':');
                    if (colon <= 0 || !long.TryParse(pair.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out long count) || count < 0)
                    {
                        return "Save has an invalid component count.";
                    }

                    int index = Research.FindComponentIndex(pair.Substring(0, colon));
                    if (index < 0)
                    {
                        _restoreNotes.Add("Component '" + pair.Substring(0, colon) + "' is no longer in the config; dropped.");
                        continue;
                    }

                    _components[index] = count;
                }

                foreach (string id in save.ResearchDone ?? new List<string>())
                {
                    if (Research.FindTech(id) != null)
                    {
                        _researched.Add(id);
                    }
                }

                foreach (string pair in save.ResearchActive ?? new List<string>())
                {
                    int colon = pair.IndexOf(':');
                    if (colon <= 0 || !double.TryParse(pair.Substring(colon + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double left)
                        || !SafeMath.IsFinite(left) || left < 0)
                    {
                        return "Save has an invalid research timer.";
                    }

                    var t = Research.FindTech(pair.Substring(0, colon));
                    if (t == null || !t.NeedsResearch || _researched.Contains(t.Id) || IsResearching(t.Id))
                    {
                        _restoreNotes.Add("Research '" + pair.Substring(0, colon) + "' could not be resumed.");
                        continue;
                    }

                    _jobs.Add(new ResearchJob { TechId = t.Id, Duration = t.ResearchSeconds, Remaining = Math.Min(left, t.ResearchSeconds) });
                }

                bool sameSources = save.SourcesFingerprint == ComponentSourceGenerator.Fingerprint(_sources);
                if (sameSources)
                {
                    if (!IdRangeCodec.TryDecode(save.SourcesTaken, _sources.Length, out var taken))
                    {
                        return "Save has invalid component sources.";
                    }

                    foreach (int i in taken)
                    {
                        _sourceTaken[i] = true;
                    }
                }
                else if ((save.SourcesTaken?.Count ?? 0) > 0)
                {
                    _restoreNotes.Add("Component sources changed in the config; found containers may appear again.");
                }

                // A dismantled wreck never holds components any more (whether or not the list changed).
                foreach (var s in _sources)
                {
                    if (s.Kind == ComponentSourceKind.Wreck && IsWreckDestroyed(s.WreckId))
                    {
                        _sourceTaken[s.Index] = true;
                    }
                }

                ScannerCooldown = SafeMath.IsFinite(save.ScannerCooldown) ? Math.Max(0, Math.Min(save.ScannerCooldown, ScannerCooldownSeconds)) : 0;
                TrackedSource = save.ScannerTracked >= 0 && save.ScannerTracked < _sources.Length && !_sourceTaken[save.ScannerTracked] && ScannerCanTrack
                    ? save.ScannerTracked
                    : -1;

                int dest = !save.HasDestination ? NoDestination : FindSector(save.DestinationSectorId ?? string.Empty);
                DestinationSector = dest >= 0 && IsSectorUnlocked(dest) ? dest : (save.HasDestination ? 0 : NoDestination);
                return null;
            }

            // Pre-M12 save: salvage what dismantled wrecks held, pick the destination the player was using.
            foreach (var s in _sources)
            {
                if (s.Kind == ComponentSourceKind.Wreck && IsWreckDestroyed(s.WreckId))
                {
                    TakeSource(s.Index, true);
                }
            }

            DestinationSector = IsSectorUnlocked(CapsuleSector) ? CapsuleSector : 0;
            return null;
        }

        private void MarkResearchedWithRequirements(TechDefinition t)
        {
            var stack = new Stack<TechDefinition>();
            if (t != null)
            {
                stack.Push(t);
            }

            var seen = new HashSet<string>();
            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                if (cur == null || !seen.Add(cur.Id))
                {
                    continue;
                }

                if (cur.NeedsResearch)
                {
                    _researched.Add(cur.Id);
                }

                foreach (string req in cur.RequiresTechIds ?? new List<string>())
                {
                    stack.Push(Research.FindTech(req));
                }
            }
        }
    }
}
