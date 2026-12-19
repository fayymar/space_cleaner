using System;
using System.Collections.Generic;
using System.IO;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Composition root of the prototype scene. Creates (or loads) the <see cref="GameSession"/>,
    /// connects its events to visuals, sound and HUD, and forwards player actions to it. It also
    /// flies the capsule on autopilot (M4: to the ship or any open sector, chosen on the console's
    /// flight map), opens the shop window and switches tools (keys 1–3).
    /// Game rules live in the session; this class only orchestrates.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed partial class GameRoot : MonoBehaviour
    {
        public const string SaveFileName = "space_cleaner_slot0.sav";

        [SerializeField] private SpaceCleanerConfig config;
        [SerializeField] private PlayerController player;
        [SerializeField] private PlayerInputHub input;
        [SerializeField] private PlayerInteractor interactor;
        [SerializeField] private Flashlight flashlight;
        [SerializeField] private DebrisField debrisField;
        [SerializeField] private CapsuleVessel capsule;
        [SerializeField] private MotherShip motherShip;
        [SerializeField] private Transform fieldDock;
        [SerializeField] private ProceduralSfx sfx;
        [SerializeField] private WreckField wreckField;
        [SerializeField] private ToolController tools;
        [SerializeField] private SectorStreamer streamer;
        [SerializeField] private DroneSwarm drones;
        [SerializeField] private HazardView hazards;

        /// <summary>Autopilot destination code for the mother ship; sectors are 0 (landing zone), 1, 2…</summary>
        public const int ShipDestination = -1;

        private readonly List<Message> _messages = new List<Message>();
        private GameBalance _balance;
        private SaveFileStore _store;
        private float _autosaveTimer;
        private float _warningBeepTimer;
        private bool _initialized;

        private bool _traveling;
        private float _travelTime;
        private float _travelDuration;
        private CapsuleLocation _travelTo;
        private int _travelTarget = ShipDestination;
        private float _lockedMessageTimer;
        private bool _saveWritesBlocked;
        private bool _deferSaves;
        private bool _saveDeferred;
        private float _storyTimer;
        private StoryView _storyView;
        private AmbientMusic _music;
        private PerfMonitor _perf;
        private EnvironmentArt _environmentArt;
        private DebrisHighlighter _highlighter;

        /// <summary>A12: the debris visibility system (null before the first session).</summary>
        public DebrisHighlighter Highlighter => _highlighter;
        private GraphicsPresets _graphics;
        private PlatformBridge _platform;
        private static readonly Dictionary<GameLanguage, StoryDatabase> StoryDatabases = new Dictionary<GameLanguage, StoryDatabase>();
        private Dictionary<string, string> _originalNames;
        private GameLanguage _appliedLanguage;
        private Vector3 _fromPosition;
        private Vector3 _toPosition;
        private Quaternion _fromRotation;
        private Quaternion _toRotation;

        /// <summary>
        /// Folder for the save file. Null = <c>Application.persistentDataPath</c>. PlayMode tests
        /// point this to a temporary folder so they never touch the player's real save.
        /// </summary>
        public static string SaveDirectoryOverride { get; set; }

        public SpaceCleanerConfig Config => config;
        public GameSession Session { get; private set; }
        public PlayerController Player => player;
        public PlayerInputHub Input => input;
        public PlayerInteractor Interactor => interactor;
        public Flashlight Flashlight => flashlight;
        public DebrisField Field => debrisField;
        public WreckField Wrecks => wreckField;
        public ToolController Tools => tools;
        public SectorStreamer Streamer => streamer;
        public DroneSwarm Drones => drones;
        public HazardView Hazards => hazards;
        public CapsuleVessel Capsule => capsule;
        public MotherShip Ship => motherShip;
        public Transform FieldDock => fieldDock;
        public OxygenZone OxygenZone => capsule != null ? capsule.OxygenZone : null;
        public Transform SpawnPoint => capsule != null ? capsule.SpawnPoint : null;

        public bool IsPaused { get; private set; }

        /// <summary>M8: the title screen (Continue / New game / Settings / Quit) shown at start.</summary>
        public bool TitleOpen { get; private set; }

        /// <summary>M8: the settings window (from the title screen or the pause menu).</summary>
        public bool SettingsOpen { get; private set; }

        /// <summary>True when this run was loaded from a save file (the title screen offers "Continue").</summary>
        public bool LoadedFromSave { get; private set; }

        /// <summary>
        /// Whether the title screen appears at start. Off when tests redirect the save folder, so automated runs
        /// start playing at once.
        /// </summary>
        public static bool ShowTitleScreen => ForceTitleScreen || string.IsNullOrEmpty(SaveDirectoryOverride);

        /// <summary>Art QA capture (ArtCaptureDriver): show the title screen even with a sandbox save folder.</summary>
        public static bool ForceTitleScreen;

        /// <summary>M7: story director (radio messages, black boxes, endings); null if the story file is missing.</summary>
        public StoryDirector Story { get; private set; }

        /// <summary>M7: the journal window (J) is open. The game is paused while it is.</summary>
        public bool JournalOpen { get; private set; }

        /// <summary>M7: the ending screen shown after returning to Earth, or null.</summary>
        public StoryEnding ShownEnding { get; private set; }

        public bool EndingOpen => ShownEnding != null;

        public StoryView StoryView => _storyView;

        public AmbientMusic Music => _music;

        /// <summary>M9: frame time and allocation counters (debug panel, performance test).</summary>
        public PerfMonitor Perf => _perf;

        /// <summary>M10: store platform bridge (offline for now) and achievements.</summary>
        public PlatformBridge Platform => _platform;
        public bool InventoryOpen { get; private set; }
        public bool DebugOpen { get; private set; }
        public bool ShopOpen { get; private set; }

        /// <summary>The flight map of the pilot console (M4) is open.</summary>
        public bool NavigationOpen { get; private set; }

        /// <summary>Sector the player floats in (0 = landing zone), or -1 in open space / on the ship.</summary>
        public int CurrentSector { get; private set; }

        /// <summary>The oxygen zone the player is in (capsule or ship), or null in open space.</summary>
        public OxygenZone CurrentOxygenZone { get; private set; }

        public bool PlayerInOxygenZone => CurrentOxygenZone != null;

        /// <summary>True while the player is inside the capsule cabin.</summary>
        public bool PlayerInCapsule => player != null && OxygenZone != null && OxygenZone.Contains(player.transform.position);

        public bool IsTraveling => _traveling;
        public CapsuleLocation TravelDestination => _travelTo;

        /// <summary>Where the autopilot flies: <see cref="ShipDestination"/> or a sector index.</summary>
        public int TravelTarget => _travelTarget;

        /// <summary>Where the capsule is parked: <see cref="ShipDestination"/> or a sector index.</summary>
        public int CapsulePlace => Session == null || Session.CapsuleLocation == CapsuleLocation.MotherShip ? ShipDestination : Session.CapsuleSector;
        public float TravelProgress => _traveling && _travelDuration > 0f ? Mathf.Clamp01(_travelTime / _travelDuration) : 0f;
        public float TravelSecondsLeft => _traveling ? Mathf.Max(0f, _travelDuration - _travelTime) : 0f;

        public string SavePath => _store?.MainPath;

        /// <summary>All current notifications, on screen and waiting (tests and the title screen read them).</summary>
        public IReadOnlyList<Message> Messages
        {
            get
            {
                RebuildMessages();
                return _messages;
            }
        }

        public readonly struct Message
        {
            public readonly string Text;
            public readonly float ExpiresAt;
            public readonly bool Important;

            public Message(string text, float expiresAt, bool important)
            {
                Text = text;
                ExpiresAt = expiresAt;
                Important = important;
            }
        }

        public void Setup(SpaceCleanerConfig gameConfig, PlayerController playerController, PlayerInputHub inputHub,
            PlayerInteractor playerInteractor, Flashlight lamp, DebrisField field, CapsuleVessel capsuleVessel,
            MotherShip ship, Transform debrisFieldDock, ProceduralSfx sound, WreckField wrecks, ToolController toolController,
            SectorStreamer sectorStreamer = null)
        {
            streamer = sectorStreamer;
            wreckField = wrecks;
            tools = toolController;
            config = gameConfig;
            player = playerController;
            input = inputHub;
            interactor = playerInteractor;
            flashlight = lamp;
            debrisField = field;
            capsule = capsuleVessel;
            motherShip = ship;
            fieldDock = debrisFieldDock;
            sfx = sound;
        }

        // ---------------------------------------------------------------- player actions

        public CollectOutcome TryCollectDebris(int debrisId)
        {
            if (Session == null)
            {
                return CollectOutcome.UnknownDebris;
            }

            var outcome = Session.TryCollect(debrisId);
            if (outcome == CollectOutcome.InventoryFull)
            {
                bool heavierThanTheHold = Session.Ledger.IsValidId(debrisId) && Session.Ledger.GetUnits(debrisId) > Session.Inventory.CapacityUnits;
                PostMessage(heavierThanTheHold ? UiText.PieceHeavierThanTheHold : UiText.InventoryFull, true);
                Play(SfxKind.Denied);
            }
            else if (outcome == CollectOutcome.SectorLocked)
            {
                PostLockedMessage(Session.SectorOf(debrisId));
            }

            return outcome;
        }

        /// <summary>The magnet brought a piece close enough: into the towed container (when feeding) or the cargo.</summary>
        public CollectOutcome TryMagnetCollect(int debrisId) => TryToolCollect(debrisId);

        /// <summary>
        /// M13: key 1 = hands, keys 2–4 = the loadout slots chosen at the ship's equipment terminal. An empty slot or a tool
        /// not bought yet says where to get it; the hands always work.
        /// </summary>
        public bool SelectToolSlot(int slot)
        {
            if (Session == null)
            {
                return false;
            }

            if (slot < 1 || slot > Session.HotbarSize)
            {
                PostMessage(UiText.EmptyToolSlot(slot), false, 2.5f);
                return false;
            }

            var tool = Session.HotbarTool(slot);
            if (slot > 1 && tool == ToolKind.Hands)
            {
                // key 2 / 3 without its magnet / cutter: say where to buy it (as before M13); else: the terminal
                var historic = GameSession.DefaultToolOfSlot(slot - 2);
                PostMessage(historic != ToolKind.Hands && !Session.OwnsTool(historic) ? UiText.ToolNotOwned(historic) : UiText.EmptyLoadoutSlot(slot), false, 3f);
                Play(SfxKind.Denied);
                return false;
            }

            if (!Session.TrySelectTool(tool))
            {
                PostMessage(UiText.ToolNotOwned(tool), false, 3f);
                Play(SfxKind.Denied);
                return false;
            }

            return true;
        }

        /// <summary>Holds the cutter on an attachment point for <paramref name="deltaSeconds"/>.</summary>
        public CutOutcome TickCut(int wreckId, int point, float deltaSeconds)
        {
            if (Session == null)
            {
                return CutOutcome.InvalidTarget;
            }

            var outcome = Session.TickCut(wreckId, point, deltaSeconds);
            if (outcome == CutOutcome.SectorLocked && Session.IsValidWreck(wreckId))
            {
                PostLockedMessage(Session.Wrecks[wreckId].SectorIndex);
            }

            return outcome;
        }

        /// <summary>Looping tool sounds (cutter hiss, magnet hum), driven by <see cref="ToolController"/>.</summary>
        public void SetToolLoops(bool cutting, bool magnet)
        {
            if (sfx != null)
            {
                sfx.SetLoop(SfxLoop.Cutter, cutting && !IsPaused);
                sfx.SetLoop(SfxLoop.Magnet, magnet && !IsPaused);
            }
        }

        public RecycleResult RecycleCarried()
        {
            if (Session == null)
            {
                return RecycleResult.Fail("No session.");
            }

            var result = Session.RecycleCarried();
            if (!result.Success)
            {
                Play(SfxKind.Denied);
            }

            return result;
        }

        /// <summary>Buys the next level of a shop branch (cargo, oxygen, jetpack).</summary>
        public PurchaseOutcome TryBuyBranch(UpgradeEffectKind branch)
        {
            if (Session == null)
            {
                return PurchaseOutcome.NotAvailableNow;
            }

            var outcome = Session.TryPurchaseBranch(branch);
            if (outcome != PurchaseOutcome.Purchased)
            {
                PostMessage(UiText.PurchaseFailed(outcome), false);
                Play(SfxKind.Denied);
            }

            return outcome;
        }

        /// <summary>
        /// Starts the capsule autopilot to the mother ship or to the landing zone (sector 0).
        /// Kept for the M2/M3 flow and tests; the flight map uses <see cref="StartAutopilotTo"/>.
        /// </summary>
        public bool StartAutopilot(CapsuleLocation destination)
        {
            if (!Enum.IsDefined(typeof(CapsuleLocation), destination))
            {
                return false;
            }

            return StartAutopilotTo(destination == CapsuleLocation.MotherShip ? ShipDestination : 0);
        }

        /// <summary>
        /// Starts the capsule autopilot. The player sits down in the pilot seat; the capsule flies for
        /// <see cref="SpaceCleanerConfig.AutopilotSeconds"/> plus a few seconds per kilometre and docks.
        /// Returns false when the capsule is already there or flying, or the sector is still closed.
        /// </summary>
        public bool StartAutopilotTo(int target)
        {
            if (!CanFlyTo(target))
            {
                if (Session != null && target > 0 && Session.IsValidSector(target) && !Session.IsSectorUnlocked(target))
                {
                    PostLockedMessage(target);
                }
                else if (Session != null && capsule != null && !_traveling && !IsPaused)
                {
                    // M12: say why (no sector chosen on the table, from a sector only to the ship...)
                    var check = Session.CheckFlight(target);
                    if (check != FlightCheck.Allowed)
                    {
                        PostMessage(UiText.FlightRefused(check), true, 5f);
                        Play(SfxKind.Denied);
                    }
                }

                return false;
            }

            DockPose(target, out _toPosition, out _toRotation);
            _fromPosition = capsule.transform.position;
            _fromRotation = capsule.transform.rotation;
            _travelTarget = target;
            _travelTo = target == ShipDestination ? CapsuleLocation.MotherShip : CapsuleLocation.DebrisField;
            _travelDuration = TravelSecondsBetween(_fromPosition, _toPosition);
            _travelTime = 0f;
            _traveling = true;
            OnTravelStarted(target); // M13: the container comes along, tools let go

            // M11: changing the capsule's place recalls the drones, and their burned cargo can open a sector, which
            // saves at once. That save used to hold the old capsule place with the player already in the seat:
            // the save waits until the capsule place is set.
            _deferSaves = true;
            try
            {
                if (target == ShipDestination)
                {
                    Session.SetCapsuleLocation(CapsuleLocation.MotherShip);
                }
                else
                {
                    Session.SetCapsuleSector(target);
                }
            }
            finally
            {
                _deferSaves = false;
            }

            if (_saveDeferred)
            {
                _saveDeferred = false;
                SaveNow();
            }

            SetShopOpen(false);
            SetNavigationOpen(false);
            SetInventoryOpen(false);

            if (player != null)
            {
                player.SitDown(capsule.Seat);
            }

            PostMessage(UiText.AutopilotStarted(PlaceName(target), _travelDuration), true);
            Play(SfxKind.Click);
            return true;
        }

        /// <summary>True when the autopilot could fly there now.</summary>
        public bool CanFlyTo(int target)
        {
            if (Session == null || capsule == null || _traveling || IsPaused || target == CapsulePlace)
            {
                return false;
            }

            // M12: the ship is the only place to choose a sector (strategic table); from a sector only back to the ship.
            return Session.CheckFlight(target) == FlightCheck.Allowed;
        }

        /// <summary>Flight time from where the capsule is parked to a destination, seconds.</summary>
        public float EstimateTravelSeconds(int target)
        {
            if (capsule == null || Session == null || (target != ShipDestination && !Session.IsValidSector(target)))
            {
                return 0f;
            }

            DockPose(target, out var position, out _);
            return TravelSecondsBetween(capsule.transform.position, position);
        }

        /// <summary>Distance in metres from the capsule to a destination.</summary>
        public float DistanceTo(int target)
        {
            if (capsule == null || Session == null || (target != ShipDestination && !Session.IsValidSector(target)))
            {
                return 0f;
            }

            DockPose(target, out var position, out _);
            return Vector3.Distance(capsule.transform.position, position);
        }

        /// <summary>Name of the ship or a sector, as shown to the player.</summary>
        public string PlaceName(int target) => target == ShipDestination ? UiText.ShipName : Session != null ? Session.GetSectorName(target) : string.Empty;

        public void SetNavigationOpen(bool open)
        {
            bool was = NavigationOpen;
            NavigationOpen = open && !IsPaused && Session != null && !_traveling;
            if (NavigationOpen)
            {
                ShopOpen = false;
                InventoryOpen = false;
                CloseJournalQuietly();
                if (!was)
                {
                    Play(SfxKind.Click);
                }
            }

            UpdateInputMode();
        }

        /// <summary>Debug: opens every sector for this run (not saved).</summary>
        public void DebugUnlockAllSectors()
        {
            Session?.ForceUnlockAllSectors();
            streamer?.MarkFarDirty();
        }

        private float TravelSecondsBetween(Vector3 from, Vector3 to)
        {
            float km = Vector3.Distance(from, to) / 1000f;
            float extra = Mathf.Max(0f, km - 0.4f) * config.AutopilotSecondsPerKm;
            return Mathf.Max(0.05f, config.AutopilotSeconds + extra);
        }

        private void PostLockedMessage(int sector)
        {
            if (Session == null || _lockedMessageTimer > 0f || !Session.IsValidSector(sector) || sector == 0)
            {
                return;
            }

            _lockedMessageTimer = 3f;
            PostMessage(UiText.SectorLocked(Session.GetSectorName(sector), Session.GetSectorName(sector - 1), Session.GetUnlockFraction(sector),
                Session.GetSectorCleanedFraction(sector - 1)), true, 4f);
            Play(SfxKind.Denied);
        }

        public void SetShopOpen(bool open)
        {
            ShopOpen = open && !IsPaused && Session != null;
            if (ShopOpen)
            {
                InventoryOpen = false;
                NavigationOpen = false;
                CloseJournalQuietly();
                Play(SfxKind.Click);
            }

            UpdateInputMode();
        }

        public string GetDebrisDisplayName(int debrisId)
        {
            if (Session == null || !Session.Ledger.IsValidId(debrisId))
            {
                return string.Empty;
            }

            int type = Session.GetDebrisTypeIndex(debrisId);
            var types = Session.Balance.DebrisTypes;
            return type >= 0 && type < types.Count ? types[type].DisplayName : "?";
        }

        /// <summary>Counts carried pieces per debris type name, for the Tab panel.</summary>
        public List<KeyValuePair<string, int>> GetCarriedSummary()
        {
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            if (Session != null)
            {
                foreach (int id in Session.Inventory.Items)
                {
                    string name = GetDebrisDisplayName(id);
                    if (!counts.ContainsKey(name))
                    {
                        counts[name] = 0;
                        order.Add(name);
                    }

                    counts[name]++;
                }
            }

            var result = new List<KeyValuePair<string, int>>();
            foreach (string name in order)
            {
                result.Add(new KeyValuePair<string, int>(name, counts[name]));
            }

            return result;
        }

        // ---------------------------------------------------------------- game flow

        public void SetPaused(bool paused)
        {
            IsPaused = paused;
            if (!paused)
            {
                SettingsOpen = false;
                ControlsOpen = false;
                CreditsOpen = false;
                NewGameConfirmOpen = false;
            }

            if (paused)
            {
                PdaOpen = false; // M16: pause wins; ApplyTimeScale below sets 0
                InventoryOpen = false;
                ShopOpen = false;
                NavigationOpen = false;
                JournalOpen = false;
                MapOpen = false;
                ResearchOpen = false;
            }

            ApplyTimeScale();
            UpdateInputMode();
        }

        /// <summary>The world stands still in the pause menu, the journal and on the ending screen.</summary>
        /// <summary>
        /// The world stops while a full-screen panel takes the controls. M11: the F1 panel (development builds) too:
        /// it disables movement, so oxygen and debris streams must not keep hurting the player meanwhile.
        /// </summary>
        private void ApplyTimeScale() => Time.timeScale = IsPaused || JournalOpen || EndingOpen || TitleOpen || DebugOpen || IntroOpen ? 0f
            : PdaOpen ? PdaTimeScale : 1f; // M16: the world runs slowed (0.2) while the wrist PDA is up

        /// <summary>Leaves the title screen and starts playing (the loaded save or the new game).</summary>
        public void CloseTitle()
        {
            if (!TitleOpen)
            {
                return;
            }

            TitleOpen = false;
            SettingsOpen = false;
            ControlsOpen = false;
            CreditsOpen = false;
            NewGameConfirmOpen = false;
            RestartMessageTimers();
            Play(SfxKind.Click);
            ApplyTimeScale();
            UpdateInputMode();
        }

        public void SetSettingsOpen(bool open)
        {
            if (!open && DisplayManager.Instance != null && DisplayManager.Instance.Pending)
            {
                DisplayManager.Instance.Revert(); // leaving the settings without confirming keeps the last working setup
            }

            SettingsOpen = open && (TitleOpen || IsPaused);
            Play(SfxKind.Click);
            if (!SettingsOpen)
            {
                GameSettings.Save();
            }

            UpdateInputMode();
        }

        public void SetInventoryOpen(bool open)
        {
            InventoryOpen = open && !IsPaused && !ShopOpen && !NavigationOpen && !JournalOpen && !MapOpen && !ResearchOpen;
        }

        public void SetDebugOpen(bool open)
        {
            DebugOpen = open && Debug.isDebugBuild;
            ApplyTimeScale();
            UpdateInputMode();
        }

        /// <summary>Writes the save file now. Returns false (and shows a message) on failure.</summary>
        /// <summary>M14.1: duration of the last save (snapshot + write), for the stress probe.</summary>
        public double LastSaveMs { get; private set; }

        public bool SaveNow(bool announce = false)
        {
            if (Session == null || _store == null || player == null || _saveWritesBlocked)
            {
                return false;
            }

            if (_deferSaves)
            {
                _saveDeferred = true;
                return true;
            }

            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int gc0 = System.GC.CollectionCount(0), gc2 = System.GC.CollectionCount(System.GC.MaxGeneration);
                var data = Session.CreateSaveData(PoseForSave(), Application.version);
                long built = sw.ElapsedMilliseconds;
                _store.Save(data);
                LastSaveMs = sw.Elapsed.TotalMilliseconds;
                if (LastSaveMs > 50)
                {
                    Debug.Log($"[SpaceCleaner] Save took {LastSaveMs:0} ms (build {built} ms: {Session.LastSaveBreakdown}; write {LastSaveMs - built:0} ms; GC during build: {System.GC.CollectionCount(0) - gc0} young / {System.GC.CollectionCount(System.GC.MaxGeneration) - gc2} full)");
                }

                _autosaveTimer = 0f;
                if (announce)
                {
                    PostMessage(UiText.Saved, false);
                }

                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogError("[SpaceCleaner] Save failed: " + e);
                PostMessage(UiText.SaveFailed, true);
                return false;
            }
        }

        /// <summary>A12: the "Start a new game?" confirmation dialog is open (Esc cancels it).</summary>
        public bool NewGameConfirmOpen { get; private set; }

        /// <summary>A12: the controls help (pause menu / title) is open (Esc closes it).</summary>
        public bool ControlsOpen { get; private set; }

        /// <summary>A12: true when a save file exists on disk or this run was loaded from one.</summary>
        public bool HasSave => LoadedFromSave || (_store != null && !string.IsNullOrEmpty(_store.MainPath) && File.Exists(_store.MainPath));

        /// <summary>
        /// A12: "New game" from the title screen or the pause menu. Without a save it starts at once; with a save it
        /// opens the confirmation dialog first. Nothing is deleted until <see cref="ConfirmNewGame"/>.
        /// </summary>
        public void RequestNewGame()
        {
            ControlsOpen = false;
            if (!HasSave)
            {
                if (TitleOpen)
                {
                    CloseTitle();
                    OpenIntro(); // owner requirement 4: the first new game of a fresh install
                }
                else
                {
                    StartNewGame();
                }

                return;
            }

            NewGameConfirmOpen = true;
            Play(SfxKind.Click);
        }

        public void CancelNewGame()
        {
            if (NewGameConfirmOpen)
            {
                NewGameConfirmOpen = false;
                Play(SfxKind.Click);
            }
        }

        public void ConfirmNewGame()
        {
            if (!NewGameConfirmOpen)
            {
                return;
            }

            NewGameConfirmOpen = false;
            StartNewGame();
        }

        public void SetControlsOpen(bool open)
        {
            ControlsOpen = open && (TitleOpen || IsPaused);
            Play(SfxKind.Click);
        }

        /// <summary>Credits (title screen and pause menu): authors and licences of third-party content. Esc closes it.</summary>
        public bool CreditsOpen { get; private set; }

        public void SetCreditsOpen(bool open)
        {
            CreditsOpen = open && (TitleOpen || IsPaused);
            Play(SfxKind.Click);
        }

        /// <summary>Deletes the save and starts over in place.</summary>
        public void StartNewGame()
        {
            if (!_saveWritesBlocked)
            {
                _store?.DeleteAll(); // an unusable save was moved aside at start; this deletes only this game's files
            }

            // M11: the warnings of the previous run do not belong to the new game.
            _notes.Clear();
            _lockedMessageTimer = 0f;
            _radiationAlarmTimer = 0f;
            StartSession(GameSession.CreateNew(_balance), null);
            LoadedFromSave = false;
            TitleOpen = false;
            SettingsOpen = false;
            SetPaused(false);
            OpenIntro(); // owner requirement 4
        }

        public void QuitGame()
        {
            // M11: no SaveNow here: OnApplicationQuit saves (also when leaving Play mode). Saving twice made the
            // backup a copy of the main file, so it never held an older state to fall back to.
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>
        /// Messages posted while the title screen hid the game (load warnings) start counting again when it closes,
        /// so they are seen in the game too.
        /// </summary>
        private void RestartMessageTimers(float seconds = 6f) => _notes.RestartShown(Time.unscaledTime);

        /// <summary>
        /// Posts a centre-screen notification. It goes through the queue: at most two on screen, important ones first,
        /// repeats merged («×2»), the time counts from when it is shown and grows with the length of the text.
        /// </summary>
        public void PostMessage(string text, bool important, float seconds = 4f, bool critical = false) => _notes.Post(text, important, seconds, Time.unscaledTime, critical);

        private readonly NotificationQueue _notes = new NotificationQueue();

        /// <summary>The notification queue (the HUD shows <see cref="NotificationQueue.Visible"/>).</summary>
        public NotificationQueue Notifications => _notes;

        private void RebuildMessages()
        {
            _messages.Clear();
            foreach (var n in _notes.All)
            {
                _messages.Add(new Message(n.Text, n.Shown ? n.EndsAt : float.MaxValue, n.Important));
            }
        }

        // ---------------------------------------------------------------- Unity callbacks

        private void Awake()
        {
            Initialize();
        }

        /// <summary>Loads or creates the session and spawns the world. Safe to call twice.</summary>
        public void Initialize()
        {
            if (_initialized)
            {
                return;
            }

            if (config == null)
            {
                Debug.LogWarning("[SpaceCleaner] GameRoot has no config; using built-in defaults.");
                config = SpaceCleanerConfig.CreateDefault();
            }

            _balance = ApplyBootExperiments(ResolveBalance(config));
            _originalNames = LocalizedNames.Capture(_balance);
            GameSettings.Changed -= ApplySettings;
            GameSettings.Changed += ApplySettings;

            string dir = string.IsNullOrEmpty(SaveDirectoryOverride) ? Application.persistentDataPath : SaveDirectoryOverride;
            _store = new SaveFileStore(Path.Combine(dir, SaveFileName));

            GameSession session = null;
            PlayerPose? pose = null;
            _saveWritesBlocked = false;
            var source = _store.TryLoad(out var data, out string loadError);
            string restoreError = null;
            if (source == SaveLoadSource.Main || source == SaveLoadSource.Backup)
            {
                session = GameSession.TryRestore(_balance, data, out restoreError);

                // M11: a readable main file that does not fit this world: the previous save may still fit.
                if (session == null && source == SaveLoadSource.Main && _store.TryLoadBackup(out var backup, out _))
                {
                    session = GameSession.TryRestore(_balance, backup, out _);
                    if (session != null)
                    {
                        data = backup;
                        source = SaveLoadSource.Backup;
                        loadError = "Main save does not fit this world (" + restoreError + "); loaded backup.";
                    }
                }

                if (session != null)
                {
                    LoadedFromSave = true;
                    pose = session.SavedPoseUsable ? new PlayerPose(data.PlayerPosition, data.PlayerYaw, data.PlayerPitch) : (PlayerPose?)null;
                    if (source == SaveLoadSource.Backup)
                    {
                        Debug.LogWarning("[SpaceCleaner] " + loadError);
                        PostMessage(UiText.LoadedBackup, true, 8f);
                    }
                }
                else
                {
                    Debug.LogWarning("[SpaceCleaner] Save not compatible: " + restoreError);
                }
            }
            else if (source == SaveLoadSource.Corrupt)
            {
                Debug.LogWarning("[SpaceCleaner] " + loadError);
            }

            if (session == null && source != SaveLoadSource.None)
            {
                SetAsideUnusableSave();
            }

            StartSession(session ?? GameSession.CreateNew(_balance), pose);
            _initialized = true;
            TitleOpen = ShowTitleScreen;
            ApplySettings();
            SetPaused(false);
        }

        /// <summary>
        /// M11: the save could not be used, so a new game starts. The old files are renamed first: before this,
        /// the first save of the new game moved them to the backup and the second one overwrote them, although
        /// the message said "the file was kept". If they cannot be renamed, the game does not write saves at all.
        /// </summary>
        private void SetAsideUnusableSave()
        {
            try
            {
                string kept = _store.SetAside(DateTime.UtcNow);
                Debug.LogWarning("[SpaceCleaner] The unusable save was kept as " + kept);
                PostMessage(UiText.LoadFailedKept(Path.GetFileName(kept)), true, 12f);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                _saveWritesBlocked = true;
                Debug.LogError("[SpaceCleaner] Could not move the unusable save aside, saving is off for this run: " + e);
                PostMessage(UiText.LoadFailedSavingOff, true, 12f);
            }
        }

        /// <summary>
        /// Balance used by this run: the config's balance, migrated in memory if the asset is from an
        /// older version (the asset itself is not changed), or the defaults if it is invalid.
        /// </summary>
        private static GameBalance ResolveBalance(SpaceCleanerConfig cfg)
        {
            GameBalance balance = cfg.Balance;
            if (cfg.DataVersion < BalanceMigration.CurrentVersion)
            {
                var notes = new List<string>();
                balance = BalanceMigration.Migrate(cfg.Balance, cfg.DataVersion, notes);
                Debug.LogWarning("[SpaceCleaner] Config '" + cfg.name + "' is from an older version (data version " + cfg.DataVersion
                                 + "); migrated in memory. Run Space Cleaner → 1. Generate or Update Prototype to update the asset. " + string.Join(" ", notes));
            }

            var errors = balance.Validate();
            if (errors.Count > 0)
            {
                Debug.LogError("[SpaceCleaner] Invalid balance config: " + string.Join(" ", errors) + " Falling back to prototype defaults.");
                balance = GameBalance.CreatePrototypeDefaults();
            }

            return balance;
        }

        private void StartSession(GameSession session, PlayerPose? pose)
        {
            Unsubscribe();
            _traveling = false;
            ShopOpen = false;
            NavigationOpen = false;
            MapOpen = false;
            ResearchOpen = false;
            Session = session;
            Session.DebrisCollected += OnDebrisCollected;
            Session.DebrisRecycled += OnDebrisRecycled;
            Session.PlayerDied += OnPlayerDied;
            ResetPdaState(); // M16
            Session.UpgradePurchased += OnUpgradePurchased;
            Session.OxygenStatusChanged += OnOxygenStatusChanged;
            Session.WreckPartCut += OnWreckPartCut;
            Session.ToolSelected += OnToolSelected;
            Session.SectorUnlocked += OnSectorUnlocked;
            Session.DronePickedUp += OnDronePickedUp;
            Session.DroneDelivered += OnDroneDelivered;
            Session.ResearchCompleted += OnResearchCompleted;
            Session.ComponentsFound += OnComponentsFound;
            SubscribeIndustry(); // M13
            JournalOpen = false;
            ShownEnding = null;
            ApplyTimeScale();
            Story = null;
            ApplyLanguage(GameSettings.Language);
            _storyTimer = 0f;
            EnsureRuntimeHelpers();

            // M14: the debris families of the Asset Factory join the variants of their types (visual only)
            var typeIds = new List<string>();
            foreach (var t in Session.Balance.DebrisTypes)
            {
                typeIds.Add(t?.Id);
            }

            ArtLibrary.RegisterDebrisTypes(typeIds);
            if (debrisField != null)
            {
                debrisField.Spawn(Session);
            }

            if (streamer != null)
            {
                streamer.Bind(Session);
            }

            EnsureExperimentViews(); // M15 feature flag: only in a world with the experimental sector

            foreach (string note in Session.RestoreNotes)
            {
                Debug.LogWarning("[SpaceCleaner] " + note);
                PostMessage(note.Contains("carried over") ? UiText.SectorProgressCarriedOver : UiText.SectorProgressReset, !note.Contains("carried over"), 8f);
            }

            if (wreckField != null)
            {
                wreckField.Spawn(Session);
            }

            if (capsule != null)
            {
                DockPose(CapsulePlace, out var position, out var rotation);
                capsule.SetPose(position, rotation);
            }

            if (player != null)
            {
                if (pose.HasValue && pose.Value.Position.IsFinite && !PoseNeedsRescue(pose.Value.Position.ToVector3()))
                {
                    player.Teleport(pose.Value.Position.ToVector3(), pose.Value.Yaw, pose.Value.Pitch);
                }
                else
                {
                    RespawnPlayer();
                }
            }

            _autosaveTimer = 0f;
            UpdateInputMode();
        }

        private void Update()
        {
            if (!TitleOpen)
            {
                _notes.Tick(Time.unscaledTime); // the title screen keeps load warnings up (nothing is shown or expires there)
            }

            if (Session == null || input == null)
            {
                return;
            }

            var frame = input.Frame;
            if (frame.PausePressed)
            {
                // Display settings: Esc cancels a screen change waiting for confirmation, or closes an open drop-down list
                var display = DisplayManager.Instance;
                if (display != null && display.Pending)
                {
                    display.Revert();
                    return;
                }

                if (HudView.PopupOpen)
                {
                    HudView.RequestClosePopup();
                    return;
                }
            }

            if (TitleOpen)
            {
                if (frame.PausePressed)
                {
                    if (NewGameConfirmOpen)
                    {
                        CancelNewGame();
                    }
                    else if (CreditsOpen)
                    {
                        SetCreditsOpen(false);
                    }
                    else if (ControlsOpen)
                    {
                        SetControlsOpen(false);
                    }
                    else if (SettingsOpen)
                    {
                        SetSettingsOpen(false);
                    }
                }

                return;
            }

            if (TickIntro(frame))
            {
                return; // owner requirement 4: the world waits for the intro cards
            }

            if (frame.PausePressed)
            {
                if (NewGameConfirmOpen)
                {
                    CancelNewGame(); // A12: Esc cancels the dialog, the game stays paused
                }
                else if (CreditsOpen)
                {
                    SetCreditsOpen(false);
                }
                else if (ControlsOpen)
                {
                    SetControlsOpen(false);
                }
                else if (SettingsOpen)
                {
                    SetSettingsOpen(false);
                }
                else if (DebugOpen)
                {
                    SetDebugOpen(false);
                }
                else if (EndingOpen)
                {
                    // The ending screen closes only with its button.
                }
                else if (PdaOpen)
                {
                    SetPdaOpen(false); // M16
                }
                else if (JournalOpen)
                {
                    SetJournalOpen(false);
                }
                else if (ShopOpen)
                {
                    SetShopOpen(false);
                }
                else if (EquipmentOpen)
                {
                    SetEquipmentOpen(false);
                }
                else if (NavigationOpen)
                {
                    SetNavigationOpen(false);
                }
                else if (MapOpen)
                {
                    SetMapOpen(false);
                }
                else if (ResearchOpen)
                {
                    SetResearchOpen(false);
                }
                else
                {
                    SetPaused(!IsPaused);
                }
            }

            if (frame.DebugPressed)
            {
                SetDebugOpen(!DebugOpen);
            }

            if (IsPaused)
            {
                return;
            }

            if (frame.JournalPressed && !EndingOpen)
            {
                // M16: the mail lives in the wrist PDA (J = PDA on the Mail tab; J again closes it)
                bool onMail = PdaOpen && PdaTab == PdaTab.Mail;
                SetPdaOpen(!onMail, PdaTab.Mail);
            }

            if (frame.PdaPressed && !EndingOpen)
            {
                SetPdaOpen(!PdaOpen); // M16
            }

            TickPdaFavorites();
            TickM17M21(); // M17 helmet acoustics, M21 quests

            if (frame.InventoryPressed)
            {
                SetInventoryOpen(!InventoryOpen);
            }

            if (frame.ToolSlotPressed > 0)
            {
                SelectToolSlot(frame.ToolSlotPressed);
            }

            TickTravel(Time.deltaTime);
            _lockedMessageTimer -= Time.deltaTime;

            if (player != null)
            {
                player.FlightSpeedMultiplier = (float)Session.FlightSpeedMultiplier;
                CurrentOxygenZone = OxygenZone.FindContaining(player.transform.position);
                CurrentSector = FindSector(player.transform.position);
            }
            else
            {
                CurrentOxygenZone = null;
                CurrentSector = -1;
            }

            Session.Tick(Time.deltaTime, PlayerInOxygenZone, CurrentSector);
            Session.TickDrones(Time.deltaTime, !_traveling);
            TickIndustryFrame(frame, Time.deltaTime); // M13: equipment, wheel, deploy key
            TickHazardMessages();
            TickStory(Time.deltaTime);

            TickOxygenAlarm(Time.deltaTime);

            float interval = config.AutosaveIntervalSeconds;
            if (interval > 0f)
            {
                _autosaveTimer += Time.deltaTime;
                if (_autosaveTimer >= interval)
                {
                    SaveNow();
                }
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus && _initialized)
            {
                SaveNow();
            }
        }

        private void OnApplicationQuit()
        {
            if (_initialized)
            {
                SaveNow();
            }
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= ApplySettings;
            Unsubscribe();
            if (IsPaused || JournalOpen || EndingOpen || TitleOpen || IntroOpen)
            {
                Time.timeScale = 1f;
            }
        }

        // ---------------------------------------------------------------- autopilot

        private void TickTravel(float dt)
        {
            if (!_traveling || capsule == null)
            {
                return;
            }

            _travelTime += dt;
            float t = Mathf.Clamp01(_travelTime / _travelDuration);
            float distance = Vector3.Distance(_fromPosition, _toPosition);
            Float3 position = CapsuleTravel.Position(_fromPosition.ToFloat3(), _toPosition.ToFloat3(), t, Float3.Up, distance * 0.08f);

            // The capsule turns around near the ship: it docks hatch-first and leaves window-first.
            float turn = _travelTo == CapsuleLocation.MotherShip
                ? CapsuleTravel.Ease(Mathf.InverseLerp(0.5f, 0.9f, t))
                : CapsuleTravel.Ease(Mathf.InverseLerp(0.1f, 0.5f, t));
            capsule.SetPose(position.ToVector3(), Quaternion.Slerp(_fromRotation, _toRotation, turn));
            if (player != null)
            {
                player.SyncWithSeat(); // same frame, so the air-zone check below sees the player in the cabin
            }

            if (t >= 1f)
            {
                _traveling = false;
                capsule.SetPose(_toPosition, _toRotation);
                if (player != null)
                {
                    player.StandUp();
                }

                OnTravelArrived(_travelTarget); // M13: the container is put next to the parked capsule
                PostMessage(_travelTarget == ShipDestination ? UiText.ArrivedAtShip : UiText.ArrivedAtSector(PlaceName(_travelTarget)), true, 6f);
                Play(SfxKind.Purchase);
                SaveNow();
            }
        }

        /// <summary>
        /// Capsule pose at a destination: the ship's dock, the landing-zone dock, or the centre of a sector
        /// (kept free of debris by its safe radius) with the window facing away from the ship.
        /// </summary>
        private void DockPose(int target, out Vector3 position, out Quaternion rotation)
        {
            if (target == ShipDestination && motherShip != null && motherShip.DockPoint != null)
            {
                position = motherShip.DockPoint.position;
                rotation = motherShip.DockPoint.rotation;
                return;
            }

            if (target > 0 && Session != null && Session.IsValidSector(target))
            {
                position = Session.GetSectorCenter(target).ToVector3();
                Vector3 from = motherShip != null ? motherShip.transform.position : Vector3.zero;
                Vector3 away = position - from;
                away.y = 0f;
                rotation = away.sqrMagnitude > 1f ? Quaternion.LookRotation(away.normalized, Vector3.up) : Quaternion.identity;
                return;
            }

            if (fieldDock != null)
            {
                position = fieldDock.position;
                rotation = fieldDock.rotation;
            }
            else
            {
                position = Vector3.zero;
                rotation = Quaternion.identity;
            }
        }

        /// <summary>Sector whose space contains a position: far sectors first, then the landing zone; -1 outside.</summary>
        public int FindSector(Vector3 position)
        {
            if (Session == null)
            {
                return -1;
            }

            var p = position.ToFloat3();
            for (int k = 1; k < Session.SectorCount; k++)
            {
                if (Session.GetSectorLayout(k).DistanceToBounds(p) <= 0f)
                {
                    return k;
                }
            }

            Vector3 centre = fieldDock != null ? fieldDock.position : Vector3.zero;
            return Vector3.Distance(position, centre) <= Session.Balance.Field.OuterRadius + 30f ? 0 : -1;
        }

        /// <summary>
        /// The pose written to the save. During the autopilot the capsule is saved at its
        /// destination, so the player is saved in the seat as it will be after docking.
        /// </summary>
        private PlayerPose PoseForSave()
        {
            if (!_traveling || capsule == null || capsule.Seat == null)
            {
                return player.GetPose();
            }

            Vector3 seatLocal = capsule.transform.InverseTransformPoint(capsule.Seat.position);
            Vector3 seatAtDestination = _toPosition + _toRotation * seatLocal;
            float relativeYaw = Mathf.DeltaAngle(capsule.transform.eulerAngles.y, player.Look.Yaw);
            return new PlayerPose(seatAtDestination.ToFloat3(), _toRotation.eulerAngles.y + relativeYaw, player.Look.Pitch);
        }

        // ---------------------------------------------------------------- session events

        /// <summary>The visual of a piece: explicit (landing zone, wreck parts) or streamed near the player.</summary>
        public DebrisPiece FindPiece(int id)
        {
            var piece = debrisField != null ? debrisField.Get(id) : null;
            if (piece == null && streamer != null)
            {
                piece = streamer.Get(id);
            }

            return piece;
        }

        private void OnDebrisCollected(int id)
        {
            var piece = FindPiece(id);
            if (piece != null)
            {
                piece.PlayCollected(player != null ? player.Head : null, config.CollectFlightSeconds);
            }

            // M14: mass collection (gravity collector, net, dense clusters) takes dozens of pieces a second; one pickup
            // sound per 70 ms, a little louder for a bigger burst, instead of dozens of overlapping clicks
            float now = Time.unscaledTime;
            bool sameBurst = now - _lastPickup < 0.6f;
            _collectBurst = sameBurst ? _collectBurst + 1 : 1;
            long u = Session != null && Session.Ledger.IsValidId(id) ? Session.Ledger.GetUnits(id) : 0;
            _collectBurstUnits = sameBurst ? _collectBurstUnits + u : u;
            _lastPickup = now;
            if (now - _lastPickupSound >= 0.07f)
            {
                _lastPickupSound = now;
                PlaySound(SfxKind.Pickup, Mathf.Min(0.3f, 0.02f * (_collectBurst - 1)));
            }
        }

        private float _lastPickupSound = -1f;
        private float _lastPickup = -10f;
        private int _collectBurst;
        private long _collectBurstUnits;

        /// <summary>M14: pieces collected in the current burst (it ends after 0.6 s without a pickup; shown a while longer).</summary>
        public int CollectBurst => Time.unscaledTime - _lastPickup < 1.6f ? _collectBurst : 0;

        /// <summary>M14: units collected in the current burst.</summary>
        public long CollectBurstUnits => Time.unscaledTime - _lastPickup < 1.6f ? _collectBurstUnits : 0;

        /// <summary>M14: 1 right after a pickup, fading to 0 once the burst is over (HUD counter).</summary>
        public float CollectBurstAlpha => Mathf.Clamp01(1.6f - (Time.unscaledTime - _lastPickup));

        private void OnDebrisRecycled(RecycleResult result)
        {
            PostMessage(UiText.Recycled(result), false);
            Play(SfxKind.Recycle);
            SaveNow();
        }

        private void OnPlayerDied(IReadOnlyList<int> returnedIds)
        {
            ClosePdaQuietly(); // M16: never leave the slowed clock behind after a death
            if (debrisField != null)
            {
                foreach (int id in returnedIds)
                {
                    var piece = debrisField.Get(id);
                    if (piece != null)
                    {
                        piece.ResetToHome();
                    }
                }
            }

            if (streamer != null)
            {
                streamer.OnReturned(returnedIds);
            }

            RespawnPlayer();
            PostMessage(Session.LastDeathCause == DeathCause.Radiation ? UiText.RespawnedRadiation : UiText.Respawned, true, 7f, critical: true);
            Play(SfxKind.Death);
            SaveNow();
        }

        private void OnUpgradePurchased(UpgradeDefinition upgrade)
        {
            PostMessage(UiText.Purchased(upgrade.DisplayName), true);
            if (upgrade.Effect == UpgradeEffectKind.DroneCount)
            {
                PostMessage(UiText.DronesBought(Session.DroneCount), false, 6f);
            }

            Play(SfxKind.Purchase);
            SaveNow();
        }

        private CapsuleHatch _hatch;

        /// <summary>A12: the capsule's side pressure hatch.</summary>
        public CapsuleHatch Hatch => _hatch;

        private CapsuleStageArt _stageArt;

        /// <summary>Art V1 wave C: the capsule stage kits (null without art).</summary>
        public CapsuleStageArt StageArt => _stageArt;

        private ShipStageArt _shipStageArt;

        /// <summary>Full pass B: the mother ship stage kits (null without them).</summary>
        public ShipStageArt ShipStageArt => _shipStageArt;

        /// <summary>
        /// A12 save compatibility: the capsule's entrance moved from the back to the side, and the capsule now docks
        /// side-on. A saved position that was inside the cabin of the OLD docking pose, or that now overlaps solid
        /// geometry, is replaced by the capsule's spawn point (inside the cabin, with air).
        /// </summary>
        public bool PoseNeedsRescue(Vector3 position)
        {
            if (OxygenZone.FindContaining(position) != null)
            {
                return false; // inside a vessel with air: fine as it is
            }

            if (capsule != null && CapsulePlace == ShipDestination && motherShip != null)
            {
                var oldDock = Matrix4x4.TRS(motherShip.transform.TransformPoint(PrototypeWorldBuilder.LegacyShipDockLocal),
                    motherShip.transform.rotation * Quaternion.Euler(0f, 180f, 0f), Vector3.one);
                if (CapsuleHatch.InsideCabin(oldDock.inverse.MultiplyPoint3x4(position)))
                {
                    return true;
                }
            }

            Physics.SyncTransforms();
            float half = PlayerController.BodyHeight * 0.5f - PlayerController.BodyRadius;
            return Physics.CheckCapsule(position + Vector3.up * half, position - Vector3.up * half, PlayerController.BodyRadius * 0.9f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Components added in M5+ that older generated scenes do not have yet.</summary>
        private void EnsureRuntimeHelpers()
        {
            // Art pass: dress vessels of scenes generated before the art existed (no-op when already dressed).
            ArtDressing.DressCapsule(capsule != null ? capsule.transform : null);
            ArtDressing.DressShip(motherShip != null ? motherShip.transform : null);
            // Art V1 wave C: capsule development stage kits (visual only, follows GameSession.CapsuleStage)
            _stageArt = CapsuleStageArt.Install(capsule != null ? capsule.transform : null, this);
            // full pass B: the mother ship's stage kits (visual only, follows GameSession.MothershipStage)
            _shipStageArt = ShipStageArt.Install(motherShip != null ? motherShip.transform : null, this);
            // full pass C: the processing bay under the ship (proposal; equipment appears per installed module)
            ProcessingBayView.Install(motherShip != null ? motherShip.transform : null, this);
            // full pass C: recorded footsteps while walking under the ship's artificial gravity; room acoustics
            Footsteps.Install(player, sfx);
            SfxCompareBoard.Install(sfx); // only with -sc-sfx-ab (the owner's listening board)
            RoomAcoustics.Install(capsule != null ? capsule.transform : null, motherShip != null ? motherShip.transform : null);
            // A12: side hatch (converts the walls of older scenes) and the side-on docking pose at the ship
            _hatch = CapsuleHatch.Install(capsule, this);
            if (motherShip != null && motherShip.DockPoint != null)
            {
                motherShip.DockPoint.localPosition = PrototypeWorldBuilder.ShipDockLocal;
                motherShip.DockPoint.localRotation = PrototypeWorldBuilder.ShipDockRotation;
            }
            if (_environmentArt == null)
            {
                _environmentArt = new GameObject("EnvironmentArt").AddComponent<EnvironmentArt>();
                _environmentArt.transform.SetParent(transform, false);
            }

            _environmentArt.Bind(this);
            if (_highlighter == null)
            {
                _highlighter = new GameObject("DebrisHighlighter").AddComponent<DebrisHighlighter>();
                _highlighter.transform.SetParent(transform, false);
            }

            _highlighter.Bind(this);
            if (ArtFx.Instance == null)
            {
                ArtFx.Create(transform, this);
            }

            if (_graphics == null)
            {
                _graphics = new GameObject("GraphicsPresets").AddComponent<GraphicsPresets>();
                _graphics.transform.SetParent(transform, false);
            }

            _graphics.Bind(this);
            if (drones == null)
            {
                drones = new GameObject("DroneSwarm").AddComponent<DroneSwarm>();
                drones.transform.SetParent(transform, false);
            }

            drones.Bind(this);
            if (hazards == null)
            {
                hazards = new GameObject("HazardView").AddComponent<HazardView>();
                hazards.transform.SetParent(transform, false);
            }

            hazards.Bind(this);
            if (_storyView == null)
            {
                _storyView = new GameObject("StoryView").AddComponent<StoryView>();
                _storyView.transform.SetParent(transform, false);
            }

            _storyView.Bind(this);
            if (_music == null)
            {
                _music = new GameObject("AmbientMusic").AddComponent<AmbientMusic>();
                _music.transform.SetParent(transform, false);
                _music.SetVolume(GameSettings.MusicVolume);
            }

            _music.Bind(this);
            if (_perf == null)
            {
                _perf = new GameObject("PerfMonitor").AddComponent<PerfMonitor>();
                _perf.transform.SetParent(transform, false);
            }

            if (_platform == null)
            {
                _platform = new GameObject("PlatformBridge").AddComponent<PlatformBridge>();
                _platform.transform.SetParent(transform, false);
            }

            _platform.Bind(this);
            EnsureM12Helpers();
        }

        // ---------------------------------------------------------------- M7 story

        /// <summary>
        /// Loads Resources/Story/story_ru.txt (or story_en.txt) once per language. Errors are logged; an English
        /// file that is missing or broken falls back to Russian, a broken Russian file runs the game without a story.
        /// </summary>
        /// <summary>M11: a story condition naming a sector or upgrade the config lacks is logged once per text.</summary>
        private static void WarnAboutUnknownStoryIds(StoryDatabase db, GameBalance balance)
        {
            if (!StoryIdsChecked.Add(db))
            {
                return;
            }

            var sectors = new HashSet<string>();
            foreach (var x in balance.Sectors)
            {
                sectors.Add(x.Id);
            }

            var upgrades = new HashSet<string>();
            foreach (var u in balance.Upgrades)
            {
                upgrades.Add(u.Id);
            }

            foreach (string problem in db.FindUnknownConfigIds(sectors, upgrades))
            {
                Debug.LogWarning("[SpaceCleaner] Story: " + problem + " This message or ending can never come.");
            }
        }

        private static readonly HashSet<StoryDatabase> StoryIdsChecked = new HashSet<StoryDatabase>();

        private static StoryDatabase LoadStoryDatabase(GameLanguage language)
        {
            if (StoryDatabases.TryGetValue(language, out var cached))
            {
                return cached;
            }

            StoryDatabase db = null;
            string path = StoryResourcePath(language);
            var asset = Resources.Load<TextAsset>(path);
            if (asset == null)
            {
                Debug.LogWarning("[SpaceCleaner] Story file not found: Resources/" + path);
            }
            else
            {
                var errors = new List<string>();
                db = StoryDatabase.Parse(asset.text, errors);
                foreach (string e in errors)
                {
                    Debug.LogError("[SpaceCleaner] Story (" + path + "): " + e);
                }

                if (errors.Count > 0)
                {
                    db = null;
                }
            }

            if (db == null && language != GameLanguage.Russian)
            {
                db = LoadStoryDatabase(GameLanguage.Russian);
            }

            StoryDatabases[language] = db;
            return db;
        }

        /// <summary>Resource path of the story text (without extension).</summary>
        public static string StoryResourcePath(GameLanguage language) => language == GameLanguage.English ? "Story/story_en" : "Story/story_ru";

        /// <summary>
        /// M8: applies the settings (volume, field of view, language). Called at start and whenever a setting changes.
        /// A language switch renames the config items and reloads the story texts; the story progress stays.
        /// </summary>
        public void ApplySettings()
        {
            AudioListener.volume = GameSettings.MasterVolume;
            if (sfx != null)
            {
                sfx.SetVolumeScale(GameSettings.EffectsVolume);
            }

            if (_music != null)
            {
                _music.SetVolume(GameSettings.MusicVolume);
            }

            if (player != null && player.Head != null)
            {
                var cam = player.Head.GetComponent<Camera>();
                if (cam != null)
                {
                    cam.fieldOfView = GameSettings.FieldOfView;
                }
            }

            var language = GameSettings.Language;
            if (Session != null && language != _appliedLanguage)
            {
                ApplyLanguage(language);
            }
        }

        private void ApplyLanguage(GameLanguage language)
        {
            _appliedLanguage = language;
            LocalizedNames.Apply(Session.Balance, _originalNames, language);
            if (Story != null)
            {
                Story.MessageDelivered -= OnStoryMessage;
            }

            var db = LoadStoryDatabase(language);
            Story = db != null ? new StoryDirector(Session, db) : null;
            if (Story != null)
            {
                Story.MessageDelivered += OnStoryMessage;
                WarnAboutUnknownStoryIds(db, Session.Balance);
            }

            streamer?.MarkFarDirty();
        }

        public void SetJournalOpen(bool open)
        {
            bool was = JournalOpen;
            JournalOpen = open && !IsPaused && Session != null && Story != null && !EndingOpen;
            if (JournalOpen)
            {
                InventoryOpen = false;
                ShopOpen = false;
                NavigationOpen = false;
            }

            if (JournalOpen != was)
            {
                Play(SfxKind.Click);
            }

            ApplyTimeScale();
            UpdateInputMode();
        }

        private void CloseJournalQuietly()
        {
            if (JournalOpen)
            {
                JournalOpen = false;
                ApplyTimeScale();
            }
        }

        private void TickStory(float dt)
        {
            if (Story == null)
            {
                return;
            }

            _storyTimer -= dt;
            if (_storyTimer <= 0f)
            {
                _storyTimer = 1f;
                Story.Update();
            }
        }

        private void OnStoryMessage(StoryMessage message)
        {
            PostMessage(UiText.StoryIncoming(message, Story.PendingChoice != null), true, 7f);
            Play(AudioMix.StoryArrival(message.Channel));
        }

        /// <summary>Marks a journal entry as read (when the player opens it).</summary>
        public void MarkStoryRead(string messageId) => Story?.MarkRead(messageId);

        /// <summary>Answers a story message from the journal; saves right away (a choice is final).</summary>
        public bool ChooseStoryOption(string messageId, string optionId)
        {
            if (Story == null || !Story.Choose(messageId, optionId))
            {
                Play(SfxKind.Denied);
                return false;
            }

            Play(SfxKind.Purchase);
            SaveNow();
            return true;
        }

        /// <summary>Takes a black box (called by <see cref="BlackBox"/>).</summary>
        public void CollectBlackBox(string secretId)
        {
            if (Story == null)
            {
                return;
            }

            var message = Story.FindSecret(secretId);
            if (message == null)
            {
                return;
            }

            PostMessage(UiText.BlackBoxFound(Story.SecretsFound, Story.SecretsTotal), true, 6f);
            Play(SfxKind.BlackBox);
            _storyView?.Refresh();
            SaveNow();
        }

        /// <summary>
        /// "Return to Earth" (ship terminal, enough fuel): shows the ending the player earned. The game goes on
        /// afterwards, so the remaining sectors, secrets and other endings stay reachable.
        /// </summary>
        public bool ReturnHome()
        {
            if (Story == null || !Story.CanReturnHome || EndingOpen || _traveling)
            {
                Play(SfxKind.Denied);
                return false;
            }

            var ending = Story.EvaluateEnding();
            if (ending == null)
            {
                return false;
            }

            ShopOpen = false;
            NavigationOpen = false;
            InventoryOpen = false;
            JournalOpen = false;
            ShownEnding = ending;
            // M11: recorded when shown, before the save: closing the game on the ending screen used to lose it.
            Story.MarkEndingSeen(ending.Id);
            Play(SfxKind.Ending);
            SaveNow();
            ApplyTimeScale();
            UpdateInputMode();
            return true;
        }

        /// <summary>QA capture only: shows an ending screen as it is (nothing is recorded or saved).</summary>
        public void DebugShowEnding(StoryEnding ending)
        {
            ShownEnding = ending;
            ApplyTimeScale();
            UpdateInputMode();
        }

        /// <summary>QA capture only: hides an ending shown by <see cref="DebugShowEnding"/> without recording it.</summary>
        public void DebugHideEnding()
        {
            ShownEnding = null;
            ApplyTimeScale();
            UpdateInputMode();
        }

        /// <summary>Closes the ending screen and lets the player keep cleaning (the ending was recorded when shown).</summary>
        public void CloseEnding()
        {
            if (ShownEnding == null)
            {
                return;
            }

            Story?.MarkEndingSeen(ShownEnding.Id);
            ShownEnding = null;
            ApplyTimeScale();
            UpdateInputMode();
            SaveNow();
        }

        /// <summary>Plays a one-shot sound (used by runtime helpers such as <see cref="HazardView"/>).</summary>
        public void PlaySound(SfxKind kind) => Play(kind);

        private StormPhase _lastStormPhase;
        private int _lastStormSector = -2;
        private int _lastDarkSector = -2;
        private float _radiationAlarmTimer;

        /// <summary>M6: warnings about streams, radiation and darkness in the sector the player is in.</summary>
        private void TickHazardMessages()
        {
            int sector = CurrentSector;
            var storm = Session.GetStormState(sector);
            if (sector != _lastStormSector)
            {
                _lastStormSector = sector;
                _lastStormPhase = storm.Phase;
                var def = Session.GetSectorHazards(sector);
                if (def != null && (def.RadiationPerSecond > 0 || def.HasStorms))
                {
                    PostMessage(UiText.SectorHazards(def), false, 7f);
                }
            }
            else if (storm.Phase != _lastStormPhase)
            {
                _lastStormPhase = storm.Phase;
                if (storm.Phase == StormPhase.Warning)
                {
                    PostMessage(UiText.StormWarning(storm.SecondsLeft), true, 6f);
                    Play(SfxKind.StormAlarm);
                }
                else if (storm.Phase == StormPhase.Active)
                {
                    PostMessage(UiText.StormStarted, true, 5f);
                }
                else
                {
                    PostMessage(UiText.StormEnded, false, 4f);
                }
            }

            if (Session.GetDarkness(sector) >= 0.5f && sector != _lastDarkSector)
            {
                _lastDarkSector = sector;
                if (flashlight != null && !flashlight.IsOn)
                {
                    PostMessage(UiText.DarkSector, false, 6f);
                }
            }
            else if (Session.GetDarkness(sector) < 0.5f)
            {
                _lastDarkSector = -2;
            }

            _radiationAlarmTimer -= Time.deltaTime;
            if (Session.RadiationWarning && !PlayerInOxygenZone && _radiationAlarmTimer <= 0f)
            {
                _radiationAlarmTimer = 6f;
                PostMessage(UiText.RadiationWarning(Session.RadiationDose), true, 4f);
                Play(SfxKind.Warning);
            }
        }

        private void OnDronePickedUp(int drone, int id)
        {
            var piece = FindPiece(id);
            if (piece != null)
            {
                piece.PlayCollected(drones != null ? drones.GetDroneTransform(drone) : null, 0.35f);
            }
            else
            {
                // M11: the piece was only drawn by the far ring (tier-3 drones reach past the near ring):
                // redraw it, or the taken piece keeps floating until the player moves 10 m.
                streamer?.MarkFarDirty();
            }
        }

        private void OnDroneDelivered(DroneDelivery delivery)
        {
            // Quiet: drones deliver often. Only a soft click when the player is near the capsule.
            if (sfx != null && player != null && capsule != null
                && (player.transform.position - capsule.transform.position).sqrMagnitude < 30f * 30f)
            {
                sfx.Play(SfxKind.Click);
            }
        }

        private void OnWreckPartCut(WreckCutResult result)
        {
            // The attached copy is replaced by the real piece of debris, which drifts out from the same spot.
            var attached = wreckField != null ? wreckField.GetAttachedPart(result.WreckId, result.PointIndex) : null;
            if (debrisField != null)
            {
                foreach (int id in result.ReleasedIds)
                {
                    var piece = debrisField.Get(id);
                    if (piece == null)
                    {
                        continue;
                    }

                    bool isPart = attached != null && id == Session.Wrecks[result.WreckId].PartChunkId(result.PointIndex);
                    if (isPart)
                    {
                        piece.PlayReleased(attached.transform.position, attached.transform.rotation, 0.9f);
                    }
                    else
                    {
                        piece.ResetToHome();
                    }
                }
            }

            if (wreckField != null)
            {
                wreckField.OnPartCut(result);
            }

            var type = Session.GetWreckType(result.WreckId);
            if (result.WreckDestroyed)
            {
                PostMessage(UiText.WreckDismantled(type != null ? type.DisplayName : UiText.WreckGeneric), true, 5f);
                Play(SfxKind.WreckBreak);
            }
            else
            {
                int partId = Session.Wrecks[result.WreckId].PartChunkId(result.PointIndex);
                PostMessage(UiText.PartCutOff(GetDebrisDisplayName(partId)), false, 3f);
                Play(SfxKind.CutDone);
            }

            SaveNow();
        }

        private void OnSectorUnlocked(int sector)
        {
            PostMessage(UiText.SectorUnlocked(Session.GetSectorName(sector)), true, 8f);
            Play(SfxKind.Purchase);
            streamer?.MarkFarDirty();
            SaveNow();
        }

        private void OnToolSelected(ToolKind tool)
        {
            PostMessage(UiText.ToolInHand(tool), false, 2f);
            Play(SfxKind.Click);
        }

        private void OnOxygenStatusChanged(OxygenStatus status)
        {
            if (status == OxygenStatus.Warning)
            {
                PostMessage(UiText.OxygenWarning, true);
                Play(SfxKind.Warning);
            }
            else if (status == OxygenStatus.Critical)
            {
                PostMessage(UiText.OxygenCritical, true);
                Play(SfxKind.Warning);
            }
        }

        // ---------------------------------------------------------------- helpers

        private void TickOxygenAlarm(float dt)
        {
            if (Session.Oxygen.Status != OxygenStatus.Critical || PlayerInOxygenZone)
            {
                _warningBeepTimer = 0f;
                return;
            }

            _warningBeepTimer -= dt;
            if (_warningBeepTimer <= 0f)
            {
                Play(SfxKind.Warning);
                _warningBeepTimer = 2f;
            }
        }

        private void RespawnPlayer()
        {
            if (player == null)
            {
                return;
            }

            var spawn = SpawnPoint;
            Vector3 pos = spawn != null ? spawn.position : Vector3.zero;
            float yaw = spawn != null ? spawn.eulerAngles.y : 0f;
            player.Teleport(pos, yaw, 0f);
            CurrentOxygenZone = OxygenZone.FindContaining(pos);
        }

        private void UpdateInputMode()
        {
            if (input != null)
            {
                input.SetGameplayEnabled(!IsPaused && !DebugOpen && !ShopOpen && !NavigationOpen && !JournalOpen && !EndingOpen && !TitleOpen && !MapOpen && !ResearchOpen
                                         && !EquipmentOpen && !PdaOpen && !IntroOpen);
            }
        }

        private void Play(SfxKind kind)
        {
            if (sfx != null)
            {
                sfx.Play(kind);
            }
        }

        private void Unsubscribe()
        {
            if (Session == null)
            {
                return;
            }

            UnsubscribeIndustry(); // M13
            Session.DebrisCollected -= OnDebrisCollected;
            Session.DebrisRecycled -= OnDebrisRecycled;
            Session.PlayerDied -= OnPlayerDied;
            Session.UpgradePurchased -= OnUpgradePurchased;
            Session.OxygenStatusChanged -= OnOxygenStatusChanged;
            Session.WreckPartCut -= OnWreckPartCut;
            Session.ToolSelected -= OnToolSelected;
            Session.SectorUnlocked -= OnSectorUnlocked;
            Session.DronePickedUp -= OnDronePickedUp;
            Session.DroneDelivered -= OnDroneDelivered;
            Session.ResearchCompleted -= OnResearchCompleted;
            Session.ComponentsFound -= OnComponentsFound;
            if (Story != null)
            {
                Story.MessageDelivered -= OnStoryMessage;
            }
        }
    }
}
