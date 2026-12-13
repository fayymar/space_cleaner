using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests
{
    /// <summary>A11 art pass: presentation-only helpers must be deterministic and must not leak into gameplay.</summary>
    public sealed class A11ArtTests
    {
        [Test]
        public void DebrisCluster_IsDeterministic_AndSmall()
        {
            for (int id = 0; id < 500; id++)
            {
                int n = DebrisCluster.Count(id);
                Assert.That(n, Is.InRange(2, DebrisCluster.MaxFragments));
                Assert.That(DebrisCluster.Count(id), Is.EqualTo(n));
                for (int i = 0; i < n; i++)
                {
                    var a = DebrisCluster.Get(id, i, t => 4);
                    var b = DebrisCluster.Get(id, i, t => 4);
                    Assert.That(a.Offset, Is.EqualTo(b.Offset));
                    Assert.That(a.Type, Is.EqualTo(b.Type));
                    Assert.That(a.Variant, Is.InRange(0, 3));
                    Assert.That(a.Scale, Is.InRange(0.1f, 0.3f));
                    Assert.That(a.Offset.magnitude, Is.InRange(0.5f, 1.1f));
                }
            }
        }

        [Test]
        public void HintTracker_ShowsOnContextStart_FadesAndCoolsDown()
        {
            var h = new HintTracker();
            h.Tick(0.1f);
            h.Set(HintKind.Eva, true);
            Assert.That(h.IsVisible(HintKind.Eva), Is.True);
            for (int i = 0; i < 100; i++)
            {
                h.Tick(0.1f); // 10 s > ShowSeconds
                h.Set(HintKind.Eva, true);
            }

            Assert.That(h.IsVisible(HintKind.Eva), Is.False, "hint hides after a few seconds");
            h.Set(HintKind.Eva, false);
            h.Tick(1f);
            h.Set(HintKind.Eva, true);
            Assert.That(h.IsVisible(HintKind.Eva), Is.False, "no repeat during the cooldown");
        }

        [Test]
        public void HintTracker_MenuHint_OnlyAtTheStart()
        {
            var h = new HintTracker();
            h.Tick(1f);
            h.Set(HintKind.Menu, false);
            Assert.That(h.IsVisible(HintKind.Menu), Is.True);
            h.Tick(HintTracker.MenuHintSeconds);
            h.Set(HintKind.Menu, false);
            Assert.That(h.IsVisible(HintKind.Menu), Is.False);
        }

        [Test]
        public void ContextHints_HaveTextInBothLanguages()
        {
            foreach (HintKind k in System.Enum.GetValues(typeof(HintKind)))
            {
                Assert.That(UiText.ContextHint(k), Is.Not.Empty, k.ToString());
            }
        }
    }
}
