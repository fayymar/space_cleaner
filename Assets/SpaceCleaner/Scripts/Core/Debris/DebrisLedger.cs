using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>Where a piece of debris currently is.</summary>
    public enum DebrisLocation : byte
    {
        /// <summary>Floating in space, can be collected.</summary>
        World = 0,

        /// <summary>In the player's inventory, not yet recycled.</summary>
        Carried = 1,

        /// <summary>Burned in the incinerator. Final; never returns.</summary>
        Recycled = 2,

        /// <summary>Still part of a large wreck: becomes <see cref="World"/> when its attachment point is cut.</summary>
        Attached = 3,

        /// <summary>
        /// M5: picked up by a drone and on its way to the capsule incinerator. Becomes <see cref="Recycled"/>
        /// on delivery. Saves do not record it, so after loading such a piece floats in the world again.
        /// </summary>
        Hauled = 4,

        /// <summary>
        /// M13: held by a hand tool in flight (capture net bundle, winch). Still physically in space; it becomes
        /// <see cref="Carried"/> or <see cref="Stored"/> on arrival, or <see cref="World"/> when let go. Saves do not
        /// record it: after loading or a death such a piece floats free again.
        /// </summary>
        Captured = 5,

        /// <summary>
        /// M13: inside an equipment store (towed container, magnetic beacon, salvage vessel hold). Not paid yet:
        /// it is recycled only by the capsule incinerator or processed by a recycling station. Saved per store.
        /// </summary>
        Stored = 6,

        /// <summary>M13: delivered to a recycling station's buffer and waiting to be processed (paid when processed).</summary>
        Buffered = 7,
    }

    /// <summary>
    /// A run of consecutive ids in the ledger: same starting location, same group (sector), units
    /// given by a repeating pattern. An explicit list of units is a pattern as long as the run; a
    /// chunked sector uses its chunk recipe, so a billion pieces need only a few numbers.
    /// </summary>
    public sealed class LedgerSegment
    {
        public LedgerSegment(int group, int count, long[] unitPattern, DebrisLocation initial, int pageSize)
        {
            Group = group;
            Count = count;
            UnitPattern = unitPattern ?? throw new ArgumentNullException(nameof(unitPattern));
            Initial = initial;
            PageSize = pageSize;
        }

        /// <summary>Totals are also kept per group (the session uses one group per sector).</summary>
        public int Group { get; }

        public int Count { get; }
        public long[] UnitPattern { get; }
        public DebrisLocation Initial { get; }

        /// <summary>Ids per storage page; a page is only allocated once one of its pieces moves.</summary>
        public int PageSize { get; }

        /// <summary>A run with one explicit unit value per id.</summary>
        public static LedgerSegment Explicit(int group, IReadOnlyList<long> units, DebrisLocation initial)
        {
            var copy = new long[units.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = units[i];
            }

            return new LedgerSegment(group, copy.Length, copy, initial, 256);
        }
    }

    /// <summary>
    /// Source of truth for the location of every piece of debris. Maintains running totals so that
    /// <c>World + Carried + Recycled + Attached + Hauled + Captured + Stored + Buffered == Total</c> holds after every operation (checked by
    /// <see cref="CheckInvariant"/>), overall and per group (sector). Parts of large wrecks are in the
    /// ledger from the start (as Attached), so cutting a wreck only moves units, never creates them.
    ///
    /// M4: storage is sparse. Ids are grouped into pages (one page = one chunk in a sector); a page
    /// that was never touched stores nothing and all its pieces are at their starting location.
    /// Memory therefore grows with the pieces the player actually moved, not with the size of space,
    /// and totals of untouched space come from the unit patterns by formula.
    /// </summary>
    public sealed class DebrisLedger
    {
        private const int LocationCount = 8;

        private readonly Seg[] _segments;
        private readonly long[] _groupTotals;
        private readonly long[] _groupUnits; // [group * LocationCount + location]

        private sealed class Seg
        {
            public int Start;
            public int Count;
            public int Group;
            public long[] Pattern;
            public DebrisLocation Initial;
            public int PageSize;
            public long TotalUnits;
            public readonly Dictionary<int, byte[]> Pages = new Dictionary<int, byte[]>();

            /// <summary>M14: units of this segment per location (cluster remaining / cleaned share).</summary>
            public readonly long[] LocUnits = new long[LocationCount];

            /// <summary>M14: change stamp of each touched page (renderers rebuild only what changed).</summary>
            public readonly Dictionary<int, long> Stamps = new Dictionary<int, long>();
        }

        public DebrisLedger(IReadOnlyList<long> unitsPerPiece)
            : this(unitsPerPiece, unitsPerPiece?.Count ?? 0)
        {
        }

        /// <summary>Ids from <paramref name="firstAttachedId"/> on are wreck parts and start <see cref="DebrisLocation.Attached"/>.</summary>
        public DebrisLedger(IReadOnlyList<long> unitsPerPiece, int firstAttachedId)
            : this(LegacySegments(unitsPerPiece, firstAttachedId))
        {
        }

        public DebrisLedger(IReadOnlyList<LedgerSegment> segments)
        {
            if (segments == null)
            {
                throw new ArgumentNullException(nameof(segments));
            }

            _segments = new Seg[segments.Count];
            int start = 0;
            int groups = 1;
            long total = 0;
            FirstAttachedId = -1;
            for (int i = 0; i < segments.Count; i++)
            {
                var s = segments[i];
                if (s.Count < 0 || s.Group < 0 || (s.Count > 0 && s.UnitPattern.Length == 0) || s.PageSize <= 0)
                {
                    throw new ArgumentException($"Invalid ledger segment {i}.", nameof(segments));
                }

                foreach (long u in s.UnitPattern)
                {
                    if (u <= 0)
                    {
                        throw new ArgumentOutOfRangeException(nameof(segments), $"Debris in segment {i} has non-positive units {u}.");
                    }
                }

                var seg = new Seg
                {
                    Start = start,
                    Count = s.Count,
                    Group = s.Group,
                    Pattern = (long[])s.UnitPattern.Clone(),
                    Initial = s.Initial,
                    PageSize = s.PageSize,
                };
                seg.TotalUnits = UnitsOfRange(seg, 0, seg.Count);
                _segments[i] = seg;
                if (s.Initial == DebrisLocation.Attached && FirstAttachedId < 0 && s.Count > 0)
                {
                    FirstAttachedId = start;
                }

                start = checked(start + s.Count);
                total = checked(total + seg.TotalUnits);
                groups = Math.Max(groups, s.Group + 1);
            }

            Count = start;
            if (FirstAttachedId < 0)
            {
                FirstAttachedId = Count;
            }

            TotalUnits = total;
            GroupCount = groups;
            _groupTotals = new long[groups];
            _groupUnits = new long[groups * LocationCount];
            foreach (var seg in _segments)
            {
                _groupTotals[seg.Group] = checked(_groupTotals[seg.Group] + seg.TotalUnits);
            }

            ResetLocations();
        }

        /// <summary>First id of a wreck part in the first group; ids below it are small debris.</summary>
        public int FirstAttachedId { get; }

        public int Count { get; }
        public int GroupCount { get; }
        public long TotalUnits { get; }
        public long WorldUnits { get; private set; }
        public long CarriedUnits { get; private set; }
        public long RecycledUnits { get; private set; }
        public long AttachedUnits { get; private set; }
        public long HauledUnits { get; private set; }
        public long CapturedUnits { get; private set; }
        public long StoredUnits { get; private set; }
        public long BufferedUnits { get; private set; }

        public int RecycledCount { get; private set; }

        /// <summary>Recycled share of the total pollution, in [0, 1].</summary>
        public double CleanedFraction => TotalUnits == 0 ? 1.0 : (double)RecycledUnits / TotalUnits;

        /// <summary>Storage pages allocated so far: grows only with debris the player moved.</summary>
        public int TouchedPageCount
        {
            get
            {
                int n = 0;
                foreach (var seg in _segments)
                {
                    n += seg.Pages.Count;
                }

                return n;
            }
        }

        public long GetGroupTotal(int group) => group >= 0 && group < GroupCount ? _groupTotals[group] : 0;

        /// <summary>M14: number of segments (in the order they were given).</summary>
        public int SegmentCount => _segments.Length;

        public long GetSegmentTotal(int segment) => _segments[segment].TotalUnits;

        public long GetSegmentUnits(int segment, DebrisLocation location) => _segments[segment].LocUnits[(int)location];

        public long GetGroupUnits(int group, DebrisLocation location)
            => group >= 0 && group < GroupCount ? _groupUnits[group * LocationCount + (int)location] : 0;

        /// <summary>Recycled share of one group, in [0, 1].</summary>
        public double GroupCleanedFraction(int group)
        {
            long total = GetGroupTotal(group);
            return total == 0 ? 1.0 : (double)GetGroupUnits(group, DebrisLocation.Recycled) / total;
        }

        public bool IsValidId(int id) => id >= 0 && id < Count;

        private long _version = 1;
        private long _resetStamp = 1;

        /// <summary>M14: grows with every change of any piece.</summary>
        public long Version => _version;

        /// <summary>
        /// M14: a stamp that changes whenever a piece of the page (chunk) holding <paramref name="id"/> changes place, so a
        /// view can keep what it built for a chunk until the stamp moves. Cheap: one dictionary lookup.
        /// </summary>
        public long PageStamp(int id)
        {
            EnsureValid(id);
            var seg = FindSegment(id);
            return seg.Stamps.TryGetValue((id - seg.Start) / seg.PageSize, out long s) ? s : _resetStamp;
        }

        public int GroupOf(int id)
        {
            EnsureValid(id);
            return FindSegment(id).Group;
        }

        public DebrisLocation GetLocation(int id)
        {
            EnsureValid(id);
            var seg = FindSegment(id);
            int local = id - seg.Start;
            return seg.Pages.TryGetValue(local / seg.PageSize, out var page) ? (DebrisLocation)page[local % seg.PageSize] : seg.Initial;
        }

        public long GetUnits(int id)
        {
            EnsureValid(id);
            var seg = FindSegment(id);
            return seg.Pattern[(id - seg.Start) % seg.Pattern.Length];
        }

        /// <summary>
        /// Moves a piece between locations. Only the transitions of the game loop are legal:
        /// World→Carried (collect), Carried→World (death), Carried→Recycled (incinerate),
        /// Attached→World (a wreck part is cut off).
        /// Returns false and changes nothing for anything else.
        /// </summary>
        public bool TryMove(int id, DebrisLocation from, DebrisLocation to)
        {
            if (!IsValidId(id) || !IsLegalTransition(from, to))
            {
                return false;
            }

            var seg = FindSegment(id);
            int local = id - seg.Start;
            int pageIndex = local / seg.PageSize;
            seg.Pages.TryGetValue(pageIndex, out var page);
            var current = page != null ? (DebrisLocation)page[local % seg.PageSize] : seg.Initial;
            if (current != from)
            {
                return false;
            }

            if (page == null)
            {
                page = new byte[seg.PageSize];
                if (seg.Initial != DebrisLocation.World)
                {
                    for (int i = 0; i < page.Length; i++)
                    {
                        page[i] = (byte)seg.Initial;
                    }
                }

                seg.Pages[pageIndex] = page;
            }

            long u = seg.Pattern[local % seg.Pattern.Length];
            AddToTotal(seg.Group, from, -u);
            AddToTotal(seg.Group, to, u);
            seg.LocUnits[(int)from] -= u;
            seg.LocUnits[(int)to] += u;
            page[local % seg.PageSize] = (byte)to;
            seg.Stamps[pageIndex] = ++_version;
            if (to == DebrisLocation.Recycled)
            {
                RecycledCount++;
            }

            return true;
        }

        public static bool IsLegalTransition(DebrisLocation from, DebrisLocation to)
        {
            return (from == DebrisLocation.World && to == DebrisLocation.Carried)
                || (from == DebrisLocation.Carried && to == DebrisLocation.World)
                || (from == DebrisLocation.Carried && to == DebrisLocation.Recycled)
                || (from == DebrisLocation.Attached && to == DebrisLocation.World)
                || (from == DebrisLocation.World && to == DebrisLocation.Hauled)
                || (from == DebrisLocation.Hauled && to == DebrisLocation.Recycled)
                // M13: hand tools that hold debris in flight (net, winch)
                || (from == DebrisLocation.World && to == DebrisLocation.Captured)
                || (from == DebrisLocation.Captured && to == DebrisLocation.World)
                || (from == DebrisLocation.Captured && to == DebrisLocation.Carried)
                || (from == DebrisLocation.Captured && to == DebrisLocation.Stored)
                // M13: equipment stores (container, beacon, vessel) and their logistics
                || (from == DebrisLocation.World && to == DebrisLocation.Stored)
                || (from == DebrisLocation.Carried && to == DebrisLocation.Stored)
                || (from == DebrisLocation.Stored && to == DebrisLocation.World)
                || (from == DebrisLocation.Stored && to == DebrisLocation.Carried)
                || (from == DebrisLocation.Stored && to == DebrisLocation.Hauled)
                || (from == DebrisLocation.Stored && to == DebrisLocation.Recycled)
                || (from == DebrisLocation.Stored && to == DebrisLocation.Buffered)
                || (from == DebrisLocation.Hauled && to == DebrisLocation.Stored)
                || (from == DebrisLocation.Hauled && to == DebrisLocation.Buffered)
                || (from == DebrisLocation.Hauled && to == DebrisLocation.World)
                // M13: recycling station
                || (from == DebrisLocation.Carried && to == DebrisLocation.Buffered)
                || (from == DebrisLocation.Buffered && to == DebrisLocation.Recycled);
        }

        /// <summary>
        /// Recomputes totals from the stored pages and compares them with the running counters.
        /// Untouched pages are still at their starting location, so their units come from the formula:
        /// the cost is proportional to the touched pages, not to the size of space.
        /// </summary>
        public bool CheckInvariant()
        {
            var sums = new long[_groupUnits.Length];
            foreach (var seg in _segments)
            {
                long touchedUnits = 0;
                foreach (var pair in seg.Pages)
                {
                    int first = pair.Key * seg.PageSize;
                    int end = Math.Min(seg.Count, first + seg.PageSize);
                    for (int local = first; local < end; local++)
                    {
                        int loc = pair.Value[local - first];
                        if (loc >= LocationCount)
                        {
                            return false;
                        }

                        long u = seg.Pattern[local % seg.Pattern.Length];
                        sums[seg.Group * LocationCount + loc] += u;
                        touchedUnits += u;
                    }
                }

                sums[seg.Group * LocationCount + (int)seg.Initial] += seg.TotalUnits - touchedUnits;
            }

            long w = 0, c = 0, r = 0, a = 0, h = 0, cap = 0, st = 0, bu = 0;
            for (int g = 0; g < GroupCount; g++)
            {
                long groupSum = 0;
                for (int l = 0; l < LocationCount; l++)
                {
                    long v = sums[g * LocationCount + l];
                    if (v != _groupUnits[g * LocationCount + l] || v < 0)
                    {
                        return false;
                    }

                    groupSum += v;
                }

                if (groupSum != _groupTotals[g])
                {
                    return false;
                }

                w += sums[g * LocationCount + (int)DebrisLocation.World];
                c += sums[g * LocationCount + (int)DebrisLocation.Carried];
                r += sums[g * LocationCount + (int)DebrisLocation.Recycled];
                a += sums[g * LocationCount + (int)DebrisLocation.Attached];
                h += sums[g * LocationCount + (int)DebrisLocation.Hauled];
                cap += sums[g * LocationCount + (int)DebrisLocation.Captured];
                st += sums[g * LocationCount + (int)DebrisLocation.Stored];
                bu += sums[g * LocationCount + (int)DebrisLocation.Buffered];
            }

            return w == WorldUnits && c == CarriedUnits && r == RecycledUnits && a == AttachedUnits && h == HauledUnits
                && cap == CapturedUnits && st == StoredUnits && bu == BufferedUnits
                && checked(WorldUnits + CarriedUnits + RecycledUnits + AttachedUnits + HauledUnits + CapturedUnits + StoredUnits + BufferedUnits) == TotalUnits
                && WorldUnits >= 0 && CarriedUnits >= 0 && RecycledUnits >= 0 && AttachedUnits >= 0 && HauledUnits >= 0
                && CapturedUnits >= 0 && StoredUnits >= 0 && BufferedUnits >= 0;
        }

        public List<int> GetIds(DebrisLocation location) => GetIds(location, 0, Count);

        /// <summary>
        /// Ids at <paramref name="location"/> within [<paramref name="from"/>, <paramref name="toExclusive"/>), ascending.
        /// For a location other than a segment's starting one only touched pages are visited.
        /// </summary>
        public List<int> GetIds(DebrisLocation location, int from, int toExclusive)
        {
            var result = new List<int>();
            from = Math.Max(0, from);
            toExclusive = Math.Min(Count, toExclusive);
            foreach (var seg in _segments)
            {
                int a = Math.Max(from, seg.Start) - seg.Start;
                int b = Math.Min(toExclusive, seg.Start + seg.Count) - seg.Start;
                if (a >= b)
                {
                    continue;
                }

                if (seg.Initial == location)
                {
                    for (int local = a; local < b; local++)
                    {
                        if (!seg.Pages.TryGetValue(local / seg.PageSize, out var page) || page[local % seg.PageSize] == (byte)location)
                        {
                            result.Add(seg.Start + local);
                        }
                    }

                    continue;
                }

                var keys = new List<int>(seg.Pages.Keys);
                keys.Sort();
                foreach (int key in keys)
                {
                    var page = seg.Pages[key];
                    int first = Math.Max(a, key * seg.PageSize);
                    int end = Math.Min(b, Math.Min(seg.Count, (key + 1) * seg.PageSize));
                    for (int local = first; local < end; local++)
                    {
                        if (page[local - key * seg.PageSize] == (byte)location)
                        {
                            result.Add(seg.Start + local);
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Rebuilds state from a save: everything starts at its initial location, then released (cut
        /// off), recycled and carried ids are applied. Throws if the ids are invalid or overlap; the
        /// caller validates first so a corrupt save never reaches this point.
        /// </summary>
        internal void RestoreFrom(IEnumerable<int> releasedIds, IEnumerable<int> recycledIds, IEnumerable<int> carriedIds)
        {
            ResetLocations();
            Apply(releasedIds, recycledIds, carriedIds);
        }

        /// <summary>Like <see cref="RestoreFrom"/> but on top of the current state (used per sector).</summary>
        internal void Apply(IEnumerable<int> releasedIds, IEnumerable<int> recycledIds, IEnumerable<int> carriedIds)
        {
            foreach (int id in releasedIds)
            {
                if (!TryMove(id, DebrisLocation.Attached, DebrisLocation.World))
                {
                    throw new InvalidOperationException($"Cannot release wreck part {id}.");
                }
            }

            foreach (int id in recycledIds)
            {
                if (!TryMove(id, DebrisLocation.World, DebrisLocation.Carried) || !TryMove(id, DebrisLocation.Carried, DebrisLocation.Recycled))
                {
                    throw new InvalidOperationException($"Cannot restore recycled debris {id}.");
                }
            }

            foreach (int id in carriedIds)
            {
                if (!TryMove(id, DebrisLocation.World, DebrisLocation.Carried))
                {
                    throw new InvalidOperationException($"Cannot restore carried debris {id}.");
                }
            }
        }

        private void ResetLocations()
        {
            _resetStamp = ++_version;
            WorldUnits = 0;
            CarriedUnits = 0;
            RecycledUnits = 0;
            AttachedUnits = 0;
            HauledUnits = 0;
            CapturedUnits = 0;
            StoredUnits = 0;
            BufferedUnits = 0;
            RecycledCount = 0;
            Array.Clear(_groupUnits, 0, _groupUnits.Length);
            foreach (var seg in _segments)
            {
                seg.Pages.Clear();
                seg.Stamps.Clear();
                Array.Clear(seg.LocUnits, 0, seg.LocUnits.Length);
                seg.LocUnits[(int)seg.Initial] = seg.TotalUnits;
                AddToTotal(seg.Group, seg.Initial, seg.TotalUnits);
            }
        }

        private static IReadOnlyList<LedgerSegment> LegacySegments(IReadOnlyList<long> unitsPerPiece, int firstAttachedId)
        {
            if (unitsPerPiece == null)
            {
                throw new ArgumentNullException(nameof(unitsPerPiece));
            }

            if (firstAttachedId < 0 || firstAttachedId > unitsPerPiece.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(firstAttachedId));
            }

            var small = new long[firstAttachedId];
            var parts = new long[unitsPerPiece.Count - firstAttachedId];
            for (int i = 0; i < unitsPerPiece.Count; i++)
            {
                if (unitsPerPiece[i] <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(unitsPerPiece), $"Debris {i} has non-positive units {unitsPerPiece[i]}.");
                }

                if (i < firstAttachedId)
                {
                    small[i] = unitsPerPiece[i];
                }
                else
                {
                    parts[i - firstAttachedId] = unitsPerPiece[i];
                }
            }

            return new[]
            {
                LedgerSegment.Explicit(0, small, DebrisLocation.World),
                LedgerSegment.Explicit(0, parts, DebrisLocation.Attached),
            };
        }

        private static long UnitsOfRange(Seg seg, int from, int toExclusive)
        {
            int n = toExclusive - from;
            if (n <= 0)
            {
                return 0;
            }

            int len = seg.Pattern.Length;
            long patternSum = 0;
            foreach (long u in seg.Pattern)
            {
                patternSum = checked(patternSum + u);
            }

            // Whole repetitions of the pattern by formula, the remainder one by one.
            long total = 0;
            int i = from;
            while (i < toExclusive && i % len != 0)
            {
                total = checked(total + seg.Pattern[i % len]);
                i++;
            }

            long full = (toExclusive - i) / len;
            total = checked(total + checked(full * patternSum));
            for (int k = i + (int)(full * len); k < toExclusive; k++)
            {
                total = checked(total + seg.Pattern[k % len]);
            }

            return total;
        }

        private Seg FindSegment(int id)
        {
            int lo = 0, hi = _segments.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (_segments[mid].Start <= id)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            // Skip empty segments that share a start with the next one.
            while (lo < _segments.Length - 1 && _segments[lo].Count == 0)
            {
                lo++;
            }

            while (_segments[lo].Start + _segments[lo].Count <= id && lo < _segments.Length - 1)
            {
                lo++;
            }

            return _segments[lo];
        }

        private void AddToTotal(int group, DebrisLocation loc, long delta)
        {
            int index = group * LocationCount + (int)loc;
            _groupUnits[index] = checked(_groupUnits[index] + delta);
            switch (loc)
            {
                case DebrisLocation.World: WorldUnits = checked(WorldUnits + delta); break;
                case DebrisLocation.Carried: CarriedUnits = checked(CarriedUnits + delta); break;
                case DebrisLocation.Recycled: RecycledUnits = checked(RecycledUnits + delta); break;
                case DebrisLocation.Attached: AttachedUnits = checked(AttachedUnits + delta); break;
                case DebrisLocation.Hauled: HauledUnits = checked(HauledUnits + delta); break;
                case DebrisLocation.Captured: CapturedUnits = checked(CapturedUnits + delta); break;
                case DebrisLocation.Stored: StoredUnits = checked(StoredUnits + delta); break;
                case DebrisLocation.Buffered: BufferedUnits = checked(BufferedUnits + delta); break;
            }
        }

        private void EnsureValid(int id)
        {
            if (!IsValidId(id))
            {
                throw new ArgumentOutOfRangeException(nameof(id), $"Unknown debris id {id}.");
            }
        }
    }
}
