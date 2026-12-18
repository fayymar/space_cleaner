using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// M12 part of the composition root: the strategic table (destination), the lab (research, technology tree),
    /// research components (containers, salvage), the suit scanner. Rules stay in <see cref="GameSession"/>.
    /// </summary>
    public sealed partial class GameRoot
    {
        private ScannerController _scanner;
        private ComponentField _components;
        private ShipFacilities _facilities;

        public ScannerController Scanner => _scanner;
        public ComponentField Components => _components;
        public ShipFacilities Facilities => _facilities;

        /// <summary>M12: the strategic map of the holo table is open.</summary>
        public bool MapOpen { get; private set; }

        /// <summary>M12: the technology tree of the lab terminal is open.</summary>
        public bool ResearchOpen { get; private set; }

        /// <summary>Any full-screen panel that takes the controls (the HUD hides, the scanner sleeps).</summary>
        public bool IsModalOpen => PdaOpen || ShopOpen || NavigationOpen || JournalOpen || EndingOpen || MapOpen || ResearchOpen || InventoryOpen || DebugOpen || IntroOpen;

        public void PlaySound(SfxKind kind, float extraVolume)
        {
            if (sfx != null)
            {
                sfx.Play(kind, extraVolume);
            }
        }

        private void EnsureM12Helpers()
        {
            if (_scanner == null)
            {
                _scanner = new GameObject("Scanner").AddComponent<ScannerController>();
                _scanner.transform.SetParent(transform, false);
            }

            _scanner.Bind(this);
            if (_components == null)
            {
                _components = new GameObject("ComponentField").AddComponent<ComponentField>();
                _components.transform.SetParent(transform, false);
            }

            _components.Bind(this);
            _facilities = ShipFacilities.Install(this, motherShip);
        }

        // ---------------------------------------------------------------- strategic table

        public void SetMapOpen(bool open)
        {
            bool was = MapOpen;
            MapOpen = open && !IsPaused && Session != null && !TitleOpen;
            if (MapOpen)
            {
                ShopOpen = false;
                NavigationOpen = false;
                InventoryOpen = false;
                ResearchOpen = false;
                CloseJournalQuietly();
            }

            if (MapOpen != was)
            {
                Play(SfxKind.Click);
            }

            UpdateInputMode();
        }

        /// <summary>Chooses the capsule's next sector on the strategic table.</summary>
        public DestinationOutcome SetDestination(int sector)
        {
            if (Session == null)
            {
                return DestinationOutcome.UnknownSector;
            }

            var outcome = Session.TrySetDestination(sector);
            if (outcome == DestinationOutcome.Set)
            {
                PostMessage(UiText.DestinationSet(Session.GetSectorName(sector)), true, 6f);
                Play(SfxKind.Purchase);
                SaveNow();
            }
            else if (outcome != DestinationOutcome.AlreadySet)
            {
                PostMessage(UiText.DestinationRefused(outcome), false, 3f);
                Play(SfxKind.Denied);
            }

            return outcome;
        }

        // ---------------------------------------------------------------- lab

        public void SetResearchOpen(bool open)
        {
            bool was = ResearchOpen;
            ResearchOpen = open && !IsPaused && Session != null && !TitleOpen;
            if (ResearchOpen)
            {
                ShopOpen = false;
                NavigationOpen = false;
                InventoryOpen = false;
                MapOpen = false;
                CloseJournalQuietly();
            }

            if (ResearchOpen != was)
            {
                Play(SfxKind.Click);
            }

            UpdateInputMode();
        }

        public ResearchOutcome StartResearch(string techId)
        {
            if (Session == null)
            {
                return ResearchOutcome.UnknownTech;
            }

            var outcome = Session.TryStartResearch(techId);
            if (outcome == ResearchOutcome.Started)
            {
                var t = Session.Research.FindTech(techId);
                PostMessage(UiText.ResearchStarted(t.DisplayName, t.ResearchSeconds), true, 6f);
                Play(SfxKind.Purchase);
                SaveNow(); // the components are paid: never lose that
            }
            else
            {
                PostMessage(UiText.ResearchRefused(outcome), false, 3f);
                Play(SfxKind.Denied);
            }

            return outcome;
        }

        /// <summary>Buys the equipment of a technology (its upgrade) for credits.</summary>
        public PurchaseOutcome BuyTech(TechDefinition tech)
        {
            if (Session == null || tech == null || string.IsNullOrEmpty(tech.UpgradeId))
            {
                return PurchaseOutcome.UnknownUpgrade;
            }

            var outcome = Session.TryPurchaseUpgrade(tech.UpgradeId);
            if (outcome != PurchaseOutcome.Purchased)
            {
                PostMessage(UiText.PurchaseFailed(outcome), false);
                Play(SfxKind.Denied);
            }

            return outcome;
        }

        private void OnResearchCompleted(TechDefinition tech)
        {
            PostMessage(UiText.ResearchCompleted(tech.DisplayName, !string.IsNullOrEmpty(tech.UpgradeId)), true, 8f);
            Play(SfxKind.ResearchDone);
            SaveNow();
        }

        // ---------------------------------------------------------------- components

        /// <summary>Opens a technical container (E): its components go to the ship's storage at once.</summary>
        public OpenContainerOutcome OpenContainer(int sourceIndex)
        {
            if (Session == null)
            {
                return OpenContainerOutcome.Unknown;
            }

            var outcome = Session.TryOpenContainer(sourceIndex);
            if (outcome == OpenContainerOutcome.SectorLocked)
            {
                PostLockedMessage(Session.ComponentSources[sourceIndex].Sector);
            }

            return outcome;
        }

        private void OnComponentsFound(ComponentFind find)
        {
            var s = Session;
            PostMessage(UiText.ComponentsFound(UiText.ComponentList(s.Research, find.Components), find.Kind == ComponentSourceKind.Wreck), true, 6f);
            Play(SfxKind.ComponentFound);
            if (_components != null)
            {
                _components.PlayTaken(find.SourceIndex);
            }

            SaveNow();
        }
    }
}
