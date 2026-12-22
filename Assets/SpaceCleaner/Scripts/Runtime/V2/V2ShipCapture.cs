using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.3 visual QA of the approved ship, interior and furnace: <c>-sc-qa &lt;dir&gt; -sc-v2-shipcap &lt;dir&gt;</c> (QA mode only).
    /// Real frames of the build: the hull from four sides, the ship in the dense field, the approach to the airlock, the
    /// interior and the shop, the furnace idle and while it processes a real backpack (taken with one-click pickups), and the
    /// usual game view with the hands and the HUD. Each frame logs its frame time and the field's draw statistics.
    /// </summary>
    public sealed class V2ShipCapture : MonoBehaviour
    {
        private static string _dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            _dir = V2QaMode.Value("-sc-v2-shipcap");
            if (_dir == null || !V2QaMode.TryEnter("V2ShipCapture"))
            {
                _dir = null;
                return;
            }

            Directory.CreateDirectory(_dir);
            V2Root.SeedOverride ??= 1UL;
            var go = new GameObject("V2ShipCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<V2ShipCapture>();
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

            for (int i = 0; i < 60; i++)
            {
                yield return null;
            }

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            GameSettings.Language = GameLanguage.Russian; // QA settings live in memory only
            var root = _root;
            var o = V2Space.FieldOrigin;
            var ship = o + new Vector3(0f, 0f, 7.7f); // the hull's middle (it runs from the airlock door aft)

            // 1. the hull from four sides (inside the clear zone, nothing between the camera and the ship)
            yield return Look("s01_ship_front_airlock", ship + new Vector3(-6f, 7f, -29f), ship);
            yield return Look("s02_ship_right", ship + new Vector3(27f, 6f, 2f), ship);
            yield return Look("s03_ship_back", ship + new Vector3(5f, 8f, 28f), ship);
            yield return Look("s04_ship_left", ship + new Vector3(-27f, 5f, -3f), ship);
            // 2. the ship in the dense field, 3. the approach to the airlock
            yield return Look("s05_ship_in_the_field", ship + new Vector3(-48f, 20f, -55f), ship);
            yield return Look("s06_airlock_approach", V2Space.AirlockPosition + new Vector3(3f, 1.2f, -11f), V2Space.AirlockPosition + new Vector3(0f, 0.3f, 2f));
            // 4. interior and the shop
            var spawn = V2WorldBuilder.SpawnLocal;
            yield return Look("s07_interior_hall", spawn + new Vector3(-5f, 0.6f, -6f), spawn + new Vector3(4f, 0.2f, 6f));
            yield return Look("s08_interior_corridor", spawn + new Vector3(0f, 0.6f, 4f), new Vector3(0f, 1.6f, -8f));
            root.SetShopOpen(true);
            yield return Look("s09_shop", spawn + new Vector3(0f, 0.6f, 3f), spawn + new Vector3(0f, 0.4f, 8f));
            root.SetShopOpen(false);
            // 5. the furnace idle
            var intake = root.Furnace.IntakePoint;
            var outward = intake - root.Furnace.transform.position;
            outward.y = 0f;
            outward.Normalize();
            yield return Look("s10_furnace_idle", intake + outward * 7f + new Vector3(-3f, 1.2f, 0f), intake);
            // 6. the furnace processing a real backpack (one-click pickups first)
            for (int k = 0; k < 10 && root.PickupRoom > 0; k++)
            {
                yield return PickNearest();
            }

            _log.AppendLine("backpack before the furnace: " + root.BackpackCount);
            yield return Hold(intake + outward * 3.2f + new Vector3(-1.2f, 0.6f, 0f), intake, 0.6f);
            int moved = root.UnloadToFurnace();
            _log.AppendLine("delivered: " + moved + " credits=" + root.Game.Wallet.WholeCredits + " fuel_milli=" + root.Game.Tank.ContentMilli);
            for (int i = 0; i < 6; i++)
            {
                yield return null;
            }

            yield return Capture("s11_furnace_processing");
            yield return Look("s12_furnace_processing_wide", intake + outward * 9f + new Vector3(-6f, 3f, 0f), intake, 0.1f);
            // 7. the usual game view: hands, HUD, debris ahead
            yield return Look("s13_game_view", o + new Vector3(0f, 1f, -27f), o + new Vector3(0f, 0f, -60f), 1.2f);

            // 8. V2.3 highlight: hover on an object the hands can take, then a scanner pulse (hands, then the magnet: metal only)
            V2Space.ToField(o + new Vector3(0f, 1f, -27f), out float hx, out float hy, out float hz);
            int near = root.Field.Nearest(hx, hy, hz, 40f, p => root.IsVisible(p) && root.CanTake(V2Tool.Hands, p) && root.Game.Specs[p].Rare == V2Rare.None);
            if (near >= 0)
            {
                var np = root.PositionOf(near);
                var away = (np - V2Space.FieldOrigin).normalized;
                yield return Look("s14_hover_available", np - away * (1.6f + root.RadiusOf(near)) + Vector3.up * 0.2f, np, 0.6f);
            }

            var hud = FindAnyObjectByType<V2Hud>();
            var scanEye = o + new Vector3(4f, 3f, -31f);
            var scanAt = o + new Vector3(10f, -2f, -48f);
            yield return Hold(scanEye, scanAt, 0.4f);
            if (hud != null)
            {
                hud.ResetScanCooldown();
                hud.Scan();
            }

            yield return Look("s15_scanner_hands", scanEye, scanAt, 0.3f);
            root.Game.Wallet.TryAdd(5_000_000_00L);
            root.TryBuy("magnet");
            root.SelectTool(V2Tool.Magnet);
            yield return Look("s16_scanner_magnet_metal_only", scanEye, scanAt, 0.3f);

            File.WriteAllText(Path.Combine(_dir, "shipcap_log.txt"), _log.ToString());
            Application.Quit(0);
        }

        private IEnumerator PickNearest()
        {
            var root = _root;
            V2Space.ToField(V2Space.AirlockPosition, out float fx, out float fy, out float fz);
            int id = root.Field.Nearest(fx, fy, fz, 200f, p => root.IsVisible(p) && root.CanTake(V2Tool.Hands, p));
            if (id < 0)
            {
                yield break;
            }

            var tp = root.PositionOf(id);
            var away = (tp - V2Space.FieldOrigin).normalized;
            yield return Hold(tp - away * (1.1f + root.RadiusOf(id)), tp, 0.35f);
            root.HandClick();
            yield return null;
        }

        private IEnumerator Look(string name, Vector3 eye, Vector3 target, float settle = 0.8f)
        {
            yield return Hold(eye, target, settle);
            float sum = 0f, worst = 0f;
            for (int i = 0; i < 30; i++)
            {
                Aim(eye, target);
                yield return null;
                sum += Time.unscaledDeltaTime;
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            }

            _log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}: avg_ms={1:0.00} worst_ms={2:0.00} near={3} drawn={4} calls={5}",
                name, sum / 30f * 1000f, worst * 1000f, _root.FieldView.ActiveNearCount, _root.FieldView.DrawnInstances, _root.FieldView.DrawCalls));
            yield return Capture(name);
        }

        private IEnumerator Hold(Vector3 eye, Vector3 target, float seconds)
        {
            float until = Time.time + seconds;
            while (Time.time < until)
            {
                Aim(eye, target);
                yield return null;
            }
        }

        private void Aim(Vector3 eye, Vector3 target)
        {
            var dir = (target - eye).normalized;
            _root.Player.Teleport(eye - new Vector3(0f, PlayerController.EyeOffset, 0f), Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, -Mathf.Asin(dir.y) * Mathf.Rad2Deg);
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
