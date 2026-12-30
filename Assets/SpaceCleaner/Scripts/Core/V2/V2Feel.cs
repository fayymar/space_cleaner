using System;

namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// Pickup feedback rules (presentation only, no economy): a run of pickups raises the tone a little and resets after a pause;
    /// a stream of pickups is merged into one number and at most a few sounds a second; "backpack full" is signalled once.
    /// Pure so that the rules are tested without Unity.
    /// </summary>
    public sealed class V2PickupFeel
    {
        /// <summary>Seconds without a pickup after which the tone falls back to its base.</summary>
        public const double SeriesResetSeconds = 1.0;
        /// <summary>The tone grows by half a semitone per sound, up to seven semitones.</summary>
        public const double SemitonesPerStep = 0.5;
        public const int MaxSteps = 14;
        /// <summary>Never more pickup sounds than one per this many seconds, however many objects arrive.</summary>
        public const double SoundGapSeconds = 0.09;
        /// <summary>Pickups closer together than this belong to the same "+N".</summary>
        public const double MergeSeconds = 0.45;
        public const double LabelSeconds = 0.8;

        private double _now, _lastPickup = -99, _lastSound = -99;
        private int _step;
        private bool _fullSignalled;

        /// <summary>Objects in the number on screen (+N).</summary>
        public int LabelCount { get; private set; }

        /// <summary>Seconds since the number last grew.</summary>
        public double LabelAge => _now - _lastPickup;

        public bool LabelVisible => LabelCount > 0 && LabelAge < LabelSeconds;

        /// <summary>Counts up with every new number (the view restarts its small rise).</summary>
        public int LabelSerial { get; private set; }

        public void Tick(double dt) => _now += Math.Max(0, dt);

        /// <summary>Objects arrived. Returns true when a sound should play now, with its pitch factor.</summary>
        public bool Pickup(int count, out double pitch)
        {
            pitch = 1;
            if (count <= 0)
            {
                return false;
            }

            double gap = _now - _lastPickup;
            if (gap >= SeriesResetSeconds)
            {
                _step = 0;
            }

            if (gap >= MergeSeconds || LabelCount == 0)
            {
                LabelCount = 0;
                LabelSerial++;
            }

            LabelCount += count;
            _lastPickup = _now;
            if (_now - _lastSound < SoundGapSeconds)
            {
                return false;
            }

            _lastSound = _now;
            pitch = Math.Pow(2, _step * SemitonesPerStep / 12.0);
            _step = Math.Min(MaxSteps, _step + 1);
            return true;
        }

        /// <summary>True exactly once each time the room for new objects runs out; armed again when there is room.</summary>
        public bool BecameFull(int room)
        {
            if (room > 0)
            {
                _fullSignalled = false;
                return false;
            }

            if (_fullSignalled)
            {
                return false;
            }

            _fullSignalled = true;
            return true;
        }

        /// <summary>
        /// Way of a pulled object from its place (0) to the hand (1): slow start and a slight extra acceleration near the hand.
        /// The flight time is unchanged, so the tools collect exactly as fast as before.
        /// </summary>
        public static double PullCurve(double k)
        {
            k = Math.Min(1, Math.Max(0, k));
            return k * k * (0.7 + 0.3 * k * k);
        }

        /// <summary>
        /// When an object inside the phase net's dome goes out: a wave from the centre to the edge. Returns 1 (there) … 0 (gone)
        /// for the flight progress <paramref name="k"/> and the distance from the centre as a share of the radius.
        /// </summary>
        public static double PhaseWave(double k, double distanceShare)
        {
            double start = 0.25 + 0.5 * Math.Min(1, Math.Max(0, distanceShare));
            return 1 - Math.Min(1, Math.Max(0, (k - start) / 0.2));
        }
    }
}
