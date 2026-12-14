using System;
using System.Collections.Generic;
using System.Globalization;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M4 config checks for sectors: their geometry and limits, and a simulation of the whole
    /// progression that finds dead ends. The simulation needs no positions, only how many pieces of
    /// each size every sector holds (closed formulas for the chunked sectors), so it stays fast even
    /// for a billion units.
    /// </summary>
    public static class ProgressionCheck
    {
        /// <summary>Upper bound of all debris ids together (ids are ints).</summary>
        public const long MaxTotalPieces = 1_500_000_000;

        /// <summary>Sector centres further out than this lose float precision in Unity.</summary>
        public const float MaxCenterDistance = 50_000f;

        public static void ValidateSectors(GameBalance b, List<string> errors)
        {
            if (b.Sectors == null || b.Sectors.Count == 0)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(b.LandingSectorName))
            {
                errors.Add("LandingSectorName must not be empty.");
            }

            var ids = new HashSet<string>();
            long pieces = b.DebrisCount;
            for (int i = 0; i < b.Sectors.Count; i++)
            {
                var s = b.Sectors[i];
                string label = "Sector " + (i + 1);
                if (s == null)
                {
                    errors.Add(label + " is empty.");
                    continue;
                }

                if (!SaveSerializer.IsSafeId(s.Id))
                {
                    errors.Add($"{label}: id '{s.Id}' must be 1–64 lowercase latin letters, digits or '_'.");
                }
                else if (!ids.Add(s.Id))
                {
                    errors.Add($"Duplicate sector id '{s.Id}'.");
                }

                label = $"Sector '{s.Id}'";
                if (string.IsNullOrWhiteSpace(s.DisplayName))
                {
                    errors.Add(label + " needs a DisplayName.");
                }

                if (!Finite(s.CenterX) || !Finite(s.CenterY) || !Finite(s.CenterZ)
                    || s.Center.Magnitude > MaxCenterDistance)
                {
                    errors.Add($"{label}: centre must be finite and within {MaxCenterDistance} m.");
                }

                bool geometryOk = true;
                if (!(s.RadiusMeters > 0f) || !Finite(s.RadiusMeters) || !(s.HalfHeightMeters >= 0f) || !Finite(s.HalfHeightMeters)
                    || !(s.ChunkSizeMeters >= 2f) || !Finite(s.ChunkSizeMeters)
                    || !(s.SafeRadiusMeters >= 0f) || !(s.SafeRadiusMeters < s.RadiusMeters))
                {
                    errors.Add($"{label}: needs RadiusMeters > 0, HalfHeightMeters >= 0, ChunkSizeMeters >= 2, 0 <= SafeRadiusMeters < RadiusMeters.");
                    geometryOk = false;
                }

                if (s.PiecesPerChunk < 1 || s.PiecesPerChunk > SectorDefinition.MaxPiecesPerChunk)
                {
                    errors.Add($"{label}: PiecesPerChunk must be 1–{SectorDefinition.MaxPiecesPerChunk}.");
                    geometryOk = false;
                }

                if (s.UnitMultiplier < 1 || s.UnitMultiplier > 1_000_000_000_000L)
                {
                    errors.Add($"{label}: UnitMultiplier must be 1–10^12.");
                }

                if (!(s.UnlockCleanFraction > 0) || s.UnlockCleanFraction > 1)
                {
                    errors.Add($"{label}: UnlockCleanFraction must be in (0, 1].");
                }

                foreach (var e in s.Debris ?? new List<SectorDebrisEntry>())
                {
                    if (e == null || b.FindDebrisTypeIndex(e.TypeId) < 0)
                    {
                        errors.Add($"{label} uses an unknown debris type '{e?.TypeId}'.");
                    }
                    else if (!(e.Weight >= 0) || double.IsInfinity(e.Weight))
                    {
                        errors.Add($"{label}: debris '{e.TypeId}' has an invalid weight.");
                    }
                }

                if (s.WreckCount < 0 || s.WreckCount > 1000)
                {
                    errors.Add($"{label}: WreckCount must be 0–1000.");
                }

                bool anyKind = false;
                foreach (string kind in s.WreckTypeIds ?? new List<string>())
                {
                    bool known = false;
                    foreach (var w in b.WreckTypes ?? new List<WreckTypeDefinition>())
                    {
                        known |= w != null && w.Id == kind;
                    }

                    if (!known)
                    {
                        errors.Add($"{label} uses an unknown wreck type '{kind}'.");
                    }

                    anyKind |= known;
                }

                if (s.WreckCount > 0 && !anyKind)
                {
                    errors.Add($"{label}: WreckCount > 0 needs at least one wreck type in WreckTypeIds.");
                }

                if (!(s.WreckMinSpacingMeters >= 0f))
                {
                    errors.Add($"{label}: WreckMinSpacingMeters must not be negative.");
                }

                if (!geometryOk)
                {
                    continue;
                }

                int nx = (int)Math.Min(100_000, Math.Ceiling(s.RadiusMeters / s.ChunkSizeMeters));
                int ny = (int)Math.Min(100_000, Math.Ceiling(s.HalfHeightMeters / s.ChunkSizeMeters));
                double boxCells = (2.0 * nx + 1) * (2.0 * ny + 1) * (2.0 * nx + 1);
                if (boxCells > SectorLayout.MaxBoxCells)
                {
                    errors.Add($"{label} has too many chunks: make ChunkSizeMeters bigger or the sector smaller.");
                    continue;
                }

                long chunks = SectorLayout.CountChunks(s);
                if (s.Clusters != null && s.Clusters.Enabled)
                {
                    try
                    {
                        chunks = SectorLayout.Build(b, b.Sectors.IndexOf(s) + 1, 0, 0).ChunkCount; // M14: the real cluster cells
                    }
                    catch (ArgumentException e)
                    {
                        errors.Add($"{label}: {e.Message}");
                        continue;
                    }
                }

                if (chunks == 0)
                {
                    errors.Add($"{label} has no chunks: the safe radius covers it or it is too flat.");
                    continue;
                }

                var (types, _) = SafeRecipe(b, s);
                if (types == null || types.Length != s.PiecesPerChunk)
                {
                    errors.Add($"{label} needs at least one debris type with a positive weight.");
                }

                pieces += chunks * s.PiecesPerChunk + (long)Math.Max(0, s.WreckCount) * (WreckTypeDefinition.MaxAttachmentPoints + 1);
            }

            if (pieces > MaxTotalPieces)
            {
                errors.Add($"The sectors hold too many pieces ({pieces}); the limit is {MaxTotalPieces}.");
            }
        }

        /// <summary>
        /// Plays the economy forward without positions: collect everything that fits in open sectors,
        /// buy what unlocks more (cargo, cutter; cheapest first), open sectors by their clean share, repeat.
        /// Reports sectors that never open, debris that can never be collected and upgrades that can never
        /// be bought.
        /// </summary>
        public static void Simulate(GameBalance b, List<string> errors)
        {
            if (b.DebrisCount > GameBalance.ExactFieldCheckLimit)
            {
                errors.Add($"With sectors, the landing field must have at most {GameBalance.ExactFieldCheckLimit} pieces.");
                return;
            }

            int n = 1 + b.Sectors.Count;
            var pools = new Pool[n];
            try
            {
                pools[0] = new Pool(b.LandingSectorName);
                foreach (var spawn in DebrisFieldGenerator.Generate(b))
                {
                    pools[0].Add(pools[0].Small, spawn.Units, 1);
                }

                foreach (var part in WreckFieldGenerator.Generate(b, b.DebrisCount).Chunks)
                {
                    pools[0].Add(pools[0].Parts, part.Units, 1);
                }

                for (int k = 1; k < n; k++)
                {
                    var layout = SectorLayout.Build(b, k, 0, 0);
                    pools[k] = new Pool(layout.Definition.DisplayName) { UnlockFraction = layout.Definition.UnlockCleanFraction };
                    foreach (var pair in layout.SmallUnitHistogram()) // M14: exact for the cluster recipes too
                    {
                        pools[k].Add(pools[k].Small, pair.Key, pair.Value);
                    }

                    foreach (var part in layout.WreckParts)
                    {
                        pools[k].Add(pools[k].Parts, part.Units, 1);
                    }
                }
            }
            catch (OverflowException)
            {
                errors.Add("The total volume of debris overflows.");
                return;
            }

            long credits = 0;
            long earned = 0;
            long capacity = b.InventoryBaseCapacityUnits;
            bool cutter = false;
            var owned = new HashSet<string>();
            var unlocked = new bool[n];
            unlocked[0] = true;
            ResearchSim research;
            try
            {
                research = new ResearchSim(b, n);
            }
            catch (Exception e) when (e is OverflowException || e is ArgumentException || e is IndexOutOfRangeException)
            {
                research = null;
            }

            bool progress = true;
            int guard = 0;
            while (progress && guard++ < 10_000)
            {
                progress = false;
                research?.Gather(unlocked, cutter);
                progress |= research != null && research.ResearchFor(owned, enablingOnly: true);

                // Collect everything that fits from the open sectors.
                for (int k = 0; k < n; k++)
                {
                    if (!unlocked[k])
                    {
                        continue;
                    }

                    bool noneSmall = pools[k].CollectFitting(pools[k].Small, capacity, b.CreditsPerUnit, ref credits, ref earned, out bool overflowSmall);
                    bool overflowParts = false;
                    bool noneParts = !cutter || pools[k].CollectFitting(pools[k].Parts, capacity, b.CreditsPerUnit, ref credits, ref earned, out overflowParts);
                    if (overflowSmall || overflowParts)
                    {
                        errors.Add("Credits overflow while simulating the economy.");
                        return;
                    }

                    progress |= !noneSmall || !noneParts;
                }

                // Open sectors.
                for (int k = 1; k < n; k++)
                {
                    if (!unlocked[k] && unlocked[k - 1] && pools[k - 1].CleanedFraction + 1e-12 >= pools[k].UnlockFraction)
                    {
                        unlocked[k] = true;
                        progress = true;
                    }
                }

                // Buy what lets the player collect more: cargo and cutter, cheapest first.
                while (true)
                {
                    var next = Cheapest(b, owned, credits, enablingOnly: true, research);
                    if (next == null)
                    {
                        break;
                    }

                    credits -= next.CostCredits;
                    owned.Add(next.Id);
                    progress = true;
                    if (next.Effect == UpgradeEffectKind.InventoryCapacity)
                    {
                        capacity = Math.Max(capacity, next.EffectValue);
                    }
                    else if (next.Effect == UpgradeEffectKind.CutterTier && next.EffectValue >= 1)
                    {
                        cutter = true;
                    }
                }
            }

            // Everything else is researched and bought with what is left.
            bool more = true;
            while (more)
            {
                more = research != null && research.ResearchFor(owned, enablingOnly: false);
                UpgradeDefinition other;
                while ((other = Cheapest(b, owned, credits, enablingOnly: false, research)) != null)
                {
                    credits -= other.CostCredits;
                    owned.Add(other.Id);
                    more = true;
                }
            }

            if (research != null)
            {
                foreach (string stuck in research.NeverResearched())
                {
                    errors.Add($"Dead end: technology '{stuck}' can never be researched: the world does not hold the components it needs in time.");
                    break;
                }
            }

            for (int k = 1; k < n; k++)
            {
                if (!unlocked[k])
                {
                    errors.Add(string.Format(CultureInfo.InvariantCulture,
                        "Dead end: sector '{0}' never opens: only {1:P0} of '{2}' can be recycled, it needs {3:P0}.",
                        b.Sectors[k - 1].Id, pools[k - 1].CleanedFraction, pools[k - 1].Name, pools[k].UnlockFraction));
                    break;
                }
            }

            for (int k = 0; k < n; k++)
            {
                if (unlocked[k] && pools[k].Remaining > 0)
                {
                    errors.Add($"Dead end: {pools[k].Remaining} units in '{pools[k].Name}' can never be collected: pieces of up to {pools[k].LargestLeft} units need a bigger cargo hold{(cutter ? string.Empty : " or a cutter")}.");
                }
            }

            var missing = new List<string>();
            long totalCost = 0;
            foreach (var u in b.Upgrades ?? new List<UpgradeDefinition>())
            {
                if (u == null)
                {
                    continue;
                }

                SafeMath.TryAdd(totalCost, u.CostCredits, out totalCost);
                if (!owned.Contains(u.Id))
                {
                    missing.Add(u.Id);
                }
            }

            if (missing.Count > 0)
            {
                errors.Add($"Dead end: the whole game pays {earned} credits but upgrades cost {totalCost}; never affordable: {string.Join(", ", missing)}.");
            }

            // M7: the way home. Recycling everything must give the fuel the return needs.
            long recycledUnits = 0;
            foreach (var pool in pools)
            {
                SafeMath.TryAdd(recycledUnits, pool.Recycled, out recycledUnits);
            }

            if (!SafeMath.TryMultiply(recycledUnits, b.FuelPerUnit, out long fuel) || fuel < b.FuelReturnTarget)
            {
                errors.Add($"Dead end: the whole game gives {fuel} fuel but the way home needs {b.FuelReturnTarget} (FuelReturnTarget).");
            }
        }

        private static UpgradeDefinition Cheapest(GameBalance b, HashSet<string> owned, long credits, bool enablingOnly, ResearchSim research = null)
        {
            UpgradeDefinition best = null;
            foreach (var u in b.Upgrades ?? new List<UpgradeDefinition>())
            {
                if (u == null || owned.Contains(u.Id) || u.CostCredits > credits)
                {
                    continue;
                }

                if (research != null && !research.CanBuy(u.Id, owned))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(u.RequiresUpgradeId) && !owned.Contains(u.RequiresUpgradeId))
                {
                    continue;
                }

                bool enabling = u.Effect == UpgradeEffectKind.InventoryCapacity || u.Effect == UpgradeEffectKind.CutterTier;
                if (enablingOnly && !enabling)
                {
                    continue;
                }

                if (best == null || u.CostCredits < best.CostCredits)
                {
                    best = u;
                }
            }

            return best;
        }

        private static (int[] types, long[] units) SafeRecipe(GameBalance b, SectorDefinition s)
        {
            try
            {
                return SectorLayout.BuildRecipe(b, s);
            }
            catch (OverflowException)
            {
                return (null, null);
            }
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>
        /// M12: the research part of the simulation. Components become available as sectors open (containers at
        /// once, the insides of wrecks once a cutter is owned); a technology is researched as soon as its
        /// requirements are met and the components are there (time is not simulated: the player keeps collecting
        /// while the lab works). First only what opens more of the world (cargo, cutter), then everything else.
        /// </summary>
        private sealed class ResearchSim
        {
            private readonly GameBalance _b;
            private readonly List<Dictionary<string, long>[]> _perSector = new List<Dictionary<string, long>[]>();
            private readonly bool[] _containersTaken;
            private readonly bool[] _wrecksTaken;
            private readonly Dictionary<string, long> _pool = new Dictionary<string, long>();
            private readonly HashSet<string> _researched = new HashSet<string>();

            public ResearchSim(GameBalance b, int sectors)
            {
                _b = b;
                ResearchValidation.Supply(b, _perSector);
                _containersTaken = new bool[sectors];
                _wrecksTaken = new bool[sectors];
            }

            private List<TechDefinition> Techs => (_b.Research?.Techs ?? new List<TechDefinition>()).FindAll(t => ResearchValidation.IsActive(_b, t));

            public void Gather(bool[] unlocked, bool cutter)
            {
                for (int k = 0; k < unlocked.Length && k < _perSector.Count; k++)
                {
                    if (!unlocked[k])
                    {
                        continue;
                    }

                    if (!_containersTaken[k])
                    {
                        _containersTaken[k] = true;
                        Add(_perSector[k][0]);
                    }

                    if (cutter && !_wrecksTaken[k])
                    {
                        _wrecksTaken[k] = true;
                        Add(_perSector[k][1]);
                    }
                }
            }

            private void Add(Dictionary<string, long> bucket)
            {
                foreach (var pair in bucket)
                {
                    _pool.TryGetValue(pair.Key, out long have);
                    _pool[pair.Key] = have + pair.Value;
                }
            }

            private bool IsDone(TechDefinition t) => t == null || !t.NeedsResearch || _researched.Contains(t.Id);

            private bool PrereqsMet(TechDefinition t, HashSet<string> owned)
            {
                foreach (string id in t.RequiresTechIds ?? new List<string>())
                {
                    var req = _b.Research.FindTech(id);
                    if (req != null && !ResearchValidation.IsActive(_b, req))
                    {
                        continue;
                    }

                    if (!IsDone(req) || (req != null && !string.IsNullOrEmpty(req.UpgradeId) && !owned.Contains(req.UpgradeId)))
                    {
                        return false;
                    }
                }

                return true;
            }

            public bool CanBuy(string upgradeId, HashSet<string> owned)
            {
                var t = _b.Research?.TechForUpgrade(upgradeId);
                return t == null || (IsDone(t) && PrereqsMet(t, owned));
            }

            public bool ResearchFor(HashSet<string> owned, bool enablingOnly)
            {
                bool any = false;
                foreach (var t in Techs)
                {
                    if (t == null || IsDone(t) || !PrereqsMet(t, owned))
                    {
                        continue;
                    }

                    if (enablingOnly)
                    {
                        var u = _b.FindUpgrade(t.UpgradeId);
                        if (u == null || (u.Effect != UpgradeEffectKind.InventoryCapacity && u.Effect != UpgradeEffectKind.CutterTier))
                        {
                            continue;
                        }
                    }

                    bool affordable = true;
                    foreach (var c in t.Components ?? new List<ComponentAmount>())
                    {
                        _pool.TryGetValue(c.ComponentId, out long have);
                        affordable &= have >= c.Count;
                    }

                    if (!affordable)
                    {
                        continue;
                    }

                    foreach (var c in t.Components ?? new List<ComponentAmount>())
                    {
                        _pool[c.ComponentId] -= c.Count;
                    }

                    _researched.Add(t.Id);
                    any = true;
                }

                return any;
            }

            public IEnumerable<string> NeverResearched()
            {
                foreach (var t in Techs)
                {
                    if (t != null && !IsDone(t))
                    {
                        yield return t.Id;
                    }
                }
            }
        }

        private sealed class Pool
        {
            public readonly SortedDictionary<long, long> Small = new SortedDictionary<long, long>();
            public readonly SortedDictionary<long, long> Parts = new SortedDictionary<long, long>();
            public readonly string Name;
            public long Total;
            public long Recycled;
            public double UnlockFraction;

            public Pool(string name)
            {
                Name = name;
            }

            public double CleanedFraction => Total == 0 ? 1.0 : (double)Recycled / Total;
            public long Remaining => Total - Recycled;

            public long LargestLeft
            {
                get
                {
                    long max = 0;
                    foreach (var u in Small.Keys)
                    {
                        max = Math.Max(max, u);
                    }

                    foreach (var u in Parts.Keys)
                    {
                        max = Math.Max(max, u);
                    }

                    return max;
                }
            }

            public void Add(SortedDictionary<long, long> bucket, long units, long count)
            {
                bucket.TryGetValue(units, out long have);
                bucket[units] = checked(have + count);
                Total = checked(Total + checked(units * count));
            }

            /// <summary>Takes every piece that fits the cargo. Returns true when nothing was taken.</summary>
            public bool CollectFitting(SortedDictionary<long, long> bucket, long capacity, long creditsPerUnit,
                ref long credits, ref long earned, out bool overflow)
            {
                overflow = false;
                var taken = new List<long>();
                foreach (var pair in bucket)
                {
                    if (pair.Key > capacity)
                    {
                        break;
                    }

                    if (!SafeMath.TryMultiply(pair.Key, pair.Value, out long units)
                        || !SafeMath.TryMultiply(units, creditsPerUnit, out long pay)
                        || !SafeMath.TryAdd(credits, pay, out credits)
                        || !SafeMath.TryAdd(earned, pay, out earned))
                    {
                        overflow = true;
                        return true;
                    }

                    Recycled += units;
                    taken.Add(pair.Key);
                }

                foreach (long key in taken)
                {
                    bucket.Remove(key);
                }

                return taken.Count == 0;
            }
        }
    }
}
