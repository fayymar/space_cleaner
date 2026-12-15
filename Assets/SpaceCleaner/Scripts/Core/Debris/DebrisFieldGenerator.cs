using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>Spawn description of one piece of debris. Pure data, no GameObject.</summary>
    public readonly struct DebrisSpawn
    {
        public readonly int Id;
        public readonly int TypeIndex;
        public readonly Float3 Position;

        /// <summary>Initial rotation as Euler angles in degrees.</summary>
        public readonly Float3 EulerDegrees;

        /// <summary>Slow tumble, degrees per second around each axis.</summary>
        public readonly Float3 SpinDegreesPerSecond;

        public readonly float Scale;
        public readonly long Units;

        public DebrisSpawn(int id, int typeIndex, Float3 position, Float3 eulerDegrees, Float3 spin, float scale, long units)
        {
            Id = id;
            TypeIndex = typeIndex;
            Position = position;
            EulerDegrees = eulerDegrees;
            SpinDegreesPerSecond = spin;
            Scale = scale;
            Units = units;
        }
    }

    /// <summary>
    /// Deterministically lays out the prototype debris field from a seed. The same balance
    /// and seed always produce identical ids, types and positions, so a save file only has
    /// to remember which ids were recycled; nothing is regenerated after loading.
    /// </summary>
    public static class DebrisFieldGenerator
    {
        public static DebrisSpawn[] Generate(GameBalance balance)
        {
            if (balance == null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            return Generate(balance.WorldSeed, balance.DebrisCount, balance.DebrisTypes, balance.Field);
        }

        public static DebrisSpawn[] Generate(ulong seed, int count, IReadOnlyList<DebrisTypeDefinition> types, DebrisFieldSettings field)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            if (types == null || types.Count == 0)
            {
                throw new ArgumentException("At least one debris type is required.", nameof(types));
            }

            if (field == null)
            {
                throw new ArgumentNullException(nameof(field));
            }

            double totalWeight = 0;
            foreach (var t in types)
            {
                totalWeight += Math.Max(0.0, t.SpawnWeight);
            }

            if (!(totalWeight > 0))
            {
                throw new ArgumentException("Total spawn weight must be positive.", nameof(types));
            }

            // Separate streams so changing the cluster count does not reshuffle item types.
            var clusterRng = DeterministicRandom.Derive(seed, 1);
            var itemRng = DeterministicRandom.Derive(seed, 2);

            var clusters = new Float3[Math.Max(0, field.ClusterCount)];
            int near = Math.Max(0, Math.Min(field.NearCapsuleClusters, clusters.Length));
            for (int c = 0; c < clusters.Length; c++)
            {
                // M14.1: the first clusters can be pulled right outside the safe zone (0 = the M1 layout, unchanged)
                float inner = field.SafeRadius + field.ClusterRadius;
                float outer = c < near ? Math.Min(field.OuterRadius - field.ClusterRadius * 0.5f, inner + 14f) : field.OuterRadius - field.ClusterRadius * 0.5f;
                clusters[c] = RandomPointInShell(clusterRng, inner, outer, field.VerticalSquash);
            }

            var result = new DebrisSpawn[count];
            for (int i = 0; i < count; i++)
            {
                int typeIndex = PickType(itemRng, types, totalWeight);
                var type = types[typeIndex];

                Float3 position;
                bool clustered = clusters.Length > 0 && itemRng.NextDouble() < field.ClusteredFraction;
                if (clustered)
                {
                    Float3 center = clusters[itemRng.Range(0, clusters.Length)];
                    float r = field.ClusterRadius * (float)Math.Pow(itemRng.NextDouble(), 0.6);
                    position = center + itemRng.OnUnitSphere() * r;
                }
                else
                {
                    position = RandomPointInShell(itemRng, field.SafeRadius, field.OuterRadius, field.VerticalSquash);
                }

                position = PushOutOfSafeZone(position, field.SafeRadius);

                var euler = new Float3(itemRng.Range(0f, 360f), itemRng.Range(0f, 360f), itemRng.Range(0f, 360f));
                var spin = itemRng.OnUnitSphere() * itemRng.Range(3f, 18f);
                float scale = itemRng.Range(type.MinScale, type.MaxScale);
                result[i] = new DebrisSpawn(i, typeIndex, position, euler, spin, scale, type.Units);
            }

            return result;
        }

        private static int PickType(DeterministicRandom rng, IReadOnlyList<DebrisTypeDefinition> types, double totalWeight)
        {
            double roll = rng.NextDouble() * totalWeight;
            for (int t = 0; t < types.Count; t++)
            {
                roll -= Math.Max(0.0, types[t].SpawnWeight);
                if (roll < 0)
                {
                    return t;
                }
            }

            // Rounding can leave a tiny remainder: use the last type that can spawn at all
            // (wreck parts have weight 0 and must never appear in the small field).
            for (int t = types.Count - 1; t > 0; t--)
            {
                if (types[t].SpawnWeight > 0)
                {
                    return t;
                }
            }

            return 0;
        }

        private static Float3 RandomPointInShell(DeterministicRandom rng, float inner, float outer, float squash)
        {
            if (outer < inner)
            {
                outer = inner;
            }

            Float3 dir = rng.OnUnitSphere();
            dir = new Float3(dir.X, dir.Y * squash, dir.Z).Normalized;
            // Cube-root sampling gives uniform density in the volume.
            double inner3 = (double)inner * inner * inner;
            double outer3 = (double)outer * outer * outer;
            float r = (float)Math.Pow(inner3 + (outer3 - inner3) * rng.NextDouble(), 1.0 / 3.0);
            return dir * r;
        }

        private static Float3 PushOutOfSafeZone(Float3 position, float safeRadius)
        {
            float distance = position.Magnitude;
            if (distance >= safeRadius)
            {
                return position;
            }

            Float3 dir = distance > 1e-4f ? position / distance : Float3.Forward;
            return dir * safeRadius;
        }
    }
}
