using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M2 rules: shop branches, capsule location in saves, walking, autopilot path, config migration.</summary>
    public class ShopTests
    {
        private static GameSession RichSession(long credits)
        {
            var s = GameSession.CreateNew(TestBalances.Prototype());
            s.Wallet.TryAdd(ResourceKind.Credits, credits);
            return s;
        }

        [Test]
        public void ThreeBranches_WithThreeLevels_InConfigOrder()
        {
            var s = RichSession(0);
            foreach (var branch in GameSession.ShopBranches)
            {
                var offer = s.GetShopOffer(branch);
                Assert.That(offer.TotalLevels, Is.EqualTo(3), branch.ToString());
                Assert.That(offer.OwnedLevels, Is.EqualTo(0));
                Assert.That(offer.Next, Is.Not.Null);
                Assert.That(offer.Available, Is.True, "Level 1 has no prerequisite.");
                Assert.That(offer.Affordable, Is.False, "No credits yet.");
            }

            Assert.That(s.GetShopOffer(UpgradeEffectKind.InventoryCapacity).Next.Id, Is.EqualTo("capacity_1"));
            Assert.That(s.GetShopOffer(UpgradeEffectKind.OxygenCapacity).Next.Id, Is.EqualTo("oxygen_1"));
            Assert.That(s.GetShopOffer(UpgradeEffectKind.JetpackSpeedPercent).Next.Id, Is.EqualTo("jetpack_1"));
        }

        [Test]
        public void Levels_MustBeBoughtInOrder_AndPricesRise()
        {
            var s = RichSession(1000);
            Assert.That(s.TryPurchaseUpgrade("oxygen_2"), Is.EqualTo(PurchaseOutcome.MissingPrerequisite));
            Assert.That(s.Wallet.Credits, Is.EqualTo(1000), "A refused purchase must not charge.");

            long lastCost = 0;
            for (int level = 1; level <= 3; level++)
            {
                var offer = s.GetShopOffer(UpgradeEffectKind.OxygenCapacity);
                Assert.That(offer.Next.CostCredits, Is.GreaterThan(lastCost));
                lastCost = offer.Next.CostCredits;
                Assert.That(s.TryPurchaseBranch(UpgradeEffectKind.OxygenCapacity), Is.EqualTo(PurchaseOutcome.Purchased));
                Assert.That(s.GetShopOffer(UpgradeEffectKind.OxygenCapacity).OwnedLevels, Is.EqualTo(level));
            }

            var done = s.GetShopOffer(UpgradeEffectKind.OxygenCapacity);
            Assert.That(done.IsComplete, Is.True);
            Assert.That(s.TryPurchaseBranch(UpgradeEffectKind.OxygenCapacity), Is.EqualTo(PurchaseOutcome.AlreadyOwned));
            Assert.That(s.Oxygen.Capacity, Is.EqualTo(320.0));
            Assert.That(s.Wallet.Credits, Is.EqualTo(1000 - 15 - 30 - 50));
        }

        [Test]
        public void NotEnoughCredits_ChargesNothing_AndBuysNothing()
        {
            var s = RichSession(14);
            Assert.That(s.GetShopOffer(UpgradeEffectKind.JetpackSpeedPercent).Affordable, Is.False);
            Assert.That(s.TryPurchaseBranch(UpgradeEffectKind.JetpackSpeedPercent), Is.EqualTo(PurchaseOutcome.NotEnoughCredits));
            Assert.That(s.Wallet.Credits, Is.EqualTo(14));
            Assert.That(s.JetpackSpeedMultiplier, Is.EqualTo(1.0));
            Assert.That(s.Upgrades.Owned, Is.Empty);
        }

        [Test]
        public void Jetpack_RaisesSpeedMultiplier_AndSurvivesSaveLoad()
        {
            var s = RichSession(1000);
            s.TryPurchaseBranch(UpgradeEffectKind.JetpackSpeedPercent);
            Assert.That(s.JetpackSpeedMultiplier, Is.EqualTo(1.25).Within(1e-9));
            s.TryPurchaseBranch(UpgradeEffectKind.JetpackSpeedPercent);
            Assert.That(s.JetpackSpeedMultiplier, Is.EqualTo(1.5).Within(1e-9));

            var data = s.CreateSaveData(default, "test");
            var restored = GameSession.TryRestore(TestBalances.Prototype(), data, out string error);
            Assert.That(restored, Is.Not.Null, error);
            Assert.That(restored.JetpackSpeedMultiplier, Is.EqualTo(1.5).Within(1e-9));
            Assert.That(restored.GetShopOffer(UpgradeEffectKind.JetpackSpeedPercent).OwnedLevels, Is.EqualTo(2));
        }

        [Test]
        public void M1Save_WithOnlyCapacity1_LoadsIntoTheM2Shop()
        {
            var s = RichSession(20);
            s.TryPurchaseUpgrade("capacity_1");
            var restored = GameSession.TryRestore(TestBalances.Prototype(), s.CreateSaveData(default, "0.1.0"), out _);
            var offer = restored.GetShopOffer(UpgradeEffectKind.InventoryCapacity);
            Assert.That(offer.OwnedLevels, Is.EqualTo(1));
            Assert.That(offer.Next.Id, Is.EqualTo("capacity_2"));
            Assert.That(restored.Inventory.CapacityUnits, Is.EqualTo(20));
        }
    }

    public class CapsuleLocationSaveTests
    {
        [Test]
        public void NewGame_StartsAtTheDebrisField()
        {
            Assert.That(GameSession.CreateNew(TestBalances.Prototype()).CapsuleLocation, Is.EqualTo(CapsuleLocation.DebrisField));
        }

        [Test]
        public void CapsuleLocation_RoundTripsThroughTheSaveFile()
        {
            var s = GameSession.CreateNew(TestBalances.Prototype());
            s.SetCapsuleLocation(CapsuleLocation.MotherShip);
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.2.0"));
            Assert.That(text, Does.Contain("capsule=1"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            Assert.That(data.SchemaVersion, Is.EqualTo(SaveData.CurrentSchemaVersion));
            var restored = GameSession.TryRestore(TestBalances.Prototype(), data, out error);
            Assert.That(restored.CapsuleLocation, Is.EqualTo(CapsuleLocation.MotherShip));
        }

        [Test]
        public void SchemaOneSave_FromM1_LoadsWithCapsuleAtTheField()
        {
            var s = GameSession.CreateNew(TestBalances.Prototype());
            s.Wallet.TryAdd(ResourceKind.Credits, 7);
            string m2Text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.1.0"));

            // Rebuild the file exactly as M1 wrote it: schema 1, no capsule line, fresh checksum.
            var lines = new List<string>();
            foreach (string line in m2Text.Split('\n'))
            {
                if (line.StartsWith("capsule=") || line.StartsWith("checksum=") || line.Length == 0)
                {
                    continue;
                }

                lines.Add(line.StartsWith("schema=") ? "schema=1" : line);
            }

            string body = string.Join("\n", lines) + "\n";
            string m1Text = body + "checksum=" + SaveSerializer.Checksum(body) + "\n";

            Assert.That(SaveSerializer.TryDeserialize(m1Text, out var data, out string error), Is.True, error);
            Assert.That(data.SchemaVersion, Is.EqualTo(1));
            var restored = GameSession.TryRestore(TestBalances.Prototype(), data, out error);
            Assert.That(restored, Is.Not.Null, error);
            Assert.That(restored.CapsuleLocation, Is.EqualTo(CapsuleLocation.DebrisField));
            Assert.That(restored.Wallet.Credits, Is.EqualTo(7));
        }

        [Test]
        public void UnknownCapsuleLocation_FallsBackToTheField()
        {
            var s = GameSession.CreateNew(TestBalances.Prototype());
            var data = s.CreateSaveData(default, "test");
            data.CapsuleLocation = 42;
            var restored = GameSession.TryRestore(TestBalances.Prototype(), data, out _);
            Assert.That(restored.CapsuleLocation, Is.EqualTo(CapsuleLocation.DebrisField));

            restored.SetCapsuleLocation((CapsuleLocation)99);
            Assert.That(restored.CapsuleLocation, Is.EqualTo(CapsuleLocation.DebrisField), "Invalid values are ignored.");
        }
    }

    public class WalkModelTests
    {
        private static readonly WalkSettings Settings = new WalkSettings();
        private const float Dt = 0.02f;

        private static Float3 Simulate(Float3 v, Float3 dir, bool sprint, bool grounded, float seconds)
        {
            for (float t = 0; t < seconds; t += Dt)
            {
                v = WalkModel.Step(v, Float3.Up, dir, sprint, grounded, false, Dt, Settings);
                if (grounded && v.Y < 0)
                {
                    v = new Float3(v.X, 0f, v.Z); // the floor stops the fall, like the physics engine does
                }
            }

            return v;
        }

        [Test]
        public void OnTheFloor_ReachesWalkSpeed_SprintIsFaster_AndStopsWhenReleased()
        {
            var forward = WalkModel.DesiredDirection(0f, 0f, 1f);
            var walking = Simulate(Float3.Zero, forward, false, true, 1f);
            Assert.That(walking.Z, Is.EqualTo(Settings.WalkSpeed).Within(0.01f));
            var sprinting = Simulate(walking, forward, true, true, 1f);
            Assert.That(sprinting.Z, Is.EqualTo(Settings.WalkSpeed * Settings.SprintMultiplier).Within(0.01f));
            var stopped = Simulate(sprinting, Float3.Zero, false, true, 1f);
            Assert.That(stopped.Magnitude, Is.LessThan(0.01f));
        }

        [Test]
        public void Direction_IgnoresPitch_AndUsesYaw()
        {
            var right = WalkModel.DesiredDirection(90f, 0f, 1f); // facing +X
            Assert.That(right.X, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(right.Y, Is.EqualTo(0f));
            var diagonal = WalkModel.DesiredDirection(0f, 1f, 1f);
            Assert.That(diagonal.Magnitude, Is.EqualTo(1f).Within(1e-5f), "Diagonal is not faster.");

            // A wish pointing into the floor or the ceiling does not change walking speed.
            var v = WalkModel.Step(Float3.Zero, Float3.Up, new Float3(0f, 1f, 0f), false, true, false, Dt, Settings);
            Assert.That(new Float3(v.X, 0f, v.Z).Magnitude, Is.EqualTo(0f));
        }

        [Test]
        public void Gravity_PullsDown_InTheAir_UpToTerminalSpeed()
        {
            var v = WalkModel.Step(Float3.Zero, Float3.Up, Float3.Zero, false, false, false, 0.5f, Settings);
            Assert.That(v.Y, Is.EqualTo(-Settings.Gravity * 0.5f).Within(1e-4f));
            v = Simulate(Float3.Zero, Float3.Zero, false, false, 10f);
            Assert.That(v.Y, Is.EqualTo(-Settings.MaxFallSpeed).Within(1e-3f));
        }

        [Test]
        public void Jump_OnlyFromTheGround()
        {
            var air = WalkModel.Step(Float3.Zero, Float3.Up, Float3.Zero, false, false, true, Dt, Settings);
            Assert.That(air.Y, Is.LessThan(0f), "No double jump in the air.");
            var ground = WalkModel.Step(Float3.Zero, Float3.Up, Float3.Zero, false, true, true, Dt, Settings);
            Assert.That(ground.Y, Is.EqualTo(Settings.JumpSpeed - Settings.Gravity * Dt).Within(1e-4f));
        }

        [Test]
        public void InvalidInput_IsIgnored()
        {
            var v = new Float3(1f, 2f, 3f);
            Assert.That(WalkModel.Step(v, Float3.Up, new Float3(float.NaN, 0, 0), false, true, false, Dt, Settings), Is.EqualTo(v));
            Assert.That(WalkModel.Step(v, Float3.Zero, Float3.Zero, false, true, false, Dt, Settings), Is.EqualTo(v));
            Assert.That(WalkModel.Step(v, Float3.Up, Float3.Zero, false, true, false, -1f, Settings), Is.EqualTo(v));
            Assert.That(WalkModel.Step(new Float3(float.NaN, 0, 0), Float3.Up, Float3.Zero, false, true, false, Dt, Settings).IsFinite, Is.True);
        }
    }

    public class CapsuleTravelTests
    {
        [Test]
        public void Path_StartsAndEndsExactly_AndEasesInBetween()
        {
            var from = new Float3(0, 0, 0);
            var to = new Float3(100, 20, 400);
            Assert.That(CapsuleTravel.Position(from, to, 0f, Float3.Up, 30f), Is.EqualTo(from));
            Assert.That(CapsuleTravel.Position(from, to, 1f, Float3.Up, 30f), Is.EqualTo(to));
            Assert.That(CapsuleTravel.Position(from, to, -1f, Float3.Up, 30f), Is.EqualTo(from));
            Assert.That(CapsuleTravel.Position(from, to, 2f, Float3.Up, 30f), Is.EqualTo(to));

            var mid = CapsuleTravel.Position(from, to, 0.5f, Float3.Up, 30f);
            Assert.That(mid.Y, Is.EqualTo(10f + 30f).Within(1e-3f), "Arc is highest in the middle.");

            float last = -1f;
            for (int i = 0; i <= 100; i++)
            {
                float e = CapsuleTravel.Ease(i / 100f);
                Assert.That(e, Is.GreaterThanOrEqualTo(last));
                last = e;
            }

            Assert.That(CapsuleTravel.Ease(0.1f), Is.LessThan(0.1f), "Slow departure.");
            Assert.That(CapsuleTravel.Ease(0.9f), Is.GreaterThan(0.9f), "Slow docking.");
        }
    }

    public class BalanceMigrationTests
    {
        [Test]
        public void UntouchedM1Config_BecomesTheCurrentDefaults()
        {
            var notes = new List<string>();
            var migrated = BalanceMigration.Migrate(BalanceMigration.M1Defaults(), 0, notes);
            var expected = GameBalance.CreatePrototypeDefaults();
            Assert.That(migrated.Validate(), Is.Empty);
            Assert.That(migrated.Upgrades.Count, Is.EqualTo(expected.Upgrades.Count));
            for (int i = 0; i < expected.Upgrades.Count; i++)
            {
                Assert.That(migrated.Upgrades[i].Id, Is.EqualTo(expected.Upgrades[i].Id));
                Assert.That(migrated.Upgrades[i].CostCredits, Is.EqualTo(expected.Upgrades[i].CostCredits));
                Assert.That(migrated.Upgrades[i].RequiresUpgradeId, Is.EqualTo(expected.Upgrades[i].RequiresUpgradeId));
            }

            Assert.That(migrated.DebrisTypes.Find(t => t.Id == "tank").Units, Is.EqualTo(3));
            Assert.That(migrated.ComputeFieldUnits(), Is.EqualTo(expected.ComputeFieldUnits()));
            Assert.That(notes, Has.Some.Contains("oxygen_1"));
        }

        [Test]
        public void DesignerEdits_AreKept()
        {
            var mine = BalanceMigration.M1Defaults();
            mine.OxygenCapacitySeconds = 77;
            mine.DebrisTypes.Find(t => t.Id == "panel").Units = 4;
            mine.FindUpgrade("capacity_1").CostCredits = 25;
            mine.Field.OuterRadius = 90f;
            mine.Upgrades.Add(new UpgradeDefinition { Id = "my_upgrade", DisplayName = "Mine", CostCredits = 5, EffectValue = 12 });

            var notes = new List<string>();
            var migrated = BalanceMigration.Migrate(mine, 0, notes);
            Assert.That(migrated.Validate(), Is.Empty, "The editor refuses an invalid migration, so it must stay valid.");
            Assert.That(migrated.OxygenCapacitySeconds, Is.EqualTo(77));
            Assert.That(migrated.DebrisTypes.Find(t => t.Id == "panel").Units, Is.EqualTo(4));
            Assert.That(migrated.DebrisTypes.Find(t => t.Id == "tank").Units, Is.EqualTo(3), "Untouched values take the new default.");
            Assert.That(migrated.FindUpgrade("capacity_1").CostCredits, Is.EqualTo(25));
            Assert.That(migrated.Field.OuterRadius, Is.EqualTo(90f));
            Assert.That(migrated.FindUpgrade("my_upgrade"), Is.Not.Null);
            Assert.That(migrated.FindUpgrade("jetpack_3"), Is.Not.Null);
            Assert.That(notes, Has.Some.Contains("OxygenCapacitySeconds"));
            Assert.That(mine.Upgrades.Count, Is.EqualTo(2), "The input is not modified.");
        }

        [Test]
        public void CurrentVersion_IsLeftAlone()
        {
            var mine = TestBalances.Prototype();
            mine.FindUpgrade("jetpack_1").CostCredits = 99;
            var migrated = BalanceMigration.Migrate(mine, BalanceMigration.CurrentVersion, new List<string>());
            Assert.That(migrated.FindUpgrade("jetpack_1").CostCredits, Is.EqualTo(99));
            Assert.That(migrated, Is.Not.SameAs(mine));
        }
    }

    public class BalanceValidationM2Tests
    {
        [Test]
        public void PrerequisiteLoop_IsReported()
        {
            var b = TestBalances.Prototype();
            b.FindUpgrade("capacity_1").RequiresUpgradeId = "capacity_3";
            Assert.That(b.Validate(), Has.Some.Contains("loop"));
        }

        [Test]
        public void JetpackPercent_MustBeSensible()
        {
            var b = TestBalances.Prototype();
            b.FindUpgrade("jetpack_1").EffectValue = 50;
            Assert.That(b.Validate(), Has.Some.Contains("jetpack"));
        }

        [Test]
        public void DeadEnd_UsesTheExactValueOfTheField()
        {
            var b = TestBalances.Prototype();
            long field = b.ComputeFieldUnits();
            long others = 0;
            foreach (var u in b.Upgrades)
            {
                others += u.CostCredits;
            }

            var last = b.FindUpgrade("jetpack_3");
            others -= last.CostCredits;
            last.CostCredits = field - others; // exactly affordable
            Assert.That(b.Validate(), Is.Empty);
            last.CostCredits++;
            Assert.That(b.Validate(), Has.Some.Contains("Dead end"));
        }
    }
}
