using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M14.1 Orbital Compass: sector-frame azimuth, heading wrap, above / below, merging, priorities, edge pointers.</summary>
    public sealed class CompassTests
    {
        private static NavTarget T(NavTargetKind k, float x, float y, float z, string label = null, long key = 0)
            => new NavTarget { Kind = k, Position = new Float3(x, y, z), Label = label, Key = key, Remaining = -1 };

        [Test]
        public void Azimuth_IsMeasuredFromSectorPlusZ_Clockwise()
        {
            Assert.That(CompassMath.Azimuth(Float3.Zero, new Float3(0, 0, 10)), Is.EqualTo(0f).Within(1e-3f));
            Assert.That(CompassMath.Azimuth(Float3.Zero, new Float3(10, 0, 0)), Is.EqualTo(90f).Within(1e-3f));
            Assert.That(CompassMath.Azimuth(Float3.Zero, new Float3(0, 0, -10)), Is.EqualTo(180f).Within(1e-3f));
            Assert.That(CompassMath.Azimuth(Float3.Zero, new Float3(-10, 0, 0)), Is.EqualTo(270f).Within(1e-3f));
            Assert.That(CompassMath.Azimuth(Float3.Zero, new Float3(0, 50, 0)), Is.EqualTo(0f), "straight above: defined, no NaN");
        }

        [Test]
        public void Relative_WrapsAroundNorth_WithoutJumps()
        {
            Assert.That(CompassMath.Relative(350f, 10f), Is.EqualTo(20f).Within(1e-3f));
            Assert.That(CompassMath.Relative(10f, 350f), Is.EqualTo(-20f).Within(1e-3f));
            Assert.That(CompassMath.Relative(-725f, 0f), Is.EqualTo(5f).Within(1e-3f), "any yaw, however many turns");
            Assert.That(CompassMath.HeadingText(359.7f), Is.EqualTo("000°"));
            Assert.That(CompassMath.HeadingText(-45f), Is.EqualTo("315°"));
        }

        [Test]
        public void AboveAndBelow_AreSignedElevations()
        {
            Assert.That(CompassMath.Elevation(Float3.Zero, new Float3(0, 10, 10)), Is.EqualTo(45f).Within(1e-3f));
            Assert.That(CompassMath.Elevation(Float3.Zero, new Float3(0, -30, 10)), Is.LessThan(-CompassMath.VerticalThreshold));
            Assert.That(CompassMath.Elevation(Float3.Zero, new Float3(0, 0, 0.0001f)), Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void Placement_PinsImportantTargetsToTheEdge_DropsMinorOnes()
        {
            var list = new List<CompassPlacement>();
            var targets = new[]
            {
                T(NavTargetKind.Capsule, 0, 0, -100, "Capsule"),   // behind
                T(NavTargetKind.Cluster, 0, 0, -60),               // behind, minor
                T(NavTargetKind.Cluster, 20, 0, 100),               // ahead
            };
            CompassMath.Place(Float3.Zero, 0f, targets, 70f, 500f, 0.03f, 0.2f, 16, list);
            Assert.That(list.Select(p => p.Target.Kind), Is.EquivalentTo(new[] { NavTargetKind.Capsule, NavTargetKind.Cluster }));
            var cap = list.First(p => p.Target.Kind == NavTargetKind.Capsule);
            Assert.That(cap.Pinned, Is.True);
            Assert.That(System.Math.Abs(cap.X), Is.EqualTo(1f));
            Assert.That(list[0].Target.Kind, Is.EqualTo(NavTargetKind.Capsule), "the capsule always comes first");
        }

        [Test]
        public void Placement_MergesCrowdedMarkers_AndNeverOverlapsLabels()
        {
            var list = new List<CompassPlacement>();
            var targets = new List<NavTarget>();
            for (int i = 0; i < 30; i++)
            {
                targets.Add(T(NavTargetKind.Cluster, 0.2f * i, 0, 200, key: i)); // thirty clusters in almost one direction
            }

            targets.Add(T(NavTargetKind.Component, 1, 0, 200, "Gyro"));
            targets.Add(T(NavTargetKind.Capsule, 2, 0, 200, "Capsule"));
            CompassMath.Place(Float3.Zero, 0f, targets, 70f, 1000f, 0.03f, 0.25f, 12, list);
            Assert.That(list.Count, Is.LessThanOrEqualTo(12));
            Assert.That(list[0].Target.Kind, Is.EqualTo(NavTargetKind.Capsule));
            Assert.That(list[0].Merged, Is.GreaterThan(0), "the crowd collapses behind the capsule (+N)");
            var labelled = list.Where(p => p.ShowLabel).ToList();
            for (int i = 0; i < labelled.Count; i++)
            {
                for (int j = i + 1; j < labelled.Count; j++)
                {
                    Assert.That(System.Math.Abs(labelled[i].X - labelled[j].X), Is.GreaterThanOrEqualTo(0.25f));
                }
            }
        }

        [Test]
        public void Placement_RespectsTheRange_ButAlwaysShowsTheCapsule()
        {
            var list = new List<CompassPlacement>();
            var targets = new[] { T(NavTargetKind.Capsule, 0, 0, 5000, "Capsule"), T(NavTargetKind.Wreck, 0, 0, 900) };
            CompassMath.Place(Float3.Zero, 0f, targets, 70f, 400f, 0.03f, 0.2f, 16, list);
            Assert.That(list.Select(p => p.Target.Kind), Is.EqualTo(new[] { NavTargetKind.Capsule }));
            Assert.That(CompassMath.Distance(5000f, "m", "km"), Is.EqualTo("5.0 km"));
            Assert.That(CompassMath.Distance(85.4f, "m", "km"), Is.EqualTo("85 m"));
        }
    }
}
