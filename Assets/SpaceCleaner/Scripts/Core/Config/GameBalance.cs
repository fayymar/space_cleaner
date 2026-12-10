using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>A kind of debris (bolt, wire, board...). Pure data.</summary>
    [Serializable]
    public sealed class DebrisTypeDefinition
    {
        public string Id = "bolt";
        public string DisplayName = "Bolt";

        /// <summary>Logical units of pollution one piece of this type represents.</summary>
        public long Units = 1;

        /// <summary>Relative spawn probability.</summary>
        public double SpawnWeight = 1.0;

        public float MinScale = 0.3f;
        public float MaxScale = 0.6f;

        public DebrisTypeDefinition Clone() => (DebrisTypeDefinition)MemberwiseClone();
    }

    public enum UpgradeEffectKind
    {
        /// <summary>Sets inventory capacity (in units) to <see cref="UpgradeDefinition.EffectValue"/>.</summary>
        InventoryCapacity = 0,

        /// <summary>Sets oxygen capacity (in seconds) to <see cref="UpgradeDefinition.EffectValue"/>.</summary>
        OxygenCapacity = 1,

        /// <summary>
        /// Sets jetpack speed and acceleration to <see cref="UpgradeDefinition.EffectValue"/> percent
        /// of the base flight settings (125 = 25 % faster).
        /// </summary>
        JetpackSpeedPercent = 2,
    }

    [Serializable]
    public sealed class UpgradeDefinition
    {
        public string Id = "capacity_1";
        public string DisplayName = "Cargo Net Mk II";
        public long CostCredits = 20;
        public UpgradeEffectKind Effect = UpgradeEffectKind.InventoryCapacity;
        public long EffectValue = 20;

        /// <summary>
        /// Optional id of an upgrade that must be owned first. Empty = none. Shop branches are chains:
        /// level 2 requires level 1 and so on.
        /// </summary>
        public string RequiresUpgradeId = string.Empty;

        public UpgradeDefinition Clone() => (UpgradeDefinition)MemberwiseClone();
    }

    /// <summary>Where and how densely the prototype debris field is generated.</summary>
    [Serializable]
    public sealed class DebrisFieldSettings
    {
        /// <summary>No debris closer than this to the capsule (world origin).</summary>
        public float SafeRadius = 7f;

        /// <summary>Outer limit of the field.</summary>
        public float OuterRadius = 70f;

        /// <summary>Vertical squash of the field (1 = sphere, smaller = flatter disc).</summary>
        public float VerticalSquash = 0.45f;

        public int ClusterCount = 14;
        public float ClusterRadius = 6f;

        /// <summary>Fraction of pieces placed into clusters; the rest are scattered.</summary>
        public double ClusteredFraction = 0.7;

        public DebrisFieldSettings Clone() => (DebrisFieldSettings)MemberwiseClone();
    }

    /// <summary>
    /// All tunable gameplay numbers for the core loop. These are prototype hypotheses
    /// (see docs/BALANCE.md), not release values. The Unity layer fills this from a
    /// ScriptableObject so designers can edit it without code.
    /// </summary>
    [Serializable]
    public sealed class GameBalance
    {
        public double OxygenCapacitySeconds = 120.0;

        /// <summary>Oxygen used per second outside the capsule (1 = real seconds).</summary>
        public double OxygenDrainPerSecond = 1.0;

        /// <summary>Oxygen restored per second inside the capsule.</summary>
        public double OxygenRefillPerSecond = 30.0;

        public double OxygenWarningFraction = 0.30;
        public double OxygenCriticalFraction = 0.10;

        public long InventoryBaseCapacityUnits = 10;

        public long CreditsPerUnit = 1;
        public long FuelPerUnit = 1;

        /// <summary>Fuel needed to fly home. Deliberately far above what M1 can produce.</summary>
        public long FuelReturnTarget = 1_000_000;

        public int DebrisCount = 300;
        public ulong WorldSeed = 20261207UL;

        public DebrisFieldSettings Field = new DebrisFieldSettings();
        public List<DebrisTypeDefinition> DebrisTypes = new List<DebrisTypeDefinition>();
        public List<UpgradeDefinition> Upgrades = new List<UpgradeDefinition>();

        /// <summary>
        /// Prototype defaults from docs/BALANCE.md (M2): bigger debris is worth more units, and the
        /// shop on the mother ship sells three branches of three levels each.
        /// </summary>
        public static GameBalance CreatePrototypeDefaults()
        {
            var b = new GameBalance();
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "bolt", DisplayName = "Болт", Units = 1, SpawnWeight = 3, MinScale = 0.25f, MaxScale = 0.4f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "wire", DisplayName = "Провод", Units = 1, SpawnWeight = 2, MinScale = 0.35f, MaxScale = 0.6f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "board", DisplayName = "Плата", Units = 1, SpawnWeight = 2, MinScale = 0.35f, MaxScale = 0.55f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "panel", DisplayName = "Обшивка", Units = 2, SpawnWeight = 1.5, MinScale = 0.5f, MaxScale = 0.9f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "tank", DisplayName = "Обломок бака", Units = 3, SpawnWeight = 1, MinScale = 0.5f, MaxScale = 0.8f });

            // Cargo hold (units). "capacity_1" keeps its M1 id so existing saves stay valid.
            AddChain(b, UpgradeEffectKind.InventoryCapacity,
                ("capacity_1", "Грузовая сетка Mk II", 20, 20),
                ("capacity_2", "Грузовая сетка Mk III", 40, 30),
                ("capacity_3", "Грузовой контейнер", 70, 45));

            // Oxygen tank (seconds).
            AddChain(b, UpgradeEffectKind.OxygenCapacity,
                ("oxygen_1", "Большой баллон кислорода", 15, 180),
                ("oxygen_2", "Сдвоенный баллон кислорода", 30, 240),
                ("oxygen_3", "Регенератор кислорода", 50, 320));

            // Jetpack (percent of base speed).
            AddChain(b, UpgradeEffectKind.JetpackSpeedPercent,
                ("jetpack_1", "Форсунки ранца", 15, 125),
                ("jetpack_2", "Усиленный ранец", 30, 150),
                ("jetpack_3", "Ранец «Комета»", 50, 180));
            return b;
        }

        private static void AddChain(GameBalance b, UpgradeEffectKind effect, params (string id, string name, long cost, long value)[] levels)
        {
            string previous = string.Empty;
            foreach (var (id, name, cost, value) in levels)
            {
                b.Upgrades.Add(new UpgradeDefinition
                {
                    Id = id,
                    DisplayName = name,
                    CostCredits = cost,
                    Effect = effect,
                    EffectValue = value,
                    RequiresUpgradeId = previous,
                });
                previous = id;
            }
        }

        public GameBalance Clone()
        {
            var copy = (GameBalance)MemberwiseClone();
            copy.Field = Field?.Clone();
            copy.DebrisTypes = new List<DebrisTypeDefinition>();
            foreach (var t in DebrisTypes)
            {
                copy.DebrisTypes.Add(t.Clone());
            }

            copy.Upgrades = new List<UpgradeDefinition>();
            foreach (var u in Upgrades)
            {
                copy.Upgrades.Add(u.Clone());
            }

            return copy;
        }

        /// <summary>Above this many pieces <see cref="Validate"/> stops generating the field to price it exactly.</summary>
        public const int ExactFieldCheckLimit = 200_000;

        /// <summary>
        /// Total logical units of the generated field (sum over all pieces). Deterministic for a
        /// given seed and settings.
        /// </summary>
        public long ComputeFieldUnits()
        {
            long total = 0;
            foreach (var spawn in DebrisFieldGenerator.Generate(this))
            {
                total = checked(total + spawn.Units);
            }

            return total;
        }

        private bool HasPrerequisiteCycle(UpgradeDefinition start)
        {
            var seen = new HashSet<string>();
            var current = start;
            while (current != null && !string.IsNullOrEmpty(current.RequiresUpgradeId))
            {
                if (!seen.Add(current.Id))
                {
                    return true;
                }

                current = FindUpgrade(current.RequiresUpgradeId);
                if (current == start)
                {
                    return true;
                }
            }

            return false;
        }

        public UpgradeDefinition FindUpgrade(string id)
        {
            foreach (var u in Upgrades)
            {
                if (u.Id == id)
                {
                    return u;
                }
            }

            return null;
        }

        /// <summary>
        /// Checks the configuration for values that would break the game: non-positive
        /// capacities, invalid types, duplicate ids, or progression dead ends (an upgrade
        /// that costs more credits than the whole field can ever produce).
        /// Returns an empty list when the config is valid.
        /// </summary>
        public List<string> Validate()
        {
            var errors = new List<string>();

            if (!(OxygenCapacitySeconds > 0) || !SafeMath.IsFinite(OxygenCapacitySeconds))
            {
                errors.Add("OxygenCapacitySeconds must be a positive finite number.");
            }

            if (!(OxygenDrainPerSecond > 0) || !SafeMath.IsFinite(OxygenDrainPerSecond))
            {
                errors.Add("OxygenDrainPerSecond must be a positive finite number.");
            }

            if (!(OxygenRefillPerSecond > 0) || !SafeMath.IsFinite(OxygenRefillPerSecond))
            {
                errors.Add("OxygenRefillPerSecond must be a positive finite number.");
            }

            if (!(OxygenCriticalFraction >= 0 && OxygenCriticalFraction < OxygenWarningFraction && OxygenWarningFraction < 1))
            {
                errors.Add("Oxygen thresholds must satisfy 0 <= critical < warning < 1.");
            }

            if (InventoryBaseCapacityUnits <= 0)
            {
                errors.Add("InventoryBaseCapacityUnits must be positive.");
            }

            if (CreditsPerUnit < 0 || FuelPerUnit < 0)
            {
                errors.Add("Rewards per unit must not be negative.");
            }

            if (FuelReturnTarget <= 0)
            {
                errors.Add("FuelReturnTarget must be positive.");
            }

            if (DebrisCount < 0)
            {
                errors.Add("DebrisCount must not be negative.");
            }

            if (Field == null)
            {
                errors.Add("Field settings are missing.");
            }
            else if (!(Field.OuterRadius > Field.SafeRadius) || Field.SafeRadius < 0 || Field.ClusterCount < 0)
            {
                errors.Add("Field radii must satisfy 0 <= SafeRadius < OuterRadius and ClusterCount >= 0.");
            }

            if (DebrisTypes == null || DebrisTypes.Count == 0)
            {
                errors.Add("At least one debris type is required.");
            }
            else
            {
                var typeIds = new HashSet<string>();
                double totalWeight = 0;
                foreach (var t in DebrisTypes)
                {
                    if (t == null || string.IsNullOrEmpty(t.Id))
                    {
                        errors.Add("Debris type with empty id.");
                        continue;
                    }

                    if (!typeIds.Add(t.Id))
                    {
                        errors.Add($"Duplicate debris type id '{t.Id}'.");
                    }

                    if (t.Units <= 0)
                    {
                        errors.Add($"Debris type '{t.Id}' must have positive Units.");
                    }

                    if (t.Units > InventoryBaseCapacityUnits)
                    {
                        errors.Add($"Debris type '{t.Id}' is larger than the base inventory and could never be collected.");
                    }

                    if (!(t.SpawnWeight >= 0) || !SafeMath.IsFinite(t.SpawnWeight))
                    {
                        errors.Add($"Debris type '{t.Id}' has an invalid SpawnWeight.");
                    }
                    else
                    {
                        totalWeight += t.SpawnWeight;
                    }

                    if (!(t.MinScale > 0) || t.MaxScale < t.MinScale)
                    {
                        errors.Add($"Debris type '{t.Id}' has invalid scale range.");
                    }
                }

                if (!(totalWeight > 0))
                {
                    errors.Add("Total debris spawn weight must be positive.");
                }
            }

            var upgradeIds = new HashSet<string>();
            long totalUpgradeCost = 0;
            foreach (var u in Upgrades ?? new List<UpgradeDefinition>())
            {
                if (u == null || string.IsNullOrEmpty(u.Id))
                {
                    errors.Add("Upgrade with empty id.");
                    continue;
                }

                if (!upgradeIds.Add(u.Id))
                {
                    errors.Add($"Duplicate upgrade id '{u.Id}'.");
                }

                if (u.CostCredits <= 0)
                {
                    errors.Add($"Upgrade '{u.Id}' must cost a positive amount of credits.");
                }
                else if (!SafeMath.TryAdd(totalUpgradeCost, u.CostCredits, out totalUpgradeCost))
                {
                    errors.Add("Total upgrade cost overflows.");
                }

                if (u.EffectValue <= 0)
                {
                    errors.Add($"Upgrade '{u.Id}' must have a positive EffectValue.");
                }

                if (!string.IsNullOrEmpty(u.RequiresUpgradeId) && FindUpgrade(u.RequiresUpgradeId) == null)
                {
                    errors.Add($"Upgrade '{u.Id}' requires unknown upgrade '{u.RequiresUpgradeId}'.");
                }

                if (u.Effect == UpgradeEffectKind.JetpackSpeedPercent && (u.EffectValue < 100 || u.EffectValue > 500))
                {
                    errors.Add($"Upgrade '{u.Id}': jetpack speed must be 100–500 percent.");
                }

                if (!Enum.IsDefined(typeof(UpgradeEffectKind), u.Effect))
                {
                    errors.Add($"Upgrade '{u.Id}' has an unknown effect.");
                }

                if (HasPrerequisiteCycle(u))
                {
                    errors.Add($"Upgrade '{u.Id}' can never be bought: its prerequisites form a loop.");
                }
            }

            // Progression dead-end check: the finite field must pay for every upgrade.
            // The prototype field is small and deterministic, so its exact value is computed;
            // for huge fields only the guaranteed minimum (every piece of the cheapest type) is used.
            if (errors.Count == 0 && DebrisCount > 0 && DebrisCount <= ExactFieldCheckLimit)
            {
                long fieldUnits = 0;
                bool overflow = false;
                foreach (var spawn in DebrisFieldGenerator.Generate(this))
                {
                    overflow |= !SafeMath.TryAdd(fieldUnits, spawn.Units, out fieldUnits);
                }

                if (!overflow && SafeMath.TryMultiply(fieldUnits, CreditsPerUnit, out long fieldCredits) && fieldCredits < totalUpgradeCost)
                {
                    errors.Add($"Dead end: the whole field pays only {fieldCredits} credits but upgrades cost {totalUpgradeCost}.");
                }

                return errors;
            }

            long minUnitsPerPiece = long.MaxValue;
            foreach (var t in DebrisTypes ?? new List<DebrisTypeDefinition>())
            {
                if (t != null && t.Units > 0 && t.SpawnWeight > 0)
                {
                    minUnitsPerPiece = Math.Min(minUnitsPerPiece, t.Units);
                }
            }

            if (minUnitsPerPiece != long.MaxValue && DebrisCount > 0)
            {
                bool okUnits = SafeMath.TryMultiply(minUnitsPerPiece, DebrisCount, out long guaranteedUnits);
                bool okCredits = SafeMath.TryMultiply(guaranteedUnits, CreditsPerUnit, out long guaranteedCredits);
                if (okUnits && okCredits && guaranteedCredits < totalUpgradeCost)
                {
                    errors.Add($"Dead end: the field guarantees only {guaranteedCredits} credits but upgrades cost {totalUpgradeCost}.");
                }
            }
            else if (totalUpgradeCost > 0)
            {
                errors.Add("Dead end: upgrades exist but the field contains no collectable debris.");
            }

            return errors;
        }
    }
}
