using System;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// M14.1 experiment (not approved balance): four densities of the start zone, kept apart from the defaults so the
    /// owner can switch between them (QA mode → new game). The field keeps its size (70 m), its 10 wrecks and the
    /// capsule's safe zone; only the number of small pieces, their clustering and their mix change.
    /// <list type="bullet">
    /// <item>A — 300 pieces, the shipped M1–M14 layout (the default);</item>
    /// <item>B — 600, C — 900, D — 1 200 pieces: more, smaller clusters, part of them right outside the capsule, and a
    /// lighter mix (more bolts, wires and boards, fewer panels and tank shards).</item>
    /// </list>
    /// A piece weighs at least one unit, so 600+ pieces cannot carry the same 411 units as 300 pieces: the small debris of
    /// the start zone is worth more in B–D (measured in docs/START_ZONE_DENSITY_TEST.md). The base hold can be raised with
    /// the density (<see cref="BaseHoldFor"/>), so a full hold does not send the player back every few seconds.
    /// </summary>
    public static class StartZonePresets
    {
        public static readonly char[] All = { 'A', 'B', 'C', 'D' };

        public static int PiecesOf(char preset)
        {
            switch (char.ToUpperInvariant(preset))
            {
                case 'B': return 600;
                case 'C': return 900;
                case 'D': return 1200;
                default: return 300;
            }
        }

        /// <summary>Base hold proposed with a preset (A keeps the shipped 10 units).</summary>
        public static long BaseHoldFor(char preset)
        {
            switch (char.ToUpperInvariant(preset))
            {
                case 'B': return 15;
                case 'C': return 20;
                case 'D': return 25;
                default: return 10;
            }
        }

        /// <summary>A copy of the balance with the preset applied (A returns an unchanged copy).</summary>
        public static GameBalance Apply(GameBalance source, char preset, bool raiseBaseHold = true)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            var b = source.Clone();
            char p = char.ToUpperInvariant(preset);
            if (p != 'B' && p != 'C' && p != 'D')
            {
                return b;
            }

            int pieces = PiecesOf(p);
            b.DebrisCount = pieces;
            b.Field.ClusterCount = p == 'B' ? 20 : p == 'C' ? 26 : 32;
            b.Field.ClusterRadius = 5f;
            b.Field.ClusteredFraction = 0.82;
            b.Field.NearCapsuleClusters = p == 'B' ? 4 : p == 'C' ? 6 : 8;

            // lighter mix: the landing zone uses the type weights directly (the sectors have their own mixes)
            foreach (var t in b.DebrisTypes)
            {
                switch (t.Id)
                {
                    case "panel": t.SpawnWeight = 0.8; break;
                    case "tank": t.SpawnWeight = 0.4; break;
                }
            }

            if (raiseBaseHold)
            {
                b.InventoryBaseCapacityUnits = Math.Max(b.InventoryBaseCapacityUnits, BaseHoldFor(p));
            }

            return b;
        }
    }
}
