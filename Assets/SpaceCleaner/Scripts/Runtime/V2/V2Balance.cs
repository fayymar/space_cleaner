using SpaceCleaner.Core.V2;
using SpaceCleaner.Core.V2.Sim;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Presentation constants of the V2 Unity layer that must agree with the economy model (V2SimConfig): the same
    /// per-category hand difficulty and tool act times are used by the simulator and by the game, from one source.
    /// </summary>
    public static class V2Balance
    {
        private static readonly V2SimConfig Sim = new V2SimConfig();

        /// <summary>Rare count of a new run: owner decision 21.12.2026, exactly 750 (one source: the Core world config).</summary>
        public const int RareCount = V2WorldConfig.DefaultRareCount;

        public const float AimRange = 40f;
        public const float InteractRange = 3.2f;
        public const float CutterRange = 7f;

        /// <summary>Extra seconds the Robo Hand needs to take apart a whole piece of a category (pro rata for a partial load).</summary>
        public static double HandDifficultySec(V2Category c) => Sim.HandDifficultySec[(int)c];

        public static double MagnetActSec => Sim.MagnetActSec;
        public static double MagnetLps => Sim.MagnetLps;
        public static double GravityActSec => Sim.GravityActSec;
        public static double GravityLps => Sim.GravityLps;
    }
}
