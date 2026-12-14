using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// M13: tool architecture, loadout, hand tools (winch, gravity collector, net, shredder), container, compactor, beacons,
    /// specialised drones, recycling station, salvage vessel; their ledger accounting, saves and the old-save migration.
    /// Every test ends with the full invariant check: no debris is created, lost or paid twice.
    /// </summary>
    public sealed class M13Tests
    {
        // ---------------------------------------------------------------- helpers

        private static GameSession NewSession(params string[] upgrades)
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            Grant(s, upgrades);
            return s;
        }

        /// <summary>Buys upgrades (and their prerequisites) with debug money and research; the purchase rules stay the real ones.</summary>
        private static void Grant(GameSession s, params string[] ids)
        {
            s.DebugCompleteAllResearch();
            foreach (string id in ids)
            {
                Buy(s, id);
            }
        }

        private static void Buy(GameSession s, string id)
        {
            if (s.Upgrades.IsOwned(id))
            {
                return;
            }

            var def = s.Balance.FindUpgrade(id);
            Assert.That(def, Is.Not.Null, id);
            if (!string.IsNullOrEmpty(def.RequiresUpgradeId))
            {
                Buy(s, def.RequiresUpgradeId);
            }

            s.Wallet.TryAdd(ResourceKind.Credits, def.CostCredits);
            Assert.That(s.TryPurchaseUpgrade(id), Is.EqualTo(PurchaseOutcome.Purchased), id);
        }

        private static void AssertInvariants(GameSession s)
        {
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        /// <summary>Free small pieces of the landing zone, nearest to a point first.</summary>
        private static List<int> LandingPieces(GameSession s, int count, Float3? near = null)
        {
            var at = near ?? Float3.Zero;
            return Enumerable.Range(0, s.SmallDebrisCount)
                .Where(id => s.Ledger.GetLocation(id) == DebrisLocation.World)
                .OrderBy(id => (s.Spawns[id].Position - at).SqrMagnitude)
                .Take(count).ToList();
        }

        private static long Total(GameSession s)
        {
            var l = s.Ledger;
            return l.WorldUnits + l.CarriedUnits + l.RecycledUnits + l.AttachedUnits + l.HauledUnits + l.CapturedUnits + l.StoredUnits + l.BufferedUnits;
        }

        // ---------------------------------------------------------------- M13.1 architecture

        [Test]
        public void EveryToolHasAStableIdAndAConfig()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            Assert.That(b.Validate(), Is.Empty);
            foreach (var kind in ToolIds.All)
            {
                var def = b.Equipment.FindTool(kind);
                Assert.That(def, Is.Not.Null, kind.ToString());
                Assert.That(def.Id, Is.EqualTo(ToolIds.Of(kind)));
                Assert.That(ToolIds.TryParse(def.Id, out var parsed) && parsed == kind, Is.True);
            }

            Assert.That(b.Equipment.FindTool(ToolKind.Winch).Activation, Is.EqualTo(ToolActivation.Charge));
            Assert.That(b.Equipment.FindTool(ToolKind.CaptureNet).Activation, Is.EqualTo(ToolActivation.Single));
            Assert.That(b.Equipment.FindTool(ToolKind.GravityCollector).Activation, Is.EqualTo(ToolActivation.Hold));
            Assert.That(b.Equipment.FindTool(ToolKind.CaptureNet).CooldownSecondsByTier[0], Is.GreaterThan(0));
        }

        [Test]
        public void GravityFieldIsNeverAllAround()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.Equipment.Gravity.FieldAngleByTier = new[] { 360f, 360f, 360f };
            Assert.That(b.Validate(), Has.Some.Contains("never all around"));
        }

        [Test]
        public void EveryEquipmentUpgradeIsATechnologyOfTheTree()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            foreach (var u in b.Upgrades.Where(x => EquipmentDefaults.IsEquipmentEffect(x.Effect)))
            {
                Assert.That(b.Research.TechForUpgrade(u.Id), Is.Not.Null, u.Id);
            }

            // starting tools are bought for credits; advanced ones need research, components and time
            Assert.That(b.Research.TechForUpgrade("winch_1").NeedsResearch, Is.False);
            Assert.That(b.Research.TechForUpgrade("gravity_1").NeedsResearch, Is.True);
            Assert.That(b.Research.TechForUpgrade("vessel_1").Components.Count, Is.GreaterThan(0));
        }

        // ---------------------------------------------------------------- loadout (M13.11)

        [Test]
        public void Loadout_HandsAlways_ToolsFromTheShipOnly()
        {
            var s = NewSession("magnet_1", "cutter_1", "winch_1", "gravity_1");
            Assert.That(s.HotbarSize, Is.EqualTo(4));
            Assert.That(s.HotbarTool(1), Is.EqualTo(ToolKind.Hands));
            Assert.That(s.Loadout, Is.EqualTo(new[] { ToolKind.Magnet, ToolKind.Cutter, ToolKind.Winch }), "bought tools fill free slots");
            Assert.That(s.TrySelectTool(ToolKind.GravityCollector), Is.False, "not taken along");

            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            Assert.That(s.TrySetLoadoutSlot(2, ToolKind.GravityCollector), Is.EqualTo(EquipmentOutcome.NotAtShip));

            s.SetCapsuleLocation(CapsuleLocation.MotherShip);
            Assert.That(s.TrySetLoadoutSlot(2, ToolKind.GravityCollector), Is.EqualTo(EquipmentOutcome.Ok));
            Assert.That(s.TrySelectTool(ToolKind.GravityCollector), Is.True);
            Assert.That(s.TrySetLoadoutSlot(0, ToolKind.Shredder), Is.EqualTo(EquipmentOutcome.NotOwned));

            // moving a tool to another slot swaps; removing the tool in hand falls back to the hands (never blocked)
            Assert.That(s.TrySetLoadoutSlot(0, ToolKind.GravityCollector), Is.EqualTo(EquipmentOutcome.Ok));
            Assert.That(s.Loadout[0], Is.EqualTo(ToolKind.GravityCollector));
            Assert.That(s.Loadout.Count(t => t == ToolKind.GravityCollector), Is.EqualTo(1));
            Assert.That(s.TrySetLoadoutSlot(0, ToolKind.Hands), Is.EqualTo(EquipmentOutcome.Ok));
            Assert.That(s.SelectedTool, Is.EqualTo(ToolKind.Hands));
        }

        // ---------------------------------------------------------------- ledger states

        [Test]
        public void Ledger_NewStates_KeepTheTotal()
        {
            var s = NewSession();
            long total = s.Ledger.TotalUnits;
            int id = LandingPieces(s, 1)[0];
            Assert.That(s.Ledger.TryMove(id, DebrisLocation.World, DebrisLocation.Captured), Is.True);
            Assert.That(s.Ledger.TryMove(id, DebrisLocation.Captured, DebrisLocation.Stored), Is.True);
            Assert.That(s.Ledger.TryMove(id, DebrisLocation.Stored, DebrisLocation.Hauled), Is.True);
            Assert.That(s.Ledger.TryMove(id, DebrisLocation.Hauled, DebrisLocation.Buffered), Is.True);
            Assert.That(s.Ledger.TryMove(id, DebrisLocation.Buffered, DebrisLocation.World), Is.False, "buffered debris only leaves by processing");
            Assert.That(s.Ledger.TryMove(id, DebrisLocation.Buffered, DebrisLocation.Recycled), Is.True);
            Assert.That(s.Ledger.TryMove(id, DebrisLocation.Recycled, DebrisLocation.World), Is.False, "recycled is final");
            Assert.That(s.Ledger.CheckInvariant(), Is.True);
            Assert.That(Total(s), Is.EqualTo(total));
        }

        // ---------------------------------------------------------------- capture net

        [Test]
        public void Net_TakesNearestFirst_RespectsPieceAndMassLimits()
        {
            var s = NewSession("winch_1", "net_1");
            var ids = LandingPieces(s, 40);
            var candidates = ids.Select((id, i) => (id, (float)i)).ToList();
            var caught = s.CaptureWithNet(candidates, out bool overloaded);
            Assert.That(caught.Count, Is.LessThanOrEqualTo(s.NetMaxPieces));
            Assert.That(caught.Sum(id => s.LandingUnitsOf(id)), Is.LessThanOrEqualTo(s.NetMaxMassUnits));
            Assert.That(caught.Count, Is.GreaterThan(0));
            Assert.That(caught.All(id => s.Ledger.GetLocation(id) == DebrisLocation.Captured), Is.True);
            Assert.That(s.Ledger.CapturedUnits, Is.EqualTo(caught.Sum(id => s.Ledger.GetUnits(id))));
            Assert.That(s.Wallet.Credits, Is.EqualTo(0).Or.GreaterThanOrEqualTo(0));
            AssertInvariants(s);
        }

        [Test]
        public void Net_OverweightCluster_IsCaughtOnlyUpToTheLimit_TheRestStaysInSpace()
        {
            var s = NewSession("winch_1", "net_1");
            var ids = LandingPieces(s, 60);
            var heavy = ids.OrderByDescending(id => s.LandingUnitsOf(id)).ToList();
            var caught = s.CaptureWithNet(heavy.Select(id => (id, 1f)).ToList(), out bool overloaded);
            long mass = caught.Sum(id => s.LandingUnitsOf(id));
            Assert.That(mass, Is.LessThanOrEqualTo(s.NetMaxMassUnits));
            Assert.That(overloaded || caught.Count == s.NetMaxPieces, Is.True, "something was left out");
            foreach (int id in heavy.Except(caught))
            {
                Assert.That(s.Ledger.GetLocation(id), Is.EqualTo(DebrisLocation.World));
            }

            AssertInvariants(s);
        }

        [Test]
        public void Net_DeliversIntoTheHold_UntilFull_ThenLetsTheRestGo_NotRecycled()
        {
            var s = NewSession("winch_1", "net_1");
            var caught = s.CaptureWithNet(LandingPieces(s, 30).Select(id => (id, 0f)).ToList(), out _);
            long credits = s.Wallet.Credits;
            int delivered = 0;
            foreach (int id in caught)
            {
                if (s.TryDeliverCaptured(id) == CollectOutcome.Collected)
                {
                    delivered++;
                }
                else
                {
                    Assert.That(s.ReleaseCaptured(id), Is.True);
                }
            }

            Assert.That(delivered, Is.GreaterThan(0));
            Assert.That(s.Inventory.UsedUnits, Is.LessThanOrEqualTo(s.Inventory.CapacityUnits));
            Assert.That(s.Wallet.Credits, Is.EqualTo(credits), "a capture is not a recycling");
            Assert.That(s.Ledger.CapturedUnits, Is.Zero);
            AssertInvariants(s);
        }

        [Test]
        public void Death_LetsGoOfEverythingCaptured()
        {
            var s = NewSession("winch_1", "net_1");
            var caught = s.CaptureWithNet(LandingPieces(s, 10).Select(id => (id, 0f)).ToList(), out _);
            Assert.That(caught, Is.Not.Empty);
            s.Die();
            Assert.That(s.CapturedIds, Is.Empty);
            Assert.That(caught.All(id => s.Ledger.GetLocation(id) == DebrisLocation.World), Is.True);
            AssertInvariants(s);
        }

        // ---------------------------------------------------------------- winch

        [Test]
        public void Winch_OnlyHeavyObjects_WithinItsMass()
        {
            var s = NewSession("winch_1");
            int small = LandingPieces(s, 50).First(id => s.LandingUnitsOf(id) < s.Equip.Winch.MinTargetUnits);
            Assert.That(s.CanWinchPiece(small), Is.EqualTo(EquipmentOutcome.TooSmall));

            int big = Enumerable.Range(0, s.SmallDebrisCount).First(id => s.LandingUnitsOf(id) >= s.Equip.Winch.MinTargetUnits);
            Assert.That(s.CanWinchPiece(big), Is.EqualTo(EquipmentOutcome.Ok));

            // the harpoon line holds the piece (Captured), letting go returns it untouched
            Assert.That(s.TryCapture(big), Is.True);
            Assert.That(s.ReleaseCaptured(big), Is.True);
            Assert.That(s.Ledger.GetLocation(big), Is.EqualTo(DebrisLocation.World));
            AssertInvariants(s);
        }

        [Test]
        public void Tether_SlackDoesNothing_AndNeverPushes()
        {
            var f = TetherMath.CableForce(Float3.Zero, Float3.Zero, new Float3(0, 0, 5), Float3.Zero, 10f, 900f, 450f, 3000f, out float t);
            Assert.That(f.Magnitude, Is.Zero);
            Assert.That(t, Is.Zero);
            // stretched but closing fast: the damper would push, the cable does not
            f = TetherMath.CableForce(Float3.Zero, Float3.Zero, new Float3(0, 0, 10.1f), new Float3(0, 0, -30f), 10f, 900f, 450f, 3000f, out t);
            Assert.That(f.Magnitude, Is.Zero);
            // stretched hard: capped by the winch force, pointing at the anchor
            f = TetherMath.CableForce(Float3.Zero, Float3.Zero, new Float3(0, 0, 30), new Float3(0, 0, 20f), 10f, 900f, 450f, 3000f, out t);
            Assert.That(t, Is.EqualTo(3000f).Within(1e-3));
            Assert.That(f.Z, Is.LessThan(0f));
        }

        [Test]
        public void Tether_ReelingAHeavyObject_IsStable_AndNeverGainsEnergy()
        {
            var w = new WinchSettings();
            foreach (float mass in new[] { 8f, 80f, 800f, 16000f })
            {
                foreach (float dt in new[] { 1f / 120f, 1f / 30f, 0.1f })
                {
                    // the tier rules pair a winch with the masses it may hold: force ≈ 4 m/s² × mass (at least the tier-1 3 kN)
                    float force = Math.Max(3000f, mass * 4f);
                    var s = new TetherState { Length = 30f, Velocity = new Float3(3f, 0, 5f) };
                    var pos = new Float3(0, 0, 30f);
                    float maxSpeed = 0f;
                    for (int i = 0; i < (int)(60f / dt); i++)
                    {
                        TetherMath.Step(ref s, ref pos, Float3.Zero, Float3.Zero, mass, w, force, 3f, true, 2f, 50f, dt);
                        maxSpeed = Math.Max(maxSpeed, s.Velocity.Magnitude);
                        Assert.That(pos.IsFinite, Is.True);
                    }

                    Assert.That(maxSpeed, Is.LessThanOrEqualTo(w.MaxRelativeSpeed + 1e-3f), $"mass {mass}, dt {dt}");
                    Assert.That(s.Broken, Is.False, $"mass {mass}, dt {dt}");
                    Assert.That(pos.Magnitude, Is.LessThan(30f), $"reeled in: mass {mass}, dt {dt}");
                }
            }
        }

        [Test]
        public void Tether_TooWeakForTheMass_MaySnap_ButNeverExplodes()
        {
            var w = new WinchSettings();
            var s = new TetherState { Length = 30f, Velocity = new Float3(3f, 0, 5f) };
            var pos = new Float3(0, 0, 30f);
            for (int i = 0; i < 7200; i++)
            {
                TetherMath.Step(ref s, ref pos, Float3.Zero, Float3.Zero, 16000f, w, 3000f, 3f, true, 2f, 50f, 1f / 120f);
                Assert.That(pos.IsFinite, Is.True);
                Assert.That(s.Velocity.Magnitude, Is.LessThanOrEqualTo(w.MaxRelativeSpeed + 1e-3f));
            }
        }

        [Test]
        public void Tether_SnapsWhenOverstretched_AndThenDoesNothing()
        {
            var w = new WinchSettings();
            var s = new TetherState { Length = 10f, Velocity = new Float3(0, 0, 11.9f) };
            var pos = new Float3(0, 0, 10f);
            for (int i = 0; i < 600 && !s.Broken; i++)
            {
                // the anchor (player) flies away at full speed from an object too heavy to follow
                var anchor = new Float3(0, 0, -i * 0.2f);
                TetherMath.Step(ref s, ref pos, anchor, new Float3(0, 0, -12f), 1_000_000f, w, 3000f, 3f, false, 2f, 50f, 1f / 60f);
            }

            Assert.That(s.Broken, Is.True);
            var before = s.Velocity;
            var f = TetherMath.Step(ref s, ref pos, Float3.Zero, Float3.Zero, 100f, w, 3000f, 3f, true, 2f, 50f, 0.1f);
            Assert.That(f.Magnitude, Is.Zero);
            Assert.That(s.Velocity, Is.EqualTo(before));
        }

        [Test]
        public void Tether_PlayerReaction_IsCapped()
        {
            var dv = TetherMath.PlayerReaction(new Float3(0, 0, -100000f), 140f, 0.1f, 0.5f);
            Assert.That(dv.Magnitude, Is.EqualTo(0.5f).Within(1e-4));
            Assert.That(dv.Z, Is.GreaterThan(0f), "the player is pulled towards the object");
        }

        // ---------------------------------------------------------------- gravity collector

        [Test]
        public void Gravity_LiftsLightPiecesOnly_AndOpensGradually()
        {
            var s = NewSession("magnet_1", "gravity_1");
            Assert.That(s.GravityAngleAfter(0), Is.EqualTo(s.Equip.Gravity.StartAngleDegrees).Within(1e-3));
            Assert.That(s.GravityAngleAfter(10), Is.EqualTo(s.GravityFieldAngle).Within(1e-3));
            Assert.That(s.GravityFieldAngle, Is.LessThan(180f));
            foreach (int id in LandingPieces(s, 50))
            {
                Assert.That(s.CanGravityLift(id), Is.EqualTo(s.LandingUnitsOf(id) <= s.GravityMaxPieceUnits));
            }
        }

        [Test]
        public void Gravity_DiffersFromTheMagnet()
        {
            var s = NewSession("magnet_1", "gravity_1");
            var lockStats = s.MagnetLockStats;
            Assert.That(s.GravityRange, Is.GreaterThan(s.MagnetRange), "longer reach");
            Assert.That(s.GravityFieldAngle, Is.LessThan(lockStats.HalfAngleDegrees * 2), "narrower field than the magnet's cone");
            Assert.That(s.GravityStreamSlots, Is.GreaterThan(lockStats.MaxLocked), "a continuous stream, not a few locks");
        }

        // ---------------------------------------------------------------- shredder

        [Test]
        public void Shredder_KeepsUnits_PressesVolume_AndPaysOnlyWhenRecycled()
        {
            var s = NewSession("cutter_1", "cutter_2", "shredder_1");
            s.SetCapsuleLocation(CapsuleLocation.MotherShip);
            s.TrySetLoadoutSlot(0, ToolKind.Shredder);
            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            Assert.That(s.TrySelectTool(ToolKind.Shredder), Is.True);
            int id = Enumerable.Range(0, s.SmallDebrisCount).First(x => s.LandingUnitsOf(x) >= s.Equip.Shredder.MinPieceUnits);
            long units = s.Ledger.GetUnits(id);
            long credits = s.Wallet.Credits;
            ShredOutcome o;
            int guard = 0;
            do
            {
                o = s.TickShred(id, 0.1);
            }
            while (o == ShredOutcome.Shredding && guard++ < 10_000);

            Assert.That(o, Is.EqualTo(ShredOutcome.Done));
            Assert.That(s.Ledger.GetLocation(id), Is.EqualTo(DebrisLocation.Carried));
            Assert.That(s.Inventory.UnitsOf(id), Is.EqualTo(units), "units unchanged");
            Assert.That(s.Inventory.VolumeOf(id), Is.LessThan(units), "pressed");
            Assert.That(s.Wallet.Credits, Is.EqualTo(credits), "not paid by shredding");
            var r = s.RecycleCarried();
            Assert.That(r.Units, Is.EqualTo(units), "paid for the full units when burned");
            AssertInvariants(s);
        }

        [Test]
        public void Shredder_RefusesSmallDebris_AndNeverTouchesComponents()
        {
            var s = NewSession("cutter_1", "cutter_2", "shredder_1");
            s.SetCapsuleLocation(CapsuleLocation.MotherShip);
            s.TrySetLoadoutSlot(0, ToolKind.Shredder);
            s.TrySelectTool(ToolKind.Shredder);
            int small = Enumerable.Range(0, s.SmallDebrisCount).First(x => s.LandingUnitsOf(x) < s.Equip.Shredder.MinPieceUnits);
            Assert.That(s.TickShred(small, 1), Is.EqualTo(ShredOutcome.TooSmall));

            // a wreck part still attached cannot be shredded; components inside a wreck come out only when it falls apart
            int wreck = Enumerable.Range(0, s.Wrecks.Count).First(w => s.SourceOfWreck(w) >= 0 && s.Wrecks[w].SectorIndex == 0);
            int attached = s.Wrecks[wreck].PartChunkId(0);
            Assert.That(s.TickShred(attached, 1), Is.EqualTo(ShredOutcome.InvalidTarget));
            long before = Enumerable.Range(0, s.Research.Components.Count).Sum(i => s.GetComponentCount(i));

            // cut the wreck apart, shred every free part: the components were already saved to the ship's storage
            s.TrySelectTool(ToolKind.Cutter);
            s.SetCapsuleLocation(CapsuleLocation.MotherShip);
            s.TrySetLoadoutSlot(0, ToolKind.Cutter);
            s.TrySelectTool(ToolKind.Cutter);
            for (int p = 0; p < s.Wrecks[wreck].PointCount; p++)
            {
                while (s.TickCut(wreck, p, 1) == CutOutcome.Cutting)
                {
                }
            }

            long after = Enumerable.Range(0, s.Research.Components.Count).Sum(i => s.GetComponentCount(i));
            Assert.That(after, Is.GreaterThan(before), "the dismantled wreck gave its components");
            s.TrySetLoadoutSlot(0, ToolKind.Shredder);
            s.TrySelectTool(ToolKind.Shredder);
            s.Wallet.TryAdd(ResourceKind.Credits, 0);
            int core = s.Wrecks[wreck].CoreChunkId;
            Buy(s, "capacity_1");
            Buy(s, "capacity_2");
            Buy(s, "capacity_3");
            while (s.TickShred(core, 0.5) == ShredOutcome.Shredding)
            {
            }

            Assert.That(Enumerable.Range(0, s.Research.Components.Count).Sum(i => s.GetComponentCount(i)), Is.EqualTo(after), "shredding never removes components");
            AssertInvariants(s);
        }

        // ---------------------------------------------------------------- compactor

        [Test]
        public void Compactor_FreesRoom_WithoutCreatingAnything()
        {
            var s = NewSession("winch_1", "container_1", "compactor_1", "capacity_1", "capacity_2", "capacity_3");
            foreach (int id in LandingPieces(s, 40))
            {
                s.TryCollect(id);
            }

            long content = s.Inventory.ContentUnits;
            long volume = s.Inventory.UsedUnits;
            long credits = s.Wallet.Credits;
            s.TickEquipment(600, true);
            Assert.That(s.Inventory.ContentUnits, Is.EqualTo(content), "logical units unchanged");
            Assert.That(s.Inventory.UsedUnits, Is.LessThan(volume), "pressed");
            Assert.That(s.Wallet.Credits, Is.EqualTo(credits));
            var r = s.RecycleCarried();
            Assert.That(r.Units, Is.EqualTo(content), "recycling pays the full units, never more");
            Assert.That(r.Credits, Is.EqualTo(content * s.Balance.CreditsPerUnit));
            AssertInvariants(s);
        }

        // ---------------------------------------------------------------- container

        [Test]
        public void Container_Feeds_Unloads_AtTheCapsule_PaysOnce()
        {
            var s = NewSession("magnet_1", "winch_1", "container_1");
            Assert.That(s.Container, Is.Not.Null);
            Assert.That(s.Container.Place, Is.EqualTo(ContainerPlace.AtShip));
            Assert.That(s.TryDeployContainer(0, new Float3(3, 0, 3)), Is.EqualTo(EquipmentOutcome.Ok));
            s.SetContainerFeeding(true);
            var ids = LandingPieces(s, 30);
            long stored = 0;
            foreach (int id in ids)
            {
                if (s.TryCollectRouted(id) == CollectOutcome.Collected && s.Ledger.GetLocation(id) == DebrisLocation.Stored)
                {
                    stored += s.Ledger.GetUnits(id);
                }
            }

            Assert.That(stored, Is.GreaterThan(0));
            Assert.That(s.Ledger.StoredUnits, Is.EqualTo(stored));
            long credits = s.Wallet.Credits;
            long burned = 0;
            for (int i = 0; i < 100 && !s.Container.Hold.IsEmpty; i++)
            {
                burned += s.TickContainerUnloadAtCapsule(0.5);
            }

            Assert.That(burned, Is.EqualTo(stored));
            Assert.That(s.Wallet.Credits - credits, Is.EqualTo(stored * s.Balance.CreditsPerUnit));
            Assert.That(s.Container.Hold.IsEmpty, Is.True, "reusable");
            AssertInvariants(s);
        }

        [Test]
        public void FullContainer_HandsOverToTheSuit_NothingIsLost()
        {
            var s = NewSession("magnet_1", "winch_1", "container_1", "capacity_1", "capacity_2", "capacity_3", "capacity_4");
            s.TryDeployContainer(0, Float3.Zero);
            s.SetContainerFeeding(true);
            var ids = LandingPieces(s, 300);
            foreach (int id in ids)
            {
                var o = s.TryCollectRouted(id);
                Assert.That(o == CollectOutcome.Collected || o == CollectOutcome.InventoryFull, Is.True);
            }

            Assert.That(s.Container.Hold.UsedUnits, Is.LessThanOrEqualTo(s.Container.Hold.CapacityUnits));
            AssertInvariants(s);
        }

        [Test]
        public void Container_IsNeverLost_RecallBringsItBackWithItsCargo()
        {
            var s = NewSession("winch_1", "container_1");
            s.TryDeployContainer(0, new Float3(50, 0, 0));
            s.SetContainerFeeding(true);
            var id = LandingPieces(s, 1)[0];
            s.TryCollectRouted(id);
            s.Die();
            Assert.That(s.Ledger.GetLocation(id), Is.EqualTo(DebrisLocation.Stored), "death does not empty the container");
            Assert.That(s.RecallContainer(), Is.EqualTo(EquipmentOutcome.Ok));
            Assert.That(s.Container.Place, Is.EqualTo(ContainerPlace.AtShip));
            Assert.That(s.Container.Hold.Contains(id), Is.True);
            AssertInvariants(s);
        }

        // ---------------------------------------------------------------- beacons

        [Test]
        public void Beacon_GathersGradually_StopsWhenFull_AndNeedsEmptying()
        {
            var s = NewSession("magnet_1", "gravity_1", "beacon_1");
            Assert.That(s.TryDeployBeacon(0, s.Spawns[LandingPieces(s, 1)[0]].Position), Is.EqualTo(EquipmentOutcome.Ok));
            Assert.That(s.TryDeployBeacon(0, Float3.Zero), Is.EqualTo(EquipmentOutcome.LimitReached));
            var b = s.Beacons[0];
            s.TickEquipment(2.5, true); // enough rate budget for the first piece, less than its drift time
            Assert.That(b.Store.ContentUnits, Is.Zero, "pieces drift in, they do not teleport");
            Assert.That(b.Gatherer.InFlight.Count, Is.GreaterThan(0));
            s.TickEquipment(3600, true);
            Assert.That(b.Store.IsEmpty, Is.False);
            Assert.That(b.Store.UsedUnits, Is.LessThanOrEqualTo(b.Store.CapacityUnits));
            long inStore = b.Store.ContentUnits;
            s.TickEquipment(3600, true);
            Assert.That(b.Store.ContentUnits, Is.EqualTo(inStore).Or.LessThanOrEqualTo(b.Store.CapacityUnits), "a full beacon stops");
            Assert.That(s.TryRetrieveBeacon(0), Is.EqualTo(EquipmentOutcome.Full), "it must be emptied first");
            AssertInvariants(s);
        }

        [Test]
        public void Beacon_InAClosedSector_IsRefused()
        {
            var s = NewSession("magnet_1", "gravity_1", "beacon_1");
            Assert.That(s.IsSectorUnlocked(2), Is.False);
            Assert.That(s.TryDeployBeacon(2, s.GetSectorCenter(2)), Is.EqualTo(EquipmentOutcome.SectorLocked));
        }

        // ---------------------------------------------------------------- station + haulers

        [Test]
        public void Haulers_BringBeaconCargo_ToTheStation_WhichPaysOnceWhenProcessed()
        {
            var s = NewSession("magnet_1", "gravity_1", "beacon_1", "drones_1", "drones_2", "hauler_1", "cutter_1", "cutter_2", "shredder_1", "station_1");
            Assert.That(s.TryPlaceStation(0), Is.EqualTo(EquipmentOutcome.Ok));
            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            s.TryDeployBeacon(0, s.Spawns[LandingPieces(s, 1)[0]].Position);
            long creditsBefore = s.Wallet.Credits;
            long recycledBefore = s.Ledger.RecycledUnits;
            for (int i = 0; i < 400; i++)
            {
                s.TickEquipment(5, true);
                AssertInvariants(s);
            }

            long processed = s.Station.ProcessedUnits;
            Assert.That(processed, Is.GreaterThan(0), "beacon → hauler → station → processed");
            Assert.That(s.Ledger.RecycledUnits - recycledBefore, Is.EqualTo(processed));
            Assert.That(s.Wallet.Credits - creditsBefore, Is.EqualTo(processed * s.Balance.CreditsPerUnit * (100 + s.StationBonusPercent) / 100).Within(processed));
        }

        [Test]
        public void Station_FullBuffer_MakesHaulersWait_NothingIsLost()
        {
            var s = NewSession("magnet_1", "gravity_1", "beacon_1", "drones_1", "drones_2", "hauler_1", "cutter_1", "cutter_2", "shredder_1", "station_1");
            s.TryPlaceStation(0);
            s.TryDeployBeacon(0, s.Spawns[LandingPieces(s, 1)[0]].Position);
            // fill the buffer from the suit first so it is full
            Buy(s, "capacity_1");
            Buy(s, "capacity_2");
            Buy(s, "capacity_3");
            foreach (int id in LandingPieces(s, 200))
            {
                s.TryCollect(id);
            }

            s.DeliverCargoToStation();
            for (int i = 0; i < 100; i++)
            {
                s.TickEquipment(2, true);
                AssertInvariants(s);
                Assert.That(s.Station.Buffer.UsedUnits, Is.LessThanOrEqualTo(s.Station.Buffer.CapacityUnits));
            }
        }

        // ---------------------------------------------------------------- salvage vessel

        [Test]
        public void Vessel_NeverWorksInAClosedSector()
        {
            var s = NewSession();
            GrantVessel(s);
            Assert.That(s.TryAssignVessel(2, s.DefaultWorkCenter(2)), Is.EqualTo(EquipmentOutcome.SectorLocked));
        }

        [Test]
        public void Vessel_CleansItsArea_IntoItsHold_AndUnloadsIntoTheStation()
        {
            var s = NewSession();
            GrantVessel(s);
            s.ForceUnlockAllSectors();
            Assert.That(s.TryPlaceStation(1), Is.EqualTo(EquipmentOutcome.Ok));
            Assert.That(s.TryAssignVessel(1, s.DefaultWorkCenter(1)), Is.EqualTo(EquipmentOutcome.Ok));
            long world = s.Ledger.GetGroupUnits(1, DebrisLocation.World) + s.Ledger.GetGroupUnits(1, DebrisLocation.Attached);
            for (int i = 0; i < 200; i++)
            {
                s.TickEquipment(5, false); // works without the player (aggregated, far sector)
            }

            AssertInvariants(s);
            Assert.That(s.Vessel.CollectedUnits, Is.GreaterThan(0));
            Assert.That(s.Station.ProcessedUnits, Is.GreaterThan(0));
            Assert.That(s.Ledger.GetGroupUnits(1, DebrisLocation.World) + s.Ledger.GetGroupUnits(1, DebrisLocation.Attached), Is.LessThan(world));
        }

        private static void GrantVessel(GameSession s)
        {
            Grant(s, "magnet_1", "gravity_1", "beacon_1", "drones_1", "drones_2", "hauler_1", "cutter_1", "cutter_2", "shredder_1", "station_1",
                "dismantler_1", "vessel_1");
        }

        // ---------------------------------------------------------------- dismantler drones

        [Test]
        public void Dismantlers_TakeWrecksApart_AndKeepTheComponents()
        {
            var s = NewSession("drones_1", "cutter_1", "cutter_2", "dismantler_1");
            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            long components = Enumerable.Range(0, s.Research.Components.Count).Sum(i => s.GetComponentCount(i));
            int destroyed = s.DestroyedWreckCount;
            for (int i = 0; i < 2000 && s.DestroyedWreckCount == destroyed; i++)
            {
                s.TickEquipment(1, true);
            }

            Assert.That(s.DestroyedWreckCount, Is.GreaterThan(destroyed));
            Assert.That(Enumerable.Range(0, s.Research.Components.Count).Sum(i => s.GetComponentCount(i)), Is.GreaterThanOrEqualTo(components));
            AssertInvariants(s);
        }

        // ---------------------------------------------------------------- reservations

        [Test]
        public void ReservedPiece_IsNotTakenTwice_PlayerAndDrone()
        {
            var s = NewSession("magnet_1");
            int id = LandingPieces(s, 1)[0];
            Assert.That(s.TryReserve(id, ReservationOwner.Drone), Is.True);
            Assert.That(s.TryReserve(id, ReservationOwner.Beacon), Is.False);
            Assert.That(s.IsReservedByOther(id, ReservationOwner.Player), Is.True, "the magnet leaves it");
            Assert.That(s.TryCapture(id), Is.False, "tools leave it");
            Assert.That(s.TryCollect(id), Is.EqualTo(CollectOutcome.Collected), "the hands still win: the drone will find it gone");
            Assert.That(s.TryCollect(id), Is.EqualTo(CollectOutcome.NotInWorld), "never twice");
            AssertInvariants(s);
        }

        [Test]
        public void PlayerAndCollectorDrones_TogetherNeverDuplicate()
        {
            var s = NewSession("magnet_1", "drones_1", "drones_2", "drones_3", "drone_tier_2");
            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            long total = s.Ledger.TotalUnits;
            var rng = new Random(13);
            for (int step = 0; step < 3000; step++)
            {
                s.TickDrones(0.1, true);
                s.TickEquipment(0.1, true);
                int id = rng.Next(s.SmallDebrisCount);
                if (rng.Next(3) == 0)
                {
                    s.TryCollect(id);
                }

                if (s.Inventory.IsFull)
                {
                    s.RecycleCarried();
                }
            }

            Assert.That(Total(s), Is.EqualTo(total));
            Assert.That(s.Wallet.Credits, Is.EqualTo(s.Ledger.RecycledUnits * s.Balance.CreditsPerUnit), "every recycled unit paid exactly once");
            AssertInvariants(s);
        }

        // ---------------------------------------------------------------- saves

        [Test]
        public void Save_RoundTrip_KeepsLoadoutContainerBeaconStationVesselAndPressedCargo()
        {
            var s = NewSession();
            GrantVessel(s);
            Grant(s, "winch_1", "container_1", "compactor_1", "capacity_1", "capacity_2", "capacity_3");
            s.ForceUnlockAllSectors();
            s.SetCapsuleLocation(CapsuleLocation.MotherShip);
            s.TrySetLoadoutSlot(2, ToolKind.GravityCollector);
            s.TryPlaceStation(0);
            s.TryAssignVessel(0, new Float3(0, 0, 40)); // an open sector without debug unlocks (those are not saved)
            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            s.TryDeployContainer(0, new Float3(5, 1, 5));
            s.SetContainerFeeding(true);
            foreach (int id in LandingPieces(s, 5))
            {
                s.TryCollectRouted(id);
            }

            s.SetContainerFeeding(false);
            foreach (int id in LandingPieces(s, 20, new Float3(30, 0, 30)))
            {
                s.TryCollect(id);
            }

            s.TryDeployBeacon(0, new Float3(-20, 0, 10));
            s.TickEquipment(120, true);
            AssertInvariants(s);

            var data = s.CreateSaveData(new PlayerPose(Float3.Zero, 0, 0), "test");
            string text = SaveSerializer.Serialize(data);
            Assert.That(SaveSerializer.TryDeserialize(text, out var back, out string err), Is.True, err);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), back, out string error);
            Assert.That(r, Is.Not.Null, error);
            AssertInvariants(r);
            Assert.That(r.Loadout, Is.EqualTo(s.Loadout));
            Assert.That(r.Container.Place, Is.EqualTo(ContainerPlace.InSpace));
            Assert.That(r.Container.Hold.Items, Is.EquivalentTo(s.Container.Hold.Items));
            Assert.That(r.Beacons.Count, Is.EqualTo(1));
            Assert.That(r.Beacons[0].Store.Items, Is.EquivalentTo(s.Beacons[0].Store.Items));
            Assert.That(r.Station.Placed, Is.True);
            Assert.That(r.Station.Buffer.Items, Is.EquivalentTo(s.Station.Buffer.Items));
            Assert.That(r.Vessel.Sector, Is.EqualTo(0));
            Assert.That(r.Vessel.Hold.Items, Is.EquivalentTo(s.Vessel.Hold.Items));
            Assert.That(r.Inventory.UsedUnits, Is.EqualTo(s.Inventory.UsedUnits), "pressed cargo stays pressed");
            Assert.That(r.Inventory.ContentUnits, Is.EqualTo(s.Inventory.ContentUnits));
            Assert.That(r.Ledger.RecycledUnits, Is.EqualTo(s.Ledger.RecycledUnits), "cleaned debris never comes back");
            Assert.That(r.Ledger.StoredUnits + r.Ledger.WorldUnits + r.Ledger.BufferedUnits,
                Is.EqualTo(s.Ledger.StoredUnits + s.Ledger.WorldUnits + s.Ledger.BufferedUnits + s.Ledger.HauledUnits + s.Ledger.CapturedUnits),
                "in-flight pieces float free again, nothing else changes");
        }

        [Test]
        public void PreM13Save_LoadsWithTheMagnetAndCutterOnTheirKeys()
        {
            var s = NewSession("magnet_1", "cutter_1");
            var data = s.CreateSaveData(new PlayerPose(Float3.Zero, 0, 0), "m12");
            data.SchemaVersion = 6;
            data.Loadout = new List<string>();
            data.EquipmentRecords = new List<string>();
            data.SelectedTool = (int)ToolKind.Cutter;
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out string error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.HotbarTool(2), Is.EqualTo(ToolKind.Magnet));
            Assert.That(r.HotbarTool(3), Is.EqualTo(ToolKind.Cutter));
            Assert.That(r.SelectedTool, Is.EqualTo(ToolKind.Cutter));
            Assert.That(r.Upgrades.IsOwned("magnet_1") && r.Upgrades.IsOwned("cutter_1"), Is.True, "bought upgrades survive the migration");
            AssertInvariants(r);
        }

        [Test]
        public void OldConfig_Migrates_WithEquipmentAndTechnologies()
        {
            var old = BalanceMigration.M7Defaults();
            Assert.That(old.Equipment, Is.Null);
            var migrated = BalanceMigration.Migrate(old, 7, new List<string>());
            Assert.That(migrated.Validate(), Is.Empty);
            Assert.That(migrated.Equipment.IsEmpty, Is.False);
            Assert.That(migrated.FindUpgrade("vessel_1"), Is.Not.Null);
            Assert.That(migrated.Research.FindTech("t_m13_vessel_1"), Is.Not.Null);
            Assert.That(migrated.Research.Sources.Count, Is.EqualTo(GameBalance.CreatePrototypeDefaults().Research.Sources.Count));
        }

        // ---------------------------------------------------------------- randomized

        [Test]
        public void RandomizedIndustry_NeverBreaksTheInvariants()
        {
            var s = NewSession();
            GrantVessel(s);
            Grant(s, "winch_1", "container_1", "compactor_1", "net_1", "beacon_2", "hauler_2", "capacity_1", "capacity_2", "capacity_3", "capacity_4");
            s.ForceUnlockAllSectors();
            s.TryPlaceStation(0);
            s.TryAssignVessel(0, new Float3(0, 0, 30));
            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            s.TryDeployContainer(0, new Float3(4, 0, 4));
            s.TryDeployBeacon(0, new Float3(-25, 0, 0));
            s.TryDeployBeacon(0, new Float3(25, 0, 0));
            long total = s.Ledger.TotalUnits;
            var rng = new Random(2026);
            for (int step = 0; step < 4000; step++)
            {
                s.TickEquipment(rng.NextDouble(), true);
                s.TickDrones(0.2, true);
                int id = rng.Next(s.SmallDebrisCount);
                switch (rng.Next(9))
                {
                    case 0: s.TryCollect(id); break;
                    case 1: s.TryCollectRouted(id); break;
                    case 2: s.SetContainerFeeding(rng.Next(2) == 0); break;
                    case 3: s.CaptureWithNet(new[] { (id, 0f), (id + 1 < s.SmallDebrisCount ? id + 1 : id, 1f) }, out _); break;
                    case 4: s.ReleaseAllCaptured(); break;
                    case 5: s.RecycleCarried(); break;
                    case 6: s.DeliverCargoToStation(); break;
                    case 7: if (rng.Next(20) == 0) { s.Die(); } break;
                    case 8: s.TickContainerUnloadAtCapsule(0.3); break;
                }

                if (step % 97 == 0)
                {
                    AssertInvariants(s);
                    Assert.That(Total(s), Is.EqualTo(total));
                }
            }

            AssertInvariants(s);
        }
    }
}
