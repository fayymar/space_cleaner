using System;

namespace SpaceCleaner.Core.V2
{
    public enum V2SlowdownCause
    {
        None = 0,
        SmallBackpack,
        LongRoad,
        LowPower,
        FewDrones,
        LowOxygen,
    }

    /// <summary>The strongest brake of the last minutes and the purchase that eases it.</summary>
    public struct V2SlowdownAdvice
    {
        public V2SlowdownCause Cause;
        /// <summary>How much of the last five minutes it cost, seconds (already weighted by the player's share of the cleaning).</summary>
        public double LostSeconds;
        /// <summary>Trips to unload or refill in the window.</summary>
        public int Trips;
        public string ItemId;
        /// <summary>The level to buy (1-based).</summary>
        public int Level;
        public long PriceCents;
    }

    /// <summary>What the meter sees each frame.</summary>
    public struct V2SlowdownSample
    {
        /// <summary>Inside the ship (oxygen refills).</summary>
        public bool InAir;
        /// <summary>Everything the player carries (backpack and towed container).</summary>
        public int Carried;
        /// <summary>Room for more.</summary>
        public int Room;
        public double OxygenFraction;
        /// <summary>Running totals of originals by the player and by drones.</summary>
        public long Manual, Automated;
        /// <summary>The player has drones and they wait for charge: more drones would not help.</summary>
        public bool DronesWaiting;
    }

    /// <summary>
    /// Measures the last five minutes of play and names what slows the cleaning most. Trips are measured, not guessed: from the
    /// last object picked up, through unloading or refilling, to the first object of the next trip. A trip belongs to the
    /// backpack when it began with no room left, to the oxygen when the player came in low on it, and to nobody otherwise (a
    /// visit to the shop is not a brake). Full-load trips count as a long road when one takes longer than
    /// <see cref="LongTripSeconds"/> on average. Time in the ship is never counted. Advice only: nothing in the game reads it.
    /// </summary>
    public sealed class V2SlowdownMeter
    {
        public const double WindowSeconds = 300;
        public const double BucketSeconds = 5;
        /// <summary>No advice before this much play is measured, or when less than this is lost.</summary>
        public const double MinObservedSeconds = 120, MinLostSeconds = 40;
        public const double LongTripSeconds = 45;
        /// <summary>Time one refused object costs (flying to it, trying, looking for another): an assumption, not a measurement.</summary>
        public const double RefusalSeconds = 8;
        /// <summary>Refusals closer together than this are the same attempt.</summary>
        public const double RefusalGapSeconds = 3;
        public const double LowOxygen = 0.4;
        private const int Buckets = (int)(WindowSeconds / BucketSeconds);

        private struct Bucket
        {
            public double Seconds, FullTrip, OxygenTrip, Refused, DronesWaiting;
            public int FullTrips, OxygenTrips;
            public long Manual, Automated;
        }

        private readonly Bucket[] _ring = new Bucket[Buckets];
        private int _at;
        private double _inBucket, _now, _lastRefusal = -99;
        private bool _started;
        private long _manual, _automated;

        // the trip in progress
        private int _carried;
        private double _sincePickup;
        private bool _wasFull, _wasInAir = true;
        private V2SlowdownCause _trip; // cause of the way out after an unload or a refill, until the next pickup

        public void Reset()
        {
            Array.Clear(_ring, 0, _ring.Length);
            _at = 0;
            _inBucket = _now = _sincePickup = 0;
            _lastRefusal = -99;
            _started = false;
            _wasFull = false;
            _wasInAir = true;
            _trip = V2SlowdownCause.None;
        }

        /// <summary>An object was refused because no tool the player owns is strong enough for it.</summary>
        public void Refused()
        {
            if (_now - _lastRefusal >= RefusalGapSeconds)
            {
                _ring[_at].Refused += RefusalSeconds;
            }

            _lastRefusal = _now;
        }

        public void Tick(double dt, in V2SlowdownSample s)
        {
            if (dt <= 0)
            {
                return;
            }

            if (!_started)
            {
                _started = true;
                _manual = s.Manual;
                _automated = s.Automated;
                _carried = s.Carried;
                _wasInAir = s.InAir;
            }

            _now += dt;
            _inBucket += dt;
            while (_inBucket >= BucketSeconds)
            {
                _inBucket -= BucketSeconds;
                _at = (_at + 1) % Buckets;
                _ring[_at] = default;
            }

            ref var b = ref _ring[_at];
            b.Seconds += dt;
            b.DronesWaiting += s.DronesWaiting ? dt : 0;
            b.Manual += Math.Max(0, s.Manual - _manual);
            b.Automated += Math.Max(0, s.Automated - _automated);
            _manual = s.Manual;
            _automated = s.Automated;

            if (!s.InAir)
            {
                _sincePickup += dt;
                if (_trip != V2SlowdownCause.None)
                {
                    Add(ref b, _trip, dt); // on the way out again
                }
            }

            if (s.Carried > _carried)
            {
                _sincePickup = 0; // working
                _trip = V2SlowdownCause.None;
                _wasFull = false;
            }

            _wasFull |= s.Room <= 0;
            bool unloaded = s.Carried < _carried;
            bool cameLow = s.InAir && !_wasInAir && s.OxygenFraction < LowOxygen;
            if ((unloaded && _wasFull) || cameLow)
            {
                var cause = _wasFull ? V2SlowdownCause.SmallBackpack : V2SlowdownCause.LowOxygen;
                if (_trip == V2SlowdownCause.None)
                {
                    Add(ref b, cause, Math.Min(_sincePickup, WindowSeconds)); // the way here
                    if (cause == V2SlowdownCause.SmallBackpack)
                    {
                        b.FullTrips++;
                    }
                    else
                    {
                        b.OxygenTrips++;
                    }
                }

                _trip = cause;
                _wasFull = false;
                _sincePickup = 0;
            }

            _carried = s.Carried;
            _wasInAir = s.InAir;
        }

