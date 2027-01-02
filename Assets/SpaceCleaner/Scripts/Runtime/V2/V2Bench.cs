using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Reproducible V2 benchmark: <c>-sc-qa &lt;dir&gt; -sc-v2-bench &lt;dir&gt; [-sc-v2-count 10000|50000|100000] [-sc-v2-runs 3]</c>.
    /// QA mode only (V2QaMode: isolated profile, never the player's saves), seed 1, vsync off. Each run: 10 s static at the airlock looking into the field, 30 s flight at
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
            if (!V2QaMode.Has("-sc-v2-bench") || !V2QaMode.TryEnter("V2Bench"))
            {
                return; // V2.2: no QA feature without the explicit QA mode
            }

            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-sc-v2-bench")
                {
                    _dir = args[i + 1];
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
            if (V2Root.SeedOverride == null)
            {
                V2Root.SeedOverride = 1UL;
            }
            var go = new GameObject("V2Bench");
            DontDestroyOnLoad(go);
            go.AddComponent<V2Bench>();
        }

        private readonly StringBuilder _csv = new StringBuilder("run,phase,frames,avg_fps,low1_fps,p95_ms,p99_ms,max_ms,over50,gc0,main_ms,gpu_ms,gfx_mb\n");

        // average CPU main thread, GPU time and graphics memory of a phase (-1 = the player does not report the counter)
        private ProfilerRecorder _mainThread, _gpu, _gfxMemory;
        private double _mainSum, _gpuSum;
        private int _mainFrames, _gpuFrames;
        private long _gfxPeak = -1;

        private void OnDestroy()
        {
            _mainThread.Dispose();
            _gpu.Dispose();
            _gfxMemory.Dispose();
        }

        private void Sample()
        {
            if (_mainThread.Valid && _mainThread.LastValue > 0)
            {
                _mainSum += _mainThread.LastValue * 1e-6;
                _mainFrames++;
            }

            if (_gpu.Valid && _gpu.LastValue > 0)
            {
                _gpuSum += _gpu.LastValue * 1e-6;
                _gpuFrames++;
            }

            if (_gfxMemory.Valid && _gfxMemory.LastValue > 0)
            {
                _gfxPeak = Math.Max(_gfxPeak, _gfxMemory.LastValue);
            }
        }

        private void ResetSamples()
        {
            _mainSum = _gpuSum = 0;
            _mainFrames = _gpuFrames = 0;
            _gfxPeak = -1;
        }

        private IEnumerator Start()
        {
            V2Root root = null;
            while ((root = V2Root.Active) == null)
            {
                yield return null;
            }

            _startupSeconds = Time.realtimeSinceStartup;
            _mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Main Thread Frame Time");
            _gpu = ProfilerRecorder.StartNew(ProfilerCategory.Render, "GPU Frame Time");
            _gfxMemory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory");
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            for (int i = 0; i < 60; i++)
            {
                yield return null; // first-use warm-up (shader variants, chunk caches)
            }

            if (_load)
            {
                yield return RehearsalShots(root);
                yield return Load(root);
                yield break;
            }

            var all = new List<float>();
            for (int run = 1; run <= _runs; run++)
            {
                var times = new List<float>();
                yield return Phase(root, run, "static", 10f, times, t => Pose(root, V2Space.AirlockPosition + new Vector3(0f, 0f, -1f), 180f, 0f));
                // V2.2: the ship is in the centre: the flight circles it at 70 m through the dense field (10 m/s, looking ahead and aside)
                yield return Phase(root, run, "flight", 30f, times, t => Orbit(root, t, 70f));
                yield return Phase(root, run, "turn", 10f, times, t => Pose(root, V2Space.FieldOrigin + new Vector3(0f, 0f, -90f), t * 36f, 0f));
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

        /// <summary>The very frames in which the shop is prepared off screen: nothing of it may show. Before the phases, so no number is touched.</summary>
        private IEnumerator RehearsalShots(V2Root root)
        {
            var hud = root.GetComponent<V2Hud>();
            string seen = hud != null ? hud.RehearsalLog : "";
            int shot = 0;
            for (float t = 0f; hud != null && t < 20f && !hud.Rehearsed; t += Time.unscaledDeltaTime)
            {
                yield return new WaitForEndOfFrame(); // after OnGUI
                if (hud.RehearsalLog != seen)
                {
                    seen = hud.RehearsalLog;
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(_dir, "rehearsal_" + shot++ + ".png"), tex.EncodeToPNG());
                    Destroy(tex);
                }
            }
        }

        // ------------------------------------------------------------------ load scenarios (V2.1, M8)

        /// <summary>
        /// Gameplay-load benchmark (<c>-sc-v2-bench-load &lt;long minutes&gt;</c>). PERFORMANCE ONLY: to reach late-game states in minutes
        /// it grants QA credits and fast-forwards the ledger — never use these numbers as economy or progression evidence.
        /// Phases (each repeated <c>-sc-v2-runs</c> times where it makes sense):
        ///  drones_full — the full late fleet (20 collectors, max stats) at work
        ///  while the camera flies through the field; mass_delivery — one instant delivery of 5 000 pieces (worst frame);
        ///  scanner — scanner pulses while flying; save — save time of the late state; last1pct — the field burned down to 1 %
        ///  with every drone searching (empty-search worst case); long — a long session with memory sampling.
        /// </summary>
        private IEnumerator Load(V2Root root)
        {
            var g = root.Game;
            g.FreeDroneCharge = true; // the full fleet at work is what is measured
            var info = new StringBuilder();
            g.Wallet.TryAdd(5_000_000_000_00L); // QA-only funding for the performance scenario (see summary above)
            foreach (var it in g.Catalog.Items)
            {
                while (g.Shop.LevelOf(it.Id) < it.MaxLevel && root.TryBuy(it.Id))
                {
                }
            }

            foreach (var c in root.Containers.Items)
            {
                float a = c.Index * 1.4f;
                root.Containers.SetPosition(c, Mathf.Cos(a) * 70f, Mathf.Sin(a) * 70f, 0f);
                root.Containers.SetMode(c, Core.V2.V2ContainerMode.Anchored);
            }

            info.AppendLine("fleet=" + g.Stats[Core.V2.V2Stat.CollectorCount] + " containers=" + root.Containers.Owned);
            for (int run = 1; run <= _runs; run++)
            {
                var times = new List<float>();
                yield return Phase(root, run, "drones_full", 30f, times, t =>
                {
                    Orbit(root, t, 55f, 60f); // fast turns
                });
            }

            // V2.4: the ship's inside and the shop opened from the hall every two seconds; then the relay on the largest group it can send
            var hall = new List<float>();
            yield return Phase(root, 1, "hall", 15f, hall, t => Pose(root, V2WorldBuilder.SpawnLocal + new Vector3(0f, 0.6f, 2.5f * Mathf.Sin(t * 0.4f)), t * 24f, 0f));
            var shop = new List<float>();
            bool open = false;
            float toggle = 1f, setMs = 0f;
            var hud = root.GetComponent<V2Hud>();
            var trace = new StringBuilder("t,frame_ms,shop_open,draw_ms,set_open_ms,gc0\n"); // frame_ms belongs to the frame before the row
            info.AppendLine("shop warmed=" + (hud != null && hud.WarmedUp) + " slowest rehearsal ms=" + (hud != null ? hud.RehearsalMs : -1f).ToString("0.0", CultureInfo.InvariantCulture)
                + " " + (hud != null ? hud.RehearsalLog : ""));
            yield return Phase(root, 1, "shop_entry", 20f, shop, t =>
            {
                Pose(root, V2WorldBuilder.SpawnLocal + new Vector3(0f, 0.6f, 1.5f), 0f, 0f);
                trace.Append(string.Format(CultureInfo.InvariantCulture, "{0:0.000},{1:0.00},{2},{3:0.00},{4:0.00},{5}\n", t, Time.unscaledDeltaTime * 1000f,
                    open ? 1 : 0, hud != null ? hud.ShopDrawMs : -1f, setMs, GC.CollectionCount(0)));
                setMs = 0f;
                if (t >= toggle)
                {
                    toggle += 1f;
                    open = !open;
                    double t0 = Time.realtimeSinceStartupAsDouble;
                    root.SetShopOpen(open);
                    setMs = (float)((Time.realtimeSinceStartupAsDouble - t0) * 1000.0);
                }
            });
            File.WriteAllText(Path.Combine(_dir, "shop_trace.csv"), trace.ToString());
            root.SetShopOpen(false);
            root.SelectTool(Core.V2.V2Tool.Relay);
            var relay = new List<float>();
            int shots = 0, sent = 0, largest = 0;
            yield return Phase(root, 1, "relay", 60f, relay, t =>
            {
                Orbit(root, t, 55f);
                if (root.CooldownLeft(Core.V2.V2Tool.Relay) <= 0f)
                {
                    int n = root.FireRelay();
                    shots += n > 0 ? 1 : 0;
                    sent += n;
                    largest = Mathf.Max(largest, n);
                }
            });
            info.AppendLine("relay shots=" + shots + " sent=" + sent + " largest=" + largest);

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
            yield return Phase(root, 1, "mass_delivery_frames", 3f, burst, t => Pose(root, root.Furnace.IntakePoint + new Vector3(0f, 0f, -6f), 0f, 0f));
            info.AppendLine("mass_delivery pieces=" + delivered + " core_ms=" + deliverMs.ToString("0.00", CultureInfo.InvariantCulture));

            var scan = new List<float>();
            var scripted = new ScriptedInputSource();
            root.Input.SetSource(scripted);
            hud = root.GetComponent<V2Hud>();
            float nextPulse = 0f;
            yield return Phase(root, 1, "scanner", 15f, scan, t =>
            {
                if (t >= nextPulse)
                {
                    nextPulse += 2f;
                    hud?.ResetScanCooldown();
                    scripted.Press(new PlayerInputFrame { FlashlightPressed = true }); // [F] scanner pulse every 2 s
                }

                Orbit(root, t, 45f);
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
                yield return Phase(root, run, "last1pct", 20f, times, t => Orbit(root, t, 60f));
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

                Orbit(root, t, 40f + 40f * Mathf.Abs(Mathf.Sin(t * 0.01f)));
            });
            File.WriteAllText(Path.Combine(_dir, "memory.csv"), mem.ToString());
            File.WriteAllText(Path.Combine(_dir, "bench.csv"), _csv.ToString());
            File.WriteAllText(Path.Combine(_dir, "bench_info.txt"), info + "gpu=" + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ")\ncpu=" + SystemInfo.processorType
                + "\nscreen=" + Screen.width + "x" + Screen.height + "\nnote=performance-only scenario with QA credits and fast-forwarded ledger; not economy evidence\n");
            Application.Quit(0);
        }

        /// <summary>Camera circling the ship at <paramref name="radius"/> m (10 m/s), looking along the path and swinging aside.</summary>
        private static void Orbit(V2Root root, float t, float radius, float swing = 35f)
        {
            float w = 10f / radius;
            float a = t * w;
            var p = V2Space.FieldOrigin + new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(t * 0.27f) * 8f, Mathf.Sin(a) * radius);
            float yaw = Mathf.Atan2(-Mathf.Sin(a), Mathf.Cos(a)) * Mathf.Rad2Deg; // tangent of the circle
            Pose(root, p, yaw + Mathf.Sin(t * 0.5f) * swing, Mathf.Sin(t * 0.33f) * 12f);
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
            ResetSamples();
            while (t < seconds)
            {
                pose(t);
                yield return null;
                float dt = Time.unscaledDeltaTime;
                t += dt;
                times.Add(dt * 1000f);
                Sample();
            }

            all.AddRange(times);
            Summarize(run, name, times, GC.CollectionCount(0) - gc);
            ResetSamples(); // the "all" rows cover several phases: no counters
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
            _csv.Append(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3:0.0},{4:0.0},{5:0.00},{6:0.00},{7:0.00},{8},{9},{10:0.00},{11:0.00},{12}\n",
                run, phase, ms.Count, avgFps, lowFps, p95, p99, sorted[sorted.Count - 1], over, gc,
                _mainFrames > 0 ? _mainSum / _mainFrames : -1, _gpuFrames > 0 ? _gpuSum / _gpuFrames : -1, _gfxPeak >= 0 ? _gfxPeak / (1024 * 1024) : -1));
        }
    }
}
