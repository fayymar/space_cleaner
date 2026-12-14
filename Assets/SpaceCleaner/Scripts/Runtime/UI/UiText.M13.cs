using SpaceCleaner.Core;

namespace SpaceCleaner.Gameplay
{
    /// <summary>M13 strings: hand tools, equipment, automation (RU / EN). Short HUD lines, never one message per piece.</summary>
    public static partial class UiText
    {
        // ---------------------------------------------------------------- loadout

        public static string EmptyLoadoutSlot(int slot) => En
            ? "Slot " + slot.ToString(C) + " is empty: choose tools at the equipment terminal on the ship"
            : "Слот " + slot.ToString(C) + " пуст — выберите инструменты в терминале снаряжения на корабле";

        public static string ShopTabLogistics => T("Логистика", "Logistics");
        public static string ShopTabIndustry => T("Индустрия", "Industry");

        public static string EquipmentTerminalPrompt => T("[E] Терминал снаряжения и автоматизации", "[E] Equipment and automation terminal");
        public static string EquipmentTitle => T("СНАРЯЖЕНИЕ", "EQUIPMENT");
        public static string AutomationTitle => T("АВТОМАТИЗАЦИЯ", "AUTOMATION");
        public static string EquipmentTabLoadout => T("Снаряжение", "Loadout");
        public static string EquipmentTabAutomation => T("Автоматизация", "Automation");
        public static string LoadoutHint => T("Руки всегда на клавише 1. Выберите до трёх инструментов на клавиши 2–4; колесо мыши листает их в полёте.",
            "The hands are always on key 1. Pick up to three tools for keys 2–4; the mouse wheel cycles them in flight.");
        public static string LoadoutSlot(int key) => T("Клавиша ", "Key ") + key.ToString(C);
        public static string LoadoutEmpty => T("— пусто —", "— empty —");
        public static string LoadoutNotAtShip => T("Комплект меняется только на корабле, перед вылетом.", "The loadout changes only aboard the ship, before a sortie.");
        public static string LoadoutOwnedTools => T("Купленные инструменты", "Owned tools");
        public static string LoadoutNoTools => T("Пока нет купленных инструментов — магазин корабля, вкладка «Инструменты».", "No tools bought yet: ship shop, “Tools” tab.");
        public static string EquipmentClose => T("Закрыть (Esc)", "Close (Esc)");
        public static string ContainerRecall => T("Вернуть контейнер на корабль", "Recall the container to the ship");
        public static string ContainerRecalled => T("Контейнер в отсеке корабля. Груз сохранён.", "The container is in the ship's bay. Its cargo is kept.");
        public static string ContainerAtShip => T("в отсеке корабля", "in the ship's bay");
        public static string ContainerInSector(string sector) => T("в секторе ", "in ") + sector;

        public static string ToolDescription(ToolKind tool)
        {
            switch (tool)
            {
                case ToolKind.Magnet: return T("Быстро захватывает группы мелкого мусора в широком конусе перед вами.", "Quickly grabs groups of small debris in a wide cone ahead.");
                case ToolKind.Cutter: return T("Точный демонтаж: срезает крепления крупных обломков, сохраняет компоненты.", "Precise dismantling: cuts wreck mounts, keeps the components.");
                case ToolKind.Winch: return T("Гарпун на тросе: подтягивает тяжёлые обломки и буксирует контейнер.", "A harpoon on a cable: reels in heavy debris and tows the container.");
                case ToolKind.GravityCollector: return T("Непрерывный поток мусора из плотных скоплений на большой дистанции.", "A continuous stream of debris from dense clusters, at long range.");
                case ToolKind.CaptureNet: return T("Сеть для компактного облака: забирает пакет за один выстрел.", "A net for a compact cloud: takes a bundle in one shot.");
                case ToolKind.Shredder: return T("Перемалывает крупные фрагменты в компактный груз.", "Grinds large fragments into compact cargo.");
                default: return T("Подбирают один кусок рядом.", "Pick up one piece close by.");
            }
        }

        // ---------------------------------------------------------------- winch

