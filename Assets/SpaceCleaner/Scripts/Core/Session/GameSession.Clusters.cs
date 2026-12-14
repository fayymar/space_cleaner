using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M14: state of the debris clusters, read from the ledger's per-segment counters (no per-piece records). A cluster's
    /// small debris lives in one or two ledger segments (core, shell); its remaining units are those still floating in
    /// the world, its cleaned share the recycled ones.
    /// </summary>
    public sealed partial class GameSession
    {
        private List<(int cluster, int segment)>[] _clusterSegments;

        /// <summary>Units of a cluster's small debris in a location.</summary>
        public long ClusterUnits(int sector, int cluster, DebrisLocation location)
        {
            long sum = 0;
            foreach (var (c, seg) in Segs(sector))
            {
                if (c == cluster)
                {
                    sum += Ledger.GetSegmentUnits(seg, location);
                }
            }

            return sum;
        }

        public long ClusterTotalUnits(int sector, int cluster)
        {
            long sum = 0;
            foreach (var (c, seg) in Segs(sector))
            {
                if (c == cluster)
                {
                    sum += Ledger.GetSegmentTotal(seg);
                }
            }

            return sum;
        }

        /// <summary>Share of a cluster still floating in space, in [0, 1].</summary>
        public double ClusterRemainingFraction(int sector, int cluster)
        {
            long total = ClusterTotalUnits(sector, cluster);
            return total == 0 ? 0 : (double)ClusterUnits(sector, cluster, DebrisLocation.World) / total;
        }

        /// <summary>Recycled share of a cluster, in [0, 1].</summary>
        public double ClusterCleanedFraction(int sector, int cluster)
        {
            long total = ClusterTotalUnits(sector, cluster);
            return total == 0 ? 1 : (double)ClusterUnits(sector, cluster, DebrisLocation.Recycled) / total;
        }

        private List<(int cluster, int segment)> Segs(int sector)
            => _clusterSegments != null && sector > 0 && sector < _clusterSegments.Length && _clusterSegments[sector] != null
                ? _clusterSegments[sector]
                : Empty;

        private static readonly List<(int cluster, int segment)> Empty = new List<(int cluster, int segment)>();
    }
}
