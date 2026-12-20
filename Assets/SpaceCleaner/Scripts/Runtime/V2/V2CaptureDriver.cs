using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// QA capture for V2 builds: <c>-sc-v2-capture &lt;dir&gt; [-sc-v2-seed N] [-sc-v2-scenario name]</c>.
    /// Uses a temporary V2 profile (never the player's), skips the title, poses the player at fixed viewpoints, writes
    /// screenshots plus a frame-time line per pose, then quits. Real frames of the build, not concept art.
    /// </summary>
    public sealed class V2CaptureDriver : MonoBehaviour
    {
        private static string _dir;
        private static string _scenario = "slice";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-sc-v2-capture")
                {
                    _dir = args[i + 1];
                }
                else if (args[i] == "-sc-v2-seed" && ulong.TryParse(args[i + 1], out ulong s))
                {
                    V2Root.SeedOverride = s;
                }
                else if (args[i] == "-sc-v2-scenario")
                {
                    _scenario = args[i + 1];
                }
            }

            if (_dir == null)
            {
                return;
            }

            Directory.CreateDirectory(_dir);
            string profile = Path.Combine(_dir, "profile");
            if (Directory.Exists(profile))
            {
                Directory.Delete(profile, true);
            }

            V2Root.SaveDirectoryOverride = profile;
            V2Root.SkipTitle = true;
            V2Root.SeedOverride ??= 1UL;
            var go = new GameObject("V2CaptureDriver");
            DontDestroyOnLoad(go);
            go.AddComponent<V2CaptureDriver>();
        }

        private readonly StringBuilder _log = new StringBuilder();

        private IEnumerator Start()
        {
            V2Root root = null;
            for (int i = 0; i < 600 && root == null; i++)
            {
                root = V2Root.Active;
                yield return null;
            }

            if (root == null)
            {
                File.WriteAllText(Path.Combine(_dir, "error.txt"), "V2Root not found");
                Application.Quit(2);
                yield break;
            }

            for (int i = 0; i < 30; i++)
            {
                yield return null;
            }

            // uncapped, so the frame times below show the real cost (not the display refresh)
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var ship = Vector3.zero;
            LogShipBounds();
            yield return Shot(root, "00_ship_side", new Vector3(45f, 10f, 2f), -90f, 8f);
            yield return Shot(root, "01_hall", ship + V2WorldBuilder.SpawnLocal, 180f, 0f);
            yield return Shot(root, "02_airlock_out", new Vector3(0f, 1.6f, -6.5f), 180f, -4f);
            yield return Shot(root, "03_outside_furnace", new Vector3(1.5f, 2.6f, -14f), 28f, 2f);
            yield return Shot(root, "04_ship_from_field", new Vector3(-14f, 8f, -40f), 20f, 6f);
            yield return Shot(root, "05_ship_far", new Vector3(-60f, 25f, -90f), 33f, 10f);
            yield return Shot(root, "06_inside_field", V2Space.FieldOrigin + new Vector3(4f, 3f, -110f), 200f, -5f);
            yield return Shot(root, "07_field_edge_overview", new Vector3(-150f, 60f, -60f), 120f, 18f);
            yield return Shot(root, "08_field_deep", V2Space.FieldOrigin + new Vector3(30f, -20f, -250f), 20f, 0f);

            // HUD with a prompt: stand next to the nearest piece and aim at it
            int target = root.Field.Nearest(20f, 0f, 0f, 60f, id => root.IsVisible(id));
            if (target >= 0)
            {
                var tp = root.PositionOf(target);
                var eye = tp + new Vector3(0f, 0.4f, 2.0f);
                var dir = (tp - eye).normalized;
                float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                float pitch = -Mathf.Asin(dir.y) * Mathf.Rad2Deg;
                var from = eye - new Vector3(0f, PlayerController.EyeOffset, 0f); // Teleport places the body; the eyes are above it
                yield return Shot(root, "09_hud_aim_piece", from, yaw, pitch);
                _log.AppendLine("aim_target=" + target + " aim_piece=" + root.AimPiece + " aim_dist=" + root.AimDistance.ToString("0.00", CultureInfo.InvariantCulture)
                    + " near=" + root.FieldView.IsNear(target) + " head_fwd=" + root.Player.Head.forward + " to_target=" + dir);            }

            // the four rare finds, each seen from 3 m after a scanner pulse
            for (int r = 1; r <= 4; r++)
            {
                var rare = (SpaceCleaner.Core.V2.V2Rare)r;
                int id = root.Field.Nearest(40f, 0f, 0f, 400f, p => root.Game.Specs[p].Rare == rare && root.IsVisible(p));
                if (id < 0)
                {
                    continue;
                }

                var tp = root.PositionOf(id);
                var eye = tp + new Vector3(1.2f, 0.8f, 2.6f).normalized * (2.6f + root.RadiusOf(id));
                var d = (tp - eye).normalized;
                var hud = FindAnyObjectByType<V2Hud>();
                root.Player.Teleport(eye - new Vector3(0f, PlayerController.EyeOffset, 0f), Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Asin(d.y) * Mathf.Rad2Deg);
                for (int i = 0; i < 25; i++)
                {
                    yield return null;
                }

                if (hud != null)
                {
                    hud.ResetScanCooldown();
                    hud.Scan();
                }

                yield return Shot(root, "11_rare_" + r + "_" + rare, eye - new Vector3(0f, PlayerController.EyeOffset, 0f), Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Asin(d.y) * Mathf.Rad2Deg);
            }

            root.SetShopOpen(true);
            yield return Shot(root, "10_shop", ship + V2WorldBuilder.SpawnLocal + new Vector3(0f, 0f, 5f), 0f, 0f);
            root.SetShopOpen(false);

            _log.AppendLine("near_active=" + root.FieldView.ActiveNearCount + " drawn=" + root.FieldView.DrawnInstances + " calls=" + root.FieldView.DrawCalls);
            File.WriteAllText(Path.Combine(_dir, "capture_log.txt"), _log.ToString());
            Application.Quit(0);
        }

        /// <summary>World bounds of the dressed hull (for placing external modules against it).</summary>
        private void LogShipBounds()
        {
            var ship = GameObject.Find(V2WorldBuilder.RootName + "/MotherShip");
            if (ship == null)
            {
                return;
            }

            foreach (Transform child in ship.transform)
            {
                if (child.name.StartsWith("V2", StringComparison.Ordinal))
                {
                    continue;
                }

                bool any = false;
                var b = new Bounds();
                foreach (var r in child.GetComponentsInChildren<Renderer>())
                {
                    if (!any)
                    {
                        b = r.bounds;
                        any = true;
                    }
                    else
                    {
                        b.Encapsulate(r.bounds);
                    }
                }

                if (any)
                {
                    _log.AppendLine("ship_part " + child.name + " min=" + b.min.ToString("F1") + " max=" + b.max.ToString("F1"));
                }
            }
        }

        private IEnumerator Shot(V2Root root, string name, Vector3 pos, float yaw, float pitch)
        {
            root.Player.Teleport(pos, yaw, pitch);
            if (root.Player.Body != null && !root.Player.Body.isKinematic)
            {
                root.Player.Body.linearVelocity = Vector3.zero;
            }

            // let the near tier and the chunk caches settle, then time 60 frames
            for (int i = 0; i < 20; i++)
            {
                root.Player.Teleport(pos, yaw, pitch);
                yield return null;
            }

            float sum = 0f, worst = 0f, fieldCpu = 0f;
            double cpu = 0, gpu = 0;
            int timed = 0;
            var timings = new FrameTiming[1];
            for (int i = 0; i < 60; i++)
            {
                root.Player.Teleport(pos, yaw, pitch);
                yield return null;
                sum += Time.unscaledDeltaTime;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                fieldCpu += root.FieldView.LastCpuMs;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                {
                    cpu += timings[0].cpuMainThreadFrameTime;
                    gpu += timings[0].gpuFrameTime;
                    timed++;
                }
            }

            _log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}: avg_ms={1:0.00} worst_ms={2:0.00} near={3} drawn={4} calls={5} far_tris={6:0.0}M field_cpu_ms={7:0.00} main_ms={8:0.00} gpu_ms={9:0.00}",
                name, sum / 60f * 1000f, worst * 1000f, root.FieldView.ActiveNearCount, root.FieldView.DrawnInstances, root.FieldView.DrawCalls, root.FieldView.DrawnTriangles / 1e6,
                fieldCpu / 60f, timed > 0 ? cpu / timed : -1, timed > 0 ? gpu / timed : -1));
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
            yield return null;
            yield return null;
        }
    }
}
