using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>Pickup feedback rules and the PDA's "what slows the cleaning" meter.</summary>
    public sealed class V2FeelTests
    {
        [Test]
        public void Series_RaisesTheToneALittle_AndResetsAfterASecond()
        {
            var f = new V2PickupFeel();
            double last = 0;
            for (int i = 0; i < 6; i++)
            {
                f.Tick(0.3);
                Assert.IsTrue(f.Pickup(1, out double pitch));
                Assert.Greater(pitch, last);
                Assert.Less(pitch / System.Math.Max(last, pitch / 1.04), 1.05, "small steps");
                last = pitch;
            }

            f.Tick(1.01);
            f.Pickup(1, out double again);
            Assert.AreEqual(1.0, again, 1e-9);
        }

        [Test]
        public void Tone_NeverGrowsWithoutLimit()
        {
            var f = new V2PickupFeel();
            double pitch = 1;
            for (int i = 0; i < 200; i++)
            {
                f.Tick(0.2);
                f.Pickup(1, out pitch);
            }

            Assert.AreEqual(System.Math.Pow(2, 7.0 / 12), pitch, 1e-9);
        }

        [Test]
        public void Stream_IsOneNumber_AndFewSounds()
        {
            var f = new V2PickupFeel();
            f.Tick(5);
            int sounds = 0;
            for (int i = 0; i < 65; i++)
            {
                f.Tick(1.0 / 65); // 65 objects within one second
                sounds += f.Pickup(1, out _) ? 1 : 0;
            }

            Assert.AreEqual(65, f.LabelCount);
            Assert.AreEqual(1, f.LabelSerial);
            Assert.LessOrEqual(sounds, 12);
            f.Tick(V2PickupFeel.LabelSeconds + 0.01);
            Assert.IsFalse(f.LabelVisible);
            f.Pickup(1, out _);
            Assert.AreEqual(1, f.LabelCount, "a new number after a pause");
        }

        [Test]
        public void BackpackFull_IsSignalledOnce_UntilThereIsRoomAgain()
        {
            var f = new V2PickupFeel();
            Assert.IsFalse(f.BecameFull(3));
            Assert.IsTrue(f.BecameFull(0));
            Assert.IsFalse(f.BecameFull(0));
            Assert.IsFalse(f.BecameFull(5));
            Assert.IsTrue(f.BecameFull(0));
        }

        [Test]
        public void PullCurve_StartsAtThePlace_EndsAtTheHand_AndNeverGoesBack()
        {
            Assert.AreEqual(0, V2PickupFeel.PullCurve(0), 1e-9);
            Assert.AreEqual(1, V2PickupFeel.PullCurve(1), 1e-9);
            double last = -1, step = 0;
            for (int i = 0; i <= 20; i++)
            {
                double p = V2PickupFeel.PullCurve(i / 20.0);
                Assert.Greater(p, last);
                Assert.GreaterOrEqual(p - System.Math.Max(0, last), step - 1e-9, "it only gets faster");
                step = p - System.Math.Max(0, last);
                last = p;
            }
        }

        [Test]
        public void PhaseWave_RunsFromTheCentre_AndEndsBeforeTheCatchArrives()
        {
            Assert.AreEqual(1, V2PickupFeel.PhaseWave(0.2, 0));
            Assert.Less(V2PickupFeel.PhaseWave(0.4, 0), V2PickupFeel.PhaseWave(0.4, 1));
            Assert.AreEqual(0, V2PickupFeel.PhaseWave(1, 0));
            Assert.AreEqual(0, V2PickupFeel.PhaseWave(1, 1));
        }

        // ------------------------------------------------------------------ what slows the cleaning

        private V2ShopCatalog _catalog;
        private V2ShopState _shop;
        private V2SlowdownMeter _meter;
        private int _carried, _capacity;
        private long _manual, _automated;

        [SetUp]
        public void SetUp()
        {
            _catalog = V2ShopCatalog.CreateDefault();
            _shop = new V2ShopState();
            _meter = new V2SlowdownMeter();
            _carried = 0;
            _capacity = 10;
            _manual = _automated = 0;
        }

        private void Run(double seconds, bool inAir = false, double oxygen = 1, int pickEvery = 0)
        {
            for (int i = 0; i < seconds * 10; i++)
            {
                if (pickEvery > 0 && i % pickEvery == 0 && _carried < _capacity)
                {
                    _carried++;
                }

                _meter.Tick(0.1, Sample(inAir, oxygen));
            }
        }

        private V2SlowdownSample Sample(bool inAir, double oxygen) => new V2SlowdownSample
        {
            InAir = inAir, Carried = _carried, Room = _capacity - _carried, OxygenFraction = oxygen, Manual = _manual, Automated = _automated,
        };

        private void Unload()
        {
            _manual += _carried;
            _carried = 0;
            _meter.Tick(0.1, Sample(false, 1));
        }

        private void Buy(string id, int levels = 1)
        {
            var wallet = new V2Wallet();
            wallet.TryAdd(long.MaxValue / 4);
            for (int i = 0; i < levels; i++)
            {
                Assert.AreEqual(V2PurchaseResult.Ok, _catalog.TryPurchase(id, _shop, wallet), id);
            }
        }

        private void Trips(int count, double way)
        {
            for (int i = 0; i < count; i++)
            {
                Run(5, pickEvery: 5);
                Run(way);
                Unload();
                Run(way);
            }
        }

        [Test]
        public void ManyShortTrips_NameTheBackpack_WithItsNextPrice()
        {
            Trips(8, 12);
            var a = _meter.Evaluate(_catalog, _shop);
            Assert.AreEqual(V2SlowdownCause.SmallBackpack, a.Cause);
            Assert.AreEqual("backpack", a.ItemId);
            Assert.AreEqual(1, a.Level);
            Assert.AreEqual(_catalog.Find("backpack").Prices[0] * V2Units.CreditCentsPerCredit, a.PriceCents);
            Assert.That(a.LostSeconds, Is.InRange(180, 245), "two ways of 12 s in every 29 s of play");
        }

        [Test]
        public void LongTrips_NameTheRoad_AndTheContainerThenTheThrust()
        {
            Trips(4, 40);
            var a = _meter.Evaluate(_catalog, _shop);
            Assert.AreEqual(V2SlowdownCause.LongRoad, a.Cause);
            Assert.AreEqual("container_count", a.ItemId);
            Buy("container_count");
            Assert.AreEqual("jetpack", _meter.Evaluate(_catalog, _shop).ItemId);
            Buy("jetpack", 4);
            Assert.AreEqual("container_capacity", _meter.Evaluate(_catalog, _shop).ItemId, "bought out: the next remedy");
        }

        [Test]
        public void ComingInLowOnOxygen_NamesTheOxygen()
        {
            for (int i = 0; i < 4; i++)
            {
                Run(8, pickEvery: 40);
                Run(25);
                Run(8, inAir: true, oxygen: 0.2);
                Run(20);
                _carried = System.Math.Max(0, _carried - 3); // unloaded on the way, not full
            }

            var a = _meter.Evaluate(_catalog, _shop);
            Assert.AreEqual(V2SlowdownCause.LowOxygen, a.Cause);
            Assert.AreEqual("oxygen", a.ItemId);
        }

        [Test]
        public void RefusedBigObjects_NameThePower_AndHoldingTheButtonIsOneAttempt()
        {
            Buy("gravity");
            for (int i = 0; i < 8; i++)
            {
                for (int k = 0; k < 10; k++)
                {
                    _meter.Refused();
                    Run(0.1);
                }

                Run(20);
            }

            var a = _meter.Evaluate(_catalog, _shop);
            Assert.AreEqual(V2SlowdownCause.LowPower, a.Cause);
            Assert.AreEqual("gravity_power", a.ItemId);
            Assert.AreEqual(8 * V2SlowdownMeter.RefusalSeconds, a.LostSeconds, 1e-6);
        }

        [Test]
        public void DronesThatDoMostOfTheWork_NameTheFleet_NotThePlayersTrips()
        {
            Buy("collector_count");
            Run(1);
            for (int i = 0; i < 10; i++)
            {
                _automated += 90;
                Trips(1, 8);
            }

            var a = _meter.Evaluate(_catalog, _shop);
            Assert.AreEqual(V2SlowdownCause.FewDrones, a.Cause);
            Assert.AreEqual("collector_count", a.ItemId);
            Assert.AreEqual(2, a.Level);
        }

        [Test]
        public void NothingStandsOut_NoAdvice()
        {
            Run(60, pickEvery: 100);
            Assert.AreEqual(V2SlowdownCause.None, _meter.Evaluate(_catalog, _shop).Cause, "too little play measured");
            _capacity = 1000;
            Run(300, pickEvery: 30);
            Assert.AreEqual(V2SlowdownCause.None, _meter.Evaluate(_catalog, _shop).Cause, "working all the time");
        }

        [Test]
        public void OldTrips_LeaveTheWindow()
        {
            Trips(8, 12);
            Assert.AreNotEqual(V2SlowdownCause.None, _meter.Evaluate(_catalog, _shop).Cause);
            _capacity = 1000;
            Run(V2SlowdownMeter.WindowSeconds + 10, pickEvery: 30);
            Assert.AreEqual(V2SlowdownCause.None, _meter.Evaluate(_catalog, _shop).Cause);
        }
    }
}
