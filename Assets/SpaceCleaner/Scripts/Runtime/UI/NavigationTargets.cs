using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M14.1: the compass's target list, rebuilt a few times a second from registries that already exist — never a pass
    /// over debris pieces:
    /// <list type="bullet">
    /// <item>the capsule (always; urgent when oxygen is critical outside), the mother ship;</item>
    /// <item>debris clusters of the current sector (Debris Cluster System, with their remaining share; cleared ones vanish);</item>
    /// <item>large wrecks not yet taken apart;</item>
    /// <item>scanner finds only after the pulse revealed them (components, experimental tech, story signals, hazards),
    /// the tracked find as the selected target — so the compass never reveals what the scanner has not found;</item>
    /// <item>equipment: beacons, the station, the salvage vessel, the towed container (setting).</item>
    /// </list>
    /// </summary>
    public static class NavigationTargets
    {
        private const long KindStride = 1L << 32;

        public static void Collect(GameRoot root, GameSession s, Vector3 eye, List<NavTarget> result)
        {
            result.Clear();
            int sector = root.CurrentSector;

            // the capsule: the first navigation target, louder when the oxygen runs out outside
            if (root.Capsule != null)
            {
                bool critical = !root.PlayerInOxygenZone && (s.Oxygen.Status == OxygenStatus.Critical || s.Oxygen.Status == OxygenStatus.Depleted);
                Add(result, NavTargetKind.Capsule, 0, root.Capsule.transform.position.ToFloat3(), UiText.CompassCapsule, -1f, critical);
            }

            if (root.Ship != null)
            {
                Add(result, NavTargetKind.MotherShip, 0, root.Ship.transform.position.ToFloat3(), UiText.CompassShip, -1f, false);
            }

            // debris clusters of this sector (real data: remaining share from the ledger counters)
            var layout = sector > 0 ? s.GetSectorLayout(sector) : null;
            if (layout != null && layout.IsClustered)
            {
                foreach (var c in layout.Clusters)
                {
                    if (c.Shape == ClusterShape.FineField || c.ChunkCount == 0)
                    {
                        continue;
                    }

                    float remaining = (float)s.ClusterRemainingFraction(sector, c.Index);
                    if (remaining < 0.01f)
                    {
                        continue; // cleared: no false target
                    }

                    if (c.Hazard >= 2)
                    {
                        Add(result, NavTargetKind.Hazard, c.Index, c.Center, UiText.CompassHazard, remaining, false);
                    }
                    else if (GameSettings.CompassClusters)
                    {
                        Add(result, NavTargetKind.Cluster, c.Index, c.Center, UiText.ClusterShapeName(c.Shape), remaining, false);
                    }
                }
            }

            // large wrecks of this sector that still hold parts
            var wrecks = s.Wrecks;
            for (int i = 0; i < wrecks.Count; i++)
            {
                var w = wrecks[i];
                if (w.SectorIndex == sector && !s.IsWreckDestroyed(w.Id))
                {
                    Add(result, NavTargetKind.Wreck, w.Id, w.Position, null, -1f, false);
                }
            }

            // scanner finds, only once revealed by a pulse (or the tracked one)
            var scanner = root.Scanner;
            if (scanner != null)
            {
                var markers = scanner.Markers;
                float now = Time.time;
                for (int i = 0; i < markers.Count; i++)
                {
                    var m = markers[i];
                    if (!m.Tracked && (now < m.RevealAt || now > m.ExpiresAt))
                    {
                        continue;
                    }

                    NavTargetKind kind;
                    string label;
                    if (m.Tracked)
                    {
                        kind = NavTargetKind.Selected;
                        label = UiText.CompassSelected;
                    }
                    else
                    {
                        switch (m.Kind)
                        {
                            case ScanTargetKind.Experimental: kind = NavTargetKind.Experimental; label = UiText.CompassExperimental; break;
                            case ScanTargetKind.Story: kind = NavTargetKind.Story; label = UiText.CompassStory; break;
                            case ScanTargetKind.Hazard: kind = NavTargetKind.Hazard; label = UiText.CompassHazard; break;
                            default: kind = NavTargetKind.Component; label = UiText.CompassComponent; break;
                        }
                    }

                    Add(result, kind, 1000 + i, m.Position.ToFloat3(), label, -1f, false);
                }
            }

            // owner requirement 1: tracked quests, intercepted signals and known exploration sites
            s.CollectObjectiveTargets(sector, result, UiText.Pick);

            if (!GameSettings.CompassEquipment)
            {
                return;
            }

            for (int i = 0; i < s.Beacons.Count; i++)
            {
                if (s.Beacons[i].Sector == sector)
                {
                    Add(result, NavTargetKind.Beacon, i, s.Beacons[i].Position, null, -1f, false);
                }
            }

            if (s.Station != null && s.Station.Placed && s.Station.Sector == sector)
            {
                Add(result, NavTargetKind.Station, 0, s.Station.Position, null, -1f, false);
            }

            if (s.Vessel != null && s.Vessel.Sector == sector && s.Vessel.Status != VesselStatus.Docked)
            {
                Add(result, NavTargetKind.Vessel, 0, s.Vessel.Position, null, -1f, false);
            }

            if (s.Container != null && s.Container.Place == ContainerPlace.InSpace && s.Container.Sector == sector)
            {
                Add(result, NavTargetKind.Container, 0, s.Container.Position, null, -1f, false);
            }
        }

        private static void Add(List<NavTarget> list, NavTargetKind kind, long index, Float3 position, string label, float remaining, bool urgent)
        {
            list.Add(new NavTarget
            {
                Kind = kind,
                Key = (long)kind * KindStride + index,
                Position = position,
                Label = label,
                Remaining = remaining,
                Urgent = urgent,
            });
        }
    }
}
