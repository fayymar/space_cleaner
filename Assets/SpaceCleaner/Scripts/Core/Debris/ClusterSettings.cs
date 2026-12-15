using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>M14: shapes of debris clusters.</summary>
    public enum ClusterShape
    {
        /// <summary>A round cloud.</summary>
        Cloud = 0,

        /// <summary>An elongated stream of fragments (an ellipsoid 3–5× longer than wide).</summary>
        Stream = 1,

        /// <summary>A small, very dense clump.</summary>
        Clump = 2,

        /// <summary>A ring of fragments (torus).</summary>
        Ring = 3,

        /// <summary>A huge industrial junkyard: dense outer layers, heavy core.</summary>
        Junkyard = 4,

        /// <summary>A halo around a wreck (satellite, rocket stage, station module): the wreck sits in its core.</summary>
        WreckHalo = 5,

        /// <summary>Sparse fine debris filling the whole sector between the clusters.</summary>
        FineField = 6,
    }

    /// <summary>A debris type and its weight in a cluster mix.</summary>
    [Serializable]
    public sealed class ClusterMixEntry
    {
        public string TypeId = "bolt";
        public double Weight = 1;

        public ClusterMixEntry Clone() => (ClusterMixEntry)MemberwiseClone();
    }

    /// <summary>One kind of cluster in a sector: how many, how big, how dense, what they are made of.</summary>
    [Serializable]
    public sealed class ClusterKindSpec
    {
        public ClusterShape Shape = ClusterShape.Cloud;

        /// <summary>Number of clusters of this kind (ignored for wreck halos: one per wreck; and the fine field: one).</summary>
        public int Count = 4;

        public float RadiusMin = 12f;
        public float RadiusMax = 20f;

        /// <summary>Pieces per 1000 m³ in the outer layers.</summary>
        public float Density = 40f;

        /// <summary>Share of the radius that is the core (heavier mix, a bit denser); 0 = no core.</summary>
        public float CoreFraction = 0f;

        /// <summary>Outer-layer mix (empty = the sector's own mix).</summary>
        public List<ClusterMixEntry> Mix = new List<ClusterMixEntry>();

        /// <summary>Core mix: larger fragments, valuable parts (empty = the outer mix).</summary>
        public List<ClusterMixEntry> CoreMix = new List<ClusterMixEntry>();

        /// <summary>Hazard level shown on the scanner and the map (0 none … 3 high); the sector's own hazards still apply.</summary>
        public int Hazard;

        public ClusterKindSpec Clone()
        {
            var c = (ClusterKindSpec)MemberwiseClone();
            c.Mix = new List<ClusterMixEntry>();
            foreach (var m in Mix ?? new List<ClusterMixEntry>())
            {
                c.Mix.Add(m?.Clone());
            }

            c.CoreMix = new List<ClusterMixEntry>();
            foreach (var m in CoreMix ?? new List<ClusterMixEntry>())
            {
                c.CoreMix.Add(m?.Clone());
            }

            return c;
        }
    }

    /// <summary>
    /// M14 (data version 9): a sector built of clusters instead of an even grid. Every cluster is filled with cells of the
    /// sector's <see cref="SectorDefinition.PiecesPerChunk"/> pieces; a denser cluster simply has smaller cells. Nothing is
    /// stored per piece: positions come from (seed, cluster, cell). Disabled = the M4 even grid (kept for old configs and
    /// for migrating old saves).
    /// </summary>
    [Serializable]
    public sealed class SectorClusterSettings
    {
        public bool Enabled;

        /// <summary>Clusters keep this distance from the capsule's parking spot and from each other's centres, metres.</summary>
        public float RouteClearance = 30f;

        public List<ClusterKindSpec> Kinds = new List<ClusterKindSpec>();

        public SectorClusterSettings Clone()
        {
            var c = (SectorClusterSettings)MemberwiseClone();
            c.Kinds = new List<ClusterKindSpec>();
            foreach (var k in Kinds ?? new List<ClusterKindSpec>())
            {
                c.Kinds.Add(k?.Clone());
            }

            return c;
        }
    }

    /// <summary>A generated cluster: stable id, place, size, shape, density, mix and its cells (chunks) in the layout.</summary>
    public sealed class DebrisClusterInfo
    {
        /// <summary>Stable id inside the sector ("c03"), from the generation order.</summary>
        public string Id;
        public int Index;
        public ClusterShape Shape;
        public Float3 Center;

        /// <summary>Main radius (for a ring: the ring radius); <see cref="Extent"/> = bounding radius.</summary>
        public float Radius;
        public float Extent;

        /// <summary>Unit axis of a stream or a ring (normal), and the stream's length factor.</summary>
        public Float3 Axis;
        public float Stretch = 1f;

        /// <summary>Pieces per 1000 m³ (outer layers) and the cell edge that gives it.</summary>
        public float Density;
        public float CellSize;
        public float CoreRadius;
        public int Hazard;

        /// <summary>Wreck in the core (halo), -1 = none.</summary>
        public int WreckId = -1;

        public int FirstChunk;
        public int ChunkCount;

        /// <summary>Chunks of the core (they come first in the cluster's range): heavier recipe.</summary>
        public int CoreChunkCount;

        public int[] Types;
        public long[] Units;
        public int[] CoreTypes;
        public long[] CoreUnits;

        public long InitialUnits;
        public int InitialPieces;
    }
}
