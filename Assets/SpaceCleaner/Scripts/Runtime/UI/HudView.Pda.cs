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
        private GUIStyle _pdaBox, _pdaTab, _pdaHeader, _pdaSmall, _pdaRowTitle, _pdaButton, _pdaRow;
        private float _pdaOpenedAt = -1f;

        /// <summary>Tests and captures: what the catalogue showed in the last frame.</summary>
        public IReadOnlyList<PdaCatalogEntry> PdaCatalogShown => _catalog;

        private float _pdaDataTimer;
        private int _pdaPurchasable;
        private static readonly PdaTab[] PdaTabs = { PdaTab.Overview, PdaTab.Quests, PdaTab.Signals, PdaTab.Mail, PdaTab.Catalog, PdaTab.Equipment, PdaTab.Components, PdaTab.Research, PdaTab.Statistics };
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

            // Art V1 wave B: the content well is an inset hologram plate (chamfered, 9-sliced, glow margin inside padding)
            _pdaBox = new GUIStyle(_box) { border = UiTheme.HoloSlice, padding = new RectOffset(22, 20, 18, 16) };
            _pdaBox.normal.background = UiTheme.HoloInset;
            // tab caption only: the plate, the icon and the hit area are drawn by DrawPdaTab
            _pdaTab = UiTheme.Label(GUI.skin.label, 21, bold: true);
            _pdaTab.alignment = TextAnchor.MiddleLeft;
            _pdaTab.wordWrap = false;
            _pdaTab.clipping = TextClipping.Clip;
            _pdaTab.normal.textColor = new Color(0.8f, 0.95f, 0.98f);
            // hologram buttons (close, track, filters) and rows: same plates as the tabs, amber when selected
            _pdaButton = new GUIStyle(_button) { border = UiTheme.HoloSlice, overflow = new RectOffset(6, 6, 6, 6) };
            _pdaButton.normal.background = UiTheme.HoloTabIdle;
            _pdaButton.hover.background = UiTheme.HoloTabHot;
            _pdaButton.focused.background = UiTheme.HoloTabHot;
            _pdaButton.active.background = UiTheme.HoloTabActive;
            _pdaButton.onNormal.background = UiTheme.HoloTabActive;
            _pdaButton.onHover.background = UiTheme.HoloTabActive;
            _pdaButton.onActive.background = UiTheme.HoloTabActive;
            _pdaButton.onFocused.background = UiTheme.HoloTabActive;
            var light = new Color(0.86f, 0.97f, 1f);
            _pdaButton.normal.textColor = light;
            _pdaButton.hover.textColor = Color.white;
            _pdaButton.focused.textColor = Color.white;
            _pdaButton.active.textColor = Color.white;
            _pdaButton.onNormal.textColor = Color.white;
            _pdaButton.onHover.textColor = Color.white;
            _pdaButton.onActive.textColor = Color.white;
            _pdaButton.onFocused.textColor = Color.white;
            _pdaRow = new GUIStyle(_box) { border = UiTheme.HoloSlice, overflow = new RectOffset(6, 6, 6, 6), padding = new RectOffset(16, 12, 8, 8), margin = new RectOffset(2, 2, 6, 6) };
            _pdaRow.normal.background = UiTheme.HoloTabIdle;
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
            GUI.color = new Color(0f, 0.02f, 0.04f, 0.38f * t);
            GUI.DrawTexture(new Rect(0, 0, width, RefHeight), _white);

            // Art V1 wave B (board 13): a hologram projected from the left wrist. The plate unfolds from its lower-left
            // corner (towards the wrist) and flickers once while the projector starts; layout and input are unchanged.
            var rect = new Rect(width * 0.5f - 660f, 130f, 1320f, 820f);
            var savedMatrix = GUI.matrix;
            if (t < 1f)
            {
                float unfold = Mathf.Lerp(0.9f, 1f, Mathf.SmoothStep(0f, 1f, t));
                GUIUtility.ScaleAroundPivot(new Vector2(unfold, unfold), new Vector2(rect.x, rect.yMax));
            }

            float flicker = t < 1f ? 0.75f + 0.25f * Mathf.Abs(Mathf.Sin(t * 37f)) : 1f;
            GUI.color = new Color(1f, 1f, 1f, t * flicker);
            DrawPdaProjection(rect, width);
            UiTheme.DrawHolo(rect, UiTheme.HoloFrame, Color.white);
            UiTheme.DrawScanlines(new Rect(rect.x + 8, rect.y + 8, rect.width - 16, rect.height - 16), 0.045f);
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
            // amber accent rule under the header (board 13), fading to the right
            var rule = GUILayoutUtility.GetRect(10, 3, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(new Rect(rule.x, rule.y + 1, 220, 2), _white, ScaleMode.StretchToFill, true, 0f, UiTheme.Orange * GUI.color, 0f, 0f);
                GUI.DrawTexture(new Rect(rule.x + 220, rule.y + 1, rule.width - 220, 1), _white, ScaleMode.StretchToFill, true, 0f, new Color(UiTheme.Cyan.r, UiTheme.Cyan.g, UiTheme.Cyan.b, 0.35f) * GUI.color, 0f, 0f);
            }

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

                if (DrawPdaTab(tab, name) && root.PdaTab != tab)
                {
                    root.PdaTab = tab;
                    _pdaScroll = Vector2.zero;
                    GUIUtility.ExitGUI();
                }

                GUILayout.Space(4);
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(UiText.PdaClose, _pdaButton, GUILayout.Height(50)))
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
                case PdaTab.Equipment:
                    DrawPdaEquipment(s);
                    break;
                case PdaTab.Statistics:
                    DrawPdaStatistics(s);
                    break;
                default:
                    DrawPdaOverview(s);
                    break;
            }

            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            GUI.matrix = savedMatrix;
            GUI.color = Color.white;
        }

        /// <summary>One icon per entry of <see cref="PdaTabs"/>, same order (null-safe: a missing icon texture draws text only).</summary>
        private static readonly string[] PdaTabIcons = { "pda_overview", "pda_quests", "pda_signals", "pda_mail", "pda_catalog", "pda_equipment", "pda_components", "pda_research", "pda_statistics" };

        /// <summary>Tests: the section list and its icon list stay the same length (an IMGUI-only path no batch test draws).</summary>
        public static bool PdaTabIconsMatch => PdaTabIcons.Length == PdaTabs.Length && PdaTabs.Length == System.Enum.GetValues(typeof(PdaTab)).Length;

        /// <summary>
        /// Art V1 wave B: one section button: chamfered hologram plate (cyan idle, brighter on hover, amber when active),
        /// a line icon and the caption. Returns true when clicked. Same 50 px row as before.
        /// </summary>
        private bool DrawPdaTab(PdaTab tab, string caption)
        {
            var r = GUILayoutUtility.GetRect(250, 50, GUILayout.Height(50), GUILayout.ExpandWidth(true));
            bool active = root.PdaTab == tab;
            bool hot = r.Contains(Event.current.mousePosition);
            if (Event.current.type == EventType.Repaint)
            {
                UiTheme.DrawHolo(r, active ? UiTheme.HoloTabActive : hot ? UiTheme.HoloTabHot : UiTheme.HoloTabIdle, Color.white);
                int index = System.Array.IndexOf(PdaTabs, tab);
                var icon = index >= 0 && index < PdaTabIcons.Length ? UiTheme.UiIcon(PdaTabIcons[index]) : null;
                var tint = active ? new Color(1f, 0.82f, 0.55f) : UiTheme.Cyan;
                if (icon != null)
                {
                    GUI.DrawTexture(new Rect(r.x + 14, r.y + 11, 28, 28), icon, ScaleMode.ScaleToFit, true, 0f, tint * GUI.color, 0f, 0f);
                }

                var prev = GUI.color;
                GUI.color = prev * (active ? Color.white : new Color(0.82f, 0.95f, 0.98f));
                _pdaTab.Draw(new Rect(r.x + (icon != null ? 54 : 18), r.y, r.width - (icon != null ? 60 : 24), r.height), caption, false, false, false, false);
                GUI.color = prev;
            }

            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        /// <summary>
        /// The projection light from the wrist emitter (lower left, where the raised left glove sits) to the bottom edge
        /// of the plate. Purely decorative, drawn behind the plate.
        /// </summary>
        private const float WristOffsetFromCentre = 270f;

        private void DrawPdaProjection(Rect plate, float width)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            // The view-model hands follow the camera, so the raised left wrist sits a fixed number of reference pixels
            // left of the screen centre (measured on the 1080p capture: wrist display at x ≈ 690 of 1920) at any aspect.
            float wristX = Mathf.Max(plate.x + 200f, width * 0.5f - WristOffsetFromCentre);
            var beam = new Rect(wristX - 330f, plate.yMax - 4, 660f, RefHeight - plate.yMax + 4);
            GUI.DrawTexture(beam, UiTheme.HoloBeam, ScaleMode.StretchToFill, true, 0f, GUI.color, 0f, 0f);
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

            // owner requirement 8: category filter + archive (filter -1 = all, 0..5 = MailCategory, 6 = archive)
            GUILayout.BeginHorizontal();
            for (int f = -1; f <= 6; f++)
            {
                string label = f < 0 ? UiText.MailFilterAll : f == 6 ? UiText.MailFilterArchive : UiText.MailCategoryName((MailCategory)f);
                if (GUILayout.Toggle(_mailFilter == f, label, _pdaButton, GUILayout.Height(34)) && _mailFilter != f)
                {
                    _mailFilter = f;
                    _journalListScroll = Vector2.zero;
                    GUIUtility.ExitGUI();
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(400));
            _journalListScroll = GUILayout.BeginScrollView(_journalListScroll, GUILayout.Width(400), GUILayout.ExpandHeight(true));
            _journalEntry ??= new GUIStyle(_button) { fontSize = 19, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, padding = new RectOffset(14, 10, 4, 4) };
            int shown = 0;
            for (int i = delivered.Count - 1; i >= 0; i--)
            {
                var m = story.Database.FindMessage(delivered[i]);
                if (m == null || !MailVisible(s.Story, m))
                {
                    continue;
                }

                shown++;
                bool unread = !s.Story.Read.Contains(m.Id);
                bool waiting = m.HasChoice && !s.Story.Choices.ContainsKey(m.Id);
                bool important = MailCategories.IsImportant(m);
                GUI.color = MailTone(waiting, unread, important);
                string entry = Ellipsize((important ? UiText.MailImportantMark + " " : string.Empty) + "[" + UiText.MailCategoryName(MailCategories.Of(m)) + "] " + UiText.JournalEntry(m, unread || waiting), _journalEntry, 340f);
                if (GUILayout.Toggle(_journalSelected == m.Id, entry, _journalEntry, GUILayout.Height(44)) && _journalSelected != m.Id)
                {
                    _journalTextScroll = Vector2.zero;
                    _journalSelected = m.Id;
                    GUI.color = Color.white;
                    GUIUtility.ExitGUI();
                }
            }

            GUI.color = Color.white;
            if (shown == 0)
            {
                GUILayout.Label(UiText.MailNothingHere, _pdaSmall);
            }

            GUILayout.EndScrollView();
            var sel = story.Database.FindMessage(_journalSelected);
            if (sel != null)
            {
                s.Story.DeliveredAt.TryGetValue(sel.Id, out double at);
                GUILayout.Label(UiText.MailTime(s.Story.DeliveredAt.ContainsKey(sel.Id) ? at : (double?)null), _pdaSmall);
                bool archived = s.Story.Archived.Contains(sel.Id);
                if (GUILayout.Button(archived ? UiText.MailFromArchive : UiText.MailToArchive, _pdaButton, GUILayout.Height(36)))
                {
                    if (archived)
                    {
                        story.Unarchive(sel.Id);
                    }
                    else if (!story.Archive(sel.Id))
                    {
                        root.PostMessage(UiText.MailArchiveDenied, false, 3f);
                    }

                    GUIUtility.ExitGUI();
                }
            }

            GUILayout.EndVertical();
            GUILayout.Space(12);
            GUILayout.BeginVertical();
            DrawJournalMessage(story, s.Story, story.Database.FindMessage(_journalSelected)); // same read/answer rules as the journal
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        /// <summary>Owner requirement 3: owned equipment per shop branch (level and what the top owned level gives) + installed modules.</summary>
        private void DrawPdaEquipment(GameSession s)
        {
            _pdaScroll = GUILayout.BeginScrollView(_pdaScroll, GUILayout.ExpandHeight(true));
            bool any = false;
            _seenBranches.Clear();
            foreach (var u in s.Balance.Upgrades)
            {
                if (!_seenBranches.Add(u.Effect))
                {
                    continue;
                }

                int owned = s.OwnedLevels(u.Effect);
                if (owned <= 0)
                {
                    continue;
                }

                UpgradeDefinition top = null;
                int total = 0;
                foreach (var v in s.Balance.Upgrades)
                {
                    if (v.Effect == u.Effect)
                    {
                        total++;
                        if (s.Upgrades.IsOwned(v.Id))
                        {
                            top = v;
                        }
                    }
                }

                any = true;
                GUILayout.BeginVertical(_pdaRow);
                GUILayout.BeginHorizontal();
                GUILayout.Label(UiText.BranchName(u.Effect), _pdaRowTitle);
                GUILayout.FlexibleSpace();
                GUILayout.Label(UiText.PdaLevel(owned, total), _pdaSmall, GUILayout.Width(110));
                GUILayout.EndHorizontal();
                if (top != null)
                {
                    GUILayout.Label(top.DisplayName + " — " + UiText.UpgradeEffect(top, s.Balance, string.Empty), _pdaSmall);
                }

                GUILayout.EndVertical();
            }

            foreach (var m in s.ModuleCatalog.Modules)
            {
                if (s.IsModuleInstalled(m.Id))
                {
                    any = true;
                    GUILayout.BeginVertical(_pdaRow);
                    GUILayout.Label(UiText.ModuleName(m.Kind), _pdaRowTitle);
                    GUILayout.Label(UiText.ModuleEffect(m), _pdaSmall);
                    GUILayout.EndVertical();
                }
            }

            if (!any)
            {
                GUILayout.Label(UiText.PdaEquipmentEmpty, _label);
            }

            GUILayout.EndScrollView();
        }

        private readonly HashSet<UpgradeEffectKind> _seenBranches = new HashSet<UpgradeEffectKind>();
        private readonly List<QuestDefinition> _statQuests = new List<QuestDefinition>();

        /// <summary>Owner requirement 3: the run in numbers (all read from the authoritative session).</summary>
        private void DrawPdaStatistics(GameSession s)
        {
            _pdaScroll = GUILayout.BeginScrollView(_pdaScroll, GUILayout.ExpandHeight(true));
            s.QuestsWithStatus(QuestStatus.Completed, _statQuests);
            int signals = 0, sites = 0, research = 0;
            foreach (var sig in s.Exploration.Signals)
            {
                signals += s.GetSignalStatus(sig.Id) != SignalStatus.NotHeard ? 1 : 0;
            }

            foreach (var site in s.Exploration.Sites)
            {
                sites += s.IsSiteFound(site.Id) ? 1 : 0;
            }

            foreach (var t in s.Research.Techs)
            {
                research += s.IsTechResearched(t) ? 1 : 0;
            }

            StatRow(UiText.StatPlayTime, UiText.StatTime(s.PlayTimeSeconds));
            StatRow(UiText.StatRecycled, UiText.Units(s.Ledger.RecycledUnits));
            StatRow(UiText.StatCleaned, (s.CleanedFraction * 100.0).ToString("0.0") + " %");
            StatRow(UiText.StatDrones, UiText.Units(s.DroneDeliveredUnits));
            StatRow(UiText.StatQuests, _statQuests.Count.ToString());
            StatRow(UiText.StatResearch, research + " / " + s.Research.Techs.Count);
            StatRow(UiText.StatSignals, signals + " / " + s.Exploration.Signals.Count);
            StatRow(UiText.StatSites, sites + " / " + s.Exploration.Sites.Count);
            StatRow(UiText.StatSecrets, s.Story.SecretsFound.Count.ToString());
            StatRow(UiText.StatRareMade, s.RareComponentsExtracted.ToString());
            StatRow(UiText.StatDeaths, s.Deaths.ToString());
            GUILayout.EndScrollView();
        }

        private void StatRow(string name, string value)
        {
            GUILayout.BeginHorizontal(_pdaRow);
            GUILayout.Label(name, _pdaRowTitle);
            GUILayout.FlexibleSpace();
            GUILayout.Label(value, _labelBold, GUILayout.Width(260));
            GUILayout.EndHorizontal();
        }

        private int _mailFilter = -1;
        private int _compFilter, _compSort;
        private readonly List<int> _compOrder = new List<int>();
        private readonly List<ComponentUse> _compUses = new List<ComponentUse>();

        /// <summary>Owner requirement 9: 0 = by name, 1 = by count (most first), 2 = by rarity (rarest first); ties by name.</summary>
        public static int ComponentOrder(int sort, string nameA, long countA, int rarityA, string nameB, long countB, int rarityB)
        {
            int c = sort == 1 ? countB.CompareTo(countA) : sort == 2 ? rarityB.CompareTo(rarityA) : 0;
            return c != 0 ? c : string.CompareOrdinal(nameA, nameB);
        }

        /// <summary>Owner requirement 8: which messages the current mailbox filter shows (archived ones only under "Archive").</summary>
        private bool MailVisible(StoryState state, StoryMessage m) => MailFilterAccepts(_mailFilter, state.Archived.Contains(m.Id), MailCategories.Of(m));

        public static bool MailFilterAccepts(int filter, bool archived, MailCategory category)
            => filter == 6 ? archived : !archived && (filter < 0 || (int)category == filter);

        /// <summary>Waiting for an answer: amber; important unread: orange; unread: white; read: grey.</summary>
        public static Color MailTone(bool waiting, bool unread, bool important)
            => waiting ? new Color(1f, 0.8f, 0.3f) : unread && important ? HudPalette.SafetyOrange : unread ? Color.white : important ? new Color(0.85f, 0.72f, 0.6f) : new Color(0.7f, 0.7f, 0.7f);

        private void DrawPdaCatalog(GameSession s)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(UiText.PdaCatalogNote, _pdaSmall);
            GUILayout.FlexibleSpace();
            foreach (var f in CatalogFilters)
            {
                string label = f == CatalogFilter.All ? UiText.PdaFilterAll : f == CatalogFilter.Available ? UiText.PdaFilterAvailable : UiText.PdaFilterTracked;
                if (GUILayout.Toggle(_catalogFilter == f, label, _pdaButton, GUILayout.Height(38), GUILayout.Width(205)) && _catalogFilter != f)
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
            GUILayout.BeginHorizontal(_pdaRow);
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            GUILayout.Label(e.IsModule ? UiText.ModuleName(e.ModuleKind) : e.Name, _pdaRowTitle);
            GUILayout.Label(UiText.PdaLevel(e.Level, e.Levels), _pdaSmall, GUILayout.Width(90));
            GUILayout.EndHorizontal();
            if (!compact)
            {
                string effect = UiText.CatalogEffect(e, s); // owner requirement 3: description / effect of the purchase
                if (!string.IsNullOrEmpty(effect))
                {
                    GUILayout.Label(effect, _pdaSmall);
                }
            }

            bool owned = e.Status == PdaItemStatus.Owned || e.Status == PdaItemStatus.MaxLevel;
            GUI.color = e.Status == PdaItemStatus.Available ? UiTheme.Cyan
                : owned ? UiTheme.Green
                : e.Status == PdaItemStatus.NotEnoughCredits ? UiTheme.Yellow
                : new Color(0.7f, 0.74f, 0.78f);
            GUILayout.Label(UiText.PdaStatus(e), _pdaSmall);
            GUI.color = Color.white;
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            GUILayout.Label(UiText.PdaCost(e.Cost), _labelBold, GUILayout.Width(170));
            if (!owned)
            {
                if (GUILayout.Button(e.Favorite ? UiText.PdaUntrack : UiText.PdaTrack, _pdaButton, GUILayout.Width(compact ? 200 : 230), GUILayout.Height(40)))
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
            // owner requirement 9: filter (all / still needed / spare) and sort (name / count / rarity); data = the live session
            GUILayout.BeginHorizontal();
            for (int f = 0; f < 3; f++)
            {
                if (GUILayout.Toggle(_compFilter == f, UiText.ComponentFilterName(f), _pdaButton, GUILayout.Height(34), GUILayout.Width(140)) && _compFilter != f)
                {
                    _compFilter = f;
                    GUIUtility.ExitGUI();
                }
            }

            GUILayout.FlexibleSpace();
            for (int o = 0; o < 3; o++)
            {
                if (GUILayout.Toggle(_compSort == o, UiText.ComponentSortName(o), _pdaButton, GUILayout.Height(34), GUILayout.Width(168)) && _compSort != o)
                {
                    _compSort = o;
                    GUIUtility.ExitGUI();
                }
            }

            GUILayout.EndHorizontal();
            _compOrder.Clear();
            for (int i = 0; i < comps.Count; i++)
            {
                if (s.GetComponentCount(i) > 0)
                {
                    _compOrder.Add(i); // undiscovered caches are not revealed: only what the player holds
                }
            }

            _compOrder.Sort((a, b) => ComponentOrder(_compSort, comps[a].DisplayName, s.GetComponentCount(a), (int)comps[a].Rarity,
                comps[b].DisplayName, s.GetComponentCount(b), (int)comps[b].Rarity));
            _pdaScroll = GUILayout.BeginScrollView(_pdaScroll, GUILayout.ExpandHeight(true));
            foreach (int i in _compOrder)
            {
                long count = s.GetComponentCount(i);
                s.ComponentUses(comps[i].Id, _compUses);
                if ((_compFilter == 1 && _compUses.Count == 0) || (_compFilter == 2 && _compUses.Count > 0))
                {
                    continue;
                }

                any = true;
                _needs.Clear();
                foreach (var u in _compUses)
                {
                    _needs.Append(_needs.Length > 0 ? ", " : string.Empty).Append(u.Kind == ComponentUseKind.SiteRepair ? UiText.ComponentRepairPrefix + " " : string.Empty)
                        .Append(u.Name).Append(' ').Append(UiText.HaveNeed(count, u.Needed));
                }

                GUILayout.BeginVertical(_pdaRow);
                GUILayout.BeginHorizontal();
                GUI.color = comps[i].Rarity == ComponentRarity.Common ? Color.white : UiTheme.Yellow;
                GUILayout.Label(comps[i].DisplayName, _pdaRowTitle);
                GUI.color = Color.white;
                GUILayout.Label(UiText.RarityName(comps[i].Rarity), _pdaSmall, GUILayout.Width(150));
                GUILayout.FlexibleSpace();
                GUILayout.Label("× " + UiText.Number(count), _labelBold, GUILayout.Width(120));
                GUILayout.EndHorizontal();
                string about = UiText.ComponentAbout(comps[i].Id);
                if (!string.IsNullOrEmpty(about))
                {
                    GUILayout.Label(about, _pdaSmall);
                }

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
                GUILayout.BeginVertical(_pdaRow);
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
