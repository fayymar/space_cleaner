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
    /// QA: the field seen from inside the ship with and without <see cref="V2FieldView.DoorwayCulling"/> (QA mode only, isolated
    /// profile): <c>-sc-qa &lt;dir&gt; -sc-v2-doorway &lt;dir&gt;</c>. Every pose is pictured without, with and again without it while time
    /// stands still: the first and third frame show the noise, the second must not differ more. Then frame times, the two modes
    /// in turn. Junk is cleared directly to reach the densest sector: this is not a playthrough.
    /// </summary>
    public sealed class V2DoorwayCapture : MonoBehaviour
    {
        private const float LapSeconds = 7.5f;
        private const int Laps = 4;
        private static string _dir;
        private V2Root _root;
        private V24AirlockDoor _door;
        private Transform _ship;
        private readonly StringBuilder _log = new StringBuilder();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            _dir = V2QaMode.Value("-sc-v2-doorway");
            if (_dir == null || !V2QaMode.TryEnter("V2DoorwayCapture"))
            {
                _dir = null;
                return;
            }

            Directory.CreateDirectory(_dir);
            V2Root.SeedOverride ??= 1UL;
            var go = new GameObject("V2DoorwayCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<V2DoorwayCapture>();
        }

        private IEnumerator Start()
        {
            for (int i = 0; i < 1200 && _root == null; i++)
            {
                _root = V2Root.Active;
                yield return null;
            }

            _door = _root != null ? _root.transform.root.GetComponentInChildren<V24AirlockDoor>() : null;
            if (_door == null)
            {
                File.WriteAllText(Path.Combine(_dir, "error.txt"), "V2Root or the airlock door not found");
                Application.Quit(2);
                yield break;
            }

            _ship = _door.transform.parent;
            _root.Input.SetSource(new ScriptedInputSource());
            _root.CloseTitle();
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            yield return new WaitForSecondsRealtime(3f);
            yield return Sector("landing");

            int last = V2SectorMap.Count - 1;
            for (int s = 0; s < last; s++)
            {
                Clear(s, V2SectorMap.UnlockShare);
            }

            _root.RespawnInShip();
            yield return new WaitForSecondsRealtime(1f);
            Note("fly to " + last + ": " + _root.TryFlyTo(last));
            for (float t = 0f; _root.Flying && t < 30f; t += Time.unscaledDeltaTime)
            {
                yield return null;
            }

            yield return new WaitForSecondsRealtime(2f);
            yield return Sector("belt");
            V2FieldView.DoorwayCulling = true;
            File.WriteAllText(Path.Combine(_dir, "log.txt"), _log.ToString());
            Application.Quit(0);
        }

        private IEnumerator Sector(string name)
        {
            Note("== " + name + ", sector " + _root.Game.CurrentSector);
            yield return Compare(name + "_01_console_door_shut", new Vector3(0f, 1.7f, 6.8f), 180f, 0f, -1f);
            yield return Compare(name + "_02_mid_hall_door_open", new Vector3(0f, 1.7f, 2f), 180f, 0f, -1f);
            yield return Compare(name + "_03_hall_left_of_corridor", new Vector3(-1.6f, 1.7f, 1f), 165f, 0f, -1f);
            yield return Compare(name + "_04_hall_right_of_corridor", new Vector3(1.6f, 1.7f, 1f), 195f, 0f, -1f);
            yield return Compare(name + "_05_corridor", new Vector3(0f, 1.7f, -2f), 180f, 0f, -1f);
            yield return Compare(name + "_06_corridor_side", new Vector3(1.1f, 1.7f, -4f), 215f, 10f, -1f);
            yield return Compare(name + "_07_corridor_end", new Vector3(-1f, 1.7f, -7.2f), 130f, -15f, -1f);
            yield return Compare(name + "_08_threshold", new Vector3(0f, 1.7f, -7.7f), 110f, 0f, -1f);
            yield return Compare(name + "_09_door_half_open", new Vector3(0f, 1.7f, 2f), 180f, 0f, 0.4f);
            yield return Times(name + " hall, one turn", t => Pose(new Vector3(0f, 1.7f, 4.5f), t / LapSeconds * 360f, 0f));
            yield return Times(name + " console, facing the shut airlock", t => Pose(new Vector3(0f, 1.7f, 6.8f), 180f, 0f));
            yield return Times(name + " hall, facing the open airlock", t => Pose(new Vector3(0f, 1.7f, 1.5f), 180f, 0f));
        }

        private void Pose(Vector3 eye, float yaw, float pitch) =>
            _root.Player.Teleport(_ship.TransformPoint(eye) - new Vector3(0f, PlayerController.EyeOffset, 0f), _ship.eulerAngles.y + yaw, pitch);

        /// <param name="opening">-1: wait until the door has settled; otherwise stop time when it has opened this far.</param>
        private IEnumerator Compare(string name, Vector3 eye, float yaw, float pitch, float opening)
        {
            if (opening >= 0f)
            {
                _door.Snap(false);
            }

            float end = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < end && (opening < 0f || _door.Opening < opening))
            {
                Pose(eye, yaw, pitch);
                yield return null;
            }

            Time.timeScale = 0f;
            var shots = new Texture2D[3];
            var drawn = new int[3];
            for (int i = 0; i < 3; i++)
            {
                V2FieldView.DoorwayCulling = i == 1;
                for (int k = 0; k < 12; k++)
                {
                    Pose(eye, yaw, pitch);
                    yield return null;
                }

                yield return new WaitForEndOfFrame();
                shots[i] = ScreenCapture.CaptureScreenshotAsTexture();
                drawn[i] = _root.FieldView.DrawnInstances;
            }

            float opened = _door.Opening;
            _root.ApplyTimeScale();
            Note(string.Format(CultureInfo.InvariantCulture, "{0}: door={1:0.00} drawn off={2} on={3} | changed pixels noise={4} culling={5}",
                name, opened, drawn[0], drawn[1], Changed(shots[0], shots[2]), Changed(shots[0], shots[1])));
            File.WriteAllBytes(Path.Combine(_dir, name + "_off.png"), shots[0].EncodeToPNG());
            File.WriteAllBytes(Path.Combine(_dir, name + "_on.png"), shots[1].EncodeToPNG());
            foreach (var s in shots)
            {
                Destroy(s);
            }
        }

        private static int Changed(Texture2D a, Texture2D b)
        {
            var p = a.GetPixels32();
            var q = b.GetPixels32();
            int n = 0;
            for (int i = 0; i < p.Length && i < q.Length; i++)
            {
                if (Mathf.Abs(p[i].r - q[i].r) + Mathf.Abs(p[i].g - q[i].g) + Mathf.Abs(p[i].b - q[i].b) > 12)
                {
                    n++;
                }
            }

            return n;
        }

        private IEnumerator Times(string name, Action<float> pose)
        {
            var times = new[] { new List<float>(), new List<float>() };
            for (int lap = 0; lap < Laps * 2; lap++)
            {
                int mode = (lap + lap / 2) % 2; // off on on off off on on off: a slow drift hits both alike
                V2FieldView.DoorwayCulling = mode == 1;
                for (int i = 0; i < 30; i++)
                {
                    pose(0f);
                    yield return null;
                }

                float start = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - start < LapSeconds)
                {
                    pose(Time.realtimeSinceStartup - start);
                    yield return null;
                    times[mode].Add(Time.unscaledDeltaTime);
                }
            }

            Note(name + ": off " + Summary(times[0]) + " | on " + Summary(times[1]));
        }

        /// <summary>1 % low as in <see cref="V2Bench"/>: the mean of the slowest 1 % of the frames, as FPS.</summary>
        private static string Summary(List<float> t)
        {
            t.Sort();
            float sum = 0f, slow = 0f;
            foreach (float x in t)
            {
                sum += x;
            }

            int n = Mathf.Max(1, t.Count / 100);
            for (int i = 0; i < n; i++)
            {
                slow += t[t.Count - 1 - i];
            }

            return string.Format(CultureInfo.InvariantCulture, "fps={0:0.0} low1={1:0.0} worst_ms={2:0.0} frames={3}", t.Count / sum, n / slow, t[t.Count - 1] * 1000f, t.Count);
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

        private void Note(string line)
        {
            _log.AppendLine(line);
            Debug.Log("[V2DoorwayCapture] " + line);
        }
    }
}
