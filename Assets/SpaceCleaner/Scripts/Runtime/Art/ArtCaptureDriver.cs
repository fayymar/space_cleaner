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
    public sealed partial class ArtCaptureDriver : MonoBehaviour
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
            SpaceCleaner.Gameplay.V2.V2Root.HoldLetters = true;
            GameRoot.ForceTitleScreen = true;
            QaOverrides.Active = true;   // visual overrides only in this throw-away capture run
            if (float.TryParse(Arg("-sc-fov"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fov))
            {
                GameSettings.FieldOfView = fov; // full pass D: hands / PDA at other fields of view (in-memory settings)
            }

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

            if (Arg("-sc-scenario") == "m12")
            {
                yield return M12(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "audit")
            {
                yield return AuditScreens(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "m13")
            {
                yield return M13(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "m15")
            {
                yield return M15(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "artv1")
            {
                yield return ArtV1(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "eapilot")
            {
                yield return EaPilot(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "credits")
            {
                yield return CreditsShots(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "selwa")
            {
                yield return SelWave(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "selwb")
            {
                yield return SelWaveB(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "fpd")
            {
                yield return PassD(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
            }

            if (Arg("-sc-scenario") == "fpc")
            {
                yield return PassC(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "artv1c")
            {
                yield return ArtV1C(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "m16")
            {
                yield return M16(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "compass")
            {
                yield return CompassShots(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "m14")
            {
                yield return M14(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "hands")
            {
                yield return Hands(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

            if (Arg("-sc-scenario") == "display")
            {
                yield return DisplayScaling(root, tag);
                Debug.Log("[ArtCapture] done: " + _dir);
                Application.Quit(0);
                yield break;
            }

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

        // ------------------------------------------------------------------ M12 acceptance shots

        private IEnumerator WaitTravel(GameRoot root)
        {
            float limit = Time.realtimeSinceStartup + 60f;
            while (root.IsTraveling && Time.realtimeSinceStartup < limit)
            {
                yield return null;
            }

            yield return Frames(20);
        }

        private static Vector3 V(Core.Float3 f) => new Vector3(f.X, f.Y, f.Z);

        /// <summary>
        /// M12 shots of the built game: scanner pulse and markers, a component container, the ship hall with the strategic
        /// table and the lab, the strategic map, the technology tree (with real running researches), the autopilot
        /// console, the shop and settings tabs, and a scan in the dark satellite belt with the last scanner generation.
        /// The progress is set up through the real rules (purchases, researches with game time) where possible.
        /// </summary>
        private IEnumerator M12(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            var s = root.Session;
            var view = FindFirstObjectByType<HudView>();
            s.Wallet.TryAdd(Core.ResourceKind.Credits, 3000);
            foreach (string id in new[] { "capacity_1", "capacity_2", "capacity_3", "magnet_1", "cutter_1", "oxygen_1", "jetpack_1", "scanner_2" })
            {
                s.TryPurchaseUpgrade(id);
            }

            // components as if a few containers and wrecks were salvaged; two researches done in game time, two running
            foreach (var (id, n) in new[] { ("satellite_cpu", 3), ("magnetic_coil", 2), ("data_block", 3), ("hydraulic_drive", 2), ("filter_module", 1), ("gyroscope", 1), ("energy_core", 1) })
            {
                s.DebugAddComponents(id, n);
            }

            s.TryStartResearch("t_lab_2");
            s.Tick(160, insideCapsule: true);
            s.TryPurchaseUpgrade("lab_slot_2");
            s.TryStartResearch("t_scanner_3");
            s.TryStartResearch("t_cargo_4");
            s.Tick(310, insideCapsule: true);
            s.TryPurchaseUpgrade("scanner_3");
            s.TryPurchaseUpgrade("capacity_4");
            s.TryStartResearch("t_scanner_4");
            s.TryStartResearch("t_jetpack_2");
            s.Tick(70, insideCapsule: true);
            yield return Frames(30);

            // 1–2. scanner pulse in the landing zone: the wave, then the markers (Mk III: names and distance)
            root.SelectToolSlot(1);
            var container = default(Core.ComponentSource);
            foreach (var src in s.ComponentSources)
            {
                if (src.IsContainer && src.Sector == 0)
                {
                    container = src;
                    break;
                }
            }

            Vector3 cpos = V(container.Position);
            Vector3 eye = cpos + (Vector3.zero - cpos).normalized * 18f + Vector3.up * 3f;
            LookFrom(root, eye, cpos);
            yield return Frames(60);
            yield return Shot("m12_00_before_scan_" + tag);
            root.Scanner.Pulse();
            yield return Frames(14);
            yield return Shot("m12_01_scan_wave_" + tag);
            yield return new WaitForSeconds(1.2f);
            yield return Shot("m12_02_scan_markers_" + tag);

            // 3. the container up close (gold contour, prompt)
            LookFrom(root, cpos + (eye - cpos).normalized * 2.2f, cpos);
            yield return Frames(40);
            yield return Shot("m12_03_container_" + tag);
            root.OpenContainer(container.Index);
            yield return Frames(50);
            yield return Shot("m12_04_container_opened_" + tag);

            // 5. autopilot console in a sector: only the ship
            LookFrom(root, root.SpawnPoint.position + Vector3.up * PlayerController.EyeOffset, root.SpawnPoint.position + root.Capsule.transform.forward * 3f);
            yield return Frames(20);
            root.SetNavigationOpen(true);
            yield return Shot("m12_05_console_sector_" + tag);
            root.SetNavigationOpen(false);

            // fly to the ship
            root.Player.Teleport(root.SpawnPoint.position, root.Capsule.transform.eulerAngles.y, 0f);
            root.StartAutopilotTo(GameRoot.ShipDestination);
            yield return WaitTravel(root);

            var ship = root.Ship.transform;
            // 6. the hall: strategic table (left) and lab (right)
            LookFrom(root, ship.TransformPoint(new Vector3(0.6f, 2.3f, 0.9f)), ship.TransformPoint(new Vector3(0.6f, 0.9f, 10.5f)));
            yield return Frames(60);
            yield return Shot("m12_06_ship_hall_" + tag);

            // 7. the strategic table with its hologram
            LookFrom(root, ship.TransformPoint(new Vector3(-1.4f, 2.0f, 6.4f)), ship.TransformPoint(new Vector3(-4.2f, 1.35f, 8f)));
            yield return Frames(40);
            yield return Shot("m12_07_holotable_" + tag);

            // 8. the lab with the research indicators running
            LookFrom(root, ship.TransformPoint(new Vector3(2.4f, 1.85f, 10.2f)), ship.TransformPoint(new Vector3(7.0f, 1.3f, 12.2f)));
            yield return Frames(40);
            yield return Shot("m12_08_lab_" + tag);

            // 9–10. strategic map: closed sectors, then open ones and a chosen destination
            root.SetMapOpen(true);
            yield return Frames(30);
            var map = FindFirstObjectByType<StrategicMapScreen>();
            map.Select(1);
            yield return Shot("m12_09_map_locked_" + tag);
            root.DebugUnlockAllSectors();
            map.Select(2);
            root.SetDestination(2);
            yield return Frames(20);
            yield return Shot("m12_10_map_destination_" + tag);
            root.SetMapOpen(false);

            // 11–12. technology tree: logistics and the scanner line
            root.SetResearchOpen(true);
            yield return Frames(20);
            var tree = FindFirstObjectByType<TechTreeScreen>();
            tree.SetBranch(Core.TechBranch.Logistics);
            tree.Select(s.Research.FindTech("t_cargo_5"));
            yield return Shot("m12_11_tree_logistics_" + tag);
            tree.SetBranch(Core.TechBranch.ScanningDefense);
            tree.Select(s.Research.FindTech("t_scanner_4"));
            yield return Shot("m12_12_tree_scanner_" + tag);
            tree.SetBranch(Core.TechBranch.Automation);
            tree.Select(s.Research.FindTech("t_drones_1"));
            yield return Shot("m12_13_tree_automation_" + tag);
            root.SetResearchOpen(false);

            // 14. shop: the scanner & lab tab with research requirements
            root.SetShopOpen(true);
            if (view != null)
            {
                view.ShopTab = 4;
            }

            yield return Shot("m12_14_shop_scanner_" + tag);
            if (view != null)
            {
                view.ShopTab = 0;
            }

            yield return Shot("m12_15_shop_suit_" + tag);
            root.SetShopOpen(false);

            // 16. capsule console at the ship: only the chosen sector
            root.Player.Teleport(root.SpawnPoint.position, root.Capsule.transform.eulerAngles.y, 0f);
            yield return Frames(10);
            root.SetNavigationOpen(true);
            yield return Shot("m12_16_console_ship_" + tag);
            root.SetNavigationOpen(false);

            // 17. settings: scanner tab
            root.SetPaused(true);
            root.SetSettingsOpen(true);
            if (view != null)
            {
                view.SettingsTab = 3;
            }

            yield return Shot("m12_17_settings_scanner_" + tag);
            if (view != null)
            {
                view.SettingsTab = 0;
            }

            root.SetSettingsOpen(false);
            root.SetPaused(false);

            // 18–19. the satellite belt with the last scanner generation (debug: everything researched and bought)
            s.DebugCompleteAllResearch();
            s.Wallet.TryAdd(Core.ResourceKind.Credits, 100_000);
            for (int tier = 4; tier <= 6; tier++)
            {
                s.TryPurchaseUpgrade("scanner_" + tier);
            }

            root.Player.Teleport(root.SpawnPoint.position, root.Capsule.transform.eulerAngles.y, 0f);
            root.StartAutopilotTo(2);
            yield return WaitTravel(root);
            Vector3 belt = V(s.GetSectorCenter(2));
            LookFrom(root, belt + new Vector3(4f, 3f, 18f), belt + new Vector3(0f, -6f, 90f));
            root.Streamer.StreamNow();
            yield return Frames(60);
            root.Scanner.Pulse();
            yield return Frames(30);
            yield return Shot("m12_18_scan_belt_wave_" + tag);
            yield return new WaitForSeconds(3.2f);
            yield return Shot("m12_19_scan_belt_markers_" + tag);
        }

        // ------------------------------------------------------------------ UI / typography audit: the screens other scenarios miss

        /// <summary>
        /// Tutorial line, the notification queue (several messages at once, a repeat, a warning), the journal with radio
        /// messages, the capsule console prompt in a sector and at the ship (with and without a destination), recycling,
        /// an achievement, death, and every ending screen.
        /// </summary>
        private IEnumerator AuditScreens(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            var s = root.Session;
            yield return Frames(60);
            yield return Shot("audit_01_tutorial_" + tag);

            // several notifications at once: the queue shows two, the warning first, the repeat merged
            string upgrade = s.Balance.Upgrades.Count > 0 ? s.Balance.Upgrades[0].DisplayName : "?";
            root.PostMessage(UiText.Purchased(upgrade), false);
            root.PostMessage(UiText.Purchased(upgrade), false);
            root.PostMessage(UiText.InventoryFull, true);
            root.PostMessage(UiText.AchievementUnlocked(s.GetSectorName(0)), false);
            yield return Frames(20);
            yield return Shot("audit_02_notifications_" + tag);

            // the capsule console prompt in a sector
            var console = FindFirstObjectByType<PilotConsole>();
            if (console != null)
            {
                Vector3 eye = root.SpawnPoint.position + Vector3.up * PlayerController.EyeOffset;
                LookFrom(root, eye, console.transform.position);
                yield return Frames(30);
                yield return Shot("audit_03_console_prompt_sector_" + tag);
            }

            // recycling: a few pieces in the hold, burned in the capsule
            for (int id = 0; id < 6 && id < s.Ledger.Count; id++)
            {
                s.TryCollect(id);
            }

            s.RecycleCarried();
            yield return Frames(20);
            yield return Shot("audit_04_recycle_" + tag);

            // the journal with radio messages delivered
            if (root.Story != null)
            {
                int n = 0;
                foreach (var m in root.Story.Database.Messages)
                {
                    if (n++ >= 6)
                    {
                        break;
                    }

                    if (!s.Story.Delivered.Contains(m.Id))
                    {
                        s.Story.Delivered.Add(m.Id);
                    }
                }

                root.Story.Rebuild();
                root.SetJournalOpen(true);
                yield return Frames(20);
                yield return Shot("audit_05_journal_" + tag);
                root.SetJournalOpen(false);

                // every ending screen
                int e = 0;
                foreach (var ending in root.Story.Database.Endings)
                {
                    root.DebugShowEnding(ending);
                    yield return Frames(15);
                    yield return Shot("audit_06_ending_" + e++ + "_" + tag);
                    root.DebugHideEnding();
                }
            }

            // at the ship: the console prompt without and with a destination
            root.Player.Teleport(root.SpawnPoint.position, root.Capsule.transform.eulerAngles.y, 0f);
            root.StartAutopilotTo(GameRoot.ShipDestination);
            yield return WaitTravel(root);
            if (console != null)
            {
                Vector3 eye = root.SpawnPoint.position + Vector3.up * PlayerController.EyeOffset;
                LookFrom(root, eye, console.transform.position);
                yield return Frames(30);
                yield return Shot("audit_07_console_prompt_ship_" + tag);
                root.DebugUnlockAllSectors();
                root.SetDestination(1);
                yield return Frames(30);
                yield return Shot("audit_08_console_prompt_destination_" + tag);
            }

            // death: out of oxygen in open space
            root.Player.Teleport(root.SpawnPoint.position, root.Capsule.transform.eulerAngles.y, 0f);
            root.StartAutopilotTo(1); // the destination chosen above
            yield return WaitTravel(root);
            Vector3 cap = root.Capsule.transform.position;
            LookFrom(root, cap + new Vector3(3f, 5f, 30f), PrototypeWorldBuilder.EarthPosition);
            yield return Frames(20);
            s.Oxygen.SetCurrent(0.3);
            yield return new WaitForSeconds(1.5f);
            yield return Shot("audit_09_death_" + tag);
        }

        // ------------------------------------------------------------------ dual hands + lock magnet acceptance shots

        /// <summary>Position of the free piece with the most free neighbours within <paramref name="radius"/>.</summary>
        private Vector3 DensestCluster(GameRoot root, Vector3 near, float searchRadius, float radius)
        {
            var list = new System.Collections.Generic.List<Vector3>();
            foreach (var p in root.Field.Pieces)
            {
                if (p != null && p.gameObject.activeSelf && root.Session.Ledger.GetLocation(p.DebrisId) == Core.DebrisLocation.World
                    && Vector3.Distance(p.transform.position, near) < searchRadius)
                {
                    list.Add(p.transform.position);
                }
            }

            Vector3 best = near + Vector3.forward * 10f;
            int bestN = -1;
            for (int i = 0; i < list.Count; i++)
            {
                int n = 0;
                for (int j = 0; j < list.Count; j++)
                {
                    if ((list[j] - list[i]).sqrMagnitude < radius * radius)
                    {
                        n++;
                    }
                }

                if (n > bestN)
                {
                    bestN = n;
                    best = list[i];
                }
            }

            return best;
        }

        private DebrisPiece PieceWithUnits(GameRoot root, Vector3 near, long minUnits, float maxDistance)
        {
            DebrisPiece best = null;
            float bestD = maxDistance;
            foreach (var p in root.Field.Pieces)
            {
                if (p == null || !p.gameObject.activeSelf || root.Session.Ledger.GetLocation(p.DebrisId) != Core.DebrisLocation.World
                    || root.Session.Ledger.GetUnits(p.DebrisId) < minUnits)
                {
                    continue;
                }

                float d = Vector3.Distance(p.transform.position, near);
                if (d < bestD)
                {
                    best = p;
                    bestD = d;
                }
            }

            return best;
        }

        /// <summary>
        /// Dual hands and the lock magnet in the built game: both hands in space, idle, flight, small and bulky grabs,
        /// magnet sweep with locked pieces, cutter, wrist scanner, hatch, terminal, walking in the ship; plus a frame
        /// sequence of a magnet fly-by (pieces captured in passing keep chasing the player).
        /// </summary>
        private IEnumerator Hands(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            var s = root.Session;
            s.Wallet.TryAdd(Core.ResourceKind.Credits, 2_000_000);
            for (int i = 0; i < 4; i++)
            {
                root.TryBuyBranch(Core.UpgradeEffectKind.InventoryCapacity);
            }

            root.TryBuyBranch(Core.UpgradeEffectKind.MagnetTier);
            root.TryBuyBranch(Core.UpgradeEffectKind.CutterTier);
            s.Wallet.TryAdd(Core.ResourceKind.Fuel, 125_000);
            Vector3 capsule = root.Capsule.transform.position;
            Vector3 earth = PrototypeWorldBuilder.EarthPosition;
            Vector3 spaceEye = capsule + new Vector3(3f, 5f, 34f);
            root.SelectToolSlot(1);
            yield return Frames(30);

            // 1–2. both hands in open space (HUD on / HUD off)
            LookFrom(root, spaceEye, earth);
            yield return Frames(90);
            yield return Shot("hands_01_space_" + tag);
            GameSettings.HudHidden = true;
            yield return Frames(20);
            yield return Shot("hands_02_idle_" + tag);
            GameSettings.HudHidden = false;

            // 3. flying forward with Shift (the hands lean back a little)
            _input.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f), Boost = true };
            yield return new WaitForSeconds(0.7f);
            yield return Shot("hands_03_flight_" + tag);
            _input.Held = default;
            yield return new WaitForSeconds(1.2f);

            // 4. grabbing a small piece (one hand) — only a real pickup plays the grab
            var piece = PieceNear(root, spaceEye, 3f);
            if (piece != null)
            {
                Vector3 p = piece.transform.position;
                LookFrom(root, p + (spaceEye - p).normalized * 2.2f + Vector3.right * 0.3f, p);
                yield return Frames(25);
                _input.Press(new PlayerInputFrame { InteractPressed = true });
                yield return Frames(8);
                yield return Shot("hands_04_grab_small_" + tag);
                yield return new WaitForSeconds(1f);
            }

            // 5. a bulky piece: both hands
            var big = PieceWithUnits(root, spaceEye, ToolViewModel.BulkyUnits, 400f);
            if (big != null)
            {
                Vector3 p = big.transform.position;
                LookFrom(root, p + (p - earth).normalized * 2.4f, p);
                yield return Frames(30);
                _input.Press(new PlayerInputFrame { InteractPressed = true });
                yield return Frames(8);
                yield return Shot("hands_05_grab_big_" + tag);
                yield return new WaitForSeconds(1f);
            }

            s.RecycleCarried();

            // 6. the magnet over the densest cluster nearby: locked pieces outlined, chasing the player
            root.SelectToolSlot(2);
            Vector3 cluster = DensestCluster(root, spaceEye, 160f, 8f);
            Vector3 outward = (cluster - earth).normalized;
            Vector3 dir = Vector3.Cross(outward, Vector3.up).normalized;
            Vector3 eye = cluster + outward * 3f - dir * 13f;
            LookFrom(root, eye, cluster);
            yield return Frames(60);
            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
            yield return Frames(20);
            yield return Shot("hands_06_magnet_" + tag);

            // fly-by: keep the button and fly past the cluster at ~14 m/s looking along the way, then look back —
            // what the cone swept over keeps chasing the player (a frame every ~0.25 s)
            float shotTimer = 0f;
            int frame = 0;
            for (float t = 0f; t < 3.2f && frame < 12; t += Time.deltaTime)
            {
                eye += dir * 14f * Time.deltaTime;
                Vector3 look = t < 1.9f ? eye + dir * 10f + (cluster - eye).normalized * 4f : eye - dir * 10f; // turn back after passing
                LookFrom(root, eye, look);
                shotTimer -= Time.deltaTime;
                if (shotTimer <= 0f)
                {
                    shotTimer = 0.27f;
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(_dir, "magnet_flyby_" + frame.ToString("00") + "_" + tag + ".png"));
                    frame++;
                }

                yield return null;
            }

            _input.Held = default;
            yield return Frames(30);
            yield return Shot("magnet_flyby_end_" + tag);
            s.RecycleCarried();

            // 7. cutter on a wreck mount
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
                yield return Shot("hands_07_cutter_" + tag);
                _input.Held = default;
            }

            // 8. wrist scanner (F tap): the left wrist comes up, the display shows the live state
            root.SelectToolSlot(1);
            LookFrom(root, spaceEye, earth);
            yield return Frames(40);
            root.Scanner.Pulse();
            yield return new WaitForSeconds(0.55f);
            yield return Shot("hands_08_scanner_" + tag);
            yield return new WaitForSeconds(1.5f);

            // 9. the side hatch (inside the capsule, hand on the handle, E)
            var c = root.Capsule.transform;
            LookFrom(root, c.TransformPoint(new Vector3(-0.6f, 0.45f, 0.5f)), c.TransformPoint(new Vector3(1.6f, -0.1f, -0.45f)));
            yield return Frames(40);
            _input.Press(new PlayerInputFrame { InteractPressed = true });
            yield return Frames(6);
            yield return Shot("hands_09_hatch_" + tag);
            yield return Frames(40);

            // 10–11. the ship: the lab terminal (pressing), then walking in the hall (hands out of view)
            root.Player.Teleport(root.SpawnPoint.position, root.Capsule.transform.eulerAngles.y, 0f);
            root.StartAutopilotTo(GameRoot.ShipDestination);
            yield return WaitTravel(root);
            var ship = root.Ship.transform;
            LookFrom(root, ship.TransformPoint(new Vector3(6.1f, 1.75f, 11.2f)), ship.TransformPoint(new Vector3(7.35f, 1.05f, 11.8f)));
            yield return Frames(50); // the hand comes up and points at the terminal (E would open the tree over it)
            yield return Shot("hands_10_terminal_" + tag);
            if (root.ResearchOpen)
            {
                root.SetResearchOpen(false);
            }

            LookFrom(root, ship.TransformPoint(new Vector3(0.6f, 1.75f, 1.5f)), ship.TransformPoint(new Vector3(0.6f, 1.5f, 10.5f)));
            _input.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f) };
            yield return new WaitForSeconds(1.0f);
            yield return Shot("hands_11_ship_walk_" + tag);
            _input.Held = default;
        }

        // ------------------------------------------------------------------ display settings: UI scaling at any resolution

        /// <summary>
        /// Every interface the display task names, at the window size given with <c>-screen-width/-screen-height</c>: the
        /// Graphics tab with its list and the confirmation dialog, the helmet HUD with a notification, scanner markers,
        /// inventory, shop, the capsule console, the strategic table and map, the lab and the technology tree, the pause menu
        /// and a dialog. The screen itself is not switched here (QA capture runs never change the display mode).
        /// </summary>
        private IEnumerator DisplayScaling(GameRoot root, string tag)
        {
            var view = FindFirstObjectByType<HudView>();
            var dm = DisplayManager.Instance;

            // settings → Graphics (title screen), the resolution list, the confirmation dialog
            root.SetSettingsOpen(true);
            if (view != null)
            {
                view.SettingsTab = HudView.GraphicsTab;
            }

            yield return Shot("disp_settings_graphics_" + tag);
            if (view != null)
            {
                view.OpenGraphicsDropdown(1);
                yield return Shot("disp_settings_resolution_list_" + tag);
                HudView.RequestClosePopup();
            }

            if (dm != null)
            {
                dm.RequestApply(new Core.DisplayChoice(1280, 720, Core.DisplayWindowMode.Windowed));
                yield return Frames(20); // the countdown runs
                yield return Shot("disp_confirm_dialog_" + tag);
                dm.Revert();
            }

            root.SetSettingsOpen(false);
            root.CloseTitle();
            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            var s = root.Session;
            s.Wallet.TryAdd(Core.ResourceKind.Credits, 3000);
            foreach (string id in new[] { "capacity_1", "magnet_1", "cutter_1", "scanner_2" })
            {
                s.TryPurchaseUpgrade(id);
            }

            s.DebugAddComponents("satellite_cpu", 2);
            s.DebugAddComponents("data_block", 2);
            s.TryStartResearch("t_lab_2");
            yield return Frames(30);

            // helmet HUD in space with a notification and scanner markers
            var container = default(Core.ComponentSource);
            foreach (var src in s.ComponentSources)
            {
                if (src.IsContainer && src.Sector == 0)
                {
                    container = src;
                    break;
                }
            }

            Vector3 cpos = V(container.Position);
            Vector3 eye = cpos + (Vector3.zero - cpos).normalized * 18f + Vector3.up * 3f;
            root.SelectToolSlot(1);
            LookFrom(root, eye, cpos);
            for (int id = 0; id < 6 && id < s.Ledger.Count; id++)
            {
                s.TryCollect(id);
            }

            yield return Frames(40);
            root.Scanner.Pulse();
            yield return new WaitForSeconds(1.4f);
            root.PostMessage(Core.DisplayRules.SizeLabel(Screen.width, Screen.height), important: false, seconds: 8f);
            yield return Shot("disp_hud_scanner_" + tag);

            root.SetInventoryOpen(true);
            yield return Shot("disp_inventory_" + tag);
            root.SetInventoryOpen(false);
            root.SetShopOpen(true);
            yield return Shot("disp_shop_" + tag);
            root.SetShopOpen(false);
            root.Player.Teleport(root.SpawnPoint.position, root.Capsule.transform.eulerAngles.y, 0f);
            yield return Frames(10);
            root.SetNavigationOpen(true);
            yield return Shot("disp_console_" + tag);
            root.SetNavigationOpen(false);

            // the ship: strategic table, map, lab, technology tree
            root.StartAutopilotTo(GameRoot.ShipDestination);
            yield return WaitTravel(root);
            var ship = root.Ship.transform;
            LookFrom(root, ship.TransformPoint(new Vector3(-1.4f, 2.0f, 6.4f)), ship.TransformPoint(new Vector3(-4.2f, 1.35f, 8f)));
            yield return Frames(40);
            yield return Shot("disp_holotable_" + tag);
            root.SetMapOpen(true);
            yield return Frames(30);
            yield return Shot("disp_map_" + tag);
            root.SetMapOpen(false);
            LookFrom(root, ship.TransformPoint(new Vector3(2.4f, 1.85f, 10.2f)), ship.TransformPoint(new Vector3(7.0f, 1.3f, 12.2f)));
            yield return Frames(40);
            yield return Shot("disp_lab_" + tag);
            root.SetResearchOpen(true);
            yield return Frames(20);
            yield return Shot("disp_tree_" + tag);
            root.SetResearchOpen(false);

            // pause menu and a dialog
            root.SetPaused(true);
            yield return Shot("disp_pause_" + tag);
            root.RequestNewGame();
            yield return Shot("disp_dialog_" + tag);
            root.CancelNewGame();
            root.SetPaused(false);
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
