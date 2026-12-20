using System.Collections.Generic;
using System.IO;
using SpaceCleaner.Core;
using SpaceCleaner.Core.V2;
using UnityEngine;

namespace SpaceCleaner.Gameplay.V2
{
    public enum V2Tool
    {
        Hands = 0,
        Magnet = 1,
        Cutter = 2,
        Gravity = 3,
    }

    /// <summary>
    /// Composition root of the V2 game in Unity. All rules (IDs, rewards, fuel, purchases, drones, victory) live in
    /// SpaceCleaner.Core.V2 and are tested without Unity; this class feeds them player actions and the clock, owns the
    /// presentation-only state (suit cargo list, loose-part positions, oxygen in the suit) and saves to the V2 profile.
    /// It never reads or writes the legacy save.
    /// </summary>
    public sealed partial class V2Root : MonoBehaviour
    {
        public const int PlayerOwner = 1;
        public const int GravityContainerId = 1;
        public const float AutosaveSeconds = 60f;

        /// <summary>Tests and QA runs redirect the V2 profile to a temporary folder.</summary>
        public static string SaveDirectoryOverride;

        /// <summary>Tests and QA can fix the seed of a new run (normal play derives a new seed for every run).</summary>
        public static ulong? SeedOverride;

        /// <summary>Tests skip the title screen.</summary>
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
        public OxygenTank Oxygen { get; private set; }
        public PlayerController Player => player;
        public PlayerInputHub Input => input;
        public V2FieldView FieldView => fieldView;
        public V2FurnaceIntake Furnace => furnace;
        public Camera ViewCamera { get; private set; }
        public bool FieldVisible { get; set; } = true;
        public GameBalance Balance { get; private set; }

        public string SaveDirectory => SaveDirectoryOverride ?? Path.Combine(Application.persistentDataPath, "V2");

        // ---- suit cargo and gravity container (piece ids in the ledger, Carried / InContainer by the player)
        private readonly List<int> _cargo = new List<int>();
        private readonly List<int> _gravity = new List<int>();
        public IReadOnlyList<int> Cargo => _cargo;
        public int CargoCount => _cargo.Count;
        public int CargoLiters { get; private set; }
        public int GravityCount => _gravity.Count;
        public int GravityLiters { get; private set; }
        public int CarryCapacityLiters => (int)Game.Stats[V2Stat.CarryLiters];
        public int GravityCapacityLiters => (int)Game.Stats[V2Stat.GravityCapacityL];

        // ---- towed container (capacity x compressor ratio): takes what no longer fits into the suit while it is close
        [SerializeField] private V2Container container;
        private readonly List<int> _containerItems = new List<int>();
        public V2Container Container => container;
        public int ContainerCount => _containerItems.Count;
        public int ContainerLiters { get; private set; }
        public int ContainerCapacityLiters => (int)(Game.Stats[V2Stat.ContainerCapacityL] * System.Math.Max(1.0, Game.Stats[V2Stat.CompressorRatio]));
        public bool ContainerReachable => container != null && ContainerCapacityLiters > 0 && player != null && container.IsNear(player.Head.position);
        public int CargoFreeLiters => System.Math.Max(0, CarryCapacityLiters - CargoLiters);
        public int ContainerFreeLiters => ContainerReachable ? System.Math.Max(0, ContainerCapacityLiters - ContainerLiters) : 0;

        /// <summary>Largest single piece the player can take right now (suit or, when close, the towed container).</summary>
        public int FreeForOnePiece => System.Math.Max(CargoFreeLiters, ContainerFreeLiters);

        public void SetContainer(V2Container towed) => container = towed;

        // ---- loose parts (pieces created by cutting), positions are presentation only
        private readonly HashSet<int> _looseVisible = new HashSet<int>();
        private readonly Dictionary<int, Vector3> _loosePos = new Dictionary<int, Vector3>();
        public IReadOnlyCollection<int> LooseVisible => _looseVisible;

        // ---- run statistics the result screen needs (manual vs automated share by original ID)
        public int ManualOriginalsBurned { get; private set; }
        public int AutomatedOriginalsBurned { get; private set; }
        private readonly HashSet<int> _manualPieces = new HashSet<int>();

