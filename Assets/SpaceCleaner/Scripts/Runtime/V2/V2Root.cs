using System.Collections.Generic;
using System.IO;
using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    /// <summary>
    /// Composition root of the V2 game in Unity. All rules (objects, rewards, fuel, purchases, drones, containers, victory) live in
    /// SpaceCleaner.Core.V2 and are tested without Unity; this class feeds them player actions and the clock, owns the
    /// presentation-only state (oxygen in the suit, pulls in flight, the tutorial) and saves to the V2.4 profile.
    /// It never reads or writes the legacy save, and never writes the save file of an earlier version.
    /// </summary>
    public sealed partial class V2Root : MonoBehaviour
    {
        public const int PlayerOwner = 1;
        public const int GravityContainerId = V2Game.GravityContainerId;
        public const int GravitonContainerId = V2Game.GravitonContainerId;
        public const float AutosaveSeconds = 60f;

        /// <summary>QA only (set by V2QaMode after its checks): the V2 profile goes to an isolated folder.</summary>
        public static string SaveDirectoryOverride;

        /// <summary>QA only: the seed of a new run (normal play derives a new seed for every run).</summary>
        public static ulong? SeedOverride;

        /// <summary>QA only (V2.3 layer study, <c>-sc-v2-layers</c>): size-layer variant A/B/C of a new run, or "V2.2" for layout 1.</summary>
        public static string QaLayerVariant;

        /// <summary>The field of a run: its own layout version (a V2.2 save keeps layout 1), or the QA study variant of a new run.</summary>
        private static V2FieldConfig FieldConfigFor(V2Game game)
        {
            if (QaLayerVariant == "V2.2" && game.PlaySeconds <= 0)
            {
                game.LayoutVersion = 1;
            }

            var cfg = V2FieldConfig.For(game.LayoutVersion);
            if (QaLayerVariant != null && QaLayerVariant != "V2.2" && cfg.LayoutVersion >= 2)
            {
                cfg.Layers = V2SizeLayer.Variant(QaLayerVariant);
            }

            return cfg;
        }

        /// <summary>QA and tests: skip the title screen.</summary>
        public static bool SkipTitle;

        public static V2Root Active { get; private set; }

        [SerializeField] private SpaceCleanerConfig config;
        [SerializeField] private PlayerController player;
        [SerializeField] private PlayerInputHub input;
        [SerializeField] private ProceduralSfx sfx;
        [SerializeField] private Flashlight flashlight;
        [SerializeField] private V2FieldView fieldView;
        [SerializeField] private V2FurnaceIntake furnace;
        [SerializeField] private Transform spawnPoint;

        public V2Game Game { get; private set; }
        public V2FieldLayout Field { get; private set; }
        public V2DroneFleet Fleet { get; private set; }
        public V2Relay Relay { get; private set; }
        public V2ContainerField Containers { get; private set; }
        public OxygenTank Oxygen { get; private set; }
        public PlayerController Player => player;
        public PlayerInputHub Input => input;
        public V2FieldView FieldView => fieldView;
        public V2FurnaceIntake Furnace => furnace;
        public Camera ViewCamera { get; private set; }
        public bool FieldVisible { get; set; } = true;
        public GameBalance Balance { get; private set; }
        public V2Tutorial Tutorial { get; } = new V2Tutorial();

        /// <summary>The last objects after 95 % (markers, where everything left is).</summary>
        public V2Remaining Remaining { get; private set; }

        private static string NormalSaveDirectory => SaveDirectoryOverride ?? Path.Combine(Application.persistentDataPath, "V2");

        /// <summary>A run touched by the developer menu has its own folder, so the player's save is never overwritten by it.</summary>
        public string SaveDirectory => DevRun ? DevSaveDirectory : NormalSaveDirectory;

        // ---- the player's holds (piece ids in the ledger): backpack = Carried by the player; tool holds = InContainer
        private readonly List<int> _backpack = new List<int>();
        private readonly List<int> _gravity = new List<int>();
        private readonly List<int> _graviton = new List<int>();
        public IReadOnlyList<int> Backpack => _backpack;
        public int BackpackCount => _backpack.Count;
        public int BackpackCapacity => (int)Game.Stats[V2Stat.BackpackCap];
        public int BackpackFree => System.Math.Max(0, BackpackCapacity - _backpack.Count);
        /// <summary>Load of the collector's own container in a run saved before v2.4.3 (it only gets emptied: the collector fills the backpack now).</summary>
        public int GravityCount => _gravity.Count;
        /// <summary>How many objects the gravity collector pulls at the same time.</summary>
        public int GravityMaxPulled => (int)Game.Stats[V2Stat.GravityMaxPulled];
        public int GravitonCount => _graviton.Count;
        public int GravitonCapacity => (int)Game.Stats[V2Stat.GravitonCapacity];

        /// <summary>Everything the player carries right now (backpack, tool holds and the towed container).</summary>
        public int CarriedTotal => _backpack.Count + _gravity.Count + _graviton.Count + (TowedContainer != null ? TowedContainer.Count : 0);

        /// <summary>Free room for objects the hands and the nets take: the backpack, then the towed container.</summary>
        public int PickupRoom => BackpackFree + TowedFree;

        public V2StorageContainer TowedContainer => Containers?.Towed;
        public int TowedFree => TowedContainer != null && Containers != null ? Containers.Free(TowedContainer) : 0;

        // ---- legacy split pieces (V2.1 saves only; a V2.2 run never cuts): kept so the view code stays uniform
        private static readonly HashSet<int> NoLoose = new HashSet<int>();
        public IReadOnlyCollection<int> LooseVisible => NoLoose;

        // ---- run statistics the result screen needs (manual vs automated share by original object; persisted by the Core save)
        public int ManualOriginalsBurned => Game.ManualOriginalsBurned;
        public int AutomatedOriginalsBurned => Game.AutomatedOriginalsBurned;
        private readonly List<int> _unloadBatch = new List<int>();
        private readonly List<int> _unloadRejected = new List<int>();

        /// <summary>Aggregated furnace event of the last delivery burst (presentation: one flash/sound per burst, not per piece).</summary>
        public int LastBurstPieces { get; private set; }

        // ---- UI state
        public bool TitleOpen { get; private set; }
        public bool Paused { get; private set; }
        public bool ShopOpen { get; private set; }
        /// <summary>The wrist computer (PDA) is raised and shows the state of the run and the statistics.</summary>
        public bool StatsOpen { get; private set; }
        public bool ResultOpen { get; private set; }

        /// <summary>The settings screen (opened from the title or the pause menu, drawn above them).</summary>
        public bool SettingsOpen { get; private set; }
        /// <summary>The flight home or the opening scene.</summary>
        public bool CutsceneRunning => (_cutscene != null && _cutscene.Running) || (_intro != null && _intro.Running);
        public bool IsModalOpen => TitleOpen || Paused || ShopOpen || StatsOpen || ResultOpen || SettingsOpen || DevMenuOpen || MapOpen || Flying || CutsceneRunning;
        public bool PlayerInAir { get; private set; }
        public V2Tool SelectedTool { get; private set; }
        public string LastSaveError { get; private set; }

        /// <summary>Set when a V2.1 save exists beside the V2.2 profile (it is never read or written; the HUD says so once).</summary>
        public bool OldProfileKept { get; private set; }

        // ---- aim
        public int AimPiece { get; private set; } = -1;
        public float AimDistance { get; private set; }
        public IV2Interactable AimInteractable { get; private set; }

        // ---- reward ticker (HUD)
        public long TickerCreditsCents { get; private set; }
        public long TickerFuelMilli { get; private set; }
        public float TickerAge { get; private set; } = 99f;
        public V2Rare LastRare { get; private set; }
        public float LastRareAge { get; private set; } = 99f;

        /// <summary>Pieces the player took this frame (presentation: hand grab animation, pickup sound).</summary>
        public int PickedThisFrame { get; private set; }

        private readonly V2Messages _messages = new V2Messages();
        public V2Messages Messages => _messages;

        private V2Cutscene _cutscene;
        private V2IntroCutscene _intro;
        private float _recycleSoundGate;
        private bool _tankFullAnnounced;
        private float _autosave;
        private bool _wasDepletedWarned;

        public void Setup(SpaceCleanerConfig cfg, PlayerController controller, PlayerInputHub inputHub, ProceduralSfx sounds, Flashlight lamp,
            V2FieldView view, V2FurnaceIntake furnaceIntake, Transform spawn, V2Cutscene cutscene)
        {
            config = cfg;
            player = controller;
            input = inputHub;
            sfx = sounds;
            flashlight = lamp;
            fieldView = view;
            furnace = furnaceIntake;
            spawnPoint = spawn;
            _cutscene = cutscene;
        }

        private void Awake()
        {
            Active = this;
            if (config == null)
            {
                config = SpaceCleanerConfig.CreateDefault();
            }

            Balance = config.Balance ?? SpaceCleanerConfig.CreateDefault().Balance;
            ViewCamera = player != null ? player.Head.GetComponent<Camera>() : Camera.main;
            ArtLibrary.RegisterDebrisTypes(V2FieldView.LegacyTypeIds);
            if (_cutscene == null)
            {
                _cutscene = GetComponent<V2Cutscene>();
            }

            _intro = GetComponent<V2IntroCutscene>();

            OldProfileKept = File.Exists(Path.Combine(SaveDirectory, V2SaveStore.V21FileName));
            V2Game game = null;
            if (V2SaveStore.TryLoad(SaveDirectory, out var data, out string loadError))
            {
                game = V2Game.TryRestore(data, out string why);
                if (game == null)
                {
                    string copy = V2SaveStore.TryKeepRefusedCopy(SaveDirectory, "restore");
                    Debug.LogWarning("[V2] save refused: " + why + " (an exact copy is kept as " + copy + "; a new run starts)");
                    _messages.Post(V2Text.SaveRefused, true);
                }
            }
            else if (!string.IsNullOrEmpty(loadError) && File.Exists(Path.Combine(SaveDirectory, V2SaveStore.DefaultFileName)))
            {
                string copy = V2SaveStore.TryKeepRefusedCopy(SaveDirectory, "unreadable");
                Debug.LogWarning("[V2] save unreadable: " + loadError + " (an exact copy is kept as " + copy + ")");
                _messages.Post(V2Text.SaveRefused, true);
            }

            // No V2.4 save yet but a run of an earlier version exists (the newest first): continue it. The old file is only read; the
            // converted run keeps its own IDs and layout, so no debris moves, and is saved to the V2.4 profile from now on.
            if (game == null && string.Equals(loadError, "no save", System.StringComparison.Ordinal))
            {
                foreach (string name in new[] { V2SaveStore.V23FileName, V2SaveStore.V22FileName })
                {
                    if (game != null || !V2SaveStore.TryLoad(SaveDirectory, out var earlier, out _, name))
                    {
                        continue;
                    }

                    game = V2Game.TryRestore(earlier, out string whyOld);
                    if (game != null)
                    {
                        ContinuedFromEarlier = true;
                        _messages.Post(V2Text.ContinuedEarlier(game.LegacyRefundCents / 100), false, 16f);
                    }
                    else
                    {
                        Debug.LogWarning("[V2] the run in " + name + " could not be continued: " + whyOld + " (its file is left untouched)");
                    }
                }
            }

            StartRun(game ?? NewGame(SeedOverride ?? NewSeed()), game != null);
            if (game == null && OldProfileKept)
            {
                _messages.Post(V2Text.OldProfileKept, false, 10f);
            }

            TitleOpen = !SkipTitle;
            GameSettings.Changed -= ApplySettings;
            GameSettings.Changed += ApplySettings;
            ApplySettings();
            ApplyTimeScale();
        }

        private AmbientMusic _music;

        /// <summary>The music follows the music volume of the settings.</summary>
        public void SetMusic(AmbientMusic music) => _music = music;

        private void OnDestroy()
        {
            GameSettings.Changed -= ApplySettings;
            if (Active == this)
            {
                Active = null;
                Time.timeScale = 1f;
            }

            if (Game != null)
            {
                Game.Ledger.VisibilityChanged = null;
                Field?.BindLedger(null);
            }
        }

        private static ulong NewSeed()
        {
            ulong t = (ulong)System.DateTime.UtcNow.Ticks;
            return t == 0 ? 1UL : t;
        }

        /// <summary>QA only (benchmarks 10k/50k, set by V2QaMode): scales every category of a NEW run. The real game is always 100 000.</summary>
        public static int? QaTotalCount;

        public static V2Game NewGame(ulong seed)
        {
            var cfg = V2WorldConfig.Default(seed, V2Balance.RareCount);
            if (QaTotalCount.HasValue && QaTotalCount.Value > 0 && QaTotalCount.Value != cfg.TotalCount)
            {
                Core.V2.Sim.V2EconomySim.ScaleWorld(cfg, QaTotalCount.Value);
            }

            return new V2Game(cfg);
        }

        /// <summary>Binds a run to the scene: field layout, equipment, drones, oxygen, the player's holds. A new run starts in the ship.</summary>
        public void StartRun(V2Game game, bool restored)
        {
            if (Game != null)
            {
                Game.Ledger.VisibilityChanged = null;
                Field?.BindLedger(null);
            }

            Game = game;
            BindMail();
            Slowdown.Reset();
            _later.Clear();
            Field = V2FieldLayout.Build(game.World, game.Specs, FieldConfigFor(game)); // an old save keeps its layout
            Field.SelectSector(game.CurrentSector);
            Field.BindLedger(game.Ledger);
            Containers = new V2ContainerField(game);
            Containers.ImportPlacements(game.ContainerPlacements);
            Containers.RebuildFromLedger();
            Fleet = new V2DroneFleet(game, Field, Containers);
            Fleet.Restore(game.DronePositions);
            Relay = new V2Relay(game, Field);
            ResetSectorState();
            _dronesCharged = game.DronesCharged;
            _droneNoticeIn = 0f;
            System.Array.Clear(_cooldowns, 0, _cooldowns.Length);
            Remaining = new V2Remaining(this);
            Oxygen = new OxygenTank(game.Stats[V2Stat.OxygenSec], Balance.OxygenWarningFraction, Balance.OxygenCriticalFraction);
            StopTools();
            RebuildHoldsFromLedger();
            game.ClearReceipts();
            _tankFullAnnounced = game.Tank.IsFull;
            game.Ledger.VisibilityChanged = OnVisibilityChanged;
            SelectedTool = V2Tool.Hands;
            ResultOpen = false;
            Tutorial.Restore(game.TutorialFlags);
            if (fieldView != null)
            {
                fieldView.Bind(this);
            }

            if (restored && game.PlayerPose != null && game.PlayerPose.Length >= 5 && player != null)
            {
                var p = game.PlayerPose;
                player.Teleport(new Vector3(p[0], p[1], p[2]), p[3], p[4]);
                if (game.OxygenSec > 0)
                {
                    Oxygen.SetCurrent(game.OxygenSec);
                }
                else
                {
                    Oxygen.FillToMax();
                }

                if (game.SelectedTool >= 0 && game.SelectedTool < V2ToolRules.ToolCount && Owns((V2Tool)game.SelectedTool))
                {
                    SelectedTool = (V2Tool)game.SelectedTool;
                }
            }
            else
            {
                RespawnInShip();
            }

            _autosave = AutosaveSeconds;
            if (!restored)
            {
                _messages.Post(V2Text.Welcome, false, 9f);
            }
        }

        /// <summary>After a load: the backpack and the tool holds are rebuilt from the ledger (the pieces never went back to the field).</summary>
        private void RebuildHoldsFromLedger()
        {
            _backpack.Clear();
            _gravity.Clear();
            _graviton.Clear();
            Game.Ledger.ForEachHeld((piece, st, owner) =>
            {
                if (st == V2PieceState.Carried && owner == PlayerOwner)
                {
                    _backpack.Add(piece);
                }
                else if (st == V2PieceState.InContainer && owner == -GravityContainerId)
                {
                    _gravity.Add(piece);
                }
                else if (st == V2PieceState.InContainer && owner == -GravitonContainerId)
                {
                    _graviton.Add(piece);
                }
            });
        }

        private void OnVisibilityChanged(int piece)
        {
            if (fieldView != null)
            {
                fieldView.OnPieceChanged(piece);
            }
        }

        /// <summary>Free in the field of the sector the ship is in (the other sectors are not here).</summary>
        public bool IsVisible(int piece) => Game.Ledger.IsInField(piece) && Field.InCurrentSector(Game.Ledger.RootOf(piece));

        /// <summary>World position of a free piece in the field (its cell).</summary>
        public Vector3 PositionOf(int piece)
        {
            int root = Game.Ledger.RootOf(piece);
            return V2Space.ToWorld(Field.X[root], Field.Y[root], Field.Z[root]);
        }

        public float RadiusOf(int piece) => Field.Radius[Game.Ledger.RootOf(piece)];

        public void RespawnInShip()
        {
            if (player != null && spawnPoint != null)
            {
                player.Teleport(spawnPoint.position, spawnPoint.eulerAngles.y, 0f);
            }

            Oxygen.FillToMax();
        }

        /// <summary>Applies the player's settings like V1: field of view, volumes; the jetpack speed follows the jetpack upgrade.</summary>
        public void ApplySettings()
        {
            if (Mail != null && _mailLanguage != GameSettings.Language)
            {
                BindMail();
            }

            AudioListener.volume = GameSettings.MasterVolume;
            if (sfx != null)
            {
                sfx.SetVolumeScale(GameSettings.EffectsVolume);
            }

            if (_music != null)
            {
                _music.SetVolume(GameSettings.MusicVolume);
            }

            if (ViewCamera != null)
            {
                ViewCamera.fieldOfView = GameSettings.FieldOfView;
            }
        }

        // ------------------------------------------------------------------ frame

        /// <summary>QA diagnostics: CPU time of the last V2Root.Update (ms).</summary>
        public static double LastUpdateMs { get; private set; }

        private readonly System.Diagnostics.Stopwatch _updateWatch = new System.Diagnostics.Stopwatch();

        private void Update()
        {
            if (Game == null)
            {
                return;
            }

            _updateWatch.Restart();
            UpdateFrame();
            LastUpdateMs = _updateWatch.Elapsed.TotalMilliseconds;
        }

        private void UpdateFrame()
        {
            HandleMenuKeys();
            TickSectorFlight(Time.unscaledDeltaTime);
            float dt = Time.deltaTime;
            PickedThisFrame = 0;
            if (CutsceneRunning)
            {
                return;
            }

            var frame = input != null ? input.Frame : default;
            bool gameplay = !IsModalOpen;
            if (input != null)
            {
                input.SetGameplayEnabled(gameplay);
            }

            if (player != null)
            {
                player.FlightSpeedMultiplier = (float)Game.Stats[V2Stat.JetpackSpeedK] * (DevFastFlight ? DevFlightFactor : 1f);
            }

            UpdateAim();
            if (gameplay)
            {
                HandleToolKeys(frame);
                if (frame.InteractPressed)
                {
                    if (AimInteractable != null && AimInteractable.CanInteract(this))
                    {
                        AimInteractable.Interact(this);
                    }
                    else if (!PlayerInAir)
                    {
                        HandClick(); // as in V1: E takes the aimed small object by hand, whatever tool is selected
                    }
                }

                TickTools(frame, dt);
            }
            else
            {
                StopTools();
            }

            // Nothing of the run passes behind the title. The clock alone does not guarantee it: in a build the first frame still
            // carries a deltaTime from before Awake stopped it, and a run with 0.02 s on it skipped the opening scene.
            if (dt > 0f && !TitleOpen)
            {
                TickOxygen(dt);
                Fleet.Tick(dt);
                TickDroneCharge(dt);
                SyncTowedContainer();
                TickFeel(dt);
                TickMail(dt);
                var before = Game.Endgame.State;
                Game.Advance(dt);
                if (before != V2EndState.Ready && Game.Endgame.State == V2EndState.Ready)
                {
                    _messages.Post(V2Text.ReadyToLaunch, true, 12f);
                }
            }

            ProcessReceipts();
            TickSectorNews();
            Tutorial.Tick(this, Time.unscaledDeltaTime);
            Remaining.Tick(Time.unscaledDeltaTime);

            _recycleSoundGate -= Time.unscaledDeltaTime;
            TickerAge += Time.unscaledDeltaTime;
            LastRareAge += Time.unscaledDeltaTime;
            _messages.Tick(Time.unscaledDeltaTime);
            _autosave -= dt;
            if (_autosave <= 0f)
            {
                _autosave = AutosaveSeconds;
                Save();
            }
        }

        private void HandleMenuKeys()
        {
            var frame = input != null ? input.Frame : default;
            if (SettingsOpen)
            {
                if (frame.PausePressed)
                {
                    var dm = DisplayManager.Instance;
                    if (dm != null && dm.Pending)
                    {
                        dm.Revert(); // Esc during the confirmation: back to the last good screen setup
                    }
                    else
                    {
                        SetSettingsOpen(false);
                    }
                }

                return;
            }

            if (TitleOpen || CutsceneRunning || Flying)
            {
                return;
            }

            if (MapOpen)
            {
                if (frame.PausePressed)
                {
                    SetMapOpen(false);
                }

                return;
            }

            if (DevMenuOpen)
            {
                if (frame.PausePressed)
                {
                    SetDevMenuOpen(false);
                }

                return;
            }

            if ((frame.InventoryPressed || frame.PdaPressed || (StatsOpen && frame.InventoryPressedInMenu)) && !ShopOpen && !Paused && !ResultOpen)
            {
                SetStatsOpen(!StatsOpen); // Tab, or Q as in V1: the PDA on the left wrist
                return;
            }

            if (!frame.PausePressed)
            {
                return;
            }

            if (ShopOpen)
            {
                SetShopOpen(false);
            }
            else if (StatsOpen)
            {
                SetStatsOpen(false);
            }
            else if (!ResultOpen)
            {
                SetPaused(!Paused);
            }
        }

        /// <summary>
        /// Owner, 30.12.2026: the oxygen sounds were far louder than the rest. Measured on the clips (loudest 400 ms): the alarm -17 LUFS and the
        /// blackout -20, pickups, the recycler and tools -26 to -31. These factors bring both to about -27.
        /// </summary>
        private const float OxygenWarningVolume = 0.32f;
        private const float DeathVolume = 0.5f;

        private void TickOxygen(float dt)
        {
            Oxygen.SetCapacity(Game.Stats[V2Stat.OxygenSec]);
            var head = player != null ? player.Head.position : Vector3.zero;
            bool inZone = OxygenZone.FindContaining(head) != null;
            PlayerInAir = inZone;
            if (inZone || DevEndlessOxygen)
            {
                Oxygen.Refill(dt, Balance.OxygenRefillPerSecond);
                _wasDepletedWarned = false;
            }
            else
            {
                Oxygen.Drain(dt, Balance.OxygenDrainPerSecond);
            }

            if (!_wasDepletedWarned && !inZone && Oxygen.Fraction <= Balance.OxygenWarningFraction)
            {
                _wasDepletedWarned = true;
                _messages.Post(V2Text.OxygenLow, true, 6f);
                Play(SfxKind.Warning, OxygenWarningVolume);
            }

            if (Oxygen.IsDepleted)
            {
                Die();
            }
        }

        /// <summary>Out of oxygen: the backpack and the tool holds drift back into the field (nothing is lost or paid), the player wakes in the ship.</summary>
        private void Die()
        {
            DropAll();
            RespawnInShip();
            Play(SfxKind.Death, DeathVolume);
            _messages.Post(V2Text.Died, true, 8f);
            Save();
        }

        private void DropAll()
        {
            StopTools();
            var l = Game.Ledger;
            foreach (int p in _backpack)
            {
                l.TryDrop(p, PlayerOwner);
            }

            foreach (int p in _gravity)
            {
                if (l.TryTakeFromContainer(p, GravityContainerId, PlayerOwner))
                {
                    l.TryDrop(p, PlayerOwner);
                }
            }

            foreach (int p in _graviton)
            {
                if (l.TryTakeFromContainer(p, GravitonContainerId, PlayerOwner))
                {
                    l.TryDrop(p, PlayerOwner);
                }
            }

            _backpack.Clear();
            _gravity.Clear();
            _graviton.Clear();
            // the towed container stays where the player was (anchored) with its load: nothing in it is lost
            var tow = TowedContainer;
            if (tow != null)
            {
                Containers.SetMode(tow, V2ContainerMode.Anchored);
            }
        }

        private bool _dronesCharged;
        private float _droneNoticeIn;

        /// <summary>One notice when the drones run out of charge, at most every two minutes; the HUD line shows it all the time.</summary>
        private void TickDroneCharge(float dt)
        {
            _droneNoticeIn -= dt;
            bool charged = Game.DronesCharged;
            if (_dronesCharged && !charged && Fleet.CollectorCount > 0 && Remaining != null && !Remaining.Active && _droneNoticeIn <= 0f)
            {
                _messages.Post(V2Text.DronesOutOfCharge, true, 7f);
                _droneNoticeIn = 120f;
            }

            _dronesCharged = charged;
        }

        private void ProcessReceipts()
        {
            // Rewards were applied atomically at delivery; this only presents them. A burst (a full backpack, a container, a whole drone
            // hold or many drones in one frame) becomes ONE ticker update, ONE furnace flash, ONE sound and at most one rare message.
            var receipts = Game.LastReceipts;
            if (receipts.Count == 0)
            {
                return;
            }

            long credits = 0, fuel = 0, rareCents = 0;
            int rares = 0;
            V2Rare lastRare = V2Rare.None;
            for (int i = 0; i < receipts.Count; i++)
            {
                var r = receipts[i];
                credits += r.TotalCreditsCents;
                fuel += r.FuelAddedToTankMilli;
                if (r.RareBonusCents > 0)
                {
                    rares++;
                    rareCents += r.RareBonusCents;
                    lastRare = r.Rare;
                }
            }

            LastBurstPieces = receipts.Count;
            Game.ClearReceipts();
            if (rares > 0)
            {
                LastRare = lastRare;
                LastRareAge = 0f;
                _messages.Post(rares == 1 ? V2Text.RareBurned(lastRare, rareCents) : V2Text.RaresBurned(rares, rareCents), true, 7f);
                Play(SfxKind.ScanPing);
            }

            if (!_tankFullAnnounced && Game.Tank.IsFull)
            {
                _tankFullAnnounced = true;
                _messages.Post(V2Text.TankFull, true, 9f);
                Play(SfxKind.Purchase, 0.8f);
            }

            if (TickerAge > 2.5f)
            {
                TickerCreditsCents = 0;
                TickerFuelMilli = 0;
            }

            TickerCreditsCents += credits;
            TickerFuelMilli += fuel;
            TickerAge = 0f;
            if (furnace != null)
            {
                furnace.Flash(LastBurstPieces); // the receipts are already cleared here, so their count would be 0
            }

            if (_recycleSoundGate <= 0f)
            {
                Play(SfxKind.Recycle, 0.35f);
                _recycleSoundGate = 0.25f; // many drones arriving together give one sound, not dozens
            }
        }

        /// <summary>Adds a piece the player just took (state Carried, owner = player) to the backpack, or to the towed container.</summary>
        private bool Stow(int piece)
        {
            if (_backpack.Count < BackpackCapacity)
            {
                _backpack.Add(piece);
                PickedThisFrame++;
                _stowed = true;
                return true;
            }

            var tow = TowedContainer;
            if (tow != null && Containers.TryStore(tow, piece, PlayerOwner))
            {
                PickedThisFrame++;
                _stowed = true;
                return true;
            }

            // no room after all: the piece goes back into the field where it was
            Game.Ledger.TryDrop(piece, PlayerOwner);
            Hint(V2Text.BackpackFull);
            return false;
        }

        public bool TryBuy(string itemId)
        {
            var r = Game.TryBuy(itemId);
            if (r == V2PurchaseResult.Ok)
            {
                Play(SfxKind.Purchase);
                Oxygen.SetCapacity(Game.Stats[V2Stat.OxygenSec]);
                Tutorial.OnPurchase(this, itemId);
                Save();
                return true;
            }

            Play(SfxKind.Denied);
            return false;
        }

        // ------------------------------------------------------------------ menus

        /// <summary>Starts or continues the run. A run nobody has played yet (also one left during the scene) opens with the cutscene.</summary>
        public void CloseTitle()
        {
            bool fromTitle = TitleOpen; // QA drivers call this without a title and go straight to work
            TitleOpen = false;
            if (fromTitle && _intro != null && Game.PlaySeconds <= 0)
            {
                _intro.Play(this, ApplyTimeScale);
            }

            ApplyTimeScale();
        }

        public void SetPaused(bool paused)
        {
            Paused = paused;
            ApplyTimeScale();
        }

        public void SetSettingsOpen(bool open)
        {
            if (!open)
            {
                InputBindings.CancelRebind();
                GameSettings.Save();
            }

            SettingsOpen = open;
            ApplyTimeScale();
        }

        public void SetShopOpen(bool open)
        {
            ShopOpen = open;
            Play(open ? SfxKind.PdaOpen : SfxKind.PdaClose, 0.6f);
            ApplyTimeScale();
        }

        public void SetStatsOpen(bool open)
        {
            if (StatsOpen != open)
            {
                Play(open ? SfxKind.PdaOpen : SfxKind.PdaClose, 0.6f); // the wrist projector
            }

            StatsOpen = open;
            ApplyTimeScale();
        }

        public void ApplyTimeScale()
        {
            // The shop and the statistics do not pause the world: drones keep working (no offline income).
            Time.timeScale = TitleOpen || Paused || ResultOpen || SettingsOpen || DevMenuOpen ? 0f : DevSpeed;
            Cursor.lockState = IsModalOpen ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = IsModalOpen && !CutsceneRunning;
        }

        public void Quit()
        {
            Save();
            Application.Quit();
        }

        // ------------------------------------------------------------------ endgame

        public bool TryLaunchHome()
        {
            if (!Game.Endgame.TryLaunch(Game))
            {
                Play(SfxKind.Denied);
                return false;
            }

            ShopOpen = false;
            Save();
            if (_cutscene != null)
            {
                _cutscene.Play(this, OnCutsceneFinished);
            }
            else
            {
                OnCutsceneFinished();
            }

            ApplyTimeScale();
            return true;
        }

        private void OnCutsceneFinished()
        {
            var result = Game.Endgame.Complete(Game);
            if (result != null)
            {
                SaveCompletedRunRecord(result);
            }

            ResultOpen = true;
            ApplyTimeScale();
        }

        public V2RunResult Result => Game.Endgame.Result;

        /// <summary>This session continues a run of V2.2 or V2.3 (read from its own file, saved to the V2.4 profile).</summary>
        public bool ContinuedFromEarlier { get; private set; }

        /// <summary>
        /// Title "New game": a new run with a new seed in the V2.4 slot. The run it replaces stays in the
        /// .bak copy of the slot; the earlier-version profiles are never touched.
        /// </summary>
        public void StartFreshRun()
        {
            var game = NewGame(NewSeed());
            game.TutorialFlags = Game != null ? Game.TutorialFlags : 0;
            ResultOpen = false;
            ContinuedFromEarlier = false;
            StartRun(game, false);
            Save();
            ApplyTimeScale();
        }

        /// <summary>Starts a new run with a new seed in the active slot; the finished run is kept as a separate record file first.</summary>
        public void StartNextRun()
        {
            var previous = Game.Endgame.Result;
            var game = previous != null ? V2Game.StartNewRun(previous) : NewGame(NewSeed());
            game.TutorialFlags = Game.TutorialFlags; // the hints were read already
            ResultOpen = false;
            StartRun(game, false);
            Save();
            ApplyTimeScale();
        }

        // ------------------------------------------------------------------ saves

        public bool Save()
        {
            if (Game == null)
            {
                return false;
            }

            StoreSceneState();
            bool ok = V2SaveStore.TrySave(SaveDirectory, Game.CaptureSave(), out string error);
            LastSaveError = ok ? null : error;
            if (!ok)
            {
                Debug.LogWarning("[V2] save failed: " + error);
            }

            return ok;
        }

        /// <summary>Copies what the scene owns (containers, drones, pose, oxygen, tool, hints) into the run before it is saved.</summary>
        private void StoreSceneState()
        {
            Game.ContainerPlacements.Clear();
            Game.ContainerPlacements.AddRange(Containers.ExportPlacements());
            Game.DronePositions.Clear();
            Game.DronePositions.AddRange(Fleet.ExportPositions());
            if (player != null)
            {
                var p = player.transform.position;
                Game.PlayerPose = new[] { p.x, p.y, p.z, player.Look.Yaw, player.Look.Pitch };
            }

            Game.OxygenSec = Oxygen != null ? Oxygen.Current : -1;
            Game.SelectedTool = (int)SelectedTool;
            Game.TutorialFlags = Tutorial.Flags;
        }

        private void SaveCompletedRunRecord(V2RunResult r)
        {
            try
            {
                Directory.CreateDirectory(SaveDirectory);
                string file = Path.Combine(SaveDirectory, V2SaveStore.FilePrefix + "2_completed_" + r.Seed.ToString("X16") + ".txt");
                File.WriteAllText(file, V2Text.ResultRecord(r, this));
                V2SaveStore.TrySave(SaveDirectory, Game.CaptureSave(), out _, V2SaveStore.FilePrefix + "2_completed_" + r.Seed.ToString("X16") + ".sav");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[V2] could not write the run record: " + e.Message);
            }
        }

        private void OnApplicationQuit()
        {
            Save();
        }

        private void OnApplicationPause(bool pause)
        {
            if (pause)
            {
                Save();
            }
        }

        public void Play(SfxKind kind, float volume = 1f)
        {
            if (sfx != null)
            {
                sfx.Play(kind, volume);
            }
        }

        public void SetLoop(SfxLoop loop, bool on)
        {
            if (sfx != null)
            {
                sfx.SetLoop(loop, on);
            }
        }
    }
}