        private static void Add(ref Bucket b, V2SlowdownCause cause, double seconds)
        {
            if (cause == V2SlowdownCause.SmallBackpack)
            {
                b.FullTrip += seconds;
            }
            else
            {
                b.OxygenTrip += seconds;
            }
        }

        /// <summary>The strongest measured brake with a purchase that eases it, or <see cref="V2SlowdownCause.None"/>.</summary>
        public V2SlowdownAdvice Evaluate(V2ShopCatalog catalog, V2ShopState shop)
        {
            Bucket t = default;
            foreach (var b in _ring)
            {
                t.Seconds += b.Seconds;
                t.FullTrip += b.FullTrip;
                t.OxygenTrip += b.OxygenTrip;
                t.Refused += b.Refused;
                t.DronesWaiting += b.DronesWaiting;
                t.FullTrips += b.FullTrips;
                t.OxygenTrips += b.OxygenTrips;
                t.Manual += b.Manual;
                t.Automated += b.Automated;
            }

            var best = default(V2SlowdownAdvice);
            if (t.Seconds < MinObservedSeconds)
            {
                return best;
            }

            // the player's own delays matter as much as the player's share of the cleaning
            long all = t.Manual + t.Automated;
            double mine = all > 0 ? (double)t.Manual / all : 1;
            bool longRoad = t.FullTrips > 0 && t.FullTrip / t.FullTrips >= LongTripSeconds;
            if (longRoad)
            {
                // a towed container takes many loads at once; with one in tow only the thrust shortens the way
                string road = shop.LevelOf("container_count") == 0 ? "container_count" : "jetpack";
                Offer(ref best, catalog, shop, V2SlowdownCause.LongRoad, t.FullTrip * mine, t.FullTrips, road, "jetpack", "container_capacity");
            }
            else
            {
                Offer(ref best, catalog, shop, V2SlowdownCause.SmallBackpack, t.FullTrip * mine, t.FullTrips, "backpack", "container_count", "container_capacity");
            }

            Offer(ref best, catalog, shop, V2SlowdownCause.LowOxygen, t.OxygenTrip * mine, t.OxygenTrips, "oxygen");
            Offer(ref best, catalog, shop, V2SlowdownCause.LowPower, t.Refused * mine, 0, PowerItem(shop));

            // drones: what the next step of the fleet would have added, as seconds of the window at the measured pace
            int level = shop.LevelOf("collector_count");
            var line = catalog.Find("collector_count");
            if (line != null && level > 0 && level < line.MaxLevel && t.Automated > 0)
            {
                double now = line.Effects[level - 1][0].Value, next = line.Effects[level][0].Value;
                double extra = t.Automated / now * (next - now);
                Offer(ref best, catalog, shop, V2SlowdownCause.FewDrones, (t.Seconds - t.DronesWaiting) * extra / (all + extra), 0, "collector_count");
            }

            return best;
        }

        /// <summary>The purchase that lets the player take bigger objects: the power line of an owned tool, else the next tool.</summary>
        private static string PowerItem(V2ShopState shop)
        {
            if (shop.LevelOf("gravity") == 0)
            {
                return "gravity";
            }

            if (shop.LevelOf("gravity_power") == 0)
            {
                return "gravity_power";
            }

            return shop.LevelOf("graviton") > 0 ? "graviton_power" : "graviton";
        }

        private static void Offer(ref V2SlowdownAdvice best, V2ShopCatalog catalog, V2ShopState shop, V2SlowdownCause cause, double lost, int trips, params string[] items)
        {
            if (lost < MinLostSeconds || lost <= best.LostSeconds)
            {
                return;
            }

            foreach (string id in items)
            {
                var item = catalog.Find(id);
                long price = item == null || !catalog.PrerequisiteMet(item, shop) ? -1 : catalog.NextPriceCents(item, shop);
                if (price < 0)
                {
                    continue; // bought out or not open yet: the next remedy
                }

                best = new V2SlowdownAdvice { Cause = cause, LostSeconds = lost, Trips = trips, ItemId = id, Level = shop.LevelOf(id) + 1, PriceCents = price };
                return;
            }
        }
    }
}