        // ---- UI state
        public bool TitleOpen { get; private set; }
        public bool Paused { get; private set; }
        public bool ShopOpen { get; private set; }
        public bool ResultOpen { get; private set; }
        public bool CutsceneRunning => _cutscene != null && _cutscene.Running;
        public bool IsModalOpen => TitleOpen || Paused || ShopOpen || ResultOpen || CutsceneRunning;
        public bool PlayerInAir { get; private set; }
        public V2Tool SelectedTool { get; private set; }
        public string LastSaveError { get; private set; }

        // ---- aim
        public int AimPiece { get; private set; } = -1;
        public float AimDistance { get; private set; }
        public IV2Interactable AimInteractable { get; private set; }

        // ---- hand work (slow universal path)
        public int WorkPiece { get; private set; } = -1;
        public float WorkProgress { get; private set; }
        public float WorkNeeded { get; private set; }
        private int _workTake;

        // ---- reward ticker (HUD)
        public long TickerCreditsCents { get; private set; }
        public long TickerFuelMilli { get; private set; }
        public float TickerAge { get; private set; } = 99f;
        public V2Rare LastRare { get; private set; }
        public float LastRareAge { get; private set; } = 99f;

        private readonly V2Messages _messages = new V2Messages();
        public V2Messages Messages => _messages;

        private V2Cutscene _cutscene;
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

            V2Game game = null;
            if (V2SaveStore.TryLoad(SaveDirectory, out var data, out string loadError))
            {
                game = V2Game.TryRestore(data, out string why);
                if (game == null)
                {
                    Debug.LogWarning("[V2] save refused: " + why + " (the file is left untouched; a new run starts in memory)");
                    _messages.Post(V2Text.SaveRefused, true);
                }
            }
            else if (!string.IsNullOrEmpty(loadError) && File.Exists(Path.Combine(SaveDirectory, V2SaveStore.DefaultFileName)))
            {
                Debug.LogWarning("[V2] save unreadable: " + loadError);
                _messages.Post(V2Text.SaveRefused, true);
            }

            StartRun(game ?? NewGame(SeedOverride ?? NewSeed()), game != null);
            TitleOpen = !SkipTitle;
            ApplyTimeScale();
        }

        private void OnDestroy()
        {
            if (Active == this)
            {
                Active = null;
                Time.timeScale = 1f;
            }

            if (Game != null)
            {
                Game.Ledger.VisibilityChanged = null;
            }
        }

        private static ulong NewSeed()
        {
            ulong t = (ulong)System.DateTime.UtcNow.Ticks;
            return t == 0 ? 1UL : t;
        }

        /// <summary>QA only (benchmarks 10k/50k): scales every category of a NEW run to this total. The real game is always 100 000.</summary>
        public static int? QaTotalCount;

        public static V2Game NewGame(ulong seed)
        {
            var cfg = V2WorldConfig.Default(seed, V2Balance.RareCount);
            if (QaTotalCount.HasValue && QaTotalCount.Value > 0 && QaTotalCount.Value != cfg.TotalCount)
            {
                int total = QaTotalCount.Value;
                var weights = new long[cfg.Categories.Count];
                for (int i = 0; i < weights.Length; i++)
                {
                    weights[i] = cfg.Categories[i].Count;
                }

                long[] counts = V2Units.Apportion(total, weights, true);
                for (int i = 0; i < weights.Length; i++)
                {
                    cfg.Categories[i].Count = (int)counts[i];
                }

                cfg.RareCount = System.Math.Max(4, (int)((long)cfg.RareCount * total / cfg.TotalCount));
                cfg.TotalCount = total;
            }

            return new V2Game(cfg);
        }

