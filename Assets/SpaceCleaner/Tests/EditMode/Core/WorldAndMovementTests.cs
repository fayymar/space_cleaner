using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    public class DebrisFieldGeneratorTests
    {
        [Test]
        public void SameSeed_GivesIdenticalField()
        {
            var a = DebrisFieldGenerator.Generate(TestBalances.Prototype());
            var b = DebrisFieldGenerator.Generate(TestBalances.Prototype());
            Assert.That(a.Length, Is.EqualTo(300));
            for (int i = 0; i < a.Length; i++)
            {
                Assert.That(a[i].Id, Is.EqualTo(i));
                Assert.That(a[i].TypeIndex, Is.EqualTo(b[i].TypeIndex));
                Assert.That(a[i].Position, Is.EqualTo(b[i].Position));
                Assert.That(a[i].Scale, Is.EqualTo(b[i].Scale));
            }
        }

        [Test]
        public void DifferentSeed_GivesDifferentField()
        {
            var balance = TestBalances.Prototype();
            var a = DebrisFieldGenerator.Generate(balance);
            balance.WorldSeed++;
            var b = DebrisFieldGenerator.Generate(balance);
            int same = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i].Position.Equals(b[i].Position))
                {
                    same++;
                }
            }

            Assert.That(same, Is.LessThan(3));
        }

        [Test]
        public void KnownSeed_ProducesPinnedValues()
        {
            // Guards against accidental changes to the generator that would move every piece
            // of debris in existing saves. Update deliberately (with a save migration) if needed.
            // Published SplitMix64 reference outputs for seed 0.
            var rng = new DeterministicRandom(0);
            Assert.That(rng.NextULong(), Is.EqualTo(0xE220A8397B1DCDAFUL));
            Assert.That(rng.NextULong(), Is.EqualTo(0x6E789E6AA1B965F4UL));
        }

        [Test]
        public void Debris_IsOutsideSafeZone_AndInsideField()
        {
            var balance = TestBalances.Prototype();
            foreach (var spawn in DebrisFieldGenerator.Generate(balance))
            {
                float d = spawn.Position.Magnitude;
                Assert.That(d, Is.GreaterThanOrEqualTo(balance.Field.SafeRadius - 1e-3f), $"Debris {spawn.Id} too close to the capsule.");
                Assert.That(d, Is.LessThanOrEqualTo(balance.Field.OuterRadius + balance.Field.ClusterRadius + 1e-3f), $"Debris {spawn.Id} too far.");
                Assert.That(spawn.Position.IsFinite, Is.True);
                Assert.That(spawn.Units, Is.EqualTo(balance.DebrisTypes[spawn.TypeIndex].Units));
            }
        }

        [Test]
        public void AllTypesAppear()
        {
            var balance = TestBalances.Prototype();
            var seen = new bool[balance.DebrisTypes.Count];
            foreach (var spawn in DebrisFieldGenerator.Generate(balance))
            {
                seen[spawn.TypeIndex] = true;
            }

            for (int t = 0; t < seen.Length; t++)
            {
                bool spawnable = balance.DebrisTypes[t].SpawnWeight > 0;
                Assert.That(seen[t], Is.EqualTo(spawnable),
                    spawnable ? balance.DebrisTypes[t].Id + " never appears" : "Wreck part " + balance.DebrisTypes[t].Id + " must not float in the small field");
            }
        }
    }

    public class BalanceTests
    {
        [Test]
        public void PrototypeDefaults_MatchBalanceDoc_AndAreValid()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            Assert.That(b.Validate(), Is.Empty);
            Assert.That(b.OxygenCapacitySeconds, Is.EqualTo(120.0));
            Assert.That(b.InventoryBaseCapacityUnits, Is.EqualTo(10));
            Assert.That(b.CreditsPerUnit, Is.EqualTo(1));
            Assert.That(b.FuelPerUnit, Is.EqualTo(1));
            Assert.That(b.DebrisCount, Is.EqualTo(300));
            var up = b.FindUpgrade("capacity_1");
            Assert.That(up.CostCredits, Is.EqualTo(20));
            Assert.That(up.EffectValue, Is.EqualTo(20));
        }

        [Test]
        public void DeadEnd_IsDetected_WhenUpgradeCostsMoreThanTheFieldPays()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.FindUpgrade("capacity_1").CostCredits = 301;
            Assert.That(b.Validate(), Has.Some.Contains("Dead end"));
        }

        [Test]
        public void Validation_CatchesBrokenValues()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.OxygenCapacitySeconds = double.NaN;
            b.DebrisTypes[0].Units = 0;
            b.Upgrades.Add(b.Upgrades[0].Clone());
            b.OxygenWarningFraction = 0.05; // below critical
            var errors = b.Validate();
            Assert.That(errors, Has.Some.Contains("OxygenCapacitySeconds"));
            Assert.That(errors, Has.Some.Contains("positive Units"));
            Assert.That(errors, Has.Some.Contains("Duplicate upgrade"));
            Assert.That(errors, Has.Some.Contains("thresholds"));
        }

        [Test]
        public void Clone_IsDeep()
        {
            var a = GameBalance.CreatePrototypeDefaults();
            var b = a.Clone();
            b.DebrisTypes[0].Units = 5;
            b.Upgrades[0].CostCredits = 1;
            b.Field.OuterRadius = 1;
            Assert.That(a.DebrisTypes[0].Units, Is.EqualTo(1));
            Assert.That(a.Upgrades[0].CostCredits, Is.EqualTo(20));
            Assert.That(a.Field.OuterRadius, Is.EqualTo(70f));
        }
    }

    public class FlightModelTests
    {
        private static readonly FlightSettings Settings = new FlightSettings { MaxSpeed = 6f, BoostMultiplier = 2f, Acceleration = 9f, BrakeDeceleration = 5f };

        private static Float3 Simulate(Float3 velocity, Float3 dir, bool boost, float seconds)
        {
            const float dt = 0.02f;
            for (float t = 0; t < seconds; t += dt)
            {
                velocity = FlightModel.Step(velocity, dir, boost, dt, Settings);
            }

            return velocity;
        }

        [Test]
        public void W_FollowsTheCamera_UpAndDown()
        {
            var lookingUp = new LookAngles(0f, -45f); // negative pitch = looking up
            var dir = FlightModel.DesiredDirection(lookingUp.Forward(), lookingUp.Right(), Float3.Up, 0f, 1f, 0f);
            var v = Simulate(Float3.Zero, dir, false, 3f);
            Assert.That(v.Y, Is.GreaterThan(3f), "Holding W while looking up must climb.");
            Assert.That(v.Magnitude, Is.EqualTo(6f).Within(0.01f));

            var lookingDown = new LookAngles(90f, 60f);
            dir = FlightModel.DesiredDirection(lookingDown.Forward(), lookingDown.Right(), Float3.Up, 0f, 1f, 0f);
            v = Simulate(Float3.Zero, dir, false, 3f);
            Assert.That(v.Y, Is.LessThan(-4f), "Holding W while looking down must descend.");
            Assert.That(v.X, Is.GreaterThan(2f), "Yaw 90° faces +X.");
        }

        [Test]
        public void ReleasingKeys_StabilizesToFullStop()
        {
            var v = new Float3(6f, 0f, 0f);
            var afterHalfSecond = Simulate(v, Float3.Zero, false, 0.5f);
            Assert.That(afterHalfSecond.Magnitude, Is.GreaterThan(2f), "Some inertia should remain right after release.");
            var later = Simulate(v, Float3.Zero, false, 2f);
            Assert.That(later.Magnitude, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void Boost_IncreasesTopSpeed()
        {
            var dir = Float3.Forward;
            var normal = Simulate(Float3.Zero, dir, false, 4f);
            var boosted = Simulate(Float3.Zero, dir, true, 4f);
            Assert.That(normal.Magnitude, Is.EqualTo(6f).Within(0.01f));
            Assert.That(boosted.Magnitude, Is.EqualTo(12f).Within(0.01f));
        }

        [Test]
        public void SpaceAndCtrl_MoveAlongStableUp_IgnoringPitch()
        {
            var look = new LookAngles(30f, 70f);
            var dir = FlightModel.DesiredDirection(look.Forward(), look.Right(), Float3.Up, 0f, 0f, 1f);
            Assert.That(dir.Y, Is.EqualTo(1f).Within(1e-5f));
            dir = FlightModel.DesiredDirection(look.Forward(), look.Right(), Float3.Up, 0f, 0f, -1f);
            Assert.That(dir.Y, Is.EqualTo(-1f).Within(1e-5f));
        }

        [Test]
        public void DiagonalInput_IsNotFasterThanStraight()
        {
            var look = new LookAngles(0f, 0f);
            var dir = FlightModel.DesiredDirection(look.Forward(), look.Right(), Float3.Up, 1f, 1f, 1f);
            Assert.That(dir.Magnitude, Is.LessThanOrEqualTo(1.0001f));
        }

        [Test]
        public void InvalidInput_DoesNotProduceNaN()
        {
            var v = FlightModel.Step(new Float3(float.NaN, 0, 0), Float3.Forward, false, 0.02f, Settings);
            Assert.That(v.IsFinite, Is.True);
            v = FlightModel.Step(Float3.Forward, new Float3(float.NaN, 1, 0), false, 0.02f, Settings);
            Assert.That(v.IsFinite, Is.True);
            v = FlightModel.Step(Float3.Forward, Float3.Forward, false, float.NaN, Settings);
            Assert.That(v, Is.EqualTo(Float3.Forward));
            var d = FlightModel.DesiredDirection(Float3.Forward, Float3.Right, Float3.Up, float.NaN, 1f, 0f);
            Assert.That(d.IsFinite, Is.True);
        }

        [Test]
        public void LookAngles_ClampPitch_AndWrapYaw_NoRoll()
        {
            var look = new LookAngles(0f, 0f);
            look.Apply(0f, -10000f, 1f); // mouse far down
            Assert.That(look.Pitch, Is.EqualTo(LookAngles.MaxPitch));
            look.Apply(0f, 10000f, 1f);
            Assert.That(look.Pitch, Is.EqualTo(-LookAngles.MaxPitch));
            look.Apply(-370f, 0f, 1f);
            Assert.That(look.Yaw, Is.EqualTo(350f).Within(1e-3f));
            Assert.That(look.Right().Y, Is.EqualTo(0f), "Right vector stays horizontal: no roll.");
        }
    }
}
