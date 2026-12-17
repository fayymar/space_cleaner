using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M18: processing modules and the single payout formula.</summary>
    public sealed class M18ModuleTests
    {
        private static GameSession NewSession()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.DebugCompleteAllResearch();
            return s;
        }

        private static void Install(GameSession s, string id)
        {
            var m = s.ModuleCatalog.Find(id);
            if (!string.IsNullOrEmpty(m.RequiresModuleId) && !s.IsModuleInstalled(m.RequiresModuleId))
            {
                Install(s, m.RequiresModuleId);
            }

            if (!string.IsNullOrEmpty(m.RequiresUpgradeId))
            {
                Buy(s, m.RequiresUpgradeId);
            }

            s.Wallet.TryAdd(ResourceKind.Credits, m.CostCredits);
            Assert.That(s.TryInstallModule(id), Is.EqualTo(ModuleOutcome.Installed), id);
        }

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

        [Test]
        public void DefaultCatalogue_IsValid()
        {
            Assert.That(ProcessingModuleCatalog.CreateDefaults().Validate(), Is.Empty);
            Assert.That(ProcessingModuleCatalog.CreateDefaults().Modules.Select(m => m.Kind).Distinct().Count(), Is.EqualTo(9), "six M18 modules + recuperator, industrial shredder, rare extractor (owner requirement 15)");
        }

        [Test]
        public void Install_FollowsPrerequisites_AndCostsExactlyOnce()
        {
            var s = NewSession();
            long before = s.Wallet.Credits;
            Assert.That(s.CheckModule("mod_furnace"), Is.EqualTo(ModuleOutcome.NeedsModule));
            Assert.That(s.CheckModule("mod_nope"), Is.EqualTo(ModuleOutcome.Unknown));
            var sep = s.ModuleCatalog.Find("mod_separator");
            s.Wallet.TryAdd(ResourceKind.Credits, sep.CostCredits - 1 - before);
            Assert.That(s.TryInstallModule("mod_separator"), Is.EqualTo(ModuleOutcome.NotEnoughCredits));
            s.Wallet.TryAdd(ResourceKind.Credits, 1);
            Assert.That(s.TryInstallModule("mod_separator"), Is.EqualTo(ModuleOutcome.Installed));
            Assert.That(s.Wallet.Credits, Is.Zero);
            Assert.That(s.TryInstallModule("mod_separator"), Is.EqualTo(ModuleOutcome.AlreadyInstalled));
            Assert.That(s.Wallet.Credits, Is.Zero, "a second install costs nothing and does nothing");
        }

        [Test]
        public void Payout_PercentagesAdd_TheyNeverMultiply()
        {
            var s = NewSession();
            var plain = s.QuotePayout(1000, RecycleChannel.Capsule);
            Install(s, "mod_sorter"); // + separator + furnace
            Install(s, "mod_reactor"); // + condenser
            int creditsPct = s.ModuleCreditsPercent, fuelPct = s.ModuleFuelPercent;
            Assert.That(creditsPct, Is.EqualTo(8 + 12 + 15));
            Assert.That(fuelPct, Is.EqualTo(15 + 20));
            var boosted = s.QuotePayout(1000, RecycleChannel.Capsule);
            Assert.That(boosted.Credits, Is.EqualTo(plain.Credits * (100 + creditsPct) / 100));
            Assert.That(boosted.Fuel, Is.EqualTo(plain.Fuel * (100 + fuelPct) / 100));

            var station = s.QuotePayout(1000, RecycleChannel.Station);
            Assert.That(station.Credits, Is.EqualTo(plain.Credits * (100 + creditsPct + s.StationBonusPercent) / 100), "the station bonus adds to the module bonus");
        }

        [Test]
        public void RecycleCarried_PaysTheQuote_AndModulesInstalledLaterDoNotPayRetroactively()
        {
            var s = NewSession();
            s.SetCapsuleLocation(CapsuleLocation.DebrisField);
            int id = Enumerable.Range(0, s.SmallDebrisCount).First(i => s.Ledger.GetLocation(i) == DebrisLocation.World && s.Ledger.GetUnits(i) <= s.Inventory.CapacityUnits);
            Assert.That(s.TryCollect(id), Is.EqualTo(CollectOutcome.Collected));
            long units = s.Ledger.GetUnits(id);
            var quote = s.QuotePayout(units, RecycleChannel.Capsule);
            long credits = s.Wallet.Credits, fuel = s.Wallet.Fuel;
            var r = s.RecycleCarried();
            Assert.That(r.Success, Is.True);
            Assert.That(s.Wallet.Credits - credits, Is.EqualTo(quote.Credits));
            Assert.That(s.Wallet.Fuel - fuel, Is.EqualTo(quote.Fuel));

            long afterCredits = s.Wallet.Credits;
            Install(s, "mod_separator");
            Assert.That(s.Wallet.Credits, Is.EqualTo(afterCredits), "installing pays nothing for units recycled before");
            Assert.That(s.CheckInvariants(out string p), Is.True, p);
        }

        [Test]
        public void Chamber_SpeedsUpTheStation()
        {
            var s = NewSession();
            Install(s, "mod_chamber");
            Assert.That(s.TryPlaceStation(0), Is.EqualTo(EquipmentOutcome.Ok));
            float with = s.StationRate;
            s.SetModuleCatalog(new ProcessingModuleCatalog()); // no modules known: the chamber is gone
            float without = s.StationRate;
            Assert.That(with, Is.EqualTo(without * 1.4f).Within(0.01f));
        }

        [Test]
        public void Modules_SurviveSaveAndLoad_AndUnknownIdsAreDropped()
        {
            var s = NewSession();
            Install(s, "mod_condenser");
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "0.5.0"));
            Assert.That(text, Does.Contain("modules=mod_condenser"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.IsModuleInstalled("mod_condenser"), Is.True);
            Assert.That(r.ModuleFuelPercent, Is.EqualTo(15));

            data.EquipmentRecords.RemoveAll(l => l.StartsWith("modules="));
            data.EquipmentRecords.Add("modules=mod_condenser;mod_from_the_future");
            var r2 = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out error);
            Assert.That(r2, Is.Not.Null, error);
            Assert.That(r2.InstalledModuleCount, Is.EqualTo(1));
        }
    }
}