        /// <summary>Binds a run to the scene: field layout, drones, oxygen, view caches. The player starts inside the ship.</summary>
        public void StartRun(V2Game game, bool restored)
        {
            if (Game != null)
            {
                Game.Ledger.VisibilityChanged = null;
            }

            Game = game;
            Field = V2FieldLayout.Build(game.World, game.Specs, V2FieldConfig.Default());
            Fleet = new V2DroneFleet(game, Field);
            Oxygen = new OxygenTank(game.Stats[V2Stat.OxygenSec], Balance.OxygenWarningFraction, Balance.OxygenCriticalFraction);
            _cargo.Clear();
            _gravity.Clear();
            _containerItems.Clear();
            CargoLiters = 0;
            GravityLiters = 0;
            ContainerLiters = 0;
            _looseVisible.Clear();
            _loosePos.Clear();
            _manualPieces.Clear();
            ManualOriginalsBurned = 0;
            AutomatedOriginalsBurned = 0;
            for (int p = game.Ledger.OriginalCount; p < game.Ledger.PieceCount; p++)
            {
                if (game.Ledger.IsInField(p))
                {
                    _looseVisible.Add(p);
                }
            }

            game.Ledger.VisibilityChanged = OnVisibilityChanged;
            ResetWork();
            SelectedTool = V2Tool.Hands;
            ResultOpen = false;
            if (fieldView != null)
            {
                fieldView.Bind(this);
            }

            RespawnInShip();
            _autosave = AutosaveSeconds;
            if (!restored)
            {
                _messages.Post(V2Text.Welcome, false, 9f);
            }
        }

        private void OnVisibilityChanged(int piece)
        {
            if (piece >= Game.Ledger.OriginalCount)
            {
                if (Game.Ledger.IsInField(piece))
                {
                    _looseVisible.Add(piece);
                }
                else
                {
                    _looseVisible.Remove(piece);
                }
            }

            if (fieldView != null)
            {
                fieldView.OnPieceChanged(piece);
            }
        }

        public bool IsVisible(int piece) => Game.Ledger.IsInField(piece);

        /// <summary>World position of a piece in the field (originals: their cell; parts: where they were cut, else near their original).</summary>
        public Vector3 PositionOf(int piece)
        {
            if (_loosePos.TryGetValue(piece, out var p))
            {
                return p;
            }

            int root = Game.Ledger.RootOf(piece);
            var basePos = V2Space.ToWorld(Field.X[root], Field.Y[root], Field.Z[root]);
            if (piece == root)
            {
                return basePos;
            }

            float r = Field.Radius[root] + 0.4f;
            return basePos + new Vector3(V2Space.Hash01(piece, 7) - 0.5f, V2Space.Hash01(piece, 8) - 0.5f, V2Space.Hash01(piece, 9) - 0.5f) * (2f * r);
        }

        public float RadiusOf(int piece) => piece < Field.Count ? Field.Radius[piece] : Mathf.Max(0.08f, V2FieldLayout.RadiusFromLiters(Game.Ledger.VolumeLitersOf(piece)));

        public void RespawnInShip()
        {
            if (player != null && spawnPoint != null)
            {
                player.Teleport(spawnPoint.position, spawnPoint.eulerAngles.y, 0f);
            }

            Oxygen.FillToMax();
        }

        // ------------------------------------------------------------------ frame

        private void Update()
        {
            if (Game == null)
            {
                return;
            }

            HandleMenuKeys();
            float dt = Time.deltaTime;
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

            UpdateAim();
            if (gameplay)
            {
                HandleToolKeys(frame);
                if (frame.InteractPressed && AimInteractable != null && AimInteractable.CanInteract(this))
                {
                    AimInteractable.Interact(this);
                }

                TickTools(frame, dt);
            }
            else
            {
                StopTools();
            }

            if (dt > 0f)
            {
                TickOxygen(dt);
                Fleet.Tick(dt);
                int before = Game.Ledger.BurnedOriginals;
                Game.Advance(dt);
                ProcessReceipts();
                if (Game.Ledger.BurnedOriginals != before && Game.Endgame.State == V2EndState.Ready)
                {
                    _messages.Post(V2Text.ReadyToLaunch, true, 12f);
                }
            }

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
            if (!frame.PausePressed || TitleOpen || CutsceneRunning)
            {
                return;
            }

            if (ShopOpen)
            {
                SetShopOpen(false);
            }
            else if (!ResultOpen)
            {
                SetPaused(!Paused);
            }
        }

        private void TickOxygen(float dt)
        {
            Oxygen.SetCapacity(Game.Stats[V2Stat.OxygenSec]);
            var head = player != null ? player.Head.position : Vector3.zero;
            bool inZone = OxygenZone.FindContaining(head) != null;
            PlayerInAir = inZone;
            if (inZone)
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
                Play(SfxKind.Warning);
            }

