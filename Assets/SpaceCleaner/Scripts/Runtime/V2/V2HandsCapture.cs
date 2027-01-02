using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.3 visual QA of the Robo Hand: <c>-sc-qa &lt;dir&gt; -sc-v2-hands &lt;dir&gt;</c> (QA mode only, isolated profile).
    /// Real frames of the build for every hand state the owner asked to check: idle in space and in the ship, a piece in
    /// reach, a one-click pickup at four moments, rapid clicks, flight with boost (driven by scripted input, not teleports),
    /// a fast turn, the scanner, the shop terminal, the furnace, the five tools, FOV 90 and a 21:9 window. Each frame also
    /// logs the hand state (<see cref="ToolViewModel.CurrentAction"/>) so the pictures can be matched to the states.
    /// Tools come from QA credits: visual QA only, never economy evidence.
    /// </summary>
    public sealed class V2HandsCapture : MonoBehaviour
    {
        private static string _dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            _dir = V2QaMode.Value("-sc-v2-hands");
            if (_dir == null || !V2QaMode.TryEnter("V2HandsCapture"))
            {
                _dir = null;
                return;
            }

            Directory.CreateDirectory(_dir);
            V2Root.SeedOverride ??= 1UL;
            var go = new GameObject("V2HandsCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<V2HandsCapture>();
        }

        private readonly StringBuilder _log = new StringBuilder();
        private V2Root _root;
        private ScriptedInputSource _input;
        private ToolViewModel _vm;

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

            yield return Frames(30);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60; // stable frame pacing: the animation timelines are in seconds
            _input = new ScriptedInputSource();
            _root.Input.SetSource(_input);
            _vm = FindAnyObjectByType<ToolViewModel>();
            GameSettings.Language = GameLanguage.Russian; // the owner's language; QA settings live in memory only
            var root = _root;

            // 1. idle: in the hall, and in space inside the clear zone looking at the hull (nothing in reach)
            yield return Pose("h01_idle_ship", V2WorldBuilder.SpawnLocal + new Vector3(0f, 0f, 2f), 180f, 4f, 1.5f);
            var clear = V2Space.FieldOrigin + new Vector3(0f, 1f, -24f);
            yield return Pose("h02_idle_space", clear, 0f, 2f, 2.0f);

            // 2. a piece in reach (prepare), then the one-click pickup at four moments of the 0.9 s animation
            yield return AimSmall("h03_prepare", 1.1f);
            if (root.AimPiece >= 0)
            {
                root.HandClick();
                yield return Seconds(0.08f);
                yield return Capture("h04_grab_a_reach");
                yield return Seconds(0.14f);
                yield return Capture("h04_grab_b_close");
                yield return Seconds(0.20f);
                yield return Capture("h04_grab_c_hold");
                yield return Seconds(0.35f);
                yield return Capture("h04_grab_d_release");
            }

            // 3. rapid clicks: three pickups 0.15 s apart (every click takes its piece; the animation restarts)
            yield return AimSmall("h05_rapid_start", 1.1f);
            for (int k = 0; k < 3; k++)
            {
                yield return AimSmall(null, 1.1f);
                root.HandClick();
                yield return Seconds(0.15f);
            }

            yield return Capture("h05_rapid_clicks");

            // 4. flight with the jetpack: scripted input only (inertia and sway come from the real motion)
            yield return Pose(null, clear, 180f, 0f, 0.5f);
            _input.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f), Boost = true };
            yield return Seconds(1.2f);
            yield return Capture("h06_flight_boost");
            _input.Held = new PlayerInputFrame { Move = new Vector2(0f, -1f) };
            yield return Seconds(0.8f);
            yield return Capture("h07_flight_back");
            _input.Held = default;
            for (int i = 0; i < 12; i++)
            {
                _input.Press(new PlayerInputFrame { LookDelta = new Vector2(60f, 0f) });
                yield return null;
            }

            yield return Capture("h08_fast_turn");
            yield return Seconds(1.0f);

            // 5. the scanner, the shop terminal and the furnace
            yield return Pose(null, clear, 0f, 2f, 1.0f);
            var hud = FindAnyObjectByType<V2Hud>();
            if (hud != null)
            {
                hud.ResetScanCooldown();
                hud.Scan();
            }

            yield return Seconds(0.6f);
            yield return Capture("h09_scanner");
            yield return Seconds(1.5f);

            // the wrist computer: the left arm comes up and the PDA opens
            yield return Pose(null, clear, 0f, 2f, 1.0f);
            root.SetStatsOpen(true);
            yield return Seconds(0.25f);
            yield return Capture("h15_pda_raising");
            yield return Seconds(1.2f);
            yield return Capture("h15_pda");
            root.SetStatsOpen(false);
            yield return Seconds(0.8f);

            // a letter: the arm signals by itself, then the PDA opens on it; the other tabs after that
            root.DeliverLetter("contract_update");
            root.DeliverLetter("letter_mira_1");
            yield return Seconds(1.3f);
            yield return Capture("h16_letter_signal");
            yield return Seconds(3.2f);
            yield return Capture("h17_letter_waiting");
            root.SetStatsOpen(true);
            yield return Seconds(1.2f);
            yield return Capture("h18_pda_letter");
            var pda = FindAnyObjectByType<V2PdaScreen>();
            for (int page = 1; pda != null && page < V2PdaScreen.PageCount; page++)
            {
                pda.Show((V2PdaScreen.Page)page);
                yield return Seconds(0.2f);
                yield return Capture("h19_pda_" + ((V2PdaScreen.Page)page).ToString().ToLowerInvariant());
            }

            root.SetStatsOpen(false);
            yield return Seconds(0.8f);

            var terminal = FindAnyObjectByType<V2ShopTerminal>();
            if (terminal != null)
            {
                var tp = terminal.transform.position;
                var toMid = new Vector3(0f, tp.y, V2WorldBuilder.HallMidZ) - tp;
                toMid.y = 0f;
                var eye = tp + (toMid.sqrMagnitude > 0.01f ? toMid.normalized : Vector3.forward) * 1.4f;
                eye.y = tp.y + 0.45f;
                yield return Look("h10_terminal", eye, tp, 1.5f);
            }

            var intake = root.Furnace.IntakePoint;
            var fromShip = (intake - V2Space.FieldOrigin);
            fromShip.y = 0f;
            yield return Look("h11_furnace", intake + fromShip.normalized * 2.2f + Vector3.up * 0.3f, intake, 1.5f);

            // 6. the six tools in hand (QA credits)
            root.Game.Wallet.TryAdd(5_000_000_000_00L);
            foreach (var it in root.Game.Catalog.Items)
            {
                while (root.Game.Shop.LevelOf(it.Id) < Math.Min(it.MaxLevel, 1) && root.TryBuy(it.Id))
                {
                }
            }

            var tools = new[] { V2Tool.Hands, V2Tool.Gravity, V2Tool.Net, V2Tool.Graviton, V2Tool.Phase, V2Tool.Relay };
            for (int i = 0; i < tools.Length; i++)
            {
                root.SelectTool(tools[i]);
                yield return Pose("h12_tool_" + (i + 1) + "_" + tools[i].ToString().ToLowerInvariant(), clear, 180f, 0f, 1.6f);
            }

            root.SelectTool(V2Tool.Hands);

            // 7. FOV 90 and a 21:9 window
            float fov = GameSettings.FieldOfView;
            GameSettings.FieldOfView = 90f; // in memory only (QA mode)
            root.ApplySettings();
            yield return Pose("h13_fov90", clear, 0f, 2f, 1.5f);
            GameSettings.FieldOfView = fov;
            root.ApplySettings();
            int w = Screen.width, h = Screen.height;
            var mode = Screen.fullScreenMode;
            Screen.SetResolution(2520, 1080, FullScreenMode.Windowed);
            yield return Pose("h14_ultrawide", clear, 0f, 2f, 2.0f);
            Screen.SetResolution(w, h, mode);
            yield return Frames(10);

            File.WriteAllText(Path.Combine(_dir, "hands_log.txt"), _log.ToString());
            Application.Quit(0);
        }

        private IEnumerator AimSmall(string name, float distance)
        {
            var root = _root;
            V2Space.ToField(root.Player.Head.position, out float fx, out float fy, out float fz);
            int id = root.Field.Nearest(fx, fy, fz, 200f, p => root.IsVisible(p) && root.Game.Ledger.SizeOf(p) == V2SizeClass.Small);
            if (id < 0)
            {
                _log.AppendLine((name ?? "aim") + ": no small object");
                yield break;
            }

            var tp = root.PositionOf(id);
            var away = (tp - V2Space.FieldOrigin).normalized;
            var eye = tp - away * (distance + root.RadiusOf(id)) + Vector3.up * 0.15f;
            yield return Look(name, eye, tp, 0.6f);
        }

        private IEnumerator Look(string name, Vector3 eye, Vector3 target, float settle)
        {
            var dir = (target - eye).normalized;
            yield return Pose(name, eye - new Vector3(0f, PlayerController.EyeOffset, 0f), Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, -Mathf.Asin(dir.y) * Mathf.Rad2Deg, settle);
        }

        /// <summary>Holds the player at a viewpoint for <paramref name="settle"/> seconds (the hands ease in), then captures.</summary>
        private IEnumerator Pose(string name, Vector3 pos, float yaw, float pitch, float settle)
        {
            _input.Held = default;
            float until = Time.time + settle;
            while (Time.time < until)
            {
                _root.Player.Teleport(pos, yaw, pitch);
                yield return null;
            }

            if (name != null)
            {
                yield return Capture(name);
            }
        }

        private IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
            _log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}: right={1} left={2} tool={3} aim={4} fov={5:0} screen={6}x{7}",
                name, _vm != null ? _vm.CurrentAction.ToString() : "-", _vm != null ? _vm.LeftAction.ToString() : "-", _root.SelectedTool,
                _root.AimPiece, _root.ViewCamera != null ? _root.ViewCamera.fieldOfView : 0f, Screen.width, Screen.height));
            yield return null;
        }

        private static IEnumerator Seconds(float s)
        {
            float until = Time.time + s;
            while (Time.time < until)
            {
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
    }
}
