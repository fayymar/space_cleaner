using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>
    /// M16 PDA game state: the catalogue mirrors the shop's own rule (<see cref="GameSession.CheckPurchase"/>),
    /// reading it never buys or charges, and favourites survive a save/load without touching anything else.
    /// </summary>
    public sealed class M16PdaTests
    {
        [Test]
        public void Catalogue_MirrorsTheShop_ForEveryItem_AndNeverBuys()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.Wallet.TryAdd(ResourceKind.Credits, 3_000);
            long credits = s.Wallet.Credits;
            int owned = s.Upgrades.Owned.Count;
            var list = new List<PdaCatalogEntry>();
            s.BuildPdaCatalog(list);

            // M18: the processing modules follow the shop items; each kind keeps its own purchase rule
            Assert.That(list.FindAll(e => !e.IsModule).Count, Is.EqualTo(s.Balance.Upgrades.Count), "every shop item is listed");
            Assert.That(list.FindAll(e => e.IsModule).Count, Is.EqualTo(s.ModuleCatalog.Modules.Count), "every processing module is listed");
            foreach (var e in list)
            {
                Assert.That(e.Status, Is.EqualTo(e.IsModule ? GameSession.ToCatalogStatus(s.CheckModule(e.Id)) : GameSession.ToCatalogStatus(s.CheckPurchase(e.Id))), e.Id);
                Assert.That(e.Level, Is.InRange(1, e.Levels), e.Id);
                if (e.Status == PdaItemStatus.NotEnoughCredits)
                {
                    Assert.That(e.MissingCredits, Is.EqualTo(e.Cost - s.Wallet.Credits), e.Id);
                }
            }

            Assert.That(s.Wallet.Credits, Is.EqualTo(credits), "the PDA never charges");
            Assert.That(s.Upgrades.Owned.Count, Is.EqualTo(owned), "the PDA never buys");
        }

        [Test]
        public void CheckPurchase_AgreesWithTryPurchase()
        {
            foreach (var u in GameBalance.CreatePrototypeDefaults().Upgrades)
            {
                var a = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
                a.Wallet.TryAdd(ResourceKind.Credits, 20_000);
                var predicted = a.CheckPurchase(u.Id);
                var actual = a.TryPurchaseUpgrade(u.Id);
                Assert.That(actual, Is.EqualTo(predicted), u.Id);
            }
        }

        [Test]
        public void Favourites_SurviveSaveAndLoad_UnknownIdsAreDropped()
        {
            var balance = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(balance);
            string first = balance.Upgrades[0].Id, last = balance.Upgrades[balance.Upgrades.Count - 1].Id;
            Assert.That(s.SetPdaFavorite(first, true), Is.True);
            Assert.That(s.SetPdaFavorite(last, true), Is.True);
            Assert.That(s.SetPdaFavorite("no_such_item", true), Is.False, "unknown ids are refused");
            Assert.That(s.PdaFavorites, Is.EqualTo(new[] { first, last }));

            var data = s.CreateSaveData(default, "0.3.1");
            data.PdaFavorites.Add("removed_from_config");
            string text = SaveSerializer.Serialize(data);
            Assert.That(SaveSerializer.TryDeserialize(text, out var loaded, out string error), Is.True, error);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), loaded, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.PdaFavorites, Is.EqualTo(new[] { first, last }), "kept in order; an id gone from the config is dropped");
            Assert.That(r.Wallet.Credits, Is.EqualTo(s.Wallet.Credits));

            r.SetPdaFavorite(first, false);
            Assert.That(r.IsPdaFavorite(first), Is.False);
        }

        [Test]
        public void OldSave_WithoutThePdaKey_LoadsWithNoFavourites()
        {
            // the frozen real save of data version 8 (written long before the PDA existed)
            System.IO.DirectoryInfo dir = null;
            foreach (string start in new[] { System.Environment.CurrentDirectory, System.AppContext.BaseDirectory })
            {
                dir = new System.IO.DirectoryInfo(start);
                while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "Assets", "SpaceCleaner")))
                {
                    dir = dir.Parent;
                }

                if (dir != null)
                {
                    break;
                }
            }

            Assert.That(dir, Is.Not.Null, "project root");
            string path = System.IO.Path.Combine(dir.FullName, "Assets", "SpaceCleaner", "Tests", "EditMode", "Fixtures", "save_v7_data8_graveyard_equipment.txt");
            string text = System.IO.File.ReadAllText(path);
            Assert.That(text, Does.Not.Contain("pda."), "the fixture predates the PDA");
            Assert.That(SaveSerializer.TryDeserialize(text, out var loaded, out string error), Is.True, error);
            Assert.That(loaded.PdaFavorites, Is.Empty);
            var config = BalanceMigration.Migrate(BalanceMigration.M8Defaults(), 8, new List<string>());
            var r = GameSession.TryRestore(config, loaded, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.PdaFavorites, Is.Empty);
        }

        [Test]
        public void PurchasableFavourites_ListsOnlyWhatTheShopWouldSell()
        {
            var balance = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(balance);
            var cheap = balance.Upgrades[0];
            s.SetPdaFavorite(cheap.Id, true);
            var list = new List<string>();
            s.PurchasableFavorites(list);
            bool sellable = s.CheckPurchase(cheap.Id) == PurchaseOutcome.Purchased;
            Assert.That(list.Contains(cheap.Id), Is.EqualTo(sellable));
            s.Wallet.TryAdd(ResourceKind.Credits, cheap.CostCredits + 10_000);
            s.PurchasableFavorites(list);
            Assert.That(list.Contains(cheap.Id), Is.EqualTo(s.CheckPurchase(cheap.Id) == PurchaseOutcome.Purchased));
        }
    }
}
