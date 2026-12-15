using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceCleaner.Core;

namespace SpaceCleaner.Tests.Core
{
    /// <summary>M12: technology tree, research components, lab timers, navigation rule, save migration, D1 fix.</summary>
    public class TechTreeTests
    {
        [Test]
        public void Defaults_AreValid_SixBranches_EveryUpgradeIsANode()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            Assert.That(b.Validate(), Is.Empty);
            var r = b.Research;
            foreach (TechBranch branch in Enum.GetValues(typeof(TechBranch)))
            {
                Assert.That(r.Techs.Any(t => t.Branch == branch), Is.True, "Branch without technologies: " + branch);
            }

            foreach (var u in b.Upgrades)
            {
                Assert.That(r.TechForUpgrade(u.Id), Is.Not.Null, "Upgrade outside the tree: " + u.Id);
            }

            Assert.That(r.Components.Count, Is.EqualTo(9));
            Assert.That(r.Techs.Count(t => t.Subtree == "scanner"), Is.EqualTo(5), "Scanner Mk II–VI (Mk I is built in).");
        }

        [Test]
        public void BasicTechs_NeedNoResearch_AdvancedOnesNeedComponentsAndTime()
        {
            foreach (var t in GameBalance.CreatePrototypeDefaults().Research.Techs)
            {
                if (t.Tier == TechTier.Basic)
                {
                    Assert.That(t.NeedsResearch, Is.False, t.Id);
                    Assert.That(t.Components, Is.Empty, t.Id);
                }
                else
                {
                    Assert.That(t.ResearchSeconds, Is.GreaterThanOrEqualTo(120), t.Id);
                    Assert.That(t.Components, Is.Not.Empty, t.Id);
                }
            }
        }

        [Test]
        public void ResearchDurations_FollowTheTiers()
        {
            Assert.That(ResearchSettings.DefaultSeconds(TechTier.AdvancedI), Is.InRange(120, 180));
            Assert.That(ResearchSettings.DefaultSeconds(TechTier.AdvancedII), Is.EqualTo(300));
            Assert.That(ResearchSettings.DefaultSeconds(TechTier.Industrial), Is.EqualTo(600));
            Assert.That(ResearchSettings.DefaultSeconds(TechTier.Experimental), Is.InRange(900, 1200));
            Assert.That(ResearchSettings.DefaultSeconds(TechTier.Final), Is.InRange(1500, 1800));
        }

        [Test]
        public void TheWorld_HoldsEnoughComponents_ForTheWholeTree_WithAMargin()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var supply = ResearchValidation.Supply(b, null);
            var demand = new Dictionary<string, long>();
            foreach (var t in b.Research.Techs)
            {
                foreach (var c in t.Components)
                {
                    demand.TryGetValue(c.ComponentId, out long n);
                    demand[c.ComponentId] = n + c.Count;
                }
            }

