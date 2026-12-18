using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// Everything needed to restore a session. Deliberately compact: recycled debris is stored
    /// as id ranges (not one record per bolt) and the field itself is regenerated from the seed.
    /// </summary>
    [Serializable]
    public sealed class SaveData
    {
        /// <summary>
        /// 1 = M1. 2 = M2: adds <see cref="CapsuleLocation"/> (schema 1 files load as "at the debris field").
        /// 3 = M3: adds <see cref="WreckCutMasks"/>, <see cref="WreckChunkCount"/> and <see cref="SelectedTool"/>
        /// (older files load with every wreck intact and hands in use).
        /// 4 = M4: adds <see cref="Sectors"/> and <see cref="CapsuleSectorId"/> (older files: only the landing zone was played).
        /// </summary>
        /// 5 = M7: story. 6 = M12: destination sector, research components, technologies, lab, component sources, scanner
        /// (older files: owned upgrades count as researched, see GameSession.RestoreResearch).
        /// 7 = M13: equipment loadout and the state of the industrial equipment (older files: loadout from the owned tools,
        /// no deployed equipment).
        public const int CurrentSchemaVersion = 7;

        public int SchemaVersion = CurrentSchemaVersion;
        public string GameVersion = string.Empty;

        public ulong WorldSeed;
        public int DebrisCount;

        public long Credits;
        public long Fuel;
        public long Components;

        public double OxygenSeconds;
        public long Deaths;
        public double PlayTimeSeconds;

        public List<string> OwnedUpgrades = new List<string>();
        public List<IdRange> RecycledRanges = new List<IdRange>();
        public List<int> CarriedIds = new List<int>();

        public Float3 PlayerPosition;
        public float PlayerYaw;
        public float PlayerPitch;

        /// <summary><see cref="Core.CapsuleLocation"/> as a number (0 = debris field).</summary>
        public int CapsuleLocation;

        /// <summary>One bit mask per large wreck: bit <c>i</c> set = attachment point <c>i</c> is cut. Empty = all intact.</summary>
        public List<int> WreckCutMasks = new List<int>();

        /// <summary>Number of wreck-part ids when the save was written; detects a changed wreck layout.</summary>
        public int WreckChunkCount;

        /// <summary><see cref="Core.ToolKind"/> in hand as a number (0 = hands).</summary>
        public int SelectedTool;

        /// <summary>
        /// Progress in the sectors beyond the landing zone (M4), one entry per sector the player touched.
        /// The fields above (recycled, carried, wrecks) only describe the landing zone, as before.
        /// </summary>
        public List<SectorSaveData> Sectors = new List<SectorSaveData>();

        /// <summary>Id of the sector the capsule is parked at; empty = the landing zone.</summary>
        public string CapsuleSectorId = string.Empty;

        // M7 story (schema 5). Older saves simply have none.
        public List<string> StoryDelivered = new List<string>();
        public List<string> StoryRead = new List<string>();

        /// <summary>"messageId:optionId" per answered choice.</summary>
        public List<string> StoryChoices = new List<string>();

        public List<string> StorySecrets = new List<string>();
        public List<string> StoryEndings = new List<string>();

        /// <summary>Owner requirement 8: "messageId:seconds" arrival times (empty in older saves: the time shows as unknown).</summary>
        public List<string> StoryTimes = new List<string>();

        /// <summary>Owner requirement 8: archived message ids.</summary>
        public List<string> StoryArchived = new List<string>();

        /// <summary>M16: upgrade ids the player marked as favourites (tracked) in the PDA catalogue.</summary>
        public List<string> PdaFavorites = new List<string>();

        // M12 (schema 6).

        /// <summary>A sector was chosen on the strategic table (false = none chosen).</summary>
        public bool HasDestination;

        /// <summary>Id of the chosen sector; empty with <see cref="HasDestination"/> = the landing zone.</summary>
        public string DestinationSectorId = string.Empty;

        /// <summary>"componentId:count" for every component in the ship's storage.</summary>
        public List<string> ResearchComponents = new List<string>();

        /// <summary>Researched technology ids.</summary>
        public List<string> ResearchDone = new List<string>();

        /// <summary>"techId:secondsLeft" per running research (the components were already paid).</summary>
        public List<string> ResearchActive = new List<string>();

        /// <summary>Component sources already taken (indices of the generated list) and that list's fingerprint.</summary>
        public List<IdRange> SourcesTaken = new List<IdRange>();
        public ulong SourcesFingerprint;

        public double ScannerCooldown;

        /// <summary>Source tracked by the Mk VI scanner, -1 = none.</summary>
        public int ScannerTracked = -1;

        // M13 (schema 7).

        /// <summary>Tool ids in the loadout slots (keys 2..); "hands" = empty slot. Empty list = a save from before M13.</summary>
        public List<string> Loadout = new List<string>();

        /// <summary>"key=value" records of the equipment (container, beacons, station, vessel, drones, pressed cargo).</summary>
        public List<string> EquipmentRecords = new List<string>();
    }

    /// <summary>
    /// One sector's progress. Ids are local to the sector (0 = first piece of its first chunk), so
    /// adding or resizing another sector does not shift them. <see cref="Fingerprint"/> identifies the
    /// sector layout; if the config changed it, the sector starts fresh instead of misreading ids.
    /// </summary>
    [Serializable]
    public sealed class SectorSaveData
    {
        public string Id = string.Empty;
        public ulong Fingerprint;
        public List<IdRange> RecycledRanges = new List<IdRange>();
        public List<int> CarriedIds = new List<int>();
        public List<int> WreckCutMasks = new List<int>();
    }

    /// <summary>Inclusive id range [Start, End].</summary>
    [Serializable]
    public struct IdRange : IEquatable<IdRange>
    {
        public int Start;
        public int End;

        public IdRange(int start, int end)
        {
            Start = start;
            End = end;
        }

        public int Length => End - Start + 1;

        public bool Equals(IdRange other) => Start == other.Start && End == other.End;
        public override bool Equals(object obj) => obj is IdRange other && Equals(other);
        public override int GetHashCode() => (Start * 397) ^ End;
        public override string ToString() => Start == End ? Start.ToString() : $"{Start}-{End}";
    }

    /// <summary>Run-length encoding of id sets: 0,1,2,3,7,9,10 → [0-3],[7],[9-10].</summary>
    public static class IdRangeCodec
    {
        public static List<IdRange> Encode(IEnumerable<int> ids)
        {
            var sorted = new List<int>(ids);
            sorted.Sort();
            var result = new List<IdRange>();
            int i = 0;
            while (i < sorted.Count)
            {
                int start = sorted[i];
                int end = start;
                i++;
                while (i < sorted.Count && (sorted[i] == end || sorted[i] == end + 1))
                {
                    end = sorted[i];
                    i++;
                }

                result.Add(new IdRange(start, end));
            }

            return result;
        }

        /// <summary>Expands ranges. Returns false for reversed/negative/out-of-bounds/overlapping ranges.</summary>
        public static bool TryDecode(IReadOnlyList<IdRange> ranges, int maxExclusive, out List<int> ids)
        {
            ids = new List<int>();
            var seen = new HashSet<int>();
            if (ranges == null)
            {
                return true;
            }

            foreach (var r in ranges)
            {
                if (r.Start < 0 || r.End < r.Start || r.End >= maxExclusive)
                {
                    ids = null;
                    return false;
                }

                for (int id = r.Start; id <= r.End; id++)
                {
                    if (!seen.Add(id))
                    {
                        ids = null;
                        return false;
                    }

                    ids.Add(id);
                }
            }

            return true;
        }
    }
}
