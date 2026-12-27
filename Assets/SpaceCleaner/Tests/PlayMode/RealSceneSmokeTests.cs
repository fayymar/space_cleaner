using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// M11: every other PlayMode test builds its world from code with the default balance. This one opens the
    /// scene that goes into the Windows build (first scene of the build list) with the config asset saved in the
    /// project, so broken wiring in the committed scene or an invalid committed config is caught too.
    /// </summary>
    public class RealSceneSmokeTests
    {
        private string _saveDir;
        private Scene _loaded;

        [SetUp]
        public void SetUp()
        {
            _saveDir = Path.Combine(Path.GetTempPath(), "space_cleaner_realscene_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_saveDir);
            GameRoot.SaveDirectoryOverride = _saveDir; // never the player's real save
            GameSettings.UseInMemoryDefaults(true);
            GameSettings.Language = GameLanguage.Russian;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_loaded.IsValid() && _loaded.isLoaded)
            {
                var empty = SceneManager.CreateScene("space_cleaner_after_real_scene_" + Guid.NewGuid().ToString("N"));
                SceneManager.SetActiveScene(empty);
                yield return SceneManager.UnloadSceneAsync(_loaded);
            }

            GameRoot.SaveDirectoryOverride = null;
            GameSettings.UseInMemoryDefaults(false);
            Time.timeScale = 1f;
            if (Directory.Exists(_saveDir))
            {
                Directory.Delete(_saveDir, true);
            }
        }

        [UnityTest]
        public IEnumerator BuildScene_UsesTheCommittedConfig_AndTheCoreLoopWorks()
        {
            Assert.That(SceneManager.sceneCountInBuildSettings, Is.GreaterThan(0), "The build list has a scene.");
            SceneManager.LoadScene("M4_Prototype", LoadSceneMode.Single); // V2: the V2 scene is first in the build, the legacy prototype follows
            yield return null;
            yield return null;
            _loaded = SceneManager.GetActiveScene();

            var root = Object.FindFirstObjectByType<GameRoot>();
            Assert.That(root, Is.Not.Null, "The build scene has a GameRoot.");
            Assert.That(root.Config, Is.Not.Null, "The GameRoot has its config asset.");
            Assert.That(root.Config.DataVersion, Is.EqualTo(BalanceMigration.CurrentVersion), "The committed config is up to date (run the generator).");
            Assert.That(root.Config.Balance.Validate(), Is.Empty, "The committed config is valid, so the game does not silently fall back to the defaults.");
            Assert.That(root.Session, Is.Not.Null);
            Assert.That(root.Player, Is.Not.Null);
            Assert.That(root.Capsule, Is.Not.Null);
            Assert.That(root.Streamer, Is.Not.Null);
            Assert.That(root.TitleOpen, Is.False, "Tests skip the title screen.");

            // The core loop on the committed balance: pick up, burn, get paid exactly units × price.
            var s = root.Session;
            int id = -1;
            for (int i = 0; i < s.SmallDebrisCount; i++)
            {
                if (s.Ledger.GetUnits(i) <= s.Inventory.FreeUnits)
                {
                    id = i;
                    break;
                }
            }

            Assert.That(id, Is.GreaterThanOrEqualTo(0), "Some landing-zone piece fits the base hold.");
            long credits = s.Wallet.Credits, fuel = s.Wallet.Fuel, units = s.Ledger.GetUnits(id);
            Assert.That(root.TryCollectDebris(id), Is.EqualTo(CollectOutcome.Collected));
            Assert.That(root.TryCollectDebris(id), Is.Not.EqualTo(CollectOutcome.Collected), "Not twice.");
            root.RecycleCarried();
            Assert.That(s.Wallet.Credits - credits, Is.EqualTo(units * s.Balance.CreditsPerUnit));
            Assert.That(s.Wallet.Fuel - fuel, Is.EqualTo(units * s.Balance.FuelPerUnit));
            Assert.That(s.CheckInvariants(out string problem), Is.True, problem);
            yield return null;
        }
    }
}
