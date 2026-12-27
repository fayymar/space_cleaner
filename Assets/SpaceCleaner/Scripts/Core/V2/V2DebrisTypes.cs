using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// The ordinary categories of the single V2 junk field (master plan 6.2). V2.4: <see cref="HighValueLarge"/> is no longer generated;
    /// the number stays because runs started in V2.2 / V2.3 still contain it.
    /// </summary>
    public enum V2Category
    {
        SmallDebris = 0,
        IndustrialScrap = 1,
        Electronics = 2,
        TechModules = 3,
        LargeWreckage = 4,
        HighValueLarge = 5,
    }

    /// <summary>
    /// V2.2: how big an object is for the tools. Every original object counts as ONE unit of capacity whatever its size; the size
    /// class only decides which tool (and which power upgrade) can take it whole. There is no cutting in V2.2.
    /// </summary>
    public enum V2SizeClass
    {
        Small = 0,
        Medium = 1,
        Large = 2,
        /// <summary>V2.4: legacy only. New worlds have no huge objects; old runs keep the class for their layout, but play them as Large.</summary>
        Huge = 3,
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
    /// Static description of one category. Credits are whole credits (converted to cents at generation), fuel is milli-units.
    /// Volume (litres) is TECHNICAL data only (render size, bounding radius); the player never sees litres and capacity is in pieces.
    /// Min/Max are hard bounds: they are what makes the fuel lower bound provable.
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
        /// <summary>V2.2: tool power needed to take an object of this category whole.</summary>
        public V2SizeClass Size;
        /// <summary>V2.2: share of metal objects in basis points (the electromagnet and the buoys pull metal only).</summary>
        public int MetalShareBp;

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
        /// <summary>Relative share of the rare population (V2.1: 480/195/67/8 of 750).</summary>
        public int Share;
        /// <summary>Fixed extra reward in credit cents, paid once per original ID (multiplied by the furnace yield).</summary>
        public long BonusCents;
    }

    /// <summary>Complete, versioned definition of a generated world. Same config + seed =&gt; the same 100,000 IDs.</summary>
    public sealed class V2WorldConfig
    {
        /// <summary>v2.4: no huge objects; their 200 IDs and their value are spread over the other categories.</summary>
        public const string CurrentVersion = "v2.4";

        /// <summary>The world of V2.2 and V2.3 (size classes including Huge). Only for continuing runs started there.</summary>
        public const string LegacyVersion = "v2.2";

        /// <summary>Owner decision 21.12.2026: exactly 750 rare IDs inside the 100 000.</summary>
        public const int DefaultRareCount = 750;

        /// <summary>
        /// Fuel that no longer fits into the full tank is paid out in credits: cents per milli-unit of fuel (1 = 10 credits per fuel unit).
        /// Fixed rate, no upgrade, the furnace yield is not applied.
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

        /// <summary>The world definition a run was started with (saves store the version); null for an unknown version.</summary>
        public static V2WorldConfig For(string version, ulong seed, int rareCount = DefaultRareCount)
        {
            switch (version)
            {
                case CurrentVersion:
                    return Default(seed, rareCount);
                case LegacyVersion:
                    return new V2WorldConfig { Version = LegacyVersion, Seed = seed, RareCount = rareCount, Categories = LegacyCategories() };
                default:
                    return null;
            }
        }

        public bool IsLegacy => Version == LegacyVersion;

        /// <summary>
        /// V2.4 composition (handoff section 2): the huge class is gone. Its 200 IDs went to large wreckage (+100), tech modules (+60)
        /// and electronics (+40); the large objects carry its value and fuel, so the field is worth about the same and the tank of
        /// 123 000 units stays guaranteed for any seed.
        /// </summary>
        public static List<V2CategoryDef> DefaultCategories()
        {
            return new List<V2CategoryDef>
            {
                new V2CategoryDef { Category = V2Category.SmallDebris, Count = 45000, MinCredits = 1, MaxCredits = 5, AvgCredits = 3, MinVolumeLiters = 60, MaxVolumeLiters = 100, MinFuelMilli = 360, MaxFuelMilli = 440, Size = V2SizeClass.Small, MetalShareBp = 5000 },
                new V2CategoryDef { Category = V2Category.IndustrialScrap, Count = 30000, MinCredits = 5, MaxCredits = 20, AvgCredits = 12, MinVolumeLiters = 140, MaxVolumeLiters = 260, MinFuelMilli = 900, MaxFuelMilli = 1100, Size = V2SizeClass.Medium, MetalShareBp = 9000 },
                new V2CategoryDef { Category = V2Category.Electronics, Count = 17040, MinCredits = 20, MaxCredits = 80, AvgCredits = 45, MinVolumeLiters = 110, MaxVolumeLiters = 210, MinFuelMilli = 720, MaxFuelMilli = 880, Size = V2SizeClass.Small, MetalShareBp = 4000 },
                new V2CategoryDef { Category = V2Category.TechModules, Count = 6060, MinCredits = 80, MaxCredits = 300, AvgCredits = 160, MinVolumeLiters = 350, MaxVolumeLiters = 650, MinFuelMilli = 2250, MaxFuelMilli = 2750, Size = V2SizeClass.Medium, MetalShareBp = 7000 },
                new V2CategoryDef { Category = V2Category.LargeWreckage, Count = 1900, MinCredits = 300, MaxCredits = 3000, AvgCredits = 1100, MinVolumeLiters = 3000, MaxVolumeLiters = 7000, MinFuelMilli = 28800, MaxFuelMilli = 35200, Size = V2SizeClass.Large, MetalShareBp = 8000 },
            };
        }

        /// <summary>The V2.2 / V2.3 composition, bit for bit: a legacy run must regenerate exactly the same IDs (fingerprint check).</summary>
        public static List<V2CategoryDef> LegacyCategories()
        {
            // Counts, credits and fuel unchanged from V2.1 (the tank of 123 000 units stays reachable for any seed).
            // V2.2: size class per category (which tool takes it whole) and the metal share (magnet and buoys).
            return new List<V2CategoryDef>
            {
                new V2CategoryDef { Category = V2Category.SmallDebris, Count = 45000, MinCredits = 1, MaxCredits = 5, AvgCredits = 3, MinVolumeLiters = 60, MaxVolumeLiters = 100, MinFuelMilli = 360, MaxFuelMilli = 440, Size = V2SizeClass.Small, MetalShareBp = 5000 },
                new V2CategoryDef { Category = V2Category.IndustrialScrap, Count = 30000, MinCredits = 5, MaxCredits = 20, AvgCredits = 12, MinVolumeLiters = 140, MaxVolumeLiters = 260, MinFuelMilli = 900, MaxFuelMilli = 1100, Size = V2SizeClass.Medium, MetalShareBp = 9000 },
                new V2CategoryDef { Category = V2Category.Electronics, Count = 17000, MinCredits = 20, MaxCredits = 80, AvgCredits = 45, MinVolumeLiters = 110, MaxVolumeLiters = 210, MinFuelMilli = 720, MaxFuelMilli = 880, Size = V2SizeClass.Small, MetalShareBp = 4000 },
                new V2CategoryDef { Category = V2Category.TechModules, Count = 6000, MinCredits = 80, MaxCredits = 300, AvgCredits = 160, MinVolumeLiters = 350, MaxVolumeLiters = 650, MinFuelMilli = 2250, MaxFuelMilli = 2750, Size = V2SizeClass.Medium, MetalShareBp = 7000 },
                new V2CategoryDef { Category = V2Category.LargeWreckage, Count = 1800, MinCredits = 300, MaxCredits = 2000, AvgCredits = 750, MinVolumeLiters = 3000, MaxVolumeLiters = 7000, MinFuelMilli = 22500, MaxFuelMilli = 27500, Size = V2SizeClass.Large, MetalShareBp = 8000 },
                new V2CategoryDef { Category = V2Category.HighValueLarge, Count = 200, MinCredits = 2000, MaxCredits = 10000, AvgCredits = 4000, MinVolumeLiters = 12000, MaxVolumeLiters = 20000, MinFuelMilli = 72000, MaxFuelMilli = 88000, Size = V2SizeClass.Huge, MetalShareBp = 6000 },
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
        /// every ID of a category has at least that category's MinFuelMilli, and every ID is processed whole.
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

        /// <summary>Number of originals of each size class (index = (int)V2SizeClass).</summary>
        public int[] CountBySize()
        {
            var n = new int[4];
            foreach (var c in Categories)
            {
                n[(int)c.Size] += c.Count;
            }

            return n;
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

                if (c.MetalShareBp < 0 || c.MetalShareBp > V2Units.BasisPoints)
                {
                    errors.Add(c.Category + ": metal share must be 0..10000 bp.");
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

    /// <summary>One original object of the field. This is the unit of the 100,000 counter and of every capacity (1 object = 1 unit).</summary>
    public readonly struct V2DebrisSpec
    {
        public readonly int Id;
        public readonly V2Category Category;
        public readonly V2Rare Rare;
        public readonly long BaseCreditsCents;
        public readonly long BaseFuelMilli;
        /// <summary>Technical only (render size and bounding radius); never shown and never a capacity.</summary>
        public readonly int VolumeLiters;
        /// <summary>What the tools see: Small, Medium or Large.</summary>
        public readonly V2SizeClass Size;
        /// <summary>The class the object was placed with. Differs from <see cref="Size"/> only for the huge objects of legacy runs (played as Large).</summary>
        public readonly V2SizeClass LayoutSize;
        public readonly bool IsMetal;

        public V2DebrisSpec(int id, V2Category category, V2Rare rare, long baseCreditsCents, long baseFuelMilli, int volumeLiters,
            V2SizeClass size = V2SizeClass.Small, bool isMetal = false, V2SizeClass? layoutSize = null)
        {
            Id = id;
            Category = category;
            Rare = rare;
            BaseCreditsCents = baseCreditsCents;
            BaseFuelMilli = baseFuelMilli;
            VolumeLiters = volumeLiters;
            Size = size;
            LayoutSize = layoutSize ?? size;
            IsMetal = isMetal;
        }

        /// <summary>V2.4: a huge object of a legacy run becomes Large for every tool and drone; ID, value and position stay.</summary>
        public V2DebrisSpec WithoutHuge() => Size != V2SizeClass.Huge ? this
            : new V2DebrisSpec(Id, Category, Rare, BaseCreditsCents, BaseFuelMilli, VolumeLiters, V2SizeClass.Large, IsMetal, LayoutSize);
    }
}
