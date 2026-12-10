using System;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    public class OxygenTankTests
    {
        [Test]
        public void Oxygen_IsClampedBetweenZeroAndMax()
        {
            var tank = new OxygenTank(120, 0.3, 0.1);
            tank.Drain(500, 1);
            Assert.That(tank.Current, Is.EqualTo(0.0));
            Assert.That(tank.IsDepleted, Is.True);
            Assert.That(tank.Status, Is.EqualTo(OxygenStatus.Depleted));
            tank.Refill(1000, 30);
            Assert.That(tank.Current, Is.EqualTo(120.0));
            tank.SetCurrent(-5);
            Assert.That(tank.Current, Is.EqualTo(0.0));
            tank.SetCurrent(1e9);
            Assert.That(tank.Current, Is.EqualTo(120.0));
        }

        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NegativeInfinity)]
        [TestCase(-1.0)]
        [TestCase(0.0)]
        public void InvalidTimeSteps_AreIgnored(double dt)
        {
            var tank = new OxygenTank(120, 0.3, 0.1);
            tank.Drain(dt, 1);
            tank.Refill(dt, 1);
            Assert.That(tank.Current, Is.EqualTo(120.0));
        }

        [Test]
        public void NaN_SetCurrent_DoesNotPoisonValue()
        {
            var tank = new OxygenTank(120, 0.3, 0.1);
            tank.SetCurrent(double.NaN);
            Assert.That(double.IsNaN(tank.Current), Is.False);
            Assert.That(tank.Current, Is.InRange(0.0, 120.0));
        }

        [Test]
        public void Status_FollowsThresholds()
        {
            var tank = new OxygenTank(100, 0.3, 0.1);
            Assert.That(tank.Status, Is.EqualTo(OxygenStatus.Normal));
            tank.SetCurrent(30);
            Assert.That(tank.Status, Is.EqualTo(OxygenStatus.Warning));
            tank.SetCurrent(10);
            Assert.That(tank.Status, Is.EqualTo(OxygenStatus.Critical));
            tank.SetCurrent(0);
            Assert.That(tank.Status, Is.EqualTo(OxygenStatus.Depleted));
        }

        [Test]
        public void SetCapacity_ClampsCurrent()
        {
            var tank = new OxygenTank(100, 0.3, 0.1);
            tank.SetCapacity(50);
            Assert.That(tank.Current, Is.EqualTo(50.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => tank.SetCapacity(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new OxygenTank(double.NaN, 0.3, 0.1));
        }
    }

    public class InventoryTests
    {
        [Test]
        public void Inventory_RejectsZeroNegativeAndOversizedItems()
        {
            var inv = new Inventory(10);
            Assert.That(inv.TryAdd(1, 0), Is.False);
            Assert.That(inv.TryAdd(1, -3), Is.False);
            Assert.That(inv.TryAdd(1, 11), Is.False);
            Assert.That(inv.IsEmpty, Is.True);
        }

        [Test]
        public void Inventory_RejectsDuplicates()
        {
            var inv = new Inventory(10);
            Assert.That(inv.TryAdd(7, 1), Is.True);
            Assert.That(inv.TryAdd(7, 1), Is.False);
            Assert.That(inv.UsedUnits, Is.EqualTo(1));
        }

        [Test]
        public void Capacity_CanOnlyGrow()
        {
            var inv = new Inventory(10);
            Assert.That(inv.TryRaiseCapacity(20), Is.True);
            Assert.That(inv.TryRaiseCapacity(5), Is.False);
            Assert.That(inv.CapacityUnits, Is.EqualTo(20));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Inventory(0));
        }

        [Test]
        public void TakeAll_Empties()
        {
            var inv = new Inventory(5);
            inv.TryAdd(1, 2);
            inv.TryAdd(2, 3);
            Assert.That(inv.IsFull, Is.True);
            var taken = inv.TakeAll();
            Assert.That(taken, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(inv.UsedUnits, Is.EqualTo(0));
            Assert.That(inv.Count, Is.EqualTo(0));
        }
    }

    public class WalletTests
    {
        [Test]
        public void Wallet_RejectsNegativeAndZeroSpends()
        {
            var w = new Wallet();
            Assert.That(w.TryAdd(ResourceKind.Credits, -1), Is.False);
            Assert.That(w.TrySpend(ResourceKind.Credits, 0), Is.False);
            Assert.That(w.TrySpend(ResourceKind.Credits, -5), Is.False);
            Assert.That(w.Credits, Is.EqualTo(0));
        }

        [Test]
        public void Wallet_CannotGoNegative()
        {
            var w = new Wallet();
            w.TryAdd(ResourceKind.Credits, 19);
            Assert.That(w.TrySpend(ResourceKind.Credits, 20), Is.False);
            Assert.That(w.Credits, Is.EqualTo(19));
            Assert.That(w.TrySpend(ResourceKind.Credits, 19), Is.True);
            Assert.That(w.Credits, Is.EqualTo(0));
        }

        [Test]
        public void Wallet_RefusesOverflow_AtLongMax()
        {
            var w = new Wallet();
            Assert.That(w.TryAdd(ResourceKind.Fuel, long.MaxValue - 1), Is.True);
            Assert.That(w.TryAdd(ResourceKind.Fuel, 2), Is.False);
            Assert.That(w.Fuel, Is.EqualTo(long.MaxValue - 1));
            Assert.That(w.TryAdd(ResourceKind.Fuel, 1), Is.True);
            Assert.That(w.Fuel, Is.EqualTo(long.MaxValue));
        }
    }

    public class DebrisLedgerTests
    {
        [Test]
        public void OnlyGameLoopTransitionsAreLegal()
        {
            var ledger = new DebrisLedger(new long[] { 1, 1 });
            Assert.That(ledger.TryMove(0, DebrisLocation.World, DebrisLocation.Recycled), Is.False, "Cannot burn without carrying.");
            Assert.That(ledger.TryMove(0, DebrisLocation.Carried, DebrisLocation.World), Is.False, "Wrong 'from'.");
            Assert.That(ledger.TryMove(0, DebrisLocation.World, DebrisLocation.Carried), Is.True);
            Assert.That(ledger.TryMove(0, DebrisLocation.Carried, DebrisLocation.Recycled), Is.True);
            Assert.That(ledger.TryMove(0, DebrisLocation.Recycled, DebrisLocation.World), Is.False, "Recycling is final.");
            Assert.That(ledger.CheckInvariant(), Is.True);
        }

        [Test]
        public void Ledger_RejectsNonPositiveUnits()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DebrisLedger(new long[] { 1, 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DebrisLedger(new long[] { -4 }));
        }

        [Test]
        public void Ledger_HandlesBillionsOfUnits()
        {
            // Three aggregated pieces worth 1.2 billion units in total (M4 will use aggregates like this).
            var ledger = new DebrisLedger(new long[] { 400_000_000L, 400_000_000L, 400_000_000L });
            Assert.That(ledger.TotalUnits, Is.EqualTo(1_200_000_000L));
            ledger.TryMove(1, DebrisLocation.World, DebrisLocation.Carried);
            ledger.TryMove(1, DebrisLocation.Carried, DebrisLocation.Recycled);
            Assert.That(ledger.RecycledUnits, Is.EqualTo(400_000_000L));
            Assert.That(ledger.CleanedFraction, Is.EqualTo(1.0 / 3.0).Within(1e-12));
            Assert.That(ledger.CheckInvariant(), Is.True);
        }

        [Test]
        public void Ledger_DetectsTotalOverflow()
        {
            Assert.Throws<OverflowException>(() => new DebrisLedger(new[] { long.MaxValue, 1L }));
        }
    }

    public class SafeMathTests
    {
        [Test]
        public void TryAddAndMultiply_ReportOverflow()
        {
            Assert.That(SafeMath.TryAdd(long.MaxValue, 1, out _), Is.False);
            Assert.That(SafeMath.TryMultiply(5_000_000_000L, 5_000_000_000L, out _), Is.False);
            Assert.That(SafeMath.TryMultiply(1_000_000_000L, 1_000L, out long r), Is.True);
            Assert.That(r, Is.EqualTo(1_000_000_000_000L));
        }

        [Test]
        public void ClampFinite_HandlesNaN()
        {
            Assert.That(SafeMath.ClampFinite(double.NaN, 0, 1), Is.EqualTo(0.0));
            Assert.That(SafeMath.ClampFinite(double.PositiveInfinity, 0, 1), Is.EqualTo(1.0));
            Assert.That(SafeMath.ClampFinite(double.NegativeInfinity, 0, 1), Is.EqualTo(0.0));
        }
    }
}
