using System;
using System.Collections.Generic;
using System.Reflection;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// Upgrades a balance saved by an older version of the game to the current defaults without
    /// losing the designer's edits. It is a three-way merge per field: a value still equal to the
    /// old default takes the new default; a value the designer changed is kept. Debris types and
    /// upgrades are matched by id; new ones are added, ones the designer added are kept.
    /// </summary>
    public static class BalanceMigration
    {
        /// <summary>Version 0/1 = M1 (one upgrade, all debris worth 1 unit). Version 2 = M2.</summary>
        public const int CurrentVersion = 2;

        /// <summary>The M1 defaults exactly as they shipped, frozen for comparison.</summary>
        public static GameBalance M1Defaults()
        {
            var b = new GameBalance();
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "bolt", DisplayName = "Болт", Units = 1, SpawnWeight = 3, MinScale = 0.25f, MaxScale = 0.4f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "wire", DisplayName = "Провод", Units = 1, SpawnWeight = 2, MinScale = 0.35f, MaxScale = 0.6f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "board", DisplayName = "Плата", Units = 1, SpawnWeight = 2, MinScale = 0.35f, MaxScale = 0.55f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "panel", DisplayName = "Обшивка", Units = 1, SpawnWeight = 1.5, MinScale = 0.5f, MaxScale = 0.9f });
            b.DebrisTypes.Add(new DebrisTypeDefinition { Id = "tank", DisplayName = "Обломок бака", Units = 1, SpawnWeight = 1, MinScale = 0.5f, MaxScale = 0.8f });
            b.Upgrades.Add(new UpgradeDefinition
            {
                Id = "capacity_1",
                DisplayName = "Грузовая сетка Mk II",
                CostCredits = 20,
                Effect = UpgradeEffectKind.InventoryCapacity,
                EffectValue = 20,
            });
            return b;
        }

        /// <summary>
        /// Returns a migrated copy of <paramref name="existing"/>. <paramref name="notes"/> receives
        /// one human-readable line per decision worth reporting (kept edits, added items).
        /// Balances already at <see cref="CurrentVersion"/> are returned as a plain copy.
        /// </summary>
        public static GameBalance Migrate(GameBalance existing, int fromVersion, List<string> notes)
        {
            notes = notes ?? new List<string>();
            var current = GameBalance.CreatePrototypeDefaults();
            if (existing == null)
            {
                notes.Add("No balance found: using the current defaults.");
                return current;
            }

            if (fromVersion >= CurrentVersion)
            {
                return existing.Clone();
            }

            var oldDefaults = M1Defaults();
            var result = existing.Clone();

            MergeFields(result, oldDefaults, current, "Balance", notes);
            result.Field = result.Field ?? current.Field.Clone();
            MergeFields(result.Field, oldDefaults.Field, current.Field, "Field", notes);

            result.DebrisTypes = MergeById(
                result.DebrisTypes, oldDefaults.DebrisTypes, current.DebrisTypes,
                t => t.Id, t => t.Clone(), "Debris type", notes);
            result.Upgrades = MergeById(
                result.Upgrades, oldDefaults.Upgrades, current.Upgrades,
                u => u.Id, u => u.Clone(), "Upgrade", notes);
            return result;
        }

        private static List<T> MergeById<T>(List<T> existing, List<T> oldDefaults, List<T> newDefaults,
            Func<T, string> id, Func<T, T> clone, string label, List<string> notes) where T : class
        {
            var byId = new Dictionary<string, T>();
            foreach (var item in existing ?? new List<T>())
            {
                if (item != null && !string.IsNullOrEmpty(id(item)) && !byId.ContainsKey(id(item)))
                {
                    byId[id(item)] = item;
                }
            }

            var oldById = new Dictionary<string, T>();
            foreach (var item in oldDefaults)
            {
                oldById[id(item)] = item;
            }

            // Current defaults first (their order defines the shop levels), then the designer's own items.
            var result = new List<T>();
            var used = new HashSet<string>();
            foreach (var fresh in newDefaults)
            {
                string key = id(fresh);
                used.Add(key);
                if (byId.TryGetValue(key, out var mine))
                {
                    if (oldById.TryGetValue(key, out var old))
                    {
                        MergeFields(mine, old, fresh, label + " '" + key + "'", notes);
                    }

                    result.Add(mine);
                }
                else
                {
                    result.Add(clone(fresh));
                    notes.Add(label + " '" + key + "' added.");
                }
            }

            foreach (var item in existing ?? new List<T>())
            {
                if (item != null && !used.Contains(id(item)))
                {
                    used.Add(id(item));
                    result.Add(item);
                    notes.Add(label + " '" + id(item) + "' is your own and was kept.");
                }
            }

            return result;
        }

        /// <summary>Per simple field (numbers, strings, enums): unchanged from the old default → new default.</summary>
        private static void MergeFields(object target, object oldDefault, object newDefault, string label, List<string> notes)
        {
            if (target == null || oldDefault == null || newDefault == null)
            {
                return;
            }

            foreach (var field in target.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var type = field.FieldType;
                if (!(type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)))
                {
                    continue;
                }

                object mine = field.GetValue(target);
                object old = field.GetValue(oldDefault);
                object fresh = field.GetValue(newDefault);
                if (Equals(mine, old))
                {
                    field.SetValue(target, fresh);
                }
                else if (!Equals(mine, fresh))
                {
                    notes.Add(label + "." + field.Name + ": kept your value " + mine + " (new default " + fresh + ").");
                }
            }
        }
    }
}
