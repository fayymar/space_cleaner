using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SpaceCleaner.Core;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M14 stress test (not used in normal play). Started with <c>-sc-stress &lt;folder&gt;</c> on the player command line
    /// (sandbox save, in-memory settings, every sector open). For each target of pieces around the player (1k … 100k:
    /// interactive objects + instanced rings) it measures several scenarios — standing, fast camera turns, flying through
    /// the cluster, mass collection, a sector change — and writes the frame statistics and the profiler counters the
    /// player exposes to stress_&lt;resolution&gt;.md. Counters the build does not provide are written as "n/a".
    /// </summary>
    public sealed class M14StressProbe : MonoBehaviour
    {
        private float SecondsPerScenario = 6f;

        private static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name)
                {
                    return args[i + 1];
                }
            }

            return null;
        }
        private string _dir;
        private int _collected;
        private float _maxRebuild;
        private int _streamedChunks;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            string dir = null;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-sc-stress")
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
            var go = new GameObject("M14StressProbe");
            DontDestroyOnLoad(go);
            go.AddComponent<M14StressProbe>()._dir = dir;
        }

        private enum Scenario
        {
            Static,
            Turn,
            Fly,
            MassCollect,
            SectorChange,

            /// <summary>Gravity collector held + magnet-style pickups + 4 collector drones + a beacon, at once.</summary>
            ToolsAndDrones,
        }

        private ScriptedInputSource _input;

        private sealed class Row
        {
            public int Target, Pieces, Active, Far, Outer, Aggregate, Deaths;
            public Scenario Mode;
            public float AvgMs, Low1Fps, Low01Fps, P95Ms, P99Ms, MaxMs;
            public float StreamAvgMs, StreamMaxMs, RebuildAvgMs, RebuildMaxMs;
            public bool Compass = true;
            public string Cpu, Gpu, DrawCalls, Batches, Tris, Gc, Sys, Gfx, Physics, Note;
            public string Breakdown; // full pass D: top profiler markers (development players, -sc-stress-markers)
        }

        private float _firstSampleAt = -1f;

        // ------------------------------------------------------------------ full pass D: CPU breakdown by marker

        private static readonly string[] MarkerKeywords =
        {
            "Update", "Render", "Cull", "GUI", "Canvas", "Physics", "Wait", "Present", "Shadow", "Draw", "GC.", "Batch", "Gfx", "Camera", "Script", "Skin", "SC.",
        };

        private List<(string name, ProfilerRecorder rec)> StartMarkerRecorders()
        {
            var list = new List<(string, ProfilerRecorder)>();
            if (!HasArg("-sc-stress-markers"))
            {
                return list;
            }

            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            foreach (var h in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(h);
                if (d.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds)
                {
                    continue;
                }

                bool want = false;
                foreach (var k in MarkerKeywords)
                {
                    if (d.Name.IndexOf(k, System.StringComparison.Ordinal) >= 0)
                    {
                        want = true;
                        break;
                    }
                }

                if (want)
                {
                    list.Add((d.Name, ProfilerRecorder.StartNew(d.Category, d.Name, 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame)));
                }
            }

            return list;
        }

        private static string StopMarkerRecorders(List<(string name, ProfilerRecorder rec)> list, double[] sums, int frames)
        {
            var top = new List<(string, double)>();
            for (int i = 0; i < list.Count; i++)
            {
                list[i].rec.Dispose();
                if (frames > 0 && sums[i] > 0)
                {
                    top.Add((list[i].name, sums[i] / frames / 1e6));
                }
            }

            top.Sort((a, b) => b.Item2.CompareTo(a.Item2));
            var sb = new StringBuilder();
            for (int i = 0; i < top.Count && i < 15; i++)
            {
                sb.Append(i > 0 ? "; " : string.Empty).Append(top[i].Item1).Append(' ').Append(top[i].Item2.ToString("0.00", CultureInfo.InvariantCulture));
            }

            // the game's own markers (SC.*) are always listed: they say which script costs what
            for (int i = 15; i < top.Count; i++)
            {
                if (top[i].Item1.StartsWith("SC.", System.StringComparison.Ordinal))
                {
                    sb.Append("; ").Append(top[i].Item1).Append(' ').Append(top[i].Item2.ToString("0.00", CultureInfo.InvariantCulture));
                }
            }

            return list.Count == 0 ? null : (sb.Length > 0 ? sb.ToString() : "no marker data (release player: markers need a development build)");
        }

        private static bool HasArg(string name) => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), name) >= 0;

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

            var s = root.Session;
            // M15.2: the sample must not include a death. Old runs let the oxygen run out: the player died, respawned and
            // the interactive objects around the camera were no longer drawn, which made some rows look much faster.
            // "-sc-stress-o2 drain" reproduces that old behaviour for comparison.
            SectorStreamer.NearDetailLod = Arg("-sc-near-lod") != "off"; // M15.3 A/B in one build
            _keepOxygen = Arg("-sc-stress-o2") != "drain"; // keep = no death from oxygen or radiation during the run
            s.PlayerDied += _ => { _deaths++; Debug.Log($"[Stress] player died ({s.LastDeathCause}) at t {Time.realtimeSinceStartup:0.0}"); };
            root.DebugUnlockAllSectors();
            s.Wallet.TryAdd(ResourceKind.Credits, 10_000_000);
            s.DebugCompleteAllResearch();
            for (int i = 0; i < 32 && root.TryBuyBranch(UpgradeEffectKind.InventoryCapacity) == PurchaseOutcome.Purchased; i++)
            {
            }

            foreach (var u in s.Balance.Upgrades)
            {
                if (u.Effect == UpgradeEffectKind.DroneCount || u.Effect == UpgradeEffectKind.DroneTier || u.Effect == UpgradeEffectKind.GravityTier
                    || u.Effect == UpgradeEffectKind.MagnetTier || u.Effect == UpgradeEffectKind.BeaconCount || u.Effect == UpgradeEffectKind.NetTier)
                {
                    BuyChain(s, u);
                }
            }

            s.TrySetLoadoutSlot(0, ToolKind.Magnet);
            s.TrySetLoadoutSlot(1, ToolKind.GravityCollector);
            s.TrySetLoadoutSlot(2, ToolKind.CaptureNet);
            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            var player = root.Player;
            var head = player.GetComponentInChildren<Camera>().transform;
            player.enabled = false; // the probe drives the camera
            var rb = player.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = true;
            }

            GameSettings.Graphics = GraphicsQuality.High;
            var streamer = root.Streamer;
            yield return null;
            int presetActive = streamer.MaxActivePieces; // the High preset's interactive budget
            int dense = s.SectorCount > 2 ? 2 : 1;
            var belt = s.GetSectorLayout(dense);
            var junk = belt.Center.ToVector3();
            foreach (var c in belt.Clusters)
            {
                if (c.Shape == ClusterShape.Junkyard)
                {
                    junk = c.Center.ToVector3();
                    break;
                }
            }

            var other = s.GetSectorLayout(dense == 2 ? 1 : 2);
            Vector3 otherPos = other != null ? other.Center.ToVector3() + new Vector3(0, 4, -30) : junk + new Vector3(0, 0, 500);
            Vector3 standAt = junk + new Vector3(0, 3, -55);
            var rows = new List<Row>();
            SecondsPerScenario = float.TryParse(Arg("-sc-stress-seconds"), NumberStyles.Float, CultureInfo.InvariantCulture, out float sec) ? sec : 6f;
            var targetList = new List<int>();
            foreach (string part in (Arg("-sc-stress-targets") ?? "1000,5000,10000,25000,50000,100000").Split(','))
            {
                if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                {
                    targetList.Add(n);
                }
            }

            string compassMode = Arg("-sc-stress-compass") ?? "on";
            var compassRuns = compassMode == "both" ? new[] { true, false } : new[] { compassMode != "off" };
            foreach (bool compassOn in compassRuns)
            foreach (int target in targetList)
            {
                GameSettings.CompassEnabled = compassOn;
                // the target is split between real objects (at most the default budget) and the instanced far ring
                int active = Mathf.Min(presetActive, Mathf.Max(200, target / 4));
                streamer.SetRadii(70f, 3000f);
                streamer.SetFarDrawing(3000f, Mathf.Max(1000, target - active));
                streamer.SetBudgets(active, 3000f, 0);
                foreach (Scenario mode in System.Enum.GetValues(typeof(Scenario)))
                {
                    player.transform.position = standAt;
                    streamer.StreamNow();
                    for (int i = 0; i < 40; i++)
                    {
                        head.rotation = Quaternion.LookRotation(junk - head.position, Vector3.up);
                        if (_keepOxygen)
                        {
                            s.Oxygen.FillToMax();
                            s.SetRadiationDose(0);
                        }

                        yield return null; // streaming / rings settle
                    }

                    _collected = 0;
                    _maxRebuild = 0f;
                    _streamedChunks = 0;
                    int deathsBefore = _deaths;
                    var row = new Row { Target = target, Mode = mode, Compass = compassOn };
                    yield return Measure(root, head, player.transform, standAt, junk, otherPos, mode, row);
                    row.Deaths = _deaths - deathsBefore;
                    row.Active = streamer.ActivePieceCount;
                    row.Far = streamer.FarInstanceCount;
                    row.Outer = streamer.OuterInstanceCount;
                    row.Aggregate = streamer.AggregateInstanceCount;
                    row.Pieces = row.Active + row.Far + row.Outer;
                    row.Note = (mode == Scenario.ToolsAndDrones ? _toolsNote : string.Empty)
                               + (mode == Scenario.MassCollect || mode == Scenario.ToolsAndDrones ? _collected + " collected; " : string.Empty)
                               + "tiers " + streamer.TierChunks[0] + "/" + streamer.TierChunks[1] + "/" + streamer.TierChunks[2] + "; chunks loaded " + _streamedChunks
                               + "; near r " + streamer.EffectiveNearRadius.ToString("0", CultureInfo.InvariantCulture) + " m"
                            + "; lod " + LodNote(streamer) + "; deaths " + row.Deaths + "; o2 " + s.Oxygen.Current.ToString("0", CultureInfo.InvariantCulture) + " s";
                    rows.Add(row);
                }
            }

            // a long late-game session: every piece of automation at work around the player
            if (float.TryParse(Arg("-sc-stress-late"), NumberStyles.Float, CultureInfo.InvariantCulture, out float late) && late > 0f)
            {
                GameSettings.CompassEnabled = true;
                GameSettings.Graphics = GraphicsQuality.Medium; // re-apply the real High preset budgets (the loop above changed them)
                yield return null;
                GameSettings.Graphics = GraphicsQuality.High;
                foreach (var u in s.Balance.Upgrades)
                {
                    BuyChain(s, u);
                }

                s.TryPlaceStation(dense);
                s.TryAssignVessel(dense, junk.ToFloat3());
                s.TryDeployBeacon(dense, (junk + new Vector3(-20f, 0f, 0f)).ToFloat3());
                s.TryDeployBeacon(dense, (junk + new Vector3(20f, 0f, 0f)).ToFloat3());
                s.TryAssignHaulers(dense, true);
                player.transform.position = standAt;
                streamer.StreamNow();
                for (int i = 0; i < 300; i++)
                {
                    yield return null; // first-use loads (station, vessel and rig models, their shaders) happen here, not in the sample
                }

                _mainSeconds = SecondsPerScenario;
                SecondsPerScenario = late;
                _collected = 0;
                var row = new Row { Target = 0, Mode = Scenario.ToolsAndDrones, Compass = true };
                yield return Measure(root, head, player.transform, standAt, junk, otherPos, Scenario.ToolsAndDrones, row);
                row.Active = streamer.ActivePieceCount;
                row.Far = streamer.FarInstanceCount;
                row.Outer = streamer.OuterInstanceCount;
                row.Aggregate = streamer.AggregateInstanceCount;
                row.Pieces = row.Active + row.Far + row.Outer;
                row.Note = "LATE GAME (High preset, " + late.ToString("0", CultureInfo.InvariantCulture) + " s): station " + s.Station.ProcessedUnits
                           + " u processed, vessel " + s.Vessel.CollectedUnits + " u, beacons " + (s.Beacons.Count > 0 ? s.Beacons[0].GatheredUnits : 0) + " u; " + _toolsNote + _collected + " collected";
                rows.Add(row);
            }

            Write(rows);
            Application.Quit(0);
        }

        private bool _keepOxygen = true;
        private readonly int[] _lod = new int[3];

        private string LodNote(SectorStreamer streamer)
        {
            streamer.CountDetail(_lod);
            return (SectorStreamer.NearDetailLod ? "on " : "off ") + _lod[2] + "/" + _lod[1] + "/" + _lod[0];
        }
        private int _deaths;
        private readonly List<DebrisPiece> _near = new List<DebrisPiece>();
        private string _toolsNote = string.Empty;
        private float _mainSeconds;

        private static void BuyChain(GameSession s, UpgradeDefinition u)
        {
            if (u == null || s.Upgrades.IsOwned(u.Id))
            {
                return;
            }

            if (!string.IsNullOrEmpty(u.RequiresUpgradeId))
            {
                BuyChain(s, s.Balance.FindUpgrade(u.RequiresUpgradeId));
            }

            s.TryPurchaseUpgrade(u.Id);
        }

        private IEnumerator Measure(GameRoot root, Transform head, Transform body, Vector3 standAt, Vector3 look, Vector3 otherPos, Scenario mode, Row row)
        {
            var frames = new List<float>();
            using var sys = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
            using var dc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var bc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            using var tr = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            using var gfx = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory");
            using var phys = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics.Processing");
            var timings = new FrameTiming[1];
            if (_firstSampleAt < 0f)
            {
                _firstSampleAt = Time.realtimeSinceStartup; // full pass D: start-up + world load time (DX11 / DX12 comparison)
            }

            var markers = StartMarkerRecorders();
            var markerSums = new double[markers.Count];
            int markerFrames = 0;
            double cpu = 0, gpu = 0, physSum = 0, rebuildSum = 0, streamSum = 0;
            int rebuildN = 0;
            double dcSum = 0;
            int dcN = 0;
            float streamMax = 0f;
            int timingN = 0, physN = 0;
            long threadStart = System.GC.GetAllocatedBytesForCurrentThread();
            float t0 = Time.realtimeSinceStartup;
            float budget = 0f;
            int loadedBefore = root.Streamer.LoadedChunkCount;
            bool switched = false;
            while (Time.realtimeSinceStartup - t0 < SecondsPerScenario)
            {
                float t = Time.realtimeSinceStartup - t0;
                switch (mode)
                {
                    case Scenario.Turn:
                        // a fast look around: 180°/s yaw with a pitch wave
                        head.rotation = Quaternion.Euler(Mathf.Sin(t * 2f) * 35f, t * 180f, 0f);
                        break;
                    case Scenario.Fly:
                    {
                        Vector3 to = look + (look - standAt);
                        float k = Mathf.PingPong(t * 20f / Mathf.Max(1f, (to - standAt).magnitude), 1f); // 20 m/s
                        body.position = Vector3.Lerp(standAt, to, k);
                        head.rotation = Quaternion.LookRotation(to - standAt, Vector3.up);
                        break;
                    }

                    case Scenario.MassCollect:
                        head.rotation = Quaternion.LookRotation(look - head.position, Vector3.up);
                        Collect(root, head.position, ref budget);
                        break;
                    case Scenario.ToolsAndDrones:
                        if (!switched)
                        {
                            switched = true;
                            root.Session.TrySelectTool(ToolKind.GravityCollector);
                            root.Session.TryDeployBeacon(root.CurrentSector, (look + Vector3.left * 15f).ToFloat3());
                            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
                        }

                        head.rotation = Quaternion.LookRotation(look - head.position, Vector3.up);
                        Collect(root, head.position, ref budget);
                        break;
                    case Scenario.SectorChange:
                        // jump to the other sector halfway (the capsule travel ends like this: everything restreams)
                        if (!switched && t > SecondsPerScenario * 0.5f)
                        {
                            body.position = otherPos;
                            switched = true;
                        }

                        head.rotation = Quaternion.LookRotation((switched ? otherPos + Vector3.forward * 40f : look) - head.position, Vector3.up);
                        break;
                    default:
                        head.rotation = Quaternion.LookRotation(look - head.position, Vector3.up);
                        break;
                }

                if (_keepOxygen)
                {
                    root.Session.Oxygen.FillToMax();
                    root.Session.SetRadiationDose(0); // the junkyard is radioactive: a death mid-sample changes what is drawn
                }

                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000f);
                if (dc.Valid)
                {
                    dcSum += dc.LastValue;
                    dcN++;
                }
                if (Time.unscaledDeltaTime > 0.05f)
                {
                    // full pass D: 50 ms threshold and the likely culprits (far-ring rebuild, chunk streaming, GC)
                    Debug.Log($"[Stress] hitch {Time.unscaledDeltaTime * 1000f:0} ms in {row.Target}/{mode} at frame {frames.Count}, rebuild {root.Streamer.LastRebuildMs:0.0} ms, stream {root.Streamer.LastStreamMs:0.0} ms, last save {root.LastSaveMs:0} ms, t {Time.realtimeSinceStartup:0.0}, gc0 {System.GC.CollectionCount(0)}, heap {System.GC.GetTotalMemory(false) / 1048576} MB, mono {UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / 1048576} MB, o2 {root.Session.Oxygen.Current:0.0}, traveling {root.IsTraveling}");
                }
                _maxRebuild = Mathf.Max(_maxRebuild, root.Streamer.LastRebuildMs);
                if (root.Streamer.LastRebuildMs > 0f)
                {
                    rebuildSum += root.Streamer.LastRebuildMs;
                    rebuildN++;
                }

                streamSum += root.Streamer.LastStreamMs;
                streamMax = Mathf.Max(streamMax, root.Streamer.LastStreamMs);
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                {
                    cpu += timings[0].cpuFrameTime;
                    gpu += timings[0].gpuFrameTime;
                    timingN++;
                }

                if (phys.Valid)
                {
                    physSum += phys.LastValue / 1e6;
                    physN++;
                }

                if (markers.Count > 0)
                {
                    for (int i = 0; i < markers.Count; i++)
                    {
                        if (markers[i].rec.Valid)
                        {
                            markerSums[i] += markers[i].rec.LastValue;
                        }
                    }

                    markerFrames++;
                }
            }

            row.Breakdown = StopMarkerRecorders(markers, markerSums, markerFrames);

            if (mode == Scenario.ToolsAndDrones)
            {
                _input.Held = default;
                _toolsNote = root.Session.BusyDroneCount + "/" + root.Session.DroneCount + " drones busy, tool " + root.Session.SelectedTool + "; ";
            }

            _streamedChunks = Mathf.Abs(root.Streamer.LoadedChunkCount - loadedBefore);
            frames.Sort();
            float sum = 0f;
            foreach (float x in frames)
            {
                sum += x;
            }

            row.AvgMs = frames.Count > 0 ? sum / frames.Count : 0f;
            row.P99Ms = frames.Count > 0 ? frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * 0.99f))] : 0f;
            row.P95Ms = frames.Count > 0 ? frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * 0.95f))] : 0f;
            int worst01 = Mathf.Max(1, frames.Count / 1000);
            float worst01Sum = 0f;
            for (int i = frames.Count - worst01; i < frames.Count; i++)
            {
                worst01Sum += frames[i];
            }

            row.Low01Fps = worst01Sum > 0f ? 1000f / (worst01Sum / worst01) : 0f;
            row.StreamAvgMs = frames.Count > 0 ? (float)(streamSum / frames.Count) : 0f;
            row.StreamMaxMs = streamMax;
            row.RebuildAvgMs = rebuildN > 0 ? (float)(rebuildSum / rebuildN) : 0f;
            row.RebuildMaxMs = _maxRebuild;
            row.MaxMs = frames.Count > 0 ? frames[frames.Count - 1] : 0f;
            int worst = Mathf.Max(1, frames.Count / 100);
            float worstSum = 0f;
            for (int i = frames.Count - worst; i < frames.Count; i++)
            {
                worstSum += frames[i];
            }

            row.Low1Fps = worstSum > 0f ? 1000f / (worstSum / worst) : 0f;
            row.Cpu = timingN > 0 && cpu > 0 ? (cpu / timingN).ToString("0.00", CultureInfo.InvariantCulture) : "n/a";
            row.Gpu = timingN > 0 && gpu > 0 ? (gpu / timingN).ToString("0.00", CultureInfo.InvariantCulture) : "n/a";
            row.DrawCalls = dcN > 0 ? (dcSum / dcN).ToString("0", CultureInfo.InvariantCulture) + " avg" : "n/a (" + root.Streamer.LastDrawCalls + " instanced)";
            row.Batches = bc.Valid ? bc.LastValue.ToString(CultureInfo.InvariantCulture) : "n/a";
            row.Tris = tr.Valid ? tr.LastValue.ToString(CultureInfo.InvariantCulture) : "n/a";
            long thread = System.GC.GetAllocatedBytesForCurrentThread() - threadStart;
            row.Gc = gc.Valid ? gc.LastValue + " B" : frames.Count > 0 && thread >= 0 ? "~" + (thread / frames.Count) + " B" : "n/a";
            row.Sys = sys.Valid ? (sys.LastValue / (1024 * 1024)) + " MB" : (System.Diagnostics.Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024)) + " MB (WS)";
            row.Gfx = gfx.Valid ? (gfx.LastValue / (1024 * 1024)) + " MB" : "n/a";
            row.Physics = physN > 0 ? (physSum / physN).ToString("0.00", CultureInfo.InvariantCulture) : "n/a";
        }

        /// <summary>Mass collection: 40 pieces a second around the camera (real pickups; a full hold is burned, sandbox).</summary>
        private void Collect(GameRoot root, Vector3 at, ref float budget)
        {
            budget += Time.unscaledDeltaTime * 40f;
            _near.Clear();
            _near.AddRange(root.Streamer.ActivePieces);
            foreach (var piece in _near)
            {
                if (budget < 1f)
                {
                    break;
                }

                if (piece == null || !piece.gameObject.activeInHierarchy || (piece.transform.position - at).sqrMagnitude > 40f * 40f)
                {
                    continue;
                }

                var outcome = root.TryCollectDebris(piece.DebrisId);
                if (outcome == CollectOutcome.Collected)
                {
                    budget -= 1f;
                    _collected++;
                }
                else if (outcome == CollectOutcome.InventoryFull)
                {
                    root.Session.RecycleCarried();
                    break;
                }
            }
        }

        private void Write(List<Row> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# M14 stress " + Screen.width + "x" + Screen.height + " (" + SystemInfo.graphicsDeviceName + ", " + SystemInfo.processorType + ", "
                          + SystemInfo.systemMemorySize + " MB RAM, " + SystemInfo.graphicsMemorySize + " MB VRAM)");
            sb.AppendLine();
            sb.AppendLine("Seconds per scenario: " + (_mainSeconds > 0 ? _mainSeconds : SecondsPerScenario).ToString("0", CultureInfo.InvariantCulture) + " (late game: its own row)");
            sb.AppendLine();
            sb.AppendLine("Graphics API: " + SystemInfo.graphicsDeviceType + " (" + SystemInfo.graphicsDeviceVersion + "); start-up to the first sample (engine start, title, world and first stress field): "
                          + _firstSampleAt.ToString("0.0", CultureInfo.InvariantCulture) + " s");
            sb.AppendLine();
            sb.AppendLine("| Target | Compass | Pieces shown (objects / far / outer, aggregates) | Scenario | FPS avg | 1% low | 0.1% low | ms p95 | ms p99 | ms max | CPU ms | GPU ms | Stream ms avg / max | Rebuild ms avg / max | Draw calls | Batches | Tris | GC/frame | RAM | VRAM (Gfx) | Physics ms | Note |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (var r in rows)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "| {0} | {1} | {2} ({3} / {4} / {5}, {6}) | {7} | {8:0} | {9:0} | {10:0} | {11:0.0} | {12:0.0} | {13:0.0} | {14} | {15} | {16:0.00} / {17:0.0} | {18:0.0} / {19:0.0} | {20} | {21} | {22} | {23} | {24} | {25} | {26} | {27} |",
                    r.Target, r.Compass ? "on" : "off", r.Pieces, r.Active, r.Far, r.Outer, r.Aggregate, r.Mode, r.AvgMs > 0 ? 1000f / r.AvgMs : 0f, r.Low1Fps, r.Low01Fps,
                    r.P95Ms, r.P99Ms, r.MaxMs, r.Cpu, r.Gpu, r.StreamAvgMs, r.StreamMaxMs, r.RebuildAvgMs, r.RebuildMaxMs,
                    r.DrawCalls, r.Batches, r.Tris, r.Gc, r.Sys, r.Gfx, r.Physics, r.Note));
            }

            if (rows.Exists(r => r.Breakdown != null))
            {
                sb.AppendLine();
                sb.AppendLine("CPU breakdown, ms per frame (profiler markers, summed per frame; nested markers overlap, so they do not add up):");
                sb.AppendLine();
                sb.AppendLine("| Target | Scenario | Top markers |");
                sb.AppendLine("|---|---|---|");
                foreach (var r in rows)
                {
                    sb.AppendLine("| " + r.Target + " | " + r.Mode + " | " + (r.Breakdown ?? "n/a") + " |");
                }
            }

            string label = Arg("-sc-stress-label");
            File.WriteAllText(Path.Combine(_dir, "stress_" + (string.IsNullOrEmpty(label) ? string.Empty : label + "_") + Screen.width + "x" + Screen.height + ".md"), sb.ToString());
        }
    }
}
