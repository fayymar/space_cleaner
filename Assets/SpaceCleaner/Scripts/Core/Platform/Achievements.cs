using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>One achievement: a stable id (also the future Steam API name) and the rule that earns it.</summary>
    public sealed class AchievementDefinition
    {
        public AchievementDefinition(string id, string nameRu, string nameEn, Func<GameSession, bool> earned)
        {
            Id = id;
            NameRu = nameRu;
            NameEn = nameEn;
            Earned = earned;
        }

        /// <summary>Upper-case id, used as the Steamworks "API name" later. Never rename a shipped one.</summary>
        public string Id { get; }

        public string NameRu { get; }

        public string NameEn { get; }

        public Func<GameSession, bool> Earned { get; }
    }

    /// <summary>
    /// M10 (proposal): the list of achievements, computed only from the session and its story state, so they
    /// can be re-checked after loading a save and never need their own save records.
    /// </summary>
    public static class AchievementCatalog
    {
        public static readonly IReadOnlyList<AchievementDefinition> All = new List<AchievementDefinition>
        {
            new AchievementDefinition("FIRST_BURN", "Первая тонна", "First Ton", s => s.Ledger.RecycledUnits > 0),
            new AchievementDefinition("LANDING_CLEAN", "Чистая посадка", "Clean Landing", s => s.GetSectorCleanedFraction(0) >= 1.0),
            new AchievementDefinition("GRAVEYARD_OPEN", "Кладбищенский смотритель", "Graveyard Keeper", s => SectorOpen(s, "rocket_graveyard")),
            new AchievementDefinition("BELT_OPEN", "В тени Земли", "In Earth's Shadow", s => SectorOpen(s, "satellite_belt")),
            new AchievementDefinition("FIRST_DRONE", "Помощник", "A Little Help", s => s.DroneCount >= 1),
            new AchievementDefinition("SWARM", "Рой", "The Swarm", s => s.DroneCount >= 5),
            new AchievementDefinition("FIRST_SECRET", "Чёрный ящик", "Black Box", s => s.Story.SecretsFound.Count >= 1),
            new AchievementDefinition("ALL_SECRETS", "Все записи «Метлы»", "The Broom Files", s => s.Story.SecretsFound.Count >= 4),
            new AchievementDefinition("FUEL_READY", "Дорога домой", "The Way Home", s => s.FuelProgress >= 1.0),
            new AchievementDefinition("ENDING_ANY", "Возвращение", "Homecoming", s => s.Story.EndingsSeen.Count >= 1),
            new AchievementDefinition("ENDING_CLEAN_SKY", "Чистое небо", "Clear Sky", s => s.Story.EndingsSeen.Contains("clean_sky")),
            new AchievementDefinition("ENDING_EXPOSURE", "Разоблачение", "Exposure", s => s.Story.EndingsSeen.Contains("exposure")),
            new AchievementDefinition("ENDING_FAMILY", "Дом", "Home", s => s.Story.EndingsSeen.Contains("family_home")),
            new AchievementDefinition("ENDING_EMPLOYEE", "Сотрудник месяца", "Employee of the Month", s => s.Story.EndingsSeen.Contains("employee")),
            new AchievementDefinition("ALL_ENDINGS", "Все финалы", "Every Ending", s => s.Story.EndingsSeen.Count >= 5),
            new AchievementDefinition("CLEAN_100", "Ни одного болта", "Not a Single Bolt", s => s.CleanedFraction >= 1.0),
        };

        public static AchievementDefinition Find(string id)
        {
            foreach (var a in All)
            {
                if (a.Id == id)
                {
                    return a;
                }
            }

            return null;
        }

        /// <summary>Ids of every achievement the session has earned (cheap: a few comparisons each).</summary>
        public static List<string> Evaluate(GameSession session)
        {
            var result = new List<string>();
            if (session == null)
            {
                return result;
            }

            foreach (var a in All)
            {
                if (a.Earned(session))
                {
                    result.Add(a.Id);
                }
            }

            return result;
        }

        private static bool SectorOpen(GameSession s, string id)
        {
            int sector = s.FindSector(id);
            return sector > 0 && s.IsSectorUnlocked(sector);
        }
    }
}
