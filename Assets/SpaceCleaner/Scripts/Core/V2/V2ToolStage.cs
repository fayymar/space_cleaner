namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// How far a tool is upgraded, in three visible steps: bought, at least half of its upgrades, all of them. Only the look of
    /// the tool in the hands depends on it.
    /// </summary>
    public static class V2ToolStage
    {
        public const int Bought = 1, Half = 2, Full = 3;

        /// <summary>Shop line of the tool, null for the bare hands.</summary>
        public static string IdOf(V2Tool tool)
        {
            switch (tool)
            {
                case V2Tool.Gravity: return "gravity";
                case V2Tool.Net: return "net";
                case V2Tool.Graviton: return "graviton";
                case V2Tool.Phase: return "phase";
                case V2Tool.Relay: return "relay";
                default: return null;
            }
        }

        /// <summary>0 = not bought. The first level of the tool's own line is the purchase; all the other levels are upgrades.</summary>
        public static int Of(V2ShopCatalog catalog, V2ShopState shop, V2Tool tool)
        {
            string id = IdOf(tool);
            if (id == null || shop.LevelOf(id) <= 0)
            {
                return 0;
            }

            int have = -1, all = -1;
            foreach (var item in catalog.Items)
            {
                if (item.Id == id || item.RequiresItem == id)
                {
                    have += shop.LevelOf(item.Id);
                    all += item.MaxLevel;
                }
            }

            return have >= all ? Full : have * 2 >= all ? Half : Bought;
        }
    }
}
