using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M6: hazards (radiation, debris streams, darkness) and protection (logic only).</summary>
    public class HazardTests
    {
        private const int Graveyard = 1;
        private const int Belt = 2;

        private static GameSession Rich()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.Wallet.TryAdd(ResourceKind.Credits, 1_000_000);
            s.DebugCompleteAllResearch(); // M12: the protection levels are researched in the lab first
            return s;
        }

        /// <summary>Plays <paramref name="seconds"/> in small steps outside the capsule; returns true on death.</summary>
        private static bool Float(GameSession s, int sector, double seconds, bool inZone = false)
        {
            int steps = (int)System.Math.Ceiling(seconds * 10 - 1e-9);
            for (int i = 0; i < steps; i++)
            {
                if (s.Tick(0.1, inZone, sector))
                {
                    return true;
                }
            }

            return false;
        }

        [Test]
        public void LandingZone_IsSafe()
        {
            var s = Rich();
            Assert.That(s.GetRadiationRate(0), Is.Zero);
            Assert.That(s.GetDarkness(0), Is.Zero);
            Assert.That(s.GetStormState(0).Phase, Is.EqualTo(StormPhase.Calm));
            Float(s, 0, 60);
            Assert.That(s.RadiationDose, Is.Zero);
            Assert.That(s.Oxygen.Current, Is.EqualTo(s.Oxygen.Capacity - 60).Within(0.01));
        }

        [Test]
        public void Radiation_BuildsUp_AndKills_WithTheRightCause()
        {
            var s = Rich();
            s.Oxygen.SetCapacity(10_000);
            s.Oxygen.FillToMax();
            var died = new List<int>();
            s.PlayerDied += ids => died.Add(ids.Count);
            double rate = s.GetRadiationRate(Belt);
            Assert.That(rate, Is.GreaterThan(0));

            Float(s, Belt, 10);
            Assert.That(s.RadiationDose, Is.EqualTo(rate * 10).Within(1e-6));

            bool dead = Float(s, Belt, 1.0 / rate);
            Assert.That(dead, Is.True);
            Assert.That(s.LastDeathCause, Is.EqualTo(DeathCause.Radiation));
            Assert.That(s.RadiationDose, Is.Zero, "Respawn clears the dose.");
            Assert.That(died.Count, Is.EqualTo(1));
        }

        [Test]
        public void Radiation_LeavesInTheCapsule()
        {
            var s = Rich();
            s.SetRadiationDose(0.5);
            Float(s, Belt, 5, inZone: true);
            Assert.That(s.RadiationDose, Is.EqualTo(0.5 - 5 * s.Balance.Protection.RadiationRecoveryPerSecond).Within(1e-6));
            Float(s, 0, 5);
            Assert.That(s.RadiationDose, Is.LessThan(0.5 - 5 * s.Balance.Protection.RadiationRecoveryPerSecond), "Slow recovery outside the radiation.");
        }

        [Test]
        public void Shielding_CutsTheDoseRate()
        {
            var s = Rich();
            double bare = s.GetRadiationRate(Belt);
            Assert.That(s.TryPurchaseBranch(UpgradeEffectKind.RadiationShieldTier), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.GetRadiationRate(Belt), Is.EqualTo(bare * (1 - s.Balance.Protection.RadiationShieldByTier[0])).Within(1e-9));
            s.TryPurchaseBranch(UpgradeEffectKind.RadiationShieldTier);
            s.TryPurchaseBranch(UpgradeEffectKind.RadiationShieldTier);
            Assert.That(s.RadiationShieldTier, Is.EqualTo(3));
            Assert.That(s.GetRadiationRate(Belt), Is.EqualTo(bare * 0.1).Within(1e-6));
        }

        [Test]
        public void StormTimetable_WarnsThenStrikes_AndRepeats()
        {
            var s = Rich();
            var def = s.GetSectorHazards(Graveyard);
            var phases = new List<StormPhase>();
            for (double t = 0; t < def.StormEverySeconds * 2; t += 1)
            {
                var phase = s.GetStormState(Graveyard, t).Phase;
                if (phases.Count == 0 || phases[phases.Count - 1] != phase)
                {
                    phases.Add(phase);
                }
            }

            // Calm → warning → stream → calm → ... (where it starts depends on the sector's offset)
            for (int i = 1; i < phases.Count; i++)
            {
                var prev = phases[i - 1];
                var next = phases[i];
                Assert.That(
                    (prev == StormPhase.Calm && next == StormPhase.Warning)
                    || (prev == StormPhase.Warning && next == StormPhase.Active)
                    || (prev == StormPhase.Active && next == StormPhase.Calm),
                    Is.True, $"{prev} -> {next}");
            }

            Assert.That(phases, Has.Member(StormPhase.Active));
            int active = 0;
            for (double t = 0; t < def.StormEverySeconds; t += 0.5)
            {
                active += s.GetStormState(Graveyard, t).Phase == StormPhase.Active ? 1 : 0;
            }

            Assert.That(active * 0.5, Is.EqualTo(def.StormSeconds).Within(0.6));
        }

        [Test]
        public void Stream_DrainsOxygen_OnlyOutside_AndArmourHelps()
        {
            var bare = Rich();
            var armoured = Rich();
            for (int i = 0; i < 3; i++)
            {
                armoured.TryPurchaseBranch(UpgradeEffectKind.ArmorTier);
            }

            var sheltered = Rich();
            var def = bare.GetSectorHazards(Belt);

            // Move all three clocks to the start of a stream.
            foreach (var s in new[] { bare, armoured, sheltered })
            {
                while (s.GetStormState(Belt).Phase != StormPhase.Active)
                {
                    s.Tick(0.5, true, Belt);
                }

                s.Oxygen.FillToMax();
            }

            Float(bare, Belt, 10);
            Float(armoured, Belt, 10);
            Float(sheltered, Belt, 10, inZone: true);
            double normal = 10 * bare.Balance.OxygenDrainPerSecond;
            double lostBare = bare.Oxygen.Capacity - bare.Oxygen.Current;
            double lostArmoured = armoured.Oxygen.Capacity - armoured.Oxygen.Current;
            Assert.That(lostBare, Is.EqualTo(normal + 10 * def.StormOxygenDamagePerSecond).Within(0.5));
            Assert.That(lostArmoured, Is.EqualTo(normal + 10 * def.StormOxygenDamagePerSecond * (1 - armoured.Armor)).Within(0.5));
            Assert.That(sheltered.Oxygen.Current, Is.EqualTo(sheltered.Oxygen.Capacity), "In the capsule the stream is harmless.");
        }

        [Test]
        public void OneStream_NeverKillsAFullBaseTank()
        {
            var s = Rich();
            foreach (int sector in new[] { Graveyard, Belt })
            {
                var def = s.GetSectorHazards(sector);
                double loss = def.StormSeconds * (def.StormOxygenDamagePerSecond + s.Balance.OxygenDrainPerSecond);
                Assert.That(loss, Is.LessThan(s.Balance.OxygenCapacitySeconds), def.Id);
            }
        }

        [Test]
        public void Flashlight_TiersReachFurther()
        {
            var s = Rich();
            float basic = s.FlashlightRange;
            Assert.That(basic, Is.EqualTo(s.Balance.Protection.BaseFlashlightRange));
            s.TryPurchaseBranch(UpgradeEffectKind.FlashlightTier);
            Assert.That(s.FlashlightRange, Is.GreaterThan(basic));
            Assert.That(s.GetDarkness(Belt), Is.GreaterThan(0.5f), "The satellite belt is dark.");
        }

        [Test]
        public void Protection_ComesBackFromTheSave()
        {
            var s = Rich();
            s.TryPurchaseBranch(UpgradeEffectKind.RadiationShieldTier);
            s.TryPurchaseBranch(UpgradeEffectKind.ArmorTier);
            s.TryPurchaseBranch(UpgradeEffectKind.ArmorTier);
            s.SetRadiationDose(0.4);
            var restored = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), s.CreateSaveData(default, "t"), out string error);
            Assert.That(error, Is.Null.Or.Empty);
            Assert.That(restored.RadiationShieldTier, Is.EqualTo(1));
            Assert.That(restored.ArmorTier, Is.EqualTo(2));
            Assert.That(restored.RadiationDose, Is.Zero, "The dose is not saved (documented).");
            Assert.That(restored.GetStormState(Belt).Phase, Is.EqualTo(s.GetStormState(Belt).Phase), "Streams follow the saved play time.");
        }

        [Test]
        public void OxygenDeath_IsReportedAsOxygen()
        {
            var s = Rich();
            Assert.That(Float(s, 0, s.Oxygen.Capacity + 1), Is.True);
            Assert.That(s.LastDeathCause, Is.EqualTo(DeathCause.Oxygen));
        }
    }

    public class HazardBalanceTests
    {
        [Test]
        public void Defaults_HaveProtectionTab_AndStayValid()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            Assert.That(b.Validate(), Is.Empty);
            Assert.That(GameSession.ProtectionShopBranches.Length, Is.EqualTo(3));
            Assert.That(b.FindUpgrade("rad_shield_3"), Is.Not.Null);
            Assert.That(b.FindUpgrade("armor_1"), Is.Not.Null);
            Assert.That(b.FindUpgrade("lamp_2"), Is.Not.Null);
            Assert.That(b.Sectors[0].RadiationPerSecond, Is.LessThan(b.Sectors[1].RadiationPerSecond), "Hazards grow further out.");
        }

        [Test]
        public void Validate_RejectsUnfairHazards()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[1].RadiationPerSecond = 0.05;
            Assert.That(b.Validate(), Has.Some.Contains("less than 60 s"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[1].StormOxygenDamagePerSecond = 10;
            Assert.That(b.Validate(), Has.Some.Contains("full base oxygen tank"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[0].StormSeconds = 170;
            Assert.That(b.Validate(), Has.Some.Contains("time to breathe"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Sectors[0].Darkness = 2;
            Assert.That(b.Validate(), Has.Some.Contains("Darkness"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Protection.ArmorByTier = new[] { 0.5f, 1f, 1f };
            Assert.That(b.Validate(), Has.Some.Contains("ArmorByTier"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Protection = null;
            Assert.That(b.Validate(), Has.Some.Contains("Protection settings are missing"));
        }

        [Test]
        public void M4Config_GetsHazards_KeepingEdits()
        {
            var mine = BalanceMigration.M4Defaults();
            mine.Sectors[1].DisplayName = "Мой пояс";
            var migrated = BalanceMigration.Migrate(mine, 4, new List<string>());
            Assert.That(migrated.Validate(), Is.Empty);
            Assert.That(migrated.Sectors[1].DisplayName, Is.EqualTo("Мой пояс"));
            Assert.That(migrated.Sectors[1].RadiationPerSecond, Is.EqualTo(GameBalance.CreatePrototypeDefaults().Sectors[1].RadiationPerSecond));
            Assert.That(migrated.Protection, Is.Not.Null);
            Assert.That(migrated.FindUpgrade("armor_3"), Is.Not.Null);
        }

        [TestCase(77.0)]
        [TestCase(30.0)]
        [TestCase(5.0)]
        public void OldConfig_WithASmallerTank_IsStillMigrated_TheStreamsFitTheTank(double tank)
        {
            // A designer who made the tank smaller before M6 must not lose the whole migration because
            // the new default debris streams would drain that tank.
            var mine = BalanceMigration.M4Defaults();
            mine.OxygenCapacitySeconds = tank;
            var notes = new List<string>();
            var migrated = BalanceMigration.Migrate(mine, 4, notes);
            Assert.That(migrated.Validate(), Is.Empty);
            Assert.That(migrated.OxygenCapacitySeconds, Is.EqualTo(tank), "The designer's tank is kept.");
            Assert.That(migrated.Sectors.Count(x => x.HasStorms), Is.EqualTo(2), "The streams are made gentler, not switched off.");
            foreach (var sector in migrated.Sectors)
            {
                if (sector.HasStorms)
                {
                    double stream = sector.StormOxygenDamagePerSecond * sector.StormSeconds + sector.StormSeconds * migrated.OxygenDrainPerSecond;
                    Assert.That(stream, Is.LessThan(tank), sector.Id);
                }
            }

            Assert.That(notes, Has.Some.Contains("gentler"));
        }

        [Test]
        public void OldConfig_WithTheDefaultTank_KeepsTheDefaultStreams()
        {
            var migrated = BalanceMigration.Migrate(BalanceMigration.M4Defaults(), 4, new List<string>());
            var expected = GameBalance.CreatePrototypeDefaults();
            for (int i = 0; i < expected.Sectors.Count; i++)
            {
                Assert.That(migrated.Sectors[i].StormOxygenDamagePerSecond, Is.EqualTo(expected.Sectors[i].StormOxygenDamagePerSecond));
                Assert.That(migrated.Sectors[i].StormSeconds, Is.EqualTo(expected.Sectors[i].StormSeconds));
            }
        }

        [Test]
        public void Clone_CopiesProtectionArrays()
        {
            var a = GameBalance.CreatePrototypeDefaults();
            var c = a.Clone();
            c.Protection.ArmorByTier[0] = 0.99f;
            Assert.That(a.Protection.ArmorByTier[0], Is.Not.EqualTo(0.99f));
        }
    }
}
