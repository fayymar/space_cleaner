using System.IO;
using NUnit.Framework;
using SpaceCleaner.Gameplay;

namespace SpaceCleaner.Tests.EditMode
{
    public sealed class PsoCacheGuardTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "sc_pso_guard_test_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }

        [Test]
        public void NewBuild_RemovesTheOldCache_AndRemembersTheBuild()
        {
            string cache = Path.Combine(_dir, PsoCacheGuard.CacheFileName);
            File.WriteAllText(cache, "stale");
            string remembered = null;
            Assert.IsTrue(PsoCacheGuard.Check(cache, "0.4.0|new", "0.4.0|old", id => remembered = id));
            Assert.IsFalse(File.Exists(cache));
            Assert.AreEqual("0.4.0|new", remembered);
        }

        [Test]
        public void SameBuild_KeepsTheCache()
        {
            string cache = Path.Combine(_dir, PsoCacheGuard.CacheFileName);
            File.WriteAllText(cache, "warm");
            bool called = false;
            Assert.IsFalse(PsoCacheGuard.Check(cache, "0.4.0|a", "0.4.0|a", _ => called = true));
            Assert.IsTrue(File.Exists(cache));
            Assert.IsFalse(called);
        }

        [Test]
        public void NewBuild_WithoutCache_OnlyRemembers()
        {
            string cache = Path.Combine(_dir, PsoCacheGuard.CacheFileName);
            string remembered = null;
            Assert.IsFalse(PsoCacheGuard.Check(cache, "b", string.Empty, id => remembered = id));
            Assert.AreEqual("b", remembered);
        }
    }
}
