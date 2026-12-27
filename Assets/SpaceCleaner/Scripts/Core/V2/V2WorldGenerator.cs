using System;

namespace SpaceCleaner.Core.V2
{
    /// <summary>Aggregated facts about a generated world (cheap to compute, used by the simulator and the tests).</summary>
    public sealed class V2WorldSummary
    {
        public int Count;
        public long TotalCreditsCents;
        public long TotalFuelMilli;
        public long TotalVolumeLiters;
        public long TotalRareBonusCents;
        public readonly int[] CategoryCount = new int[6];
        public readonly long[] CategoryCreditsCents = new long[6];
        public readonly long[] CategoryFuelMilli = new long[6];
        public readonly long[] CategoryVolumeLiters = new long[6];
        public readonly int[] RareCount = new int[5];
        public readonly int[] SizeCount = new int[4];
        public int MetalCount;
        public ulong Fingerprint;
    }

    /// <summary>
    /// Deterministic generator of the 100,000 original IDs (type, rarity, value, fuel, volume).
    /// Placement in space is a separate step so that properties never depend on position:
    /// no distance tiers, every category and rarity is mixed through the whole field.
    /// </summary>
    public static class V2WorldGenerator
    {
        private const ulong CategoryShuffleSalt = 0xC47E60C47E60UL;
        private const ulong RareSalt = 0x4A4AE5EEDUL;
        private const ulong PropertySalt = 0x9B07E07E57UL;
        private const ulong MetalSalt = 0x3E7A15A17UL;

        public static V2DebrisSpec[] Generate(V2WorldConfig config)
        {
            var errors = config.Validate();
            if (errors.Count > 0)
            {
                throw new ArgumentException("Invalid world config: " + string.Join("; ", errors));
            }

            int n = config.TotalCount;
            var categoryOfId = BuildShuffledCategories(config);
            var rareOfId = AssignRares(config, categoryOfId);
            var result = new V2DebrisSpec[n];
            for (int id = 0; id < n; id++)
            {
                var def = config.CategoryDef(categoryOfId[id]);
                var rng = DeterministicRandom.Derive(config.Seed, PropertySalt + (ulong)id);

                double u = rng.NextDouble();
                double creditsExact = def.MinCredits + (def.MaxCredits - def.MinCredits) * Math.Pow(u, def.CreditSkewExponent);
                long cents = (long)Math.Round(creditsExact * V2Units.CreditCentsPerCredit, MidpointRounding.AwayFromZero);
                long minCents = def.MinCredits * V2Units.CreditCentsPerCredit;
                long maxCents = def.MaxCredits * V2Units.CreditCentsPerCredit;
                cents = Math.Min(maxCents, Math.Max(minCents, cents));

                int volume = def.MinVolumeLiters + (int)(rng.NextDouble() * (def.MaxVolumeLiters - def.MinVolumeLiters + 1));
                volume = Math.Min(def.MaxVolumeLiters, volume);

                long fuel = def.MinFuelMilli + (long)(rng.NextDouble() * (def.MaxFuelMilli - def.MinFuelMilli + 1));
                fuel = Math.Min(def.MaxFuelMilli, fuel);

                // V2.2: the metal flag has its own stream, so credits, fuel and volume keep their V2.1 values for a seed
                bool metal = DeterministicRandom.Derive(config.Seed, MetalSalt + (ulong)id).Range(0, V2Units.BasisPoints) < def.MetalShareBp;
                result[id] = new V2DebrisSpec(id, categoryOfId[id], rareOfId[id], cents, fuel, volume, def.Size, metal);
            }

            return result;
        }

        public static V2WorldSummary Summarize(V2DebrisSpec[] world, V2WorldConfig config)
        {
            var s = new V2WorldSummary { Count = world.Length };
            ulong h = 1469598103934665603UL;
            for (int i = 0; i < world.Length; i++)
            {
                var d = world[i];
                int c = (int)d.Category;
                s.CategoryCount[c]++;
                s.CategoryCreditsCents[c] += d.BaseCreditsCents;
                s.CategoryFuelMilli[c] += d.BaseFuelMilli;
                s.CategoryVolumeLiters[c] += d.VolumeLiters;
                s.TotalCreditsCents += d.BaseCreditsCents;
                s.TotalFuelMilli += d.BaseFuelMilli;
                s.TotalVolumeLiters += d.VolumeLiters;
                s.RareCount[(int)d.Rare]++;
                s.SizeCount[(int)d.Size]++;
                if (d.IsMetal)
                {
                    s.MetalCount++;
                }
                if (d.Rare != V2Rare.None)
                {
                    s.TotalRareBonusCents += config.RareDef(d.Rare).BonusCents;
                }

                unchecked
                {
                    h = (h ^ (ulong)d.Id) * 1099511628211UL;
                    h = (h ^ (ulong)d.Category) * 1099511628211UL;
                    h = (h ^ (ulong)d.Rare) * 1099511628211UL;
                    h = (h ^ (ulong)d.BaseCreditsCents) * 1099511628211UL;
                    h = (h ^ (ulong)d.BaseFuelMilli) * 1099511628211UL;
                    h = (h ^ (ulong)d.VolumeLiters) * 1099511628211UL;
                    h = (h ^ ((ulong)d.Size | (d.IsMetal ? 0x100UL : 0UL))) * 1099511628211UL;
                }
            }

            s.Fingerprint = h;
            return s;
        }

        /// <summary>IDs are laid out category by category and then shuffled, so a category is uniformly spread over the ID space.</summary>
        private static V2Category[] BuildShuffledCategories(V2WorldConfig config)
        {
            var cats = new V2Category[config.TotalCount];
            int k = 0;
            for (int i = 0; i < config.Categories.Count; i++)
            {
                var def = config.Categories[i];
                for (int j = 0; j < def.Count; j++)
                {
                    cats[k++] = def.Category;
                }
            }

            var rng = DeterministicRandom.Derive(config.Seed, CategoryShuffleSalt);
            for (int i = cats.Length - 1; i > 0; i--)
            {
                int j = rng.Range(0, i + 1);
                var t = cats[i];
                cats[i] = cats[j];
                cats[j] = t;
            }

            return cats;
        }

        private static V2Rare[] AssignRares(V2WorldConfig config, V2Category[] categoryOfId)
        {
            var rareOfId = new V2Rare[categoryOfId.Length];
            long[] counts = config.RareCountsByType();
            for (int r = 0; r < config.Rares.Count; r++)
            {
                var def = config.Rares[r];
                int want = (int)counts[r];
                if (want == 0)
                {
                    continue;
                }

                // Candidate IDs: still ordinary and of the home category. Partial Fisher-Yates with a stream of its own.
                var candidates = new int[categoryOfId.Length];
                int m = 0;
                for (int id = 0; id < categoryOfId.Length; id++)
                {
                    if (categoryOfId[id] == def.HomeCategory && rareOfId[id] == V2Rare.None)
                    {
                        candidates[m++] = id;
                    }
                }

                var rng = DeterministicRandom.Derive(config.Seed, RareSalt + (ulong)def.Type);
                for (int i = 0; i < want; i++)
                {
                    int j = i + rng.Range(0, m - i);
                    int t = candidates[i];
                    candidates[i] = candidates[j];
                    candidates[j] = t;
                    rareOfId[candidates[i]] = def.Type;
                }
            }

            return rareOfId;
        }
    }
}