        public static string WinchReady => T("Лебёдка: удерживайте ЛКМ и отпустите — выстрел гарпуном", "Winch: hold and release LMB to fire the harpoon");
        public static string WinchCharging => T("Лебёдка: отпустите ЛКМ для выстрела", "Winch: release LMB to fire");
        public static string WinchFlying => T("Гарпун летит…", "Harpoon in flight…");
        public static string WinchRetracting => T("Гарпун возвращается", "Harpoon returning");

        public static string WinchHooked(float length, float tension, bool container) => (container ? T("Буксир: контейнер", "Towing: container") : T("Зацеплено", "Hooked"))
            + T(" · трос ", " · cable ") + length.ToString("0", C) + T(" м · натяжение ", " m · tension ") + Pct(((int)(tension * 100)).ToString(C))
            + T("   ЛКМ — подтянуть, ПКМ — отцепить", "   LMB reel in, RMB release");

        public static string WinchReleased => T("Трос отцеплен", "Cable released");
        public static string WinchLost => T("Связь с гарпуном потеряна — объект остался в космосе", "Harpoon link lost: the object stays in space");
        public static string WinchSnapped => T("Трос оборвался: объект слишком тяжёлый или слишком далеко", "The cable snapped: the object is too heavy or too far");

        public static string WinchRefused(EquipmentOutcome outcome)
        {
            switch (outcome)
            {
                case EquipmentOutcome.TooSmall: return T("Слишком мелкий объект для гарпуна — возьмите магнит", "Too small for the harpoon: use the magnet");
                case EquipmentOutcome.TooHeavy: return T("Слишком тяжело для этой лебёдки — нужна лебёдка мощнее", "Too heavy for this winch: a stronger winch is needed");
                case EquipmentOutcome.SectorLocked: return T("Сектор закрыт", "The sector is closed");
                case EquipmentOutcome.Busy: return T("Этот объект уже забирает автоматика", "Automation is already taking this object");
                default: return T("Гарпун не зацепился", "The harpoon found no hold");
            }
        }

        // ---------------------------------------------------------------- gravity collector

        public static string GravityStatus(int stream, int collected, bool blocked) => blocked
            ? T("Сборщик: груз полон — поле не берёт новый мусор", "Collector: the hold is full, the field takes nothing more")
            : T("Сборщик: в потоке ", "Collector: in the stream ") + stream.ToString(C) + (collected > 0 ? T(" · собрано ", " · collected ") + collected.ToString(C) : string.Empty);

        // ---------------------------------------------------------------- capture net

        public static string NetPreview(int pieces, long mass, int maxPieces, long maxMass, bool over) =>
            T("Сеть: в зоне ", "Net: in the area ") + pieces.ToString(C) + "/" + maxPieces.ToString(C) + T(" шт · масса ", " pcs · mass ") + mass.ToString(C) + "/" + maxMass.ToString(C)
            + (over ? T(" · не всё влезет", " · not all will fit") : string.Empty) + T("   ЛКМ — выстрел", "   LMB fire");

        public static string NetFlying => T("Сеть летит…", "Net in flight…");
        public static string NetOpening => T("Сеть раскрывается…", "The net opens…");
        public static string NetReturning(int count) => T("Сеть возвращается: ", "Net returning: ") + count.ToString(C) + T(" шт   ПКМ — отпустить", " pcs   RMB release");
        public static string NetCooldown(float seconds) => T("Сеть: перезарядка ", "Net: reloading ") + seconds.ToString("0.0", C) + T(" с", " s");
        public static string NetReleased => T("Пакет отпущен", "The bundle is released");
        public static string NetOverloaded => T("Сеть перегружена: часть мусора осталась", "The net is overloaded: some debris was left");
        public static string NetLeftOver(int count) => T("Не поместилось и отпущено: ", "Did not fit and was let go: ") + count.ToString(C) + T(" шт", " pcs");

        // ---------------------------------------------------------------- shredder

        public static string ShredderAim => T("Измельчитель: наведите на крупный фрагмент и удерживайте ЛКМ", "Shredder: aim at a large fragment and hold LMB");
        public static string ShredderTooSmall => T("Слишком мелко для измельчителя — возьмите магнит", "Too small for the shredder: use the magnet");
        public static string ShredderWorking(float progress) => T("Измельчение ", "Shredding ") + Pct(((int)(progress * 100)).ToString(C));

        // ---------------------------------------------------------------- container

