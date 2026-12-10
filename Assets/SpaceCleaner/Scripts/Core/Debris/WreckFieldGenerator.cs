using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// One large wreck. Its parts are ordinary debris ids: part <c>i</c> (held by attachment point
    /// <c>i</c>) is <see cref="FirstChunkId"/> + i, and the core is <see cref="CoreChunkId"/>.
    /// </summary>
    public readonly struct WreckSpawn
    {
        public readonly int Id;

        /// <summary>Index into <see cref="GameBalance.WreckTypes"/>.</summary>
        public readonly int TypeIndex;

        public readonly Float3 Position;

        /// <summary>Rotation around the vertical axis, degrees. Wrecks do not tumble, so they are easy to cut.</summary>
        public readonly float YawDegrees;

        public readonly int PointCount;
        public readonly int FirstChunkId;

        /// <summary>Total units of the wreck: exactly the sum of all its parts and the core.</summary>
        public readonly long Units;

        /// <summary>Sector the wreck lies in (0 = landing zone).</summary>
        public readonly int SectorIndex;

        public WreckSpawn(int id, int typeIndex, Float3 position, float yawDegrees, int pointCount, int firstChunkId, long units, int sectorIndex = 0)
        {
            SectorIndex = sectorIndex;
            Id = id;
            TypeIndex = typeIndex;
            Position = position;
            YawDegrees = yawDegrees;
            PointCount = pointCount;
            FirstChunkId = firstChunkId;
            Units = units;
        }

        public int CoreChunkId => FirstChunkId + PointCount;
        public int ChunkCount => PointCount + 1;

        /// <summary>Bit mask with one bit per attachment point: all points cut.</summary>
        public int FullMask => PointCount >= 31 ? int.MaxValue : (1 << PointCount) - 1;

        public int PartChunkId(int point) => FirstChunkId + point;

        public bool OwnsChunk(int debrisId) => debrisId >= FirstChunkId && debrisId <= CoreChunkId;
    }

    /// <summary>Wrecks plus the spawn records of all their parts (ids follow the small debris).</summary>
    public sealed class WreckLayout
    {
        public WreckLayout(WreckSpawn[] wrecks, DebrisSpawn[] chunks)
        {
            Wrecks = wrecks;
            Chunks = chunks;
        }

        public WreckSpawn[] Wrecks { get; }

        /// <summary>Spawn record of every part, in id order. <c>Chunks[k].Id == firstChunkId + k</c>.</summary>
        public DebrisSpawn[] Chunks { get; }
    }

    /// <summary>
    /// Deterministically places the large wrecks in a ring at the edge of the field and works out
    /// where each part floats once it is cut off. Same seed and settings → same layout, so a save only
    /// stores one small bit mask per wreck ("which points are cut").
    ///
    /// Geometry (shared with the Unity visuals): attachment point <c>i</c> of <c>N</c> sits on the
    /// body at angle 360·i/N around the wreck's vertical axis, at <see cref="WreckTypeDefinition.Radius"/>.
    /// The part sticks out along that direction; its mesh is long along local +Z.
    /// </summary>
    public static class WreckFieldGenerator
    {
        /// <summary>How far a part's centre is from its attachment point, as a fraction of the part's scale.</summary>
        public const float PartCenterOffset = 0.55f;

        public static WreckLayout Generate(GameBalance balance, int firstChunkId)
        {
            if (balance == null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            int count = balance.EffectiveWreckCount;
            var wrecks = new WreckSpawn[count];
            var chunks = new List<DebrisSpawn>();
            if (count == 0)
            {
                return new WreckLayout(wrecks, chunks.ToArray());
            }

            var settings = balance.Wrecks;
            var rng = DeterministicRandom.Derive(balance.WorldSeed, 3);
            float clearance = settings.RouteClearanceDegrees;
            float arc = 360f - 2f * clearance;
            float step = arc / count;
            int nextId = firstChunkId;

            for (int w = 0; w < count; w++)
            {
                int typeIndex = w % balance.WreckTypes.Count;

                float azimuth = clearance + step * (w + 0.5f) + rng.Range(-0.3f, 0.3f) * step;
                float distance = rng.Range(settings.MinDistance, settings.MaxDistance);
                float height = rng.Range(-settings.MaxHeight, settings.MaxHeight);
                double a = azimuth * Math.PI / 180.0;
                var position = new Float3((float)Math.Sin(a) * distance, height, (float)Math.Cos(a) * distance);
                float yaw = rng.Range(0f, 360f);

                wrecks[w] = BuildWreck(balance, rng, w, typeIndex, position, yaw, ref nextId, chunks, 1, 0);
            }

            return new WreckLayout(wrecks, chunks.ToArray());
        }

        /// <summary>
        /// Adds the parts of one wreck (attachment parts, then the core) to <paramref name="chunks"/> with
        /// consecutive ids from <paramref name="nextId"/>. Every part is worth its type's units ×
        /// <paramref name="unitMultiplier"/>. Shared by the landing ring and the M4 sectors.
        /// </summary>
        public static WreckSpawn BuildWreck(GameBalance balance, DeterministicRandom rng, int wreckId, int typeIndex,
            Float3 position, float yaw, ref int nextId, List<DebrisSpawn> chunks, long unitMultiplier, int sectorIndex)
        {
            var type = balance.WreckTypes[typeIndex];
            int points = Math.Max(1, Math.Min(WreckTypeDefinition.MaxAttachmentPoints, type.AttachmentPoints));
            int partType = balance.FindDebrisTypeIndex(type.PartTypeId);
            int coreType = balance.FindDebrisTypeIndex(type.CoreTypeId);
            partType = partType < 0 ? 0 : partType;
            coreType = coreType < 0 ? 0 : coreType;
            float drift = balance.Wrecks != null ? balance.Wrecks.PartDriftMeters : 1f;

            int first = nextId;
            long units = 0;
            for (int p = 0; p <= points; p++)
            {
                bool isCore = p == points;
                int t = isCore ? coreType : partType;
                var def = balance.DebrisTypes[t];
                float scale = rng.Range(def.MinScale, def.MaxScale);
                var spin = rng.OnUnitSphere() * rng.Range(2f, 7f);

                Float3 local;
                float partYaw;
                if (isCore)
                {
                    local = Float3.Zero;
                    partYaw = yaw;
                }
                else
                {
                    float pointAngle = PointAngle(p, points);
                    local = Direction(pointAngle) * (type.Radius + scale * PartCenterOffset + drift);
                    partYaw = yaw + pointAngle;
                }

                long partUnits = checked(def.Units * unitMultiplier);
                var home = position + RotateYaw(local, yaw);
                chunks.Add(new DebrisSpawn(nextId, t, home, new Float3(0f, partYaw, 0f), spin, scale, partUnits));
                units = checked(units + partUnits);
                nextId++;
            }

            return new WreckSpawn(wreckId, typeIndex, position, yaw, points, first, units, sectorIndex);
        }

        /// <summary>Angle of attachment point <paramref name="point"/> around the wreck, degrees.</summary>
        public static float PointAngle(int point, int pointCount) => 360f * point / Math.Max(1, pointCount);

        /// <summary>Horizontal unit vector for an angle around the vertical axis (0° = +Z, 90° = +X).</summary>
        public static Float3 Direction(float angleDegrees)
        {
            double a = angleDegrees * Math.PI / 180.0;
            return new Float3((float)Math.Sin(a), 0f, (float)Math.Cos(a));
        }

        /// <summary>Rotates a vector around the vertical axis (same convention as Unity's Quaternion.Euler(0, yaw, 0)).</summary>
        public static Float3 RotateYaw(Float3 v, float yawDegrees)
        {
            double a = yawDegrees * Math.PI / 180.0;
            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            return new Float3(v.X * c + v.Z * s, v.Y, -v.X * s + v.Z * c);
        }

        /// <summary>Attachment point in the wreck's local space (before its yaw).</summary>
        public static Float3 AttachmentLocal(WreckTypeDefinition type, int point)
            => Direction(PointAngle(point, type.AttachmentPoints)) * type.Radius;

        /// <summary>Where a part sits while it is still attached, in the wreck's local space.</summary>
        public static Float3 AttachedPartLocal(WreckTypeDefinition type, int point, float partScale)
            => Direction(PointAngle(point, type.AttachmentPoints)) * (type.Radius + partScale * PartCenterOffset);
    }
}
