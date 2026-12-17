using System.Collections;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art Delivery V1 wave C acceptance shots (-sc-scenario artv1c): the capsule at development stages I-IV (board 08)
    /// from three sides at the debris field, the real stage of the fresh save, stage IV docked side-on at the mother ship
    /// (no clipping into the corridor tube) and from the cabin, plus the frame cost of the stage IV kit. Stages are forced
    /// with <see cref="CapsuleStageArt.ForcedStage"/> (visual only, the save is a throw-away one).
    /// </summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator ArtV1C(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            yield return Frames(60);
            string report = System.IO.Path.Combine(_dir, "artv1c_report.txt");
            var kit = root.StageArt;
            System.IO.File.AppendAllText(report, "[ArtV1C] " + tag + " kit installed " + (kit != null) + ", save stage " + root.Session.CapsuleStage +
                                                 ", shown " + (kit != null ? kit.ShownStage : 0) + System.Environment.NewLine);

            var cap = root.Capsule.transform;
            Vector3 c = cap.position;
            var views = new[]
            {
                ("front_left", c + cap.forward * 8.5f - cap.right * 7.5f + cap.up * 3.2f),
                ("rear_left", c - cap.forward * 7.5f - cap.right * 8f + cap.up * 2.2f),
                ("top_right", c + cap.forward * 3f + cap.right * 6.5f + cap.up * 7.5f),
            };
            for (int stage = 1; stage <= 4; stage++)
            {
                CapsuleStageArt.ForcedStage = stage;
                if (kit != null)
                {
                    kit.Refresh();
                }

                foreach (var (name, eye) in views)
                {
                    LookFrom(root, eye, c);
                    yield return Frames(25);
                    yield return Shot("artv1c_s" + stage + "_" + name + "_" + tag);
                }
            }

            // frame cost: same view, stage I vs stage IV, uncapped, 3 rounds
            int vsync = QualitySettings.vSyncCount, target = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var bare = new FrameSample();
            var full = new FrameSample();
            LookFrom(root, views[0].Item2, c);
            for (int round = 0; round < 3; round++)
            {
                CapsuleStageArt.ForcedStage = 1;
                if (kit != null) kit.Refresh();
                yield return Frames(30);
                yield return bare.Collect(300);
                CapsuleStageArt.ForcedStage = 4;
                if (kit != null) kit.Refresh();
                yield return Frames(30);
                yield return full.Collect(300);
            }

            QualitySettings.vSyncCount = vsync;
            Application.targetFrameRate = target;
            string line = "[ArtV1CPerf] " + tag + " capsule in view, stage I " + bare + " | stage IV " + full;
            Debug.Log(line);
            System.IO.File.AppendAllText(System.IO.Path.Combine(_dir, "artv1_perf.txt"), line + System.Environment.NewLine);

            // stage IV from the cabin (window view must stay clear)
            CapsuleStageArt.ForcedStage = 4;
            if (kit != null) kit.Refresh();
            root.Player.Teleport(root.SpawnPoint.position, cap.eulerAngles.y, 0f);
            yield return Frames(20);
            LookFrom(root, cap.TransformPoint(new Vector3(0f, 0.35f, 0.6f)), cap.TransformPoint(new Vector3(0f, 0.2f, 12f)));
            yield return Frames(20);
            yield return Shot("artv1c_s4_cabin_" + tag);

            // stage IV docked side-on at the mother ship: kit side away from the corridor tube, nothing inside it
            root.Player.Teleport(root.SpawnPoint.position, cap.eulerAngles.y, 0f);
            root.StartAutopilotTo(GameRoot.ShipDestination);
            yield return WaitTravel(root);
            var ship = root.Ship.transform;
            Vector3 docked = root.Capsule.transform.position;
            LookFrom(root, ship.TransformPoint(new Vector3(-7.5f, 4.5f, -17f)), docked);
            yield return Frames(30);
            yield return Shot("artv1c_s4_docked_" + tag);
            LookFrom(root, ship.TransformPoint(new Vector3(6.5f, 3.2f, -9.5f)), ship.TransformPoint(new Vector3(0f, 1.2f, -8.6f)));
            yield return Frames(30);
            yield return Shot("artv1c_s4_docked_tube_" + tag);

            CapsuleStageArt.ForcedStage = 0;
            if (kit != null) kit.Refresh();
            System.IO.File.AppendAllText(report, "[ArtV1C] " + tag + " after reset shown " + (kit != null ? kit.ShownStage : 0) + System.Environment.NewLine);
        }
    }
}
