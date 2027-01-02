using System;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests
{
    /// <summary>From inside the ship the junk field is drawn only where it shows through the airlock.</summary>
    public sealed class V2DoorwaySightTests
    {
        private static V2DoorwaySight From(float x, float y, float z) => new V2DoorwaySight(x, y, z, 3.5f, 5f, 9f, 1.5f, 3f, 8f);

        private static bool Box(V2DoorwaySight s, float x, float y, float z, float half) =>
            s.MayShow(x - half, y - half, z - half, x + half, y + half, z + half);

        [Test]
        public void OutsideAndAtTheOpening_NothingIsLimited()
        {
            foreach (var s in new[] { default, From(0f, 1.7f, -30f), From(0f, 1.7f, -7.8f), From(20f, 1.7f, 4f), From(0f, 8f, 4f), From(2.5f, 1.7f, -4f) })
            {
                Assert.IsFalse(s.Limited);
                Assert.IsTrue(Box(s, 300f, 0f, 300f, 20f));
            }
        }

        [Test]
        public void FromTheHall_OnlyTheFieldBeyondTheAirlockShows()
        {
            var s = From(0f, 1.7f, 6f);
            Assert.IsTrue(s.Limited);
            Assert.IsTrue(Box(s, 0f, 0f, -200f, 20f), "straight through the airlock");
            Assert.IsFalse(Box(s, 150f, 0f, -200f, 20f), "behind the wall beside the airlock");
            Assert.IsFalse(Box(s, 0f, 120f, -200f, 20f), "above the airlock");
            Assert.IsFalse(Box(s, 0f, 0f, 200f, 20f), "behind the console wall");
        }

        [Test]
        public void EveryBoxARayReachesThroughTheOpening_IsKept()
        {
            var rnd = new Random(7);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            for (int i = 0; i < 200000; i++)
            {
                bool hall = (i & 1) == 0;
                float cx = hall ? R(-3.4f, 3.4f) : R(-1.4f, 1.4f), cy = hall ? R(0.1f, 4.9f) : R(0.1f, 2.9f), cz = hall ? R(0f, 8.9f) : R(-7.4f, 0f);
                var s = From(cx, cy, cz);
                Assert.IsTrue(s.Limited);
                float ox = R(-1.5f, 1.5f), oy = R(0f, 3f), k = R(1f, 40f); // a point of the opening, and the ray beyond it
                float px = cx + (ox - cx) * k, py = cy + (oy - cy) * k, pz = cz + (-8f - cz) * k;
                float ax = R(0f, 40f), ay = R(0f, 40f), az = R(0f, 40f), bx = R(0.01f, 40f), by = R(0.01f, 40f), bz = R(0.01f, 40f);
                Assert.IsTrue(s.MayShow(px - ax, py - ay, pz - az - 0.01f, px + bx, py + by, pz + bz), "camera " + cx + " " + cy + " " + cz);
            }
        }
    }
}
