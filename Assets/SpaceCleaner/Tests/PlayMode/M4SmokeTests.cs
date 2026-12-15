using System.Collections;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>M4 in a running world: sectors streamed around the player, flight map and autopilot to sectors.</summary>
    public class M4SmokeTests : PrototypeWorldFixture
    {
        private const float ShortFlight = 0.6f;

        private IEnumerator BuildShortFlightWorld()
        {
            yield return BuildWorld(autopilotSeconds: ShortFlight);
            Root.Config.SetAutopilotSecondsPerKm(0f);
        }

        private void FloatAt(Vector3 position)
        {
            Root.Player.Teleport(position, 0f, 0f);
            Root.Session.Oxygen.FillToMax();
        }

        private Vector3 SectorCentre(int sector)
        {
            var c = Root.Session.GetSectorCenter(sector);
            return new Vector3(c.X, c.Y, c.Z);
        }

        [UnityTest]
        public IEnumerator World_HasSectorBeacons_AndClosedSectorsAreNotStreamed()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Assert.That(Root.Streamer, Is.Not.Null);
            Assert.That(s.SectorCount, Is.EqualTo(3));
            for (int k = 1; k < s.SectorCount; k++)
            {
                Assert.That(GameObject.Find("SectorBeacon_" + s.GetSectorLayout(k).Definition.Id), Is.Not.Null);
            }

            FloatAt(SectorCentre(1) + new Vector3(0f, 0f, -40f));
            Root.Streamer.StreamNow();
            yield return null;
            Assert.That(Root.Streamer.LoadedChunkCount, Is.EqualTo(0), "A closed sector stays empty.");
            Assert.That(Root.Streamer.FarInstanceCount, Is.EqualTo(0));
            Assert.That(Root.CurrentSector, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator OpenSector_IsStreamed_AndItsDebrisCanBeCollected()
        {
            yield return BuildWorld();
            var s = Root.Session;
            Root.DebugUnlockAllSectors();
            Assert.That(Root.Messages, Has.Some.Matches<GameRoot.Message>(m => m.Text.Contains("Открыт новый сектор")));

            FloatAt(SectorCentre(1) + new Vector3(0f, 0f, -30f));
            Root.Streamer.StreamNow();
            yield return null;
            yield return null;
            Assert.That(Root.Streamer.LoadedChunkCount, Is.GreaterThan(0));
            Assert.That(Root.Streamer.ActivePieceCount, Is.GreaterThan(0));
            Assert.That(Root.Streamer.FarInstanceCount, Is.GreaterThan(0), "Beyond the near ring the sector is drawn instanced.");
            Assert.That(Root.Streamer.ActivePieceCount, Is.LessThan(s.GetSectorLayout(1).SmallCount), "Not the whole sector is turned into objects.");

            // Any streamed piece: it is a real DebrisPiece with the sector's units.
            var layout = s.GetSectorLayout(1);
            int id = -1;
            for (int candidate = layout.FirstId; candidate < layout.FirstWreckPartId; candidate++)
            {
                if (Root.Streamer.Get(candidate) != null)
                {
                    id = candidate;
                    break;
                }
            }

            Assert.That(id, Is.GreaterThanOrEqualTo(0));
            var piece = Root.FindPiece(id);
            Assert.That(piece, Is.SameAs(Root.Streamer.Get(id)));
            Assert.That(piece.CanInteract(Root), Is.True);
            s.Wallet.TryAdd(ResourceKind.Credits, 1_000_000);
            Root.Session.DebugCompleteAllResearch(); // M12: big holds are researched in the lab first
            while (Root.TryBuyBranch(UpgradeEffectKind.InventoryCapacity) == PurchaseOutcome.Purchased)
            {
            }

            long units = s.Ledger.GetUnits(id);
            long multiplier = layout.Definition.UnitMultiplier;
            Assert.That(multiplier, Is.GreaterThan(1));
            Assert.That(units % multiplier, Is.EqualTo(0), "Rocket graveyard pieces weigh ×UnitMultiplier (×10 before M14, ×3 in the dense clusters).");
            Assert.That(Root.TryCollectDebris(id), Is.EqualTo(CollectOutcome.Collected));
            yield return WaitSeconds(Root.Config.CollectFlightSeconds + 0.2f);
            Assert.That(piece.gameObject.activeSelf, Is.False);
            Assert.That(Root.RecycleCarried().Units, Is.EqualTo(units));
            Assert.That(s.GetSectorRecycledUnits(1), Is.EqualTo(units));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
        }

        [UnityTest]
        public IEnumerator Streaming_UnloadsBehindThePlayer_AndReusesObjects()
        {
            yield return BuildWorld();
            Root.DebugUnlockAllSectors();
            FloatAt(SectorCentre(2) + new Vector3(30f, 0f, 0f));
            Root.Streamer.StreamNow();
            yield return null;
            int loaded = Root.Streamer.ActivePieceCount;
            Assert.That(loaded, Is.GreaterThan(0));

            FloatAt(Root.FieldDock.position);
            Root.Streamer.StreamNow();
            yield return null;
            Assert.That(Root.Streamer.LoadedChunkCount, Is.EqualTo(0));
            Assert.That(Root.Streamer.PooledCount, Is.GreaterThanOrEqualTo(loaded), "Objects go back to the pool, not destroyed.");

            FloatAt(SectorCentre(2) + new Vector3(30f, 0f, 0f));
            Root.Streamer.StreamNow();
            yield return null;
            Assert.That(Root.Streamer.ActivePieceCount, Is.EqualTo(loaded), "Same chunks, same pieces.");
            Assert.That(Root.Streamer.PooledCount, Is.LessThan(loaded), "…made from pooled objects.");
        }

        /// <summary>
        /// M12 navigation: from a sector the capsule flies only to the ship; from the ship only to the sector chosen on
        /// the strategic table (closed sectors cannot be chosen). It still docks at the sector centre and stays there.
        /// </summary>
        [UnityTest]
        public IEnumerator Autopilot_FliesOnlyToOpenSectors_AndDocksAtTheCentre()
        {
            yield return BuildShortFlightWorld();
            var s = Root.Session;
            Assert.That(Root.CanFlyTo(1), Is.False);
            Assert.That(Root.StartAutopilotTo(1), Is.False, "Closed sector.");
            Assert.That(Root.Messages, Has.Some.Matches<GameRoot.Message>(m => m.Text.Contains("закрыт")));

            Root.DebugUnlockAllSectors();
            Root.Player.Teleport(Root.SpawnPoint.position, Root.Capsule.transform.eulerAngles.y, 0f);
            Assert.That(Root.StartAutopilotTo(1), Is.False, "From a sector the capsule flies only to the ship.");
            Assert.That(Root.StartAutopilotTo(GameRoot.ShipDestination), Is.True);
            yield return WaitUntil(() => !Root.IsTraveling, 10f, "arrival at the ship");
            Assert.That(Root.StartAutopilotTo(1), Is.False, "Not chosen on the strategic table yet.");
            Assert.That(Root.SetDestination(1), Is.EqualTo(DestinationOutcome.Set));
            Root.Player.Teleport(Root.SpawnPoint.position, Root.Capsule.transform.eulerAngles.y, 0f);
            Assert.That(Root.StartAutopilotTo(0), Is.False, "Only the chosen sector.");
            Assert.That(Root.StartAutopilotTo(1), Is.True);
            Assert.That(Root.TravelTarget, Is.EqualTo(1));
            yield return WaitUntil(() => !Root.IsTraveling, 10f, "arrival at the rocket graveyard");
            Assert.That(Vector3.Distance(Root.Capsule.transform.position, SectorCentre(1)), Is.LessThan(0.01f));
            Assert.That(s.CapsuleSector, Is.EqualTo(1));
            Assert.That(Root.CapsulePlace, Is.EqualTo(1));
            Assert.That(Root.PlayerInCapsule, Is.True);
            Assert.That(Root.StartAutopilotTo(1), Is.False, "Already there.");

            string save = File.ReadAllText(Root.SavePath);
            Assert.That(save, Does.Contain("capsuleSector=rocket_graveyard"));

            // After a restart the capsule is still parked in the sector.
            DestroyWorld();
            yield return null;
            yield return BuildShortFlightWorld();
            Assert.That(Root.Session.CapsuleSector, Is.EqualTo(1));
            Assert.That(Vector3.Distance(Root.Capsule.transform.position, SectorCentre(1)), Is.LessThan(0.01f));

            // And back to the landing zone: through the ship, where the table chooses it (old API for the ship leg).
            Root.Player.Teleport(Root.SpawnPoint.position, Root.Capsule.transform.eulerAngles.y, 0f);
            Root.DebugUnlockAllSectors();
            Assert.That(Root.StartAutopilot(CapsuleLocation.DebrisField), Is.False, "Not directly from sector to sector.");
            Assert.That(Root.StartAutopilot(CapsuleLocation.MotherShip), Is.True);
            yield return WaitUntil(() => !Root.IsTraveling, 10f, "arrival at the ship");
            Root.SetDestination(0); // (the debug unlock is not saved: after the restart the table already fell back to the landing zone)
            Assert.That(Root.Session.DestinationSector, Is.Zero);
            Root.Player.Teleport(Root.SpawnPoint.position, Root.Capsule.transform.eulerAngles.y, 0f);
            Assert.That(Root.StartAutopilot(CapsuleLocation.DebrisField), Is.True);
            yield return WaitUntil(() => !Root.IsTraveling, 10f, "arrival at the landing zone");
            Assert.That(Vector3.Distance(Root.Capsule.transform.position, Root.FieldDock.position), Is.LessThan(0.01f));
            Assert.That(Root.Session.CapsuleSector, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator FlightTime_GrowsWithDistance()
        {
            yield return BuildWorld();
            Root.DebugUnlockAllSectors();
            float ship = Root.EstimateTravelSeconds(GameRoot.ShipDestination);
            float far = Root.EstimateTravelSeconds(2);
            Assert.That(ship, Is.EqualTo(Root.Config.AutopilotSeconds).Within(0.5f), "The ship is close: the M2 flight time.");
            Assert.That(far, Is.GreaterThan(ship + 2f), "The satellite belt is far away.");
            Assert.That(Root.DistanceTo(2), Is.GreaterThan(1000f));
        }

        [UnityTest]
        public IEnumerator FlightMap_BlocksGameplay_AndEscClosesIt()
        {
            yield return BuildWorld();
            Root.SetNavigationOpen(true);
            Assert.That(Root.NavigationOpen, Is.True);
            Assert.That(Root.InventoryOpen, Is.False);
            Root.SetInventoryOpen(true);
            Assert.That(Root.InventoryOpen, Is.False, "One window at a time.");
            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.NavigationOpen, Is.False);
            Assert.That(Root.IsPaused, Is.False, "Esc closes the map first, it does not pause.");
        }
    }
}
