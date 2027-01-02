using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// The three sectors in the scene: the course map in the hall and the flight of the ship. The rules (what is open, what comes
    /// along) are <see cref="V2SectorTravel"/> in the Core; here is the short blackout that hides the change of the field.
    /// </summary>
    public sealed partial class V2Root
    {
        public const float FlightSeconds = 4.5f;
        private const float FadeSeconds = 0.9f;

        private float _flightTime;
        private int _flightTo;
        private bool _flightSwitched;
        private int _openSectors;
        private int _cleanAnnounced = -1;

        /// <summary>The course map is on the screen (opened at the course table).</summary>
        public bool MapOpen { get; private set; }

        /// <summary>The ship is under way; the picture is dark while the field changes.</summary>
        public bool Flying { get; private set; }

        public int FlightSector => _flightTo;

        /// <summary>0 = clear picture, 1 = black.</summary>
        public float FlightFade => !Flying ? 0f : Mathf.Clamp01(Mathf.Min(_flightTime, FlightSeconds - _flightTime) / FadeSeconds);

        public void SetMapOpen(bool open)
        {
            if (open == MapOpen || (open && IsModalOpen))
            {
                return;
            }

            MapOpen = open;
            Play(open ? SfxKind.PdaOpen : SfxKind.PdaClose, 0.6f);
            ApplyTimeScale();
        }

        /// <summary>The "Fly there" button. Only from inside the ship, to an open sector, and not once the way home is taken.</summary>
        public bool TryFlyTo(int sector)
        {
            if (Flying || CutsceneRunning || !PlayerInAir || Game.Sectors == null || sector == Game.CurrentSector || !Game.IsSectorOpen(sector))
            {
                Play(SfxKind.Denied);
                return false;
            }

            MapOpen = false;
            Flying = true;
            _flightTo = sector;
            _flightTime = 0f;
            _flightSwitched = false;
            StopTools();
            Play(SfxKind.HatchMotor, 0.8f);
            ApplyTimeScale();
            return true;
        }

        private void TickSectorFlight(float dt)
        {
            if (!Flying)
            {
                return;
            }

            _flightTime += Mathf.Min(dt, 0.1f); // a long frame must not skip the dark part
            if (!_flightSwitched && _flightTime >= FlightSeconds * 0.5f)
            {
                _flightSwitched = true;
                SwitchSector(_flightTo);
            }

            if (_flightTime >= FlightSeconds)
            {
                Flying = false;
                _messages.Post(V2Text.SectorArrived(_flightTo), false, 6f);
                Play(SfxKind.HatchLock, 0.7f);
                ApplyTimeScale();
            }
        }

        /// <summary>"Sector open" and "sector clean" are outdated once the ship flies or the next one opens.</summary>
        private void ClearSectorNews()
        {
            for (int s = 0; s < V2SectorMap.Count; s++)
            {
                _messages.Remove(V2Text.SectorOpened(s));
                _messages.Remove(V2Text.SectorClean(s));
                _messages.Remove(V2Text.SectorArrived(s));
            }
        }

        private void SwitchSector(int sector)
        {
            ClearSectorNews();
            _later.Clear();
            if (fieldView != null)
            {
                fieldView.LeaveSector();
            }

            if (!V2SectorTravel.TryGo(Game, Field, Fleet, Containers, sector))
            {
                Debug.LogWarning("[V2] the flight to sector " + sector + " was refused by the run");
            }

            _openSectors = CountOpenSectors(); // no "sector open" on arrival for the sector the ship has just flown to

            if (fieldView != null)
            {
                fieldView.EnterSector();
            }

            Remaining = new V2Remaining(this);
            _autosave = AutosaveSeconds;
            Save();
        }

        private void ResetSectorState()
        {
            MapOpen = false;
            Flying = false;
            _openSectors = CountOpenSectors();
            _cleanAnnounced = -1;
        }

        private int CountOpenSectors()
        {
            int n = 0;
            while (Game.Sectors != null && n < V2SectorMap.Count && Game.IsSectorOpen(n))
            {
                n++;
            }

            return n;
        }

        /// <summary>One message when a sector opens and one when the current one is clean while others are not.</summary>
        private void TickSectorNews()
        {
            if (Game.Sectors == null || Flying)
            {
                return;
            }

            if (_openSectors < V2SectorMap.Count && Game.IsSectorOpen(_openSectors))
            {
                ClearSectorNews();
                _messages.Post(V2Text.SectorOpened(_openSectors), true, 12f);
                Play(SfxKind.Radio, 0.6f);
                _openSectors = CountOpenSectors();
            }

            int here = Game.CurrentSector;
            if (_cleanAnnounced != here && Game.SectorShare(here) >= 1 && Game.Ledger.RemainingOriginals > 0)
            {
                _cleanAnnounced = here;
                _messages.Post(V2Text.SectorClean(here), true, 12f);
            }
        }
    }
}
