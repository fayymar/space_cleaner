using System.Collections.Generic;
using System.Text;
using SpaceCleaner.Core;
using UnityEngine;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M12 strings: strategic table, navigation, lab and technology tree, components, scanner (RU / EN).</summary>
    public static partial class UiText
    {
        // ---------------------------------------------------------------- generic

        /// <summary>"2 мин 30 с" / "2 min 30 s"; under a minute "45 с".</summary>
        public static string Duration(double seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
            int m = s / 60;
            s %= 60;
            if (m == 0)
            {
                return s.ToString(C) + T(" с", " s");
            }

            return s == 0 ? m.ToString(C) + T(" мин", " min") : m.ToString(C) + T(" мин ", " min ") + s.ToString(C) + T(" с", " s");
        }

        public static string Metres(float m) => Mathf.RoundToInt(m).ToString(C) + T(" м", " m");

        public static string Mk(int tier)
        {
            string[] roman = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII" };
            return "Mk " + (tier >= 1 && tier <= roman.Length ? roman[tier - 1] : tier.ToString(C));
        }

        // ---------------------------------------------------------------- strategic table and navigation

        public static string TableTitle => T("Стратегический стол", "Strategic table");
        public static string TablePrompt => T("[E] Открыть карту и выбрать сектор", "[E] Open the map and choose a sector");
        public static string MapTitle => T("СТРАТЕГИЧЕСКАЯ КАРТА ОРБИТЫ", "ORBITAL STRATEGIC MAP");
        public static string MapHint => T("ЛКМ — выбрать сектор   Перетаскивание — вращение   Колесо — масштаб   Esc — закрыть",
            "LMB — select a sector   Drag — rotate   Wheel — zoom   Esc — close");
        public static string MapEarth => T("Земля", "Earth");
        public static string MapShip => T("Корабль-база", "Mother ship");
        public static string MapCleaned => T("Очищено", "Cleaned");
        public static string MapDebrisLeft => T("Осталось мусора", "Debris left");
        public static string MapWrecks => T("Крупные обломки", "Large wrecks");
        public static string MapWrecksValue(int left, int total) => left.ToString(C) + T(" из ", " of ") + total.ToString(C)
            + (En ? " intact" : Plural(left, " не разобран", " не разобраны", " не разобраны"));
        public static string MapHazard => T("Опасность", "Hazard");
        public static string MapAccess => T("Доступ", "Access");
        public static string MapOpen => T("открыт", "open");
        public static string MapResearch => T("Исследовательские сигналы", "Research signals");
        public static string MapResearchValue(int sources, int components) => sources == 0
            ? T("не обнаружены", "none detected")
            : T("источников: ", "sources: ") + sources.ToString(C) + T(" (≈", " (≈") + components.ToString(C) + T(" комп.) — координаты неизвестны", " comp.), positions unknown");
        public static string MapDistance => T("От капсулы", "From the capsule");
        public static string MapCurrent => T("ТЕКУЩИЙ ПУНКТ НАЗНАЧЕНИЯ", "CURRENT DESTINATION");
        public static string MapNoDestination => T("не выбран", "none");
        public static string MapCapsuleHere => T("капсула здесь", "capsule here");
        public static string MapSelect => T("Назначить сектор", "Set as destination");
        public static string MapAssigned => T("Назначен", "Destination set");
        public static string MapLockedButton => T("Сектор закрыт", "Sector closed");
        public static string MapClose => T("Закрыть (Esc)", "Close (Esc)");
        public static string MapLegend => T("● открыт   ○ закрыт   ◆ назначен", "● open   ○ closed   ◆ destination");

        public static string HazardLevel(SectorDefinition def)
        {
            if (def == null)
            {
                return T("нет", "none");
            }

            int score = 0;
            score += def.RadiationPerSecond > 0.005 ? 2 : def.RadiationPerSecond > 0 ? 1 : 0;
            score += def.HasStorms ? 1 : 0;
            score += def.Darkness > 0.5f ? 1 : 0;
            string level = score >= 3 ? T("высокая", "high") : score >= 1 ? T("средняя", "medium") : T("низкая", "low");
            var parts = new List<string>();
            if (def.RadiationPerSecond > 0)
            {
                parts.Add(T("радиация", "radiation"));
            }

            if (def.HasStorms)
            {
                parts.Add(T("потоки обломков", "debris streams"));
            }

            if (def.Darkness > 0.5f)
            {
                parts.Add(T("темнота", "darkness"));
            }

            return parts.Count == 0 ? level : level + " — " + string.Join(", ", parts);
        }

        public static string DestinationSet(string sector) => En
            ? "Destination: “" + sector + "”. Board the capsule: the autopilot is ready."
            : "Пункт назначения: «" + sector + "». Садитесь в капсулу — автопилот готов.";

        public static string DestinationRefused(DestinationOutcome outcome) => outcome == DestinationOutcome.SectorLocked
            ? T("Этот сектор ещё закрыт", "This sector is still closed")
            : T("Нельзя выбрать этот сектор", "This sector cannot be chosen");

        // autopilot console (capsule)
        public static string AutopilotTitle => T("АВТОПИЛОТ КАПСУЛЫ", "CAPSULE AUTOPILOT");
        public static string AutopilotRuleSector => T("Из сектора капсула летит только к кораблю-базе.", "From a sector the capsule flies only back to the mother ship.");
        public static string AutopilotRuleShip => T("С корабля — только в сектор, назначенный на стратегическом столе.", "From the ship: only to the sector chosen on the strategic table.");
        public static string AutopilotTarget => T("Пункт назначения", "Destination");

        public static string FlightRefused(FlightCheck check)
        {
            switch (check)
            {
                case FlightCheck.NoDestination: return T("Сектор не выбран: назначьте его на стратегическом столе в зале корабля", "No sector chosen: set one on the strategic table in the ship's hall");
                case FlightCheck.DestinationLocked: return T("Назначенный сектор закрыт — выберите другой на стратегическом столе", "The chosen sector is closed: choose another on the strategic table");
                case FlightCheck.NotTheDestination: return T("С корабля капсула летит только в сектор, назначенный на стратегическом столе", "From the ship the capsule flies only to the sector set on the strategic table");
                case FlightCheck.OnlyToShip: return T("Из сектора — только обратно к кораблю-базе", "From a sector: only back to the mother ship");
                case FlightCheck.AlreadyThere: return T("Капсула уже здесь", "The capsule is already here");
                default: return T("Полёт невозможен", "Cannot fly there");
            }
        }

        // ---------------------------------------------------------------- lab and technologies

        public static string LabTitle => T("Исследовательский терминал", "Research terminal");
        public static string LabPrompt => T("[E] Открыть дерево технологий", "[E] Open the technology tree");
        public static string TreeTitle => T("ТЕХНОЛОГИИ", "TECHNOLOGIES");
        public static string TreeHint => T("Колесо — масштаб   Перетаскивание — перемещение   ЛКМ — выбрать технологию   Esc — закрыть",
            "Wheel — zoom   Drag — pan   LMB — select a technology   Esc — close");
        public static string TreeSlots(int busy, int total) => T("Слоты лаборатории: ", "Lab slots: ") + busy.ToString(C) + " / " + total.ToString(C);
        public static string TreeStorage => T("Склад компонентов", "Component storage");
        public static string TreeEffect => T("Эффект", "Effect");
        public static string TreeNeeds => T("Нужно для исследования", "Required for research");
        public static string TreeRequires => T("Требуется", "Requires");
        public static string TreeResearchTime => T("Время исследования", "Research time");
        public static string TreeEquipment => T("Оборудование", "Equipment");
        public static string TreeNoResearch => T("не требуется", "not needed");
        public static string TreeSlotsBusy => T("Все слоты лаборатории заняты", "All lab slots are busy");
        public static string TreeResearch => T("Исследовать", "Research");
        public static string TreeBuy(long cost) => T("Купить за ", "Buy for ") + Number(cost) + T(" кр.", " cr");
        public static string TreeClose => T("Закрыть (Esc)", "Close (Esc)");
        public static string TreeHave(long have, int need) => Number(have) + " / " + need.ToString(C);
        public static string TreeRunning(double left) => T("идёт, осталось ", "in progress, ") + Duration(left) + T("", " left");
        public static string TreeNothing => T("Нет", "None");

        public static string BranchName(TechBranch b)
        {
            switch (b)
            {
                case TechBranch.LifeSupport: return T("Жизнеобеспечение", "Life support");
                case TechBranch.Mobility: return T("Мобильность", "Mobility");
                case TechBranch.Logistics: return T("Логистика и вместимость", "Logistics & capacity");
                case TechBranch.Salvage: return T("Сбор и демонтаж", "Salvage & dismantling");
                case TechBranch.Automation: return T("Автоматизация", "Automation");
                default: return T("Сканирование и защита", "Scanning & protection");
            }
        }

        public static string TierName(TechTier t)
        {
            switch (t)
            {
                case TechTier.Basic: return T("Базовый", "Basic");
                case TechTier.AdvancedI: return T("Продвинутый I", "Advanced I");
                case TechTier.AdvancedII: return T("Продвинутый II", "Advanced II");
                case TechTier.Industrial: return T("Промышленный", "Industrial");
                case TechTier.Experimental: return T("Экспериментальный", "Experimental");
                default: return T("Финальный", "Final");
            }
        }

        public static string StatusName(TechStatus s)
        {
            switch (s)
            {
                case TechStatus.Locked: return T("Недоступно", "Locked");
                case TechStatus.Available: return T("Доступно для исследования", "Ready to research");
                case TechStatus.MissingComponents: return T("Недостаточно компонентов", "Missing components");
                case TechStatus.Researching: return T("Исследуется", "Researching");
                case TechStatus.Researched: return T("Исследовано", "Researched");
                case TechStatus.AvailableToBuy: return T("Доступно для покупки", "Available to buy");
                case TechStatus.Purchased: return T("Приобретено", "Purchased");
                default: return T("Максимальный уровень", "Max level");
            }
        }

        public static string ResearchRefused(ResearchOutcome o)
        {
            switch (o)
            {
                case ResearchOutcome.MissingComponents: return T("Не хватает компонентов", "Not enough components");
                case ResearchOutcome.NoFreeSlot: return T("Все слоты лаборатории заняты", "All lab slots are busy");
                case ResearchOutcome.Locked: return T("Сначала исследуйте и купите предыдущие технологии", "Research and buy the required technologies first");
                case ResearchOutcome.AlreadyResearched: return T("Уже исследовано", "Already researched");
                case ResearchOutcome.AlreadyRunning: return T("Уже исследуется", "Already being researched");
                case ResearchOutcome.NoResearchNeeded: return T("Исследование не требуется — оборудование продаётся сразу", "No research needed: the equipment is on sale");
                default: return T("Исследование невозможно", "Cannot research this");
            }
        }

        public static string ResearchStarted(string name, double seconds) => En
            ? "Research started: " + name + " (" + Duration(seconds) + "). Keep cleaning: the lab works on its own."
            : "Исследование начато: " + name + " (" + Duration(seconds) + "). Продолжайте сбор — лаборатория работает сама.";

        public static string ResearchCompleted(string name, bool equipment) => En
            ? "Research complete: " + name + (equipment ? ". The equipment is on sale in the lab and the shop." : ".")
            : "Исследование завершено: " + name + (equipment ? ". Оборудование можно купить в лаборатории и магазине." : ".");

        public static string HudResearch(int running, double nearestLeft) => running == 0
            ? string.Empty
            : En
                ? "Lab: " + running.ToString(C) + (running == 1 ? " project, done in " : " projects, next done in ") + Duration(nearestLeft)
                : "Лаборатория: " + running.ToString(C) + Plural(running, " исследование, ", " исследования, ", " исследований, ")
                  + (running == 1 ? "готово через " : "ближайшее через ") + Duration(nearestLeft);

        /// <summary>What a technology gives, from its upgrade (same wording as the shop).</summary>
        public static string TechEffect(TechDefinition t, GameBalance balance)
        {
            var u = balance.FindUpgrade(t.UpgradeId);
            if (u == null)
            {
                return t.Description ?? string.Empty;
            }

            switch (u.Effect)
            {
                case UpgradeEffectKind.ScannerTier:
                {
                    var sc = balance.Research?.Scanner;
                    int tier = (int)u.EffectValue;
                    if (sc == null || tier < 1 || tier > sc.Generations)
                    {
                        return t.Description;
                    }

                    return T("Сканер ", "Scanner ") + Mk(tier) + ": " + Metres(sc.RadiusByTier[tier - 1]) + T(", перезарядка ", ", recharge ") + Duration(sc.CooldownByTier[tier - 1])
                           + T(", подсветка ", ", marks ") + Duration(sc.HighlightByTier[tier - 1]);
                }

                case UpgradeEffectKind.LabSlots:
                    return T("Слотов лаборатории: ", "Lab slots: ") + u.EffectValue.ToString(C);
                case UpgradeEffectKind.MagnetTier:
                case UpgradeEffectKind.CutterTier:
                case UpgradeEffectKind.DroneTier:
                case UpgradeEffectKind.RadiationShieldTier:
                case UpgradeEffectKind.ArmorTier:
                case UpgradeEffectKind.FlashlightTier:
                    return ToolTierEffect(u.Effect, (int)u.EffectValue, balance);
                case UpgradeEffectKind.JetpackSpeedPercent:
                    return BranchEffect(u.Effect, u.EffectValue / 100.0);
                default:
                    return BranchEffect(u.Effect, u.EffectValue);
            }
        }

        // ---------------------------------------------------------------- components

        public static string ShopTabScanner => T("Сканер и лаб.", "Scanner & lab");
        public static string ShopResearchNeeded(string tech) => En ? "research “" + tech + "” in the lab first" : "нужно исследование «" + tech + "» в лаборатории";

        public static string ComponentsHeader => T("КОМПОНЕНТЫ", "COMPONENTS");
        public static string ContainerTitle => T("Технический контейнер", "Technical container");
        public static string ContainerPrompt => T("[E] Открыть контейнер", "[E] Open the container");
        public static string ContainerClosedSector => T("Сектор закрыт", "The sector is closed");

        public static string ComponentList(ResearchSettings r, int[] components)
        {
            var counts = new Dictionary<int, int>();
            var order = new List<int>();
            foreach (int c in components)
            {
                if (!counts.ContainsKey(c))
                {
                    counts[c] = 0;
                    order.Add(c);
                }

                counts[c]++;
            }

            var sb = new StringBuilder();
            foreach (int c in order)
            {
                if (sb.Length > 0)
                {
                    sb.Append(", ");
                }

                sb.Append(c >= 0 && c < r.Components.Count ? r.Components[c].DisplayName : "?");
                if (counts[c] > 1)
                {
                    sb.Append(" ×").Append(counts[c].ToString(C));
                }
            }

            return sb.ToString();
        }

        public static string ComponentsFound(string list, bool fromWreck) => (fromWreck ? T("Из обломка извлечено: ", "Salvaged from the wreck: ") : T("Получено: ", "Received: ")) + list;

        // ---------------------------------------------------------------- scanner

        public static string ScannerName => T("СКАНЕР", "SCANNER");
        public static string ScannerReady => T("готов", "ready");
        public static string ScannerScanning => T("сканирование", "scanning");
        public static string ScannerCharging(float seconds) => T("перезарядка ", "recharge ") + Mathf.CeilToInt(seconds).ToString(C) + T(" с", " s");
        public static string ScannerFound(int n) => T("ценных сигналов: ", "valuable signals: ") + n.ToString(C);

        public static string ScanResult(int valuable, float radius, int hazards)
        {
            string n = valuable.ToString(C);
            string head = valuable > 0
                ? (En
                    ? "Scan: " + n + (valuable == 1 ? " valuable signal found" : " valuable signals found")
                    : "Скан: " + Plural(valuable, "найден " + n + " ценный сигнал", "найдено " + n + " ценных сигнала", "найдено " + n + " ценных сигналов"))
                : T("Скан: в радиусе ", "Scan: no valuable signals within ") + Metres(radius) + T(" ценных сигналов нет", "");
            return hazards > 0 ? head + T("   ⚠ опасность рядом", "   ⚠ hazard nearby") : head;
        }

        public static string MarkerComponentSignal => T("Сигнал компонента", "Component signal");
        public static string MarkerExperimental => T("Экспериментальная технология", "Experimental technology");
        public static string MarkerInsideWreck(string wreck) => T("Внутри: ", "Inside: ") + wreck;
        public static string MarkerNeedsDismantle(string wreck) => T("Требуется демонтаж: ", "Needs dismantling: ") + wreck;
        public static string MarkerContainer => T("Контейнер — открыть [E]", "Container: open [E]");
        public static string MarkerBlackBox => T("Чёрный ящик", "Black box");
        public static string MarkerUnknownSignal => T("Неизвестный сигнал", "Unknown signal");
        public static string MarkerHazardStream => T("Опасность: поток обломков", "Hazard: debris stream");
        public static string MarkerHazardRadiation => T("Опасность: радиация", "Hazard: radiation");
        public static string MarkerTracked => T("отслеживается", "tracked");
        public static string TrackStarted(string what) => T("Отслеживается: ", "Tracking: ") + what;
        public static string TrackCleared => T("Отслеживание снято", "Tracking off");
        public static string TrackNeedsMkVI => T("Отслеживание доступно со сканера Mk VI", "Tracking needs the Mk VI scanner");

        public static string FlashlightState(bool on) => on ? T("Фонарь включён", "Flashlight on") : T("Фонарь выключен", "Flashlight off");

        // ---------------------------------------------------------------- settings and hints

        public static string SettingsScanner => T("Сканер", "Scanner");
        public static string SettingsLongPress => T("Время удержания F для фонаря", "F hold time for the flashlight");
        public static string SettingsScanFx => T("Яркость эффекта сканирования", "Scan effect intensity");
        public static string SettingsScanVolume => T("Громкость сканера", "Scanner volume");
        public static string SettingsScanDebris => T("Отмечать обычный мусор и обломки при сканировании", "Mark ordinary debris and wrecks when scanning");
        public static string SettingsReducedFlashes => T("Уменьшенные вспышки (чувствительность к вспышкам)", "Reduced flashes (flash sensitivity)");
        public static string SettingsValueSeconds(float s) => s.ToString("0.00", C) + T(" с", " s");

        public static string HintScanner => T("F — импульс сканера (удерживать — фонарь)", "F — scanner pulse (hold — flashlight)");
        public static string HintShipHub => T("Стратегический стол — выбор сектора · Лаборатория — исследования", "Strategic table — choose a sector · Lab — research");
    }
}
