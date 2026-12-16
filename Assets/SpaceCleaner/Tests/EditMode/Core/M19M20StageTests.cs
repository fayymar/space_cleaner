using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M19/M20: stages follow real purchases, never go backwards, and survive save/load without being stored.</summary>
    public sealed class M19M20StageTests
    {
        private static void Buy(GameSession s, string id)
        {
            if (s.Upgrades.IsOwned(id))
            {
                return;
            }

            var def = s.Balance.FindUpgrade(id);
            if (!string.IsNullOrEmpty(def.RequiresUpgradeId))
            {
                Buy(s, def.RequiresUpgradeId);
            }

            s.Wallet.TryAdd(ResourceKind.Credits, def.CostCredits);
            Assert.That(s.TryPurchaseUpgrade(id), Is.EqualTo(PurchaseOutcome.Purchased), id);
        }

        private static void BuyBranch(GameSession s, UpgradeEffectKind effect, int levels)
        {
            foreach (var u in s.Balance.Upgrades.Where(u => u.Effect == effect).Take(levels).ToList())
            {
                Buy(s, u.Id);
            }
        }

        [Test]
        public void NewGame_StartsAtStageOne_WithTheCoreRoomsOpen()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            Assert.That(s.CapsuleStage, Is.EqualTo(CapsuleStage.Work));
            Assert.That(s.MothershipStage, Is.EqualTo(MothershipStage.Base));
            foreach (var room in new[] { ShipRoom.Hangar, ShipRoom.Shop, ShipRoom.Equipment, ShipRoom.Laboratory, ShipRoom.Bridge, ShipRoom.Cabin })
            {
                Assert.That(s.IsRoomOpen(room), Is.True, room.ToString());
            }

            Assert.That(s.RoomRequirementOf(ShipRoom.IndustrialTerminal), Is.EqualTo(RoomRequirement.Station));
        }

        [Test]
        public void CapsuleStages_FollowTheEquipment_AndNeverGoBack()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.DebugCompleteAllResearch();
            var seen = new List<CapsuleStage> { s.CapsuleStage };
            BuyBranch(s, UpgradeEffectKind.InventoryCapacity, 2);
            BuyBranch(s, UpgradeEffectKind.OxygenCapacity, 1);
            seen.Add(s.CapsuleStage);
            Assert.That(s.CapsuleStage, Is.EqualTo(CapsuleStage.Cargo));
            BuyBranch(s, UpgradeEffectKind.WinchTier, 1);
            BuyBranch(s, UpgradeEffectKind.ScannerTier, 2);
            seen.Add(s.CapsuleStage);
            Assert.That(s.CapsuleStage, Is.EqualTo(CapsuleStage.Industrial));
            BuyBranch(s, UpgradeEffectKind.DroneCount, 1);
            BuyBranch(s, UpgradeEffectKind.ContainerTier, 1);
            BuyBranch(s, UpgradeEffectKind.GravityTier, 1);
            seen.Add(s.CapsuleStage);
            Assert.That(s.CapsuleStage, Is.EqualTo(CapsuleStage.MobileStation));
            Assert.That(seen, Is.Ordered, "stages only grow");
        }

        [Test]
        public void Stages_AreDerived_SoALoadedSaveShowsTheSameStage()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.DebugCompleteAllResearch();
            BuyBranch(s, UpgradeEffectKind.InventoryCapacity, 2);
            BuyBranch(s, UpgradeEffectKind.OxygenCapacity, 1);
            BuyBranch(s, UpgradeEffectKind.LabSlots, 2);
            BuyBranch(s, UpgradeEffectKind.DroneCount, 1);
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.5.0"));
            Assert.That(text, Does.Not.Contain("stage="), "nothing about stages is stored");
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.CapsuleStage, Is.EqualTo(s.CapsuleStage));
            Assert.That(r.MothershipStage, Is.EqualTo(s.MothershipStage));
            Assert.That(r.MothershipStage, Is.EqualTo(MothershipStage.LabAndHangar));
        }
    }
}
