using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>The opening cutscene as data: every line can be read in its time and none runs across a cut.</summary>
    public class V2IntroScriptTests
    {
        private const float MaxCharactersPerSecond = 17f;

        [Test]
        public void Shots_FollowEachOther_AndEndWithTheScene()
        {
            for (int i = 1; i < V2IntroScript.ShotCount; i++)
            {
                Assert.Greater(V2IntroScript.ShotStarts[i], V2IntroScript.ShotStarts[i - 1]);
                Assert.AreEqual(i, V2IntroScript.ShotAt(V2IntroScript.ShotStarts[i]));
                Assert.AreEqual(i - 1, V2IntroScript.ShotAt(V2IntroScript.ShotStarts[i] - 0.01f));
            }

            Assert.Less(V2IntroScript.WakeAt, V2IntroScript.Duration);
            Assert.AreEqual(0f, V2IntroScript.ShotProgress(0f));
            Assert.AreEqual(1f, V2IntroScript.ShotProgress(V2IntroScript.Duration + 5f));
        }

        [Test]
        public void EveryLine_StaysInsideItsShot_AndIsReadableInBothLanguages()
        {
            foreach (var c in V2IntroScript.Cues)
            {
                Assert.Less(c.Start, c.End, c.Id);
                int shot = V2IntroScript.ShotAt(c.Start);
                Assert.LessOrEqual(c.End, V2IntroScript.ShotEnd(shot), c.Id + " runs across a cut");
                Assert.Less(c.Start, V2IntroScript.WakeAt, c.Id);
                Assert.IsNotEmpty(c.Ru, c.Id);
                Assert.IsNotEmpty(c.En, c.Id);
                Assert.LessOrEqual(c.Ru.Length / (c.End - c.Start), MaxCharactersPerSecond, c.Id + " ru");
                Assert.LessOrEqual(c.En.Length / (c.End - c.Start), MaxCharactersPerSecond, c.Id + " en");
                Assert.AreEqual(c.Style == V2IntroStyle.Speech, c.SpeakerRu != null && c.SpeakerEn != null, c.Id);
            }
        }

        [Test]
        public void LinesAtTheBottomOfTheScreen_NeverOverlap()
        {
            V2IntroCue last = null;
            foreach (var c in V2IntroScript.Cues)
            {
                if (c.Style != V2IntroStyle.Narration && c.Style != V2IntroStyle.Speech)
                {
                    continue;
                }

                Assert.IsTrue(last == null || c.Start >= last.End, c.Id);
                last = c;
            }
        }
    }
}