            foreach (var c in b.Research.Components)
            {
                demand.TryGetValue(c.Id, out long need);
                supply.TryGetValue(c.Id, out long have);
                Assert.That(have, Is.GreaterThanOrEqualTo(need + 1), c.Id + ": at least one spare");
            }
        }

        [Test]
        public void MandatoryCargoTechs_AreResearchable_FromTheLandingZoneAlone()
        {
            // The graveyard needs the cargo module (capacity_4), the satellite belt the barge (capacity_5): both must be
            // payable with the landing zone's components, so no sector is ever needed to open itself.
            var b = GameBalance.CreatePrototypeDefaults();
            var perSector = new List<Dictionary<string, long>[]>();
            ResearchValidation.Supply(b, perSector);
            var pool = new Dictionary<string, long>();
            foreach (var bucket in perSector[0])
            {
                foreach (var pair in bucket)
                {
                    pool.TryGetValue(pair.Key, out long n);
                    pool[pair.Key] = n + pair.Value;
                }
            }

            foreach (string id in new[] { "t_cargo_4", "t_cargo_5" })
            {
                foreach (var c in b.Research.FindTech(id).Components)
                {
                    pool.TryGetValue(c.ComponentId, out long have);
                    Assert.That(have, Is.GreaterThanOrEqualTo(c.Count), id + " needs " + c.ComponentId);
                    pool[c.ComponentId] = have - c.Count;
                }
            }
        }

        [Test]
        public void ComponentDeadEnd_IsReported()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            foreach (var s in b.Research.Sources)
            {
                s.Contents = s.Contents.Select(e => e.Replace("quantum_module", "data_block")).ToList();
            }

            Assert.That(b.Validate(), Has.Some.Contains("quantum_module"));
        }

        [Test]
        public void TechLoops_AndUnknownReferences_AreReported()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            b.Research.FindTech("t_cargo_1").RequiresTechIds.Add("t_cargo_3");
            Assert.That(b.Validate(), Has.Some.Contains("loop"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Research.FindTech("t_cargo_4").Components[0].ComponentId = "nope";
            Assert.That(b.Validate(), Has.Some.Contains("unknown component"));

            b = GameBalance.CreatePrototypeDefaults();
            b.Research.FindTech("t_cargo_4").ResearchSeconds = 0;
            Assert.That(b.Validate(), Has.Some.Contains("no research time"));
        }

        [Test]
        public void ComponentsLockedInASectorThatNeedsThem_IsADeadEnd()
        {
            // The belt opens only when the graveyard is fully clean, which needs the cargo module for its engine blocks;
            // make that module cost quantum modules, which only the belt holds: the simulation must find the dead end.
            // (Even-grid world of data version 8, where the graveyard needs the cargo module; M14: M14Tests.)
            var b = BalanceMigration.M8Defaults();
            Assert.That(b.Validate(), Is.Empty);
            b.Sectors[1].UnlockCleanFraction = 1.0;
            Assert.That(b.Validate(), Is.Empty, "Still fine with credits-only cargo research.");
            b.Research.FindTech("t_cargo_4").Components = new List<ComponentAmount> { new ComponentAmount { ComponentId = "quantum_module", Count = 1 } };
            Assert.That(b.Validate(), Has.Some.Contains("Dead end"));
        }
    }

    public class ComponentSourceTests
    {
        [Test]
        public void Sources_AreDeterministic_AndFinite()
        {
            var a = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            var b = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            Assert.That(a.ComponentSources.Count, Is.EqualTo(b.ComponentSources.Count));
            Assert.That(ComponentSourceGenerator.Fingerprint(a.ComponentSources), Is.EqualTo(ComponentSourceGenerator.Fingerprint(b.ComponentSources)));
            Assert.That(a.ComponentSources.Count(s => s.IsContainer), Is.EqualTo(4 + 6 + 8 + (3 + 12 + 10 + 8)), "M12 containers + the M13 ones appended at the end.");
            Assert.That(a.ComponentSources.Count(s => !s.IsContainer), Is.EqualTo(10 + 18 + 24), "One per wreck.");
        }

        [Test]
        public void Containers_StayApartFromWrecks_AndOffTheShipRoute()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            foreach (var c in s.ComponentSources.Where(x => x.IsContainer))
            {
                foreach (var w in s.Wrecks.Where(w => w.SectorIndex == c.Sector))
                {
                    Assert.That(Float3.Distance(w.Position, c.Position), Is.GreaterThan(ComponentSourceGenerator.ContainerSpacing * 0.99f));
                }

                if (c.Sector == 0)
                {
                    double azimuth = Math.Atan2(c.Position.X, c.Position.Z) * 180 / Math.PI;
                    Assert.That(Math.Abs(azimuth), Is.GreaterThan(29.9), "Not on the capsule's route to the ship.");
                }
                else
                {
                    Assert.That(s.GetSectorLayout(c.Sector).DistanceToBounds(c.Position), Is.LessThanOrEqualTo(0f), "Inside its sector.");
                }
            }
        }

        [Test]
        public void Container_GivesItsComponentsOnce_TheyAreKeptOnRecycleAndDeath()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            var container = s.ComponentSources.First(x => x.IsContainer && x.Sector == 0);
            var found = new List<ComponentFind>();
            s.ComponentsFound += f => found.Add(f);
            Assert.That(s.TryOpenContainer(container.Index), Is.EqualTo(OpenContainerOutcome.Opened));
            Assert.That(s.TotalResearchComponents, Is.EqualTo(container.Components.Length));
            Assert.That(s.TryOpenContainer(container.Index), Is.EqualTo(OpenContainerOutcome.AlreadyTaken));
            Assert.That(found.Count, Is.EqualTo(1));

            s.TryCollect(0);
            s.RecycleCarried();
            s.Die();
            Assert.That(s.TotalResearchComponents, Is.EqualTo(container.Components.Length), "Stored apart from the debris.");
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        [Test]
        public void ClosedSectorContainer_CannotBeOpened()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            var c = s.ComponentSources.First(x => x.IsContainer && x.Sector == 2);
            Assert.That(s.TryOpenContainer(c.Index), Is.EqualTo(OpenContainerOutcome.SectorLocked));
            var wreckSource = s.ComponentSources.First(x => !x.IsContainer);
            Assert.That(s.TryOpenContainer(wreckSource.Index), Is.EqualTo(OpenContainerOutcome.NotAContainer));
        }

        [Test]
        public void DismantledWreck_ReleasesItsComponentsOnce()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.Wallet.TryAdd(ResourceKind.Credits, 100);
            Assert.That(s.TryPurchaseUpgrade("cutter_1"), Is.EqualTo(PurchaseOutcome.Purchased));
            int source = s.SourceOfWreck(0);
            Assert.That(source, Is.GreaterThanOrEqualTo(0));
            int expected = s.ComponentSources[source].Components.Length;
            TestPlay.CutWholeWreck(s, 0);
            Assert.That(s.IsSourceTaken(source), Is.True);
            Assert.That(s.TotalResearchComponents, Is.EqualTo(expected));
            Assert.That(s.TickCut(0, 0, 10), Is.EqualTo(CutOutcome.AlreadyCut));
            Assert.That(s.TotalResearchComponents, Is.EqualTo(expected));
        }
    }

    public class ResearchTests
    {
        private static GameSession Session(out TechDefinition cargo4)
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.Wallet.TryAdd(ResourceKind.Credits, 10_000);
            foreach (var id in new[] { "capacity_1", "capacity_2", "capacity_3" })
            {
                Assert.That(s.TryPurchaseUpgrade(id), Is.EqualTo(PurchaseOutcome.Purchased), id);
            }

            cargo4 = s.Research.FindTech("t_cargo_4");
            return s;
        }

        [Test]
        public void AdvancedEquipment_IsSoldOnlyAfterItsResearch()
        {
            var s = Session(out var tech);
            Assert.That(s.GetTechStatus(tech), Is.EqualTo(TechStatus.MissingComponents));
            Assert.That(s.TryPurchaseUpgrade("capacity_4"), Is.EqualTo(PurchaseOutcome.ResearchRequired));
            Assert.That(s.GetShopOffer(UpgradeEffectKind.InventoryCapacity).ResearchNeeded, Is.SameAs(tech));
            Assert.That(s.TryStartResearch(tech.Id), Is.EqualTo(ResearchOutcome.MissingComponents));

            s.DebugAddComponents("satellite_cpu", 1);
            s.DebugAddComponents("magnetic_coil", 2);
            Assert.That(s.GetTechStatus(tech), Is.EqualTo(TechStatus.Available));
            Assert.That(s.TryStartResearch(tech.Id), Is.EqualTo(ResearchOutcome.Started));
            Assert.That(s.GetComponentCount("satellite_cpu"), Is.Zero, "Paid at the start, all at once.");
            Assert.That(s.GetComponentCount("magnetic_coil"), Is.EqualTo(1));
            Assert.That(s.GetTechStatus(tech), Is.EqualTo(TechStatus.Researching));
            Assert.That(s.TryStartResearch(tech.Id), Is.EqualTo(ResearchOutcome.AlreadyRunning));
            Assert.That(s.TryPurchaseUpgrade("capacity_4"), Is.EqualTo(PurchaseOutcome.ResearchRequired));

            var completed = new List<string>();
            s.ResearchCompleted += t => completed.Add(t.Id);
            s.Tick(tech.ResearchSeconds - 1, insideCapsule: false, sector: 0);
            Assert.That(completed, Is.Empty);
            s.Tick(2, insideCapsule: true);
            Assert.That(completed, Is.EqualTo(new[] { tech.Id }));
            Assert.That(s.GetTechStatus(tech), Is.EqualTo(TechStatus.AvailableToBuy));
            Assert.That(s.TryPurchaseUpgrade("capacity_4"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.GetTechStatus(tech), Is.EqualTo(TechStatus.Purchased));
            s.Tick(1000, insideCapsule: true);
            Assert.That(completed.Count, Is.EqualTo(1), "Completed once.");
        }

        [Test]
        public void Requirements_AndSlots_AreRespected()
        {
            var s = Session(out _);
            var cargo5 = s.Research.FindTech("t_cargo_5");
            s.DebugAddComponents("hydraulic_drive", 5);
            s.DebugAddComponents("magnetic_coil", 5);
            s.DebugAddComponents("satellite_cpu", 5);
            s.DebugAddComponents("filter_module", 5);
            Assert.That(s.GetTechStatus(cargo5), Is.EqualTo(TechStatus.Locked));
            Assert.That(s.TryStartResearch(cargo5.Id), Is.EqualTo(ResearchOutcome.Locked));
            Assert.That(s.TryStartResearch("t_cargo_1"), Is.EqualTo(ResearchOutcome.NoResearchNeeded));
            Assert.That(s.TryStartResearch("nope"), Is.EqualTo(ResearchOutcome.UnknownTech));

            Assert.That(s.LabSlots, Is.EqualTo(1));
            Assert.That(s.TryStartResearch("t_cargo_4"), Is.EqualTo(ResearchOutcome.Started));
            long filters = s.GetComponentCount("filter_module");
            s.TryPurchaseUpgrade("oxygen_1");
            Assert.That(s.TryStartResearch("t_oxygen_2"), Is.EqualTo(ResearchOutcome.NoFreeSlot));
            Assert.That(s.GetComponentCount("filter_module"), Is.EqualTo(filters), "A refused start takes nothing.");
        }

        [Test]
        public void Research_GoesOnInEverySector_ButNotWithoutGameTime()
        {
            var s = Session(out var tech);
            s.DebugAddComponents("satellite_cpu", 1);
            s.DebugAddComponents("magnetic_coil", 1);
            s.TryStartResearch(tech.Id);
            double before = s.FindJob(tech.Id).Remaining;
            s.Tick(0, insideCapsule: false); // paused game: delta 0
            s.Tick(double.NaN, insideCapsule: false);
            Assert.That(s.FindJob(tech.Id).Remaining, Is.EqualTo(before));
            s.Tick(10, insideCapsule: false, sector: 2);
            s.Tick(10, insideCapsule: false, sector: -1);
            Assert.That(s.FindJob(tech.Id).Remaining, Is.EqualTo(before - 20).Within(1e-9));
        }

        [Test]
        public void SecondLabSlot_RunsTwoResearches()
        {
            var s = Session(out _);
            s.DebugAddComponents("data_block", 1);
            s.DebugAddComponents("satellite_cpu", 2);
            s.DebugAddComponents("magnetic_coil", 1);
            Assert.That(s.TryStartResearch("t_lab_2"), Is.EqualTo(ResearchOutcome.Started));
            s.Tick(1000, insideCapsule: true);
            Assert.That(s.TryPurchaseUpgrade("lab_slot_2"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.LabSlots, Is.EqualTo(2));
            Assert.That(s.TryStartResearch("t_cargo_4"), Is.EqualTo(ResearchOutcome.Started));
            s.DebugAddComponents("filter_module", 1);
            s.TryPurchaseUpgrade("oxygen_1");
            Assert.That(s.TryStartResearch("t_oxygen_2"), Is.EqualTo(ResearchOutcome.Started));
            Assert.That(s.ActiveResearch.Count, Is.EqualTo(2));
        }

        [Test]
        public void ResearchInProgress_SurvivesASave_WithoutPayingTwice()
        {
            var s = Session(out var tech);
            s.DebugAddComponents("satellite_cpu", 1);
            s.DebugAddComponents("magnetic_coil", 3);
            s.TryStartResearch(tech.Id);
            s.Tick(40, insideCapsule: true);
            var text = SaveSerializer.Serialize(s.CreateSaveData(default, "t"));
            Assert.That(SaveSerializer.TryDeserialize(text, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.FindJob(tech.Id).Remaining, Is.EqualTo(tech.ResearchSeconds - 40).Within(1e-6));
            Assert.That(r.GetComponentCount("magnetic_coil"), Is.EqualTo(2));
            Assert.That(r.GetComponentCount("satellite_cpu"), Is.Zero);
            Assert.That(r.TryStartResearch(tech.Id), Is.EqualTo(ResearchOutcome.AlreadyRunning));
            r.Tick(tech.ResearchSeconds, insideCapsule: true);
            Assert.That(r.IsTechResearched(tech), Is.True);

            var again = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), r.CreateSaveData(default, "t"), out error);
            Assert.That(again.IsTechResearched(tech), Is.True);
            Assert.That(again.ActiveResearch, Is.Empty);
            Assert.That(again.TryStartResearch(tech.Id), Is.EqualTo(ResearchOutcome.AlreadyResearched));
        }

        [Test]
        public void TakenContainers_StayTakenAfterLoading()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            var c = s.ComponentSources.First(x => x.IsContainer);
            s.TryOpenContainer(c.Index);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), s.CreateSaveData(default, "t"), out string error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.IsSourceTaken(c.Index), Is.True);
            Assert.That(r.TryOpenContainer(c.Index), Is.EqualTo(OpenContainerOutcome.AlreadyTaken));
            Assert.That(r.TotalResearchComponents, Is.EqualTo(c.Components.Length), "No duplicates through loading.");
        }

        [Test]
        public void MalformedResearchLines_AreRejected()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "t"));
            foreach (var (key, bad) in new[] { ("research.active", "t_cargo_4:abc"), ("research.components", "Bad Id:1"), ("destination", "2;x"), ("scanner", "1") })
            {
                var lines = text.Split('\n').Where(l => !l.StartsWith("checksum=")).Select(l => l.StartsWith(key + "=") ? key + "=" + bad : l);
                string body = string.Join("\n", lines);
                if (!body.EndsWith("\n"))
                {
                    body += "\n";
                }

                body += "checksum=" + SaveSerializer.Checksum(body) + "\n";
                Assert.That(SaveSerializer.TryDeserialize(body, out _, out _), Is.False, key);
            }
        }

        [Test]
        public void NegativeResearchTimer_RejectsTheSave()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            var data = s.CreateSaveData(default, "t");
            data.ResearchActive.Add("t_cargo_4:-5");
            Assert.That(GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out string error), Is.Null);
            Assert.That(error, Does.Contain("research"));
        }
    }

    public class SaveMigrationM12Tests
    {
        [Test]
        public void PreM12Save_KeepsEverythingBought_AndSalvagesDismantledWrecks()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(b);
            s.Wallet.TryAdd(ResourceKind.Credits, 1_000_000);
            s.DebugCompleteAllResearch();
            foreach (var id in new[] { "capacity_1", "capacity_2", "capacity_3", "capacity_4", "capacity_5", "cutter_1", "cutter_2", "cutter_3", "drones_1" })
            {
                Assert.That(s.TryPurchaseUpgrade(id), Is.EqualTo(PurchaseOutcome.Purchased), id);
            }

            TestPlay.CutWholeWreck(s, 1);
            s.ForceUnlockAllSectors();
            s.SetCapsuleSector(1);
            s.SetCapsuleLocation(CapsuleLocation.MotherShip);

            // An M7–M11 save: schema 5 and no M12 lines.
            var data = s.CreateSaveData(default, "old");
            data.SchemaVersion = 5;
            data.HasDestination = false;
            data.ResearchComponents.Clear();
            data.ResearchDone.Clear();
            data.ResearchActive.Clear();
            data.SourcesTaken.Clear();
            data.SourcesFingerprint = 0;
            data.CapsuleSectorId = "rocket_graveyard";

            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out string error);
            Assert.That(r, Is.Not.Null, error);
            foreach (var id in new[] { "capacity_5", "cutter_3", "drones_1" })
            {
                Assert.That(r.Upgrades.IsOwned(id), Is.True, id);
                Assert.That(r.GetTechStatus(r.Research.TechForUpgrade(id)), Is.EqualTo(TechStatus.Purchased).Or.EqualTo(TechStatus.MaxLevel), id);
            }

            Assert.That(r.IsTechResearched("t_cargo_4"), Is.True, "The way to an owned upgrade is researched too.");
            Assert.That(r.TryPurchaseUpgrade("capacity_6"), Is.EqualTo(PurchaseOutcome.ResearchRequired), "New levels follow the new rules.");
            int source = r.SourceOfWreck(1);
            Assert.That(r.IsSourceTaken(source), Is.True);
            Assert.That(r.TotalResearchComponents, Is.EqualTo(r.ComponentSources[source].Components.Length), "Components of a wreck cut before M12 are salvaged.");
            Assert.That(r.ScannerTier, Is.EqualTo(1), "Everyone has Scanner Mk I.");
            Assert.That(r.CapsuleLocation, Is.EqualTo(CapsuleLocation.MotherShip));
            Assert.That(r.DestinationSector, Is.EqualTo(0), "Graveyard closed after loading (cleaning not saved as open) → landing zone.");
        }

        [Test]
        public void SchemaFiveSaveText_StillLoads()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            string text = SaveSerializer.Serialize(s.CreateSaveData(default, "t"));
            var keep = text.Split('\n').Where(l => !l.StartsWith("checksum=") && !l.StartsWith("research.") && !l.StartsWith("destination=") && !l.StartsWith("scanner="))
                .Select(l => l.StartsWith("schema=") ? "schema=5" : l);
            string body = string.Join("\n", keep).TrimEnd('\n') + "\n";
            body += "checksum=" + SaveSerializer.Checksum(body) + "\n";
            Assert.That(SaveSerializer.TryDeserialize(body, out var data, out string error), Is.True, error);
            var r = GameSession.TryRestore(GameBalance.CreatePrototypeDefaults(), data, out error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.DestinationSector, Is.EqualTo(0));
        }

        [Test]
        public void Destination_AndScanner_RoundTrip()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.ForceUnlockAllSectors();
            Assert.That(s.TrySetDestination(2), Is.EqualTo(DestinationOutcome.Set));
            Assert.That(s.TryScanPulse(), Is.True);
            s.Tick(3, insideCapsule: true);
            var text = SaveSerializer.Serialize(s.CreateSaveData(default, "t"));
            SaveSerializer.TryDeserialize(text, out var data, out _);
            Assert.That(data.DestinationSectorId, Is.EqualTo("satellite_belt"));
            var b = GameBalance.CreatePrototypeDefaults();
            var r = GameSession.TryRestore(b, data, out string error);
            Assert.That(r, Is.Not.Null, error);
            Assert.That(r.ScannerCooldown, Is.EqualTo(s.ScannerCooldown).Within(1e-9));
            Assert.That(r.DestinationSector, Is.EqualTo(0), "The belt is closed in the restored game (debug unlock is not saved): falls back to the landing zone.");
        }
    }

    public class NavigationM12Tests
    {
        [Test]
        public void FromASector_TheCapsuleOnlyFliesToTheShip()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.ForceUnlockAllSectors();
            Assert.That(s.CapsuleLocation, Is.EqualTo(CapsuleLocation.DebrisField));
            Assert.That(s.CheckFlight(GameSession.ShipTarget), Is.EqualTo(FlightCheck.Allowed));
            Assert.That(s.CheckFlight(1), Is.EqualTo(FlightCheck.OnlyToShip));
            Assert.That(s.CheckFlight(2), Is.EqualTo(FlightCheck.OnlyToShip));
            Assert.That(s.CheckFlight(0), Is.EqualTo(FlightCheck.AlreadyThere));
            Assert.That(s.NextFlightTarget, Is.EqualTo(GameSession.ShipTarget));
        }

        [Test]
        public void FromTheShip_TheCapsuleOnlyFliesToTheChosenSector()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.ForceUnlockAllSectors();
            s.SetCapsuleLocation(CapsuleLocation.MotherShip);
            Assert.That(s.DestinationSector, Is.EqualTo(0), "A new game starts with the landing zone chosen.");
            Assert.That(s.CheckFlight(0), Is.EqualTo(FlightCheck.Allowed));
            Assert.That(s.CheckFlight(1), Is.EqualTo(FlightCheck.NotTheDestination));
            Assert.That(s.TrySetDestination(1), Is.EqualTo(DestinationOutcome.Set));
            Assert.That(s.TrySetDestination(1), Is.EqualTo(DestinationOutcome.AlreadySet));
            Assert.That(s.CheckFlight(1), Is.EqualTo(FlightCheck.Allowed));
            Assert.That(s.CheckFlight(0), Is.EqualTo(FlightCheck.NotTheDestination));
            Assert.That(s.CheckFlight(GameSession.ShipTarget), Is.EqualTo(FlightCheck.AlreadyThere));
            Assert.That(s.CheckFlight(7), Is.EqualTo(FlightCheck.UnknownTarget));
            s.ClearDestination();
            Assert.That(s.CheckFlight(1), Is.EqualTo(FlightCheck.NoDestination));
            Assert.That(s.NextFlightTarget, Is.EqualTo(-2));
        }

        [Test]
        public void ClosedSectors_CannotBeChosen()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            Assert.That(s.TrySetDestination(1), Is.EqualTo(DestinationOutcome.SectorLocked));
            Assert.That(s.TrySetDestination(9), Is.EqualTo(DestinationOutcome.UnknownSector));
            Assert.That(s.DestinationSector, Is.EqualTo(0));
        }
    }

    public class EssentialToolTests
    {
        /// <summary>Audit D1: spending the landing zone's money on drones or armour before the cutter used to end the game.</summary>
        [Test]
        public void ExpensivePurchase_ThatWouldLeaveNoMoneyForTheCutter_IsRefused()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.DebugCompleteAllResearch();
            TestPlay.CollectEverythingFloating(s); // all small debris of the landing zone: 405 credits, nothing left to earn
            Assert.That(s.Wallet.Credits, Is.EqualTo(405));
            Assert.That(s.TryPurchaseUpgrade("drones_1"), Is.EqualTo(PurchaseOutcome.ReservedForEssential));
            Assert.That(s.TryPurchaseUpgrade("armor_1"), Is.EqualTo(PurchaseOutcome.ReservedForEssential));
            Assert.That(s.TryPurchaseUpgrade("lamp_1"), Is.EqualTo(PurchaseOutcome.Purchased), "205 left: still enough for the cutter.");
            Assert.That(s.TryPurchaseUpgrade("cutter_1"), Is.EqualTo(PurchaseOutcome.Purchased));
            Assert.That(s.TryPurchaseUpgrade("drones_1"), Is.EqualTo(PurchaseOutcome.NotEnoughCredits));
        }

        [Test]
        public void WithDebrisStillToCollect_ThePurchaseIsAllowed()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.DebugCompleteAllResearch();
            s.Wallet.TryAdd(ResourceKind.Credits, 400);
            Assert.That(s.CollectableCreditsNow(), Is.EqualTo(405));
            Assert.That(s.TryPurchaseUpgrade("drones_1"), Is.EqualTo(PurchaseOutcome.Purchased), "405 credits of debris still float around.");
        }

        /// <summary>Audit D3: random purchase orders in the real session never make the cutter unreachable.</summary>
        [Test]
        public void RandomPurchaseOrders_NeverLoseTheCutter([Range(1, 12)] int seed)
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            s.DebugCompleteAllResearch();
            var rng = new DeterministicRandom((ulong)seed);
            var ids = s.Balance.Upgrades.Select(u => u.Id).Where(id => id != "cutter_1").ToArray();
            for (int id = 0; id < s.SmallDebrisCount; id++)
            {
                if (s.TryCollect(id) == CollectOutcome.InventoryFull)
                {
                    s.RecycleCarried();
                    s.TryCollect(id);
                }

                if (rng.NextDouble() < 0.3)
                {
                    s.TryPurchaseUpgrade(ids[rng.Range(0, ids.Length)]);
                }
            }

            s.RecycleCarried();
            for (int i = 0; i < 50; i++)
            {
                s.TryPurchaseUpgrade(ids[rng.Range(0, ids.Length)]);
            }

            Assert.That(s.TryPurchaseUpgrade("cutter_1"), Is.EqualTo(PurchaseOutcome.Purchased), "The cutter is always affordable.");
        }
    }

    public class ScannerCoreTests
    {
        [Test]
        public void MkI_IsBuiltIn_AndGenerationsGrow()
        {
            var b = GameBalance.CreatePrototypeDefaults();
            var s = GameSession.CreateNew(b);
            Assert.That(s.ScannerTier, Is.EqualTo(1));
            Assert.That(s.ScannerRadius, Is.EqualTo(30f));
            Assert.That(s.ScannerCooldownSeconds, Is.EqualTo(15f));
            Assert.That(s.ScannerHighlightSeconds, Is.EqualTo(8f));
            Assert.That(s.ScannerShowsDistance, Is.False);
            s.Wallet.TryAdd(ResourceKind.Credits, 1_000_000);
            s.DebugCompleteAllResearch();
            float lastRadius = s.ScannerRadius, lastCooldown = s.ScannerCooldownSeconds, lastHighlight = s.ScannerHighlightSeconds;
            for (int tier = 2; tier <= 6; tier++)
            {
                Assert.That(s.TryPurchaseUpgrade("scanner_" + tier), Is.EqualTo(PurchaseOutcome.Purchased));
                Assert.That(s.ScannerTier, Is.EqualTo(tier));
                Assert.That(s.ScannerRadius, Is.GreaterThan(lastRadius));
                Assert.That(s.ScannerCooldownSeconds, Is.LessThan(lastCooldown));
                Assert.That(s.ScannerHighlightSeconds, Is.GreaterThan(lastHighlight));
                lastRadius = s.ScannerRadius;
                lastCooldown = s.ScannerCooldownSeconds;
                lastHighlight = s.ScannerHighlightSeconds;
            }

            Assert.That(s.ScannerShowsDistance && s.ScannerIdentifies && s.ScannerSeesInsideWrecks && s.ScannerClassifiesRare && s.ScannerCanTrack, Is.True);
            Assert.That(s.ScannerRadius, Is.GreaterThanOrEqualTo(b.Sectors.Max(x => x.RadiusMeters)), "Mk VI covers a whole sector from its centre.");
        }

        [Test]
        public void Pulse_HasACooldown_AndCostsNothing()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            double oxygen = s.Oxygen.Current;
            Assert.That(s.TryScanPulse(), Is.True);
            Assert.That(s.TryScanPulse(), Is.False);
            Assert.That(s.Oxygen.Current, Is.EqualTo(oxygen));
            Assert.That(s.Wallet.Credits, Is.Zero);
            s.Tick(14.9, insideCapsule: true);
            Assert.That(s.ScannerReady, Is.False);
            s.Tick(0.2, insideCapsule: true);
            Assert.That(s.ScannerReady, Is.True);
        }

        [Test]
        public void Pulse_FindsOnlyWhatIsInRange_AndNeverTakenSources()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            var container = s.ComponentSources.First(x => x.IsContainer && x.Sector == 0);
            var hits = new List<int>();
            s.FindScanTargets(container.Position + new Float3(29f, 0, 0), s.ScannerRadius, hits);
            Assert.That(hits, Has.Member(container.Index));
            s.FindScanTargets(container.Position + new Float3(31f, 0, 0), s.ScannerRadius, hits);
            Assert.That(hits, Has.No.Member(container.Index));
            s.TryOpenContainer(container.Index);
            s.FindScanTargets(container.Position, s.ScannerRadius, hits);
            Assert.That(hits, Has.No.Member(container.Index));
        }

        [Test]
        public void ComponentsInsideWrecks_AreFoundFromMkIV()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            int source = s.SourceOfWreck(0);
            var hits = new List<int>();
            s.FindScanTargets(s.Wrecks[0].Position, 500f, hits);
            Assert.That(hits, Has.No.Member(source));
            s.Wallet.TryAdd(ResourceKind.Credits, 1_000_000);
            s.DebugCompleteAllResearch();
            for (int tier = 2; tier <= 4; tier++)
            {
                s.TryPurchaseUpgrade("scanner_" + tier);
            }

            s.FindScanTargets(s.Wrecks[0].Position, 500f, hits);
            Assert.That(hits, Has.Member(source));
            Assert.That(s.TrySetTrackedSource(source), Is.False, "Tracking needs Mk VI.");
        }

        [Test]
        public void ClosedSectors_AreNotScanned()
        {
            var s = GameSession.CreateNew(GameBalance.CreatePrototypeDefaults());
            var belt = s.ComponentSources.First(x => x.IsContainer && x.Sector == 2);
            var hits = new List<int>();
            s.FindScanTargets(belt.Position, 50f, hits);
            Assert.That(hits, Is.Empty);
        }

        [Test]
        public void ScannerUpgrades_NeverNeedWhatOnlyTheyCanFind()
        {
            // Every component a scanner generation needs exists in containers or wrecks that are visible without any
            // scanner: no generation depends on itself.
            var b = GameBalance.CreatePrototypeDefaults();
            var supply = ResearchValidation.Supply(b, null);
            foreach (var t in b.Research.Techs.Where(x => x.Subtree == "scanner"))
            {
                foreach (var c in t.Components)
                {
                    supply.TryGetValue(c.ComponentId, out long have);
                    Assert.That(have, Is.GreaterThan(0), t.Id + " needs " + c.ComponentId);
                }
            }
        }
    }
}