        public static string ContainerName => T("Буксируемый контейнер", "Towable container");
        public static string ContainerFill(long used, long capacity) => Number(used) + " / " + Number(capacity) + T(" ед.", " u");
        public static string ContainerLoad => T("[E] Переложить груз в контейнер", "[E] Move the cargo into the container");
        public static string ContainerUnloadCapsule => T("[E] Сжечь содержимое в капсуле", "[E] Burn the contents in the capsule");
        public static string ContainerUnloadStation => T("[E] Сдать содержимое на станцию", "[E] Hand the contents to the station");
        public static string ContainerUnloading => T("Контейнер разгружается в камеру сжигания…", "The container is being burned in the incinerator…");
        public static string ContainerLoaded(int count) => T("В контейнер переложено: ", "Moved into the container: ") + count.ToString(C) + T(" шт", " pcs");
        public static string ContainerFullMessage => T("Контейнер полон", "The container is full");
        public static string ContainerToStation(long units) => T("На станцию сдано ", "Handed to the station: ") + Units(units);
        public static string ContainerHud(long used, long capacity, bool feeding) => T("Контейнер ", "Container ") + ContainerFill(used, capacity) + (feeding ? T(" · загрузка", " · loading") : string.Empty);

        // ---------------------------------------------------------------- beacons

        public static string BeaconNotOwned => T("Магнитных буёв нет — исследуйте и купите их на корабле", "No magnetic beacons: research and buy them on the ship");
        public static string BeaconDeployed(int left) => T("Буй установлен. Осталось: ", "Beacon deployed. Left: ") + left.ToString(C);
        public static string BeaconRetrievePrompt => T("[E] Забрать буй", "[E] Pick the beacon up");
        public static string BeaconTakePrompt(long used, long capacity) => T("[E] Забрать груз буя · ", "[E] Take the beacon's cargo · ") + ContainerFill(used, capacity);
        public static string BeaconRetrieved => T("Буй снят", "Beacon picked up");
        public static string BeaconTaken(int count) => T("Из буя взято: ", "Taken from the beacon: ") + count.ToString(C) + T(" шт", " pcs");

        public static string BeaconRefused(EquipmentOutcome outcome)
        {
            switch (outcome)
            {
                case EquipmentOutcome.LimitReached: return T("Все буи уже установлены — снимите один (E у буя)", "All beacons are deployed: pick one up (E at a beacon)");
                case EquipmentOutcome.SectorLocked: return T("Сектор закрыт", "The sector is closed");
                default: return T("Буй можно поставить только в секторе с мусором", "A beacon can only be deployed in a debris sector");
            }
        }

        // ---------------------------------------------------------------- station

        public static string StationDeliverPrompt => T("[E] Сдать груз на переработку", "[E] Hand the cargo in for recycling");
        public static string StationStatus(long used, long capacity, float rate) => T("Станция: буфер ", "Station: buffer ") + ContainerFill(used, capacity) + T(" · ", " · ") + Number((long)rate) + T(" ед./с", " u/s");
        public static string StationDelivered(int count) => T("Сдано на переработку: ", "Handed in for recycling: ") + count.ToString(C) + T(" шт", " pcs");
        public static string StationBufferFull => T("Буфер станции полон — подождите переработки", "The station buffer is full: wait for processing");
        public static string StationProcessedBatch(long units) => T("Станция переработала ", "The station processed ") + Units(units);
        public static string StationName => T("Перерабатывающая станция", "Recycling station");
        public static string StationNotOwned => T("не куплена", "not bought");
        public static string StationNotPlaced => T("не размещена", "not placed");
        public static string StationPlaceIn => T("Разместить в:", "Place in:");

        // ---------------------------------------------------------------- automation screen

