using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// M9 in a running world: the weight of cargo is felt, heavy sectors show bigger junk, and a rough
    /// performance measurement in the heaviest sector. The numbers go to the test log (Console / test report).
    /// </summary>
    public class M9SmokeTests : PrototypeWorldFixture
    {
        private Vector3 SectorCentre(int sector)
        {
            var c = Root.Session.GetSectorCenter(sector);
            return new Vector3(c.X, c.Y, c.Z);
        }

        [UnityTest]
        public IEnumerator FullCargo_SlowsThePlayersJetpack()
        {
            yield return BuildWorld();
            yield return null;
            Assert.That(Root.Player.FlightSpeedMultiplier, Is.EqualTo(1f).Within(1e-4f));
            for (int id = 0; id < Root.Session.Ledger.Count && id < 2000; id++)
            {
                if (Root.TryCollectDebris(id) == CollectOutcome.InventoryFull && Root.Session.Inventory.UsedUnits * 10 >= Root.Session.Inventory.CapacityUnits * 9)
                {
                    break;
                }
            }

            yield return null;
            Assert.That(Root.Player.FlightSpeedMultiplier, Is.LessThan(0.9f), "A loaded hold flies slower.");
            Root.RecycleCarried();
            yield return null;
            Assert.That(Root.Player.FlightSpeedMultiplier, Is.EqualTo(1f).Within(1e-4f));
        }

        [UnityTest]
        public IEnumerator HeavySector_ShowsBiggerPieces_AndThePromptShowsTheWeight()
        {
            yield return BuildWorld();
            Root.DebugUnlockAllSectors();
            Root.Player.Teleport(SectorCentre(2) + new Vector3(0f, 0f, -30f), 0f, 0f);
            Root.Session.Oxygen.FillToMax();
            Root.Streamer.StreamNow();
            yield return null;
            yield return null;

            var layout = Root.Session.GetSectorLayout(2);
            Assert.That(layout.PieceScale, Is.EqualTo(1.7f));
            DebrisPiece piece = null;
            for (int candidate = layout.FirstId; candidate < layout.FirstWreckPartId && piece == null; candidate++)
            {
                piece = Root.Streamer.Get(candidate);
            }

            Assert.That(piece, Is.Not.Null, "Something is streamed near the player.");
            Assert.That(piece.GetPrompt(Root), Does.Contain("ед."), "The prompt shows how heavy the piece is.");

            // M11: the visual really is bigger (the test used to check only the config number).
            var type = Root.Session.Balance.DebrisTypes[layout.TypeIndexOf(piece.DebrisId)];
            float scale = piece.transform.localScale.x;
            Assert.That(scale, Is.GreaterThanOrEqualTo(type.MinScale * 1.7f * 0.999f), type.Id);
            Assert.That(scale, Is.LessThanOrEqualTo(type.MaxScale * 1.7f * 1.001f), type.Id);
        }

        [UnityTest]
        public IEnumerator Performance_InTheSatelliteBelt_IsMeasured()
        {
            yield return BuildWorld();
            Root.DebugUnlockAllSectors();
            Root.Player.Teleport(SectorCentre(2) + new Vector3(0f, 0f, -60f), 0f, 0f);
            Root.Session.Oxygen.SetCapacity(100_000);
            Root.Session.Oxygen.FillToMax();
            yield return WaitSeconds(1.5f);
            Root.Perf.ResetStats();
            InputScript.Held = new PlayerInputFrame { Move = new Vector2(0f, 1f) }; // fly through the sector
            yield return WaitSeconds(4f);
            InputScript.Held = default;

            Debug.Log("[SpaceCleaner][Perf] Satellite belt: " + Root.Perf.Describe()
                      + "   chunks " + Root.Streamer.LoadedChunkCount + ", objects " + Root.Streamer.ActivePieceCount
                      + ", far " + Root.Streamer.FarInstanceCount);
            Assert.That(Root.Perf.Samples, Is.GreaterThan(20), "Frames were measured.");
            // A sanity bound only (an Editor on a test machine is slow); the real target is checked by hand in a build.
            Assert.That(Root.Perf.AverageMs, Is.LessThan(250f));
            Assert.That(Root.Streamer.ActivePieceCount, Is.LessThan(5000), "Streaming keeps the number of objects bounded.");
        }
    }
}
