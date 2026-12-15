using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M14.1 / M15 acceptance shots (-sc-scenario m15): the four start-zone presets from one viewpoint (with a short frame
    /// time sample each), the experimental Great Orbital Junkyard before and while the rigs work, and an industrial
    /// junkyard cluster half and fully cleaned by the real collect / recycle calls.
    /// </summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator M15(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            var perf = new StringBuilder("| Preset | Pieces | FPS avg | ms p99 | Objects |\n|---|---|---|---|---|\n");

            // 10–13: start zone A–D, the same viewpoint just outside the capsule
            foreach (char p in StartZonePresets.All)
            {
                root.RestartWith(p, false);
                yield return Frames(60);
                var cap = root.Capsule.transform;
                Vector3 eye = cap.position + new Vector3(0f, 1.2f, 0f) + cap.forward * 3.5f;
                LookFrom(root, eye, eye + cap.forward * 30f + Vector3.down * 4f);
                yield return Frames(40);
                yield return Shot("z" + (char)('0' + System.Array.IndexOf(StartZonePresets.All, p) + 1) + "_start_zone_" + p + "_" + tag);
                var frames = new List<float>();
                float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < 6f)
                {
                    yield return null;
                    frames.Add(Time.unscaledDeltaTime * 1000f);
                }

                frames.Sort();
                float avg = 0f;
                foreach (float f in frames)
                {
                    avg += f / frames.Count;
                }

                perf.Append(string.Format(CultureInfo.InvariantCulture, "| {0} | {1} | {2:0} | {3:0.0} | {4} |\n", p, root.Session.SmallDebrisCount, 1000f / avg,
                    frames[Mathf.Min(frames.Count - 1, (int)(frames.Count * 0.99f))], root.Field != null ? root.Field.Pieces.Count : 0));
            }

            File.WriteAllText(Path.Combine(_dir, "start_zone_perf_" + tag + ".md"), perf.ToString());

            // 20: the experimental fourth sector (feature flag), rigs at work
            root.RestartWith('A', true);
            yield return Frames(30);
            var s = root.Session;
            root.DebugUnlockAllSectors();
            int k = s.FindSector(EndgameExperiment.SectorId);
            root.StartAutopilotTo(k);
            yield return WaitTravel(root);
            var eg = s.Endgame;
            eg.Stage = 3;
            DebrisAggregate big = null;
            foreach (var a in eg.Aggregates)
            {
                if (big == null || a.TotalUnits > big.TotalUnits)
                {
                    big = a;
                }
            }

            for (int i = 0; i < 4; i++)
            {
                eg.TryDeployRig(i == 0 ? big.Id : i, 3);
            }

            // the whole sector from outside, above its plane
            Vector3 c = s.GetSectorLayout(k).Center.ToVector3();
            Vector3 far = c + new Vector3(0f, 140f, -420f);
            LookFrom(root, far, c);
            yield return Frames(60);
            yield return Shot("e20_endgame_sector_" + tag);
            // three hours of four rigs in real ticks; the player (here the script) moves every rig whose aggregate ran empty
            for (int step = 0; step < 12; step++)
            {
                s.TickEquipment(900, false);
                for (int r = 0; r < eg.Rigs.Count; r++)
                {
                    var rig = eg.Rigs[r];
                    if (rig.Aggregate >= 0 && eg.Aggregates[rig.Aggregate].RemainingUnits > 0)
                    {
                        continue;
                    }

                    foreach (var a in eg.Aggregates)
                    {
                        if (a.RemainingUnits > 0 && a.ReservedBy == ReservationOwner.None && eg.TryRelocateRig(r, a.Id))
                        {
                            break;
                        }
                    }
                }
            }

            LookFrom(root, far, c);
            yield return Frames(60);
            yield return Shot("e20b_endgame_after_3h_" + tag);
            Debug.Log("[ArtCapture] endgame: processed " + eg.ProcessedUnits + " of 1e9 after 3 h of 4 rigs Mk III");

            // 21–22: an industrial junkyard of the graveyard, half and fully cleaned (real collect + recycle)
            root.RestartWith('A', false);
            yield return Frames(30);
            s = root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 5_000_000);
            s.DebugCompleteAllResearch();
            for (int i = 0; i < 32 && root.TryBuyBranch(UpgradeEffectKind.InventoryCapacity) == PurchaseOutcome.Purchased; i++)
            {
            }

            root.DebugUnlockAllSectors();
            root.StartAutopilotTo(1);
            yield return WaitTravel(root);
            var grave = s.GetSectorLayout(1);
            DebrisClusterInfo junk = null;
            foreach (var cl in grave.Clusters)
            {
                if (cl.Shape == ClusterShape.Junkyard)
                {
                    junk = cl;
                }
            }

            _sectorCentre = grave.Center.ToVector3();
            Vector3 eye2 = Eye(junk, 2.0f);
            yield return CleanCluster(root, grave, junk, eye2, 0.5f);
            yield return View(root, junk, 2.0f, "e21_junkyard_half_cleaned_" + tag);
            yield return CleanCluster(root, grave, junk, eye2, 1.0f);
            yield return View(root, junk, 2.0f, "e22_junkyard_cleaned_" + tag);
            Debug.Log("[ArtCapture] junkyard " + junk.Id + " cleaned " + s.ClusterCleanedFraction(1, junk.Index).ToString("P1"));
            yield return Frames(10);
        }
    }
}
