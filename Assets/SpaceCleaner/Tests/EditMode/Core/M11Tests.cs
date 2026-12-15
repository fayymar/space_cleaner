using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// M11 (stabilisation): saves the game could not use are never destroyed, a broken player pose does not
    /// reject a whole save, and malformed files never throw.
    /// </summary>
    public class SaveSafetyTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "space_cleaner_m11_" + Guid.NewGuid().ToString("N"));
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

        private static SaveData SaveWithCredits(long credits, string version = "t")
        {
            var data = GameSession.CreateNew(TestBalances.Tiny()).CreateSaveData(default, version);
            data.Credits = credits;
            return data;
        }

        [Test]
        public void UnusableSave_IsSetAside_AndNewGameSavesNeverTouchIt()
        {
            // The scenario that lost progress before M11: the save does not fit the world, a new game starts and
            // saves twice (quit + OnApplicationQuit, or autosaves): main -> .bak -> gone.
            var store = new SaveFileStore(Path.Combine(_dir, "slot0.sav"));
            store.Save(SaveWithCredits(111, "older"));
            store.Save(SaveWithCredits(12345, "newest"));

            string kept = store.SetAside(new DateTime(2026, 12, 11, 10, 20, 30, DateTimeKind.Utc));
            Assert.That(kept, Does.EndWith(".unloaded-20261211-102030"));
            Assert.That(store.HasAnySave, Is.False, "Nothing is left under the names the game writes.");

            store.Save(SaveWithCredits(0, "new game 1"));
            store.Save(SaveWithCredits(0, "new game 2"));
            store.Save(SaveWithCredits(0, "new game 3"));

            var old = new SaveFileStore(kept);
            Assert.That(old.TryLoad(out var data, out string error), Is.EqualTo(SaveLoadSource.Main), error);
            Assert.That(data.Credits, Is.EqualTo(12345), "The player's real save survives any number of new-game saves.");
            Assert.That(old.TryLoadBackup(out var olderData, out error), Is.True, error);
            Assert.That(olderData.Credits, Is.EqualTo(111), "Its backup is kept too.");
        }

        [Test]
        public void SetAside_TwiceInOneSecond_KeepsBoth()
        {
            var store = new SaveFileStore(Path.Combine(_dir, "slot0.sav"));
            var now = new DateTime(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc);
            store.Save(SaveWithCredits(1));
            string first = store.SetAside(now);
            store.Save(SaveWithCredits(2));
            string second = store.SetAside(now);
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(File.Exists(first) && File.Exists(second), Is.True);
            Assert.That(store.SetAside(now), Is.Null, "Nothing to keep.");
        }

        [Test]
        public void DamagedMain_IsKeptAsDamaged_NotDeleted()
        {
            var store = new SaveFileStore(Path.Combine(_dir, "slot0.sav"));
            store.Save(SaveWithCredits(5));
            File.WriteAllText(store.MainPath, "garbage that someone may want to look at");
            store.Save(SaveWithCredits(6));
            Assert.That(File.ReadAllText(store.MainPath + ".damaged"), Does.Contain("garbage"));
            Assert.That(store.TryLoad(out var data, out _), Is.EqualTo(SaveLoadSource.Main));
            Assert.That(data.Credits, Is.EqualTo(6));
        }

        [Test]
        public void TryLoadBackup_ReadsOnlyTheBackup()
        {
            var store = new SaveFileStore(Path.Combine(_dir, "slot0.sav"));
            Assert.That(store.TryLoadBackup(out _, out _), Is.False);
            store.Save(SaveWithCredits(7));
            store.Save(SaveWithCredits(8));
            Assert.That(store.TryLoadBackup(out var data, out _), Is.True);
            Assert.That(data.Credits, Is.EqualTo(7));
        }

        [TestCase("1,,2")]
        [TestCase(",")]
        [TestCase("-")]
        public void MalformedRangeList_IsRejected_WithoutThrowing(string ranges)
        {
            var data = GameSession.CreateNew(TestBalances.Tiny()).CreateSaveData(default, "t");
            string text = SaveSerializer.Serialize(data);
            int start = text.IndexOf("\nrecycled=", StringComparison.Ordinal) + 1;
            int end = text.IndexOf('\n', start);
            string bad = text.Substring(0, start) + "recycled=" + ranges + text.Substring(end);
            int cut = bad.LastIndexOf("checksum=", StringComparison.Ordinal);
            bad = bad.Substring(0, cut) + "checksum=" + SaveSerializer.Checksum(bad.Substring(0, cut)) + "\n";

            bool ok = true;
            Assert.DoesNotThrow(() => ok = SaveSerializer.TryDeserialize(bad, out _, out _));
            Assert.That(ok, Is.False);

            string path = Path.Combine(_dir, "hand_edited.sav");
            File.WriteAllText(path, bad);
            var store = new SaveFileStore(path);
            Assert.DoesNotThrow(() => store.TryLoad(out _, out _));
            Assert.That(store.TryLoad(out _, out _), Is.EqualTo(SaveLoadSource.Corrupt));
        }

        [Test]
        public void BrokenPlayerPose_KeepsTheProgress_AndOnlyThePoseIsDropped()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            Assert.That(s.TryCollect(0), Is.EqualTo(CollectOutcome.Collected));
            s.RecycleCarried();
            long credits = s.Wallet.Credits;
            Assert.That(credits, Is.GreaterThan(0));

            var good = s.CreateSaveData(new PlayerPose(new Float3(1, 2, 3), 10, 5), "t");
            Assert.That(GameSession.TryRestore(TestBalances.Tiny(), good, out _).SavedPoseUsable, Is.True);

            var cases = new[]
            {
                new PlayerPose(new Float3(float.NaN, 2, 3), 10, 5),
                new PlayerPose(new Float3(1, float.PositiveInfinity, 3), 10, 5),
                new PlayerPose(new Float3(1, 2, 3), float.NaN, 5),
                new PlayerPose(new Float3(1, 2, 3), 10, float.NegativeInfinity),
            };
            foreach (var pose in cases)
            {
                var data = s.CreateSaveData(pose, "t");
                var restored = GameSession.TryRestore(TestBalances.Tiny(), data, out string error);
                Assert.That(restored, Is.Not.Null, error);
                Assert.That(restored.Wallet.Credits, Is.EqualTo(credits));
                Assert.That(restored.SavedPoseUsable, Is.False);
            }

            Assert.That(GameSession.CreateNew(TestBalances.Tiny()).SavedPoseUsable, Is.False);
        }

        [Test]
        public void CapsuleInASectorRemovedFromTheConfig_DropsThePose()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(b);
            s.ForceUnlockAllSectors();
            var data = s.CreateSaveData(new PlayerPose(new Float3(1300, -80, 1500), 0, 0), "t");
            data.CapsuleSectorId = "satellite_belt";

            var same = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out string error);
            Assert.That(same, Is.Not.Null, error);
            Assert.That(same.CapsuleSector, Is.EqualTo(2));
            Assert.That(same.SavedPoseUsable, Is.True);

            var without = GameBalance.CreatePrototypeDefaults();
            without.Sectors[1].Id = "another_belt"; // the saved sector is gone (renamed) from the config
            foreach (var source in without.Research.Sources)
            {
                // M12: a renamed sector keeps its component sources (otherwise the tree has a component dead end)
                source.SectorId = source.SectorId == "satellite_belt" ? "another_belt" : source.SectorId;
            }

            Assert.That(without.Validate(), Is.Empty);
            var moved = GameSession.TryRestore(without, data, out error);
            Assert.That(moved, Is.Not.Null, error);
            Assert.That(moved.CapsuleSector, Is.Zero, "The capsule goes back to the landing zone...");
            Assert.That(moved.SavedPoseUsable, Is.False, "...and the player with it, not 1.5 km away without air.");
        }
    }

    /// <summary>M11: config checks and migration fixes.</summary>
    public class ConfigSafetyTests
    {
        [TestCase("a,b")]
        [TestCase("a=b")]
        [TestCase("a\nb")]
        public void UpgradeIds_ThatTheSaveCannotStore_AreRejected(string id)
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.Upgrades[0].Id = id;
            Assert.That(b.Validate(), Has.Some.Contains("must not contain"));
        }

        [Test]
        public void OwnUpgradeIds_StillPass()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.Upgrades.Add(new UpgradeDefinition { Id = "My-Upgrade_2", DisplayName = "x", CostCredits = 5, Effect = UpgradeEffectKind.OxygenCapacity, EffectValue = 500 });
            Assert.That(b.Validate(), Has.None.Contains("must not contain"));
        }

        [TestCase(0, 6)]
        [TestCase(2, 3)]
        [TestCase(2, 9)]
        public void OldConfig_WithASmallBaseHold_IsMigrated_InsteadOfReplacedByDefaults(int version, long baseHold)
        {
            // M1/M2 pieces were at most 3 units, so a base hold of 3–9 was valid. Wreck parts (M3) bring 7 and 10.
            var mine = version == 0 ? BalanceMigration.M1Defaults() : BalanceMigration.M2Defaults();
            mine.InventoryBaseCapacityUnits = baseHold;
            mine.DebrisCount = 400; // another designer edit that must survive
            Assert.That(mine.Validate(), Is.Empty, "Valid in its own version.");

            var notes = new List<string>();
            var migrated = BalanceMigration.Migrate(mine, version, notes);
            Assert.That(migrated.Validate(), Is.Empty);
            Assert.That(migrated.DebrisCount, Is.EqualTo(400), "Other edits are kept.");
            Assert.That(migrated.InventoryBaseCapacityUnits, Is.EqualTo(migrated.DebrisTypes.Max(t => t.Units)));
            Assert.That(notes, Has.Some.Contains("InventoryBaseCapacityUnits raised"));
        }

        [Test]
        public void OldConfig_WithALargeBaseHold_KeepsIt()
        {
            var mine = BalanceMigration.M2Defaults();
            mine.InventoryBaseCapacityUnits = 25;
            var migrated = BalanceMigration.Migrate(mine, 2, new List<string>());
            Assert.That(migrated.InventoryBaseCapacityUnits, Is.EqualTo(25));
        }

        /// <summary>
        /// The migration decides "the designer changed it" by comparing with the defaults of the asset's data version.
        /// If the defaults change without a new data version, configs of the old defaults are taken as current and
        /// never updated (this happened between M5 and M9). This pin fails on any change of the defaults: then raise
        /// <see cref="BalanceMigration.CurrentVersion"/>, freeze the old defaults as M5Defaults() and update the pin.
        /// </summary>
        [Test]
        public void Defaults_DoNotChange_WithoutANewDataVersion()
        {
            string dump = DefaultsDump.Of(GameBalance.CreatePrototypeDefaults());
            string hash = SaveSerializer.Checksum(dump);
            Assert.That(BalanceMigration.CurrentVersion, Is.EqualTo(10));
            Assert.That(hash, Is.EqualTo(DefaultsDump.PinnedV10),
                "GameBalance.CreatePrototypeDefaults() changed. Raise BalanceMigration.CurrentVersion, freeze the previous defaults "
                + "for the migration and update this pin. Dump:\n" + dump);
        }

        /// <summary>M12: the frozen data-version-5 defaults (used by the migration) are exactly what version 5 shipped.</summary>
        [Test]
        public void M5Defaults_AreTheShippedVersion5Defaults()
        {
            string dump = DefaultsDump.Of(BalanceMigration.M5Defaults(), "Balance.Research", "Balance.Tools.Lock", "Balance.Equipment", DefaultsDump.Clusters0, DefaultsDump.Clusters1, DefaultsDump.NearClusters);
            Assert.That(SaveSerializer.Checksum(dump), Is.EqualTo(DefaultsDump.PinnedV5));
        }

        /// <summary>Data version 8: the frozen version-7 defaults (used by the migration) are exactly what version 7 shipped.</summary>
        [Test]
        public void M7Defaults_AreTheShippedVersion7Defaults()
        {
            string dump = DefaultsDump.Of(BalanceMigration.M7Defaults(), "Balance.Equipment", DefaultsDump.Clusters0, DefaultsDump.Clusters1, DefaultsDump.NearClusters);
            Assert.That(SaveSerializer.Checksum(dump), Is.EqualTo(DefaultsDump.PinnedV7));
        }

        /// <summary>Data version 10: the frozen version-9 defaults are exactly what 0.2.0 shipped.</summary>
        [Test]
        public void M9Defaults_AreTheShippedVersion9Defaults()
        {
            string dump = DefaultsDump.Of(BalanceMigration.M9Defaults(), DefaultsDump.NearClusters);
            Assert.That(SaveSerializer.Checksum(dump), Is.EqualTo(DefaultsDump.PinnedV9));
        }

        /// <summary>Data version 9: the frozen version-8 defaults (used by the migration) are exactly what version 8 shipped.</summary>
        [Test]
        public void M8Defaults_AreTheShippedVersion8Defaults()
        {
            string dump = DefaultsDump.Of(BalanceMigration.M8Defaults(), DefaultsDump.Clusters0, DefaultsDump.Clusters1, DefaultsDump.NearClusters);
            Assert.That(SaveSerializer.Checksum(dump), Is.EqualTo(DefaultsDump.PinnedV8));
        }

        /// <summary>Data version 7: the frozen version-6 defaults (used by the migration) are exactly what M12 shipped.</summary>
        [Test]
        public void M6Defaults_AreTheShippedVersion6Defaults()
        {
            string dump = DefaultsDump.Of(BalanceMigration.M6Defaults(), "Balance.Tools.Lock", "Balance.Equipment", DefaultsDump.Clusters0, DefaultsDump.Clusters1, DefaultsDump.NearClusters);
            Assert.That(SaveSerializer.Checksum(dump), Is.EqualTo(DefaultsDump.PinnedV6));
        }
    }

    /// <summary>A canonical text of every public field (recursively), so a test can pin the defaults.</summary>
    public static class DefaultsDump
    {
        public const string PinnedV5 = "5e45ed03dc86519e";

        /// <summary>M12 (data version 6): technology tree, scanner generations, lab slots.</summary>
        public const string PinnedV6 = "733e681e32af5a89";

        /// <summary>Data version 7: the directional lock magnet (Tools.Lock).</summary>
        public const string PinnedV7 = "6a977260ec822228";

        /// <summary>Data version 8: M13 equipment (Equipment block, equipment upgrades, M13 technologies and sources).</summary>
        public const string PinnedV8 = "2d60baba9ef02d3a";

        /// <summary>Data version 9: M14 debris clusters, retuned economy.</summary>
        public const string PinnedV9 = "d6137ed6e68dee01";

        /// <summary>Data version 10: Field.NearCapsuleClusters.</summary>
        public const string PinnedV10 = "07f304a58c19397a";

        /// <summary>The M14.1 field (absent before data version 10).</summary>
        public const string NearClusters = "Balance.Field.NearCapsuleClusters";

        /// <summary>The M14 sector field (absent before data version 9).</summary>
        public const string Clusters0 = "Balance.Sectors[0].Clusters";
        public const string Clusters1 = "Balance.Sectors[1].Clusters";

        /// <summary>Dump of every field; paths starting with <paramref name="skipPrefix"/> are left out (fields newer than a pin).</summary>
        public static string Of(object o, params string[] skipPrefixes)
        {
            var sb = new StringBuilder();
            _skip = skipPrefixes != null && skipPrefixes.Length > 0 ? skipPrefixes : null;
            Write(sb, "Balance", o);
            _skip = null;
            return sb.ToString();
        }

        [ThreadStatic] private static string[] _skip;

        private static void Write(StringBuilder sb, string path, object o)
        {
            if (_skip != null && Array.Exists(_skip, s => s != null && path.StartsWith(s, StringComparison.Ordinal)))
            {
                return;
            }

            if (o == null)
            {
                sb.Append(path).Append("=null\n");
                return;
            }

            var t = o.GetType();
            if (t.IsPrimitive || t.IsEnum || o is string || o is decimal)
            {
                sb.Append(path).Append('=').Append(Convert.ToString(o, CultureInfo.InvariantCulture)).Append('\n');
                return;
            }

            if (o is IEnumerable list)
            {
                int i = 0;
                foreach (var item in list)
                {
                    Write(sb, path + "[" + i.ToString(CultureInfo.InvariantCulture) + "]", item);
                    i++;
                }

                sb.Append(path).Append(".Count=").Append(i.ToString(CultureInfo.InvariantCulture)).Append('\n');
                return;
            }

            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance).OrderBy(f => f.Name, StringComparer.Ordinal))
            {
                Write(sb, path + "." + f.Name, f.GetValue(o));
            }
        }
    }

    /// <summary>
    /// M11: each of the five endings is reached by playing the real story file (both languages) with real answers,
    /// not by adding the ending id by hand.
    /// </summary>
    public class EndingReachabilityTests
    {
        private static StoryDirector NewGame(string file, out GameSession s, GameBalance balance = null)
        {
            s = GameSession.CreateNew(balance ?? GameBalance.CreatePrototypeDefaults());
            var errors = new List<string>();
            var d = new StoryDirector(s, StoryDatabase.Parse(StoryFileTests.ReadRealStory(file), errors));
            Assert.That(errors, Is.Empty);
            return d;
        }

        /// <summary>Burns small debris of the landing zone by hand until the zone is cleaned to the fraction.</summary>
        private static void CleanLanding(GameSession s, double fraction)
        {
            for (int id = 0; id < s.SmallDebrisCount && s.GetSectorCleanedFraction(0) < fraction; id++)
            {
                if (s.TryCollect(id) == CollectOutcome.InventoryFull)
                {
                    Assert.That(s.RecycleCarried().Success, Is.True);
                    Assert.That(s.TryCollect(id), Is.EqualTo(CollectOutcome.Collected));
                }
            }

            s.RecycleCarried();
            Assert.That(s.GetSectorCleanedFraction(0), Is.GreaterThanOrEqualTo(fraction));
        }

        /// <summary>Lets game time pass (inside the capsule) until the message has come.</summary>
        private static void WaitFor(GameSession s, StoryDirector d, string messageId)
        {
            for (int i = 0; i < 100 && !s.Story.IsDelivered(messageId); i++)
            {
                s.Tick(10, insideCapsule: true);
                d.Update();
            }

            Assert.That(s.Story.IsDelivered(messageId), Is.True, messageId + " never came.");
        }

        private static void Answer(GameSession s, StoryDirector d, string messageId, string option)
        {
            WaitFor(s, d, messageId);
            Assert.That(d.Choose(messageId, option), Is.True, messageId + " = " + option);
        }

        private static void FindBlackBoxes(StoryDirector d, int count)
        {
            foreach (var secret in d.Database.Secrets.Take(count))
            {
                if (!d.IsSecretFound(secret.Id))
                {
                    Assert.That(d.FindSecret(secret.Id), Is.Not.Null, secret.Id);
                }
            }
        }

        private static string ReturnHome(GameSession s, StoryDirector d)
        {
            s.Wallet.TryAdd(ResourceKind.Fuel, s.Balance.FuelReturnTarget);
            Assert.That(d.CanReturnHome, Is.True);
            return d.EvaluateEnding().Id;
        }

        [TestCase("story_ru.txt")]
        [TestCase("story_en.txt")]
        public void JustHome(string file)
        {
            var d = NewGame(file, out var s);
            CleanLanding(s, 0.2);
            Answer(s, d, "corp_survey", "honest");
            Answer(s, d, "letter_mira_1", "busy");
            Assert.That(ReturnHome(s, d), Is.EqualTo("just_home"));
        }

        [TestCase("story_ru.txt")]
        [TestCase("story_en.txt")]
        public void Employee(string file)
        {
            var d = NewGame(file, out var s);
            CleanLanding(s, 0.2);
            Answer(s, d, "corp_survey", "five_stars");
            Answer(s, d, "letter_mira_1", "busy");
            s.ForceUnlockAllSectors(); // stands for opening the graveyard, where the second black box lies
            FindBlackBoxes(d, 2);
            Answer(s, d, "irina_contact", "report");
            Assert.That(d.GetRelation("corp"), Is.EqualTo(3));
            Assert.That(ReturnHome(s, d), Is.EqualTo("employee"));
        }

        [TestCase("story_ru.txt")]
        [TestCase("story_en.txt")]
        public void FamilyHome(string file)
        {
            var d = NewGame(file, out var s);
            CleanLanding(s, 0.2);
            Answer(s, d, "corp_survey", "five_stars");
            Answer(s, d, "letter_mira_1", "stars");
            s.ForceUnlockAllSectors(); // the second letter comes when the belt opens
            Answer(s, d, "letter_mira_2", "truth");
            Assert.That(d.GetRelation("family"), Is.EqualTo(2));
            Assert.That(ReturnHome(s, d), Is.EqualTo("family_home"));
        }

        [TestCase("story_ru.txt")]
        [TestCase("story_en.txt")]
        public void Exposure_BeatsFamilyHome(string file)
        {
            var d = NewGame(file, out var s);
            CleanLanding(s, 0.2);
            Answer(s, d, "letter_mira_1", "stars");
            s.ForceUnlockAllSectors();
            Answer(s, d, "letter_mira_2", "calm");
            FindBlackBoxes(d, 2);
            Answer(s, d, "irina_contact", "talk");
            FindBlackBoxes(d, d.Database.Secrets.Count);
            Answer(s, d, "evidence_choice", "publish");
            Assert.That(ReturnHome(s, d), Is.EqualTo("exposure"), "Priority 50 beats family_home (40) when both are earned.");
        }

        [TestCase("story_ru.txt")]
        [TestCase("story_en.txt")]
        public void CleanSky_WhenEverythingIsBurned_BeatsEveryOtherEnding(string file)
        {
            // A world without wrecks and sectors, so "everything" can be burned by hand in a test.
            var d = NewGame(file, out var s, TestBalances.PrototypeOneUnit());
            Answer(s, d, "letter_mira_1", "stars");
            CleanLanding(s, 1.0);
            Assert.That(s.CleanedFraction, Is.EqualTo(1.0));
            Assert.That(ReturnHome(s, d), Is.EqualTo("clean_sky"));
        }

        [Test]
        public void EveryEnding_IsCoveredAbove_AndTheAchievementCountMatches()
        {
            var db = StoryDatabase.Parse(StoryFileTests.ReadRealStory(), new List<string>());
            Assert.That(db.Endings.Select(e => e.Id), Is.EquivalentTo(new[] { "clean_sky", "exposure", "family_home", "employee", "just_home" }));
            Assert.That(db.Endings.Count, Is.EqualTo(AchievementCatalog.EndingCount));
        }

        [Test]
        public void Exposure_AndEmployee_ExcludeEachOther_InOneGame()
        {
            // The reason "every ending" counts across games: in one game corp reaches 3 only with "report" or "sell",
            // and both close the way to publishing.
            var d = NewGame("story_ru.txt", out var s);
            CleanLanding(s, 0.2);
            Answer(s, d, "corp_survey", "five_stars");
            Answer(s, d, "letter_mira_1", "busy");
            s.ForceUnlockAllSectors();
            FindBlackBoxes(d, 2);
            Answer(s, d, "irina_contact", "talk");
            FindBlackBoxes(d, d.Database.Secrets.Count);
            Answer(s, d, "evidence_choice", "publish");
            Assert.That(d.GetRelation("corp"), Is.LessThan(3));
        }

        [Test]
        public void EveryEndingAchievement_CountsEarlierGames()
        {
            var s = GameSession.CreateNew(TestBalances.Tiny());
            s.Story.EndingsSeen.Add("employee");
            var earlier = new[] { "clean_sky", "exposure", "family_home" };
            Assert.That(AchievementCatalog.Evaluate(s, earlier), Has.None.EqualTo("ALL_ENDINGS"), "Four of five.");
            Assert.That(AchievementCatalog.Evaluate(s, earlier.Append("just_home")), Has.Some.EqualTo("ALL_ENDINGS"));
            Assert.That(AchievementCatalog.Evaluate(s, earlier.Append("employee")), Has.None.EqualTo("ALL_ENDINGS"), "The same ending twice is still one.");
        }

        [TestCase("story_ru.txt")]
        [TestCase("story_en.txt")]
        public void StoryIds_ExistInTheConfig(string file)
        {
            var db = StoryDatabase.Parse(StoryFileTests.ReadRealStory(file), new List<string>());
            var b = GameBalance.CreatePrototypeDefaults();
            var problems = db.FindUnknownConfigIds(b.Sectors.Select(x => x.Id).ToList(), b.Upgrades.Select(u => u.Id).ToList());
            Assert.That(problems, Is.Empty);
        }

        [Test]
        public void TyposInStoryIds_AreReported()
        {
            // Art pass fix: on a Windows checkout (core.autocrlf) the story file has CRLF line endings, so the
            // "\n"-anchored replacement below silently did nothing. Normalise first; the check itself is unchanged.
            string text = StoryFileTests.ReadRealStory().Replace("\r\n", "\n")
                .Replace("when = unlocked rocket_graveyard\n", "when = unlocked rocket_graveyrd\n")
                .Replace("when = upgrade drones_1", "when = upgrade drone_1")
                .Replace("when = flag evidence_published", "when = flag evidence_publishd")
                .Replace("when = family >= 2", "when = famly >= 2");
            var errors = new List<string>();
            var db = StoryDatabase.Parse(text, errors);
            Assert.That(errors, Has.Some.Contains("evidence_publishd"));
            Assert.That(errors, Has.Some.Contains("famly"));
            var b = GameBalance.CreatePrototypeDefaults();
            var problems = db.FindUnknownConfigIds(b.Sectors.Select(x => x.Id).ToList(), b.Upgrades.Select(u => u.Id).ToList());
            Assert.That(problems, Has.Some.Contains("rocket_graveyrd"));
            Assert.That(problems, Has.Some.Contains("drone_1"));
        }
    }
}
