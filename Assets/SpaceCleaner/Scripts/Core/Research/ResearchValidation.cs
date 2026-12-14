using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M12 config checks of <see cref="ResearchSettings"/>: ids, references, loops, the scanner numbers, and that the
    /// world holds at least as many components of every kind as the whole tree uses (no component dead end).
    /// The order in which the game can actually obtain them is checked by <see cref="ProgressionCheck.Simulate"/>.
    /// </summary>
    public static class ResearchValidation
    {
        /// <summary>One research may take at most a day of play.</summary>
        public const double MaxResearchSeconds = 86_400;

        public const int MaxLabSlots = 8;

        public static void Validate(GameBalance b, List<string> errors)
        {
            var r = b.Research;
            ValidateUpgradeEffects(b, errors);
            if (r == null)
            {
                return;
            }

            if (r.BaseLabSlots < 1 || r.BaseLabSlots > MaxLabSlots)
            {
                errors.Add($"Research.BaseLabSlots must be 1–{MaxLabSlots}.");
            }

            ValidateScanner(r.Scanner, errors);

            var componentIds = new HashSet<string>();
            foreach (var c in r.Components ?? new List<ComponentDefinition>())
            {
                if (c == null || !SaveSerializer.IsSafeId(c.Id))
                {
                    errors.Add($"Research component id '{c?.Id}' must be 1–64 lowercase latin letters, digits or '_'.");
                    continue;
                }

                if (!componentIds.Add(c.Id))
                {
                    errors.Add($"Duplicate research component id '{c.Id}'.");
                }

                if (string.IsNullOrWhiteSpace(c.DisplayName))
                {
                    errors.Add($"Research component '{c.Id}' needs a DisplayName.");
                }
            }

            var techIds = new HashSet<string>();
            var upgradeOwners = new Dictionary<string, string>();
            foreach (var t in r.Techs ?? new List<TechDefinition>())
            {
                if (t == null || !SaveSerializer.IsSafeId(t.Id))
                {
                    errors.Add($"Technology id '{t?.Id}' must be 1–64 lowercase latin letters, digits or '_'.");
                    continue;
                }

                if (!techIds.Add(t.Id))
                {
                    errors.Add($"Duplicate technology id '{t.Id}'.");
                }

                if (string.IsNullOrWhiteSpace(t.DisplayName))
                {
                    errors.Add($"Technology '{t.Id}' needs a DisplayName.");
                }

                if (!Enum.IsDefined(typeof(TechBranch), t.Branch) || !Enum.IsDefined(typeof(TechTier), t.Tier))
                {
                    errors.Add($"Technology '{t.Id}' has an unknown branch or tier.");
                }

                // A node whose upgrade is not in the config (removed by the designer) is simply inactive.
                if (!string.IsNullOrEmpty(t.UpgradeId) && b.FindUpgrade(t.UpgradeId) != null)
                {
                    if (upgradeOwners.TryGetValue(t.UpgradeId, out string other))
                    {
                        errors.Add($"Upgrade '{t.UpgradeId}' belongs to two technologies ('{other}' and '{t.Id}').");
                    }
                    else
                    {
                        upgradeOwners[t.UpgradeId] = t.Id;
                    }
                }

                if (!(t.ResearchSeconds >= 0) || !SafeMath.IsFinite(t.ResearchSeconds) || t.ResearchSeconds > MaxResearchSeconds)
                {
                    errors.Add($"Technology '{t.Id}': ResearchSeconds must be 0–{MaxResearchSeconds}.");
                }

                bool anyComponent = false;
                foreach (var c in t.Components ?? new List<ComponentAmount>())
                {
                    if (c == null || r.FindComponent(c.ComponentId) == null)
                    {
                        errors.Add($"Technology '{t.Id}' needs unknown component '{c?.ComponentId}'.");
                    }
                    else if (c.Count < 1 || c.Count > 1000)
                    {
                        errors.Add($"Technology '{t.Id}': component counts must be 1–1000.");
                    }

                    anyComponent = true;
                }

                if (anyComponent && !t.NeedsResearch)
                {
                    errors.Add($"Technology '{t.Id}' needs components but no research time: components are used when a research starts.");
                }
            }

            foreach (var t in r.Techs ?? new List<TechDefinition>())
            {
                if (t == null)
                {
                    continue;
                }

                foreach (string req in t.RequiresTechIds ?? new List<string>())
                {
                    if (r.FindTech(req) == null)
                    {
                        errors.Add($"Technology '{t.Id}' requires unknown technology '{req}'.");
                    }
                }

                if (HasCycle(r, t))
                {
                    errors.Add($"Technology '{t.Id}' can never be researched: its requirements form a loop.");
                }
            }

            foreach (string id in r.EssentialUpgradeIds ?? new List<string>())
            {
                if (b.FindUpgrade(id) == null)
                {
                    errors.Add($"Research.EssentialUpgradeIds lists unknown upgrade '{id}'.");
                }
            }

            ValidateSources(b, r, errors);
        }

        /// <summary>A technology is part of the game when it sells no upgrade or its upgrade exists in the config.</summary>
        public static bool IsActive(GameBalance b, TechDefinition t)
            => t != null && (string.IsNullOrEmpty(t.UpgradeId) || b.FindUpgrade(t.UpgradeId) != null);

        private static void ValidateUpgradeEffects(GameBalance b, List<string> errors)
        {
            int generations = b.Research?.Scanner?.Generations ?? 0;
            foreach (var u in b.Upgrades ?? new List<UpgradeDefinition>())
            {
                if (u == null)
                {
                    continue;
                }

                if (u.Effect == UpgradeEffectKind.ScannerTier && (u.EffectValue < 2 || u.EffectValue > generations))
                {
                    errors.Add($"Upgrade '{u.Id}': scanner generation {u.EffectValue} must be 2–{generations} (Mk I is built into the suit).");
                }

                if (u.Effect == UpgradeEffectKind.LabSlots && (u.EffectValue < 2 || u.EffectValue > MaxLabSlots))
                {
                    errors.Add($"Upgrade '{u.Id}': lab slots must be 2–{MaxLabSlots}.");
                }
            }
        }

        private static void ValidateScanner(ScannerSettings s, List<string> errors)
        {
            if (s == null)
            {
                errors.Add("Research.Scanner settings are missing.");
                return;
            }

            if (s.Generations < 1)
            {
                errors.Add("Research.Scanner needs at least one generation (RadiusByTier, CooldownByTier, HighlightByTier).");
                return;
            }

            foreach (var arr in new[] { s.RadiusByTier, s.CooldownByTier, s.HighlightByTier })
            {
                foreach (float v in arr)
                {
                    if (!(v > 0f) || float.IsInfinity(v) || v > 10_000f)
                    {
                        errors.Add("Research.Scanner numbers per generation must be positive (and at most 10 000).");
                        return;
                    }
                }
            }

            if (!(s.WaveSpeed > 0f) || float.IsInfinity(s.WaveSpeed))
            {
                errors.Add("Research.Scanner.WaveSpeed must be positive.");
            }

            if (s.MaxLabels < 1 || s.MaxLabels > 32)
            {
                errors.Add("Research.Scanner.MaxLabels must be 1–32.");
            }

            foreach (int tier in new[] { s.DistanceTier, s.IdentifyTier, s.DeepTier, s.RareTier, s.TrackTier })
            {
                if (tier < 1 || tier > s.Generations + 1)
                {
                    errors.Add("Research.Scanner feature generations must be 1–" + (s.Generations + 1) + " (generations + 1 = never).");
                    return;
                }
            }
        }

        private static bool HasCycle(ResearchSettings r, TechDefinition start)
        {
            var visiting = new HashSet<string>();
            var done = new HashSet<string>();
            return Visit(r, start, visiting, done);
        }

        private static bool Visit(ResearchSettings r, TechDefinition t, HashSet<string> visiting, HashSet<string> done)
        {
            if (t == null || done.Contains(t.Id))
            {
                return false;
            }

            if (!visiting.Add(t.Id))
            {
                return true;
            }

            foreach (string req in t.RequiresTechIds ?? new List<string>())
            {
                if (Visit(r, r.FindTech(req), visiting, done))
                {
                    return true;
                }
            }

            visiting.Remove(t.Id);
            done.Add(t.Id);
            return false;
        }

        private static void ValidateSources(GameBalance b, ResearchSettings r, List<string> errors)
        {
            int before = errors.Count;
            foreach (var s in r.Sources ?? new List<ComponentSourceRule>())
            {
                if (s == null)
                {
                    errors.Add("Research source rule is empty.");
                    continue;
                }

                string label = "Research source in '" + (string.IsNullOrEmpty(s.SectorId) ? "landing" : s.SectorId) + "'";
                if (ComponentSourceGenerator.FindSector(b, s.SectorId) < 0)
                {
                    continue; // a sector removed from the config takes its sources with it (the supply check below counts)
                }

                if (!Enum.IsDefined(typeof(ComponentSourceKind), s.Kind))
                {
                    errors.Add(label + " has an unknown kind.");
                }
                else if (s.Kind == ComponentSourceKind.Wreck)
                {
                    bool known = false;
                    foreach (var w in b.WreckTypes ?? new List<WreckTypeDefinition>())
                    {
                        known |= w != null && w.Id == s.WreckTypeId;
                    }

                    if (!known)
                    {
                        errors.Add(label + " names an unknown wreck type '" + s.WreckTypeId + "'.");
                    }
                }
                else if (s.Count < 0 || s.Count > 500)
                {
                    errors.Add(label + ": container Count must be 0–500.");
                }

                if (s.Contents == null || s.Contents.Count == 0)
                {
                    errors.Add(label + " has no contents.");
                    continue;
                }

                foreach (string entry in s.Contents)
                {
                    var ids = ResearchSettings.SplitContents(entry);
                    if (ids.Count == 0)
                    {
                        errors.Add(label + " has an empty content entry.");
                    }

                    foreach (string id in ids)
                    {
                        if (r.FindComponent(id) == null)
                        {
                            errors.Add(label + " holds unknown component '" + id + "'.");
                        }
                    }
                }
            }

            if (errors.Count != before || r.Techs == null || r.Techs.Count == 0)
            {
                return;
            }

            // Supply against demand: every research of the tree must be payable with what the world holds.
            Dictionary<string, long> supply;
            try
            {
                supply = Supply(b, null);
            }
            catch (Exception e) when (e is OverflowException || e is ArgumentException || e is IndexOutOfRangeException)
            {
                return; // the sector checks report the broken sector itself
            }

            var demand = new Dictionary<string, long>();
            foreach (var t in r.Techs)
            {
                if (!IsActive(b, t))
                {
                    continue;
                }

                foreach (var c in t?.Components ?? new List<ComponentAmount>())
                {
                    demand.TryGetValue(c.ComponentId, out long have);
                    demand[c.ComponentId] = have + Math.Max(0, c.Count);
                }
            }

            foreach (var pair in demand)
            {
                supply.TryGetValue(pair.Key, out long have);
                if (have < pair.Value)
                {
                    errors.Add($"Dead end: the technology tree needs {pair.Value} × '{pair.Key}' but the world holds only {have}.");
                }
            }
        }

        /// <summary>
        /// Components the world holds per kind. <paramref name="perSector"/> (optional) receives them per sector and source
        /// kind: [sector][0 = containers, 1 = wrecks] → (component id → count).
        /// </summary>
        public static Dictionary<string, long> Supply(GameBalance b, List<Dictionary<string, long>[]> perSector)
        {
            var r = b.Research;
            var total = new Dictionary<string, long>();
            int sectors = 1 + (b.Sectors?.Count ?? 0);
            if (perSector != null)
            {
                perSector.Clear();
                for (int k = 0; k < sectors; k++)
                {
                    perSector.Add(new[] { new Dictionary<string, long>(), new Dictionary<string, long>() });
                }
            }

            // wreck kinds per sector (type index list)
            var wreckTypesBySector = new List<int>[sectors];
            for (int k = 0; k < sectors; k++)
            {
                wreckTypesBySector[k] = new List<int>();
            }

            foreach (var w in WreckFieldGenerator.Generate(b, b.DebrisCount).Wrecks)
            {
                wreckTypesBySector[0].Add(w.TypeIndex);
            }

            for (int k = 1; k < sectors; k++)
            {
                if ((b.Sectors[k - 1]?.WreckCount ?? 0) == 0)
                {
                    continue;
                }

                foreach (var w in SectorLayout.Build(b, k, 0, 0).Wrecks)
                {
                    wreckTypesBySector[k].Add(w.TypeIndex);
                }
            }

            foreach (var s in r?.Sources ?? new List<ComponentSourceRule>())
            {
                int sector = s == null ? -1 : ComponentSourceGenerator.FindSector(b, s.SectorId);
                if (sector < 0 || s.Contents == null || s.Contents.Count == 0)
                {
                    continue;
                }

                int sources;
                if (s.Kind == ComponentSourceKind.Wreck)
                {
                    int typeIndex = -1;
                    for (int i = 0; i < (b.WreckTypes?.Count ?? 0); i++)
                    {
                        if (b.WreckTypes[i]?.Id == s.WreckTypeId)
                        {
                            typeIndex = i;
                        }
                    }

                    sources = 0;
                    foreach (int t in wreckTypesBySector[sector])
                    {
                        sources += t == typeIndex ? 1 : 0;
                    }
                }
                else
                {
                    sources = Math.Max(0, s.Count);
                }

                for (int i = 0; i < sources; i++)
                {
                    foreach (string id in ResearchSettings.SplitContents(s.Contents[i % s.Contents.Count]))
                    {
                        total.TryGetValue(id, out long have);
                        total[id] = have + 1;
                        if (perSector != null)
                        {
                            var bucket = perSector[sector][s.Kind == ComponentSourceKind.Wreck ? 1 : 0];
                            bucket.TryGetValue(id, out long inSector);
                            bucket[id] = inSector + 1;
                        }
                    }
                }
            }

            return total;
        }
    }
}
