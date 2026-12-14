using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>Directional lock magnet: capture cone, sweep at high speed, catch-up pull, cargo reservation, config.</summary>
    public class MagnetLockTests
    {
        private static readonly Float3 Fwd = new Float3(0f, 0f, 1f);

        private static MagnetStats Tier(int tier) => MagnetStats.For(GameBalance.CreatePrototypeDefaults().Tools, tier);

        [Test]
        public void Tiers_WidenTheCone_ButNeverLookBehind()
        {
            float last = 0f;
            for (int t = 1; t <= 3; t++)
            {
                var s = Tier(t);
                Assert.That(s.HalfAngleDegrees, Is.GreaterThanOrEqualTo(45f).And.LessThan(90f), "tier " + t);
                Assert.That(s.HalfAngleDegrees, Is.GreaterThan(last));
                Assert.That(s.HoldRange, Is.GreaterThan(s.CaptureRange), "the hold range is longer than the capture range");
                Assert.That(s.MaxLocked, Is.GreaterThanOrEqualTo(1));
                last = s.HalfAngleDegrees;
            }

            Assert.That(Tier(1).HalfAngleDegrees, Is.EqualTo(45f), "the first magnet already has the wide 90° cone");
        }

        [Test]
        public void Cone_TakesAheadAndAtTheEdge_NotSideOrBehind()
        {
            var s = Tier(1);
            var o = Float3.Zero;
            Assert.That(MagnetMath.InCone(o, Fwd, new Float3(0f, 0f, 6f), s.CaptureRange, s.HalfAngleDegrees), Is.True, "straight ahead");
            Assert.That(MagnetMath.InCone(o, Fwd, new Float3(4f, 0f, 4.4f), s.CaptureRange, s.HalfAngleDegrees), Is.True, "at the edge (42°)");
            Assert.That(MagnetMath.InCone(o, Fwd, new Float3(5f, 0f, 4f), s.CaptureRange, s.HalfAngleDegrees), Is.False, "51° to the side");
            Assert.That(MagnetMath.InCone(o, Fwd, new Float3(3f, 0f, 0f), s.CaptureRange, s.HalfAngleDegrees), Is.False, "beside");
            Assert.That(MagnetMath.InCone(o, Fwd, new Float3(0f, 0f, -3f), s.CaptureRange, s.HalfAngleDegrees), Is.False, "behind");
            Assert.That(MagnetMath.InCone(o, Fwd, new Float3(0f, 0f, s.CaptureRange + 0.5f), s.CaptureRange, s.HalfAngleDegrees), Is.False, "too far");
        }

        [Test]
        public void Sweep_CatchesAPieceFlownPastBetweenTwoFrames()
        {
            var s = Tier(1);
            var piece = new Float3(3f, 0f, 15f);
            var from = Float3.Zero;
            var to = new Float3(0f, 0f, 30f); // a long frame at boost speed
            Assert.That(MagnetMath.InCone(from, Fwd, piece, s.CaptureRange, s.HalfAngleDegrees), Is.False, "not in the cone in the last frame");
            Assert.That(MagnetMath.InCone(to, Fwd, piece, s.CaptureRange, s.HalfAngleDegrees), Is.False, "nor in this one");
            Assert.That(MagnetSweep.SweptInCone(from, Fwd, to, Fwd, piece, s.CaptureRange, s.HalfAngleDegrees), Is.True, "the path went through it");
        }

        [Test]
        public void Sweep_NeverTakesWhatThePlayerDidNotLookAt()
        {
            var s = Tier(3);
            var behind = new Float3(0f, 0f, -5f);
            var side = new Float3(-6f, 0f, 2f);
            Assert.That(MagnetSweep.SweptInCone(Float3.Zero, Fwd, new Float3(0f, 0f, 20f), Fwd, behind, s.CaptureRange, s.HalfAngleDegrees), Is.False);
            Assert.That(MagnetSweep.SweptInCone(Float3.Zero, Fwd, Float3.Zero, Fwd, side, s.CaptureRange, s.HalfAngleDegrees), Is.False);
        }

        [Test]
        public void Sweep_FollowsAFastTurnOfTheCamera()
        {
            var s = Tier(1);
            var piece = new Float3(0f, 0f, 6f); // straight ahead between the two views
            var left = new Float3(-1f, 0f, -0.2f);
            var right = new Float3(1f, 0f, -0.2f);
            Assert.That(MagnetMath.InCone(Float3.Zero, left, piece, s.CaptureRange, s.HalfAngleDegrees), Is.False);
            Assert.That(MagnetMath.InCone(Float3.Zero, right, piece, s.CaptureRange, s.HalfAngleDegrees), Is.False);
            var mid = new Float3(0f, 0f, 1f);
            // a turn left → ahead → right in two frames passes over the piece
            Assert.That(MagnetSweep.SweptInCone(Float3.Zero, left, Float3.Zero, mid, piece, s.CaptureRange, s.HalfAngleDegrees)
                        || MagnetSweep.SweptInCone(Float3.Zero, mid, Float3.Zero, right, piece, s.CaptureRange, s.HalfAngleDegrees), Is.True);
        }

        /// <summary>Simulates a locked piece chasing a player who flies away at constant speed; returns the seconds to collect.</summary>
        private static float Chase(MagnetStats s, Float3 piece, Float3 playerVel, float fps, out float maxDistance)
        {
            var player = Float3.Zero;
            var vel = Float3.Zero;
            float dt = 1f / fps;
            maxDistance = Float3.Distance(piece, player);
            for (float t = 0f; t < 20f; t += dt)
            {
                player = player + playerVel * dt;
                MagnetSweep.PullStep(ref piece, ref vel, player, playerVel, s, dt);
                float d = Float3.Distance(piece, player);
                if (d > maxDistance)
                {
                    maxDistance = d;
                }

                if (d <= s.CollectDistance)
                {
                    return t;
                }
            }

            return float.PositiveInfinity;
        }

        [Test]
        public void Pull_CatchesUpWithABoostingPlayer_FromBehind_WithinTheHoldRange()
        {
            var s = Tier(1);
            float boost = new FlightSettings().MaxSpeed * new FlightSettings().BoostMultiplier * 1.75f; // best jetpack + Shift
            float seconds = Chase(s, new Float3(2f, 0f, -8f), new Float3(0f, 0f, boost), 60f, out float maxD);
            Assert.That(seconds, Is.LessThan(5f), "the piece behind catches up");
            Assert.That(maxD, Is.LessThan(s.HoldRange), "it never falls out of the hold range");
        }

        [Test]
        public void Pull_DoesNotDependOnTheFrameRate()
        {
            var s = Tier(2);
            var start = new Float3(4f, 1f, 9f);
            var vel = new Float3(0f, 0f, 10f);
            float at20 = Chase(s, start, vel, 20f, out _);
            float at60 = Chase(s, start, vel, 60f, out _);
            float at144 = Chase(s, start, vel, 144f, out _);
            Assert.That(at20, Is.EqualTo(at60).Within(at60 * 0.15f + 0.06f));
            Assert.That(at144, Is.EqualTo(at60).Within(at60 * 0.15f + 0.03f));
        }

        [Test]
        public void Pull_NeverOvershootsTheCollectionPoint()
        {
            var s = Tier(3);
            var p = new Float3(0f, 0f, 0.4f);
            var v = new Float3(0f, 0f, -50f);
            MagnetSweep.PullStep(ref p, ref v, Float3.Zero, Float3.Zero, s, 0.1f);
            Assert.That(p.Z, Is.GreaterThanOrEqualTo(-1e-4f));
        }

        [Test]
        public void Lock_ReservesCargoRoom_AndCapturesEachPieceOnce()
        {
            long used = 7, capacity = 10;
            System.Func<long, bool> canFit = units => used + units <= capacity;
            var set = new MagnetLockSet();
            Assert.That(set.TryCapture(1, 2, 4, canFit), Is.True);
            Assert.That(set.TryCapture(1, 2, 4, canFit), Is.False, "no double lock of one piece");
            Assert.That(set.TryCapture(2, 2, 4, canFit), Is.False, "7 + 2 reserved + 2 > 10: no room next to what is already on its way");
            Assert.That(set.TryCapture(3, 1, 4, canFit), Is.True);
            Assert.That(set.ReservedUnits, Is.EqualTo(3));

            used += 2; // piece 1 reached the hold
            Assert.That(set.MarkCollected(1), Is.True);
            Assert.That(set.MarkCollected(1), Is.False, "collected once");
            Assert.That(set.ReservedUnits, Is.EqualTo(1));
            Assert.That(set.Release(3, MagnetReleaseReason.ButtonReleased), Is.True);
            Assert.That(set.ReservedUnits, Is.EqualTo(0));
            Assert.That(set.CapturedTotal, Is.EqualTo(2));
            Assert.That(set.CollectedTotal, Is.EqualTo(1));
        }

        [Test]
        public void Lock_RespectsTheSlotLimit_AndReleaseAllClearsEverything()
        {
            var set = new MagnetLockSet();
            for (int i = 0; i < 10; i++)
            {
                set.TryCapture(i, 1, 4, _ => true);
            }

            Assert.That(set.Count, Is.EqualTo(4));
            set.ReleaseAll(MagnetReleaseReason.Unusable);
            Assert.That(set.Count, Is.EqualTo(0));
            Assert.That(set.ReservedUnits, Is.EqualTo(0));
            Assert.That(set.LastReleaseReason, Is.EqualTo(MagnetReleaseReason.Unusable));
        }

        [Test]
        public void Config_ValidatesAndMigratesFromVersion6()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            Assert.That(b.Validate(), Is.Empty);

            var old = BalanceMigration.M6Defaults();
            Assert.That(old.Tools.Lock, Is.Null);
            var notes = new List<string>();
            var migrated = BalanceMigration.Migrate(old, 6, notes);
            Assert.That(migrated.Tools.Lock, Is.Not.Null);
            Assert.That(migrated.Validate(), Is.Empty);
            Assert.That(notes.Exists(n => n.Contains("Tools.Lock")), Is.True);

            var bad = GameBalance.CreatePrototypeDefaults();
            bad.Tools.Lock.ConeFullAngleByTier = new[] { 360f, 360f, 360f };
            Assert.That(bad.Validate(), Has.Some.Contains("never takes debris behind"));
        }
    }
}
