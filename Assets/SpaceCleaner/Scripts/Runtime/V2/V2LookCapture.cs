using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SpaceCleaner.Core.V2;
using Unity.Profiling;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// QA of the switchable graphics pass (QA mode only, isolated profile, seed 1, High):
    /// <c>-sc-qa &lt;dir&gt; -sc-look-capture &lt;dir&gt;</c> writes a frame without and with every effect from the same points in one run;
    /// <c>-sc-qa &lt;dir&gt; -sc-look-cost &lt;dir&gt;</c> measures the frame and GPU time each effect adds, switching it on and off in short
    /// blocks at a fixed camera, so that slow drift of the machine cancels out. Both quit when done.
    /// </summary>
    public sealed class V2LookCapture : MonoBehaviour
    {
        private const string CaptureFlag = "-sc-look-capture", CostFlag = "-sc-look-cost";
        private static readonly string[] Names = { "1_bloom", "2_depth", "3_hall", "4_vacuum", "5_wear", "6_earth", "7_lacquer", "8_recycler" };

        private static string _dir;
        private static bool _cost;
        private V2Root _root;
        private readonly StringBuilder _log = new StringBuilder();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            string capture = V2QaMode.Value(CaptureFlag), cost = V2QaMode.Value(CostFlag);
            _dir = capture ?? cost;
            _cost = capture == null;
            if (_dir == null || !V2QaMode.TryEnter("V2LookCapture"))
            {
                _dir = null;
                return;
            }

            Directory.CreateDirectory(_dir);
            V2Root.SeedOverride ??= 1UL;
            var go = new GameObject("V2LookCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<V2LookCapture>();
        }

        private struct View
        {
            public string Name;
            public Vector3 Eye;
            public float Yaw, Pitch;
            public LookEffects Effects; // the effects this point is meant to show
        }

        private IEnumerator Start()
        {
            for (int i = 0; i < 600 && _root == null; i++)
            {
                _root = V2Root.Active;
                yield return null;
            }

            if (_root == null)
            {
                File.WriteAllText(Path.Combine(_dir, "error.txt"), "V2Root not found");
                Application.Quit(2);
                yield break;
            }

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            GameSettings.Graphics = GraphicsQuality.High; // QA settings live in memory only
            GameSettings.Language = GameLanguage.Russian;
            yield return Frames(90);
            _log.AppendLine("screen=" + Screen.width + "x" + Screen.height + " quality=" + GameSettings.Graphics + " gpu=" + SystemInfo.graphicsDeviceName);
            var views = Views();
            if (_cost)
            {
                yield return Cost(views);
            }
            else
            {
                yield return Pairs(views);
            }

            File.WriteAllText(Path.Combine(_dir, "look_log.txt"), _log.ToString());
            Application.Quit(0);
        }

        private List<View> Views()
        {
            const LookEffects open = LookEffects.Bloom | LookEffects.Depth | LookEffects.Vacuum;
            var o = V2Space.FieldOrigin;
            var intake = _root.Furnace.IntakePoint;
            var ship = o + new Vector3(-26f, 12f, -24f);
            var list = new List<View>
            {
                new View { Name = "field", Eye = o + new Vector3(0f, 2f, -50f), Yaw = 180f, Effects = open },
                new View { Name = "ship", Eye = ship, Yaw = 45f, Pitch = 18f, Effects = open | LookEffects.Wear | LookEffects.Lacquer },
                Towards("recycler", intake + new Vector3(-4f, 0.6f, -7f), intake + new Vector3(0f, 0f, 2f), LookEffects.Bloom | LookEffects.Vacuum | LookEffects.Wear | LookEffects.Lacquer | LookEffects.Recycler),
                new View { Name = "hall", Eye = V2WorldBuilder.SpawnLocal + new Vector3(2f, PlayerController.EyeOffset, 2f), Yaw = 210f, Pitch = -5f, Effects = LookEffects.Bloom | LookEffects.Hall | LookEffects.Lacquer },
                new View { Name = "hall_console", Eye = V2WorldBuilder.SpawnLocal + new Vector3(0f, PlayerController.EyeOffset, -2f), Yaw = 0f, Pitch = -3f, Effects = LookEffects.Hall | LookEffects.Lacquer },
                Towards("earth", o + new Vector3(0f, 10f, -90f), PrototypeWorldBuilder.EarthPosition, LookEffects.Earth | LookEffects.Depth),
            };
            // the hull from close by: wear, lacquer and soot
            list.Add(Towards("hull_close", o + new Vector3(-13f, 4f, -9f), o + new Vector3(-5.6f, 3f, 0f), LookEffects.Wear | LookEffects.Lacquer | LookEffects.Vacuum));
            // the bow around the ignition glows: soot
            list.Add(Towards("nozzles", new Vector3(-9.5f, 3.2f, -8f), new Vector3(-5.6f, 3f, -0.7f), LookEffects.Wear | LookEffects.Lacquer));
            AddShadow(list);
            // the planet's edge, 25 degrees off its centre
            var limb = Towards("earth_limb", o + new Vector3(0f, 10f, -90f), PrototypeWorldBuilder.EarthPosition, LookEffects.Earth);
            limb.Pitch -= 24f;
            list.Add(limb);
            AddPiece(list, "large_debris", 4f, LookEffects.Wear | LookEffects.Vacuum, id => _root.Game.Ledger.SizeOf(id) == V2SizeClass.Large);
            AddPiece(list, "rare_70m", 70f, LookEffects.Bloom | LookEffects.Depth, id => _root.Game.Specs[id].Rare != V2Rare.None);
            AddPiece(list, "rare_130m", 130f, LookEffects.Bloom | LookEffects.Depth, id => _root.Game.Specs[id].Rare != V2Rare.None);
            return list;
        }

        /// <summary>A large piece whose sun shadow falls on another large piece within 14 m, seen from the sunny side.</summary>
        private void AddShadow(List<View> list)
        {
            var sun = RenderSettings.sun != null ? RenderSettings.sun.transform.forward : Vector3.down;
            var big = new List<int>();
            for (int id = 0; id < _root.Field.Count; id++)
            {
                if (_root.RadiusOf(id) >= V2FieldView.ShadowRadius && _root.IsVisible(id) && (_root.PositionOf(id) - V2Space.FieldOrigin).sqrMagnitude < 110f * 110f)
                {
                    big.Add(id);
                }
            }

            float best = float.MaxValue;
            int from = -1, to = -1;
            foreach (int a in big)
            {
                foreach (int b in big)
                {
                    var d = _root.PositionOf(b) - _root.PositionOf(a);
                    float along = Vector3.Dot(d, sun);
                    if (a == b || along < 1f || along > 14f)
                    {
                        continue;
                    }

                    float miss = (d - sun * along).magnitude / (_root.RadiusOf(a) + _root.RadiusOf(b)) + along * 0.01f;
                    if (miss < best)
                    {
                        best = miss;
                        from = a;
                        to = b;
                    }
                }
            }

            _log.AppendLine("shadow pair: " + from + " on " + to + " miss=" + best.ToString("0.00", CultureInfo.InvariantCulture));
            if (to >= 0)
            {
                var p = _root.PositionOf(to);
                var side = Vector3.Cross(sun, Vector3.up).normalized;
                list.Add(Towards("shadow", p + (side * 0.8f - sun * 0.6f).normalized * 6f, p, LookEffects.Vacuum));
            }
        }

        private static View Towards(string name, Vector3 eye, Vector3 target, LookEffects effects)
        {
            var d = (target - eye).normalized;
            return new View { Name = name, Eye = eye, Yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, Pitch = -Mathf.Asin(d.y) * Mathf.Rad2Deg, Effects = effects };
        }

        private void AddPiece(List<View> list, string name, float distance, LookEffects effects, Func<int, bool> match)
        {
            V2Space.ToField(V2Space.AirlockPosition, out float fx, out float fy, out float fz);
            int id = _root.Field.Nearest(fx, fy, fz, 400f, p => _root.IsVisible(p) && match(p));
            if (id < 0)
            {
                _log.AppendLine(name + ": no such object");
                return;
            }

            var p0 = _root.PositionOf(id);
            var away = (p0 - V2Space.FieldOrigin).normalized;
            list.Add(Towards(name, p0 + away * (distance + _root.RadiusOf(id)) + Vector3.up * 0.4f, p0, effects));
        }

        private void Pose(View v) => _root.Player.Teleport(v.Eye - new Vector3(0f, PlayerController.EyeOffset, 0f), v.Yaw, v.Pitch);

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
            {
                yield return null;
            }
        }

        private IEnumerator Hold(View v, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                Pose(v);
                yield return null;
            }
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            yield return null;
        }

        // ------------------------------------------------------------------ frames

        private IEnumerator Pairs(List<View> views)
        {
            LookSettings.HallBoost = 0.25f;
            foreach (var v in views)
            {
                LookSettings.Effects = LookEffects.None;
                yield return Hold(v, 1.2f); // near tier, probes and the interior blend settle
                yield return Shot(v.Name + "_0_before");
                for (int i = 0; i < 8; i++)
                {
                    var e = (LookEffects)(1 << i);
                    if ((v.Effects & e) == 0 || e == LookEffects.Recycler)
                    {
                        continue;
                    }

                    LookSettings.Effects = e;
                    yield return Hold(v, 0.5f);
                    yield return Shot(v.Name + "_" + Names[i]);
                }

                LookSettings.Effects = LookEffects.All;
                yield return Hold(v, 0.6f);
                yield return Shot(v.Name + "_9_all");
            }

            // three brightness levels of the hall
            foreach (string name in new[] { "hall", "hall_console" })
            {
                var v = views.Find(x => x.Name == name);
                foreach (float level in LookSettings.HallLevels)
                {
                    LookSettings.HallBoost = level;
                    yield return Hold(v, 0.6f);
                    yield return Shot(name + "_level_" + Mathf.RoundToInt(level * 100f));
                }
            }

            LookSettings.HallBoost = 0.25f;

            // the shared atlas with and without its glow map (never on in the game)
            var atlasView = views.Find(x => x.Name == "field");
            LookSettings.Effects = LookEffects.Bloom;
            yield return Hold(atlasView, 0.8f);
            yield return Shot("atlas_glow_off");
            LookSettings.AtlasGlow = true;
            yield return Hold(atlasView, 0.5f);
            yield return Shot("atlas_glow_on");
            LookSettings.AtlasGlow = false;

            // the planet from four sides, both kinds of its light (the spin is stopped, so every pair shows the same side)
            var earth = GameObject.Find(PrototypeWorldBuilder.RootName + "/Environment/Earth");
            if (earth != null)
            {
                var turned = earth.transform.localRotation;
                var spin = earth.GetComponent<Spinner>();
                spin.enabled = false;
                var earthView = views.Find(x => x.Name == "earth");
                foreach (int side in new[] { -20, -110, -200, -290 })
                {
                    earth.transform.localRotation = Quaternion.Euler(18f, 0f, -12f) * Quaternion.Euler(0f, side, 0f);
                    LookSettings.Effects = LookEffects.None;
                    yield return Hold(earthView, 0.4f);
                    yield return Shot("earth_side" + -side + "_0_before");
                    LookSettings.Effects = LookEffects.Earth;
                    foreach (bool night in new[] { false, true })
                    {
                        LookSettings.NightEarth = night;
                        yield return Hold(earthView, 0.4f);
                        yield return Shot("earth_side" + -side + (night ? "_6_night" : "_6_day"));
                    }

                    LookSettings.NightEarth = false;
                }

                earth.transform.localRotation = turned;
                spin.enabled = true;
            }

            yield return FlashSequence(views.Find(x => x.Name == "recycler"));
            yield return Container();
        }

        private IEnumerator FlashSequence(View v)
        {
            float[] moments = { 0.06f, 0.2f, 0.4f, 0.65f };
            foreach (bool on in new[] { false, true })
            {
                LookSettings.Effects = on ? LookEffects.All : LookEffects.None;
                foreach (float at in moments)
                {
                    yield return Hold(v, 1.6f); // each moment of its own delivery: writing a frame takes longer than the flash
                    _root.Furnace.Flash(40);
                    yield return Hold(v, at);
                    yield return Shot("flash_" + (on ? "after" : "before") + "_" + Mathf.RoundToInt(at * 1000f) + "ms");
                }
            }
        }

        private IEnumerator Container()
        {
            _root.Game.Wallet.TryAdd(5_000_000_000_00L); // visual QA only
            foreach (var it in _root.Game.Catalog.Items)
            {
                if (it.Id.IndexOf("container", StringComparison.OrdinalIgnoreCase) >= 0 && _root.Game.Shop.LevelOf(it.Id) == 0)
                {
                    _root.TryBuy(it.Id);
                }
            }

            var c = _root.Containers.Find(1);
            if (c == null)
            {
                _log.AppendLine("container: not available");
                yield break;
            }

            _root.Containers.SetPosition(c, -40f, 8f, 0f);
            _root.Containers.SetMode(c, V2ContainerMode.Anchored);
            var p = V2Space.ToWorld(c.X, c.Y, c.Z);
            foreach (bool on in new[] { false, true })
            {
                var v = Towards("container", p + new Vector3(2.5f, 1.5f, -4.5f), p, LookEffects.None);
                LookSettings.Effects = on ? LookEffects.All : LookEffects.None;
                yield return Hold(v, on ? 0.6f : 4f);
                yield return Shot("container_" + (on ? "9_all" : "0_before"));
            }
        }

        // ------------------------------------------------------------------ cost

        private const int Blocks = 8, Settle = 12, Measured = 60;

        private IEnumerator Cost(List<View> views)
        {
            using var gpu = ProfilerRecorder.StartNew(ProfilerCategory.Render, "GPU Frame Time");
            using var cpu = ProfilerRecorder.StartNew(ProfilerCategory.Render, "CPU Main Thread Frame Time");
            var csv = new StringBuilder("view,effect,frame_off_ms,frame_on_ms,frame_added_ms,gpu_off_ms,gpu_on_ms,gpu_added_ms,cpu_off_ms,cpu_on_ms\n");
            foreach (string name in new[] { "field", "ship", "recycler", "hall" })
            {
                var v = views.Find(x => x.Name == name);
                LookSettings.Effects = LookEffects.None;
                yield return Hold(v, 2f);
                for (int i = 0; i <= 8; i++)
                {
                    var e = i < 8 ? (LookEffects)(1 << i) : LookEffects.All;
                    var frame = new[] { new List<float>(), new List<float>() };
                    var g = new double[2];
                    var c = new double[2];
                    for (int b = 0; b < Blocks * 2; b++)
                    {
                        int on = (b + b / 2) % 2; // off on on off: a steady drift adds the same to both
                        LookSettings.Effects = on == 1 ? e : LookEffects.None;
                        for (int f = 0; f < Settle + Measured; f++)
                        {
                            Pose(v);
                            if (i >= 7 && name == "recycler" && f % 30 == 0)
                            {
                                _root.Furnace.Flash(20); // the flash costs only while it burns
                            }

                            yield return null;
                            if (f >= Settle)
                            {
                                frame[on].Add(Time.unscaledDeltaTime * 1000f);
                                g[on] += gpu.Valid ? gpu.LastValue * 1e-6 : 0.0;
                                c[on] += cpu.Valid ? cpu.LastValue * 1e-6 : 0.0;
                            }
                        }
                    }

                    double off = TrimmedMean(frame[0]), with = TrimmedMean(frame[1]), n = Blocks * Measured;
                    csv.Append(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:0.00},{3:0.00},{4:0.00},{5:0.00},{6:0.00},{7:0.00},{8:0.00},{9:0.00}\n",
                        name, i < 8 ? Names[i] : "all", off, with, with - off, g[0] / n, g[1] / n, (g[1] - g[0]) / n, c[0] / n, c[1] / n));
                    File.WriteAllText(Path.Combine(_dir, "look_cost.csv"), csv.ToString());
                }
            }
        }

        /// <summary>The mean without the slowest and fastest 5 % of frames (one hitch would otherwise hide a tenth of a millisecond).</summary>
        public static double TrimmedMean(List<float> values)
        {
            if (values.Count == 0)
            {
                return 0.0;
            }

            var s = new List<float>(values);
            s.Sort();
            int cut = s.Count / 20;
            double sum = 0;
            for (int i = cut; i < s.Count - cut; i++)
            {
                sum += s[i];
            }

            return sum / (s.Count - 2 * cut);
        }
    }
}
