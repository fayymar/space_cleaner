using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core.V2
{
    /// <summary>One of the three places the ship works in. The counts say how the 100 000 originals are shared out.</summary>
    public sealed class V2SectorDef
    {
        public string Id;
        /// <summary>Originals of each category (index = (int)V2Category), for the full-size world; scaled for small test worlds.</summary>
        public int[] Counts;
        /// <summary>Small-only start around the ship; false = every size from the clear zone outwards.</summary>
        public bool EasyStart;
    }

    /// <summary>
    /// Layout 3: the three sectors of the first version (landing zone, rocket graveyard, satellite belt). The world itself (IDs,
    /// value, fuel, rares) is the same as in layout 2; only the place of an object changes. Each sector is a field of its own
    /// around the ship, which flies between them. The next sector opens when the one before it is 60 % processed.
    /// </summary>
    public sealed class V2SectorMap
    {
        /// <summary>First layout version with sectors; runs started earlier stay one field.</summary>
        public const int FirstLayoutVersion = 3;
        public const double UnlockShare = 0.6;
        private const ulong SectorSalt = 0x5EC708A55167UL;

        public static readonly V2SectorDef[] Defs =
        {
            new V2SectorDef { Id = "landing", EasyStart = true, Counts = new[] { 6900, 1900, 2460, 660, 80, 0 } },
            new V2SectorDef { Id = "graveyard", Counts = new[] { 18100, 18700, 3600, 1540, 1060, 0 } },
            new V2SectorDef { Id = "belt", Counts = new[] { 20000, 9400, 10980, 3860, 760, 0 } },
        };

        public static int Count => Defs.Length;

        /// <summary>Sector index per original ID.</summary>
        public readonly byte[] SectorOf;
        /// <summary>Originals per sector.</summary>
        public readonly int[] Size;

        private V2SectorMap(byte[] sectorOf, int[] size)
        {
            SectorOf = sectorOf;
            Size = size;
        }

        /// <summary>Deterministic per seed. The precious components go to the last sector: one early find would skip the early game.</summary>
        public static V2SectorMap Build(V2WorldConfig world, V2DebrisSpec[] specs)
        {
            var sectorOf = new byte[specs.Length];
            var size = new int[Defs.Length];
            var rng = DeterministicRandom.Derive(world.Seed, SectorSalt);
            for (int c = 0; c < 6; c++)
            {
                var ids = new List<int>();
                var precious = new List<int>();
                for (int id = 0; id < specs.Length; id++)
                {
                    if ((int)specs[id].Category == c)
                    {
                        (specs[id].Rare == V2Rare.PreciousComponent ? precious : ids).Add(id);
                    }
                }

                for (int i = ids.Count - 1; i > 0; i--)
                {
                    int j = rng.Range(0, i + 1);
                    (ids[i], ids[j]) = (ids[j], ids[i]);
                }

                ids.AddRange(precious);
                var weights = new long[Defs.Length];
                long sum = 0;
                for (int s = 0; s < weights.Length; s++)
                {
                    weights[s] = Defs[s].Counts[c];
                    sum += weights[s];
                }

                if (ids.Count == 0)
                {
                    continue;
                }

                if (sum == 0)
                {
                    weights[weights.Length - 1] = 1; // a category of old worlds only
                }

                long[] share = V2Units.Apportion(ids.Count, weights, false);
                int k = 0;
                for (int s = 0; s < share.Length; s++)
                {
                    for (long n = 0; n < share[s]; n++)
                    {
                        sectorOf[ids[k++]] = (byte)s;
                        size[s]++;
                    }
                }
            }

            return new V2SectorMap(sectorOf, size);
        }
    }

    /// <summary>Flying the ship to another sector: the one place that keeps drones, containers, field and run in step.</summary>
    public static class V2SectorTravel
    {
        /// <summary>
        /// Where a sensible player flies next, -1 = stay: on to the next sector as soon as it opens; with nothing left to take here
        /// (<paramref name="stuck"/>, or the sector is empty) to the open sector with the most junk left. Simulator and autoplayer.
        /// </summary>
        public static int NextFor(V2Game game, bool stuck)
        {
            if (game.Sectors == null)
            {
                return -1;
            }

            int here = game.CurrentSector, to = -1;
            if (here + 1 < V2SectorMap.Count && game.SectorBurned(here + 1) == 0 && game.IsSectorOpen(here + 1))
            {
                return here + 1;
            }

            if (stuck || game.SectorShare(here) >= 1)
            {
                int most = 0;
                for (int s = 0; s < V2SectorMap.Count; s++)
                {
                    int left = game.Sectors.Size[s] - game.SectorBurned(s);
                    if (s != here && left > most && game.IsSectorOpen(s))
                    {
                        most = left;
                        to = s;
                    }
                }
            }

            return to;
        }

        /// <summary>
        /// False (nothing changes) when the run has no sectors, the sector is closed or the ship is already there. Drones come
        /// along with what they hold and drop their reservations; containers left in the field are brought in with their contents.
        /// </summary>
        public static bool TryGo(V2Game game, V2FieldLayout field, V2DroneFleet fleet, V2ContainerField containers, int sector)
        {
            if (sector == game.CurrentSector || !game.IsSectorOpen(sector))
            {
                return false;
            }

            fleet?.BoardShip();
            if (containers != null)
            {
                foreach (var c in containers.Items)
                {
                    if (c.Mode == V2ContainerMode.Anchored)
                    {
                        containers.Park(c);
                    }
                }
            }

            game.CurrentSector = sector;
            field.SelectSector(sector);
            return true;
        }
    }
}
