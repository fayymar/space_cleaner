using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>
    /// V2.4 reads V2.2 (2003) and V2.3 (2004) runs: the same field stays where it was, retired equipment is refunded in full exactly once,
    /// what it held goes back to the field, the old strong gravity collector becomes the Graviton.
    /// </summary>
    public sealed class V2MigrationTests
    {
        private static V2SaveData OldSave(int schema, IDictionary<string, int> shop, long spentCents, out V2Game source, System.Action<V2Game> play = null)
        {
            source = new V2Game(V2WorldConfig.For(V2WorldConfig.LegacyVersion, 77UL, V2WorldConfig.DefaultRareCount));
            source.LayoutVersion = schema == V2SaveData.Schema2003 ? 1 : 2;
            source.Wallet.TryAdd(spentCents + 100_00L);
            play?.Invoke(source);
            var d = source.CaptureSave();
            d.SchemaVersion = schema;
            d.BalanceVersion = schema == V2SaveData.Schema2003 ? "v2.2.0" : "v2.3.0";
            d.WalletSpent += spentCents;
            d.WalletBalance -= spentCents;
            d.ShopLevels.Clear();
            foreach (var kv in shop)
            {
                d.ShopLevels[kv.Key] = kv.Value;
            }

            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(d), out var decoded, out string err), Is.True, err);
            return decoded;
        }

        private static long OldSum(string id, int levels, string version) =>
            Enumerable.Range(0, levels).Sum(l => V2LegacyShop.OldPrice(id, l, version)) * V2Units.CreditCentsPerCredit;

        [TestCase(V2SaveData.Schema2003)]
        [TestCase(V2SaveData.Schema2004)]
        public void OldField_KeepsEverySpecIncludingHuge_AndItsLayout(int schema)
        {
            var d = OldSave(schema, new Dictionary<string, int>(), 0, out var source);
            var g = V2Game.TryRestore(d, out string err);
            Assert.That(g, Is.Not.Null, err);
            Assert.That(g.World.IsLegacy, Is.True);
            Assert.That(g.WorldFingerprint, Is.EqualTo(source.WorldFingerprint));
            Assert.That(g.LayoutVersion, Is.EqualTo(schema == V2SaveData.Schema2003 ? 1 : 2));
            var before = V2FieldLayout.Build(source.World, source.Specs, V2FieldConfig.For(source.LayoutVersion));
            var after = V2FieldLayout.Build(g.World, g.Specs, V2FieldConfig.For(g.LayoutVersion));
            CollectionAssert.AreEqual(before.X, after.X, "no debris moves");
            CollectionAssert.AreEqual(before.Z, after.Z);

            // the retired Huge class: such an object of an old run can be taken by the strongest tools like a large one
            int huge = Enumerable.Range(0, g.Specs.Length).First(id => g.Specs[id].Category == V2Category.HighValueLarge);
            Assert.That(g.Ledger.SizeOf(huge), Is.EqualTo(V2SizeClass.Large));
        }

        [TestCase(V2SaveData.Schema2003, "v2.2.0")]
        [TestCase(V2SaveData.Schema2004, "v2.3.0")]
        public void RetiredPurchases_AreRefundedInFull_Once_AndTheOldGravityCollectorBecomesTheGraviton(int schema, string version)
        {
            var shop = new Dictionary<string, int> { { "backpack", 2 }, { "magnet", 3 }, { "magnet_power", 2 }, { "buoy_count", 2 }, { "heavy_count", 1 }, { "transporter_count", 3 }, { "transporter_speed", 2 }, { "grabber", 1 }, { "gravity", 1 }, { "gravity_rate", 2 } };
            long refund = OldSum("magnet", 3, version) + OldSum("magnet_power", 2, version) + OldSum("buoy_count", 2, version)
                          + OldSum("heavy_count", 1, version) + OldSum("grabber", 1, version)
                          + OldSum("transporter_count", 3, version) + OldSum("transporter_speed", 2, version);
            long spent = refund + 5_000_000_00L; // plus what the kept purchases cost
            var d = OldSave(schema, shop, spent, out _);
            var g = V2Game.TryRestore(d, out string err);
            Assert.That(g, Is.Not.Null, err);
            Assert.That(refund, Is.GreaterThan(0));
            Assert.That(g.LegacyRefundCents, Is.EqualTo(refund));
            Assert.That(g.Wallet.CreditsCents, Is.EqualTo(d.WalletBalance + refund));
            Assert.That(g.Wallet.TotalEarnedCents, Is.EqualTo(d.WalletEarned), "a refund is not income");
            Assert.That(g.Shop.LevelOf("backpack"), Is.EqualTo(2));
            Assert.That(g.Shop.LevelOf("graviton"), Is.EqualTo(1));
            Assert.That(g.Shop.LevelOf("graviton_rate"), Is.EqualTo(2));
            Assert.That(g.Shop.LevelOf("gravity"), Is.EqualTo(1), "the start device comes with it");
            Assert.That(g.JustMigrated, Is.True);

            // saved by V2.4 and loaded again: no second refund
            Assert.That(V2SaveCodec.TryDecode(V2SaveCodec.Encode(g.CaptureSave()), out var d2, out err), Is.True, err);
            var again = V2Game.TryRestore(d2, out err);
            Assert.That(again, Is.Not.Null, err);
            Assert.That(again.Wallet.CreditsCents, Is.EqualTo(g.Wallet.CreditsCents));
            Assert.That(again.LegacyRefundCents, Is.EqualTo(refund), "still known, for the message and the statistics");
            Assert.That(again.JustMigrated, Is.False);
        }

        [Test]
        public void Refund_IsNeverMoreThanWasSpent_AndImpossibleLevelsAreRefused()
        {
            var d = OldSave(V2SaveData.Schema2004, new Dictionary<string, int> { { "heavy_count", 5 } }, 10_00L, out _);
            var g = V2Game.TryRestore(d, out string err);
            Assert.That(g, Is.Not.Null, err);
            Assert.That(g.LegacyRefundCents, Is.EqualTo(10_00L));
            foreach (var bad in new[] { ("magnet", 99), ("magnet", -1), ("unknown_item", 1) })
            {
                d.ShopLevels.Clear();
                d.ShopLevels[bad.Item1] = bad.Item2;
                Assert.That(V2Game.TryRestore(d, out _), Is.Null, bad.ToString());
            }
        }

        [Test]
        public void Holds_OfRetiredEquipment_ReturnToTheField_TheRestStaysWithItsHolder()
        {
            const int heavyDrone = 30_001, transporter = 20_001;
            var d = OldSave(V2SaveData.Schema2004, new Dictionary<string, int> { { "gravity", 1 }, { "backpack", 1 } }, 5_000_000_00L, out var source, s =>
            {
                Assert.That(s.Ledger.TryPickUp(1, 1), Is.True); // backpack
                Assert.That(s.Ledger.TryPickUp(2, 1) && s.Ledger.TryStoreInContainer(2, 1, 1), Is.True); // the old gravity container
                Assert.That(s.Ledger.TryPickUp(3, 1) && s.Ledger.TryStoreInContainer(3, 1, 3), Is.True); // the grabber
                Assert.That(s.Ledger.TryPickUp(4, 1) && s.Ledger.TryStoreInContainer(4, 1, 101), Is.True); // a buoy
                Assert.That(s.Ledger.TryPickUp(5, heavyDrone), Is.True); // a heavy drone
                Assert.That(s.Ledger.TryPickUp(6, 1) && s.Deliver(6, 1), Is.True); // recycled
                Assert.That(s.Ledger.TryPickUp(7, transporter), Is.True); // a transporter drone
            });
            var g = V2Game.TryRestore(d, out string err);
            Assert.That(g, Is.Not.Null, err);
            Assert.That(g.Ledger.OwnerOf(1), Is.EqualTo(1));
            Assert.That(g.Ledger.OwnerOf(2), Is.EqualTo(-V2Game.GravitonContainerId), "now in the Graviton's container");
            foreach (int released in new[] { 3, 4, 5, 7 })
            {
                Assert.That(g.Ledger.StateOf(released), Is.EqualTo(V2PieceState.InWorld), "object " + released + " is free in the field again, not lost");
            }

            Assert.That(g.Ledger.StateOf(6), Is.EqualTo(V2PieceState.Burned));
            Assert.That(g.Ledger.BurnedOriginals, Is.EqualTo(source.Ledger.BurnedOriginals));
        }

        [Test]
        public void TransportersOfTheV240Draft_AreRefundedOnce_TheirCargoReturns_TheRestStays()
        {
            const string version = "v2.4.0";
            var s = new V2Game(V2WorldConfig.Default(78UL));
            s.Wallet.TryAdd(5_000_000_00L);
            Assert.That(s.TryBuy("gravity"), Is.EqualTo(V2PurchaseResult.Ok));
            Assert.That(s.Ledger.TryPickUp(1, 20_002), Is.True); // a transporter's cargo
            Assert.That(s.Ledger.TryPickUp(2, V2DroneFleet.CollectorOwnerBase + 1), Is.True); // a collector's cargo
            Assert.That(s.Ledger.TryPickUp(3, 1) && s.Ledger.TryStoreInContainer(3, 1, V2Game.GravityContainerId), Is.True); // the gravity collector's own container
            var d = s.CaptureSave();
            long refund = OldSum("transporter_count", 2, version) + OldSum("transporter_radius", 3, version);
            d.BalanceVersion = version;
            d.ShopLevels["transporter_count"] = 2;
            d.ShopLevels["transporter_radius"] = 3;
            d.WalletSpent += refund;
            d.WalletBalance -= refund;
            var g = V2Game.TryRestore(d, out string err);
            Assert.That(g, Is.Not.Null, err);
            Assert.That(g.LegacyRefundCents, Is.EqualTo(refund));
            Assert.That(g.Wallet.CreditsCents, Is.EqualTo(s.Wallet.CreditsCents));
            Assert.That(g.JustMigrated, Is.True, "the player is told about the refund");
            Assert.That(g.Shop.LevelOf("gravity"), Is.EqualTo(1));
            Assert.That(g.Ledger.StateOf(1), Is.EqualTo(V2PieceState.InWorld));
            Assert.That(g.Ledger.OwnerOf(2), Is.EqualTo(V2DroneFleet.CollectorOwnerBase + 1));
            Assert.That(g.Ledger.OwnerOf(3), Is.EqualTo(-V2Game.GravityContainerId), "not moved to the Graviton: that is only for V2.2 / V2.3 runs");

            var again = V2Game.TryRestore(g.CaptureSave(), out err);
            Assert.That(again, Is.Not.Null, err);
            Assert.That(again.Wallet.CreditsCents, Is.EqualTo(g.Wallet.CreditsCents), "no second refund");
            Assert.That(again.JustMigrated, Is.False);

            d.ShopLevels["transporter_count"] = 9;
            Assert.That(V2Game.TryRestore(d, out _), Is.Null, "a level the shop never sold");
        }

        [Test]
        public void SelectedTool_OfAnOldRun_IsConverted()
        {
            Assert.That(new[] { 0, 1, 2, 3, 4 }.Select(V2ToolRules.FromLegacy), Is.EqualTo(new[] { V2Tool.Hands, V2Tool.Hands, V2Tool.Net, V2Tool.Graviton, V2Tool.Hands }));
        }

        [Test]
        public void NewWorlds_HaveNoHugeObjects_AndAnUnknownWorldVersionIsRefused()
        {
            var g = new V2Game(V2WorldConfig.Default(5UL));
            Assert.That(g.World.IsLegacy, Is.False);
            Assert.That(g.Specs.Any(s => s.Size == V2SizeClass.Huge || s.Category == V2Category.HighValueLarge), Is.False);
            var d = g.CaptureSave();
            d.WorldVersion = "v9";
            Assert.That(V2Game.TryRestore(d, out _), Is.Null);
        }
    }
}
