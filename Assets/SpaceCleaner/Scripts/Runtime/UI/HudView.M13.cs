using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M13: the ship's equipment terminal window (loadout) and the automation management screen.</summary>
    public sealed partial class HudView
    {
        private Vector2 _equipScroll;

        private void DrawEquipment(GameSession s, float width)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = Color.white;

            float w = Mathf.Min(1180f, width - 60f);
            var rect = new Rect(width * 0.5f - w * 0.5f, 90, w, 900);
            GUI.Box(rect, GUIContent.none, _box);
            GUILayout.BeginArea(new Rect(rect.x + 30, rect.y + 20, rect.width - 60, rect.height - 40));
            GUILayout.BeginHorizontal();
            GUILayout.Label(root.EquipmentTab == 0 ? UiText.EquipmentTitle : root.EquipmentTab == 2 ? UiText.ModulesTitle : UiText.AutomationTitle, _labelBig);
            GUILayout.FlexibleSpace();
            GUILayout.Label(UiText.Credits(s.Wallet.Credits), _labelBig);
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(root.EquipmentTab == 0, UiText.EquipmentTabLoadout, _button, GUILayout.Height(44), GUILayout.Width(260)) && root.EquipmentTab != 0)
            {
                root.EquipmentTab = 0;
                GUIUtility.ExitGUI();
            }

            if (GUILayout.Toggle(root.EquipmentTab == 1, UiText.EquipmentTabAutomation, _button, GUILayout.Height(44), GUILayout.Width(260)) && root.EquipmentTab != 1)
            {
                root.EquipmentTab = 1;
                GUIUtility.ExitGUI();
            }

            // M18: the processing modules of the recycling bay are bought here (at the ship)
            if (GUILayout.Toggle(root.EquipmentTab == 2, UiText.EquipmentTabModules, _button, GUILayout.Height(44), GUILayout.Width(260)) && root.EquipmentTab != 2)
            {
                root.EquipmentTab = 2;
                GUIUtility.ExitGUI();
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            _equipScroll = GUILayout.BeginScrollView(_equipScroll, GUILayout.Height(690));
            if (root.EquipmentTab == 0)
            {
                DrawLoadout(s);
            }
            else if (root.EquipmentTab == 2)
            {
                DrawModules(s);
            }
            else
            {
                DrawAutomation(s);
            }

            GUILayout.EndScrollView();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(UiText.EquipmentClose, _button, GUILayout.Height(52)))
            {
                root.SetEquipmentOpen(false);
            }

            GUILayout.EndArea();
        }

        // ---------------------------------------------------------------- loadout

        private void DrawLoadout(GameSession s)
        {
            GUILayout.Label(UiText.LoadoutHint, _label);
            if (!s.CanChangeLoadout)
            {
                GUI.color = UiTheme.Orange;
                GUILayout.Label(UiText.LoadoutNotAtShip, _labelSmallShop);
                GUI.color = Color.white;
            }

            GUILayout.Space(8);
            bool anyOwned = false;
            for (int key = 2; key <= s.HotbarSize; key++)
            {
                GUILayout.BeginVertical(_box);
                GUILayout.BeginHorizontal();
                var current = s.HotbarTool(key);
                GUILayout.Label(UiText.LoadoutSlot(key) + ":  " + (current == ToolKind.Hands ? UiText.LoadoutEmpty : UiText.ToolName(current)), _labelBigOneLine ?? _labelBig);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUI.enabled = s.CanChangeLoadout;
                foreach (var tool in ToolIds.All)
                {
                    if (tool == ToolKind.Hands || !s.OwnsTool(tool))
                    {
                        continue;
                    }

                    anyOwned = true;
                    if (GUILayout.Toggle(current == tool, UiText.ToolName(tool), _button, GUILayout.Height(40), GUILayout.MinWidth(150)) && current != tool)
                    {
                        s.TrySetLoadoutSlot(key - 2, tool);
                        root.PlaySound(SfxKind.Click);
                    }
                }

                if (current != ToolKind.Hands && GUILayout.Button("×", _button, GUILayout.Width(44), GUILayout.Height(40)))
                {
                    s.TrySetLoadoutSlot(key - 2, ToolKind.Hands);
                }

                GUI.enabled = true;
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
                GUILayout.Space(6);
            }

            if (!anyOwned)
            {
                GUILayout.Label(UiText.LoadoutNoTools, _label);
            }

            GUILayout.Space(10);
            GUILayout.Label(UiText.LoadoutOwnedTools, _labelBig);
            foreach (var tool in ToolIds.All)
            {
                if (!s.OwnsTool(tool))
                {
                    continue;
                }

                string tier = tool == ToolKind.Hands ? string.Empty : "  ·  " + UiText.Mk(s.ToolTier(tool));
                GUILayout.Label(UiText.ToolName(tool) + tier + " — " + UiText.ToolDescription(tool), _label);
            }

            if (s.Container != null)
            {
                GUILayout.Space(10);
                GUILayout.BeginHorizontal(_box);
                string where = s.Container.Place == ContainerPlace.AtShip ? UiText.ContainerAtShip : UiText.ContainerInSector(s.GetSectorName(s.Container.Sector));
                GUILayout.Label(UiText.ContainerName + " · " + where + " · " + UiText.ContainerFill(s.Container.Hold.UsedUnits, s.Container.Hold.CapacityUnits), _label);
                GUILayout.FlexibleSpace();
                GUI.enabled = s.Container.Place == ContainerPlace.InSpace;
                if (GUILayout.Button(UiText.ContainerRecall, _button, GUILayout.Width(380), GUILayout.Height(44)))
                {
                    s.RecallContainer();
                    root.PostMessage(UiText.ContainerRecalled, false, 3f);
                }

                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
        }

        // ---------------------------------------------------------------- automation

        private void DrawAutomation(GameSession s)
        {
            // collectors (M5 swarm)
            Section(UiText.AutoCollectors, s.DroneCount > 0
                ? UiText.AutoCount(s.BusyDroneCount, s.DroneCount) + "  ·  " + UiText.Mk(s.DroneTier) + "  ·  " + UiText.AutoFollowCapsule
                : UiText.AutoNone);

            // haulers: sector + priority
            GUILayout.BeginVertical(_box);
            GUILayout.Label(UiText.AutoHaulers + ":  " + (s.HaulerCount > 0 ? s.HaulerCount.ToString() : UiText.AutoNone), _labelBold ?? _label);
            if (s.HaulerCount > 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(UiText.AutoSector, _label, GUILayout.Width(110));
                if (GUILayout.Toggle(s.HaulerSector < 0, UiText.AutoFollowCapsule, _button, GUILayout.Height(38)) && s.HaulerSector >= 0)
                {
                    s.TryAssignHaulers(-1, s.HaulersFullestFirst);
                }

                SectorButtons(s, s.HaulerSector, k => s.TryAssignHaulers(k, s.HaulersFullestFirst));
                GUILayout.EndHorizontal();
                if (GUILayout.Button(s.HaulersFullestFirst ? UiText.AutoPriorityFullest : UiText.AutoPriorityNearest, _button, GUILayout.Height(38), GUILayout.Width(420)))
                {
                    s.TryAssignHaulers(s.HaulerSector, !s.HaulersFullestFirst);
                }
            }

            GUILayout.EndVertical();
            GUILayout.Space(6);

            // dismantlers: sector
            GUILayout.BeginVertical(_box);
            GUILayout.Label(UiText.AutoDismantlers + ":  " + (s.DismantlerCount > 0 ? s.DismantlerCount.ToString() : UiText.AutoNone), _labelBold ?? _label);
            if (s.DismantlerCount > 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(UiText.AutoSector, _label, GUILayout.Width(110));
                if (GUILayout.Toggle(s.DismantlerSector < 0, UiText.AutoFollowCapsule, _button, GUILayout.Height(38)) && s.DismantlerSector >= 0)
                {
                    s.TryAssignDismantlers(-1);
                }

                SectorButtons(s, s.DismantlerSector, k => s.TryAssignDismantlers(k));
                GUILayout.EndHorizontal();
            }

            GUILayout.EndVertical();
            GUILayout.Space(6);

            // beacons
            GUILayout.BeginVertical(_box);
            GUILayout.Label(UiText.AutoBeacons + ":  " + s.Beacons.Count + " / " + s.BeaconCount, _labelBold ?? _label);
            for (int i = 0; i < s.Beacons.Count; i++)
            {
                var b = s.Beacons[i];
                GUILayout.Label(UiText.AutoBeaconLine(i, s.GetSectorName(b.Sector), b.Store.UsedUnits, b.Store.CapacityUnits), _label);
            }

            GUILayout.EndVertical();
            GUILayout.Space(6);

            // station
            GUILayout.BeginVertical(_box);
            var st = s.Station;
            string stLine = st == null ? UiText.StationNotOwned : !st.Placed ? UiText.StationNotPlaced
                : s.GetSectorName(st.Sector) + " · " + UiText.ContainerFill(st.Buffer.UsedUnits, st.Buffer.CapacityUnits) + " · " + UiText.AutoRate(st.RecentRate)
                  + " · " + UiText.Units(st.ProcessedUnits);
            GUILayout.Label(UiText.StationName + ":  " + stLine, _labelBold ?? _label);
            if (st != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(UiText.StationPlaceIn, _label, GUILayout.Width(140));
                SectorButtons(s, st.Placed ? st.Sector : -2, k => Report(s.TryPlaceStation(k)));
                GUILayout.EndHorizontal();
            }

            GUILayout.EndVertical();
            GUILayout.Space(6);

            // vessel
            GUILayout.BeginVertical(_box);
            var v = s.Vessel;
            string vLine = v == null ? UiText.StationNotOwned
                : UiText.VesselStatusName(v.Status) + (v.Sector >= 0 ? " · " + s.GetSectorName(v.Sector) : string.Empty)
                  + " · " + UiText.ContainerFill(v.Hold.UsedUnits, v.Hold.CapacityUnits) + " · " + UiText.AutoRate(v.RecentRate);
            GUILayout.Label(UiText.AutoVessel + ":  " + vLine, _labelBold ?? _label);
            if (v != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(UiText.AutoAssign + ":", _label, GUILayout.Width(140));
                SectorButtons(s, v.Status != VesselStatus.Docked ? v.Sector : -2, k => Report(s.TryAssignVessel(k, s.DefaultWorkCenter(k))));
                if (GUILayout.Button(UiText.AutoRecall, _button, GUILayout.Height(38), GUILayout.Width(150)))
                {
                    Report(s.RecallVessel());
                }

                GUILayout.EndHorizontal();
            }

            GUILayout.EndVertical();
            GUILayout.Space(10);

            // problems
            GUILayout.Label(UiText.AutoProblems, _labelBig);
            var problems = s.LogisticsProblems();
            if (problems.Count == 0)
            {
                GUILayout.Label(UiText.AutoNoProblems, _label);
            }

            foreach (string p in problems)
            {
                GUI.color = UiTheme.Orange;
                GUILayout.Label("•  " + UiText.Problem(p, s.GetSectorName), _labelSmallShop);
                GUI.color = Color.white;
            }
        }

        private void Section(string title, string line)
        {
            GUILayout.BeginVertical(_box);
            GUILayout.Label(title + ":  " + line, _labelBold ?? _label);
            GUILayout.EndVertical();
            GUILayout.Space(6);
        }

        private void SectorButtons(GameSession s, int selected, System.Action<int> pick)
        {
            for (int k = 0; k < s.SectorCount; k++)
            {
                bool open = s.IsSectorUnlocked(k);
                GUI.enabled = open;
                if (GUILayout.Toggle(selected == k, s.GetSectorName(k), _button, GUILayout.Height(38)) && selected != k && open)
                {
                    pick(k);
                    root.PlaySound(SfxKind.Click);
                }
            }

            GUI.enabled = true;
        }

        private void Report(EquipmentOutcome outcome)
        {
            if (outcome != EquipmentOutcome.Ok)
            {
                root.PostMessage(UiText.EquipmentOutcomeText(outcome), true, 3f);
                root.PlaySound(SfxKind.Denied);
            }
        }
    }
}