        public static string AutoCollectors => T("Дроны-сборщики", "Collector drones");
        public static string AutoHaulers => T("Дроны-транспортировщики", "Hauler drones");
        public static string AutoDismantlers => T("Дроны-демонтажники", "Dismantler drones");
        public static string AutoBeacons => T("Магнитные буи", "Magnetic beacons");
        public static string AutoContainer => T("Контейнер", "Container");
        public static string AutoVessel => T("Корабль-сборщик", "Salvage vessel");
        public static string AutoProblems => T("Проблемы логистики", "Logistics problems");
        public static string AutoNoProblems => T("Проблем нет", "No problems");
        public static string AutoFollowCapsule => T("за капсулой", "follow the capsule");
        public static string AutoSector => T("Сектор:", "Sector:");
        public static string AutoPriorityFullest => T("Приоритет: самые полные", "Priority: fullest first");
        public static string AutoPriorityNearest => T("Приоритет: ближайшие", "Priority: nearest first");
        public static string AutoAssign => T("Назначить", "Assign");
        public static string AutoRecall => T("Отозвать", "Recall");
        public static string AutoNone => T("нет", "none");
        public static string AutoCount(int working, int total) => working.ToString(C) + " / " + total.ToString(C) + T(" в работе", " working");
        public static string AutoRate(double unitsPerSecond) => Number((long)System.Math.Round(unitsPerSecond * 60)) + T(" ед./мин", " u/min");
        public static string AutoBeaconLine(int index, string sector, long used, long capacity) => T("Буй ", "Beacon ") + (index + 1).ToString(C) + " · " + sector + " · " + ContainerFill(used, capacity);

        public static string VesselStatusName(VesselStatus status)
        {
            switch (status)
            {
                case VesselStatus.Transit: return T("в пути", "in transit");
                case VesselStatus.Working: return T("работает", "working");
                case VesselStatus.HoldFull: return T("трюм полон", "hold full");
                case VesselStatus.AreaClean: return T("область очищена", "area clean");
                case VesselStatus.Unloading: return T("разгружается", "unloading");
                default: return T("на стоянке", "docked");
            }
        }

        public static string Problem(string code, System.Func<int, string> sectorName)
        {
            int colon = code.IndexOf(':');
            string key = colon > 0 ? code.Substring(0, colon) : code;
            switch (key)
            {
                case "beacon_full": return T("Буй ", "Beacon ") + (int.Parse(code.Substring(colon + 1), C) + 1).ToString(C) + T(" заполнен — нужен транспортировщик или разгрузка вручную", " is full: a hauler or manual emptying is needed");
                case "haulers_no_sector": return T("Транспортировщикам негде работать: капсула не в секторе и сектор не назначен", "Haulers have nowhere to work: the capsule is not in a sector and none is assigned");
                case "haulers_no_destination": return T("Транспортировщикам некуда везти: нужна станция в секторе или капсула рядом", "Haulers have nowhere to deliver: a station in the sector or the capsule nearby is needed");
                case "station_not_placed": return T("Станция куплена, но не размещена", "The station is bought but not placed");
                case "station_buffer_full": return T("Буфер станции полон", "The station buffer is full");
                case "vessel_idle": return T("Корабль-сборщик стоит без задания", "The salvage vessel has no assignment");
                case "vessel_full": return T("Трюм корабля-сборщика полон: нужна станция в секторе или транспортировщики", "The vessel's hold is full: a station in the sector or haulers are needed");
                case "vessel_area_clean": return T("Рабочая область корабля очищена — назначьте новую", "The vessel's work area is clean: assign a new one");
                case "dismantlers_no_sector": return T("Демонтажникам негде работать", "Dismantlers have nowhere to work");
                default: return code;
            }
        }

