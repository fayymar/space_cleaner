namespace SpaceCleaner.Core.V2
{
    /// <summary>
    /// The player's tools in the order of the slots and of the progression (V2.4). The numbers are stored in saves (selected tool);
    /// V2.2 / V2.3 numbers are converted by <see cref="V2ToolRules.FromLegacy"/>.
    /// </summary>
    public enum V2Tool
    {
        Hands = 0,
        Gravity = 1,
        Net = 2,
        Graviton = 3,
        Phase = 4,
        Relay = 5,
    }

    /// <summary>What a tool can take, independent of where it is aimed (one rule for the hover prompt, the scanner and the tools).</summary>
    public readonly struct V2ToolReach
    {
        public readonly V2SizeClass MaxSize;

        public V2ToolReach(V2SizeClass maxSize)
        {
            MaxSize = maxSize;
        }
    }

    public enum V2TakeRefusal
    {
        None = 0,
        TooBig = 1,
    }

    /// <summary>
    /// The one rule for "can this tool take this object" (power limit and ledger state), shared by the hover prompt, the scanner
    /// highlight, the tools and the QA bot, so they can never disagree. Also the one table "which stat belongs to which tool".
    /// </summary>
    public static class V2ToolRules
    {
        public const int ToolCount = 6;

        public static V2TakeRefusal Refusal(in V2ToolReach reach, V2SizeClass size) => size > reach.MaxSize ? V2TakeRefusal.TooBig : V2TakeRefusal.None;

        public static bool Fits(in V2ToolReach reach, V2SizeClass size) => size <= reach.MaxSize;

        /// <summary>Fit plus ledger state: only free objects in the field (not reserved by a drone or another tool, not held).</summary>
        public static bool CanTake(in V2ToolReach reach, V2Ledger ledger, int piece) =>
            ledger.StateOf(piece) == V2PieceState.InWorld && Fits(reach, ledger.SizeOf(piece));

        public static bool Owned(V2Tool tool, V2StatBlock st)
        {
            switch (tool)
            {
                case V2Tool.Hands: return true;
                case V2Tool.Gravity: return st[V2Stat.GravityUnlocked] > 0;
                case V2Tool.Net: return st[V2Stat.NetUnlocked] > 0;
                case V2Tool.Graviton: return st[V2Stat.GravitonUnlocked] > 0;
                case V2Tool.Phase: return st[V2Stat.PhaseUnlocked] > 0;
                case V2Tool.Relay: return st[V2Stat.RelayUnlocked] > 0;
                default: return false;
            }
        }

        public static V2ToolReach ReachOf(V2Tool tool, V2StatBlock st)
        {
            switch (tool)
            {
                case V2Tool.Gravity: return new V2ToolReach(st.Size(V2Stat.GravityMaxSize));
                case V2Tool.Net: return new V2ToolReach(st.Size(V2Stat.NetMaxSize));
                case V2Tool.Graviton: return new V2ToolReach(st.Size(V2Stat.GravitonMaxSize));
                case V2Tool.Phase: return new V2ToolReach(st.Size(V2Stat.PhaseMaxSize));
                case V2Tool.Relay: return new V2ToolReach(st.Size(V2Stat.RelayMaxSize));
                default: return new V2ToolReach(st.Size(V2Stat.HandMaxSize));
            }
        }

        /// <summary>Gravity collector: seconds one object needs to reach the hands from <paramref name="distance"/> metres.</summary>
        public static double GravityPullSeconds(double distance, V2StatBlock st) => 0.2 + distance / st[V2Stat.GravityPullMps];

        /// <summary>
        /// Gravity collector: objects per second in a dense field (the pulled objects come from about 0.9 of the radius on average).
        /// </summary>
        public static double GravityPiecesPerSecond(V2StatBlock st) => st[V2Stat.GravityMaxPulled] / GravityPullSeconds(st[V2Stat.GravityRadiusM] * 0.9, st);

        /// <summary>Seconds of recharge after a use; 0 for the continuous tools.</summary>
        public static double CooldownOf(V2Tool tool, V2StatBlock st)
        {
            switch (tool)
            {
                case V2Tool.Hands: return st[V2Stat.HandCooldownSec];
                case V2Tool.Net: return st[V2Stat.NetCooldownSec];
                case V2Tool.Phase: return st[V2Stat.PhaseCooldownSec];
                case V2Tool.Relay: return st[V2Stat.RelayCooldownSec];
                default: return 0;
            }
        }

        /// <summary>Selected tool of a V2.2 / V2.3 save (0 hands, 1 magnet, 2 net, 3 gravity, 4 grabber) as a V2.4 tool.</summary>
        public static V2Tool FromLegacy(int tool) => tool == 2 ? V2Tool.Net : tool == 3 ? V2Tool.Graviton : V2Tool.Hands;
    }
}
