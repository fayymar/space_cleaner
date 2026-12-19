using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>Full pass C (owner requirement 10): the footstep rule, the recorded steps on disk, and the room reverb zones.</summary>
    public class FootstepsAndAcousticsTests
    {
        [Test]
        public void Steps_FollowTheDistanceWalked_OnlyOnTheGround()
        {
            var go = new GameObject("P");
            try
            {
                var f = go.AddComponent<Footsteps>();
                int steps = 0;
                for (int i = 0; i < 200; i++)   // 2 s at 1.5 m/s on the ground = 3 m
                {
                    steps += f.Advance(true, new Vector3(1.5f, 0f, 0f), Vector3.up, 0.01f) ? 1 : 0;
                }

                Assert.That(steps, Is.InRange(3, 5), "about one step per stride (" + Footsteps.StrideMetres + " m)");
                int air = 0;
                for (int i = 0; i < 200; i++)
                {
                    air += f.Advance(false, new Vector3(1.5f, 0f, 0f), Vector3.up, 0.01f) ? 1 : 0;
                }

                Assert.AreEqual(0, air, "no steps while flying / weightless");
                int still = 0;
                for (int i = 0; i < 200; i++)
                {
                    still += f.Advance(true, new Vector3(0.1f, 3f, 0f), Vector3.up, 0.01f) ? 1 : 0;   // falling / standing: no flat speed
                }

                Assert.AreEqual(0, still, "standing (or only vertical motion) makes no steps");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void RecordedSteps_AndHumLoops_AreInResources()
        {
            Assert.GreaterOrEqual(ProceduralSfx.RecordedFiles(SfxKind.Footstep), 6, "Resources/Sfx/Footstep");
            Assert.IsNotEmpty(Resources.LoadAll<AudioClip>("Sfx/Loop_Drone"), "drone hum");
            Assert.IsNotEmpty(Resources.LoadAll<AudioClip>("Sfx/Loop_Station"), "station hum");
        }

        [Test]
        public void Rooms_GetReverbZones_Once()
        {
            var capsule = new GameObject("Capsule");
            var ship = new GameObject("Ship");
            try
            {
                RoomAcoustics.Install(capsule.transform, ship.transform);
                RoomAcoustics.Install(capsule.transform, ship.transform);
                Assert.AreEqual(1, capsule.GetComponentsInChildren<AudioReverbZone>().Length, "cabin");
                Assert.AreEqual(2, ship.GetComponentsInChildren<AudioReverbZone>().Length, "corridor + hall");
                foreach (var z in ship.GetComponentsInChildren<AudioReverbZone>())
                {
                    Assert.Less(z.room, 0, "the reverb stays under the dry sound");
                    Assert.Greater(z.maxDistance, z.minDistance);
                }
            }
            finally
            {
                Object.DestroyImmediate(capsule);
                Object.DestroyImmediate(ship);
            }
        }
    }
}
