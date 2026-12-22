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
    /// QA capture for V2 builds: <c>-sc-qa &lt;dir&gt; -sc-v2-capture &lt;dir&gt; [-sc-v2-seed N]</c> (QA mode only, isolated profile).
    /// Poses the player at fixed viewpoints and writes real frames of the build (1920x1080 when the window is) plus a frame-time
    /// line per pose. V2.2 acceptance set (prompt 22): start, hall, shop, airlock, overview, near debris, sizes, the Robo Hand,
    /// every tool, a pickup, the scanner, the furnace, the three drone types, a buoy, a container, the HUD and compass, the
    /// return-home cutscene. Tools, drones and the ending are reached with QA credits and a QA fast-forward: visual QA only,
    /// never economy evidence.
    /// </summary>
    public sealed class V2CaptureDriver : MonoBehaviour
    {
        private static string _dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            _dir = V2QaMode.Value("-sc-v2-capture");
            if (_dir == null || !V2QaMode.TryEnter("V2CaptureDriver"))
            {
                _dir = null;
                return;
            }

            Directory.CreateDirectory(_dir);
            V2Root.SeedOverride ??= 1UL;
            var go = new GameObject("V2CaptureDriver");
            DontDestroyOnLoad(go);
            go.AddComponent<V2CaptureDriver>();
        }

        private readonly StringBuilder _log = new StringBuilder();
        private V2Root _root;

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

            for (int i = 0; i < 30; i++)
            {
                yield return null;
            }

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            GameSettings.Language = GameLanguage.Russian; // V2.3: QA settings live in memory only, so set the owner's language explicitly
            var root = _root;
            var spawn = V2WorldBuilder.SpawnLocal;
            yield return Shot("01_start_hall", spawn, 180f, 0f);
            yield return Shot("02_hall_interior", spawn + new Vector3(4f, 0f, 3f), 210f, -5f);
            root.SetShopOpen(true);
            yield return Shot("03_shop", spawn + new Vector3(0f, 0f, 5f), 0f, 0f);
            root.SetShopOpen(false);
            yield return Shot("04_airlock_exit", new Vector3(0f, 0.9f, -5.5f), 180f, -3f);
            yield return Shot("05_overview_from_space", V2Space.FieldOrigin + new Vector3(-26f, 12f, -24f), 45f, 18f);
            yield return Shot("06_ship_in_the_centre", V2Space.FieldOrigin + new Vector3(0f, 18f, -60f), 0f, 12f);
            yield return Shot("07_furnace", root.Furnace.IntakePoint + new Vector3(-3f, 0.3f, -6f), 25f, 2f);

            // near debris and the different sizes: stand 2.5 m from the nearest small, medium and large objects
            yield return AimAt("08_near_small", V2SizeClass.Small, 2.4f);
            yield return AimAt("09_size_medium", V2SizeClass.Medium, 3.5f);
            yield return AimAt("10_size_large", V2SizeClass.Large, 7f);

            // the Robo Hand: idle in space, then the moment of a one-click pickup
            yield return AimAt("11_robo_hand", V2SizeClass.Small, 2.6f);
            if (root.AimPiece >= 0)
            {
                root.HandClick();
                yield return ShotHere("12_pickup_moment", 6);
            }

            // QA credits: every tool and the fleet for the visual checks
            root.Game.Wallet.TryAdd(5_000_000_000_00L);
            foreach (var it in root.Game.Catalog.Items)
            {
                while (root.Game.Shop.LevelOf(it.Id) < Math.Min(it.MaxLevel, it.Id.EndsWith("_count", StringComparison.Ordinal) ? 3 : 1) && root.TryBuy(it.Id))
                {
                }
            }

            root.SelectTool(V2Tool.Magnet);
            yield return AimAt("13_tool_magnet", V2SizeClass.Small, 6f);
            root.SelectTool(V2Tool.Net);
            yield return AimAt("14_tool_net", V2SizeClass.Small, 8f);
            root.FireNet();
            yield return ShotHere("15_net_shot", 8);
            root.SelectTool(V2Tool.Gravity);
            yield return AimAt("16_tool_gravity", V2SizeClass.Medium, 6f);
            root.SelectTool(V2Tool.Grabber);
            yield return AimAt("17_tool_grabber", V2SizeClass.Large, 9f);

            // scanner pulse
            var hud = FindAnyObjectByType<V2Hud>();
            root.SelectTool(V2Tool.Hands);
            yield return Shot("18_scanner_pose", V2Space.FieldOrigin + new Vector3(0f, 2f, -50f), 180f, 0f);
            if (hud != null)
            {
                hud.ResetScanCooldown();
                hud.Scan();
            }

            yield return ShotHere("19_scanner", 10);

            // buoy, container and drones working for a while
            for (int b = 0; b < root.Buoys.Owned; b++)
            {
                float a = b * 2.1f;
                root.Buoys.Place(Mathf.Cos(a) * 45f, Mathf.Sin(a) * 45f, 0f);
            }

            var c1 = root.Containers.Find(1);
            if (c1 != null)
            {
                root.Containers.SetPosition(c1, -40f, 8f, 0f);
                root.Containers.SetMode(c1, V2ContainerMode.Anchored);
            }

            for (int i = 0; i < 600; i++)
            {
                yield return null; // ten seconds of drones and buoys at work
            }

            var b1 = root.Buoys.Find(1);
            if (b1 != null && b1.Placed)
            {
                var bp = V2Space.ToWorld(b1.X, b1.Y, b1.Z);
                yield return Shot("20_buoy", bp + new Vector3(0f, 1.2f, -7f), 0f, 5f);
            }

            if (c1 != null)
            {
                var cp = V2Space.ToWorld(c1.X, c1.Y, c1.Z);
                yield return Shot("21_container", cp + new Vector3(2f, 1.5f, 8f), 190f, 6f);
            }

            yield return DroneShot("22_drone_collector", root.Fleet.Collectors);
            yield return DroneShot("23_drone_transporter", root.Fleet.Transporters);
            yield return DroneShot("24_drone_heavy", root.Fleet.Heavies);

            // the HUD and compass in normal play (EN copy too)
            yield return AimAt("25_hud_compass_ru", V2SizeClass.Small, 3f);
            GameSettings.Language = GameLanguage.English;
            yield return ShotHere("26_hud_compass_en", 10);
            GameSettings.Language = GameLanguage.Russian;

            // the ending: QA fast-forward (the ledger burns the rest) to show the return-home cutscene
            FastForwardToEnd(root);
            if (root.TryLaunchHome())
            {
                for (int i = 0; i < 240; i++)
                {
                    yield return null;
                }

                yield return Capture("27_cutscene");
            }

            _log.AppendLine("near_active=" + root.FieldView.ActiveNearCount + " drawn=" + root.FieldView.DrawnInstances + " calls=" + root.FieldView.DrawCalls);
            File.WriteAllText(Path.Combine(_dir, "capture_log.txt"), _log.ToString());
            Application.Quit(0);
        }

        private static void FastForwardToEnd(V2Root root)
        {
            var g = root.Game;
            var batch = new List<int>();
            for (int id = 0; id < g.Ledger.OriginalCount; id++)
            {
                if (g.Ledger.StateOf(id) == V2PieceState.Reserved)
                {
                    g.Ledger.TryRelease(id, g.Ledger.OwnerOf(id)); // QA only: a drone's pending target
                }

                if (g.Ledger.StateOf(id) == V2PieceState.InWorld && g.Ledger.TryPickUp(id, 97))
                {
                    batch.Add(id);
                }
            }

            g.DeliverAll(batch, 97);
            batch.Clear();
            g.Ledger.ForEachHeld((p, st, owner) => batch.Add(p));
            foreach (int p in batch)
            {
                // QA only: whatever drones, buoys or containers hold goes to the furnace too
                int owner = g.Ledger.OwnerOf(p);
                if (g.Ledger.StateOf(p) == V2PieceState.InContainer)
                {
                    g.Ledger.TryTakeFromContainer(p, -owner, 97);
                    owner = 97;
                }

                g.Deliver(p, owner);
            }

            g.Advance(0.1);
        }

        private IEnumerator DroneShot(string name, IReadOnlyList<V2Drone> drones)
        {
            if (drones.Count == 0)
            {
                yield break;
            }

            var d = drones[0];
            var p = V2Space.ToWorld(d.X, d.Y, d.Z);
            var eye = p + new Vector3(3f, 1.2f, 3f);
            var dir = (p - eye).normalized;
            yield return Shot(name, eye - new Vector3(0f, PlayerController.EyeOffset, 0f), Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, -Mathf.Asin(dir.y) * Mathf.Rad2Deg, follow: () =>
            {
                var q = V2Space.ToWorld(d.X, d.Y, d.Z);
                var e = q + new Vector3(3f, 1.2f, 3f);
                var dd = (q - e).normalized;
                _root.Player.Teleport(e - new Vector3(0f, PlayerController.EyeOffset, 0f), Mathf.Atan2(dd.x, dd.z) * Mathf.Rad2Deg, -Mathf.Asin(dd.y) * Mathf.Rad2Deg);
            });
        }

        /// <summary>Stands <paramref name="distance"/> m from the nearest free object of a size class near the airlock and aims at it.</summary>
        private IEnumerator AimAt(string name, V2SizeClass size, float distance)
        {
            var root = _root;
            V2Space.ToField(V2Space.AirlockPosition, out float fx, out float fy, out float fz);
            int id = root.Field.Nearest(fx, fy, fz, 200f, p => root.IsVisible(p) && root.Game.Ledger.SizeOf(p) == size);
            if (id < 0)
            {
                _log.AppendLine(name + ": no object of size " + size);
                yield break;
            }

            var tp = root.PositionOf(id);
            var away = (tp - V2Space.FieldOrigin).normalized;
            var eye = tp - away * (distance + root.RadiusOf(id)) + Vector3.up * 0.3f;
            var dir = (tp - eye).normalized;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, pitch = -Mathf.Asin(dir.y) * Mathf.Rad2Deg;
            yield return Shot(name, eye - new Vector3(0f, PlayerController.EyeOffset, 0f), yaw, pitch);
            _log.AppendLine(name + ": target=" + id + " aim_piece=" + root.AimPiece + " dist=" + root.AimDistance.ToString("0.0", CultureInfo.InvariantCulture));
        }

        private IEnumerator ShotHere(string name, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                yield return null;
            }

            yield return Capture(name);
        }

        private IEnumerator Shot(string name, Vector3 pos, float yaw, float pitch, Action follow = null)
        {
            var root = _root;
            for (int i = 0; i < 25; i++)
            {
                if (follow != null)
                {
                    follow();
                }
                else
                {
                    root.Player.Teleport(pos, yaw, pitch);
                }

                yield return null;
            }

            float sum = 0f, worst = 0f;
            for (int i = 0; i < 40; i++)
            {
                if (follow != null)
                {
                    follow();
                }
                else
                {
                    root.Player.Teleport(pos, yaw, pitch);
                }

                yield return null;
                sum += Time.unscaledDeltaTime;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            }

            _log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}: avg_ms={1:0.00} worst_ms={2:0.00} near={3} drawn={4} calls={5}",
                name, sum / 40f * 1000f, worst * 1000f, root.FieldView.ActiveNearCount, root.FieldView.DrawnInstances, root.FieldView.DrawCalls));
            yield return Capture(name);
        }

        private IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
            yield return null;
            yield return null;
        }
    }
}
