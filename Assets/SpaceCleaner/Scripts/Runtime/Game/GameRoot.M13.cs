using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M13: equipment glue of the scene. Ticks the industrial equipment, cycles tools with the mouse wheel, deploys
    /// beacons (B), takes the container along with the capsule, opens the ship's equipment / automation terminal and turns
    /// equipment events into a few short, merged messages (never one per piece).
    /// </summary>
    public sealed partial class GameRoot
    {
        /// <summary>Distance from the capsule within which a floating container travels along with it, metres.</summary>
        public const float ContainerTravelRadius = 60f;

        private IndustryView _industry;
        private bool _containerAboard;
        private long _stationUnitsSinceMessage;
        private float _stationMessageTimer;
        private int _gatheredSinceRedraw;

        public IndustryView Industry => _industry;

        /// <summary>The ship's equipment and automation terminal window is open.</summary>
        public bool EquipmentOpen { get; private set; }

        /// <summary>Which tab of the terminal: 0 = loadout, 1 = automation.</summary>
        public int EquipmentTab { get; set; }

        public void SetEquipmentOpen(bool open)
        {
            EquipmentOpen = open && !IsPaused && Session != null;
            if (EquipmentOpen)
            {
                InventoryOpen = false;
                NavigationOpen = false;
                ShopOpen = false;
                CloseJournalQuietly();
                Play(SfxKind.Click);
            }

            UpdateInputMode();
        }

        public void MarkFarDebrisDirty()
        {
            if (streamer != null)
            {
                streamer.MarkFarDirty();
            }
        }

        /// <summary>Collection by a tool that may feed the towed container (magnet, gravity collector).</summary>
        public CollectOutcome TryToolCollect(int debrisId)
        {
            if (Session == null)
            {
                return CollectOutcome.UnknownDebris;
            }

            var outcome = Session.TryCollectRouted(debrisId);
            if (outcome == CollectOutcome.SectorLocked)
            {
                PostLockedMessage(Session.SectorOf(debrisId));
            }

            return outcome;
        }

        /// <summary>The one looping tool sound of the tool in hand (everything else is silenced).</summary>
        public void SetToolLoop(SfxLoop loop)
        {
            if (sfx == null)
            {
                return;
            }

            foreach (SfxLoop l in System.Enum.GetValues(typeof(SfxLoop)))
            {
                if (l != SfxLoop.None)
                {
                    sfx.SetLoop(l, l == loop && !IsPaused);
                }
            }
        }


        // ---------------------------------------------------------------- session wiring

        private void SubscribeIndustry()
        {
            if (_industry == null)
            {
                _industry = IndustryView.Create(this);
            }

            Session.PieceGathered += OnPieceGathered;
            Session.StationProcessed += OnStationProcessed;
            Session.PieceShredded += OnPieceShredded;
            _containerAboard = false;
        }

        private void UnsubscribeIndustry()
        {
            if (Session == null)
            {
                return;
            }

            Session.PieceGathered -= OnPieceGathered;
            Session.StationProcessed -= OnStationProcessed;
            Session.PieceShredded -= OnPieceShredded;
        }

        private void OnPieceGathered(StoreKind store, int id)
        {
            _industry?.OnGathered(id);
            _gatheredSinceRedraw++;
        }

        private void OnStationProcessed(StationPayout payout)
        {
            _stationUnitsSinceMessage += payout.Units;
        }

        private void OnPieceShredded(int id)
        {
            ArtFx.Instance?.Flash(Tools != null ? Tools.MuzzlePosition : Vector3.zero, ArtFx.Amber, 0.5f, 0.1f);
        }

        // ---------------------------------------------------------------- per frame

        private void TickIndustryFrame(in PlayerInputFrame frame, float dt)
        {
            Session.TickEquipment(dt, !_traveling);

            // mouse wheel: next / previous tool among the hands and the loadout (owned ones only)
            if (frame.ToolScroll != 0 && !PlayerInOxygenZone)
            {
                CycleTool(frame.ToolScroll);
            }

            if (frame.DeployPressed)
            {
                TryDeployBeaconHere();
            }

            // one merged line about the station now and then, never a message per piece
            _stationMessageTimer -= dt;
            if (_stationUnitsSinceMessage > 0 && _stationMessageTimer <= 0f && Session.Station != null && CurrentSector == Session.Station.Sector)
            {
                PostMessage(UiText.StationProcessedBatch(_stationUnitsSinceMessage), false, 3f);
                _stationUnitsSinceMessage = 0;
                _stationMessageTimer = 30f;
            }
        }

        private void CycleTool(int direction)
        {
            int size = Session.HotbarSize;
            int current = 1;
            for (int k = 1; k <= size; k++)
            {
                if (Session.HotbarTool(k) == Session.SelectedTool && (k == 1 || Session.SelectedTool != ToolKind.Hands))
                {
                    current = k;
                    break;
                }
            }

            for (int step = 1; step <= size; step++)
            {
                int k = (current - 1 + direction * step % size + size * 2) % size + 1;
                var tool = Session.HotbarTool(k);
                if ((k == 1 || tool != ToolKind.Hands) && Session.OwnsTool(tool) && Session.TrySelectTool(tool))
                {
                    return;
                }
            }
        }

        private void TryDeployBeaconHere()
        {
            if (Session == null || player == null || PlayerInOxygenZone || _traveling)
            {
                return;
            }

            if (Session.BeaconCount <= 0)
            {
                PostMessage(UiText.BeaconNotOwned, false, 3f);
                Play(SfxKind.Denied);
                return;
            }

            int sector = CurrentSector;
            Vector3 at = player.Head.position + player.Head.forward * 4f;
            var outcome = sector >= 0 ? Session.TryDeployBeacon(sector, at.ToFloat3()) : EquipmentOutcome.InvalidTarget;
            if (outcome == EquipmentOutcome.Ok)
            {
                Play(SfxKind.Deploy);
                PostMessage(UiText.BeaconDeployed(Session.BeaconsAvailable), false, 3f);
            }
            else
            {
                PostMessage(UiText.BeaconRefused(outcome), false, 3f);
                Play(SfxKind.Denied);
            }
        }

        // ---------------------------------------------------------------- the container travels with the capsule

        private void OnTravelStarted(int target)
        {
            ClosePdaQuietly(); // M16
            var c = Session?.Container;
            if (c == null || capsule == null)
            {
                return;
            }

            // what is in the ship's bay, or floating close to the capsule, goes along (tools let go: the player is seated)
            bool close = c.Place == ContainerPlace.InSpace && _industry != null && _industry.Container != null
                         && Vector3.Distance(_industry.Container.transform.position, capsule.transform.position) <= ContainerTravelRadius;
            _containerAboard = c.Place == ContainerPlace.AtShip || close;
            if (_containerAboard)
            {
                Session.RecallContainer(); // aboard: hidden while flying, contents unchanged
            }
        }

        private void OnTravelArrived(int target)
        {
            if (!_containerAboard || Session?.Container == null || capsule == null)
            {
                return;
            }

            _containerAboard = false;
            if (target == ShipDestination)
            {
                return; // docked at the ship: the container waits in the bay
            }

            int sector = target < 0 ? 0 : target;
            Vector3 at = capsule.transform.position + capsule.transform.right * 6f + capsule.transform.up * 1.5f;
            if (Session.TryDeployContainer(sector, at.ToFloat3()) == EquipmentOutcome.Ok)
            {
                _industry?.PlaceContainer(at);
            }
        }
    }
}
