using System.Collections.Generic;
using System.Text;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M16 PDA screen: a holographic panel projected from the left wrist (dark translucent glass, cyan lines, orange
    /// accents). Sections: overview, mail (the same story messages as the journal: no copies, answers recorded once),
    /// catalogue (view + tracking; the shop's own rule decides every status), components and research (read only).
    /// Oxygen stays visible in the header and turns red when critical; the alarm keeps sounding on the slowed clock.
    /// </summary>
    public sealed partial class HudView
    {
        private enum CatalogFilter { All, Available, Tracked }

        private readonly List<PdaCatalogEntry> _catalog = new List<PdaCatalogEntry>();
        private CatalogFilter _catalogFilter;
        private Vector2 _pdaScroll;
        private GUIStyle _pdaBox, _pdaTab, _pdaHeader, _pdaSmall, _pdaRowTitle;
        private float _pdaOpenedAt = -1f;

        /// <summary>Tests and captures: what the catalogue showed in the last frame.</summary>
        public IReadOnlyList<PdaCatalogEntry> PdaCatalogShown => _catalog;

        private float _pdaDataTimer;
        private int _pdaPurchasable;
        private static readonly PdaTab[] PdaTabs = { PdaTab.Overview, PdaTab.Quests, PdaTab.Signals, PdaTab.Mail, PdaTab.Catalog, PdaTab.Components, PdaTab.Research };
        private static readonly CatalogFilter[] CatalogFilters = { CatalogFilter.All, CatalogFilter.Available, CatalogFilter.Tracked };

        /// <summary>
        /// M15.2: the catalogue model is rebuilt here, in Update, four times a second (and at once after a change), never inside
        /// OnGUI: IMGUI calls OnGUI several times a frame (Layout, Repaint, input), and a list that changes between Layout
        /// and Repaint also breaks GUILayout.
        /// </summary>
        private void TickPdaData()
        {
            if (root == null || root.Session == null || !root.PdaOpen)
            {
                _pdaDataTimer = 0f; // the next opening builds at once
                return;
            }

            _pdaDataTimer -= Time.unscaledDeltaTime;
            if (_pdaDataTimer <= 0f)
            {
                _pdaDataTimer = 0.25f;
                root.Session.BuildPdaCatalog(_catalog);
                _pdaPurchasable = root.Session.CountPurchasableUpgrades();
                RefreshQuestLists(root.Session); // M21
            }
        }

        /// <summary>The data changed (a bookmark): rebuild on the next Update instead of waiting for the timer.</summary>
        private void InvalidatePdaData() => _pdaDataTimer = 0f;

        private void EnsurePdaStyles()
        {
            if (_pdaBox != null)
            {
                return;
            }

            _pdaBox = new GUIStyle(_box);
            _pdaBox.normal.background = UiTheme.HoloPanel;
            _pdaTab = new GUIStyle(_button) { alignment = TextAnchor.MiddleLeft, fontSize = 21, padding = new RectOffset(18, 10, 4, 4) };
            _pdaTab.normal.background = UiTheme.HoloTab;
            _pdaTab.hover.background = UiTheme.HoloTabHover;
            _pdaTab.onNormal.background = UiTheme.ButtonActive;
            _pdaTab.onHover.background = UiTheme.ButtonActive;
            _pdaTab.onActive.background = UiTheme.ButtonActive;
            _pdaTab.normal.textColor = new Color(0.8f, 0.95f, 0.98f);
            _pdaHeader = UiTheme.Label(GUI.skin.label, 26, bold: true);
            _pdaHeader.normal.textColor = UiTheme.Cyan;
            _pdaHeader.wordWrap = false;
            _pdaSmall = UiTheme.Label(GUI.skin.label, 18);
            _pdaSmall.normal.textColor = new Color(0.75f, 0.85f, 0.9f);
            _pdaRowTitle = UiTheme.Label(GUI.skin.label, 21, bold: true);
            _pdaRowTitle.wordWrap = false;
        }

        private void DrawPda(GameSession s, float width)
        {
            EnsurePdaStyles();
            if (_pdaOpenedAt < 0f)
            {
                _pdaOpenedAt = Time.unscaledTime;
            }

            // projector fade-in on the real clock (the world below runs slowed)
            float t = GameSettings.HudAnimations ? Mathf.Clamp01((Time.unscaledTime - _pdaOpenedAt) / 0.18f) : 1f;
            GUI.color = new Color(0f, 0.02f, 0.04f, 0.45f * t);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);
            GUI.color = new Color(1f, 1f, 1f, t);

            var rect = new Rect(width * 0.5f - 660f, 130f + (1f - t) * 30f, 1320f, 820f);
            GUI.Box(rect, GUIContent.none, _pdaBox);
            GUILayout.BeginArea(new Rect(rect.x + 28, rect.y + 18, rect.width - 56, rect.height - 36));

            // header: title, slowed time, oxygen (always visible, red when critical)
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.PdaTitle, _pdaHeader);
            GUILayout.FlexibleSpace();
            GUI.color = new Color(UiTheme.Cyan.r, UiTheme.Cyan.g, UiTheme.Cyan.b, 0.8f * t);
            GUILayout.Label(UiText.PdaTimeSlowed(root.PdaTimeScale), _pdaSmall, GUILayout.Width(150));
            var o2 = s.Oxygen.Status;
            bool critical = o2 == OxygenStatus.Critical || o2 == OxygenStatus.Depleted;
            GUI.color = critical ? (Blink() ? UiTheme.Red : Color.white) : o2 == OxygenStatus.Warning ? UiTheme.Yellow : new Color(1f, 1f, 1f, t);
            GUILayout.Label(UiText.PdaOxygen(s.Oxygen.Current), critical ? _labelBold : _label, GUILayout.Width(150));
            GUI.color = new Color(1f, 1f, 1f, t);
            GUILayout.EndHorizontal();
            if (critical)
            {
                GUI.color = UiTheme.Red;
                GUILayout.Label(UiText.HudReturnToCapsule, _labelBold);
                GUI.color = Color.white;
            }

            GUILayout.Space(8);
            GUILayout.BeginHorizontal();

            // sections
            GUILayout.BeginVertical(GUILayout.Width(250));
            foreach (PdaTab tab in PdaTabs)
            {
                string name = UiText.PdaTabName(tab);
                if (tab == PdaTab.Mail && root.Story != null && root.Story.UnreadCount > 0)
                {
                    name += "  (" + root.Story.UnreadCount + ")";
                }

                if (GUILayout.Toggle(root.PdaTab == tab, name, _pdaTab, GUILayout.Height(50)) && root.PdaTab != tab)
                {
                    root.PdaTab = tab;
                    _pdaScroll = Vector2.zero;
                    GUIUtility.ExitGUI();
                }
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(UiText.PdaClose, _button, GUILayout.Height(50)))
            {
                root.SetPdaOpen(false);
            }

            GUILayout.EndVertical();
            GUILayout.Space(18);

            GUILayout.BeginVertical(_pdaBox, GUILayout.ExpandHeight(true));
            switch (root.PdaTab)
            {
                case PdaTab.Mail:
                    DrawPdaMail(s);
                    break;
                case PdaTab.Catalog:
                    DrawPdaCatalog(s);
                    break;
                case PdaTab.Components:
                    DrawPdaComponents(s);
                    break;
                case PdaTab.Research:
                    DrawPdaResearch(s);
                    break;
                case PdaTab.Quests:
                    DrawPdaQuests(s);
                    break;
                case PdaTab.Signals:
                    DrawPdaSignals(s);
                    break;
                default:
                    DrawPdaOverview(s);
                    break;
            }

            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            GUI.color = Color.white;
        }

        private void DrawPdaOverview(GameSession s)
        {
            GUILayout.Label(UiText.PdaCredits(s.Wallet.Credits), _labelBig);
            GUILayout.Label(UiText.PdaFuel(s.Wallet.Fuel, s.Balance.FuelReturnTarget), _label);
            GUILayout.Label(UiText.PdaOrbit(s.CleanedFraction), _label);
            GUILayout.Space(10);
            var story = root.Story;
            GUI.color = story != null && (story.UnreadCount > 0 || story.PendingChoice != null) ? UiTheme.Yellow : Color.white;
            GUILayout.Label(UiText.PdaUnread(story != null ? story.UnreadCount : 0, story != null && story.PendingChoice != null), _label);
            GUI.color = Color.white;
            GUILayout.Label(UiText.PdaResearchLine(s.ActiveResearch.Count, s.LabSlots), _label);
            GUI.color = UiTheme.Cyan;
            GUILayout.Label(UiText.PdaPurchasable(_pdaPurchasable), _label);
            GUI.color = Color.white;
            GUILayout.Space(14);
            GUILayout.Label(UiText.PdaTrackedHeader, _pdaRowTitle);
            bool any = false;
            foreach (var e in _catalog)
            {
                if (e.Favorite)
                {
                    any = true;
                    DrawCatalogRow(s, e, compact: true);
                }
            }

            if (!any)
            {
                GUILayout.Label(UiText.PdaNoTracked, _pdaSmall);
            }
        }

        private void DrawPdaMail(GameSession s)
        {
            var story = root.Story;
            if (story == null || s.Story.Delivered.Count == 0)
            {
                GUILayout.Label(UiText.JournalEmpty, _label);
                return;
            }

            var delivered = s.Story.Delivered;
            if (_journalSelected == null || !s.Story.IsDelivered(_journalSelected))
            {
                var pending = story.PendingChoice;
                _journalSelected = pending != null ? pending.Id : delivered[delivered.Count - 1];
            }

            GUILayout.BeginHorizontal();
            _journalListScroll = GUILayout.BeginScrollView(_journalListScroll, GUILayout.Width(400), GUILayout.ExpandHeight(true));
            _journalEntry ??= new GUIStyle(_button) { fontSize = 19, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, padding = new RectOffset(14, 10, 4, 4) };
            for (int i = delivered.Count - 1; i >= 0; i--)
            {
                var m = story.Database.FindMessage(delivered[i]);
                if (m == null)
                {
                    continue;
                }

                bool unread = !s.Story.Read.Contains(m.Id);
                bool waiting = m.HasChoice && !s.Story.Choices.ContainsKey(m.Id);
                GUI.color = waiting ? new Color(1f, 0.8f, 0.3f) : unread ? Color.white : new Color(0.7f, 0.7f, 0.7f);
                string entry = Ellipsize(UiText.JournalEntry(m, unread || waiting), _journalEntry, 340f);
                if (GUILayout.Toggle(_journalSelected == m.Id, entry, _journalEntry, GUILayout.Height(44)) && _journalSelected != m.Id)
                {
                    _journalTextScroll = Vector2.zero;
                    _journalSelected = m.Id;
                    GUI.color = Color.white;
                    GUIUtility.ExitGUI();
                }
            }

            GUI.color = Color.white;
            GUILayout.EndScrollView();
            GUILayout.Space(12);
            GUILayout.BeginVertical();
            DrawJournalMessage(story, s.Story, story.Database.FindMessage(_journalSelected)); // same read/answer rules as the journal
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        private void DrawPdaCatalog(GameSession s)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.PdaCatalogNote, _pdaSmall);
            GUILayout.FlexibleSpace();
            foreach (var f in CatalogFilters)
            {
                string label = f == CatalogFilter.All ? UiText.PdaFilterAll : f == CatalogFilter.Available ? UiText.PdaFilterAvailable : UiText.PdaFilterTracked;
                if (GUILayout.Toggle(_catalogFilter == f, label, _button, GUILayout.Height(38), GUILayout.Width(205)) && _catalogFilter != f)
                {
                    _catalogFilter = f;
                    _pdaScroll = Vector2.zero;
                    GUIUtility.ExitGUI();
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            _pdaScroll = GUILayout.BeginScrollView(_pdaScroll, GUILayout.ExpandHeight(true));
            foreach (var e in _catalog)
            {
                if ((_catalogFilter == CatalogFilter.Available && e.Status != PdaItemStatus.Available)
                    || (_catalogFilter == CatalogFilter.Tracked && !e.Favorite))
                {
                    continue;
                }

                DrawCatalogRow(s, e, compact: false);
            }

            GUILayout.EndScrollView();
        }

        private void DrawCatalogRow(GameSession s, PdaCatalogEntry e, bool compact)
        {
            GUILayout.BeginHorizontal(_box);
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            GUILayout.Label(e.IsModule ? UiText.ModuleName(e.ModuleKind) : e.Name, _pdaRowTitle);
            GUILayout.Label(UiText.PdaLevel(e.Level, e.Levels), _pdaSmall, GUILayout.Width(90));
            GUILayout.EndHorizontal();
            GUI.color = e.Status == PdaItemStatus.Available ? UiTheme.Cyan
                : e.Status == PdaItemStatus.Owned ? UiTheme.Green
                : e.Status == PdaItemStatus.NotEnoughCredits ? UiTheme.Yellow
                : new Color(0.7f, 0.74f, 0.78f);
            GUILayout.Label(UiText.PdaStatus(e), _pdaSmall);
            GUI.color = Color.white;
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            GUILayout.Label(UiText.PdaCost(e.Cost), _labelBold, GUILayout.Width(170));
            if (e.Status != PdaItemStatus.Owned)
            {
                if (GUILayout.Button(e.Favorite ? UiText.PdaUntrack : UiText.PdaTrack, _button, GUILayout.Width(compact ? 200 : 230), GUILayout.Height(40)))
                {
                    s.SetPdaFavorite(e.Id, !e.Favorite); // bookmarks only: nothing is bought here
                    InvalidatePdaData();
                    GUIUtility.ExitGUI();
                }
            }
            else
            {
                GUILayout.Space(compact ? 200 : 230);
            }

            GUILayout.EndHorizontal();
        }

        private readonly StringBuilder _needs = new StringBuilder();

        private void DrawPdaComponents(GameSession s)
        {
            var comps = s.Research.Components;
            bool any = false;
            _pdaScroll = GUILayout.BeginScrollView(_pdaScroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < comps.Count; i++)
            {
                long count = s.GetComponentCount(i);
                if (count <= 0)
                {
                    continue; // undiscovered caches are not revealed: only what the player holds
                }

                any = true;
                _needs.Clear();
                foreach (var tech in s.Research.Techs)
                {
                    if (s.IsTechResearched(tech) || IsRunning(s, tech.Id))
                    {
                        continue;
                    }

                    foreach (var c in tech.Components)
                    {
                        if (c.ComponentId == comps[i].Id)
                        {
                            _needs.Append(_needs.Length > 0 ? ", " : string.Empty).Append(tech.DisplayName).Append(" ×").Append(c.Count);
                        }
                    }
                }

                GUILayout.BeginVertical(_box);
                GUILayout.BeginHorizontal();
                GUI.color = comps[i].Rarity == ComponentRarity.Common ? Color.white : UiTheme.Yellow;
                GUILayout.Label(comps[i].DisplayName, _pdaRowTitle);
                GUI.color = Color.white;
                GUILayout.FlexibleSpace();
                GUILayout.Label("× " + UiText.Number(count), _labelBold, GUILayout.Width(120));
                GUILayout.EndHorizontal();
                GUILayout.Label(_needs.Length > 0 ? UiText.PdaComponentNeeded + " " + _needs : UiText.PdaComponentSpare, _pdaSmall);
                GUILayout.EndVertical();
            }

            if (!any)
            {
                GUILayout.Label(UiText.PdaComponentsEmpty, _label);
            }

            GUILayout.EndScrollView();
        }

        private static bool IsRunning(GameSession s, string techId)
        {
            foreach (var j in s.ActiveResearch)
            {
                if (j.TechId == techId)
                {
                    return true;
                }
            }

            return false;
        }

        private void DrawPdaResearch(GameSession s)
        {
            GUILayout.Label(UiText.PdaResearchNote, _pdaSmall);
            GUILayout.Label(UiText.PdaResearchLine(s.ActiveResearch.Count, s.LabSlots), _label);
            GUILayout.Space(8);
            if (s.ActiveResearch.Count == 0)
            {
                GUILayout.Label(UiText.PdaResearchIdle, _label);
            }

            foreach (var job in s.ActiveResearch)
            {
                var tech = s.Research.FindTech(job.TechId);
                GUILayout.BeginVertical(_box);
                GUILayout.Label(tech != null ? tech.DisplayName : job.TechId, _pdaRowTitle);
                var bar = GUILayoutUtility.GetRect(10, 26, GUILayout.ExpandWidth(true));
                if (Event.current.type == EventType.Repaint)
                {
                    UiTheme.Bar(bar, (float)job.Progress, UiTheme.Cyan);
                }

                GUILayout.Label(UiText.PdaSecondsLeft(job.Remaining), _pdaSmall);
                GUILayout.EndVertical();
            }

            int done = 0, total = 0;
            foreach (var t in s.Research.Techs)
            {
                if (t.NeedsResearch)
                {
                    total++;
                    if (s.IsTechResearched(t))
                    {
                        done++;
                    }
                }
            }

            GUILayout.Space(10);
            GUILayout.Label(UiText.PdaResearchDone(done, total), _label);
        }
    }
}
