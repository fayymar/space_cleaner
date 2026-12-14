using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M12: one place where research components can be found: a technical container floating in a sector,
    /// or the inside of one large wreck. Generated from the seed; finite (taken sources never come back).
    /// </summary>
    public readonly struct ComponentSource
    {
        /// <summary>Index in the session's source list (stable for a given config and seed; saves store it).</summary>
        public readonly int Index;

        public readonly int Sector;
        public readonly ComponentSourceKind Kind;

        /// <summary>Global wreck id for <see cref="ComponentSourceKind.Wreck"/>, else -1.</summary>
        public readonly int WreckId;

        /// <summary>World position: the container itself, or the centre of the wreck.</summary>
        public readonly Float3 Position;

        /// <summary>Indices into <see cref="ResearchSettings.Components"/> (one entry per component; repeats allowed).</summary>
        public readonly int[] Components;

        /// <summary>Yaw/pitch of a container (visual only), degrees.</summary>
        public readonly float Yaw;
        public readonly float Pitch;

        public ComponentSource(int index, int sector, ComponentSourceKind kind, int wreckId, Float3 position, int[] components, float yaw, float pitch)
        {
            Index = index;
            Sector = sector;
            Kind = kind;
            WreckId = wreckId;
            Position = position;
            Components = components ?? Array.Empty<int>();
            Yaw = yaw;
            Pitch = pitch;
        }

        public bool IsContainer => Kind == ComponentSourceKind.Container;
    }

    /// <summary>Places the component sources of <see cref="ResearchSettings.Sources"/> deterministically.</summary>
    public static class ComponentSourceGenerator
    {
        /// <summary>Containers keep at least this distance (m) from every wreck centre and from each other.</summary>
        public const float ContainerSpacing = 9f;

        /// <summary>
        /// Builds the source list. <paramref name="wrecks"/> are the session's wrecks (all sectors) and
        /// <paramref name="layouts"/> its sector layouts (index 0 = landing zone, null there). Unknown sectors,
        /// wreck kinds or component ids are skipped here; <see cref="ResearchValidation"/> reports them.
        /// </summary>
        public static ComponentSource[] Generate(GameBalance balance, IReadOnlyList<WreckSpawn> wrecks, IReadOnlyList<SectorLayout> layouts)
        {
            var result = new List<ComponentSource>();
            var research = balance?.Research;
            if (research?.Sources == null)
            {
                return result.ToArray();
            }

            var placedContainers = new List<Float3>();
            for (int r = 0; r < research.Sources.Count; r++)
            {
                var rule = research.Sources[r];
                if (rule == null)
                {
                    continue;
                }

                int sector = FindSector(balance, rule.SectorId);
                if (sector < 0 || rule.Contents == null || rule.Contents.Count == 0)
                {
                    continue;
                }

                if (rule.Kind == ComponentSourceKind.Wreck)
                {
                    int typeIndex = -1;
                    for (int i = 0; i < (balance.WreckTypes?.Count ?? 0); i++)
                    {
                        if (balance.WreckTypes[i] != null && balance.WreckTypes[i].Id == rule.WreckTypeId)
                        {
                            typeIndex = i;
                        }
                    }

                    if (typeIndex < 0)
                    {
                        continue;
                    }

                    int n = 0;
                    foreach (var w in wrecks)
                    {
                        if (w.SectorIndex != sector || w.TypeIndex != typeIndex)
                        {
                            continue;
                        }

                        var comps = Resolve(research, rule.Contents[n % rule.Contents.Count]);
                        n++;
                        if (comps.Length > 0)
                        {
                            result.Add(new ComponentSource(result.Count, sector, ComponentSourceKind.Wreck, w.Id, w.Position, comps, 0f, 0f));
                        }
                    }

                    continue;
                }

                var rng = DeterministicRandom.Derive(balance.WorldSeed, 7000UL + (ulong)r * 31UL);
                for (int c = 0; c < Math.Max(0, rule.Count); c++)
                {
                    var comps = Resolve(research, rule.Contents[c % rule.Contents.Count]);
                    if (comps.Length == 0)
                    {
                        continue;
                    }

                    var position = PlaceContainer(balance, sector, layouts, wrecks, placedContainers, rng);
                    placedContainers.Add(position);
                    result.Add(new ComponentSource(result.Count, sector, ComponentSourceKind.Container, -1, position, comps,
                        rng.Range(0f, 360f), rng.Range(-25f, 25f)));
                }
            }

            return result.ToArray();
        }

        /// <summary>Stable hash of a source list: positions (to 0.1 m), kinds, wrecks and contents. Saves compare it.</summary>
        public static ulong Fingerprint(IReadOnlyList<ComponentSource> sources)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var s in sources)
            {
                sb.Append(s.Sector).Append('|').Append((int)s.Kind).Append('|').Append(s.WreckId).Append('|')
                    .Append(Math.Round(s.Position.X * 10)).Append(',').Append(Math.Round(s.Position.Y * 10)).Append(',').Append(Math.Round(s.Position.Z * 10)).Append('|');
                foreach (int c in s.Components)
                {
                    sb.Append(c).Append('.');
                }

                sb.Append(';');
            }

            return SectorLayout.StableHash(sb.ToString());
        }

        private static int[] Resolve(ResearchSettings research, string entry)
        {
            var ids = ResearchSettings.SplitContents(entry);
            var list = new List<int>();
            foreach (string id in ids)
            {
                int index = research.FindComponentIndex(id);
                if (index >= 0)
                {
                    list.Add(index);
                }
            }

            return list.ToArray();
        }

        /// <summary>Sector index of a config id ("" = landing zone), or -1.</summary>
        public static int FindSector(GameBalance balance, string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return 0;
            }

            for (int k = 0; k < (balance.Sectors?.Count ?? 0); k++)
            {
                if (balance.Sectors[k] != null && balance.Sectors[k].Id == id)
                {
                    return k + 1;
                }
            }

            return -1;
        }

        private static Float3 PlaceContainer(GameBalance balance, int sector, IReadOnlyList<SectorLayout> layouts, IReadOnlyList<WreckSpawn> wrecks,
            List<Float3> placed, DeterministicRandom rng)
        {
            Float3 best = Float3.Zero;
            float bestClearance = -1f;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                Float3 p;
                if (sector == 0)
                {
                    // Landing zone: a ring inside the field, never on the capsule's route to the ship (+Z).
                    var f = balance.Field;
                    float min = f.SafeRadius + 12f, max = Math.Max(min + 1f, f.OuterRadius - 6f);
                    float clearance = balance.Wrecks != null ? balance.Wrecks.RouteClearanceDegrees : 30f;
                    float az = clearance + rng.Range(0f, 360f - 2f * clearance);
                    double a = az * Math.PI / 180.0;
                    float d = rng.Range(min, max);
                    float h = rng.Range(-1f, 1f) * d * f.VerticalSquash * 0.5f;
                    p = new Float3((float)Math.Sin(a) * d, h, (float)Math.Cos(a) * d);
                }
                else
                {
                    var def = layouts[sector].Definition;
                    float min = def.SafeRadiusMeters + 10f, max = Math.Max(min + 1f, def.RadiusMeters * 0.85f);
                    double a = rng.Range(0f, (float)(Math.PI * 2.0));
                    float d = rng.Range(min, max);
                    float h = rng.Range(-0.6f, 0.6f) * def.HalfHeightMeters;
                    p = layouts[sector].Center + new Float3((float)Math.Sin(a) * d, h, (float)Math.Cos(a) * d);
                }

                float nearest = float.MaxValue;
                foreach (var w in wrecks)
                {
                    if (w.SectorIndex == sector)
                    {
                        nearest = Math.Min(nearest, (w.Position - p).Magnitude);
                    }
                }

                foreach (var q in placed)
                {
                    nearest = Math.Min(nearest, (q - p).Magnitude);
                }

                if (nearest >= ContainerSpacing)
                {
                    return p;
                }

                if (nearest > bestClearance)
                {
                    bestClearance = nearest;
                    best = p;
                }
            }

            return best;
        }
    }
}
