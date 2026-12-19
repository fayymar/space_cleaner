using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M18: installing a processing module at the ship's equipment terminal (feedback and an autosave).</summary>
    public sealed partial class GameRoot
    {
        public ModuleOutcome TryInstallModule(string id)
        {
            if (Session == null)
            {
                return ModuleOutcome.Unknown;
            }

            var outcome = Session.TryInstallModule(id);
            var m = Session.ModuleCatalog.Find(id);
            if (outcome == ModuleOutcome.Installed && m != null)
            {
                Play(SfxKind.Purchase);
                PostMessage(UiText.ModuleInstalled(m.Kind), true, 5f);
                SaveNow();
            }
            else
            {
                Play(SfxKind.Denied);
            }

            return outcome;
        }

        /// <summary>M19: the capsule's launch lever clunks (bolts, then the servo of the hatch takes over).</summary>
        public void PlayLever() => Play(SfxKind.LeverPull);

        private float _questTimer;
        private ExplorationSiteView _siteView;

        public ExplorationSiteView SiteView => _siteView;

        /// <summary>M21: the helmet intercepts a signal: a sound, a notice and a PDA entry (the search can wait).</summary>
        private void OnSignalChanged(SignalDefinition sig, SignalStatus status)
        {
            if (status == SignalStatus.Intercepted || (status == SignalStatus.Located && sig.Category == SignalCategory.Corporate))
            {
                PostMessage(UiText.SignalInterceptedNote(sig), true, 7f);
                Play(SfxKind.Radio);
            }
            else if (status == SignalStatus.Located && sig.Category == SignalCategory.Encrypted)
            {
                PostMessage(UiText.SignalDecodedNote(sig), true, 6f);
            }
        }

        private void OnSiteFound(SiteDefinition site)
        {
            PostMessage(UiText.SiteFoundNote(site), true, 7f);
            Play(SfxKind.ComponentFound);
            SaveNow();
        }

        /// <summary>M22: feedback for a repair or a find (the session already decided).</summary>
        public void OnSiteInteraction(SiteOutcome outcome, string findId, SiteSystems system)
        {
            if (outcome == SiteOutcome.Ok)
            {
                Play(findId != null ? SfxKind.BlackBox : SfxKind.HatchLock);
                PostMessage(findId != null ? UiText.SiteFindTaken(findId, Session) : UiText.SiteSystemRestored(system), true, 5f);
                SaveNow();
            }
            else
            {
                Play(SfxKind.Denied);
            }
        }
        private GameSession _questSession;

        /// <summary>M21: VEGA announces offers and results (one message per change; quiet for closed ones).</summary>
        private void OnQuestChanged(QuestDefinition q, QuestStatus status)
        {
            switch (status)
            {
                case QuestStatus.Available when q.Category != QuestCategory.Story:
                    PostMessage(UiText.QuestOfferedNote(q), true, 6f);
                    Play(SfxKind.Radio);
                    break;
                case QuestStatus.Active when q.Category == QuestCategory.Story:
                    PostMessage(UiText.QuestStartedNote(q), true, 6f);
                    Play(SfxKind.Radio);
                    break;
                case QuestStatus.Completed:
                    PostMessage(UiText.QuestCompletedNote(q), true, 7f);
                    Play(SfxKind.ResearchDone);
                    break;
            }
        }

        /// <summary>M17: the helmet hears the world through air only in pressurised rooms. M21: quests advance 4× a second.</summary>
        private void TickM17M21()
        {
            if (sfx != null)
            {
                sfx.InAir = PlayerInOxygenZone;
                sfx.SetAmbience(PlayerInOxygenZone && !IsPaused, IsTraveling && !IsPaused);
                var o2 = Session != null ? Session.Oxygen.Status : OxygenStatus.Normal;
                sfx.Strain = o2 == OxygenStatus.Critical || o2 == OxygenStatus.Depleted ? 1f : o2 == OxygenStatus.Warning ? 0.5f : 0f;
            }

            if (!ReferenceEquals(_questSession, Session))
            {
                if (_questSession != null)
                {
                    _questSession.QuestChanged -= OnQuestChanged;
                    _questSession.SignalChanged -= OnSignalChanged;
                    _questSession.SiteFound -= OnSiteFound;
                }

                _questSession = Session;
                if (_questSession != null)
                {
                    _questSession.QuestChanged += OnQuestChanged;
                    _questSession.SignalChanged += OnSignalChanged;
                    _questSession.SiteFound += OnSiteFound;
                }
            }

            if (_siteView == null)
            {
                _siteView = ExplorationSiteView.Create(this);
            }

            _questTimer -= Time.unscaledDeltaTime;
            if (Session != null && _questTimer <= 0f)
            {
                _questTimer = 0.25f;
                Session.TickQuests();
                Session.TickSignals();
                if (Player != null && !_traveling)
                {
                    Session.ReportExplorerPosition(CurrentSector, Player.transform.position.ToFloat3());
                }
            }
        }
    }
}

