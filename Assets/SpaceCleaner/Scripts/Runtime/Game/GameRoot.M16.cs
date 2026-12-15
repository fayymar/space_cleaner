using System.Collections.Generic;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M16 PDA sections. Quests, signals and finds come with M21–M23 (no empty promises before).</summary>
    public enum PdaTab
    {
        Overview = 0,
        Mail = 1,
        Catalog = 2,
        Components = 3,
        Research = 4,
    }

    /// <summary>
    /// M16 Personal Data Assistant, game flow: Q (or the HUD's PDA key) raises the wrist computer. While it is open
    /// the WORLD runs at <see cref="SpaceCleanerConfig.PdaTimeScale"/> (default 0.2 — five times slower): oxygen, research,
    /// industry, drones and physics all follow the one scaled clock, the PDA itself animates in real time. It blocks
    /// tools and the camera like any modal screen and restores the previous mode on close. Pause, death, travel,
    /// the ending and the title screen close it, so a wrong time scale is never left behind.
    /// The PDA reads the authoritative systems and NEVER buys: purchases stay at the ship's shop.
    /// </summary>
    public sealed partial class GameRoot
    {
        public bool PdaOpen { get; private set; }

        public PdaTab PdaTab { get; set; }

        /// <summary>Clamped world time scale while the PDA is open.</summary>
        public float PdaTimeScale => Mathf.Clamp(config != null ? config.PdaTimeScale : 0.2f, 0.05f, 1f);

        private readonly List<string> _favReady = new List<string>();
        private readonly HashSet<string> _favAnnounced = new HashSet<string>();
        private float _favTimer;

        public void SetPdaOpen(bool open, PdaTab? tab = null)
        {
            bool was = PdaOpen;
            PdaOpen = open && Session != null && !IsPaused && !TitleOpen && !EndingOpen && !_traveling;
            if (PdaOpen)
            {
                if (tab.HasValue)
                {
                    PdaTab = tab.Value;
                }

                ShopOpen = false;
                InventoryOpen = false;
                NavigationOpen = false;
                MapOpen = false;
                ResearchOpen = false;
                EquipmentOpen = false;
                CloseJournalQuietly();
            }

            if (PdaOpen != was)
            {
                Play(SfxKind.Click);
            }

            ApplyTimeScale();
            UpdateInputMode();
        }

        /// <summary>Closes the PDA without a sound (death, travel, pause): the time scale is restored at once.</summary>
        private void ClosePdaQuietly()
        {
            if (PdaOpen)
            {
                PdaOpen = false;
                ApplyTimeScale();
                UpdateInputMode();
            }
        }

        /// <summary>
        /// Tracked (favourite) catalogue items: one message when one becomes purchasable, not every tick. Checked four
        /// times a second on the real clock; an item announced once is announced again only after it stopped being
        /// purchasable (spent credits) and became purchasable again.
        /// </summary>
        private void TickPdaFavorites()
        {
            _favTimer -= Time.unscaledDeltaTime;
            if (Session == null || _favTimer > 0f)
            {
                return;
            }

            _favTimer = 0.25f;
            Session.PurchasableFavorites(_favReady);
            _favAnnounced.RemoveWhere(id => !_favReady.Contains(id));
            int fresh = 0;
            string first = null;
            foreach (string id in _favReady)
            {
                if (_favAnnounced.Add(id))
                {
                    fresh++;
                    first ??= id;
                }
            }

            if (fresh > 0)
            {
                var def = Session.Balance.FindUpgrade(first);
                PostMessage(UiText.PdaFavoriteAvailable(def != null ? def.DisplayName : first, fresh - 1), true, 6f);
            }
        }

        /// <summary>Called when a session starts: the announced set follows the save, not the previous run.</summary>
        private void ResetPdaState()
        {
            ClosePdaQuietly();
            _favAnnounced.Clear();
            if (Session != null)
            {
                Session.PurchasableFavorites(_favReady);
                foreach (string id in _favReady)
                {
                    _favAnnounced.Add(id); // already purchasable on load: no message burst
                }
            }
        }
    }
}
