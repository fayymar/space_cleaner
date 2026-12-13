using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SpaceCleaner.Core;
using Unity.Profiling;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// A9 measurement tool (not used in normal play). Started with <c>-sc-perf &lt;folder&gt;</c> on the player
    /// command line (sandbox save, in-memory settings): it places the camera at fixed views (cabin, debris
    /// field, wreck, ship + Earth, far sector), and for every graphics preset records frame time statistics
    /// and the profiler counters the player exposes. Results go to perf_&lt;resolution&gt;.md. Counters that the
    /// build does not provide are written as "n/a" - nothing is estimated.
    /// </summary>
    public sealed class ArtPerfProbe : MonoBehaviour
    {
        private const float SecondsPerView = 6f;
        private string _dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            string dir = null;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-sc-perf")
                {
                    dir = args[i + 1];
                }
            }

            if (string.IsNullOrEmpty(dir))
            {
                return;
            }

            Directory.CreateDirectory(dir);
            string save = Path.Combine(dir, "save_sandbox");
            Directory.CreateDirectory(save);
            GameRoot.SaveDirectoryOverride = save;
            GameSettings.UseInMemoryDefaults(true);
            var go = new GameObject("ArtPerfProbe");
            DontDestroyOnLoad(go);
            go.AddComponent<ArtPerfProbe>()._dir = dir;
        }

        private struct Sample
        {
            public string View;
            public GraphicsQuality Preset;
            public float AvgMs, P99Ms, MaxMs, Low1Fps;
            public string Cpu, Gpu, DrawCalls, Batches, SetPass, Tris, GcAlloc, Mem, Gfx, Sys, Note;
        }

        private IEnumerator Start()
        {
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            for (int i = 0; i < 120; i++)
            {
                yield return null;
            }

            var root = FindFirstObjectByType<GameRoot>();
            if (root == null)
            {
                Application.Quit(2);
                yield break;
            }

            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            var player = root.Player;
            var head = player.GetComponentInChildren<Camera>().transform;
            player.enabled = false; // the probe drives the camera
            var rb = player.GetComponent<Rigidbody>();
            Vector3 capsule = root.Capsule.transform.position;
            var wreck = root.Wrecks != null && root.Wrecks.Count > 0 ? root.Wrecks.GetWreck(0).position : capsule + new Vector3(20, 0, 20);
            Vector3 ship = root.Ship != null ? root.Ship.transform.position : new Vector3(0, 20, 400);
            Vector3 far = capsule + new Vector3(0, 0, 60);
            var s = root.Session;
            if (s.SectorCount > 1 && s.GetSectorLayout(1) != null)
            {
                far = s.GetSectorLayout(1).Center.ToVector3();
            }

            // A11: open every sector (sandbox save only) so the far rings, streaming and decor are all live, and
            // give the sandbox a full drone swarm for the "drones" scenario.
            root.DebugUnlockAllSectors();
            s.Wallet.TryAdd(ResourceKind.Credits, 10_000_000);
            s.DebugCompleteAllResearch(); // M12 sandbox: everything researched, so the A11/A12 views keep their full setup
            foreach (var id in new[] { "drones_1", "drones_2", "drones_3", "drones_4", "drone_tier_2", "drone_tier_3" })
            {
                s.TryPurchaseUpgrade(id);
            }

            // A12: the biggest hold (sandbox), so the heavy pieces of the far sectors can be collected en masse
            // (M12: the sandbox researches everything, including the last scanner generation for the scan view)
            s.DebugCompleteAllResearch();
            for (int tier = 2; tier <= 6; tier++)
            {
                s.TryPurchaseUpgrade("scanner_" + tier);
            }

            for (int i = 0; i < 32 && root.TryBuyBranch(UpgradeEffectKind.InventoryCapacity) == PurchaseOutcome.Purchased; i++)
            {
            }

            Vector3 sectorCenter = far;
            Vector3 flyFrom = sectorCenter + new Vector3(0, 6, -140), flyTo = sectorCenter + new Vector3(0, -6, 140);
            var views = new (string name, Vector3 pos, Vector3 look, Scenario mode)[]
            {
                ("cabin", root.Capsule.SpawnPoint.position + Vector3.up * 0.2f, root.Capsule.SpawnPoint.position + root.Capsule.transform.forward * 5f, Scenario.Static),
                ("debris_field", capsule + new Vector3(-2, 1.5f, 6), capsule + new Vector3(10, -2, 40), Scenario.Static),
                ("wreck", wreck + new Vector3(4.5f, 2f, -4.5f), wreck, Scenario.Static),
                ("ship_earth", ship + new Vector3(-30, 12, -60), ship, Scenario.Static),
                ("open_sectors", far + new Vector3(0, 30, -120), far, Scenario.Static),
                ("stream_flythrough", flyFrom, flyTo, Scenario.FlyThrough),
                ("drones", capsule + new Vector3(-6, 4, -8), capsule + new Vector3(8, -2, 30), Scenario.Static),
                // A12: in the dense far sector (streamed pieces), so every preset has fresh debris to collect
                ("mass_collect", MassCollectPos(s), MassCollectPos(s) + new Vector3(0, -2, 40), Scenario.MassCollect),
                // M12: scanner pulses (Mk VI, 240 m) every 1.5 s in the dense far sector; the ship hall with the holo table and lab
                ("scan_pulses", MassCollectPos(s) + new Vector3(0, 4, -10), MassCollectPos(s) + new Vector3(0, -2, 60), Scenario.Scan),
                ("ship_hall_m12", ship + new Vector3(0.6f, 1.6f, 1.2f), ship + new Vector3(0.6f, 0.9f, 10.5f), Scenario.Static),
            };

            var results = new List<Sample>();
            var presets = new[] { GraphicsQuality.Low, GraphicsQuality.Medium, GraphicsQuality.High, GraphicsQuality.Ultra };
            foreach (var preset in presets)
            {
                GameSettings.Graphics = preset;
                foreach (var v in views)
                {
                    if (rb != null)
                    {
                        rb.isKinematic = true;
                    }

                    player.transform.position = v.pos;
                    for (int i = 0; i < 30; i++)
                    {
                        head.rotation = Quaternion.LookRotation(v.look - head.position, Vector3.up);
                        yield return null; // streaming / LOD settle
                    }

                    var sample = new Sample { View = v.name, Preset = preset };
                    _collected = 0;
                    yield return Measure(head, v.look, r => sample = Fill(sample, r), v.mode, player.transform, v.pos, v.look, root);
                    sample.Note = v.mode == Scenario.MassCollect ? _collected + " pieces collected"
                        : v.mode == Scenario.Scan ? _collected + " pulses, " + (root.Scanner != null ? root.Scanner.Markers.Count : 0) + " markers"
                        : v.name == "drones" ? s.BusyDroneCount + "/" + s.DroneCount + " drones busy"
                        : v.mode == Scenario.FlyThrough ? "30 m/s, chunks streamed" : string.Empty;
                    results.Add(sample);
                }
            }

            Write(results);
            Application.Quit(0);
        }

        private enum Scenario
        {
            Static,
            FlyThrough,
            MassCollect,
            Scan,
        }

        private int _collected;

        private static Vector3 MassCollectPos(GameSession s)
        {
            int k = s.SectorCount > 2 ? 2 : s.SectorCount > 1 ? 1 : 0;
            return k > 0 ? s.GetSectorLayout(k).Center.ToVector3() + new Vector3(0, 2, -20) : Vector3.zero;
        }

        private readonly List<DebrisPiece> _near = new List<DebrisPiece>();

        /// <summary>Mass collection: ~12 pieces per second around the camera (real pickups, cargo burned when full).</summary>
        private void CollectStep(GameRoot root, Vector3 at, ref float budget)
        {
            budget += Time.unscaledDeltaTime * 12f;
            _near.Clear();
            if (root.Field != null)
            {
                _near.AddRange(root.Field.Pieces);
            }

            if (root.Streamer != null)
            {
                _near.AddRange(root.Streamer.ActivePieces);
            }

            foreach (var piece in _near)
            {
                if (budget < 1f)
                {
                    break;
                }

                if (piece == null || !piece.gameObject.activeInHierarchy || (piece.transform.position - at).sqrMagnitude > 60f * 60f)
                {
                    continue;
                }

                var outcome = root.TryCollectDebris(piece.DebrisId);
                if (outcome == CollectOutcome.Collected)
                {
                    budget -= 1f;
                    _collected++;
                    ArtFx.Instance?.Collected(piece.transform.position, at);
                }
                else if (outcome == CollectOutcome.InventoryFull)
                {
                    root.Session.RecycleCarried(); // cargo full: burn it (sandbox) and keep going
                    ArtFx.Instance?.Incinerate(at + Vector3.down, Vector3.forward);
                    break;
                }
            }
        }

        private sealed class Raw
        {
            public List<float> Frames = new List<float>();
            public double Cpu, Gpu;
            public int TimingCount;
            public long DrawCalls = -1, Batches = -1, SetPass = -1, Tris = -1, GcAlloc = -1, Mem = -1, Gfx = -1, Sys = -1;

            /// <summary>A12: the GC column comes from the managed-heap counters (release build), not the profiler.</summary>
            public bool GcEstimated;
        }

        private IEnumerator Measure(Transform head, Vector3 look, System.Action<Raw> done, Scenario mode, Transform body, Vector3 from, Vector3 to, GameRoot root)
        {
            var raw = new Raw();
            using var sys = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
            float collectBudget = 0f;
            using var dc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var bc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            using var sp = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            using var tr = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            using var mem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            using var gfx = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory");
            var timings = new FrameTiming[1];
            float t0 = Time.realtimeSinceStartup;
            float angle = 0f;
            long gcSum = 0;
            int gcN = 0;
            // A12: release builds have no "GC Allocated In Frame" recorder; fall back to the managed heap growth of the
            // main thread (allocated-bytes counter, else positive growth of the Mono heap between collections).
            long threadStart = System.GC.GetAllocatedBytesForCurrentThread();
            long heapPrev = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            long heapGrowth = 0;
            int frames = 0;
            while (Time.realtimeSinceStartup - t0 < SecondsPerView)
            {
                angle += Time.unscaledDeltaTime * 6f; // slow pan, ±15°
                if (mode == Scenario.FlyThrough)
                {
                    float k = (Time.realtimeSinceStartup - t0) * 30f / Mathf.Max(1f, (to - from).magnitude);
                    body.position = Vector3.Lerp(from, to, Mathf.PingPong(k, 1f));
                    head.rotation = Quaternion.LookRotation((to - from).normalized, Vector3.up);
                }
                else
                {
                    head.rotation = Quaternion.LookRotation(look - head.position, Vector3.up) * Quaternion.Euler(0f, Mathf.Sin(angle * 0.1f) * 15f, 0f);
                }

                if (mode == Scenario.MassCollect)
                {
                    CollectStep(root, head.position, ref collectBudget);
                }
                else if (mode == Scenario.Scan && root.Scanner != null && root.Scanner.SincePulse > 1.5f)
                {
                    root.Session.DebugResetScanner();
                    root.Scanner.Pulse();
                    _collected++;
                }

                yield return null;
                raw.Frames.Add(Time.unscaledDeltaTime * 1000f);
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                {
                    raw.Cpu += timings[0].cpuFrameTime;
                    raw.Gpu += timings[0].gpuFrameTime;
                    raw.TimingCount++;
                }

                if (gc.Valid)
                {
                    gcSum += gc.LastValue;
                    gcN++;
                }

                long heap = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                if (heap > heapPrev)
                {
                    heapGrowth += heap - heapPrev;
                }

                heapPrev = heap;
                frames++;
            }

            if (gcN == 0 && frames > 0)
            {
                long thread = System.GC.GetAllocatedBytesForCurrentThread() - threadStart;
                gcSum = thread > 0 ? thread : heapGrowth;
                gcN = frames;
                raw.GcEstimated = true;
            }

            raw.DrawCalls = dc.Valid ? dc.LastValue : -1;
            raw.Batches = bc.Valid ? bc.LastValue : -1;
            raw.SetPass = sp.Valid ? sp.LastValue : -1;
            raw.Tris = tr.Valid ? tr.LastValue : -1;
            raw.GcAlloc = gcN > 0 ? gcSum / gcN : -1;
            raw.Mem = mem.Valid ? mem.LastValue : -1;
            raw.Gfx = gfx.Valid ? gfx.LastValue : -1;
            raw.Sys = sys.Valid ? sys.LastValue : -1;
            done(raw);
        }

        private static Sample Fill(Sample s, Raw r)
        {
            var f = new List<float>(r.Frames);
            f.Sort();
            float sum = 0f;
            foreach (float x in f)
            {
                sum += x;
            }

            s.AvgMs = f.Count > 0 ? sum / f.Count : 0f;
            s.P99Ms = f.Count > 0 ? f[Mathf.Min(f.Count - 1, (int)(f.Count * 0.99f))] : 0f;
            s.MaxMs = f.Count > 0 ? f[f.Count - 1] : 0f;
            // 1% low FPS = frame rate of the average of the slowest 1% of frames
            int worst = Mathf.Max(1, f.Count / 100);
            float worstSum = 0f;
            for (int i = f.Count - worst; i < f.Count; i++)
            {
                worstSum += f[i];
            }

            s.Low1Fps = f.Count > 0 && worstSum > 0f ? 1000f / (worstSum / worst) : 0f;
            s.Sys = r.Sys > 0 ? (r.Sys / (1024 * 1024)) + " MB" : "n/a";
            s.Cpu = r.TimingCount > 0 && r.Cpu > 0 ? (r.Cpu / r.TimingCount).ToString("0.00", CultureInfo.InvariantCulture) : "n/a";
            s.Gpu = r.TimingCount > 0 && r.Gpu > 0 ? (r.Gpu / r.TimingCount).ToString("0.00", CultureInfo.InvariantCulture) : "n/a";
            s.DrawCalls = N(r.DrawCalls);
            s.Batches = N(r.Batches);
            s.SetPass = N(r.SetPass);
            s.Tris = N(r.Tris);
            s.GcAlloc = r.GcAlloc >= 0 ? (r.GcEstimated ? "~" : string.Empty) + r.GcAlloc + " B" : "n/a";
            s.Mem = r.Mem > 0 ? (r.Mem / (1024 * 1024)) + " MB" : "n/a";
            s.Gfx = r.Gfx > 0 ? (r.Gfx / (1024 * 1024)) + " MB" : "n/a";
            return s;
        }

        private static string N(long v) => v >= 0 ? v.ToString(CultureInfo.InvariantCulture) : "n/a";

        private void Write(List<Sample> results)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Perf probe " + Screen.width + "x" + Screen.height + " (" + SystemInfo.graphicsDeviceName + ", " + SystemInfo.processorType + ")");
            sb.AppendLine();
            sb.AppendLine("| Preset | Scenario | FPS avg | 1% low FPS | ms avg | ms p99 | ms max | CPU ms | GPU ms | Draw calls | Batches | SetPass | Tris | GC/frame | Unity mem | Process RAM | Gfx mem | Note |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (var s in results)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2:0} | {3:0} | {4:0.00} | {5:0.00} | {6:0.00} | {7} | {8} | {9} | {10} | {11} | {12} | {13} | {14} | {15} | {16} | {17} |",
                    s.Preset, s.View, s.AvgMs > 0 ? 1000f / s.AvgMs : 0f, s.Low1Fps, s.AvgMs, s.P99Ms, s.MaxMs, s.Cpu, s.Gpu, s.DrawCalls, s.Batches, s.SetPass, s.Tris, s.GcAlloc, s.Mem, s.Sys, s.Gfx, s.Note));
            }

            File.WriteAllText(Path.Combine(_dir, "perf_" + Screen.width + "x" + Screen.height + ".md"), sb.ToString());
        }
    }
}
