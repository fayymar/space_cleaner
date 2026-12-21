using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>The six ordinary categories of the single V2 junk field (master plan 6.2).</summary>
    public enum V2Category
    {
        SmallDebris = 0,
        IndustrialScrap = 1,
        Electronics = 2,
        TechModules = 3,
        LargeWreckage = 4,
        HighValueLarge = 5,
    }

    /// <summary>Four rare finds. A rare ID is an ordinary ID that carries a fixed bonus; it never adds an object.</summary>
    public enum V2Rare
    {
        None = 0,
        ValuablesContainer = 1,
        FlightRecorder = 2,
        ComputeModule = 3,
        PreciousComponent = 4,
    }

    /// <summary>
    /// Static description of one category. Credits are whole credits (converted to cents at generation),
    /// fuel is milli-units, volume is liters. Min/Max are hard bounds: they are what makes the fuel lower bound provable.
    /// </summary>
    public sealed class V2CategoryDef
    {
        public V2Category Category;
        public int Count;
        public int MinCredits;
        public int MaxCredits;
        /// <summary>Target mean of the credit distribution (whole credits, may be fractional).</summary>
        public double AvgCredits;
        public int MinVolumeLiters;
        public int MaxVolumeLiters;
        public long MinFuelMilli;
        public long MaxFuelMilli;

        /// <summary>
        /// Exponent k of the skew u^k that makes the mean of a [Min, Max] draw equal AvgCredits:
        /// mean = Min + (Max - Min) / (k + 1)  =&gt;  k = (Max - Min) / (Avg - Min) - 1.
        /// </summary>
        public double CreditSkewExponent => (MaxCredits - MinCredits) / (AvgCredits - MinCredits) - 1.0;
    }

    public sealed class V2RareDef
    {
        public V2Rare Type;
        public V2Category HomeCategory;
        /// <summary>Relative share of the rare population (master plan 6.2.1: 320/130/45/5 of 500).</summary>
        public int Share;
        /// <summary>Fixed extra reward in credit cents, paid once per original ID (multiplied by the furnace yield).</summary>
        public long BonusCents;
    }

    /// <summary>Complete, versioned definition of a generated world. Same config + seed =&gt; the same 100,000 IDs.</summary>
    public sealed class V2WorldConfig
    {
        public const string CurrentVersion = "v2.1";

        /// <summary>Owner decision 21.12.2026: exactly 750 rare IDs inside the 100 000.</summary>
        public const int DefaultRareCount = 750;

        /// <summary>
        /// Fuel that no longer fits into the full tank is paid out in credits: cents per milli-unit of fuel (1 = 10 credits per fuel unit).
        /// Fixed rate, no upgrade, the furnace yield is not applied. Calibrated by the Economy Lab (docs/V2_ECONOMY.md).
        /// </summary>
        public const long DefaultOverflowCentsPerFuelMilli = 1;

        public string Version = CurrentVersion;
        public ulong Seed = 1UL;
        public int TotalCount = 100000;
        public int RareCount = DefaultRareCount;
        public List<V2CategoryDef> Categories = DefaultCategories();
        public List<V2RareDef> Rares = DefaultRares();
        public long OverflowCentsPerFuelMilli = DefaultOverflowCentsPerFuelMilli;

        /// <summary>Fuel tank target in milli-units. -1 means "derive": the proven lower bound rounded down to whole thousand units.</summary>
        public long FuelTankCapacityMilli = -1;

        public static V2WorldConfig Default(ulong seed = 1UL, int rareCount = DefaultRareCount)
        {
            return new V2WorldConfig { Seed = seed, RareCount = rareCount };
        }

        public static List<V2CategoryDef> DefaultCategories()
        {
            // Counts and mean credits: master plan 6.2 (starting hypotheses, tuned by the M1 simulation).
            // Fuel per ID is deliberately narrow (+-10% around the mean) so the guaranteed minimum is close to the real total.
            return new List<V2CategoryDef>
            {
                new V2CategoryDef { Category = V2Category.SmallDebris, Count = 45000, MinCredits = 1, MaxCredits = 5, AvgCredits = 3, MinVolumeLiters = 60, MaxVolumeLiters = 100, MinFuelMilli = 360, MaxFuelMilli = 440 },
                new V2CategoryDef { Category = V2Category.IndustrialScrap, Count = 30000, MinCredits = 5, MaxCredits = 20, AvgCredits = 12, MinVolumeLiters = 140, MaxVolumeLiters = 260, MinFuelMilli = 900, MaxFuelMilli = 1100 },
                new V2CategoryDef { Category = V2Category.Electronics, Count = 17000, MinCredits = 20, MaxCredits = 80, AvgCredits = 45, MinVolumeLiters = 110, MaxVolumeLiters = 210, MinFuelMilli = 720, MaxFuelMilli = 880 },
                new V2CategoryDef { Category = V2Category.TechModules, Count = 6000, MinCredits = 80, MaxCredits = 300, AvgCredits = 160, MinVolumeLiters = 350, MaxVolumeLiters = 650, MinFuelMilli = 2250, MaxFuelMilli = 2750 },
                new V2CategoryDef { Category = V2Category.LargeWreckage, Count = 1800, MinCredits = 300, MaxCredits = 2000, AvgCredits = 750, MinVolumeLiters = 3000, MaxVolumeLiters = 7000, MinFuelMilli = 22500, MaxFuelMilli = 27500 },
                new V2CategoryDef { Category = V2Category.HighValueLarge, Count = 200, MinCredits = 2000, MaxCredits = 10000, AvgCredits = 4000, MinVolumeLiters = 12000, MaxVolumeLiters = 20000, MinFuelMilli = 72000, MaxFuelMilli = 88000 },
            };
        }

        public static List<V2RareDef> DefaultRares()
        {
            // V2.1 (owner 21.12.2026): 750 rare IDs = 480 / 195 / 67 / 8. With RareCount = 750 the shares reproduce these counts exactly.
            return new List<V2RareDef>
            {
                new V2RareDef { Type = V2Rare.ValuablesContainer, HomeCategory = V2Category.IndustrialScrap, Share = 480, BonusCents = 250 * V2Units.CreditCentsPerCredit },
                new V2RareDef { Type = V2Rare.FlightRecorder, HomeCategory = V2Category.Electronics, Share = 195, BonusCents = 600 * V2Units.CreditCentsPerCredit },
                new V2RareDef { Type = V2Rare.ComputeModule, HomeCategory = V2Category.TechModules, Share = 67, BonusCents = 2000 * V2Units.CreditCentsPerCredit },
                new V2RareDef { Type = V2Rare.PreciousComponent, HomeCategory = V2Category.Electronics, Share = 8, BonusCents = 15000 * V2Units.CreditCentsPerCredit },
            };
        }

        public V2CategoryDef CategoryDef(V2Category category)
        {
            for (int i = 0; i < Categories.Count; i++)
            {
                if (Categories[i].Category == category)
                {
                    return Categories[i];
                }
            }

            throw new ArgumentException("Unknown category " + category);
        }

        public V2RareDef RareDef(V2Rare type)
        {
            for (int i = 0; i < Rares.Count; i++)
            {
                if (Rares[i].Type == type)
                {
                    return Rares[i];
                }
            }

            throw new ArgumentException("Unknown rare type " + type);
        }

        /// <summary>
        /// Analytic lower bound of the total base fuel over ANY valid generation of this config:
        /// every ID of a category has at least that category's MinFuelMilli, and fuel is conserved by cutting.
        /// </summary>
        public long FuelLowerBoundMilli()
        {
            long sum = 0;
            for (int i = 0; i < Categories.Count; i++)
            {
                sum = checked(sum + Categories[i].Count * Categories[i].MinFuelMilli);
            }

            return sum;
        }

        /// <summary>Tank capacity in milli-units: explicit, or the lower bound rounded down to whole thousand units.</summary>
        public long ResolveFuelTankCapacityMilli()
        {
            if (FuelTankCapacityMilli >= 0)
            {
                return FuelTankCapacityMilli;
            }

            long bound = FuelLowerBoundMilli();
            long step = 1000L * V2Units.FuelMilliPerUnit;
            return bound / step * step;
        }

        /// <summary>Rare population per type for <see cref="RareCount"/> (largest remainder over the shares).</summary>
        public long[] RareCountsByType()
        {
            var shares = new long[Rares.Count];
            for (int i = 0; i < Rares.Count; i++)
            {
                shares[i] = Rares[i].Share;
            }

            return V2Units.Apportion(RareCount, shares, false);
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            long total = 0;
            var seen = new HashSet<V2Category>();
            for (int i = 0; i < Categories.Count; i++)
            {
                var c = Categories[i];
                total += c.Count;
                if (!seen.Add(c.Category))
                {
                    errors.Add("Duplicate category " + c.Category);
                }

                if (c.Count <= 0 || c.MinCredits < 1 || c.MaxCredits < c.MinCredits)
                {
                    errors.Add(c.Category + ": bad count/credit range.");
                }

                if (!(c.AvgCredits > c.MinCredits && c.AvgCredits < c.MaxCredits))
                {
                    errors.Add(c.Category + ": AvgCredits must lie strictly inside (Min, Max).");
                }

                if (c.MinVolumeLiters < 1 || c.MaxVolumeLiters < c.MinVolumeLiters)
                {
                    errors.Add(c.Category + ": bad volume range.");
                }

                if (c.MinFuelMilli < 1 || c.MaxFuelMilli < c.MinFuelMilli)
                {
                    errors.Add(c.Category + ": fuel must be positive (every burned object yields fuel).");
                }
            }

            if (total != TotalCount)
            {
                errors.Add("Category counts sum to " + total + " but TotalCount is " + TotalCount + ".");
            }

            if (RareCount < 0 || RareCount > TotalCount)
            {
                errors.Add("RareCount out of range.");
            }

            if (OverflowCentsPerFuelMilli < 0)
            {
                errors.Add("Overflow conversion rate must not be negative.");
            }

            long capacity = ResolveFuelTankCapacityMilli();
            if (capacity <= 0 || capacity > FuelLowerBoundMilli())
            {
                errors.Add("Fuel tank capacity must be positive and not above the guaranteed fuel of the whole field.");
            }

            var rareCounts = RareCountsByType();
            var perHome = new Dictionary<V2Category, long>();
            for (int i = 0; i < Rares.Count; i++)
            {
                var home = Rares[i].HomeCategory;
                perHome.TryGetValue(home, out long have);
                perHome[home] = have + rareCounts[i];
                if (Rares[i].BonusCents <= 0)
                {
                    errors.Add(Rares[i].Type + ": bonus must be positive.");
                }
            }

            foreach (var kv in perHome)
            {
                if (kv.Value > CategoryDef(kv.Key).Count)
                {
                    errors.Add("More rare IDs than IDs in category " + kv.Key + ".");
                }
            }

            return errors;
        }
    }

    /// <summary>One original (pre-cut) object of the field. This is the unit of the 100,000 counter.</summary>
    public readonly struct V2DebrisSpec
    {
        public readonly int Id;
        public readonly V2Category Category;
        public readonly V2Rare Rare;
        public readonly long BaseCreditsCents;
        public readonly long BaseFuelMilli;
        public readonly int VolumeLiters;

        public V2DebrisSpec(int id, V2Category category, V2Rare rare, long baseCreditsCents, long baseFuelMilli, int volumeLiters)
        {
            Id = id;
            Category = category;
            Rare = rare;
            BaseCreditsCents = baseCreditsCents;
            BaseFuelMilli = baseFuelMilli;
            VolumeLiters = volumeLiters;
        }
    }
}
