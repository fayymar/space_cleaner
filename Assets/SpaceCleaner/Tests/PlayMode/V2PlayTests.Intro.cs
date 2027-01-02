using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Gameplay;
using SpaceCleaner.Gameplay.V2;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>The opening cutscene: when it plays, what the shots show, and that nothing in the run or the scene is left changed.</summary>
    public sealed partial class V2PlayTests
    {
        private V2IntroCutscene Intro => _root.GetComponent<V2IntroCutscene>();

        private IEnumerator BuildAtTitle()
        {
            V2Root.SkipTitle = false;
            V2IntroCutscene.Speed = 1f;
            yield return Build();
            Assert.IsTrue(_root.TitleOpen);
        }

        private void AssertBackInTheHall(Vector3 ship, Transform camParent, float fov)
        {
            Assert.IsFalse(_root.CutsceneRunning);
            Assert.IsFalse(_root.IsModalOpen, "the player has control");
            Assert.IsTrue(_root.Player.gameObject.activeInHierarchy);
            Assert.AreSame(camParent, _root.ViewCamera.transform.parent);
            Assert.AreEqual(fov, _root.ViewCamera.fieldOfView, 0.01f);
            Assert.Less(Vector3.Distance(ship, ShipTransform.position), 0.001f);
            Assert.Less(Quaternion.Angle(Quaternion.identity, ShipTransform.rotation), 0.01f);
        }

        private Transform ShipTransform => _root.GetComponent<V2Cutscene>().Ship;

        [UnityTest]
        public IEnumerator Intro_NewRun_PlaysFromTheTitle_ShowsItsShots_AndEndsInTheHall()
        {
            yield return BuildAtTitle();
            var cam = _root.ViewCamera;
            var parent = cam.transform.parent;
            float fov = cam.fieldOfView;
            var ship = ShipTransform.position;
            _root.CloseTitle();
            Assert.IsTrue(Intro.Running);
            V2IntroCutscene.Speed = 12f;
            try
            {
                var seen = new bool[V2IntroScript.ShotCount];
                float end = Time.realtimeSinceStartup + 40f;
                while (Intro.Running && Time.realtimeSinceStartup < end)
                {
                    seen[Intro.Shot] = true;
                    if (!Intro.Waking)
                    {
                        Assert.AreEqual(0, _root.Game.PlaySeconds, "the run waits");
                        var hull = ShipTransform.TransformPoint(V2Space.FieldOrigin - V2Space.ShipPosition);
                        bool shipInView = InView(cam, hull);
                        Assert.AreEqual(Intro.Shot != 0, shipInView, "the ship in shot " + Intro.Shot);
                        if (Intro.Flame != null && Intro.Shot != 3)
                        {
                            Assert.AreEqual(Intro.Shot == 1 || Intro.Shot == 2, Intro.Flame.Burning, "the engines in shot " + Intro.Shot);
                        }

                        if (Intro.Shot == 0 || Intro.Shot == 2)
                        {
                            Assert.IsTrue(InView(cam, PrototypeWorldBuilder.EarthPosition), "the Earth in shot " + Intro.Shot);
                        }
                    }

                    yield return null;
                }

                CollectionAssert.DoesNotContain(seen, false, "every shot was on the screen");
            }
            finally
            {
                V2IntroCutscene.Speed = 1f;
            }

            AssertBackInTheHall(ship, parent, fov);
            yield return Until(() => _root.PlayerInAir && _root.Game.PlaySeconds > 0, 5f, "the run starts in the ship");
        }

        private static bool InView(Camera cam, Vector3 world)
        {
            var p = cam.WorldToViewportPoint(world);
            return p.z > 0f && p.x > 0f && p.x < 1f && p.y > 0f && p.y < 1f;
        }

        [UnityTest]
        public IEnumerator Intro_StillPlays_WhenTheClockRunsBehindTheTitle()
        {
            yield return BuildAtTitle();
            Time.timeScale = 1f; // as in the first frame of a build, whose deltaTime is from before the title stopped the clock
            for (int i = 0; i < 5; i++)
            {
                yield return null;
            }

            Assert.Greater(Time.deltaTime, 0f);
            Assert.AreEqual(0, _root.Game.PlaySeconds, "the run waits behind the title");
            _root.CloseTitle();
            Assert.IsTrue(Intro.Running);
            _input.Press(new PlayerInputFrame { PausePressed = true });
            yield return Until(() => !Intro.Running, 5f, "the skip");
        }

        [UnityTest]
        public IEnumerator Intro_EscSkipsIt_WithoutOpeningThePauseMenu()
        {
            yield return BuildAtTitle();
            var parent = _root.ViewCamera.transform.parent;
            float fov = _root.ViewCamera.fieldOfView;
            var ship = ShipTransform.position;
            _root.CloseTitle();
            yield return null;
            _input.Press(new PlayerInputFrame { PausePressed = true });
            yield return Until(() => !Intro.Running, 5f, "the skip");
            Assert.IsFalse(_root.Paused);
            AssertBackInTheHall(ship, parent, fov);
        }

        [UnityTest]
        public IEnumerator Intro_IsNotShownForAPlayedRun_ButAgainForANewGame()
        {
            yield return BuildAtTitle();
            _root.Game.Advance(1f);
            _root.CloseTitle();
            Assert.IsFalse(Intro.Running, "a run already played continues at once");
            Destroy();

            yield return BuildAtTitle();
            _root.Game.Advance(1f);
            _root.StartFreshRun(); // the title's "New game"
            _root.CloseTitle();
            Assert.IsTrue(Intro.Running);
            _input.Press(new PlayerInputFrame { PausePressed = true });
            yield return Until(() => !Intro.Running, 5f, "the skip");
        }
    }
}
