using System;
using System.Collections.Generic;

namespace SpaceCleaner.Core
{
    /// <summary>M19: the capsule's development stage. It follows what was really bought; there is no separate hull to buy.</summary>
    public enum CapsuleStage
    {
        /// <summary>I — work capsule: small hold, basic burner, oxygen station, simple panel.</summary>
        Work = 1,

        /// <summary>II — cargo capsule: bigger hold, better life support.</summary>
        Cargo = 2,

        /// <summary>III — industrial shuttle: heavy processing, towing, better scanning.</summary>
        Industrial = 3,

        /// <summary>IV — mobile work station: large capacity, experimental tech, automation.</summary>
        MobileStation = 4,
    }

    /// <summary>M20: the mother ship's development stage (an orbital factory, never a warship).</summary>
    public enum MothershipStage
    {
        /// <summary>I — corporate work base.</summary>
        Base = 1,

        /// <summary>II — developed lab and hangar.</summary>
        LabAndHangar = 2,

        /// <summary>III — industrial centre.</summary>
        IndustrialCentre = 3,

        /// <summary>IV — orbital mega-complex.</summary>
        MegaComplex = 4,
    }

    /// <summary>M20: rooms of the mother ship (modules on the central core). Stable ids: saves and art refer to them.</summary>
    public enum ShipRoom
    {
        Hangar = 0,
        WorkCentre = 1,
        Shop = 2,
        Equipment = 3,
        Laboratory = 4,
        Workshop = 5,
        IndustrialTerminal = 6,
        ProcessingBay = 7,
        Bridge = 8,
        StrategyTable = 9,
        Cabin = 10,
        Archive = 11,
        TechnicalDeck = 12,
        Observatory = 13,
        DroneBay = 14,
    }

    /// <summary>What still keeps a room closed (shown on its door; no repairs, no upkeep).</summary>
    public enum RoomRequirement
    {
        None = 0,
        ResearchSlots = 1,
        Drones = 2,
        Station = 3,
        ProcessingModule = 4,
        Vessel = 5,
        SecondSector = 6,
    }

    /// <summary>
    /// M19/M20: stages and rooms are DERIVED from authoritative state (upgrades, modules, research, sectors), never
    /// stored: a save cannot disagree with them, old saves get the right stage on load, and art can be swapped per stage
    /// without touching game logic. The rules are a first proposal (docs/M19_M20_SHIPS.md) for the owner to tune.
    /// </summary>
    public sealed partial class GameSession
    {
        public int OwnedLevels(UpgradeEffectKind effect)
        {
            int n = 0;
            foreach (var u in _balance.Upgrades)
            {
                if (u.Effect == effect && Upgrades.IsOwned(u.Id))
                {
                    n++;
                }
            }

            return n;
        }

        public CapsuleStage CapsuleStage
        {
            get
            {
                bool cargo = OwnedLevels(UpgradeEffectKind.InventoryCapacity) >= 2 && OwnedLevels(UpgradeEffectKind.OxygenCapacity) >= 1;
                if (!cargo)
                {
                    return CapsuleStage.Work;
                }

                bool industrial = (WinchTier > 0 || ShredderTier > 0 || CompactorTier > 0) && ScannerTier >= 2;
                if (!industrial)
                {
                    return CapsuleStage.Cargo;
                }

                bool station = DroneCount > 0 && ContainerTier > 0 && GravityTier > 0;
                return station ? CapsuleStage.MobileStation : CapsuleStage.Industrial;
            }
        }

        public MothershipStage MothershipStage
        {
            get
            {
                bool lab = LabSlots >= 2 && DroneCount > 0;
                if (!lab)
                {
                    return MothershipStage.Base;
                }

                bool industry = StationTier > 0 && InstalledModuleCount > 0;
                if (!industry)
                {
                    return MothershipStage.LabAndHangar;
                }

                return VesselTier > 0 && InstalledModuleCount >= 4 ? MothershipStage.MegaComplex : MothershipStage.IndustrialCentre;
            }
        }

        /// <summary>What keeps a room closed (None = open). Core rooms are always open.</summary>
        public RoomRequirement RoomRequirementOf(ShipRoom room)
        {
            switch (room)
            {
                case ShipRoom.Laboratory:
                case ShipRoom.Archive:
                    return RoomRequirement.None; // the lab exists from the start (research), the archive keeps mail
                case ShipRoom.Observatory:
                    return LabSlots >= 2 ? RoomRequirement.None : RoomRequirement.ResearchSlots;
                case ShipRoom.DroneBay:
                case ShipRoom.Workshop:
                    return DroneCount > 0 ? RoomRequirement.None : RoomRequirement.Drones;
                case ShipRoom.IndustrialTerminal:
                    return StationTier > 0 ? RoomRequirement.None : RoomRequirement.Station;
                case ShipRoom.ProcessingBay:
                    return StationTier > 0 || InstalledModuleCount > 0 ? RoomRequirement.None : RoomRequirement.Station;
                case ShipRoom.TechnicalDeck:
                    return InstalledModuleCount > 0 ? RoomRequirement.None : RoomRequirement.ProcessingModule;
                case ShipRoom.StrategyTable:
                    return UnlockedSectorCount >= 2 ? RoomRequirement.None : RoomRequirement.SecondSector;
                default:
                    return RoomRequirement.None; // hangar, work centre, shop, equipment, bridge, cabin
            }
        }

        public bool IsRoomOpen(ShipRoom room) => RoomRequirementOf(room) == RoomRequirement.None;

        /// <summary>Open rooms, in id order (stable for the views and the tests).</summary>
        public void OpenRooms(List<ShipRoom> into)
        {
            into.Clear();
            foreach (ShipRoom r in Enum.GetValues(typeof(ShipRoom)))
            {
                if (IsRoomOpen(r))
                {
                    into.Add(r);
                }
            }
        }
    }
}
