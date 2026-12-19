using System.Collections;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Selected External Assets wave B acceptance frames (-sc-scenario selwb): old/new studio rows for every non-debris
    /// overlay family (capsule, ship, gear, drones, station, vessel, wrecks), then the vessels in context: the capsule from
    /// three sides at the debris field, the cabin (console, seat, hatch, incinerator), the capsule docked at the mother ship,
    /// the ship from outside and its hall (crates, terminal). Each context view is shot with the overlay ON and OFF
    /// (suffix _new / _old) so the owner compares exactly what the game shows. Real Unity frames of the build.
    /// </summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator SelWaveB(GameRoot root, string tag)
        {
            yield return SelWave(root, tag, id => !id.StartsWith("af_debris"));
            string report = System.IO.Path.Combine(_dir, "selwb_report.txt");
            var cap = root.Capsule.transform;
            Vector3 c = cap.position;

            yield return BothWays(root, "selwb_01_capsule_front_left_" + tag, c + cap.forward * 9.5f - cap.right * 8.5f + cap.up * 3.5f, c);
            yield return BothWays(root, "selwb_02_capsule_rear_left_" + tag, c - cap.forward * 9f - cap.right * 8.5f + cap.up * 2.5f, c);
            yield return BothWays(root, "selwb_03_capsule_top_right_" + tag, c + cap.forward * 3f + cap.right * 7.5f + cap.up * 8.5f, c);

            // development stages I-IV (kits of ready-made parts on the hull), same view each, overlay on only
            var kit = CapsuleStageArt.Install(cap, root); // the views above re-dressed the capsule: install the kits again
            System.IO.File.AppendAllText(report, "[SelWaveB] " + tag + " stage kits installed " + (kit != null) + System.Environment.NewLine);
            for (int stage = 1; stage <= 4; stage++)
            {
                CapsuleStageArt.ForcedStage = stage;
                if (kit != null)
                {
                    kit.Refresh();
                }

                LookFrom(root, c + cap.forward * 10f - cap.right * 11f + cap.up * 5f, c);
                yield return Frames(25);
                yield return Shot("selwb_02s" + stage + "_capsule_stage_" + tag);
            }

            CapsuleStageArt.ForcedStage = 0;
            if (kit != null)
            {
                kit.Refresh();
            }

            // cabin: looking forward at the console, back at the hatch, sideways at the incinerator and the seat
            root.Player.Teleport(root.SpawnPoint.position, cap.eulerAngles.y, 0f);
            yield return Frames(20);
            yield return BothWays(root, "selwb_04_cabin_forward_" + tag, cap.TransformPoint(new Vector3(0f, 0.35f, -1.6f)), cap.TransformPoint(new Vector3(0f, 0.1f, 3f)));
            yield return BothWays(root, "selwb_05_cabin_back_" + tag, cap.TransformPoint(new Vector3(0f, 0.45f, 1.6f)), cap.TransformPoint(new Vector3(0f, 0f, -3f)));
            yield return BothWays(root, "selwb_06_cabin_left_" + tag, cap.TransformPoint(new Vector3(0.9f, 0.4f, 0f)), cap.TransformPoint(new Vector3(-2f, -0.2f, -0.4f)));
            yield return BothWays(root, "selwb_07_cabin_right_" + tag, cap.TransformPoint(new Vector3(-0.9f, 0.4f, 0f)), cap.TransformPoint(new Vector3(2f, -0.2f, -0.4f)));

            // the mother ship: fly there, then outside and inside views
            root.StartAutopilotTo(GameRoot.ShipDestination);
            yield return WaitTravel(root);
            var ship = root.Ship.transform;
            Vector3 docked = root.Capsule.transform.position;
            yield return BothWays(root, "selwb_08_docked_" + tag, ship.TransformPoint(new Vector3(-9f, 5.5f, -20f)), docked);
            yield return BothWays(root, "selwb_09_ship_far_" + tag, ship.TransformPoint(new Vector3(-55f, 25f, -60f)), ship.position);
            yield return BothWays(root, "selwb_10_ship_side_" + tag, ship.TransformPoint(new Vector3(70f, 10f, 5f)), ship.position);

            // mother ship development stages I-IV (kits of ready-made parts), overlay on only
            var shipKit = ShipStageArt.Install(ship, root);
            System.IO.File.AppendAllText(report, "[SelWaveB] " + tag + " ship stage kits installed " + (shipKit != null) + System.Environment.NewLine);
            for (int stage = 1; stage <= 4; stage++)
            {
                ShipStageArt.ForcedStage = stage;
                if (shipKit != null)
                {
                    shipKit.Refresh();
                }

                LookFrom(root, ship.TransformPoint(new Vector3(-75f, 38f, -55f)), ship.TransformPoint(new Vector3(0f, 4f, 12f)));
                yield return Frames(25);
                yield return Shot("selwb_10s" + stage + "_ship_stage_" + tag);
            }

            ShipStageArt.ForcedStage = 0;
            if (shipKit != null)
            {
                shipKit.Refresh();
            }
            var hall = ship.Find("Hall");
            if (hall != null)
            {
                // the hall is |x| < 8, y 0..6, z 0..16 in ship space (PrototypeWorldBuilder); its back wall (z = 0) has the windows
                yield return BothWays(root, "selwb_11_hall_a_" + tag, ship.TransformPoint(new Vector3(-5f, 1.7f, 2f)), ship.TransformPoint(new Vector3(3f, 1.7f, 14f)));
                yield return BothWays(root, "selwb_12_hall_b_" + tag, ship.TransformPoint(new Vector3(5f, 1.7f, 14f)), ship.TransformPoint(new Vector3(-3f, 1.5f, 2f)));
                yield return BothWays(root, "selwb_13_hall_window_" + tag, ship.TransformPoint(new Vector3(0f, 1.7f, 5f)), ship.TransformPoint(new Vector3(0f, 1.5f, -20f)));
            }

            System.IO.File.AppendAllText(report, "[SelWaveB] " + tag + " capsule " + cap.position + " ship " + ship.position + " hall " + (hall != null) + System.Environment.NewLine);
        }

        /// <summary>Same view twice: with the external overlay (_new) and without it (_old). Re-dresses the vessels each time.</summary>
        private IEnumerator BothWays(GameRoot root, string name, Vector3 eye, Vector3 target)
        {
            foreach (bool on in new[] { true, false })
            {
                ExternalArtOverlay.SetEnabled(on);
                RedressVessels(root);
                LookFrom(root, eye, target);
                yield return Frames(25);
                yield return Shot(name + (on ? "_new" : "_old"));
            }

            ExternalArtOverlay.SetEnabled(true);
            RedressVessels(root);
        }

        private static void RedressVessels(GameRoot root)
        {
            foreach (var t in new[] { root.Capsule != null ? root.Capsule.transform : null, root.Ship != null ? root.Ship.transform : null })
            {
                if (t == null)
                {
                    continue;
                }

                var old = t.Find(ArtDressing.ArtChildName);
                if (old != null)
                {
                    old.name = "ArtRemoved";
                    Object.DestroyImmediate(old.gameObject);
                }

                if (t == root.Capsule.transform)
                {
                    ArtDressing.DressCapsule(t);
                    CapsuleStageArt.Install(t, root);
                }
                else
                {
                    ArtDressing.DressShip(t);
                    ShipStageArt.Install(t, root);
                }
            }
        }
    }
}
