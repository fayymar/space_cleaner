using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// Shared setup for PlayMode tests: builds the prototype world with the same
    /// <see cref="PrototypeWorldBuilder"/> the scene generator uses, scripts the input and sends
    /// saves to a temporary folder (never the player's real save).
    /// </summary>
    public abstract class PrototypeWorldFixture
    {
        protected string SaveDir;
        protected GameRoot Root;
        protected ScriptedInputSource InputScript;

        [SetUp]
        public void SetUpWorldFixture()
        {
            SaveDir = Path.Combine(Path.GetTempPath(), "space_cleaner_playmode_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(SaveDir);
            GameRoot.SaveDirectoryOverride = SaveDir;
            GameSettings.UseInMemoryDefaults(true);
            GameSettings.Language = GameLanguage.Russian; // the tests check Russian texts
        }

        [TearDown]
        public void TearDownWorldFixture()
        {
            DestroyWorld();
            GameRoot.SaveDirectoryOverride = null;
            GameSettings.UseInMemoryDefaults(false);
            Time.timeScale = 1f;
            if (Directory.Exists(SaveDir))
            {
                Directory.Delete(SaveDir, true);
            }
        }

        protected IEnumerator BuildWorld(float autopilotSeconds = 12f)
        {
            var config = SpaceCleanerConfig.CreateDefault();
            config.SetAutopilotSeconds(autopilotSeconds);
            Root = PrototypeWorldBuilder.Build(PrototypeAssets.CreateRuntime(config));
            InputScript = new ScriptedInputSource();
            Root.Input.SetSource(InputScript);
            yield return null;
            yield return new WaitForFixedUpdate();
        }

        protected void DestroyWorld()
        {
            if (Root != null)
            {
                Object.DestroyImmediate(Root.transform.root.gameObject);
                Root = null;
            }
        }

        /// <summary>
        /// Real-time safety net (M11): the waits count game time, which stands still while a menu, the journal or an
        /// ending sets timeScale to 0; without this a wait would hang until the test framework's own timeout.
        /// </summary>
        private static float RealTimeLimit(float gameSeconds) => Time.realtimeSinceStartup + 120f + gameSeconds * 4f;

        protected static IEnumerator WaitSeconds(float seconds)
        {
            float end = Time.time + seconds;
            float realEnd = RealTimeLimit(seconds);
            while (Time.time < end)
            {
                if (Time.realtimeSinceStartup > realEnd)
                {
                    Assert.Fail($"Waited {seconds} s of game time, but the game time stands still (timeScale {Time.timeScale}).");
                }

                yield return null;
            }
        }

        /// <summary>Waits until the condition holds or the time runs out (then fails).</summary>
        protected static IEnumerator WaitUntil(Func<bool> condition, float timeoutSeconds, string what)
        {
            float end = Time.time + timeoutSeconds;
            float realEnd = RealTimeLimit(timeoutSeconds);
            while (!condition())
            {
                if (Time.time > end || Time.realtimeSinceStartup > realEnd)
                {
                    Assert.Fail("Timed out waiting for: " + what + " (timeScale " + Time.timeScale + ")");
                }

                yield return null;
            }
        }

        /// <summary>Puts the player's body at <paramref name="bodyPosition"/> with the eyes aimed at <paramref name="target"/>.</summary>
        protected void PlaceAndLookAt(Vector3 bodyPosition, Vector3 target)
        {
            Vector3 eye = bodyPosition + Vector3.up * PlayerController.EyeOffset;
            Vector3 d = target - eye;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            Root.Player.Teleport(bodyPosition, yaw, pitch);
        }

        /// <summary>Volume units of one piece of debris (bigger debris is worth more).</summary>
        protected long UnitsOf(int debrisId)
        {
            return Root.Session.Ledger.GetUnits(debrisId);
        }

        /// <summary>Collects pieces from <paramref name="nextId"/> on until one does not fit, then recycles. Returns credits earned.</summary>
        protected long CollectTripAndRecycle(ref int nextId)
        {
            while (Root.TryCollectDebris(nextId) == CollectOutcome.Collected)
            {
                nextId++;
            }

            var result = Root.RecycleCarried();
            Assert.That(result.Success, Is.True);
            return result.Credits;
        }

        protected void Press(PlayerInputFrame frame) => InputScript.Press(frame);
    }
}
