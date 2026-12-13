using System.Collections;
using System.IO;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// QA tool for the art pass (A8/A10): only active when the player is started with
    /// <c>-sc-capture &lt;folder&gt;</c>. It uses a throw-away save folder and in-memory settings (the real save
    /// and settings are never touched), opens every UI screen in turn, saves a real screenshot of each
    /// (ScreenCapture, i.e. the final frame with the HUD) and quits. Run it with different
    /// <c>-screen-width/-screen-height</c> to check UI scaling. Does nothing in normal play.
    /// </summary>
    public sealed class ArtCaptureDriver : MonoBehaviour
    {
        private string _dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            string dir = Arg("-sc-capture");
            if (string.IsNullOrEmpty(dir))
            {
                return;
            }

            Directory.CreateDirectory(dir);
            string save = Path.Combine(dir, "save_sandbox");
            Directory.CreateDirectory(save);
            GameRoot.SaveDirectoryOverride = save;
            GameSettings.UseInMemoryDefaults(true);
            GameRoot.ForceTitleScreen = true;
            GameSettings.Language = Arg("-sc-lang") == "en" ? GameLanguage.English : GameLanguage.Russian;

            var go = new GameObject("ArtCaptureDriver");
            DontDestroyOnLoad(go);
            go.AddComponent<ArtCaptureDriver>()._dir = dir;
        }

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

        private IEnumerator Start()
        {
            string tag = Screen.width + "x" + Screen.height + (GameSettings.Language == GameLanguage.English ? "_en" : "_ru");
            yield return Frames(90);
            var root = FindFirstObjectByType<GameRoot>();
            if (root == null)
            {
                Debug.LogError("[ArtCapture] no GameRoot");
                Application.Quit(2);
                yield break;
            }

            yield return Shot("ui_title_" + tag);

            // A12: the new-game confirmation when a save exists (title screen)
            root.SaveNow();
            root.RequestNewGame();
            yield return Shot("ui_newgame_title_" + tag);
            root.CancelNewGame();
            root.SetControlsOpen(true);
            yield return Shot("ui_controls_" + tag);
            root.SetControlsOpen(false);

            if (Arg("-sc-scenario") == "a12")
            {
                yield return A12(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            yield return Frames(60);
            yield return Shot("ui_hud_" + tag);
            root.SetInventoryOpen(true);
            yield return Shot("ui_inventory_" + tag);
            root.SetInventoryOpen(false);
            root.SetShopOpen(true);
            yield return Shot("ui_shop_" + tag);
            root.SetShopOpen(false);
            root.SetNavigationOpen(true);
            yield return Shot("ui_map_" + tag);
            root.SetNavigationOpen(false);
            root.SetJournalOpen(true);
            yield return Shot("ui_journal_" + tag);
            root.SetJournalOpen(false);
            root.SetPaused(true);
            yield return Shot("ui_pause_" + tag);
            root.RequestNewGame();
            yield return Shot("ui_newgame_pause_" + tag);
            root.CancelNewGame();
            var view = FindFirstObjectByType<HudView>();
            root.SetSettingsOpen(true);
            for (int tab = 0; tab < 3; tab++)
            {
                if (view != null)
                {
                    view.SettingsTab = tab;
                }

                yield return Shot("ui_settings" + (tab == 0 ? string.Empty : "_tab" + tab) + "_" + tag);
            }

            if (view != null)
            {
                view.SettingsTab = 0;
            }

            root.SetSettingsOpen(false);
            root.SetPaused(false);
            yield return Frames(10);
            Debug.Log("[ArtCapture] done: " + _dir);
            Application.Quit(0);
        }

        // ------------------------------------------------------------------ A12 acceptance shots

        private ScriptedInputSource _input;

        private void LookFrom(GameRoot root, Vector3 eye, Vector3 target)
        {
            Vector3 d = target - eye;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            root.Player.Teleport(eye - Vector3.up * PlayerController.EyeOffset, yaw, pitch);
            root.Session.Oxygen.FillToMax();
        }

        private DebrisPiece PieceNear(GameRoot root, Vector3 point, float minDistance)
        {
            DebrisPiece best = null;
            float bestD = float.MaxValue;
            foreach (var p in root.Field.Pieces)
            {
                if (p == null || !p.gameObject.activeSelf || root.Session.Ledger.GetLocation(p.DebrisId) != Core.DebrisLocation.World)
                {
                    continue;
                }

                float d = Vector3.Distance(p.transform.position, point);
                if (d >= minDistance && d < bestD)
                {
                    best = p;
                    bestD = d;
                }
            }

            return best;
        }

        /// <summary>
        /// A12 acceptance shots (real frames of the built game, with the HUD): helmet HUD in space, critical oxygen,
        /// full hold, magnet, cutter, relaxed glove, grab, hatch closed / open / from inside, highlight off / on.
        /// </summary>
        private IEnumerator A12(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            var s = root.Session;
            s.Wallet.TryAdd(Core.ResourceKind.Credits, 2_000_000);
            root.TryBuyBranch(Core.UpgradeEffectKind.MagnetTier);
            root.TryBuyBranch(Core.UpgradeEffectKind.CutterTier);
            s.Wallet.TryAdd(Core.ResourceKind.Fuel, 125_000);
            Vector3 capsule = root.Capsule.transform.position;
            Vector3 earth = PrototypeWorldBuilder.EarthPosition;
            Vector3 spaceEye = capsule + new Vector3(3f, 5f, 34f);
            yield return Frames(30);

            // 1. helmet HUD in open space (hands), debris and the Earth ahead
            root.SelectToolSlot(1);
            LookFrom(root, spaceEye, earth);
            yield return Frames(90);
            yield return Shot("a12_01_hud_space_" + tag);

            // highlight before / after (same pose, HUD hidden so only the world differs)
            GameSettings.HudHidden = true;
            GameSettings.DebrisHighlight = false;
            yield return Frames(20);
            yield return Shot("a12_hl_off_field_" + tag);
            GameSettings.DebrisHighlight = true;
            yield return Frames(20);
            yield return Shot("a12_hl_on_field_" + tag);
            GameSettings.HudHidden = false;

            // 6. glove relaxed idle (hands selected, looking out)
            yield return Frames(30);
            yield return Shot("a12_06_hand_idle_" + tag);

            // 7. reaching for and grabbing debris
            var piece = PieceNear(root, spaceEye, 6f);
            if (piece != null)
            {
                Vector3 p = piece.transform.position;
                LookFrom(root, p + (spaceEye - p).normalized * 2.4f, p);
                yield return Frames(20);
                _input.Press(new PlayerInputFrame { InteractPressed = true });
                yield return Frames(7);
                yield return Shot("a12_07_hand_grab_" + tag);
            }

            // 4. magnet in use
            root.SelectToolSlot(2);
            var target = PieceNear(root, spaceEye, 6f);
            if (target != null)
            {
                Vector3 p = target.transform.position;
                LookFrom(root, p + (spaceEye - p).normalized * 6f, p);
                yield return Frames(60);
                _input.Held = new PlayerInputFrame { PrimaryHeld = true };
                yield return Frames(14);
                yield return Shot("a12_04_hud_magnet_" + tag);
                _input.Held = default;
            }

            // 5. cutter on a wreck mount
            root.DebugUnlockAllSectors();
            root.SelectToolSlot(3);
            var wrecks = root.Wrecks;
            WreckAttachmentPoint mount = null;
            for (int w = 0; w < (wrecks != null ? wrecks.Count : 0) && mount == null; w++)
            {
                var m = wrecks.GetPoint(w, 0);
                if (m != null && m.gameObject.activeInHierarchy)
                {
                    mount = m;
                }
            }

            if (mount != null)
            {
                Vector3 m = mount.transform.position;
                Vector3 away = (m - wrecks.GetWreck(mount.WreckId).position).normalized;
                LookFrom(root, m + away * 3f + Vector3.up * 0.6f, m);
                yield return Frames(60);
                _input.Held = new PlayerInputFrame { PrimaryHeld = true };
                yield return Frames(45);
                yield return Shot("a12_05_hud_cutter_" + tag);
                _input.Held = default;
            }

            // 3. full cargo hold
            root.SelectToolSlot(1);
            LookFrom(root, spaceEye, earth);
            for (int id = 0; !s.Inventory.IsFull && id < s.Ledger.Count; id++)
            {
                s.TryCollect(id);
            }

            yield return Frames(70);
            yield return Shot("a12_03_hud_cargo_full_" + tag);

            // 2. critical oxygen
            s.Oxygen.SetCurrent(s.Oxygen.Capacity * 0.06);
            yield return Frames(40);
            yield return Shot("a12_02_hud_oxygen_critical_" + tag);
            s.Oxygen.FillToMax();
            s.RecycleCarried();

            // 8–10. the side hatch: closed, open (outside), from inside
            var c = root.Capsule.transform;
            GameSettings.HudHidden = true;
            LookFrom(root, c.TransformPoint(new Vector3(6.2f, 1.2f, 2.6f)), c.TransformPoint(new Vector3(1.8f, -0.1f, -0.45f)));
            yield return Frames(40);
            yield return Shot("a12_08_hatch_closed_" + tag);
            if (root.Hatch != null)
            {
                root.Hatch.ForceOpen();
            }

            yield return Frames(30);
            yield return Shot("a12_09_hatch_open_" + tag);
            GameSettings.HudHidden = false;
            LookFrom(root, c.TransformPoint(new Vector3(-0.6f, 0.45f, 0.5f)), c.TransformPoint(new Vector3(1.6f, -0.1f, -0.45f)));
            yield return Frames(80); // the hatch auto-closes when the player is away; from inside it is shown as it is
            yield return Shot("a12_10_hatch_inside_" + tag);

            // dark sector highlight check (looking away from the Earth)
            var sectorC = s.GetSectorCenter(2);
            Vector3 sc = new Vector3(sectorC.X, sectorC.Y, sectorC.Z);
            GameSettings.HudHidden = true;
            LookFrom(root, sc + new Vector3(0f, 6f, -70f), sc);
            root.Streamer.StreamNow();
            yield return Frames(60);
            GameSettings.DebrisHighlight = false;
            yield return Frames(10);
            yield return Shot("a12_hl_off_dark_" + tag);
            GameSettings.DebrisHighlight = true;
            yield return Frames(10);
            yield return Shot("a12_hl_on_dark_" + tag);
            GameSettings.HudHidden = false;
            yield return Frames(10);
            yield return Shot("a12_11_hud_sector_" + tag);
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
            yield return Frames(12);
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(_dir, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            yield return Frames(4);
            Debug.Log("[ArtCapture] " + path);
        }
    }
}
