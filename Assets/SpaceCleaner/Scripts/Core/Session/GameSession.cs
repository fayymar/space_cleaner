using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    public enum CollectOutcome
    {
        Collected = 0,
        UnknownDebris = 1,
        NotInWorld = 2,
        InventoryFull = 3,
    }

    public readonly struct RecycleResult
    {
        public readonly bool Success;
        public readonly int Pieces;
        public readonly long Units;
        public readonly long Credits;
        public readonly long Fuel;
        public readonly string FailureReason;

        public RecycleResult(bool success, int pieces, long units, long credits, long fuel, string failureReason)
        {
            Success = success;
            Pieces = pieces;
            Units = units;
            Credits = credits;
            Fuel = fuel;
            FailureReason = failureReason;
        }

        public static RecycleResult Fail(string reason) => new RecycleResult(false, 0, 0, 0, 0, reason);
    }

    /// <summary>Where the capsule is parked. It flies between these places on autopilot.</summary>
    public enum CapsuleLocation
    {
        DebrisField = 0,
        MotherShip = 1,
    }

    /// <summary>What the shop shows for one upgrade branch.</summary>
    public readonly struct ShopOffer
    {
        public readonly UpgradeEffectKind Branch;

        /// <summary>Levels of this branch the player owns.</summary>
        public readonly int OwnedLevels;

        public readonly int TotalLevels;

        /// <summary>The next level to buy, or null when the branch is complete.</summary>
        public readonly UpgradeDefinition Next;

        /// <summary>Prerequisites of <see cref="Next"/> are owned.</summary>
        public readonly bool Available;

        public readonly bool Affordable;

        public ShopOffer(UpgradeEffectKind branch, int ownedLevels, int totalLevels, UpgradeDefinition next, bool available, bool affordable)
        {
            Branch = branch;
            OwnedLevels = ownedLevels;
            TotalLevels = totalLevels;
            Next = next;
            Available = available;
            Affordable = affordable;
        }

        public bool IsComplete => Next == null;
    }

    /// <summary>Player transform data the Unity layer hands to the save system.</summary>
    public struct PlayerPose
    {
        public Float3 Position;
        public float Yaw;
        public float Pitch;

        public PlayerPose(Float3 position, float yaw, float pitch)
        {
            Position = position;
            Yaw = yaw;
            Pitch = pitch;
        }
    }

    /// <summary>
    /// The whole M1 gameplay state and rules in plain C#. The Unity layer only forwards input
    /// ("player tried to collect id 42", "player is inside the capsule") and renders the results.
    ///
    /// Invariants maintained by every operation:
    /// <list type="bullet">
    /// <item>World + Carried + Recycled units are constant (no duplication, no loss).</item>
    /// <item>Inventory content equals the ledger's Carried set and never exceeds capacity.</item>
    /// <item>Rewards are paid only by <see cref="RecycleCarried"/>, exactly once per piece.</item>
    /// <item>Oxygen stays in [0, capacity]; reaching 0 triggers death, which returns carried
    /// debris to the world but keeps money and upgrades.</item>
    /// </list>
    /// </summary>
    public sealed class GameSession
    {
        private readonly GameBalance _balance;
        private readonly DebrisSpawn[] _spawns;

        private GameSession(GameBalance balance)
        {
            var errors = balance.Validate();
            if (errors.Count > 0)
            {
                throw new ArgumentException("Invalid balance: " + string.Join(" ", errors), nameof(balance));
            }

            _balance = balance.Clone();
            _spawns = DebrisFieldGenerator.Generate(_balance);
            var units = new long[_spawns.Length];
            for (int i = 0; i < _spawns.Length; i++)
            {
                units[i] = _spawns[i].Units;
            }

            Ledger = new DebrisLedger(units);
            Inventory = new Inventory(_balance.InventoryBaseCapacityUnits);
            Oxygen = new OxygenTank(_balance.OxygenCapacitySeconds, _balance.OxygenWarningFraction, _balance.OxygenCriticalFraction);
            Wallet = new Wallet();
            Upgrades = new UpgradeState();
            LastOxygenStatus = Oxygen.Status;
        }

        public event Action<int> DebrisCollected;
        public event Action<RecycleResult> DebrisRecycled;

        /// <summary>Raised on death with the ids that went back into the world.</summary>
        public event Action<IReadOnlyList<int>> PlayerDied;

        public event Action<UpgradeDefinition> UpgradePurchased;
        public event Action<OxygenStatus> OxygenStatusChanged;

        /// <summary>Shop branches in display order.</summary>
        public static readonly UpgradeEffectKind[] ShopBranches =
        {
            UpgradeEffectKind.InventoryCapacity,
            UpgradeEffectKind.OxygenCapacity,
            UpgradeEffectKind.JetpackSpeedPercent,
        };

        public GameBalance Balance => _balance;
        public IReadOnlyList<DebrisSpawn> Spawns => _spawns;
        public DebrisLedger Ledger { get; }
        public Inventory Inventory { get; }
        public OxygenTank Oxygen { get; }
        public Wallet Wallet { get; }
        public UpgradeState Upgrades { get; }

        public long Deaths { get; private set; }
        public double PlayTimeSeconds { get; private set; }
        public OxygenStatus LastOxygenStatus { get; private set; }

        /// <summary>
        /// Where the capsule is (or is flying to). The Unity layer sets it when the autopilot
        /// starts, so a save made mid-flight resumes at the destination.
        /// </summary>
        public CapsuleLocation CapsuleLocation { get; private set; }

        /// <summary>Jetpack speed factor from upgrades: 1 = base, 1.25 = 25 % faster.</summary>
        public double JetpackSpeedMultiplier { get; private set; } = 1.0;

        public double CleanedFraction => Ledger.CleanedFraction;
        public double FuelProgress => Math.Min(1.0, (double)Wallet.Fuel / _balance.FuelReturnTarget);

        public static GameSession CreateNew(GameBalance balance)
        {
            if (balance == null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            return new GameSession(balance);
        }

        /// <summary>
        /// Restores a session. Returns null and an explanation if the save does not fit this
        /// world (different seed or debris count) or is internally inconsistent; the caller then
        /// keeps the file untouched and may try the backup.
        /// </summary>
        public static GameSession TryRestore(GameBalance balance, SaveData save, out string error)
        {
            error = null;
            if (balance == null)
            {
                throw new ArgumentNullException(nameof(balance));
            }

            if (save == null)
            {
                error = "No save data.";
                return null;
            }

            if (save.WorldSeed != balance.WorldSeed || save.DebrisCount != balance.DebrisCount)
            {
                error = $"Save belongs to another world (seed {save.WorldSeed}, {save.DebrisCount} debris).";
                return null;
            }

            if (save.Credits < 0 || save.Fuel < 0 || save.Components < 0 || save.Deaths < 0)
            {
                error = "Save has negative resources.";
                return null;
            }

            if (!SafeMath.IsFinite(save.OxygenSeconds) || !SafeMath.IsFinite(save.PlayTimeSeconds) || !save.PlayerPosition.IsFinite)
            {
                error = "Save has non-finite numbers.";
                return null;
            }

            if (!IdRangeCodec.TryDecode(save.RecycledRanges, save.DebrisCount, out var recycled))
            {
                error = "Save has invalid recycled ranges.";
                return null;
            }

            var recycledSet = new HashSet<int>(recycled);
            var carriedSet = new HashSet<int>();
            foreach (int id in save.CarriedIds ?? new List<int>())
            {
                if (id < 0 || id >= save.DebrisCount || recycledSet.Contains(id) || !carriedSet.Add(id))
                {
                    error = $"Save has invalid carried id {id}.";
                    return null;
                }
            }

            var session = new GameSession(balance);
            foreach (string upgradeId in save.OwnedUpgrades ?? new List<string>())
            {
                var def = session._balance.FindUpgrade(upgradeId);
                if (def == null)
                {
                    // An upgrade removed from the config is ignored rather than breaking the save.
                    continue;
                }

                session.Upgrades.Add(def.Id);
                session.ApplyUpgradeEffect(def);
            }

            session.Ledger.RestoreFrom(recycled, new List<int>());

            // Carried debris that no longer fits (capacity lowered in config) goes back to the world.
            foreach (int id in save.CarriedIds ?? new List<int>())
            {
                long u = session.Ledger.GetUnits(id);
                if (session.Inventory.CanFit(u))
                {
                    session.Ledger.TryMove(id, DebrisLocation.World, DebrisLocation.Carried);
                    session.Inventory.TryAdd(id, u);
                }
            }

            session.Wallet.Restore(save.Credits, save.Fuel, save.Components);
            session.Oxygen.SetCurrent(save.OxygenSeconds);
            if (session.Oxygen.IsDepleted)
            {
                session.Oxygen.FillToMax();
            }

            session.CapsuleLocation = Enum.IsDefined(typeof(CapsuleLocation), save.CapsuleLocation)
                ? (CapsuleLocation)save.CapsuleLocation
                : CapsuleLocation.DebrisField;
            session.Deaths = save.Deaths;
            session.PlayTimeSeconds = Math.Max(0, save.PlayTimeSeconds);
            session.LastOxygenStatus = session.Oxygen.Status;
            return session;
        }

        public SaveData CreateSaveData(PlayerPose pose, string gameVersion)
        {
            return new SaveData
            {
                SchemaVersion = SaveData.CurrentSchemaVersion,
                GameVersion = gameVersion ?? string.Empty,
                WorldSeed = _balance.WorldSeed,
                DebrisCount = _balance.DebrisCount,
                Credits = Wallet.Credits,
                Fuel = Wallet.Fuel,
                Components = Wallet.Components,
                OxygenSeconds = Oxygen.Current,
                Deaths = Deaths,
                PlayTimeSeconds = PlayTimeSeconds,
                OwnedUpgrades = new List<string>(Upgrades.Owned),
                RecycledRanges = IdRangeCodec.Encode(Ledger.GetIds(DebrisLocation.Recycled)),
                CarriedIds = new List<int>(Inventory.Items),
                PlayerPosition = pose.Position,
                PlayerYaw = pose.Yaw,
                PlayerPitch = pose.Pitch,
                CapsuleLocation = (int)CapsuleLocation,
            };
        }

        /// <summary>Tries to pick up one piece of debris into the inventory.</summary>
        public CollectOutcome TryCollect(int debrisId)
        {
            if (!Ledger.IsValidId(debrisId))
            {
                return CollectOutcome.UnknownDebris;
            }

            if (Ledger.GetLocation(debrisId) != DebrisLocation.World)
            {
                return CollectOutcome.NotInWorld;
            }

            long units = Ledger.GetUnits(debrisId);
            if (!Inventory.CanFit(units))
            {
                return CollectOutcome.InventoryFull;
            }

            Ledger.TryMove(debrisId, DebrisLocation.World, DebrisLocation.Carried);
            Inventory.TryAdd(debrisId, units);
            DebrisCollected?.Invoke(debrisId);
            return CollectOutcome.Collected;
        }

        /// <summary>
        /// Burns everything in the inventory and pays credits and fuel. All-or-nothing: rewards are
        /// computed and checked for overflow before anything changes.
        /// </summary>
        public RecycleResult RecycleCarried()
        {
            if (Inventory.IsEmpty)
            {
                return RecycleResult.Fail("Inventory is empty.");
            }

            var items = Inventory.Items;
            long units = 0;
            foreach (int id in items)
            {
                if (Ledger.GetLocation(id) != DebrisLocation.Carried)
                {
                    return RecycleResult.Fail($"Debris {id} is not carried.");
                }

                if (!SafeMath.TryAdd(units, Ledger.GetUnits(id), out units))
                {
                    return RecycleResult.Fail("Unit overflow.");
                }
            }

            if (!SafeMath.TryMultiply(units, _balance.CreditsPerUnit, out long credits)
                || !SafeMath.TryMultiply(units, _balance.FuelPerUnit, out long fuel)
                || !Wallet.CanAdd(ResourceKind.Credits, credits)
                || !Wallet.CanAdd(ResourceKind.Fuel, fuel))
            {
                return RecycleResult.Fail("Reward overflow.");
            }

            var taken = Inventory.TakeAll();
            foreach (int id in taken)
            {
                Ledger.TryMove(id, DebrisLocation.Carried, DebrisLocation.Recycled);
            }

            Wallet.TryAdd(ResourceKind.Credits, credits);
            Wallet.TryAdd(ResourceKind.Fuel, fuel);
            var result = new RecycleResult(true, taken.Count, units, credits, fuel, null);
            DebrisRecycled?.Invoke(result);
            return result;
        }

        /// <summary>
        /// Advances time: drains oxygen outside the capsule, refills inside. Triggers death when
        /// oxygen runs out. Returns true if the player died during this step.
        /// </summary>
        public bool Tick(double deltaSeconds, bool insideCapsule)
        {
            if (!(deltaSeconds > 0) || !SafeMath.IsFinite(deltaSeconds))
            {
                return false;
            }

            PlayTimeSeconds += deltaSeconds;
            if (insideCapsule)
            {
                Oxygen.Refill(deltaSeconds, _balance.OxygenRefillPerSecond);
            }
            else
            {
                Oxygen.Drain(deltaSeconds, _balance.OxygenDrainPerSecond);
            }

            bool died = false;
            if (Oxygen.IsDepleted)
            {
                Die();
                died = true;
            }

            UpdateOxygenStatus();
            return died;
        }

        /// <summary>
        /// Death: everything carried goes back to its place in the world, oxygen is refilled,
        /// credits, fuel and upgrades are kept. The Unity layer moves the player to the capsule.
        /// </summary>
        public IReadOnlyList<int> Die()
        {
            var returned = Inventory.TakeAll();
            foreach (int id in returned)
            {
                Ledger.TryMove(id, DebrisLocation.Carried, DebrisLocation.World);
            }

            Oxygen.FillToMax();
            Deaths++;
            UpdateOxygenStatus();
            PlayerDied?.Invoke(returned);
            return returned;
        }

        public PurchaseOutcome TryPurchaseUpgrade(string upgradeId)
        {
            var def = _balance.FindUpgrade(upgradeId);
            if (def == null)
            {
                return PurchaseOutcome.UnknownUpgrade;
            }

            if (Upgrades.IsOwned(def.Id))
            {
                return PurchaseOutcome.AlreadyOwned;
            }

            if (!string.IsNullOrEmpty(def.RequiresUpgradeId) && !Upgrades.IsOwned(def.RequiresUpgradeId))
            {
                return PurchaseOutcome.MissingPrerequisite;
            }

            if (!Wallet.TrySpend(ResourceKind.Credits, def.CostCredits))
            {
                return PurchaseOutcome.NotEnoughCredits;
            }

            Upgrades.Add(def.Id);
            ApplyUpgradeEffect(def);
            UpgradePurchased?.Invoke(def);
            return PurchaseOutcome.Purchased;
        }

        /// <summary>Records where the capsule is parked or heading. Invalid values are ignored.</summary>
        public void SetCapsuleLocation(CapsuleLocation location)
        {
            if (Enum.IsDefined(typeof(CapsuleLocation), location))
            {
                CapsuleLocation = location;
            }
        }

        /// <summary>Shop state of one branch: owned levels and the next level, in config order.</summary>
        public ShopOffer GetShopOffer(UpgradeEffectKind branch)
        {
            int owned = 0;
            int total = 0;
            UpgradeDefinition next = null;
            foreach (var u in _balance.Upgrades)
            {
                if (u.Effect != branch)
                {
                    continue;
                }

                total++;
                if (Upgrades.IsOwned(u.Id))
                {
                    owned++;
                }
                else if (next == null)
                {
                    next = u;
                }
            }

            bool available = next != null && (string.IsNullOrEmpty(next.RequiresUpgradeId) || Upgrades.IsOwned(next.RequiresUpgradeId));
            bool affordable = next != null && Wallet.Credits >= next.CostCredits;
            return new ShopOffer(branch, owned, total, next, available, affordable);
        }

        /// <summary>Buys the next level of a shop branch.</summary>
        public PurchaseOutcome TryPurchaseBranch(UpgradeEffectKind branch)
        {
            var offer = GetShopOffer(branch);
            if (offer.Next == null)
            {
                return offer.TotalLevels == 0 ? PurchaseOutcome.UnknownUpgrade : PurchaseOutcome.AlreadyOwned;
            }

            return TryPurchaseUpgrade(offer.Next.Id);
        }

        /// <summary>The next upgrade that can be bought (not owned, prerequisites met), or null.</summary>
        public UpgradeDefinition NextAvailableUpgrade()
        {
            foreach (var u in _balance.Upgrades)
            {
                if (!Upgrades.IsOwned(u.Id) && (string.IsNullOrEmpty(u.RequiresUpgradeId) || Upgrades.IsOwned(u.RequiresUpgradeId)))
                {
                    return u;
                }
            }

            return null;
        }

        /// <summary>Full consistency check, used by tests and the debug overlay.</summary>
        public bool CheckInvariants(out string problem)
        {
            problem = null;
            if (!Ledger.CheckInvariant())
            {
                problem = "Ledger totals do not add up.";
                return false;
            }

            if (Inventory.UsedUnits != Ledger.CarriedUnits || Inventory.Count != Ledger.GetIds(DebrisLocation.Carried).Count)
            {
                problem = "Inventory and ledger disagree about carried debris.";
                return false;
            }

            foreach (int id in Inventory.Items)
            {
                if (Ledger.GetLocation(id) != DebrisLocation.Carried)
                {
                    problem = $"Inventory holds {id}, which is not carried.";
                    return false;
                }
            }

            if (Inventory.UsedUnits > Inventory.CapacityUnits)
            {
                problem = "Inventory exceeds capacity.";
                return false;
            }

            if (Wallet.Credits < 0 || Wallet.Fuel < 0 || Wallet.Components < 0)
            {
                problem = "Negative resources.";
                return false;
            }

            if (!(Oxygen.Current >= 0 && Oxygen.Current <= Oxygen.Capacity))
            {
                problem = "Oxygen out of range.";
                return false;
            }

            return true;
        }

        private void ApplyUpgradeEffect(UpgradeDefinition def)
        {
            switch (def.Effect)
            {
                case UpgradeEffectKind.InventoryCapacity:
                    Inventory.TryRaiseCapacity(def.EffectValue);
                    break;
                case UpgradeEffectKind.OxygenCapacity:
                    if (def.EffectValue > Oxygen.Capacity)
                    {
                        Oxygen.SetCapacity(def.EffectValue);
                    }

                    break;
                case UpgradeEffectKind.JetpackSpeedPercent:
                    JetpackSpeedMultiplier = Math.Max(JetpackSpeedMultiplier, def.EffectValue / 100.0);
                    break;
            }
        }

        private void UpdateOxygenStatus()
        {
            var status = Oxygen.Status;
            if (status != LastOxygenStatus)
            {
                LastOxygenStatus = status;
                OxygenStatusChanged?.Invoke(status);
            }
        }
    }
}