        /// <summary>What an equipment tier gives (shop and technology tree), from the config; null for a non-equipment branch.</summary>
        public static string EquipmentTierEffect(UpgradeEffectKind branch, int tier, EquipmentSettings e)
        {
            if (e == null || e.IsEmpty)
            {
                return null;
            }

            string m = T(" м", " m");
            switch (branch)
            {
                case UpgradeEffectKind.WinchTier:
                    return T("трос ", "cable ") + Pick(e.Winch.CableLengthByTier, tier).ToString("0", C) + m + T(", тяга ", ", pull ") + (Pick(e.Winch.MaxForceByTier, tier) / 1000f).ToString("0.#", C) + T(" кН", " kN");
                case UpgradeEffectKind.GravityTier:
                    return T("поле ", "field ") + Pick(e.Gravity.RangeByTier, tier).ToString("0", C) + m + ", " + Pick(e.Gravity.FieldAngleByTier, tier).ToString("0", C) + "°, "
                           + Pick(e.Gravity.PiecesPerSecondByTier, tier).ToString("0.#", C) + T(" шт/с", " pcs/s");
                case UpgradeEffectKind.NetTier:
                    return T("радиус ", "radius ") + Pick(e.Net.RadiusByTier, tier).ToString("0.#", C) + m + T(", до ", ", up to ") + PickInt(e.Net.MaxPiecesByTier, tier).ToString(C) + T(" шт", " pcs");
                case UpgradeEffectKind.ShredderTier:
                    return T("скорость ", "speed ") + Pick(e.Shredder.UnitsPerSecondByTier, tier).ToString("0.#", C) + T(" ед./с, сжатие ×", " u/s, press ×") + Pick(e.Shredder.CompactRatioByTier, tier).ToString("0.#", C);
                case UpgradeEffectKind.ContainerTier:
                    return T("вместимость ", "capacity ") + Units(PickLong(e.Container.CapacityByTier, tier));
                case UpgradeEffectKind.CompactorTier:
                    return T("сжатие ×", "press ×") + Pick(e.Compactor.RatioByTier, tier).ToString("0.#", C);
                case UpgradeEffectKind.BeaconTier:
                    return T("радиус ", "radius ") + Pick(e.Beacon.RadiusByTier, tier).ToString("0", C) + m;
                case UpgradeEffectKind.StationTier:
                    return T("переработка ", "processing ") + Pick(e.Station.UnitsPerSecondByTier, tier).ToString("0.#", C) + T(" ед./с, шлюзов ", " u/s, bays ") + PickInt(e.Station.IntakeBaysByTier, tier).ToString(C);
                case UpgradeEffectKind.VesselTier:
                    return T("сбор ", "collects ") + Pick(e.Vessel.UnitsPerSecondByTier, tier).ToString("0.#", C) + T(" ед./с", " u/s");
                default:
                    return null;
            }
        }

        private static int PickInt(int[] values, int tier) => values == null || values.Length == 0 ? 0 : values[System.Math.Max(0, System.Math.Min(tier, values.Length) - 1)];

        private static long PickLong(long[] values, int tier) => values == null || values.Length == 0 ? 0 : values[System.Math.Max(0, System.Math.Min(tier, values.Length) - 1)];

        // ---------------------------------------------------------------- strategic table

        public static string RecommendedTools => T("Рекомендуемое снаряжение:", "Recommended loadout:");
        public static string MapNotOwnedMark => T("(не куплено)", "(not bought)");
        public static string VesselAssigned(string sector) => T("Корабль-сборщик летит: ", "The salvage vessel heads to ") + sector;

        public static string VesselAssignHere => T("Назначить корабль-сборщик сюда", "Assign the salvage vessel here");
        public static string StationPlaceHere => T("Разместить станцию здесь", "Place the station here");

        public static string EquipmentOutcomeText(EquipmentOutcome o)
        {
            switch (o)
            {
                case EquipmentOutcome.Ok: return T("Готово", "Done");
                case EquipmentOutcome.NotOwned: return T("Не куплено", "Not bought");
                case EquipmentOutcome.NotAtShip: return T("Только на корабле", "Only aboard the ship");
                case EquipmentOutcome.SectorLocked: return T("Сектор закрыт", "The sector is closed");
                case EquipmentOutcome.LimitReached: return T("Достигнут предел", "Limit reached");
                case EquipmentOutcome.Busy: return T("Сначала разгрузите", "Unload it first");
                case EquipmentOutcome.Full: return T("Хранилище не пусто", "The store is not empty");
                case EquipmentOutcome.NotFound: return T("Не найдено", "Not found");
                case EquipmentOutcome.TooFar: return T("Слишком далеко", "Too far");
                case EquipmentOutcome.Empty: return T("Пусто", "Empty");
                case EquipmentOutcome.InvalidTarget: return T("Неподходящая цель", "Not a valid target");
                case EquipmentOutcome.Protected: return T("Защищено от переработки", "Protected from processing");
                case EquipmentOutcome.TooHeavy: return T("Слишком тяжело", "Too heavy");
                case EquipmentOutcome.TooSmall: return T("Слишком мелко", "Too small");
                case EquipmentOutcome.NotPlaced: return T("Не размещено", "Not placed");
                default: return T("Недоступно", "Not available");
            }
        }
    }
}