            if (Oxygen.IsDepleted)
            {
                Die();
            }
        }

        /// <summary>Out of oxygen: the suit cargo drifts back into the field (nothing is lost or paid), the player wakes in the ship.</summary>
        private void Die()
        {
            DropAll();
            ResetWork();
            RespawnInShip();
            Play(SfxKind.Death);
            _messages.Post(V2Text.Died, true, 8f);
            Save();
        }

        private void DropAll()
        {
            var head = player != null ? player.Head.position : Vector3.zero;
            foreach (int p in _cargo)
            {
                Game.Ledger.TryDrop(p, PlayerOwner);
            }

            foreach (int p in _gravity)
            {
                if (Game.Ledger.TryTakeFromContainer(p, GravityContainerId, PlayerOwner))
                {
                    Game.Ledger.TryDrop(p, PlayerOwner);
                }
            }

            foreach (int p in _containerItems)
            {
                if (Game.Ledger.TryTakeFromContainer(p, V2Container.LedgerId, PlayerOwner))
                {
                    Game.Ledger.TryDrop(p, PlayerOwner);
                }
            }

            _cargo.Clear();
            _gravity.Clear();
            _containerItems.Clear();
            CargoLiters = 0;
            GravityLiters = 0;
            ContainerLiters = 0;
        }

        private void ProcessReceipts()
        {
            var receipts = Game.LastReceipts;
            if (receipts.Count == 0)
            {
                return;
            }

            long credits = 0, fuel = 0;
            for (int i = 0; i < receipts.Count; i++)
            {
                var r = receipts[i];
                credits += r.TotalCreditsCents;
                fuel += r.FuelProducedMilli;
                bool manual = _manualPieces.Remove(r.Piece);
                if (r.CompletedOriginal)
                {
                    if (manual)
                    {
                        ManualOriginalsBurned++;
                    }
                    else
                    {
                        AutomatedOriginalsBurned++;
                    }
                }

                if (r.RareBonusCents > 0)
                {
                    LastRare = r.Rare;
                    LastRareAge = 0f;
                    _messages.Post(V2Text.RareBurned(r.Rare, r.RareBonusCents), true, 7f);
                    Play(SfxKind.ScanPing);
                }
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
                furnace.Flash();
            }

            Play(SfxKind.Recycle, 0.35f);
        }

        // ------------------------------------------------------------------ aim and interaction

        private void UpdateAim()
        {
            AimPiece = -1;
            AimInteractable = null;
            AimDistance = 0f;
            if (player == null || IsModalOpen)
            {
                return;
            }

            var head = player.Head;
            // Solid geometry (hull, furnace, terminal) blocks the view; triggers (oxygen and gravity volumes) do not.
            float wall = V2Balance.AimRange;
            IV2Interactable hitInteractable = null;
            if (Physics.Raycast(head.position, head.forward, out var hit, V2Balance.AimRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                wall = hit.distance;
                hitInteractable = hit.collider.GetComponentInParent<IV2Interactable>();
            }

            int piece = fieldView != null ? fieldView.RaycastPieces(head.position, head.forward, wall, 0.12f, out float d) : -1;
            if (piece >= 0 && IsVisible(piece))
            {
                AimPiece = piece;
                AimDistance = Vector3.Distance(head.position, PositionOf(piece));
                return;
            }

            if (hitInteractable != null && wall <= V2Balance.InteractRange)
            {
                AimInteractable = hitInteractable;
                AimDistance = wall;
            }
        }


        /// <summary>Unloads the suit cargo and the gravity container into the furnace queue. What does not fit stays with the player.</summary>
        public int UnloadToFurnace()
        {
            int moved = 0;
            for (int i = 0; i < _gravity.Count; i++)
            {
                int p = _gravity[i];
                if (Game.Ledger.TryTakeFromContainer(p, GravityContainerId, PlayerOwner))
                {
                    if (Game.Furnace.TryEnqueue(p, PlayerOwner))
                    {
                        GravityLiters -= Game.Ledger.VolumeLitersOf(p);
                        _gravity.RemoveAt(i--);
                        moved++;
                        continue;
                    }

                    Game.Ledger.TryStoreInContainer(p, PlayerOwner, GravityContainerId);
                }

                break;
            }

            bool containerHere = container != null && furnace != null && container.IsNear(furnace.transform.position);
            for (int i = 0; containerHere && i < _containerItems.Count; i++)
            {
                int p = _containerItems[i];
                if (Game.Ledger.TryTakeFromContainer(p, V2Container.LedgerId, PlayerOwner))
                {
                    if (Game.Furnace.TryEnqueue(p, PlayerOwner))
                    {
                        ContainerLiters -= Game.Ledger.VolumeLitersOf(p);
                        _containerItems.RemoveAt(i--);
                        moved++;
                        continue;
                    }

                    Game.Ledger.TryStoreInContainer(p, PlayerOwner, V2Container.LedgerId);
                }

                break;
            }

            for (int i = 0; i < _cargo.Count; i++)
            {
                int p = _cargo[i];
                if (!Game.Furnace.TryEnqueue(p, PlayerOwner))
                {
                    break;
                }

                CargoLiters -= Game.Ledger.VolumeLitersOf(p);
                _cargo.RemoveAt(i--);
                moved++;
            }

            if (moved > 0)
            {
                Play(SfxKind.Recycle);
            }

            if (_cargo.Count + _gravity.Count + (containerHere ? _containerItems.Count : 0) > 0)
            {
                _messages.Post(V2Text.FurnaceFull, false, 4f);
                if (moved == 0)
                {
                    Play(SfxKind.Denied);
                }
            }

            return moved;
        }

        /// <summary>Adds a piece the player just took (state Carried, owner = player) to the suit cargo.</summary>
        private void AddToCargo(int piece)
        {
            int liters = Game.Ledger.VolumeLitersOf(piece);
            _manualPieces.Add(piece);
            _loosePos.Remove(piece);
            if (liters <= CargoFreeLiters)
            {
                _cargo.Add(piece);
                CargoLiters += liters;
                return;
            }

            if (liters <= ContainerFreeLiters && Game.Ledger.TryStoreInContainer(piece, PlayerOwner, V2Container.LedgerId))
            {
                _containerItems.Add(piece);
                ContainerLiters += liters;
                return;
            }

            // no room after all (the container drifted away meanwhile): the piece goes back into the field
            _manualPieces.Remove(piece);
            Game.Ledger.TryDrop(piece, PlayerOwner);
            Hint(V2Text.CargoFull);
        }

        public bool TryBuy(string itemId)
        {
            var r = Game.TryBuy(itemId);
            if (r == V2PurchaseResult.Ok)
            {
                Play(SfxKind.Purchase);
                Oxygen.SetCapacity(Game.Stats[V2Stat.OxygenSec]);
                Save();
                return true;
            }

            Play(SfxKind.Denied);
            return false;
        }

        // ------------------------------------------------------------------ menus

        public void CloseTitle()
        {
            TitleOpen = false;
            ApplyTimeScale();
        }

        public void SetPaused(bool paused)
        {
            Paused = paused;
            ApplyTimeScale();
        }

        public void SetShopOpen(bool open)
        {
            ShopOpen = open;
            Play(open ? SfxKind.PdaOpen : SfxKind.PdaClose, 0.6f);
            ApplyTimeScale();
        }

        public void ApplyTimeScale()
        {
            // The shop does not pause the world: drones and the furnace keep working while the player shops (no offline income).
            Time.timeScale = TitleOpen || Paused || ResultOpen ? 0f : 1f;
            Cursor.lockState = IsModalOpen ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = IsModalOpen;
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

        /// <summary>Starts a new run with a new seed in the active slot; the finished run is kept as a separate record file first.</summary>
        public void StartNextRun()
        {
            var previous = Game.Endgame.Result;
            var game = previous != null ? V2Game.StartNewRun(previous) : NewGame(NewSeed());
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

            bool ok = V2SaveStore.TrySave(SaveDirectory, Game.CaptureSave(), out string error);
            LastSaveError = ok ? null : error;
            if (!ok)
            {
                Debug.LogWarning("[V2] save failed: " + error);
            }

            return ok;
        }

        private void SaveCompletedRunRecord(V2RunResult r)
        {
            try
            {
                Directory.CreateDirectory(SaveDirectory);
                string file = Path.Combine(SaveDirectory, V2SaveStore.FilePrefix + "completed_" + r.Seed.ToString("X16") + ".txt");
                File.WriteAllText(file, V2Text.ResultRecord(r, this));
                V2SaveStore.TrySave(SaveDirectory, Game.CaptureSave(), out _, V2SaveStore.FilePrefix + "completed_" + r.Seed.ToString("X16") + ".sav");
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
    }
}
