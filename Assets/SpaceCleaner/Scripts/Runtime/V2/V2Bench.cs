using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Reproducible V2 benchmark: <c>-sc-v2-bench &lt;dir&gt; [-sc-v2-count 10000|50000|100000] [-sc-v2-runs 3]</c>.
    /// Temporary profile, seed 1, vsync off. Each run: 10 s static at the airlock looking into the field, 30 s flight at
    /// 10 m/s (between the existing cruise 6 and boost 13.2 m/s) from the airlock deep into the field with a slow side-to-side
    /// look, 10 s turning on the spot 150 m inside. Per run: average FPS, 1 % low (mean of the slowest 1 % frames),
    /// P95/P99 frame time, worst frame, frames over 50 ms, GC collections. Start-up is measured separately.
    /// Smaller counts are QA configurations only; the game always has 100 000 IDs.
    /// </summary>
    public sealed class V2Bench : MonoBehaviour
    {
        private static string _dir;
        private static int _runs = 3;
        private static float _startupSeconds;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-sc-v2-bench")
                {
                    _dir = args[i + 1];
                }
                else if (args[i] == "-sc-v2-count" && int.TryParse(args[i + 1], out int n))
                {
                    V2Root.QaTotalCount = n;
                }
                else if (args[i] == "-sc-v2-runs" && int.TryParse(args[i + 1], out int r))
                {
                    _runs = Mathf.Clamp(r, 1, 10);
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
            V2Root.SeedOverride = 1UL;
            var go = new GameObject("V2Bench");
            DontDestroyOnLoad(go);
            go.AddComponent<V2Bench>();
        }

        private readonly StringBuilder _csv = new StringBuilder("run,phase,frames,avg_fps,low1_fps,p95_ms,p99_ms,max_ms,over50,gc0\n");

        private IEnumerator Start()
        {
            V2Root root = null;
            while ((root = V2Root.Active) == null)
            {
                yield return null;
            }

            _startupSeconds = Time.realtimeSinceStartup;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            for (int i = 0; i < 60; i++)
            {
                yield return null; // first-use warm-up (shader variants, chunk caches)
            }

            var all = new List<float>();
            for (int run = 1; run <= _runs; run++)
            {
                var times = new List<float>();
                yield return Phase(root, run, "static", 10f, times, t => Pose(root, V2Space.AirlockPosition + new Vector3(0f, 0f, -1f), 180f, 0f));
                yield return Phase(root, run, "flight", 30f, times, t =>
                {
                    var p = V2Space.AirlockPosition + new Vector3(Mathf.Sin(t * 0.4f) * 12f, Mathf.Sin(t * 0.27f) * 6f, -10f * t);
                    Pose(root, p, 180f + Mathf.Sin(t * 0.5f) * 35f, Mathf.Sin(t * 0.33f) * 12f);
                });
                yield return Phase(root, run, "turn", 10f, times, t => Pose(root, V2Space.FieldOrigin + new Vector3(0f, 0f, -150f), t * 36f, 0f));
                Summarize(run, "all", times);
                all.AddRange(times);
            }

            Summarize(0, "all_runs", all);
            var f = root.FieldView;
            File.WriteAllText(Path.Combine(_dir, "bench.csv"), _csv.ToString());
            File.WriteAllText(Path.Combine(_dir, "bench_info.txt"),
                "ids=" + root.Game.Ledger.OriginalCount + "\nrare=" + root.Game.World.RareCount + "\nscreen=" + Screen.width + "x" + Screen.height
                + "\nstartup_to_first_frame_s=" + _startupSeconds.ToString("0.00", CultureInfo.InvariantCulture)
                + "\ngpu=" + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ")\ncpu=" + SystemInfo.processorType
                + "\nmemory_mb=" + (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024))
                + "\nlast_frame near=" + f.ActiveNearCount + " far_drawn=" + f.DrawnInstances + " calls=" + f.DrawCalls + "\n");
            Application.Quit(0);
        }

        private static void Pose(V2Root root, Vector3 eye, float yaw, float pitch)
        {
            root.Player.Teleport(eye - new Vector3(0f, PlayerController.EyeOffset, 0f), yaw, pitch);
        }

        private IEnumerator Phase(V2Root root, int run, string name, float seconds, List<float> all, Action<float> pose)
        {
            var times = new List<float>();
            int gc = GC.CollectionCount(0);
            float t = 0f;
            pose(0f);
            yield return null;
            while (t < seconds)
            {
                pose(t);
                yield return null;
                float dt = Time.unscaledDeltaTime;
                t += dt;
                times.Add(dt * 1000f);
            }

            all.AddRange(times);
            Summarize(run, name, times, GC.CollectionCount(0) - gc);
        }

        private void Summarize(int run, string phase, List<float> ms, int gc = -1)
        {
            if (ms.Count == 0)
            {
                return;
            }

            var sorted = new List<float>(ms);
            sorted.Sort();
            double sum = 0;
            int over = 0;
            foreach (float v in ms)
            {
                sum += v;
                if (v > 50f)
                {
                    over++;
                }
            }

            int k = Mathf.Max(1, sorted.Count / 100);
            double slow = 0;
            for (int i = sorted.Count - k; i < sorted.Count; i++)
            {
                slow += sorted[i];
            }

            double avgFps = 1000.0 / (sum / ms.Count);
            double lowFps = 1000.0 / (slow / k);
            float p95 = sorted[Mathf.Min(sorted.Count - 1, (int)(sorted.Count * 0.95f))];
            float p99 = sorted[Mathf.Min(sorted.Count - 1, (int)(sorted.Count * 0.99f))];
            _csv.Append(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3:0.0},{4:0.0},{5:0.00},{6:0.00},{7:0.00},{8},{9}\n",
                run, phase, ms.Count, avgFps, lowFps, p95, p99, sorted[sorted.Count - 1], over, gc));
        }
    }
}
