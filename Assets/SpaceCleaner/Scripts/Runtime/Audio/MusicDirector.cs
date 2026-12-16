using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M17 adaptive music states (master plan §5).</summary>
    public enum MusicMood
    {
        Calm = 0,
        Exploration = 1,
        Industrial = 2,
        Abandoned = 3,
        Story = 4,
        Danger = 5,
        Return = 6,
    }

    /// <summary>
    /// M17: picks the music mood from the game state, by priority: danger (oxygen, storms) → story moments → back aboard →
    /// industry at work around the player → abandoned junkyards → exploring beyond the landing zone → calm cleaning.
    /// Calm states play in phrases with long rests; danger and story do not rest.
    /// </summary>
    public static class MusicDirector
    {
        public static MusicMood Choose(GameRoot root)
        {
            var s = root.Session;
            if (s == null)
            {
                return MusicMood.Calm;
            }

            var o2 = s.Oxygen.Status;
            if (!root.PlayerInOxygenZone && (o2 == OxygenStatus.Warning || o2 == OxygenStatus.Critical || o2 == OxygenStatus.Depleted))
            {
                return MusicMood.Danger;
            }

            if (root.EndingOpen || (root.Story != null && root.Story.PendingChoice != null && root.PdaOpen))
            {
                return MusicMood.Story;
            }

            if (root.PlayerInOxygenZone && s.CapsuleLocation == CapsuleLocation.MotherShip)
            {
                return MusicMood.Return;
            }

            int sector = root.CurrentSector;
            if ((s.Station != null && s.Station.Placed && s.Station.Sector == sector) || (s.Vessel != null && s.Vessel.Sector == sector && s.Vessel.Status == VesselStatus.Working))
            {
                return MusicMood.Industrial;
            }

            var layout = sector >= 0 && sector < s.SectorCount ? s.GetSectorLayout(sector) : null;
            string id = layout != null ? layout.Definition.Id ?? string.Empty : string.Empty;
            if (id.Contains("grave") || id.Contains("junk"))
            {
                return MusicMood.Abandoned;
            }

            return sector > 0 ? MusicMood.Exploration : MusicMood.Calm;
        }

        /// <summary>Moods that rest between phrases (no constant music).</summary>
        public static bool Rests(MusicMood mood) => mood != MusicMood.Danger && mood != MusicMood.Story;
    }
}
