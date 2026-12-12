using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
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
            public float AvgMs, P99Ms, MaxMs;
            public string Cpu, Gpu, DrawCalls, Batches, SetPass, Tris, GcAlloc, Mem, Gfx;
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

            var views = new (string name, Vector3 pos, Vector3 look)[]
            {
                ("cabin", root.Capsule.SpawnPoint.position + Vector3.up * 0.2f, root.Capsule.SpawnPoint.position + root.Capsule.transform.forward * 5f),
                ("debris_field", capsule + new Vector3(-2, 1.5f, 6), capsule + new Vector3(10, -2, 40)),
                ("wreck", wreck + new Vector3(4.5f, 2f, -4.5f), wreck),
                ("ship_earth", ship + new Vector3(-30, 12, -60), ship),
                ("far_sector", far + new Vector3(0, 30, -120), far),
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
                    yield return Measure(head, v.look, r => sample = Fill(sample, r));
                    results.Add(sample);
                }
            }

            Write(results);
            Application.Quit(0);
        }

        private sealed class Raw
        {
            public List<float> Frames = new List<float>();
            public double Cpu, Gpu;
            public int TimingCount;
            public long DrawCalls = -1, Batches = -1, SetPass = -1, Tris = -1, GcAlloc = -1, Mem = -1, Gfx = -1;
        }

        private IEnumerator Measure(Transform head, Vector3 look, System.Action<Raw> done)
        {
            var raw = new Raw();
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
            while (Time.realtimeSinceStartup - t0 < SecondsPerView)
            {
                angle += Time.unscaledDeltaTime * 6f; // slow pan, ±15°
                head.rotation = Quaternion.LookRotation(look - head.position, Vector3.up) * Quaternion.Euler(0f, Mathf.Sin(angle * 0.1f) * 15f, 0f);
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
            }

            raw.DrawCalls = dc.Valid ? dc.LastValue : -1;
            raw.Batches = bc.Valid ? bc.LastValue : -1;
            raw.SetPass = sp.Valid ? sp.LastValue : -1;
            raw.Tris = tr.Valid ? tr.LastValue : -1;
            raw.GcAlloc = gcN > 0 ? gcSum / gcN : -1;
            raw.Mem = mem.Valid ? mem.LastValue : -1;
            raw.Gfx = gfx.Valid ? gfx.LastValue : -1;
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
            s.Cpu = r.TimingCount > 0 && r.Cpu > 0 ? (r.Cpu / r.TimingCount).ToString("0.00", CultureInfo.InvariantCulture) : "n/a";
            s.Gpu = r.TimingCount > 0 && r.Gpu > 0 ? (r.Gpu / r.TimingCount).ToString("0.00", CultureInfo.InvariantCulture) : "n/a";
            s.DrawCalls = N(r.DrawCalls);
            s.Batches = N(r.Batches);
            s.SetPass = N(r.SetPass);
            s.Tris = N(r.Tris);
            s.GcAlloc = r.GcAlloc >= 0 ? r.GcAlloc + " B" : "n/a";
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
            sb.AppendLine("| Preset | View | FPS avg | ms avg | ms p99 | ms max | CPU ms | GPU ms | Draw calls | Batches | SetPass | Tris | GC/frame | Total mem | Gfx mem |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (var s in results)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2:0} | {3:0.00} | {4:0.00} | {5:0.00} | {6} | {7} | {8} | {9} | {10} | {11} | {12} | {13} | {14} |",
                    s.Preset, s.View, s.AvgMs > 0 ? 1000f / s.AvgMs : 0f, s.AvgMs, s.P99Ms, s.MaxMs, s.Cpu, s.Gpu, s.DrawCalls, s.Batches, s.SetPass, s.Tris, s.GcAlloc, s.Mem, s.Gfx));
            }

            File.WriteAllText(Path.Combine(_dir, "perf_" + Screen.width + "x" + Screen.height + ".md"), sb.ToString());
        }
    }
}
