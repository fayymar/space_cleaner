using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M21: the PDA "Assignments" tab: active (with progress, tracking), offered contracts (accept / decline, no penalty)
    /// and the history of completed ones. Lists are rebuilt in Update with the rest of the PDA data, never inside OnGUI.
    /// </summary>
    public sealed partial class HudView
    {
        private readonly List<QuestDefinition> _questsActive = new List<QuestDefinition>();
        private readonly List<QuestDefinition> _questsOffered = new List<QuestDefinition>();
        private readonly List<QuestDefinition> _questsDone = new List<QuestDefinition>();
        private readonly List<QuestDefinition> _questsDeclined = new List<QuestDefinition>();

        /// <summary>Called from the PDA data tick (four times a second while the PDA is open).</summary>
        private void RefreshQuestLists(GameSession s)
        {
            s.QuestsWithStatus(QuestStatus.Active, _questsActive);
            s.QuestsWithStatus(QuestStatus.Available, _questsOffered);
            s.QuestsWithStatus(QuestStatus.Declined, _questsDeclined);
            _questsOffered.AddRange(_questsDeclined);
            s.QuestsWithStatus(QuestStatus.Completed, _questsDone);
        }

        private void DrawPdaQuests(GameSession s)
        {
            _pdaScroll = GUILayout.BeginScrollView(_pdaScroll, GUILayout.ExpandHeight(true));
            GUILayout.Label(UiText.QuestsActive, _pdaRowTitle);
            if (_questsActive.Count == 0)
            {
                GUILayout.Label(UiText.QuestsNoneActive, _pdaSmall);
            }

            foreach (var q in _questsActive)
            {
                var (cur, target) = s.GetQuestProgress(q.Id);
                bool primary = s.PrimaryQuest == q.Id;
                bool tracked = primary || ContainsId(s.SecondaryQuests, q.Id);
                GUILayout.BeginVertical(_pdaRow);
                GUILayout.BeginHorizontal();
                // Art V1: amber (#FFBA63) marks the active item in the hologram; the safety orange multiplied by the
                // label colour read as red, and red is reserved for danger (Art Bible §1)
                GUI.color = primary ? UiTheme.Amber : Color.white;
                GUILayout.Label(UiText.QuestTitle(q) + (primary ? "  " + UiText.QuestPrimaryMark : tracked ? "  " + UiText.QuestTrackedMark : string.Empty), _pdaRowTitle);
                GUI.color = Color.white;
                GUILayout.FlexibleSpace();
                if (!primary && GUILayout.Button(UiText.QuestMakePrimary, _pdaButton, GUILayout.Width(220), GUILayout.Height(36)))
                {
                    s.TrackQuest(q.Id, true);
                    GUIUtility.ExitGUI();
                }

                GUILayout.EndHorizontal();
                GUILayout.Label(UiText.QuestText(q), _pdaSmall);
                var bar = GUILayoutUtility.GetRect(10, 18, GUILayout.ExpandWidth(true));
                if (Event.current.type == EventType.Repaint)
                {
                    UiTheme.Bar(bar, target > 0 ? Mathf.Clamp01((float)cur / target) : 0f, UiTheme.Cyan);
                }

                GUILayout.Label(UiText.QuestProgress(q, cur, target) + "   " + UiText.QuestReward(q, s), _pdaSmall);
                GUILayout.EndVertical();
            }

            GUILayout.Space(10);
            GUILayout.Label(UiText.QuestsOffered, _pdaRowTitle);
            if (_questsOffered.Count == 0)
            {
                GUILayout.Label(UiText.QuestsNoneOffered, _pdaSmall);
            }

            foreach (var q in _questsOffered)
            {
                GUILayout.BeginVertical(_pdaRow);
                GUILayout.Label(UiText.QuestTitle(q), _pdaRowTitle);
                GUILayout.Label(UiText.QuestText(q), _pdaSmall);
                GUILayout.Label(UiText.QuestReward(q, s), _pdaSmall);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(UiText.QuestAccept, _pdaButton, GUILayout.Width(220), GUILayout.Height(38)))
                {
                    s.AcceptQuest(q.Id);
                    InvalidatePdaData();
                    GUIUtility.ExitGUI();
                }

                if (s.GetQuestStatus(q.Id) == QuestStatus.Available && GUILayout.Button(UiText.QuestDecline, _pdaButton, GUILayout.Width(220), GUILayout.Height(38)))
                {
                    s.DeclineQuest(q.Id);
                    InvalidatePdaData();
                    GUIUtility.ExitGUI();
                }

                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }

            if (_questsDone.Count > 0)
            {
                GUILayout.Space(10);
                GUILayout.Label(UiText.QuestsDone, _pdaRowTitle);
                GUI.color = new Color(0.7f, 0.8f, 0.75f);
                foreach (var q in _questsDone)
                {
                    GUILayout.Label("✓ " + UiText.QuestTitle(q), _pdaSmall);
                }

                GUI.color = Color.white;
            }

            GUILayout.EndScrollView();
        }

        /// <summary>M21: intercepted signals with what the helmet knows about each (search area, strength, decoding).</summary>
        private void DrawPdaSignals(GameSession s)
        {
            _pdaScroll = GUILayout.BeginScrollView(_pdaScroll, GUILayout.ExpandHeight(true));
            bool any = false;
            var at = root.Player != null ? root.Player.transform.position.ToFloat3() : default;
            foreach (var sig in s.Exploration.Signals)
            {
                var status = s.GetSignalStatus(sig.Id);
                if (status == SignalStatus.NotHeard)
                {
                    continue; // nothing is shown before it is heard
                }

                any = true;
                GUILayout.BeginVertical(_pdaRow);
                GUILayout.Label(UiText.SignalTitle(sig), _pdaRowTitle);
                GUILayout.Label(UiText.SignalCategoryName(sig.Category) + " · " + UiText.SignalStatusName(status), _pdaSmall);
                var site = sig.SiteId != null ? s.Exploration.FindSite(sig.SiteId) : null;
                if (site != null && status != SignalStatus.Resolved)
                {
                    bool here = s.FindSector(site.SectorId) == root.CurrentSector;
                    if (!here)
                    {
                        GUILayout.Label(UiText.SignalOtherSector, _pdaSmall);
                    }
                    else if (sig.Category == SignalCategory.Unknown)
                    {
                        GUILayout.Label(UiText.SignalStrengthHint(s.SignalStrength(sig.Id, root.CurrentSector, at)), _pdaSmall);
                    }
                    else if (status == SignalStatus.Intercepted && sig.Category != SignalCategory.Encrypted)
                    {
                        GUILayout.Label(UiText.SignalSearchHint((s.SignalSearchCentre(sig.Id) - at).Magnitude, sig.SearchRadius), _pdaSmall);
                    }
                }

                if (sig.Category == SignalCategory.Archive && status == SignalStatus.Intercepted
                    && GUILayout.Button(UiText.SignalArchiveDone, _pdaButton, GUILayout.Width(220), GUILayout.Height(36)))
                {
                    s.MarkArchiveHeard(sig.Id);
                    GUIUtility.ExitGUI();
                }

                GUILayout.EndVertical();
            }

            if (!any)
            {
                GUILayout.Label(UiText.SignalsEmpty, _label);
            }

            GUILayout.EndScrollView();
        }

        private static bool ContainsId(IReadOnlyList<string> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == id)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
