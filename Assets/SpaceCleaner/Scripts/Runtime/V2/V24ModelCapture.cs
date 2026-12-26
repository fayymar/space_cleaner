using System.Collections;
using System.IO;
using System.Text;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// V2.4 visual QA of the imported models: <c>-sc-qa &lt;dir&gt; -sc-v2-models &lt;dir&gt;</c> (QA mode only). Finds a real object of the
    /// field for every rare look and every junkyard piece and photographs it from close by, then a parked container and a drone.
    /// </summary>
    public sealed class V24ModelCapture : MonoBehaviour
    {
        private static string _dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            _dir = V2QaMode.Value("-sc-v2-models");
            if (_dir == null || !V2QaMode.TryEnter("V24ModelCapture"))
            {
                _dir = null;
                return;
            }

            Directory.CreateDirectory(_dir);
            V2Root.SeedOverride ??= 1UL;
            var go = new GameObject("V24ModelCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<V24ModelCapture>();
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

            foreach (V2Rare r in System.Enum.GetValues(typeof(V2Rare)))
            {
                var looks = V2FieldView.RareRoles(r);
                for (int k = 0; k < looks.Count; k++)
                {
                    int look = k;
                    yield return Piece("m_rare_" + looks[k].Replace(':', '_'), id => _root.Game.Specs[id].Rare == r && ArtLibrary.VariantIndex(id, looks.Count) == look);
                }
            }

            var art = ArtLibrary.Active;
            foreach (var f in art.Families)
            {
                if (!f.Role.StartsWith("debrisv:") || !f.Name.StartsWith("Debris_Junk"))
                {
                    continue;
                }

                int type = System.Array.IndexOf(V2FieldView.LegacyTypeIds, f.Role.Split(':')[1]);
                var merged = art.Find(ArtLibrary.DebrisRole(type)).Variants;
                for (int v = 0; v < f.Variants.Length; v++)
                {
                    int index = System.Array.IndexOf(merged, f.Variants[v]);
                    yield return Piece("m_" + f.Name + "_" + v, id => _root.Game.Specs[id].Rare == V2Rare.None
                        && V2FieldView.LegacyTypeOf(_root.Game.Specs[id].Category, id) == type && ArtLibrary.VariantIndex(id, merged.Length) == index);
                }
            }

            // the ship: general views, then every kind of placed scenery from the room's side
            var ship = _root.GetComponentInParent<Transform>().root.GetComponentInChildren<MotherShip>().transform;
            Vector3 At(float x, float y, float z) => ship.TransformPoint(new Vector3(x, y, z));
            yield return Look("h_hall_from_airlock", At(0f, 1.7f, 0.6f), () => At(0f, 1.9f, 8f));
            yield return Look("h_hall_from_station", At(0f, 1.7f, 7.2f), () => At(0f, 1.9f, 0f));
            yield return Look("h_station", At(0f, 1.7f, 5.2f), () => At(0f, 1.7f, 9f));
            yield return Look("h_console_eye", At(0f, 1.7f, 6.4f), () => At(0f, 1.7f, 9f));
            yield return Look("h_console_side", At(2.2f, 1.7f, 6.2f), () => At(0f, 1.2f, 8.6f));
            yield return Look("h_left_wall", At(2.4f, 1.7f, 2f), () => At(-3.5f, 1.9f, 4.5f));
            yield return Look("h_right_wall", At(-2.4f, 1.7f, 7f), () => At(3.5f, 1.9f, 4.5f));
            foreach (string role in V24Props.SceneryRoles)
            {
                var f = ArtLibrary.Active.Find(role);
                var placed = f == null ? null : System.Array.Find(ship.root.GetComponentsInChildren<Transform>(), t => t.name == f.Name);
                if (placed == null)
                {
                    _log.AppendLine(role + ": not placed");
                    continue;
                }

                var p = ship.InverseTransformPoint(placed.position);
                bool inside = p.z > 0f && Mathf.Abs(p.x) < 5f;
                var middle = new Vector3(0f, 1.7f, Mathf.Clamp(p.z, 1.5f, 7f));
                var eye = inside ? Vector3.MoveTowards(p, middle, 2.6f) : p + new Vector3(-1.5f, 0.6f, -6f);
                if (p.z > 0f && !inside)
                {
                    eye = p + new Vector3(4f, 1.5f, 6f); // the rotor at the recycler's far end
                }

                yield return Look("p_" + f.Name, ship.TransformPoint(eye), () => ship.TransformPoint(p));
            }

            var door = ship.root.GetComponentInChildren<V24AirlockDoor>();
            if (door != null)
            {
                yield return Look("a_door_closed_16m", door.transform.position - ship.forward * 16f + ship.right * 3f, () => door.transform.position);
                yield return Look("a_door_closed_side", door.transform.position - ship.forward * 10f + ship.right * 10f, () => door.transform.position);
                yield return Look("a_door_open_8m", door.transform.position - ship.forward * 8f + ship.right * 1.5f, () => door.transform.position);
                yield return Look("a_door_open_side", door.transform.position - ship.forward * 6f - ship.right * 6f, () => door.transform.position);
                yield return Look("a_door_open_beside", door.transform.position + ship.forward * 1.5f + ship.right * 6f, () => door.transform.position);
                yield return Look("a_door_from_corridor", At(0f, 1.6f, -2f), () => At(0f, 1.6f, -12f));
            }

            yield return Look("s_hull_back", At(-14f, 9f, 38f), () => At(0f, 2f, 8f));
            var intake = _root.Furnace.IntakePoint;
            yield return Look("r_recycler_front", intake + new Vector3(-1.5f, 0.6f, -6f), () => intake);
            yield return Look("r_recycler_side", intake + new Vector3(9f, 3f, -5f), () => intake + new Vector3(0f, 0f, 4f));
            yield return Look("r_recycler_back", intake + new Vector3(6f, 3f, 17f), () => intake + new Vector3(0f, 0f, 6f));

            _root.Game.Wallet.TryAdd(5_000_000_000_00L);
            foreach (var it in _root.Game.Catalog.Items)
            {
                while (_root.Game.Shop.LevelOf(it.Id) < Mathf.Min(it.MaxLevel, it.Id.EndsWith("_count", System.StringComparison.Ordinal) ? 2 : 1) && _root.TryBuy(it.Id))
                {
                }
            }

            yield return null;
            var c = _root.Containers.Find(1);
            if (c != null)
            {
                _root.Containers.SetPosition(c, -20f, 8f, 0f);
                _root.Containers.SetMode(c, V2ContainerMode.Anchored);
                for (int i = 0; i < 240; i++)
                {
                    yield return null;
                }

                var p = V2ContainerView.Instance.WorldPositionOf(1);
                yield return Look("m_container_front", p + new Vector3(3f, 1.6f, 4f), () => p);
                yield return Look("m_container_side", p + new Vector3(-4.5f, 0.6f, -1f), () => p);
            }
            else
            {
                _log.AppendLine("no container");
            }

            var drones = _root.Fleet != null ? _root.Fleet.Collectors : null;
            if (drones != null && drones.Count > 0)
            {
                var d = drones[0];
                yield return Look("m_drone", new Vector3(1.1f, 0.5f, 1.1f), () => V2Space.ToWorld(d.X, d.Y, d.Z), true);
            }
            else
            {
                _log.AppendLine("no drones");
            }

            File.WriteAllText(Path.Combine(_dir, "models_log.txt"), _log.ToString());
            Application.Quit(0);
        }

        /// <summary>The nearest free object that fits, seen from about three of its radii on its sunlit side.</summary>
        private IEnumerator Piece(string name, System.Func<int, bool> fits)
        {
            V2Space.ToField(V2Space.AirlockPosition, out float fx, out float fy, out float fz);
            int id = _root.Field.Nearest(fx, fy, fz, 5000f, p => p < _root.Game.Specs.Length && _root.IsVisible(p) && fits(p));
            if (id < 0)
            {
                _log.AppendLine(name + ": none in this field");
                yield break;
            }

            var at = _root.PositionOf(id);
            float r = _root.RadiusOf(id);
            var sun = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up;
            var side = Vector3.Cross(sun, Vector3.up).normalized;
            _log.AppendLine(name + ": id " + id + " radius " + r.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " category " + _root.Game.Specs[id].Category);
            yield return Look(name, at + (sun + side * 0.8f).normalized * (r * 2.4f + 0.5f), () => at);
        }

        private IEnumerator Look(string name, Vector3 eye, System.Func<Vector3> target, bool relative = false)
        {
            for (int i = 0; i < 50; i++)
            {
                var t = target();
                var e = relative ? t + eye : eye;
                var dir = (t - e).normalized;
                _root.Player.Teleport(e - new Vector3(0f, PlayerController.EyeOffset, 0f), Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, -Mathf.Asin(dir.y) * Mathf.Rad2Deg);
                yield return null;
            }

            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_dir, name + ".png"));
            yield return null;
            yield return null;
        }
    }
}
