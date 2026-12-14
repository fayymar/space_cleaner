using System.Collections;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M13 acceptance shots from the built game: every hand tool in use, the industrial equipment, the screens.</summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator M13(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            var s = root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 5_000_000);
            s.DebugCompleteAllResearch();
            foreach (var u in s.Balance.Upgrades)
            {
                BuyWithPrerequisites(s, u.Id);
            }

            yield return Frames(30);

            // ---- the ship: shop tabs, equipment terminal, loadout and automation screens
            root.StartAutopilotTo(GameRoot.ShipDestination);
            yield return WaitTravel(root);
            var ship = root.Ship.transform;
            LookFrom(root, ship.TransformPoint(new Vector3(-4.6f, 1.75f, 4.2f)), ship.TransformPoint(ShipFacilities.EquipmentTerminalLocal + new Vector3(0f, 1.3f, 0f)));
            yield return Frames(40);
            yield return Shot("m13_00_equipment_terminal_" + tag);
            var view = FindFirstObjectByType<HudView>();
            root.SetShopOpen(true);
            foreach (int tab in new[] { 1, 5, 2, 6 })
            {
                if (view != null)
                {
                    view.ShopTab = tab;
                }

                yield return Shot("m13_01_shop_tab" + tab + "_" + tag);
            }

            root.SetShopOpen(false);
            s.TrySetLoadoutSlot(0, ToolKind.Winch);
            s.TrySetLoadoutSlot(1, ToolKind.GravityCollector);
            s.TrySetLoadoutSlot(2, ToolKind.CaptureNet);
            root.EquipmentTab = 0;
            root.SetEquipmentOpen(true);
            yield return Shot("m13_02_loadout_" + tag);

            // equipment at work in the landing zone before the automation screen is shown with live numbers
            s.TryPlaceStation(0);
            s.TryAssignVessel(0, new Float3(-20f, 0f, 45f));
            s.TryAssignHaulers(0, true);
            s.TryAssignDismantlers(0);
            root.SetEquipmentOpen(false);

            // ---- the landing zone (the container comes along with the capsule)
            root.StartAutopilotTo(0);
            yield return WaitTravel(root);
            yield return Frames(30);
            var cap = root.Capsule.transform;

            // beacon over a cluster
            Vector3 cluster = DenseSpot(root);
            LookFrom(root, cluster + new Vector3(0f, 2f, -14f), cluster);
            s.TryDeployBeacon(0, cluster.ToFloat3());
            s.TickEquipment(30, true);
            yield return new WaitForSeconds(3f);
            LookFrom(root, cluster + new Vector3(6f, 4f, -16f), cluster);
            yield return Frames(30);
            yield return Shot("m13_10_beacon_gathering_" + tag);

            // gravity collector: hold the trigger at a cluster
            yield return Select(root, 3);
            Vector3 spot = DenseSpot(root);
            LookFrom(root, spot + new Vector3(0f, 1f, -16f), spot);
            yield return Frames(20);
            yield return Shot("m13_20_gravity_idle_" + tag);
            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
            yield return new WaitForSeconds(1.6f);
            yield return Shot("m13_21_gravity_stream_" + tag);
            yield return new WaitForSeconds(1.2f);
            yield return Shot("m13_22_gravity_stream_late_" + tag);
            _input.Held = default;
            yield return Frames(10);

            // capture net: preview, flight, return with the bundle
            yield return Select(root, 4);
            spot = DenseSpot(root);
            LookFrom(root, spot + new Vector3(2f, 2f, -20f), spot);
            yield return Frames(30);
            yield return Shot("m13_30_net_preview_" + tag);
            _input.Press(new PlayerInputFrame { PrimaryPressed = true });
            yield return new WaitForSeconds(0.35f);
            yield return Shot("m13_31_net_flight_" + tag);
            yield return new WaitForSeconds(0.9f);
            var net = root.Tools.Module<NetTool>();
            Debug.Log("[ArtCapture] net busy=" + (net != null && net.IsBusy) + " bundle=" + (net != null ? net.BundleCount : -1));
            yield return Shot("m13_32_net_returning_" + tag);
            yield return new WaitForSeconds(2.5f);

            // winch: a heavy piece, hooked and reeled
            yield return Select(root, 2);
            var heavy = HeavyPiece(root, cap.position);
            if (heavy != null)
            {
                LookFrom(root, heavy.transform.position + new Vector3(3f, 1.5f, -12f), heavy.transform.position);
                yield return Frames(20);
                yield return Shot("m13_40_winch_aim_" + tag);
                var aimed = root.Tools.AimAt(50f, 0.25f, out Vector3 aimPoint);
                Debug.Log("[ArtCapture] winch aim=" + (aimed != null ? aimed.name : "null") + " at " + aimPoint + " piece at " + heavy.transform.position
                          + " selected=" + s.SelectedTool + " can=" + s.CanWinchPiece(heavy.DebrisId) + " current=" + (root.Tools.Current != null ? root.Tools.Current.Kind.ToString() : "none")
                          + " oxygenZone=" + root.PlayerInOxygenZone);
                _input.Held = new PlayerInputFrame { PrimaryHeld = true };
                yield return new WaitForSeconds(0.5f);
                _input.Held = default;
                yield return new WaitForSeconds(0.6f);
                _input.Held = new PlayerInputFrame { PrimaryHeld = true };
                yield return new WaitForSeconds(0.8f);
                var w = root.Tools.Module<WinchTool>();
                Debug.Log("[ArtCapture] winch hooked=" + (w != null && w.IsHooked) + " length=" + (w != null ? w.CableLength : -1f) + " piece=" + heavy.DebrisId
                          + " units=" + s.LandingUnitsOf(heavy.DebrisId));
                yield return Shot("m13_41_winch_reeling_" + tag);
                _input.Held = default;
                _input.Press(new PlayerInputFrame { SecondaryPressed = true });
                yield return new WaitForSeconds(2f); // the harpoon comes back and the winch cools down
            }

            // container on the cable
            var ind = root.Industry;
            if (ind != null && ind.Container != null)
            {
                var c = ind.Container.transform;
                LookFrom(root, c.position + new Vector3(-3f, 1.2f, -6f), c.position);
                yield return Frames(30);
                yield return Shot("m13_50_container_" + tag);
                _input.Held = new PlayerInputFrame { PrimaryHeld = true };
                yield return new WaitForSeconds(0.5f);
                _input.Held = default;
                yield return new WaitForSeconds(0.8f);
                _input.Held = new PlayerInputFrame { Move = new Vector2(0f, -1f) };
                yield return new WaitForSeconds(1.5f);
                _input.Held = default;
                var w2 = root.Tools.Module<WinchTool>();
                Debug.Log("[ArtCapture] towing=" + (w2 != null && w2.IsTowingContainer) + " feeding=" + s.ContainerFeedsNow);
                yield return Shot("m13_51_container_towed_" + tag);
            }

            // automation from up close: station, vessel, drones
            s.TickEquipment(40, true);
            if (ind != null && ind.StationObject != null)
            {
                var st = ind.StationObject.transform;
                LookFrom(root, st.TransformPoint(new Vector3(30f, 18f, 70f)), st.position);
                yield return Frames(60);
                yield return Shot("m13_60_station_" + tag);
            }

            if (ind != null && ind.VesselObject != null && ind.VesselObject.activeSelf)
            {
                var v = ind.VesselObject.transform;
                LookFrom(root, v.TransformPoint(new Vector3(60f, 25f, 90f)), v.position);
                yield return Frames(60);
                yield return Shot("m13_70_vessel_" + tag);
            }

            LookFrom(root, cap.position + new Vector3(10f, 8f, -18f), cap.position + new Vector3(0f, 0f, 20f));
            yield return new WaitForSeconds(4f);
            yield return Shot("m13_80_drones_" + tag);

            // back to the ship for the second loadout (shredder) and the live automation screen
            root.StartAutopilotTo(GameRoot.ShipDestination);
            yield return WaitTravel(root);
            s.TrySetLoadoutSlot(2, ToolKind.Shredder);
            root.EquipmentTab = 1;
            root.SetEquipmentOpen(true);
            yield return Shot("m13_03_automation_" + tag);
            root.SetEquipmentOpen(false);
            root.StartAutopilotTo(0);
            yield return WaitTravel(root);
            yield return Select(root, 4);
            var big = HeavyPiece(root, root.Capsule.transform.position);
            if (big != null)
            {
                LookFrom(root, big.transform.position + (root.Capsule.transform.position - big.transform.position).normalized * 3.5f + Vector3.up * 0.6f, big.transform.position);
                yield return Frames(20);
                _input.Held = new PlayerInputFrame { PrimaryHeld = true };
                yield return new WaitForSeconds(0.6f);
                yield return Shot("m13_90_shredder_" + tag);
                _input.Held = default;
            }

            yield return Frames(10);
        }

        private IEnumerator Select(GameRoot root, int key)
        {
            _input.Press(new PlayerInputFrame { ToolSlotPressed = key });
            yield return new WaitForSeconds(0.9f); // the old tool lowers, the new one comes up
        }

        private static void BuyWithPrerequisites(GameSession s, string id)
        {
            var def = s.Balance.FindUpgrade(id);
            if (def == null || s.Upgrades.IsOwned(id))
            {
                return;
            }

            if (!string.IsNullOrEmpty(def.RequiresUpgradeId))
            {
                BuyWithPrerequisites(s, def.RequiresUpgradeId);
            }

            s.TryPurchaseUpgrade(id);
        }

        /// <summary>The landing-zone piece with the most free neighbours within 6 m (a cluster to aim at).</summary>
        private static Vector3 DenseSpot(GameRoot root)
        {
            Vector3 best = Vector3.forward * 30f;
            int bestN = -1;
            foreach (var p in root.Field.Pieces)
            {
                if (p == null || !p.gameObject.activeSelf || root.Session.Ledger.GetLocation(p.DebrisId) != DebrisLocation.World)
                {
                    continue;
                }

                int n = 0;
                foreach (var q in root.Field.Pieces)
                {
                    if (q != null && q.gameObject.activeSelf && (q.transform.position - p.transform.position).sqrMagnitude < 36f)
                    {
                        n++;
                    }
                }

                if (n > bestN)
                {
                    bestN = n;
                    best = p.transform.position;
                }
            }

            return best;
        }

        private static DebrisPiece HeavyPiece(GameRoot root, Vector3 near)
        {
            DebrisPiece best = null;
            float bestD = float.MaxValue;
            var s = root.Session;
            foreach (var p in root.Field.Pieces)
            {
                if (p == null || !p.gameObject.activeSelf || s.Ledger.GetLocation(p.DebrisId) != DebrisLocation.World
                    || s.LandingUnitsOf(p.DebrisId) < s.Equip.Winch.MinTargetUnits || s.ReservedBy(p.DebrisId) != ReservationOwner.None)
                {
                    continue;
                }

                float d = (p.transform.position - near).sqrMagnitude;
                if (d < bestD && d > 64f)
                {
                    best = p;
                    bestD = d;
                }
            }

            return best;
        }
    }
}
