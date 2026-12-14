using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M14: a save made before the debris clusters (even grid, data version ≤ 8) is carried over to the clustered sector
    /// instead of starting the sector fresh. Nothing is paid twice and nothing is lost:
    /// <list type="bullet">
    /// <item>the cleaned share of the small debris (by units) stays the same, and it is placed where the player had
    /// cleaned: new cells are marked recycled in the order of how clean the old grid was at their place (then nearest to
    /// the capsule first), so a cleared area stays clear;</item>
    /// <item>wrecks keep their cut masks (same wrecks, same places); recycled and carried wreck parts keep their part;</item>
    /// <item>carried small pieces become pieces of the same type next to where they were (the hold is re-checked on load).</item>
    /// </list>
    /// </summary>
    public sealed partial class GameSession
    {
        /// <summary>Converts the progress of an even-grid sector save to the current (clustered) layout; null = not an old layout of this sector.</summary>
        private SectorSaveData MigrateLegacySector(int k, SectorSaveData entry)
        {
            var layout = _layouts[k];
            if (!layout.IsClustered)
            {
                return null;
            }

            var legacy = FindLegacyLayout(k, entry.Fingerprint);
            if (legacy == null || !IdRangeCodec.TryDecode(entry.RecycledRanges, legacy.IdCount, out var oldRecycled))
            {
                return null;
            }

            var result = new SectorSaveData { Id = entry.Id, Fingerprint = layout.Fingerprint() };
            bool sameWrecks = legacy.Wrecks.Length == layout.Wrecks.Length && legacy.WreckParts.Length == layout.WreckParts.Length;
            if (sameWrecks)
            {
                result.WreckCutMasks = new List<int>(entry.WreckCutMasks ?? new List<int>());
            }

            // 1. how clean the old grid was, cell by cell, and the cleaned share by units
            var oldSet = new HashSet<int>(oldRecycled);
            long oldCleanUnits = 0;
            var cleanPerOldChunk = new Dictionary<int, int>();
            var newRecycled = new List<int>();
            foreach (int local in oldRecycled)
            {
                if (local < legacy.SmallCount)
                {
                    oldCleanUnits += legacy.UnitsOfLocal(local);
                    int c = local / legacy.PiecesPerChunk;
                    cleanPerOldChunk[c] = (cleanPerOldChunk.TryGetValue(c, out int n) ? n : 0) + 1;
                }
                else if (sameWrecks)
                {
                    newRecycled.Add(layout.SmallCount + (local - legacy.SmallCount));
                }
            }

            double share = legacy.SmallUnits > 0 ? (double)oldCleanUnits / legacy.SmallUnits : 0;

            // 2. mark new cells clean, the cleanest old places first, until the same share of units is reached
            var near = new List<int>();
            if (share > 0)
            {
                var order = new List<(int chunk, double clean, float dist)>();
                for (int c = 0; c < layout.ChunkCount; c++)
                {
                    var center = layout.ChunkCenter(c);
                    int oc = legacy.ChunkAt(center);
                    if (oc < 0)
                    {
                        // a cell just outside the old grid (edge, safe zone): the nearest old cell decides
                        near.Clear();
                        legacy.ChunksWithin(center, legacy.ChunkSize * 1.5f, near);
                        float best = float.MaxValue;
                        foreach (int cand in near)
                        {
                            float dd = (legacy.ChunkCenter(cand) - center).SqrMagnitude;
                            if (dd < best)
                            {
                                best = dd;
                                oc = cand;
                            }
                        }
                    }

                    double clean = oc >= 0 && cleanPerOldChunk.TryGetValue(oc, out int n) ? (double)n / legacy.PiecesPerChunk : 0;
                    order.Add((c, clean, (center - layout.Center).Magnitude));
                }

                order.Sort((a, b) => a.clean != b.clean ? b.clean.CompareTo(a.clean) : a.dist.CompareTo(b.dist));
                long target = (long)Math.Round(share * layout.SmallUnits);
                long done = 0;
                foreach (var (chunk, clean, _) in order)
                {
                    // a place that was completely clean stays clean even beyond the share (never refill a cleared area)
                    bool cleared = clean >= 0.999;
                    for (int slot = 0; slot < layout.PiecesPerChunk && (done < target || cleared); slot++)
                    {
                        int local = chunk * layout.PiecesPerChunk + slot;
                        newRecycled.Add(local);
                        done += layout.UnitsOfLocal(local);
                    }

                    if (done >= target && !cleared)
                    {
                        break;
                    }
                }
            }

            newRecycled.Sort();
            result.RecycledRanges = IdRangeCodec.Encode(newRecycled);

            // 3. carried pieces: wreck parts keep their part; small pieces take a piece of the same type nearby
            var taken = new HashSet<int>(newRecycled);
            foreach (int local in entry.CarriedIds ?? new List<int>())
            {
                if (local < 0 || local >= legacy.IdCount || oldSet.Contains(local))
                {
                    continue;
                }

                if (local >= legacy.SmallCount)
                {
                    int part = layout.SmallCount + (local - legacy.SmallCount);
                    if (sameWrecks && taken.Add(part))
                    {
                        result.CarriedIds.Add(part);
                    }

                    continue;
                }

                var spawn = legacy.GetSpawn(legacy.FirstId + local);
                int found = -1;
                for (float radius = 10f; radius <= 2000f && found < 0; radius *= 2f)
                {
                    near.Clear();
                    layout.ChunksWithin(spawn.Position, radius, near);
                    foreach (int c in near)
                    {
                        for (int slot = 0; slot < layout.PiecesPerChunk; slot++)
                        {
                            int cand = c * layout.PiecesPerChunk + slot;
                            if (!taken.Contains(cand) && layout.TypeIndexOfLocal(cand) == spawn.TypeIndex)
                            {
                                found = cand;
                                break;
                            }
                        }

                        if (found >= 0)
                        {
                            break;
                        }
                    }
                }

                if (found >= 0)
                {
                    taken.Add(found);
                    result.CarriedIds.Add(found);
                }
            }

            _restoreNotes.Add($"Sector '{entry.Id}': progress carried over to the debris clusters (M14), {share:P1} of its small debris clean.");
            return result;
        }

        /// <summary>The even-grid layout of sector k that produced <paramref name="fingerprint"/> (today's sector, or the version-8 default one).</summary>
        private SectorLayout FindLegacyLayout(int k, ulong fingerprint)
        {
            var layout = _layouts[k];
            int firstWreck = layout.Wrecks.Length > 0 ? layout.Wrecks[0].Id : 0;
            var candidates = new List<GameBalance>();
            var plain = _balance.Clone();
            plain.Sectors[k - 1].Clusters = null;
            candidates.Add(plain);
            var v8 = BalanceMigration.M8Defaults().Sectors.Find(s => s.Id == layout.Definition.Id);
            if (v8 != null)
            {
                var old = _balance.Clone();
                old.Sectors[k - 1] = v8.Clone();
                candidates.Add(old);
            }

            foreach (var b in candidates)
            {
                try
                {
                    var legacy = SectorLayout.Build(b, k, layout.FirstId, firstWreck);
                    if (legacy.Fingerprint() == fingerprint)
                    {
                        return legacy;
                    }
                }
                catch (ArgumentException)
                {
                }
                catch (OverflowException)
                {
                }
            }

            return null;
        }
    }
}
