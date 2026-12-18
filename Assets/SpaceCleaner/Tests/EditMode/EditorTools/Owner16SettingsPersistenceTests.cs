using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SpaceCleaner.Gameplay;
using UnityEngine;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// Owner requirement 14: every on/off setting (every check box of the menus) is stored, and after a "restart" (the
    /// in-memory cache dropped, values read back from PlayerPrefs) shows exactly what was set. The Editor's stored settings
    /// are snapshotted before and put back after, so the owner's own preferences are never changed by the test.
    /// </summary>
    public class Owner16SettingsPersistenceTests
    {
        private readonly Dictionary<string, (int kind, int i, float f, string s)> _snapshot = new Dictionary<string, (int, int, float, string)>();

        private static IEnumerable<PropertyInfo> BoolSettings()
        {
            foreach (var p in typeof(GameSettings).GetProperties(BindingFlags.Public | BindingFlags.Static))
            {
                if (p.PropertyType == typeof(bool) && p.CanWrite && p.CanRead && p.GetSetMethod() != null)
                {
                    yield return p;
                }
            }
        }

        [SetUp]
        public void Snapshot()
        {
            _snapshot.Clear();
            foreach (string k in GameSettings.StoredKeys)
            {
                string key = GameSettings.Prefix + k;
                if (!PlayerPrefs.HasKey(key))
                {
                    _snapshot[key] = (0, 0, 0f, null);
                }
                else if (PlayerPrefs.GetInt(key, int.MinValue) != int.MinValue)
                {
                    _snapshot[key] = (1, PlayerPrefs.GetInt(key), 0f, null);
                }
                else if (!float.IsNaN(PlayerPrefs.GetFloat(key, float.NaN)))
                {
                    _snapshot[key] = (2, 0, PlayerPrefs.GetFloat(key), null);
                }
                else
                {
                    _snapshot[key] = (3, 0, 0f, PlayerPrefs.GetString(key));
                }
            }
        }

        [TearDown]
        public void Restore()
        {
            foreach (var pair in _snapshot)
            {
                switch (pair.Value.kind)
                {
                    case 0: PlayerPrefs.DeleteKey(pair.Key); break;
                    case 1: PlayerPrefs.SetInt(pair.Key, pair.Value.i); break;
                    case 2: PlayerPrefs.SetFloat(pair.Key, pair.Value.f); break;
                    default: PlayerPrefs.SetString(pair.Key, pair.Value.s); break;
                }
            }

            PlayerPrefs.Save();
            GameSettings.UseInMemoryDefaults(true); // other tests run on in-memory defaults
        }

        [Test]
        public void EveryCheckBox_SurvivesARestart_InBothStates()
        {
            int checkedCount = 0;
            foreach (var p in BoolSettings())
            {
                foreach (bool value in new[] { true, false })
                {
                    GameSettings.UseInMemoryDefaults(false); // the real store
                    p.SetValue(null, value);
                    GameSettings.Save();
                    GameSettings.UseInMemoryDefaults(false); // "restart": the cache is dropped, values are read back from PlayerPrefs
                    Assert.That((bool)p.GetValue(null), Is.EqualTo(value), p.Name + " after a restart");
                }

                checkedCount++;
            }

            Assert.That(checkedCount, Is.GreaterThanOrEqualTo(10), "all on/off settings are covered");
        }
    }
}

