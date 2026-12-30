using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core.V2;

namespace SpaceCleaner.Tests.Core.V2
{
    /// <summary>The visible steps of a tool: bought, half upgraded, fully upgraded.</summary>
    public sealed class V2ToolStageTests
    {
        private static readonly V2Tool[] Tools = { V2Tool.Gravity, V2Tool.Net, V2Tool.Graviton, V2Tool.Phase, V2Tool.Relay };

        private static void Buy(V2ShopCatalog catalog, V2ShopState shop, string id)
        {
            var wallet = new V2Wallet();
            Assert.IsTrue(wallet.TryAdd(1_000_000_000L * V2Units.CreditCentsPerCredit));
            Assert.AreEqual(V2PurchaseResult.Ok, catalog.TryPurchase(id, shop, wallet), id);
        }

        [Test]
        public void EveryTool_GoesThroughAllThreeSteps_AndNeverBack()
        {
            var catalog = V2ShopCatalog.CreateDefault();
            foreach (var tool in Tools)
            {
                string id = V2ToolStage.IdOf(tool);
                var shop = new V2ShopState();
                Assert.AreEqual(0, V2ToolStage.Of(catalog, shop, tool), "not bought");
                var lines = catalog.Items.Where(x => x.Id == id || x.Id.StartsWith(id + "_")).ToList();
                Assert.AreEqual(4, lines.Count, id);
                int upgrades = lines.Sum(x => x.MaxLevel) - 1, bought = -1, last = 0;
                foreach (var line in lines)
                {
                    for (int level = 1; level <= line.MaxLevel; level++)
                    {
                        Buy(catalog, shop, line.Id);
                        bought++;
                        int stage = V2ToolStage.Of(catalog, shop, tool);
                        Assert.GreaterOrEqual(stage, last);
                        Assert.AreEqual(bought == upgrades ? 3 : bought * 2 >= upgrades ? 2 : 1, stage, id + " with " + bought + " of " + upgrades);
                        last = stage;
                    }
                }

                Assert.AreEqual(V2ToolStage.Full, last);
            }
        }

        [Test]
        public void UpgradesOfOneTool_DoNotChangeAnother()
        {
            var catalog = V2ShopCatalog.CreateDefault();
            var shop = new V2ShopState();
            foreach (var item in catalog.Items.Where(x => x.Id.StartsWith("graviton")))
            {
                for (int level = 1; level <= item.MaxLevel; level++)
                {
                    Buy(catalog, shop, item.Id);
                }
            }

            Buy(catalog, shop, "gravity");
            Assert.AreEqual(V2ToolStage.Full, V2ToolStage.Of(catalog, shop, V2Tool.Graviton));
            Assert.AreEqual(V2ToolStage.Bought, V2ToolStage.Of(catalog, shop, V2Tool.Gravity));
            Assert.AreEqual(0, V2ToolStage.Of(catalog, shop, V2Tool.Hands));
        }
    }
}
