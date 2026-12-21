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
        private static bool _load;
        private static float _longMinutes = 10f;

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
                else if (args[i] == "-sc-v2-bench-load")
                {
                    _load = true;
                    float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out _longMinutes);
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

            if (_load)
            {
                yield return Load(root);
                yield break;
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

        // ------------------------------------------------------------------ load scenarios (V2.1, M8)

        /// <summary>
        /// Gameplay-load benchmark (<c>-sc-v2-bench-load &lt;long minutes&gt;</c>). PERFORMANCE ONLY: to reach late-game states in minutes
        /// it grants QA credits and fast-forwards the ledger — never use these numbers as economy or progression evidence.
        /// Phases (each repeated <c>-sc-v2-runs</c> times where it makes sense):
        ///  drones_full — the full late fleet (10 collectors, 6 transporters, 5 dismantlers, max stats) and 6 buoys working
        ///  while the camera flies through the field; mass_delivery — one instant delivery of 5 000 pieces (worst frame);
        ///  scanner — scanner pulses while flying; save — save time of the late state; last1pct — the field burned down to 1 %
        ///  with every drone searching (empty-search worst case); long — a long session with memory sampling.
        /// </summary>
        private IEnumerator Load(V2Root root)
        {
            var g = root.Game;
            var info = new StringBuilder();
            g.Wallet.TryAdd(5_000_000_000_00L); // QA-only funding for the performance scenario (see summary above)
            foreach (var it in g.Catalog.Items)
            {
                while (g.Shop.LevelOf(it.Id) < it.MaxLevel && root.TryBuy(it.Id))
                {
                }
            }

            for (int b = 0; b < root.Buoys.Owned; b++)
            {
                root.Buoys.Place(20f + b * 40f, (b % 2 == 0 ? -1 : 1) * 25f, (b % 3 - 1) * 20f);
            }

            info.AppendLine("fleet=" + g.Stats[Core.V2.V2Stat.CollectorCount] + "/" + g.Stats[Core.V2.V2Stat.TransporterCount] + "/" + g.Stats[Core.V2.V2Stat.DismantlerCount]
                            + " buoys=" + root.Buoys.Owned);
            for (int run = 1; run <= _runs; run++)
            {
                var times = new List<float>();
                yield return Phase(root, run, "drones_full", 30f, times, t =>
                {
                    var p = V2Space.AirlockPosition + new Vector3(Mathf.Sin(t * 0.4f) * 12f, Mathf.Sin(t * 0.27f) * 6f, -6f * t);
                    Pose(root, p, 180f + Mathf.Sin(t * 0.8f) * 60f, Mathf.Sin(t * 0.33f) * 15f); // fast turns
                });
            }

            // one instant delivery of 5 000 pieces (worst single frame of the instant furnace)
            var batch = new List<int>();
            for (int id = 0; id < g.Ledger.OriginalCount && batch.Count < 5000; id++)
            {
                if (g.Ledger.StateOf(id) == Core.V2.V2PieceState.InWorld && g.Ledger.TryPickUp(id, 99))
                {
                    batch.Add(id);
                }
            }

            yield return null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int delivered = g.DeliverAll(batch, 99);
            sw.Stop();
            float deliverMs = (float)sw.Elapsed.TotalMilliseconds;
            var burst = new List<float>();
            yield return Phase(root, 1, "mass_delivery_frames", 3f, burst, t => Pose(root, root.Furnace.transform.position + new Vector3(0f, 0f, -6f), 0f, 0f));
            info.AppendLine("mass_delivery pieces=" + delivered + " core_ms=" + deliverMs.ToString("0.00", CultureInfo.InvariantCulture));

            var scan = new List<float>();
            var scripted = new ScriptedInputSource();
            root.Input.SetSource(scripted);
            var hud = root.GetComponent<V2Hud>();
            float nextPulse = 0f;
            yield return Phase(root, 1, "scanner", 15f, scan, t =>
            {
                if (t >= nextPulse)
                {
                    nextPulse += 2f;
                    hud?.ResetScanCooldown();
                    scripted.Press(new PlayerInputFrame { TrackPressed = true }); // [T] scanner pulse every 2 s
                }

                Pose(root, V2Space.FieldOrigin + new Vector3(0f, 0f, -40f - t * 4f), 180f + t * 20f, 0f);
            });

            sw.Restart();
            bool saved = root.Save();
            sw.Stop();
            info.AppendLine("save ok=" + saved + " ms=" + sw.Elapsed.TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture)
                            + " pieces=" + g.Ledger.PieceCount);

            // last 1 %: burn everything but 1 000 originals (QA fast-forward), then every drone searches a nearly empty field
            int keep = 1000;
            var rest = new List<int>();
            for (int id = 0; id < g.Ledger.OriginalCount; id++)
            {
                if (g.Ledger.StateOf(id) == Core.V2.V2PieceState.InWorld)
                {
                    if (keep-- > 0)
                    {
                        continue;
                    }

                    if (g.Ledger.TryPickUp(id, 98))
                    {
                        rest.Add(id);
                    }
                }
            }

            g.DeliverAll(rest, 98);
            for (int run = 1; run <= _runs; run++)
            {
                var times = new List<float>();
                yield return Phase(root, run, "last1pct", 20f, times, t => Pose(root, V2Space.FieldOrigin + new Vector3(0f, 0f, -60f - t * 3f), 180f + t * 15f, 0f));
            }

            info.AppendLine("drone searches=" + root.Fleet.Searches + " empty=" + root.Fleet.EmptySearches + " delivered=" + root.Fleet.PiecesDelivered);

            // long session: memory sampled every 30 s (managed heap and total allocated); steady growth would show a leak
            var longTimes = new List<float>();
            var mem = new StringBuilder("minute,total_allocated_mb,mono_used_mb,gc0\n");
            float minutes = Mathf.Max(1f, _longMinutes);
            float next = 0f;
            yield return Phase(root, 1, "long", minutes * 60f, longTimes, t =>
            {
                if (t >= next)
                {
                    next += 30f;
                    mem.Append(string.Format(CultureInfo.InvariantCulture, "{0:0.0},{1},{2},{3}\n", t / 60f,
                        UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024),
                        UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / (1024 * 1024), GC.CollectionCount(0)));
                }

                Pose(root, V2Space.FieldOrigin + new Vector3(Mathf.Sin(t * 0.05f) * 50f, Mathf.Sin(t * 0.03f) * 30f, -20f - Mathf.Repeat(t * 3f, 260f)), 180f + Mathf.Sin(t * 0.2f) * 40f, 0f);
            });
            File.WriteAllText(Path.Combine(_dir, "memory.csv"), mem.ToString());
            File.WriteAllText(Path.Combine(_dir, "bench.csv"), _csv.ToString());
            File.WriteAllText(Path.Combine(_dir, "bench_info.txt"), info + "gpu=" + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ")\ncpu=" + SystemInfo.processorType
                + "\nscreen=" + Screen.width + "x" + Screen.height + "\nnote=performance-only scenario with QA credits and fast-forwarded ledger; not economy evidence\n");
            Application.Quit(0);
        }

        private static void Pose(V2Root root, Vector3 eye, float yaw, float pitch)
        {
            root.Player.Teleport(eye - new Vector3(0f, PlayerController.EyeOffset, 0f), yaw, pitch);
        }

        private IEnumerator Phase(V2Root root, int run, string name, float seconds, List<float> all, Action<float> pose)
        {
            var times = new List<float>();
            float t = 0f;
            pose(0f);
            yield return null;
            if (_load)
            {
                // load scenarios teleport the camera between distant spots (no player can do that): let the near tier and
                // the dirty render cells settle for 30 frames before measuring the steady scenario
                for (int i = 0; i < 30; i++)
                {
                    pose(0f);
                    yield return null;
                }
            }

            int gc = GC.CollectionCount(0);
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
