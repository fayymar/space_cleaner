using System.Collections;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Art Delivery V1 acceptance shots (-sc-scenario artv1): every PDA section (wave B hologram, all 7 tabs), the
    /// debris a player handles (close and at tool range) and the capsule from outside. The title screen is shot by
    /// Start() before this runs (brand wordmark from Resources/SpaceCleanerBrand.txt). Throw-away save, in-memory settings.
    /// </summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator ArtV1(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            yield return Frames(60);

            var cap = root.Capsule.transform;
            Vector3 outside = cap.position + cap.forward * 6f + Vector3.up * 1f;

            // debris close (hand range) and at tool range
            var piece = PieceNear(root, outside, 0f);
            if (piece != null)
            {
                Vector3 p = piece.transform.position;
                LookFrom(root, p - cap.forward * 1.6f + Vector3.up * 0.3f, p);
                yield return Frames(30);
                yield return Shot("artv1_01_debris_close_" + tag);
                LookFrom(root, p - cap.forward * 9f + Vector3.up * 1.5f, p);
                yield return Frames(30);
                yield return Shot("artv1_02_debris_toolrange_" + tag);
            }

            // capsule exterior
            LookFrom(root, cap.position + cap.forward * 9f + cap.right * 5f + Vector3.up * 2.5f, cap.position);
            yield return Frames(30);
            yield return Shot("artv1_03_capsule_" + tag);

            // every PDA section; one tracked purchase so the overview has a row
            foreach (var u in root.Session.Balance.Upgrades)
            {
                if (u.CostCredits > root.Session.Wallet.Credits)
                {
                    root.Session.SetPdaFavorite(u.Id, true);
                    break;
                }
            }

            LookFrom(root, outside + cap.forward * 4f, outside + cap.forward * 40f);
            yield return Frames(10);
            foreach (PdaTab tab in new[] { PdaTab.Overview, PdaTab.Quests, PdaTab.Signals, PdaTab.Mail, PdaTab.Catalog, PdaTab.Components, PdaTab.Research })
            {
                root.SetPdaOpen(true, tab);
                yield return Frames(20);
                yield return Shot("artv1_04_pda_" + tab.ToString().ToLowerInvariant() + "_" + tag);
            }

            root.SetPdaOpen(false);
            yield return Frames(10);

            // menus (board 14): pause, every settings tab
            root.SetPaused(true);
            yield return Frames(10);
            yield return Shot("artv1_05_pause_" + tag);
            root.SetSettingsOpen(true);
            var view = FindFirstObjectByType<HudView>();
            for (int tab = 0; tab <= 4 && view != null; tab++)
            {
                view.SettingsTab = tab;
                yield return Frames(5);
                yield return Shot("artv1_06_settings_tab" + tab + "_" + tag);
            }

            if (view != null)
            {
                view.SettingsTab = 0;
            }

            root.SetSettingsOpen(false);
            root.SetPaused(false);
            yield return Frames(10);

            // frame cost of the hologram: same view, PDA closed vs open (catalogue, the longest list), uncapped
            int vsync = QualitySettings.vSyncCount, target = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var closed = new FrameSample();
            var open = new FrameSample();
            for (int round = 0; round < 3; round++)
            {
                root.SetPdaOpen(false);
                yield return Frames(30);
                yield return closed.Collect(300);
                root.SetPdaOpen(true, PdaTab.Catalog);
                yield return Frames(30);
                yield return open.Collect(300);
            }

            root.SetPdaOpen(false);
            QualitySettings.vSyncCount = vsync;
            Application.targetFrameRate = target;
            string line = "[ArtV1Perf] " + tag + " PDA closed " + closed + " | PDA open (catalogue) " + open;
            Debug.Log(line);
            System.IO.File.AppendAllText(System.IO.Path.Combine(_dir, "artv1_perf.txt"), line + System.Environment.NewLine);
        }

        /// <summary>Unscaled frame times (the PDA slows the world clock, not the frame).</summary>
        private sealed class FrameSample
        {
            private readonly System.Collections.Generic.List<float> _ms = new System.Collections.Generic.List<float>();

            public IEnumerator Collect(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    yield return null;
                    _ms.Add(Time.unscaledDeltaTime * 1000f);
                }
            }

            public override string ToString()
            {
                if (_ms.Count == 0)
                {
                    return "n/a";
                }

                var s = new System.Collections.Generic.List<float>(_ms);
                s.Sort();
                float sum = 0f;
                foreach (float v in s)
                {
                    sum += v;
                }

                float avg = sum / s.Count;
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, "avg {0:0.00} ms ({1:0} FPS), p95 {2:0.00} ms, p99 {3:0.00} ms, n {4}",
                    avg, 1000f / avg, s[(int)(s.Count * 0.95f)], s[(int)(s.Count * 0.99f)], s.Count);
            }
        }
    }
}
