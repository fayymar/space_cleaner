using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Gameplay;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// Owner requirement 2 (mix rules): physical sounds vary slightly so repeats do not sound like one sample; interface,
    /// radio and alarms stay exact; tool phases run on the tools bus; letters chime without ducking the music.
    /// </summary>
    public class Owner16AudioTests
    {
        [Test]
        public void PhysicalSounds_VaryWithinFivePercent_AndRarelyRepeat()
        {
            var pitches = new HashSet<float>();
            int repeats = 0;
            float prev = -1f;
            for (int i = 1; i <= 60; i++)
            {
                float p = AudioMix.PitchVariation(SfxKind.Pickup, i);
                Assert.That(p, Is.InRange(0.949f, 1.051f));
                pitches.Add(p);
                repeats += Mathf.Approximately(p, prev) ? 1 : 0;
                prev = p;
            }

            Assert.That(pitches.Count, Is.GreaterThanOrEqualTo(6), "several distinct pitches");
            Assert.That(repeats, Is.LessThanOrEqualTo(6), "the same pitch twice in a row is rare");
        }

        [Test]
        public void Interface_Radio_AndAlarms_AreNeverDetuned()
        {
            foreach (var k in new[] { SfxKind.Click, SfxKind.Purchase, SfxKind.Radio, SfxKind.Warning, SfxKind.StormAlarm, SfxKind.MailChime, SfxKind.PdaOpen })
            {
                for (int i = 1; i < 10; i++)
                {
                    Assert.That(AudioMix.PitchVariation(k, i), Is.EqualTo(1f), k.ToString());
                }
            }
        }

        [Test]
        public void ToolPhases_RunOnTheToolsBus_AndMailNeverDucks()
        {
            Assert.That(AudioMix.BusOf(SfxKind.ToolStart), Is.EqualTo(AudioBus.Tools));
            Assert.That(AudioMix.BusOf(SfxKind.ToolStop), Is.EqualTo(AudioBus.Tools));
            Assert.That(AudioMix.Ducks(SfxKind.MailChime), Is.False);
            Assert.That(AudioMix.StoryArrival(SpaceCleaner.Core.StoryChannel.Letter), Is.EqualTo(SfxKind.MailChime));
            Assert.That(AudioMix.StoryArrival(SpaceCleaner.Core.StoryChannel.Radio), Is.EqualTo(SfxKind.Radio));
            Assert.That(AudioMix.MinRepeatSeconds, Is.InRange(0.01f, 0.08f), "merges only true double-triggers");
        }

        private static class Mathf
        {
            public static bool Approximately(float a, float b) => System.Math.Abs(a - b) < 1e-6f;
        }
    }
}
