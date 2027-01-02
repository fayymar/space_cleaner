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
    /// QA pictures of the sectors and the drone charge (QA mode only, isolated profile): <c>-sc-qa &lt;dir&gt; -sc-sector-capture &lt;dir&gt;</c>.
    /// The course table, the map, the flight, the view after it, the HUD charge lines and the PDA. Junk is cleared directly and
    /// the clock runs faster while the drones use up their charge: this is not a playthrough.
    /// </summary>
    public sealed class V2SectorCapture : MonoBehaviour
    {
        private static string _dir;
        private V2Root _root;
        private readonly StringBuilder _log = new StringBuilder();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            _dir = V2QaMode.Value("-sc-sector-capture");
            if (_dir == null || !V2QaMode.TryEnter("V2SectorCapture"))
            {
                _dir = null;
                return;
            }

            Directory.CreateDirectory(_dir);
            V2Root.SeedOverride ??= 1UL;
            var go = new GameObject("V2SectorCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<V2SectorCapture>();
        }

        private IEnumerator Start()
        {
            for (int i = 0; i < 1200 && _root == null; i++)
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

            GameSettings.Language = GameLanguage.Russian; // in memory only
            _root.Input.SetSource(new ScriptedInputSource());
            _root.CloseTitle();
            yield return new WaitForSecondsRealtime(3f);
            var g = _root.Game;
            var table = FindAnyObjectByType<V2CourseTable>();
            if (table != null)
            {
                var at = table.transform.position;
                yield return Look(at + new Vector3(-3.2f, 1.7f, 3.4f), at + new Vector3(-0.4f, 1.1f, 0f), "01_hall_with_table");
                yield return Look(at + new Vector3(-1.5f, 1.75f, 0.6f), at + new Vector3(0f, 1.35f, 0f), "02a_hologram");
                yield return Look(at + new Vector3(-1.6f, 1.6f, 0f), table.AimPoint, "02b_course_table");
                Note("course table is the E target: " + (_root.AimInteractable is V2CourseTable));
            }

            _root.SetMapOpen(true);
            yield return Shot("03_map_start");
            _root.SetMapOpen(false);
            yield return Outside("04_landing_zone");

            // the drones: charged, out of charge (the notice comes in the same moment), the PDA
            g.Wallet.TryAdd(50_000_000L * V2Units.CreditCentsPerCredit);
            foreach (string id in new[] { "collector_count", "collector_count", "collector_speed", "collector_speed", "collector_speed" })
            {
                _root.TryBuy(id);
            }

            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("05_hud_drone_charge");
            Time.timeScale = 20f;
            yield return Until(() => !g.DronesCharged, 180f, "the charge running out");
            _root.ApplyTimeScale();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("06_hud_drones_wait_notice");
            _root.SetStatsOpen(true);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("07_pda");
            _root.SetStatsOpen(false);

            for (int next = 1; next < V2SectorMap.Count; next++)
            {
                Clear(next - 1, V2SectorMap.UnlockShare);
                _root.RespawnInShip();
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Shot("1" + next + "_a_message_open");
                _root.SetMapOpen(true);
                yield return Shot("1" + next + "_b_map");
                Note("fly to " + next + ": " + _root.TryFlyTo(next));
                float worst = 0f, sent = Time.realtimeSinceStartup;
                bool pictured = false;
                while (_root.Flying && Time.realtimeSinceStartup - sent < 30f)
                {
                    if (!pictured && _root.FlightFade >= 1f && g.CurrentSector == next)
                    {
                        pictured = true;
                        yield return Shot("1" + next + "_c_flight"); // after the field has changed, so its time is not in the worst frame
                        yield return null;
                        continue;
                    }

                    yield return null;
                    worst = Mathf.Max(worst, pictured ? 0f : Time.unscaledDeltaTime);
                }

                Note("sector " + g.CurrentSector + ", longest frame of the flight " + (worst * 1000f).ToString("0", CultureInfo.InvariantCulture) + " ms");
                yield return Outside("1" + next + "_d_arrived");
            }

            _root.RespawnInShip();
            _root.SetMapOpen(true);
            yield return Shot("20_map_end");
            _root.SetMapOpen(false);
            File.WriteAllText(Path.Combine(_dir, "log.txt"), _log.ToString());
            Application.Quit(0);
        }

        private void Note(string line)
        {
            _log.AppendLine(line);
            Debug.Log("[V2SectorCapture] " + line);
        }

        private void Clear(int sector, double share)
        {
            const int owner = 97;
            var g = _root.Game;
            int need = (int)Math.Ceiling(g.Sectors.Size[sector] * share) - g.SectorBurned(sector);
            for (int id = 0; id < g.Ledger.OriginalCount && need > 0; id++)
            {
                if (g.Sectors.SectorOf[id] == sector && g.Ledger.TryPickUp(id, owner) && g.Deliver(id, owner))
                {
                    need--;
                }
            }
        }

        private IEnumerator Outside(string name) =>
            Look(V2Space.FieldOrigin + new Vector3(0f, 14f, -46f), V2Space.FieldOrigin + new Vector3(0f, 2f, -140f), name);

        private IEnumerator Look(Vector3 eye, Vector3 at, string name)
        {
            var dir = (at - eye).normalized;
            for (int i = 0; i < 45; i++)
            {
                _root.Player.Teleport(eye - new Vector3(0f, PlayerController.EyeOffset, 0f), Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, -Mathf.Asin(dir.y) * Mathf.Rad2Deg);
                yield return null;
            }

            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shot(name);
        }

        private IEnumerator Until(Func<bool> condition, float realSeconds, string what)
        {
            float end = Time.realtimeSinceStartup + realSeconds;
            while (!condition() && Time.realtimeSinceStartup < end)
            {
                yield return null;
            }

            Note(what + ": " + condition());
        }

        private IEnumerator Shot(string name)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_dir, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }
    }
}
