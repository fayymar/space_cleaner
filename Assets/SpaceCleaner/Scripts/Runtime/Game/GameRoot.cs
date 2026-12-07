using System;
using System.Collections.Generic;
using System.IO;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Composition root of the prototype scene. Creates (or loads) the <see cref="GameSession"/>,
    /// connects its events to visuals, sound and HUD, and forwards player actions to it.
    /// Game rules live in the session; this class only orchestrates.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class GameRoot : MonoBehaviour
    {
        public const string SaveFileName = "space_cleaner_slot0.sav";

        [SerializeField] private SpaceCleanerConfig config;
        [SerializeField] private PlayerController player;
        [SerializeField] private PlayerInputHub input;
        [SerializeField] private PlayerInteractor interactor;
        [SerializeField] private Flashlight flashlight;
        [SerializeField] private DebrisField debrisField;
        [SerializeField] private OxygenZone oxygenZone;
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private ProceduralSfx sfx;

        private readonly List<Message> _messages = new List<Message>();
        private SaveFileStore _store;
        private float _autosaveTimer;
        private float _warningBeepTimer;
        private bool _initialized;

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
        public OxygenZone OxygenZone => oxygenZone;
        public Transform SpawnPoint => spawnPoint;

        public bool IsPaused { get; private set; }
        public bool InventoryOpen { get; private set; }
        public bool DebugOpen { get; private set; }
        public bool PlayerInCapsule { get; private set; }
        public string SavePath => _store?.MainPath;

        public IReadOnlyList<Message> Messages => _messages;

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
            PlayerInteractor playerInteractor, Flashlight lamp, DebrisField field, OxygenZone zone, Transform spawn, ProceduralSfx sound)
        {
            config = gameConfig;
            player = playerController;
            input = inputHub;
            interactor = playerInteractor;
            flashlight = lamp;
            debrisField = field;
            oxygenZone = zone;
            spawnPoint = spawn;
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
                PostMessage(UiText.InventoryFull, true);
                Play(SfxKind.Denied);
            }

            return outcome;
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

        public PurchaseOutcome TryBuyNextUpgrade()
        {
            if (Session == null)
            {
                return PurchaseOutcome.NotAvailableNow;
            }

            var next = Session.NextAvailableUpgrade();
            if (next == null)
            {
                return PurchaseOutcome.AlreadyOwned;
            }

            var outcome = Session.TryPurchaseUpgrade(next.Id);
            if (outcome != PurchaseOutcome.Purchased)
            {
                PostMessage(UiText.PurchaseFailed(outcome), false);
                Play(SfxKind.Denied);
            }

            return outcome;
        }

        public string GetDebrisDisplayName(int debrisId)
        {
            if (Session == null || debrisId < 0 || debrisId >= Session.Spawns.Count)
            {
                return string.Empty;
            }

            int type = Session.Spawns[debrisId].TypeIndex;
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
            Time.timeScale = paused ? 0f : 1f;
            if (paused)
            {
                InventoryOpen = false;
            }

            UpdateInputMode();
        }

        public void SetInventoryOpen(bool open)
        {
            InventoryOpen = open && !IsPaused;
        }

        public void SetDebugOpen(bool open)
        {
            DebugOpen = open && Debug.isDebugBuild;
            UpdateInputMode();
        }

        /// <summary>Writes the save file now. Returns false (and shows a message) on failure.</summary>
        public bool SaveNow(bool announce = false)
        {
            if (Session == null || _store == null || player == null)
            {
                return false;
            }

            try
            {
                _store.Save(Session.CreateSaveData(player.GetPose(), Application.version));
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

        /// <summary>Deletes the save and starts over in place.</summary>
        public void StartNewGame()
        {
            _store?.DeleteAll();
            StartSession(GameSession.CreateNew(config.Balance), null);
            SetPaused(false);
        }

        public void QuitGame()
        {
            SaveNow();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void PostMessage(string text, bool important, float seconds = 4f)
        {
            _messages.Add(new Message(text, Time.unscaledTime + seconds, important));
            if (_messages.Count > 5)
            {
                _messages.RemoveAt(0);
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

            var errors = config.Balance.Validate();
            if (errors.Count > 0)
            {
                Debug.LogError("[SpaceCleaner] Invalid balance config: " + string.Join(" ", errors) + " Falling back to prototype defaults.");
                config.SetBalance(GameBalance.CreatePrototypeDefaults());
            }

            string dir = string.IsNullOrEmpty(SaveDirectoryOverride) ? Application.persistentDataPath : SaveDirectoryOverride;
            _store = new SaveFileStore(Path.Combine(dir, SaveFileName));

            GameSession session = null;
            PlayerPose? pose = null;
            var source = _store.TryLoad(out var data, out string loadError);
            if (source == SaveLoadSource.Main || source == SaveLoadSource.Backup)
            {
                session = GameSession.TryRestore(config.Balance, data, out string restoreError);
                if (session != null)
                {
                    pose = new PlayerPose(data.PlayerPosition, data.PlayerYaw, data.PlayerPitch);
                    if (source == SaveLoadSource.Backup)
                    {
                        Debug.LogWarning("[SpaceCleaner] " + loadError);
                        PostMessage(UiText.LoadedBackup, true, 8f);
                    }
                }
                else
                {
                    Debug.LogWarning("[SpaceCleaner] Save not compatible: " + restoreError);
                    PostMessage(UiText.LoadFailed, true, 8f);
                }
            }
            else if (source == SaveLoadSource.Corrupt)
            {
                Debug.LogWarning("[SpaceCleaner] " + loadError);
                PostMessage(UiText.LoadFailed, true, 8f);
            }

            StartSession(session ?? GameSession.CreateNew(config.Balance), pose);
            _initialized = true;
            SetPaused(false);
        }

        private void StartSession(GameSession session, PlayerPose? pose)
        {
            Unsubscribe();
            Session = session;
            Session.DebrisCollected += OnDebrisCollected;
            Session.DebrisRecycled += OnDebrisRecycled;
            Session.PlayerDied += OnPlayerDied;
            Session.UpgradePurchased += OnUpgradePurchased;
            Session.OxygenStatusChanged += OnOxygenStatusChanged;

            if (debrisField != null)
            {
                debrisField.Spawn(Session);
            }

            if (player != null)
            {
                if (pose.HasValue && pose.Value.Position.IsFinite)
                {
                    player.Teleport(pose.Value.Position.ToVector3(), pose.Value.Yaw, pose.Value.Pitch);
                }
                else
                {
                    RespawnPlayer();
                }
            }

            _autosaveTimer = 0f;
        }

        private void Update()
        {
            _messages.RemoveAll(m => m.ExpiresAt < Time.unscaledTime);
            if (Session == null || input == null)
            {
                return;
            }

            var frame = input.Frame;
            if (frame.PausePressed)
            {
                if (DebugOpen)
                {
                    SetDebugOpen(false);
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

            if (frame.InventoryPressed)
            {
                SetInventoryOpen(!InventoryOpen);
            }

            if (frame.ToolSlotPressed > 1)
            {
                PostMessage(UiText.ToolNotAvailable, false, 2.5f);
            }

            PlayerInCapsule = player != null && oxygenZone != null && oxygenZone.Contains(player.transform.position);
            Session.Tick(Time.deltaTime, PlayerInCapsule);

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
            Unsubscribe();
            if (IsPaused)
            {
                Time.timeScale = 1f;
            }
        }

        // ---------------------------------------------------------------- session events

        private void OnDebrisCollected(int id)
        {
            var piece = debrisField != null ? debrisField.Get(id) : null;
            if (piece != null)
            {
                piece.PlayCollected(player != null ? player.Head : null, config.CollectFlightSeconds);
            }

            Play(SfxKind.Pickup);
        }

        private void OnDebrisRecycled(RecycleResult result)
        {
            PostMessage(UiText.Recycled(result), false);
            Play(SfxKind.Recycle);
            SaveNow();
        }

        private void OnPlayerDied(IReadOnlyList<int> returnedIds)
        {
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

            RespawnPlayer();
            PostMessage(UiText.Respawned, true, 7f);
            Play(SfxKind.Death);
            SaveNow();
        }

        private void OnUpgradePurchased(UpgradeDefinition upgrade)
        {
            PostMessage(UiText.Purchased(upgrade.DisplayName), true);
            Play(SfxKind.Purchase);
            SaveNow();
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
            if (Session.Oxygen.Status != OxygenStatus.Critical || PlayerInCapsule)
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

            Vector3 pos = spawnPoint != null ? spawnPoint.position : Vector3.zero;
            float yaw = spawnPoint != null ? spawnPoint.eulerAngles.y : 0f;
            player.Teleport(pos, yaw, 0f);
        }

        private void UpdateInputMode()
        {
            if (input != null)
            {
                input.SetGameplayEnabled(!IsPaused && !DebugOpen);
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

            Session.DebrisCollected -= OnDebrisCollected;
            Session.DebrisRecycled -= OnDebrisRecycled;
            Session.PlayerDied -= OnPlayerDied;
            Session.UpgradePurchased -= OnUpgradePurchased;
            Session.OxygenStatusChanged -= OnOxygenStatusChanged;
        }
    }
}
