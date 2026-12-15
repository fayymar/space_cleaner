using System.Collections;
using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M14 acceptance shots from the built game (-sc-scenario m14): the dense clusters of every kind, mass collection with
    /// the hand tools, the scanner and drones in a cluster, and one cluster before, half-cleaned and cleaned. Every frame
    /// is a real frame of the running game; the only shortcuts are the sandbox ones (credits, research, teleporting the
    /// player to the viewpoint).
    /// </summary>
    public sealed partial class ArtCaptureDriver
    {
        private IEnumerator M14(GameRoot root, string tag)
        {
            if (root.TitleOpen)
            {
                root.CloseTitle();
            }

            _input = new ScriptedInputSource();
            root.Input.SetSource(_input);
            var s = root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 5_000_000);
            s.DebugCompleteAllResearch();
            foreach (var u in s.Balance.Upgrades)
            {
                if (u.Effect != UpgradeEffectKind.VesselTier && u.Effect != UpgradeEffectKind.StationTier)
                {
                    BuyWithPrerequisites(s, u.Id);
                }
            }

            // the loadout changes only aboard the ship
            root.StartAutopilotTo(GameRoot.ShipDestination);
            yield return WaitTravel(root);
            s.TrySetLoadoutSlot(0, ToolKind.Magnet);
            s.TrySetLoadoutSlot(1, ToolKind.GravityCollector);
            s.TrySetLoadoutSlot(2, ToolKind.CaptureNet);
            Debug.Log("[ArtCapture] loadout " + s.HotbarTool(2) + " " + s.HotbarTool(3) + " " + s.HotbarTool(4));
            root.StartAutopilotTo(0);
            yield return WaitTravel(root);
            yield return Frames(30);

            // 1. the start zone right after leaving the capsule, looking at the field
            var cap = root.Capsule.transform;
            Vector3 field = DenseSpot(root);
            Vector3 hatch = cap.position + (field - cap.position).normalized * 3.5f + Vector3.up * 0.8f;
            LookFrom(root, hatch, field);
            yield return Frames(40);
            yield return Shot("m14_01_start_zone_" + tag);

            root.DebugUnlockAllSectors();
            var grave = s.GetSectorLayout(1);
            var belt = s.GetSectorLayout(2);

            // 2–6: the cluster kinds (the capsule flies to each sector, the player looks from outside the cluster)
            root.StartAutopilotTo(1);
            yield return WaitTravel(root);
            var cloud = Pick(grave, ClusterShape.Cloud, small: true);
            yield return View(root, cloud, 2.2f, "m14_02_small_cloud_" + tag);
            yield return View(root, Pick(grave, ClusterShape.Junkyard), 2.4f, "m14_03_junkyard_" + tag);
            yield return View(root, Pick(grave, ClusterShape.WreckHalo), 2.6f, "m14_05_rocket_graveyard_" + tag);

            root.StartAutopilotTo(2);
            yield return WaitTravel(root);
            yield return View(root, Pick(belt, ClusterShape.WreckHalo), 3.2f, "m14_04_satellite_graveyard_" + tag);
            yield return View(root, Pick(belt, ClusterShape.Junkyard), 1.9f, "m14_06_station_junkyard_" + tag);

            // 7–9: mass collection with the hand tools at a dense cloud of the belt
            var work = Pick(belt, ClusterShape.Cloud, small: true);
            yield return Approach(root, work, 0.9f);
            yield return Select(root, 2); // magnet
            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
            yield return new WaitForSeconds(1.6f);
            yield return Shot("m14_07_magnet_mass_" + tag);
            _input.Held = default;
            s.RecycleCarried();
            yield return Select(root, 3); // gravity collector
            _input.Held = new PlayerInputFrame { PrimaryHeld = true };
            yield return new WaitForSeconds(2.2f);
            yield return Shot("m14_08_gravity_mass_" + tag);
            _input.Held = default;
            s.RecycleCarried();
            yield return Select(root, 4); // capture net
            yield return Approach(root, Pick(belt, ClusterShape.Clump), 1.6f);
            _input.Press(new PlayerInputFrame { PrimaryPressed = true });
            yield return new WaitForSeconds(0.45f);
            yield return Shot("m14_09_net_" + tag);
            yield return new WaitForSeconds(2.5f);
            s.RecycleCarried();

            // 10: the scanner finds a component inside a cluster
            if (root.Scanner != null)
            {
                var junk = Pick(belt, ClusterShape.Junkyard);
                yield return Approach(root, junk, 1.3f);
                s.DebugResetScanner();
                root.Scanner.Pulse();
                yield return new WaitForSeconds(1.4f);
                yield return Shot("m14_10_scanner_component_" + tag);
            }

            // 11: drones working in the dense belt
            s.TickEquipment(10, true);
            var halo = Pick(belt, ClusterShape.Cloud, small: false);
            yield return Approach(root, halo, 1.5f);
            yield return new WaitForSeconds(5f);
            yield return Shot("m14_11_drones_" + tag);

            // 12–14: one cluster before, half-cleaned (outer side first, as a player works) and cleaned
            var target = Isolated(grave, ClusterShape.Cloud) ?? Pick(grave, ClusterShape.Cloud, small: true, skip: cloud);
            root.StartAutopilotTo(GameRoot.ShipDestination);
            yield return WaitTravel(root);
            root.StartAutopilotTo(1);
            yield return WaitTravel(root);
            _sectorCentre = grave.Center.ToVector3();
            Vector3 eye = Eye(target, 2.4f);
            yield return View(root, target, 2.4f, "m14_12_cluster_before_" + tag);
            yield return CleanCluster(root, grave, target, eye, 0.5f);
            yield return View(root, target, 2.4f, "m14_13_cluster_half_" + tag);
            yield return CleanCluster(root, grave, target, eye, 1.0f);
            yield return View(root, target, 2.4f, "m14_14_cluster_cleared_" + tag);
            Debug.Log("[ArtCapture] cluster " + target.Id + " cleaned " + s.ClusterCleanedFraction(1, target.Index).ToString("P1"));
            yield return Frames(10);
        }

        private static DebrisClusterInfo Pick(SectorLayout layout, ClusterShape shape, bool small = false, DebrisClusterInfo skip = null)
        {
            DebrisClusterInfo best = null;
            foreach (var c in layout.Clusters)
            {
                if (c.Shape != shape || c == skip || c.ChunkCount == 0)
                {
                    continue;
                }

                // small: the most compact of a few hundred pieces; otherwise the biggest
                bool better = best == null || (small
                    ? Mathf.Abs(c.InitialPieces - 450) < Mathf.Abs(best.InitialPieces - 450)
                    : c.InitialPieces > best.InitialPieces);
                if (better)
                {
                    best = c;
                }
            }

            return best ?? layout.Clusters[0];
        }

        private static Vector3 _sectorCentre;

        /// <summary>
        /// A viewpoint outside the cluster on the side of the sector centre, looking outwards: the cluster stands against
        /// open space, not in front of the other clusters (so before / after shots show this cluster only).
        /// </summary>
        private static Vector3 Eye(DebrisClusterInfo c, float extents)
        {
            Vector3 centre = c.Center.ToVector3();
            Vector3 dir = _sectorCentre - centre;
            dir = dir.sqrMagnitude > 1f ? dir.normalized : new Vector3(0.35f, 0.3f, -0.9f).normalized;
            dir = (dir + Vector3.up * 0.25f).normalized;
            return centre + dir * Mathf.Max(8f, c.Extent * extents);
        }

        /// <summary>The small cluster farthest from every other cluster (a clean background).</summary>
        private static DebrisClusterInfo Isolated(SectorLayout layout, ClusterShape shape)
        {
            DebrisClusterInfo best = null;
            float bestGap = float.MinValue;
            foreach (var c in layout.Clusters)
            {
                if (c.Shape != shape || c.ChunkCount == 0 || c.InitialPieces > 1500)
                {
                    continue;
                }

                float gap = float.MaxValue;
                foreach (var o in layout.Clusters)
                {
                    if (o != c && o.Shape != ClusterShape.FineField)
                    {
                        gap = Mathf.Min(gap, (o.Center - c.Center).Magnitude - o.Extent - c.Extent);
                    }
                }

                if (gap > bestGap)
                {
                    bestGap = gap;
                    best = c;
                }
            }

            return best;
        }

        private IEnumerator View(GameRoot root, DebrisClusterInfo c, float extents, string name)
        {
            if (c == null)
            {
                yield break;
            }

            _sectorCentre = root.Session.GetSectorLayout(root.CurrentSector > 0 ? root.CurrentSector : 1).Center.ToVector3();
            LookFrom(root, Eye(c, extents), c.Center.ToVector3());
            root.Streamer.StreamNow();
            yield return Frames(45);
            yield return Shot(name);
        }

        private IEnumerator Approach(GameRoot root, DebrisClusterInfo c, float extents)
        {
            if (c == null)
            {
                yield break;
            }

            _sectorCentre = root.Session.GetSectorLayout(root.CurrentSector > 0 ? root.CurrentSector : 1).Center.ToVector3();
            LookFrom(root, Eye(c, extents), c.Center.ToVector3());
            root.Streamer.StreamNow();
            yield return Frames(30);
        }

        /// <summary>
        /// Cleans a cluster up to a share of its pieces through the real collect and recycle calls, nearest to the
        /// viewpoint first. The player stands far away meanwhile, so the streamer rebuilds the cluster from the ledger.
        /// </summary>
        private IEnumerator CleanCluster(GameRoot root, SectorLayout layout, DebrisClusterInfo c, Vector3 from, float share)
        {
            var s = root.Session;
            LookFrom(root, layout.Center.ToVector3() + new Vector3(0f, 600f, 0f), layout.Center.ToVector3());
            root.Streamer.StreamNow();
            yield return Frames(5);
            var pieces = new List<DebrisSpawn>();
            for (int k = c.FirstChunk; k < c.FirstChunk + c.ChunkCount; k++)
            {
                pieces.AddRange(layout.GenerateChunk(k));
            }

            pieces.Sort((a, b) => (a.Position.ToVector3() - from).sqrMagnitude.CompareTo((b.Position.ToVector3() - from).sqrMagnitude));
            int goal = Mathf.CeilToInt(pieces.Count * share);
            int done = 0;
            foreach (var p in pieces)
            {
                if (done >= goal)
                {
                    break;
                }

                if (s.Ledger.GetLocation(p.Id) == DebrisLocation.World)
                {
                    if (s.TryCollect(p.Id) == CollectOutcome.InventoryFull)
                    {
                        s.RecycleCarried();
                        s.TryCollect(p.Id);
                    }
                }

                done++;
            }

            s.RecycleCarried();
            root.Streamer.MarkFarDirty();
            yield return Frames(5);
        }
    }
}
