using System.Collections;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M15.1 / M16 acceptance shots (-sc-scenario m16): the frameless crosshair prompt on debris and on the pilot
    /// console, notification lanes with the mail / shop badges, the settings check boxes, and every PDA section.
    /// Throw-away save folder and in-memory settings like every capture run.
    /// </summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator M16(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            yield return Frames(60);

            // 1. prompt on a debris piece just outside the capsule
            var cap = root.Capsule.transform;
            Vector3 outside = cap.position + cap.forward * 6f + Vector3.up * 1f;
            var piece = PieceNear(root, outside, 0f);
            if (piece != null)
            {
                Vector3 p = piece.transform.position;
                LookFrom(root, p - cap.forward * 2.2f + Vector3.up * 0.4f, p);
                yield return Frames(30);
                yield return Shot("m16_01_prompt_debris_" + tag);
            }

            // 2. the pilot console prompt (one press, destination named) from the cabin
            var console = FindFirstObjectByType<PilotConsole>();
            if (console != null)
            {
                Vector3 c = console.transform.position;
                LookFrom(root, root.SpawnPoint.position + Vector3.up * PlayerController.EyeOffset, c);
                yield return Frames(30);
                yield return Shot("m16_02_prompt_console_" + tag);
            }

            // 3. notification lanes and badges: two ordinary top right, one waiting, a critical one in the centre
            root.Session.Wallet.TryAdd(ResourceKind.Credits, 2_500);
            LookFrom(root, outside + cap.forward * 4f, outside + cap.forward * 40f);
            root.Notifications.Clear();
            root.PostMessage(UiText.Purchased("Mk II"), false, 20f);
            root.PostMessage(UiText.ResearchCompleted("Scanner Mk II", false), true, 20f);
            root.PostMessage("(queued)", false, 20f);
            root.PostMessage(UiText.Respawned, true, 20f, critical: true);
            yield return Frames(20);
            yield return Shot("m16_03_notifications_badges_" + tag);
            root.Notifications.Clear();

            // 4. settings: interface tab (check boxes)
            root.SetPaused(true);
            root.SetSettingsOpen(true);
            var view = FindFirstObjectByType<HudView>();
            for (int tab = 1; tab <= 3 && view != null; tab++)
            {
                view.SettingsTab = tab;
                yield return Shot("m16_04_settings_tab" + tab + "_" + tag);
            }

            if (view != null)
            {
                view.SettingsTab = 0;
            }

            root.SetSettingsOpen(false);
            root.SetPaused(false);
            yield return Frames(10);

            // 5. every PDA section (one tracked item so the overview shows tracking)
            foreach (var u in root.Session.Balance.Upgrades)
            {
                if (u.CostCredits > root.Session.Wallet.Credits && root.Session.CheckPurchase(u.Id) != PurchaseOutcome.AlreadyOwned)
                {
                    root.Session.SetPdaFavorite(u.Id, true);
                    break;
                }
            }

            // owner requirements 3/8/9: give the sections something to show (components with open uses, one owned upgrade)
            root.Session.DebugAddComponents("energy_core", 1);
            root.Session.DebugAddComponents("data_block", 3);
            root.Session.DebugAddComponents("rare_alloy", 1);
            foreach (PdaTab tab in System.Enum.GetValues(typeof(PdaTab)))
            {
                root.SetPdaOpen(true, tab);
                yield return Frames(20);
                yield return Shot("m16_05_pda_" + tab.ToString().ToLowerInvariant() + "_" + tag);
            }

            root.SetPdaOpen(false);
            yield return Frames(10);

            // 6. owner requirement 4: the intro cards of a new game (forced on: the capture runs with a sandbox save folder)
            GameRoot.ForceIntro = true;
            root.OpenIntro();
            for (int page = 0; page < GameRoot.IntroPageCount && root.IntroOpen; page++)
            {
                yield return Frames(10);
                yield return Shot("m16_06_intro_" + (page + 1) + "_" + tag);
                root.NextIntroPage();
            }

            GameRoot.ForceIntro = false;
            yield return Frames(10);
        }
    }
}
