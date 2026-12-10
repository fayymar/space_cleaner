using System;
using System.Globalization;
using System.IO;
using System.Threading;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    public class SaveTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "space_cleaner_tests_" + Guid.NewGuid().ToString("N"));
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

        private static GameSession PlayedSession()
        {
            var s = GameSession.CreateNew(TestBalances.PrototypeOneUnit());
            for (int id = 0; id < 10; id++)
            {
                s.TryCollect(id);
            }

            s.RecycleCarried();
            for (int id = 20; id < 30; id++)
            {
                s.TryCollect(id);
            }

            s.RecycleCarried();
            s.TryPurchaseUpgrade("capacity_1");
            s.TryCollect(100);
            s.TryCollect(150);
            s.Tick(33.25, insideCapsule: false);
            return s;
        }

        [Test]
        public void Roundtrip_RestoresEverything()
        {
            var s = PlayedSession();
            var pose = new PlayerPose(new Float3(1.5f, -2.25f, 30.125f), 271.5f, -12.75f);
            string text = SaveSerializer.Serialize(s.CreateSaveData(pose, "0.1.0"));

            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var restored = GameSession.TryRestore(TestBalances.PrototypeOneUnit(), data, out error);
            Assert.That(restored, Is.Not.Null, error);

            Assert.That(restored.Wallet.Credits, Is.EqualTo(s.Wallet.Credits));
            Assert.That(restored.Wallet.Fuel, Is.EqualTo(s.Wallet.Fuel));
            Assert.That(restored.Upgrades.IsOwned("capacity_1"), Is.True);
            Assert.That(restored.Inventory.CapacityUnits, Is.EqualTo(20));
            Assert.That(restored.Inventory.Items, Is.EqualTo(new[] { 100, 150 }));
            Assert.That(restored.Ledger.RecycledUnits, Is.EqualTo(20));
            Assert.That(restored.Ledger.GetLocation(5), Is.EqualTo(DebrisLocation.Recycled));
            Assert.That(restored.Ledger.GetLocation(25), Is.EqualTo(DebrisLocation.Recycled));
            Assert.That(restored.Ledger.GetLocation(15), Is.EqualTo(DebrisLocation.World));
            Assert.That(restored.Oxygen.Current, Is.EqualTo(s.Oxygen.Current));
            Assert.That(restored.PlayTimeSeconds, Is.EqualTo(s.PlayTimeSeconds));
            Assert.That(data.PlayerPosition, Is.EqualTo(pose.Position));
            Assert.That(data.PlayerYaw, Is.EqualTo(pose.Yaw));
            Assert.That(data.PlayerPitch, Is.EqualTo(pose.Pitch));
            Assert.That(data.GameVersion, Is.EqualTo("0.1.0"));
            Assert.That(restored.CheckInvariants(out string problem), Is.True, problem);
        }

        [Test]
        public void RecycledDebris_IsStoredAsCompactRanges_AndNotRegenerated()
        {
            var s = PlayedSession();
            var data = s.CreateSaveData(default, "test");
            Assert.That(data.RecycledRanges, Is.EqualTo(new[] { new IdRange(0, 9), new IdRange(20, 29) }));

            var restored = GameSession.TryRestore(TestBalances.PrototypeOneUnit(), data, out _);
            Assert.That(restored.TryCollect(3), Is.EqualTo(CollectOutcome.NotInWorld), "Cleaned debris must not reappear after loading.");
            Assert.That(restored.Ledger.WorldUnits, Is.EqualTo(300 - 20 - 2));
        }

        [Test]
        public void Serializer_IsCultureInvariant()
        {
            var s = PlayedSession();
            var pose = new PlayerPose(new Float3(1.5f, 2.5f, 3.5f), 10.5f, 0.25f);
            var original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("ru-RU"); // decimal comma
                string text = SaveSerializer.Serialize(s.CreateSaveData(pose, "x"));
                Assert.That(text, Does.Contain("player=1.5;2.5;3.5;10.5;0.25"));
                Thread.CurrentThread.CurrentCulture = new CultureInfo("en-US");
                Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
                Assert.That(data.PlayerPosition, Is.EqualTo(pose.Position));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Test]
        public void DamagedText_IsDetectedByChecksum()
        {
            string text = SaveSerializer.Serialize(PlayedSession().CreateSaveData(default, "x"));
            string tampered = text.Replace("credits=", "credits=9");
            Assert.That(SaveSerializer.TryDeserialize(tampered, out _, out string error), Is.False);
            Assert.That(error, Does.Contain("Checksum"));
            Assert.That(SaveSerializer.TryDeserialize(text.Substring(0, text.Length / 2), out _, out _), Is.False);
            Assert.That(SaveSerializer.TryDeserialize(string.Empty, out _, out _), Is.False);
        }

        [Test]
        public void NewerSchema_IsRejected()
        {
            var data = PlayedSession().CreateSaveData(default, "x");
            data.SchemaVersion = SaveData.CurrentSchemaVersion + 1;
            string text = SaveSerializer.Serialize(data);
            Assert.That(SaveSerializer.TryDeserialize(text, out _, out string error), Is.False);
            Assert.That(error, Does.Contain("newer"));
        }

        [Test]
        public void InconsistentSaves_AreRejected()
        {
            var b = TestBalances.PrototypeOneUnit();
            var good = PlayedSession().CreateSaveData(default, "x");

            var wrongSeed = SaveSerializerRoundtrip(good);
            wrongSeed.WorldSeed++;
            Assert.That(GameSession.TryRestore(b, wrongSeed, out _), Is.Null);

            var overlap = SaveSerializerRoundtrip(good);
            overlap.CarriedIds.Add(5); // 5 is already recycled
            Assert.That(GameSession.TryRestore(b, overlap, out _), Is.Null);

            var outOfRange = SaveSerializerRoundtrip(good);
            outOfRange.RecycledRanges.Add(new IdRange(290, 300));
            Assert.That(GameSession.TryRestore(b, outOfRange, out _), Is.Null);

            var negative = SaveSerializerRoundtrip(good);
            negative.Credits = -1;
            Assert.That(GameSession.TryRestore(b, negative, out _), Is.Null);

            var nan = SaveSerializerRoundtrip(good);
            nan.OxygenSeconds = double.NaN;
            Assert.That(GameSession.TryRestore(b, nan, out _), Is.Null);
        }

        [Test]
        public void FileStore_WritesAtomically_AndFallsBackToBackup()
        {
            var store = new SaveFileStore(Path.Combine(_dir, "slot0.sav"));
            Assert.That(store.TryLoad(out _, out _), Is.EqualTo(SaveLoadSource.None));

            var first = PlayedSession().CreateSaveData(default, "first");
            store.Save(first);
            Assert.That(File.Exists(store.TempPath), Is.False, "Temp file must not be left behind.");

            var second = PlayedSession().CreateSaveData(default, "second");
            second.Credits = 777;
            store.Save(second);
            Assert.That(File.Exists(store.BackupPath), Is.True, "Previous save becomes the backup.");

            Assert.That(store.TryLoad(out var loaded, out _), Is.EqualTo(SaveLoadSource.Main));
            Assert.That(loaded.Credits, Is.EqualTo(777));

            // Simulate a crash that corrupted the main file.
            File.WriteAllText(store.MainPath, "garbage");
            Assert.That(store.TryLoad(out loaded, out string error), Is.EqualTo(SaveLoadSource.Backup), error);
            Assert.That(loaded.GameVersion, Is.EqualTo("first"));

            // Saving over a corrupt main file must not destroy the good backup.
            store.Save(second);
            File.WriteAllText(store.MainPath, "garbage again");
            Assert.That(store.TryLoad(out loaded, out _), Is.EqualTo(SaveLoadSource.Backup));
            Assert.That(loaded.GameVersion, Is.EqualTo("first"));

            File.WriteAllText(store.BackupPath, "also garbage");
            Assert.That(store.TryLoad(out loaded, out _), Is.EqualTo(SaveLoadSource.Corrupt));
            Assert.That(loaded, Is.Null);

            store.DeleteAll();
            Assert.That(store.HasAnySave, Is.False);
        }

        [Test]
        public void IdRangeCodec_EncodesAndValidates()
        {
            var ranges = IdRangeCodec.Encode(new[] { 9, 0, 1, 2, 3, 7, 10 });
            Assert.That(ranges, Is.EqualTo(new[] { new IdRange(0, 3), new IdRange(7, 7), new IdRange(9, 10) }));
            Assert.That(IdRangeCodec.TryDecode(ranges, 11, out var ids), Is.True);
            Assert.That(ids, Is.EqualTo(new[] { 0, 1, 2, 3, 7, 9, 10 }));
            Assert.That(IdRangeCodec.TryDecode(new[] { new IdRange(3, 1) }, 11, out _), Is.False);
            Assert.That(IdRangeCodec.TryDecode(new[] { new IdRange(0, 2), new IdRange(2, 4) }, 11, out _), Is.False);
            Assert.That(IdRangeCodec.TryDecode(new[] { new IdRange(-1, 0) }, 11, out _), Is.False);
        }

        private static SaveData SaveSerializerRoundtrip(SaveData data)
        {
            Assert.That(SaveSerializer.TryDeserialize(SaveSerializer.Serialize(data), out var copy, out string error), Is.True, error);
            return copy;
        }
    }
}
