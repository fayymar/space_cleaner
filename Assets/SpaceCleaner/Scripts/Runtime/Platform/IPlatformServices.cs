using System.Collections.Generic;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M10: what the game needs from a store platform (Steam later). The game talks only to this interface,
    /// so the Steamworks SDK can be added in one class without touching gameplay. Nothing here is published
    /// or connected to any store: see docs/STEAM.md.
    /// </summary>
    public interface IPlatformServices
    {
        /// <summary>Short name for logs, e.g. "Offline" or "Steam".</summary>
        string Name { get; }

        /// <summary>True when the platform is running and accepts calls (Steam client started, user logged in).</summary>
        bool IsAvailable { get; }

        /// <summary>Unlocks an achievement by its API name. Unlocking twice is harmless.</summary>
        void UnlockAchievement(string id);

        bool IsAchievementUnlocked(string id);

        /// <summary>Achievements unlocked on this platform (for the debug panel and tests).</summary>
        IReadOnlyCollection<string> UnlockedAchievements { get; }

        /// <summary>
        /// Whether the platform synchronises the save folder itself (Steam Auto-Cloud does: it only needs the
        /// path in the Steamworks settings, no code). The game then just writes its usual save file.
        /// </summary>
        bool SyncsSaveFolder { get; }

        /// <summary>Called every frame (Steam needs its callbacks pumped).</summary>
        void Tick();

        void Shutdown();
    }
}
