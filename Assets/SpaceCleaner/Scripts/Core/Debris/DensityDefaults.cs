using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M14 (data version 9) defaults: dense debris clusters in the sectors, a denser start around the capsule and the
    /// economy retuned to the bigger amount of debris. Kept apart so the frozen version-8 defaults are "today minus this".
    /// Numbers are hypotheses checked by the validation, the progression model and the stress tests (docs/DEBRIS_DENSITY_BALANCE.md).
    /// </summary>
    public static class DensityDefaults
    {
        public static void Apply(GameBalance b)
        {
            // the landing zone keeps its approved 300 pieces and layout (tutorial area, pinned economy of M1–M3)

            // economy for ten to twenty times more pieces: lighter pieces (the hold is not full in seconds), the belt opens
            // earlier, the way home needs more fuel (the story uses shares, not numbers)
            b.FuelReturnTarget = 550_000;

            // late automation scaled to the dense belt: the vessel and the station do the mass cleaning of the late game
            if (b.Equipment != null && !b.Equipment.IsEmpty)
            {
                b.Equipment.Vessel.UnitsPerSecondByTier = new[] { 6f, 16f };
                b.Equipment.Vessel.HoldByTier = new long[] { 4000, 12000 };
                b.Equipment.Vessel.UnloadUnitsPerSecond = 40f;
                b.Equipment.Station.UnitsPerSecondByTier = new[] { 3f, 8f, 20f };
                b.Equipment.Station.BufferByTier = new long[] { 1000, 3000, 8000 };
                b.Equipment.Beacon.UnitsPerSecondByTier = new[] { 0.4f, 1.0f, 2.5f };
            }

            // the station and the vessel arrive while there is still a lot to clean (shorter research chain)
            SetTech(b, "t_m13_station_1", TechTier.Industrial, "t_m13_hauler_1");
            SetTech(b, "t_m13_vessel_1", TechTier.Experimental, "t_m13_station_1");
            var graveyard = b.Sectors.Find(s => s.Id == "rocket_graveyard");
            if (graveyard != null)
            {
                graveyard.UnitMultiplier = 3;
                graveyard.Clusters = new SectorClusterSettings
                {
                    Enabled = true,
                    RouteClearance = 28f,
                    Kinds = new List<ClusterKindSpec>
                    {
                        Kind(ClusterShape.WreckHalo, 0, 10f, 13f, 30f, 0.45f, null, Mix(("panel", 2), ("tank", 3), ("bolt", 1))),
                        Kind(ClusterShape.Junkyard, 1, 30f, 32f, 170f, 0.4f, null, Mix(("tank", 3), ("panel", 3), ("wire", 1)), hazard: 1),
                        Kind(ClusterShape.Cloud, 1, 21f, 23f, 120f, 0.3f, null, Mix(("tank", 2), ("panel", 2), ("board", 1))), // a large cloud (5–15 k)
                        Kind(ClusterShape.Cloud, 10, 12f, 20f, 26f, 0f, null, null),
                        Kind(ClusterShape.Stream, 5, 7f, 10f, 28f, 0f, null, null),
                        Kind(ClusterShape.Clump, 10, 5f, 7f, 220f, 0f, Mix(("tank", 3), ("panel", 2), ("bolt", 1)), null),
                        Kind(ClusterShape.FineField, 1, 0f, 0f, 0.6f, 0f, Mix(("bolt", 3), ("wire", 2), ("board", 1)), null),
                    },
                };
            }

            var belt = b.Sectors.Find(s => s.Id == "satellite_belt");
            if (belt != null)
            {
                belt.UnitMultiplier = 15;
                belt.UnlockCleanFraction = 0.1;
                belt.Clusters = new SectorClusterSettings
                {
                    Enabled = true,
                    RouteClearance = 32f,
                    Kinds = new List<ClusterKindSpec>
                    {
                        Kind(ClusterShape.WreckHalo, 0, 9f, 12f, 30f, 0.45f, null, Mix(("board", 3), ("panel", 2))),
                        Kind(ClusterShape.Junkyard, 2, 40f, 46f, 82f, 0.35f, null, Mix(("panel", 3), ("board", 2), ("bolt", 1)), hazard: 2),
                        Kind(ClusterShape.Ring, 2, 30f, 40f, 28f, 0f, null, null),
                        Kind(ClusterShape.Cloud, 1, 23f, 25f, 100f, 0.3f, null, Mix(("panel", 2), ("board", 2), ("bolt", 1))), // a large cloud (5–15 k)
                        Kind(ClusterShape.Cloud, 12, 12f, 22f, 22f, 0f, null, null),
                        Kind(ClusterShape.Stream, 6, 8f, 12f, 24f, 0f, null, null),
                        Kind(ClusterShape.Clump, 8, 5f, 7f, 200f, 0f, Mix(("panel", 3), ("board", 2)), null),
                        Kind(ClusterShape.FineField, 1, 0f, 0f, 0.5f, 0f, Mix(("bolt", 3), ("wire", 2), ("board", 1)), null),
                    },
                };
            }
        }

        /// <summary>Removes exactly what <see cref="Apply"/> changed (the frozen version-8 defaults).</summary>
        public static void Strip(GameBalance b)
        {
            b.FuelReturnTarget = 250_000;
            if (b.Equipment != null && !b.Equipment.IsEmpty)
            {
                b.Equipment.Vessel.UnitsPerSecondByTier = new[] { 2f, 6f };
                b.Equipment.Vessel.HoldByTier = new long[] { 1500, 5000 };
                b.Equipment.Vessel.UnloadUnitsPerSecond = 20f;
                b.Equipment.Station.UnitsPerSecondByTier = new[] { 0.8f, 2.5f, 8f };
                b.Equipment.Station.BufferByTier = new long[] { 300, 1000, 4000 };
                b.Equipment.Beacon.UnitsPerSecondByTier = new[] { 0.6f, 1.5f, 4f };
            }

            SetTech(b, "t_m13_station_1", TechTier.Experimental, "t_m13_hauler_1;t_m13_shredder_1");
            SetTech(b, "t_m13_vessel_1", TechTier.Final, "t_m13_station_1;t_m13_dismantler_1");

            foreach (var s in b.Sectors)
            {
                s.Clusters = null;
                if (s.Id == "rocket_graveyard")
                {
                    s.UnitMultiplier = 10;
                }

                if (s.Id == "satellite_belt")
                {
                    s.UnitMultiplier = 100;
                    s.UnlockCleanFraction = 0.6;
                }
            }
        }

        private static void SetTech(GameBalance b, string id, TechTier tier, string requires)
        {
            var t = b.Research?.FindTech(id);
            if (t == null)
            {
                return;
            }

            t.Tier = tier;
            t.ResearchSeconds = ResearchSettings.DefaultSeconds(tier);
            t.RequiresTechIds = new List<string>(requires.Split(';'));
        }

        private static ClusterKindSpec Kind(ClusterShape shape, int count, float rMin, float rMax, float density, float core,
            List<ClusterMixEntry> mix, List<ClusterMixEntry> coreMix, int hazard = 0)
        {
            return new ClusterKindSpec
            {
                Shape = shape,
                Count = count,
                RadiusMin = rMin,
                RadiusMax = rMax,
                Density = density,
                CoreFraction = core,
                Mix = mix ?? new List<ClusterMixEntry>(),
                CoreMix = coreMix ?? new List<ClusterMixEntry>(),
                Hazard = hazard,
            };
        }

        private static List<ClusterMixEntry> Mix(params (string id, double w)[] entries)
        {
            var list = new List<ClusterMixEntry>();
            foreach (var (id, w) in entries)
            {
                list.Add(new ClusterMixEntry { TypeId = id, Weight = w });
            }

            return list;
        }
    }
}
