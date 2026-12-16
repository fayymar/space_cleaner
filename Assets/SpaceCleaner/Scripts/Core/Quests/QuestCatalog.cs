using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>M21 quest categories (master plan §7).</summary>
    public enum QuestCategory
    {
        /// <summary>Corporate contracts from Orbitex via VEGA: optional, no penalty for declining.</summary>
        Contract = 0,

        /// <summary>Story: accepted automatically when they appear.</summary>
        Story = 1,

        /// <summary>Research assignments.</summary>
        Research = 2,

        /// <summary>Events (signals, incidents).</summary>
        Event = 3,
    }

    /// <summary>
    /// What a quest asks. Every kind reads authoritative game state (the debris ledger, the sectors, the research, the
    /// wallet), so progress cannot drift from the world and nothing respawns for a quest.
    /// </summary>
    public enum QuestObjectiveKind
    {
        /// <summary>Recycle N units anywhere (counted from acceptance unless <see cref="QuestDefinition.CountsEarlierProgress"/>).</summary>
        RecycleUnits = 0,

        /// <summary>Recycle N units in one sector (same counting rule).</summary>
        RecycleInSector = 1,

        /// <summary>Bring a sector to a cleaned fraction (permille, 0–1000). Always counts what was done before.</summary>
        CleanSector = 2,

        /// <summary>Hold N components of one kind (found by the scanner). Always counts components already held.</summary>
        HoldComponents = 3,

        /// <summary>Finish a research.</summary>
        ResearchTech = 4,

        /// <summary>Open (reach) a sector.</summary>
        ReachSector = 5,

        /// <summary>Have N fuel in the tanks.</summary>
        HaveFuel = 6,
    }

    public sealed class QuestDefinition
    {
        public string Id;
        public QuestCategory Category;
        public string TitleRu, TitleEn;
        public string TextRu, TextEn;

        public QuestObjectiveKind Objective;

        /// <summary>Sector id (RecycleInSector, CleanSector, ReachSector).</summary>
        public string SectorId;

        /// <summary>Component or tech id (HoldComponents, ResearchTech).</summary>
        public string TargetId;

        /// <summary>Units, components, fuel, or permille for CleanSector.</summary>
        public long Amount;

        /// <summary>Progress made before acceptance counts (story quests: what the player already did is not lost).</summary>
        public bool CountsEarlierProgress;

        /// <summary>Available only after this quest was completed (null = none).</summary>
        public string RequiresQuestId;

        /// <summary>Available only after this research (null = none).</summary>
        public string RequiresTechId;

        /// <summary>Available only once this sector is open (null = none).</summary>
        public string RequiresSectorId;

        public long RewardCredits;
        public long RewardFuel;
        public string RewardComponentId;
        public int RewardComponentCount;
    }

    /// <summary>
    /// M21 quest catalogue: data, separately versioned (it never touches the pinned balance defaults). Numbers and texts
    /// are first-pass proposals (docs/M21_QUESTS.md); canon-relevant story quests stay short until the owner approves
    /// the narrative map (M23).
    /// </summary>
    public sealed class QuestCatalog
    {
        public const int DataVersion = 1;

        public readonly List<QuestDefinition> Quests = new List<QuestDefinition>();

        public QuestDefinition Find(string id)
        {
            foreach (var q in Quests)
            {
                if (q.Id == id)
                {
                    return q;
                }
            }

            return null;
        }

        public static QuestCatalog CreateDefaults()
        {
            var c = new QuestCatalog();
            c.Quests.Add(new QuestDefinition
            {
                Id = "q_story_first_batch", Category = QuestCategory.Story, Objective = QuestObjectiveKind.RecycleUnits, Amount = 60, CountsEarlierProgress = true,
                TitleRu = "Первая партия", TitleEn = "The first batch",
                TextRu = "ВЕГА: «Сожгите в камере капсулы первые 60 единиц. Отчётность начинается с первой тонны, сотрудник».",
                TextEn = "VEGA: “Burn the first 60 units in the capsule's chamber. Reporting starts with the first ton, employee.”",
                RewardCredits = 150,
            });
            c.Quests.Add(new QuestDefinition
            {
                Id = "c_landing_quarter", Category = QuestCategory.Contract, Objective = QuestObjectiveKind.CleanSector, SectorId = "landing", Amount = 250,
                RequiresQuestId = "q_story_first_batch",
                TitleRu = "Контракт: чистая орбита", TitleEn = "Contract: a clean orbit",
                TextRu = "«Орбитекс» платит за очистку четверти зоны высадки. Уже убранное засчитывается.",
                TextEn = "Orbitex pays for clearing a quarter of the landing zone. What you already cleared counts.",
                RewardCredits = 1_500, RewardFuel = 500,
            });
            c.Quests.Add(new QuestDefinition
            {
                Id = "c_scrap_quota", Category = QuestCategory.Contract, Objective = QuestObjectiveKind.RecycleUnits, Amount = 3_000,
                RequiresQuestId = "q_story_first_batch",
                TitleRu = "Контракт: квота металлолома", TitleEn = "Contract: the scrap quota",
                TextRu = "Переработайте 3 000 единиц после подписания. Отчёт нужен к квартальному собранию акционеров.",
                TextEn = "Recycle 3,000 units after signing. The report is due for the shareholders' quarterly meeting.",
                RewardCredits = 2_500,
            });
            c.Quests.Add(new QuestDefinition
            {
                Id = "c_belt_salvage", Category = QuestCategory.Contract, Objective = QuestObjectiveKind.RecycleInSector, SectorId = "satellite_belt", Amount = 20_000,
                RequiresSectorId = "satellite_belt",
                TitleRu = "Контракт: спутниковый пояс", TitleEn = "Contract: the satellite belt",
                TextRu = "Переработайте 20 000 единиц из спутникового пояса после подписания.",
                TextEn = "Recycle 20,000 units from the satellite belt after signing.",
                RewardCredits = 12_000, RewardFuel = 5_000,
            });
            c.Quests.Add(new QuestDefinition
            {
                Id = "r_samples", Category = QuestCategory.Research, Objective = QuestObjectiveKind.HoldComponents, TargetId = "data_block", Amount = 2,
                RequiresQuestId = "q_story_first_batch",
                TitleRu = "Исследование: блоки данных", TitleEn = "Research: data blocks",
                TextRu = "Лаборатории нужны два блока данных из обломков. Сканер покажет тайники.",
                TextEn = "The lab needs two data blocks from wrecks. The scanner shows the caches.",
                RewardCredits = 1_200, RewardComponentId = "gyroscope", RewardComponentCount = 1,
            });
            c.Quests.Add(new QuestDefinition
            {
                Id = "r_station", Category = QuestCategory.Research, Objective = QuestObjectiveKind.ResearchTech, TargetId = "t_m13_station_1",
                RequiresQuestId = "c_scrap_quota",
                TitleRu = "Исследование: своя станция", TitleEn = "Research: a station of your own",
                TextRu = "Изучите перерабатывающую станцию: без неё промышленная очистка невозможна.",
                TextEn = "Research the processing station: industrial clearing is impossible without it.",
                RewardCredits = 5_000,
            });
            c.Quests.Add(new QuestDefinition
            {
                Id = "q_story_belt", Category = QuestCategory.Story, Objective = QuestObjectiveKind.ReachSector, SectorId = "satellite_belt", CountsEarlierProgress = true,
                RequiresQuestId = "q_story_first_batch",
                TitleRu = "Дальше от дома", TitleEn = "Further from home",
                TextRu = "ВЕГА: «Зона высадки — для стажёров. Откройте спутниковый пояс».",
                TextEn = "VEGA: “The landing zone is for interns. Open the satellite belt.”",
                RewardCredits = 2_000,
            });
            c.Quests.Add(new QuestDefinition
            {
                Id = "q_story_fuel_tenth", Category = QuestCategory.Story, Objective = QuestObjectiveKind.HaveFuel, Amount = 100_000, CountsEarlierProgress = true,
                RequiresQuestId = "q_story_belt",
                TitleRu = "Десятая часть пути", TitleEn = "A tenth of the way",
                TextRu = "Накопите 100 000 топлива. До Земли — в десять раз больше.",
                TextEn = "Store 100,000 fuel. Earth takes ten times as much.",
                RewardCredits = 4_000,
            });
            return c;
        }

        /// <summary>Problems in the data (empty = valid).</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var q in Quests)
            {
                if (string.IsNullOrEmpty(q.Id) || q.Id.IndexOfAny(new[] { ',', '=', ';', '\n', ':' }) >= 0)
                {
                    problems.Add("Quest id is empty or contains a save separator.");
                    continue;
                }

                if (!ids.Add(q.Id))
                {
                    problems.Add("Quest " + q.Id + " is listed twice.");
                }

                if (string.IsNullOrEmpty(q.TitleRu) || string.IsNullOrEmpty(q.TitleEn) || string.IsNullOrEmpty(q.TextRu) || string.IsNullOrEmpty(q.TextEn))
                {
                    problems.Add("Quest " + q.Id + " lacks a Russian or English text.");
                }

                if (q.Amount < 0 || q.RewardCredits < 0 || q.RewardFuel < 0 || q.RewardComponentCount < 0)
                {
                    problems.Add("Quest " + q.Id + " has a negative amount or reward.");
                }

                if (q.Objective == QuestObjectiveKind.CleanSector && (q.Amount <= 0 || q.Amount > 1000))
                {
                    problems.Add("Quest " + q.Id + ": a cleaned share is given in permille (1–1000).");
                }
            }

            foreach (var q in Quests)
            {
                if (q.RequiresQuestId != null && Find(q.RequiresQuestId) == null)
                {
                    problems.Add("Quest " + q.Id + " requires an unknown quest " + q.RequiresQuestId + ".");
                }

                for (var p = q.RequiresQuestId != null ? Find(q.RequiresQuestId) : null; p != null; p = p.RequiresQuestId != null ? Find(p.RequiresQuestId) : null)
                {
                    if (p == q)
                    {
                        problems.Add("Quest " + q.Id + " requires itself through a chain.");
                        break;
                    }
                }
            }

            return problems;
        }
    }

    public enum QuestStatus
    {
        /// <summary>Conditions not met yet: not shown.</summary>
        Locked = 0,

        /// <summary>Offered (a contract waits for the player's answer).</summary>
        Available = 1,
        Active = 2,
        Completed = 3,

        /// <summary>A declined contract: no penalty, it can be taken later.</summary>
        Declined = 4,

        /// <summary>The world can no longer satisfy it (nothing respawns): closed without a penalty.</summary>
        Impossible = 5,
    }

    public enum QuestOutcome
    {
        Ok = 0,
        Unknown = 1,
        WrongState = 2,
        TrackLimit = 3,
        RewardOverflow = 4,
    }
}
