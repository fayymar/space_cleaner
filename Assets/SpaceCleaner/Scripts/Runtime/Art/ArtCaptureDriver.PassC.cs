using System.Collections;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass C acceptance frames (-sc-scenario fpc, optionally with -sc-variant Capsule_Exterior=S08 / Ship_Exterior=S10):
    /// the capsule outside and in its cabin (window, hatch), its stages I–IV, the docked capsule, the mother ship and its
    /// stages I–IV, the processing bay with 0 / 4 / 9 modules installed, and the walkable derelict pod "Kestrel-4" outside,
    /// dark with the helmet lamp, on emergency power and fully lit. Real frames of the build; the variant is in the file
    /// name tag the caller passes (-sc-capture folder per variant).
    /// </summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator PassC(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            yield return Frames(60);
            var cap = root.Capsule.transform;
            Vector3 c = cap.position;
            ExternalArtOverlay.SetEnabled(true);
            RedressVessels(root);
            LookFrom(root, c + cap.forward * 9.5f - cap.right * 8.5f + cap.up * 3.5f, c);
            yield return Frames(30);
            yield return Shot("fpc_01_capsule_front_left_" + tag);
            LookFrom(root, c + cap.forward * 2f + cap.right * 9f + cap.up * 2f, c);
            yield return Frames(20);
            yield return Shot("fpc_02_capsule_hatch_side_" + tag);
            LookFrom(root, c - cap.forward * 10f + cap.right * 4f + cap.up * 6f, c);
            yield return Frames(20);
            yield return Shot("fpc_03_capsule_rear_" + tag);

            var kit = CapsuleStageArt.Install(cap, root);
            for (int stage = 1; stage <= 4; stage++)
            {
                CapsuleStageArt.ForcedStage = stage;
                kit?.Refresh();
                LookFrom(root, c + cap.forward * 10f - cap.right * 11f + cap.up * 5f, c);
                yield return Frames(20);
                yield return Shot("fpc_04s" + stage + "_capsule_stage_" + tag);
            }

            CapsuleStageArt.ForcedStage = 0;
            kit?.Refresh();

            // cabin: the window and the hatch from inside
            root.Player.Teleport(root.SpawnPoint.position, cap.eulerAngles.y, 0f);
            yield return Frames(20);
            LookFrom(root, cap.TransformPoint(new Vector3(0f, 0.35f, -1.6f)), cap.TransformPoint(new Vector3(0f, 0.2f, 3.2f)));
            yield return Frames(20);
            yield return Shot("fpc_05_cabin_window_" + tag);
            LookFrom(root, cap.TransformPoint(new Vector3(-0.9f, 0.4f, -0.4f)), cap.TransformPoint(new Vector3(2f, -0.1f, -0.45f)));
            yield return Frames(20);
            yield return Shot("fpc_06_cabin_hatch_" + tag);

            // the mother ship
            root.StartAutopilotTo(GameRoot.ShipDestination);
            yield return WaitTravel(root);
            var ship = root.Ship.transform;
            Vector3 docked = root.Capsule.transform.position;
            LookFrom(root, ship.TransformPoint(new Vector3(-9f, 5.5f, -20f)), docked);
            yield return Frames(25);
            yield return Shot("fpc_07_docked_" + tag);
            LookFrom(root, ship.TransformPoint(new Vector3(-55f, 25f, -60f)), ship.position);
            yield return Frames(20);
            yield return Shot("fpc_08_ship_far_" + tag);

            var shipKit = ShipStageArt.Install(ship, root);
            for (int stage = 1; stage <= 4; stage++)
            {
                ShipStageArt.ForcedStage = stage;
                shipKit?.Refresh();
                LookFrom(root, ship.TransformPoint(new Vector3(-75f, 38f, -55f)), ship.TransformPoint(new Vector3(0f, 4f, 12f)));
                yield return Frames(20);
                yield return Shot("fpc_09s" + stage + "_ship_stage_" + tag);
                LookFrom(root, ship.TransformPoint(new Vector3(70f, -8f, 30f)), ship.TransformPoint(new Vector3(0f, 2f, 8f)));
                yield return Frames(15);
                yield return Shot("fpc_09s" + stage + "_ship_stage_side_" + tag);
            }

            ShipStageArt.ForcedStage = 0;
            shipKit?.Refresh();

            // processing bay (proposal): nothing, 4 and all 9 modules
            var bay = ProcessingBayView.Install(ship, root);
            foreach (int n in new[] { 0, 4, 9 })
            {
                ProcessingBayView.ForcedCount = n;
                bay?.Refresh();
                LookFrom(root, ship.TransformPoint(new Vector3(-26f, -18f, -14f)), ship.TransformPoint(ProcessingBayView.DeckCentre));
                yield return Frames(20);
                yield return Shot("fpc_10_bay_" + n + "_" + tag);
            }

            LookFrom(root, ship.TransformPoint(new Vector3(18f, -14f, 30f)), ship.TransformPoint(ProcessingBayView.DeckCentre));
            yield return Frames(15);
            yield return Shot("fpc_10_bay_9b_" + tag);
            ProcessingBayView.ForcedCount = -1;
            bay?.Refresh();

            var hall = ship.Find("Hall");
            if (hall != null)
            {
                LookFrom(root, ship.TransformPoint(new Vector3(-5f, 1.7f, 2f)), ship.TransformPoint(new Vector3(3f, 1.7f, 14f)));
                yield return Frames(20);
                yield return Shot("fpc_11_hall_" + tag);
            }

            // the derelict pod "Kestrel-4", built next to the ship for the frames (the game builds it at its site)
            var site = root.Session.Exploration.FindSite("site_kestrel_pod");
            if (site != null)
            {
                var podRoot = new GameObject(site.Id + "_capture");
                podRoot.transform.position = ship.TransformPoint(new Vector3(-40f, 6f, -45f));
                podRoot.transform.rotation = Quaternion.Euler(12f, 35f, 8f);
                var pod = ExplorationPodBuilder.Build(site, podRoot.transform);
                var p = podRoot.transform;
                LookFrom(root, p.TransformPoint(new Vector3(7f, 3f, 9f)), p.position);
                yield return Frames(25);
                yield return Shot("fpc_12_pod_outside_" + tag);
                Vector3 eye = p.TransformPoint(new Vector3(0.3f, 0.3f, -2.2f));
                Vector3 look = p.TransformPoint(new Vector3(-0.2f, 0f, 2.8f));
                if (root.Flashlight != null) { root.Flashlight.SetOn(true); }
                LookFrom(root, eye, look);
                yield return Frames(20);
                yield return Shot("fpc_13_pod_dark_lamp_" + tag);
                if (root.Flashlight != null) { root.Flashlight.SetOn(false); }
                foreach (var l in pod.Emergency)
                {
                    l.enabled = true;
                }

                yield return Frames(15);
                yield return Shot("fpc_14_pod_emergency_" + tag);
                foreach (var l in pod.Emergency)
                {
                    l.enabled = false;
                }

                foreach (var l in pod.Cabin)
                {
                    l.enabled = true;
                }

                yield return Frames(15);
                yield return Shot("fpc_15_pod_lit_" + tag);
                LookFrom(root, p.TransformPoint(new Vector3(0.5f, 0.2f, 1.5f)), p.TransformPoint(new Vector3(2.5f, -0.2f, -0.45f)));
                yield return Frames(15);
                yield return Shot("fpc_16_pod_torn_hatch_" + tag);
                Object.Destroy(podRoot);
            }
        }
    }
}
