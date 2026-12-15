using System.Collections;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M14.1 acceptance shots of the new HUD with the Orbital Compass (-sc-scenario compass), real frames of the build.</summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator CompassShots(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            var s = root.Session;
            yield return Frames(30);
            var cap = root.Capsule.transform;
            Vector3 field = DenseSpot(root);

            // 1. the new HUD right after leaving the capsule
            Vector3 hatch = cap.position + (field - cap.position).normalized * 4f + Vector3.up * 0.6f;
            LookFrom(root, hatch, field);
            yield return Frames(40);
            yield return Shot("c01_hud_compass_" + tag);

            // 2. the capsule marker: the player works 60 m out, the capsule off to the side
            Vector3 away = cap.position + new Vector3(45f, 4f, 40f);
            LookFrom(root, away, away + new Vector3(-30f, 0f, 30f));
            yield return Frames(30);
            yield return Shot("c02_compass_capsule_" + tag);

            // 4 / 5. above and below: the capsule 40 m above, then 40 m below the player
            LookFrom(root, cap.position + new Vector3(0f, -40f, -25f), cap.position + new Vector3(0f, -40f, 30f));
            yield return Frames(30);
            yield return Shot("c04_compass_above_" + tag);
            LookFrom(root, cap.position + new Vector3(0f, 40f, -25f), cap.position + new Vector3(0f, 40f, 30f));
            yield return Frames(30);
            yield return Shot("c05_compass_below_" + tag);

            // 3. a research component after a scanner pulse (real scan, real finds)
            s.Wallet.TryAdd(ResourceKind.Credits, 2_000_000);
            s.DebugCompleteAllResearch();
            for (int tier = 2; tier <= 6; tier++)
            {
                s.TryPurchaseUpgrade("scanner_" + tier);
            }

            LookFrom(root, cap.position + new Vector3(0f, 2f, 10f), cap.position + new Vector3(30f, 0f, 60f));
            s.DebugResetScanner();
            if (root.Scanner != null)
            {
                root.Scanner.Pulse();
            }

            yield return new WaitForSeconds(3f);
            yield return Shot("c03_compass_component_" + tag);

            // 7. critical oxygen outside
            LookFrom(root, away, field);
            yield return Frames(10);
            s.Oxygen.SetCurrent(s.Oxygen.Capacity * 0.08);
            yield return new WaitForSeconds(1.2f);
            yield return Shot("c07_hud_oxygen_critical_" + tag);
            s.Oxygen.FillToMax();

            // 8. full hold
            foreach (var p in root.Field.Pieces)
            {
                if (p != null && p.gameObject.activeSelf && s.TryCollect(p.DebrisId) == CollectOutcome.InventoryFull)
                {
                    break;
                }
            }

            LookFrom(root, hatch, field);
            yield return new WaitForSeconds(1f);
            yield return Shot("c08_hud_cargo_full_" + tag);
            s.RecycleCarried();

            // 6. the compass in a dense junkyard of the satellite belt
            root.DebugUnlockAllSectors();
            root.StartAutopilotTo(2);
            yield return WaitTravel(root);
            var belt = s.GetSectorLayout(2);
            DebrisClusterInfo junk = null;
            foreach (var c in belt.Clusters)
            {
                if (c.Shape == ClusterShape.Junkyard)
                {
                    junk = c;
                    break;
                }
            }

            if (junk != null)
            {
                Vector3 centre = junk.Center.ToVector3();
                LookFrom(root, centre + new Vector3(0f, 6f, -junk.Extent * 1.4f), centre);
                root.Streamer.StreamNow();
                yield return Frames(45);
                yield return Shot("c06_compass_dense_" + tag);
            }

            yield return Frames(10);
        }
    }
}
