using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// QA of the tools' feel (QA mode only, isolated profile, seed 1, High): <c>-sc-qa &lt;dir&gt; -sc-feel-capture &lt;dir&gt;</c> writes the
    /// five tool effects moment by moment (game time advances 1/60 s per frame, so writing a picture does not skip the effect), the
    /// recoil, the pickup number, the PDA advice, the new sounds as WAV files, and what the effects add to the frame time.
    /// </summary>
    public sealed class V2FeelCapture : MonoBehaviour
    {
        private static string _dir;
        private V2Root _root;
        private V2ToolFx _fx;
        private ScriptedInputSource _input;
        private readonly StringBuilder _log = new StringBuilder();
        private Vector3 _eye, _target;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            _dir = V2QaMode.Value("-sc-feel-capture");
            if (_dir == null || !V2QaMode.TryEnter("V2FeelCapture"))
            {
                _dir = null;
                return;
            }

            Directory.CreateDirectory(_dir);
            V2Root.SeedOverride ??= 1UL;
            var go = new GameObject("V2FeelCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<V2FeelCapture>();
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
            _input = new ScriptedInputSource();
            _root.Input.SetSource(_input);
            _root.CloseTitle();
            yield return Frames(90);
            _fx = FindAnyObjectByType<V2ToolFx>();
            _log.AppendLine("screen=" + Screen.width + "x" + Screen.height + " effects=" + (_fx != null));
            WriteSounds();

            yield return Shop("gravity"); // a new run: not enough money
            // bare hands first: the pickup number and the advice need no equipment
            yield return Aim(V2SizeClass.Small, 2.6f);
            Time.captureDeltaTime = 1f / 60f;
            _log.AppendLine("hand click: " + _root.HandClick());
            yield return Hold(6);
            yield return Shot("00_pickup_number");
            yield return Hold(80);
            Time.captureDeltaTime = 0f;

            _root.Game.Wallet.TryAdd(5_000_000_000_00L); // visual QA only
            yield return Shop("gravity", "gravity_capacity", "net_power", "graviton_rate", "phase", "relay", "backpack", "oxygen", "jetpack", "furnace_yield",
                "container_capacity", "collector_count", "collector_power");
            foreach (var it in _root.Game.Catalog.Items)
            {
                bool drones = it.Id.StartsWith("collector", StringComparison.Ordinal) || it.Id.StartsWith("container", StringComparison.Ordinal);
                while (!drones && _root.Game.Shop.LevelOf(it.Id) < it.MaxLevel && _root.TryBuy(it.Id))
                {
                }
            }

            yield return Stages();
            yield return Held(V2Tool.Gravity, "1_gravity", 6f, 5, 14, 24, 40);
            yield return Fired(V2Tool.Net, "2_net", 9f, 2, 6, 12, 18, 30);
            yield return Held(V2Tool.Graviton, "3_graviton", 9f, 6, 20, 36, 60);
            yield return Fired(V2Tool.Phase, "4_phase", 14f, 4, 12, 18, 28, 40);
            yield return Fired(V2Tool.Relay, "5_relay", 14f, 5, 14, 18, 26, 40);
            yield return Cost();
            File.WriteAllText(Path.Combine(_dir, "feel_log.txt"), _log.ToString());
            Application.Quit(0);
        }

        // ------------------------------------------------------------------ frames

        /// <summary>The shop card of each item at rest and right after the buy button (bought or refused), with the slowest frame.</summary>
        private IEnumerator Shop(params string[] items)
        {
            var hud = FindAnyObjectByType<V2Hud>();
            for (int i = 0; i < 6000 && !(hud.WarmedUp && hud.Rehearsed); i++)
            {
                yield return null;
            }

            yield return Frames(3); // the frame that wrote the sound files is not the shop's
            _root.SetShopOpen(true);
            foreach (string id in items)
            {
                hud.OpenShopItem(id);
                float worst = 0f;
                for (int i = 0; i < 40; i++)
                {
                    yield return null;
                    worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                }

                yield return Shot("6_shop_" + id);
                yield return Frames(20);
                bool bought = hud.BuySelected();
                yield return Frames(6);
                yield return Shot("6_shop_" + id + (bought ? "_bought" : "_refused"));
                yield return Frames(40);
                _log.AppendLine("shop " + id + ": bought=" + bought + " worst_ms=" + (worst * 1000f).ToString("0.0", CultureInfo.InvariantCulture)
                    + " draw_ms=" + hud.ShopDrawMs.ToString("0.00", CultureInfo.InvariantCulture) + " hologram=" + (hud.Hologram.Picture(0) != null));
            }

            _root.SetShopOpen(false);
        }

        /// <summary>Every tool in the hands at its three upgrade stages.</summary>
        private IEnumerator Stages()
        {
            foreach (var tool in new[] { V2Tool.Gravity, V2Tool.Net, V2Tool.Graviton, V2Tool.Phase, V2Tool.Relay })
            {
                for (int stage = 1; stage <= ToolTierKit.Stages; stage++)
                {
                    V2ViewModelHost.QaStage = stage;
                    yield return Ready(tool, 9f);
                    yield return Shot("7_stage_" + V2ToolStage.IdOf(tool) + "_" + stage);
                }
            }

            V2ViewModelHost.QaStage = 0;
        }

        private IEnumerator Held(V2Tool tool, string name, float distance, params int[] moments)
        {
            yield return Ready(tool, distance);
            Time.captureDeltaTime = 1f / 60f;
            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
            yield return Moments(name, moments);
            _input.Held = default;
            Time.captureDeltaTime = 0f;
            yield return Hold(30);
        }

        private IEnumerator Fired(V2Tool tool, string name, float distance, params int[] moments)
        {
            yield return Ready(tool, distance);
            Time.captureDeltaTime = 1f / 60f;
            int n = tool == V2Tool.Relay ? _root.FireRelay() : _root.FireNet(tool);
            _log.AppendLine(name + ": caught " + n);
            yield return Moments(name, moments);
            yield return Hold(60);
            Time.captureDeltaTime = 0f;
        }

        private IEnumerator Ready(V2Tool tool, float distance)
        {
            _root.QaEmptyHolds();
            _root.SelectTool(tool);
            yield return Aim(V2SizeClass.Medium, distance);
        }

        private IEnumerator Moments(string name, int[] moments)
        {
            int at = 0;
            foreach (int m in moments)
            {
                yield return Hold(m - at);
                at = m;
                yield return Shot(name + "_" + (m * 1000 / 60).ToString("0000", CultureInfo.InvariantCulture) + "ms");
                _log.AppendLine(name + " frame " + m + ": quads=" + (_fx != null ? _fx.Quads : 0) + " pulls=" + _root.PullCount);
            }
        }

        private IEnumerator Aim(V2SizeClass size, float distance)
        {
            V2Space.ToField(V2Space.AirlockPosition, out float fx, out float fy, out float fz);
            int id = _root.Field.Nearest(fx, fy, fz, 200f, p => _root.IsVisible(p) && _root.Game.Ledger.SizeOf(p) == size && (_root.PositionOf(p) - V2Space.FieldOrigin).magnitude > 30f);
            _target = _root.PositionOf(id);
            var away = (_target - V2Space.FieldOrigin).normalized;
            _eye = _target + away * (distance + _root.RadiusOf(id));
            yield return Hold(70); // near tier and exposure settle, the tool comes up
        }

        private IEnumerator Hold(int frames)
        {
            var d = (_target - _eye).normalized;
            for (int i = 0; i < frames; i++)
            {
                _root.Player.Teleport(_eye - new Vector3(0f, PlayerController.EyeOffset, 0f), Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Asin(d.y) * Mathf.Rad2Deg);
                yield return null;
            }
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
            {
                yield return null;
            }
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }

        // ------------------------------------------------------------------ cost: the same shots with the effects drawn and not drawn

        private IEnumerator Cost()
        {
            if (_fx == null)
            {
                yield break;
            }

            var csv = new StringBuilder("tool,frame_off_ms,frame_on_ms,frame_added_ms,quads_max\n");
            foreach (var tool in new[] { V2Tool.Graviton, V2Tool.Phase })
            {
                yield return Ready(tool, 12f);
                var frame = new[] { new List<float>(), new List<float>() };
                int quads = 0;
                for (int b = 0; b < 12; b++)
                {
                    int on = (b + b / 2) % 2; // off on on off: a steady drift adds the same to both
                    _fx.Show(on == 1);
                    _root.QaEmptyHolds();
                    _input.Held = new PlayerInputFrame { PrimaryHeld = tool == V2Tool.Graviton };
                    float next = 0f;
                    for (float t = 0f; t < 2.4f; t += Time.unscaledDeltaTime)
                    {
                        if (tool == V2Tool.Phase && t >= next)
                        {
                            next = t + 1.2f;
                            _root.QaEmptyHolds();
                            _root.FireNet(tool);
                        }

                        yield return Hold(1);
                        quads = Mathf.Max(quads, _fx.Quads);
                        if (t > 0.3f)
                        {
                            frame[on].Add(Time.unscaledDeltaTime * 1000f);
                        }
                    }
                }

                _input.Held = default;
                double off = V2LookCapture.TrimmedMean(frame[0]), with = V2LookCapture.TrimmedMean(frame[1]);
                csv.Append(string.Format(CultureInfo.InvariantCulture, "{0},{1:0.00},{2:0.00},{3:0.00},{4}\n", tool, off, with, with - off, quads));
                File.WriteAllText(Path.Combine(_dir, "feel_cost.csv"), csv.ToString());
            }

            _fx.Show(true);
        }

        // ------------------------------------------------------------------ sounds

        private void WriteSounds()
        {
            var sfx = FindAnyObjectByType<ProceduralSfx>();
            foreach (var kind in new[] { SfxKind.NetFire, SfxKind.NetCatch, SfxKind.PhaseShot, SfxKind.RelayShot, SfxKind.ToolMiss, SfxKind.Denied, SfxKind.GravitonStart, SfxKind.GravitonStop, SfxKind.BackpackFull, SfxKind.Pickup, SfxKind.Deposit, SfxKind.Warning })
            {
                var clip = sfx != null ? sfx.ClipOf(kind) : null;
                if (clip == null)
                {
                    continue;
                }

                clip.LoadAudioData();
                var data = new float[clip.samples * clip.channels];
                if (!clip.GetData(data, 0))
                {
                    _log.AppendLine("sound " + kind + ": no data");
                    continue;
                }

                using var w = new BinaryWriter(File.Create(Path.Combine(_dir, "sound_" + kind + ".wav")));
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + data.Length * 2);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)clip.channels);
                w.Write(clip.frequency);
                w.Write(clip.frequency * clip.channels * 2);
                w.Write((short)(clip.channels * 2));
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(data.Length * 2);
                float peak = 0f;
                foreach (float s in data)
                {
                    peak = Mathf.Max(peak, Mathf.Abs(s));
                    w.Write((short)(Mathf.Clamp(s, -1f, 1f) * 32767f));
                }

                _log.AppendLine("sound " + kind + ": " + clip.length.ToString("0.00", CultureInfo.InvariantCulture) + " s peak " + peak.ToString("0.00", CultureInfo.InvariantCulture));
            }
        }
    }
}
