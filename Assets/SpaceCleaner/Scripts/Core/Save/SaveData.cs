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
        public const int CurrentSchemaVersion = 1;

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
