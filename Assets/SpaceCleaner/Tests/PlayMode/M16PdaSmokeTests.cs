using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core;
using SpaceCleaner.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>
    /// M16 PDA flow: Q raises it, the world runs at the configured slow time scale, Esc / pause / death / travel never
    /// leave a wrong time scale behind, oxygen really drains slower, and the catalogue never buys.
    /// </summary>
    public class M16PdaSmokeTests : PrototypeWorldFixture
    {
        [UnityTest]
        public IEnumerator Q_OpensThePda_SlowsTheWorld_EscRestoresIt()
        {
            yield return BuildWorld();
            Assert.That(Root.PdaOpen, Is.False);
            Press(new PlayerInputFrame { PdaPressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.PdaOpen, Is.True, "Q raises the PDA");
            Assert.That(Time.timeScale, Is.EqualTo(Root.PdaTimeScale).Within(0.001f));
            Assert.That(Root.PdaTimeScale, Is.EqualTo(0.2f).Within(0.001f), "master plan: five times slower");
            Assert.That(Root.IsModalOpen, Is.True, "tools and camera are blocked like any modal screen");

            Press(new PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.That(Root.PdaOpen, Is.False, "Esc closes the PDA first");
            Assert.That(Root.IsPaused, Is.False, "and does not open the pause menu at the same time");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator PauseAndDeath_CloseThePda_WithoutAWrongTimeScale()
        {
            yield return BuildWorld();
            Root.SetPdaOpen(true);
            Root.SetPaused(true);
            Assert.That(Root.PdaOpen, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(0f), "pause wins");
            Root.SetPaused(false);
            Assert.That(Time.timeScale, Is.EqualTo(1f));

            Root.SetPdaOpen(true);
            Assert.That(Time.timeScale, Is.EqualTo(Root.PdaTimeScale).Within(0.001f));
            Root.Session.Die();
            yield return null;
            Assert.That(Root.PdaOpen, Is.False, "death closes the PDA");
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator Oxygen_DrainsSlower_WhileThePdaIsOpen()
        {
            yield return BuildWorld();
            // float outside the capsule so oxygen drains
            Root.Player.Teleport(Root.FieldDock.position + new Vector3(0f, 0f, -30f), 0f, 0f);
            Root.Session.Oxygen.FillToMax();
            yield return null;
            yield return null;
            double a = Root.Session.Oxygen.Current;
            yield return new WaitForSecondsRealtime(1f);
            double closedDrain = a - Root.Session.Oxygen.Current;

            Root.SetPdaOpen(true);
            double b = Root.Session.Oxygen.Current;
            yield return new WaitForSecondsRealtime(1f);
            double openDrain = b - Root.Session.Oxygen.Current;
            Root.SetPdaOpen(false);

            Assume.That(closedDrain, Is.GreaterThan(0.3), "oxygen drains outside the capsule");
            Assert.That(openDrain, Is.LessThan(closedDrain * 0.4), $"drain per real second: closed {closedDrain:0.00}, open {openDrain:0.00}");
        }

        [UnityTest]
        public IEnumerator Catalogue_ShowsTheShopsVerdict_AndNeverBuys()
        {
            yield return BuildWorld();
            var s = Root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 5_000);
            long credits = s.Wallet.Credits;
            int owned = s.Upgrades.Owned.Count;
            Root.SetPdaOpen(true, PdaTab.Catalog);
            yield return null;
            yield return null;
            var view = Object.FindAnyObjectByType<HudView>();
            // M18: shop upgrades, then the processing modules (each kind with its own purchase rule)
            Assert.That(view.PdaCatalogShown.Count, Is.EqualTo(s.Balance.Upgrades.Count + s.ModuleCatalog.Modules.Count));
            foreach (var e in view.PdaCatalogShown)
            {
                var shop = e.IsModule ? GameSession.ToCatalogStatus(s.CheckModule(e.Id)) : GameSession.ToCatalogStatus(s.CheckPurchase(e.Id));
                // owner requirement 3: an owned top level reads "max level"; everything else is exactly the shop's verdict
                Assert.That(e.Status, shop == PdaItemStatus.Owned && e.Level == e.Levels && e.Levels > 1 ? Is.EqualTo(PdaItemStatus.MaxLevel) : Is.EqualTo(shop), e.Id);
            }

            Assert.That(s.Wallet.Credits, Is.EqualTo(credits));
            Assert.That(s.Upgrades.Owned.Count, Is.EqualTo(owned));
            Root.SetPdaOpen(false);
        }

        [UnityTest]
        public IEnumerator EveryTab_Draws_InBothLanguages_WithoutErrors()
        {
            // owner requirements 3, 8, 9: all sections (incl. Equipment and Statistics) draw with real data; any exception or
            // error log fails the test (Unity Test Framework treats unexpected error logs as failures)
            yield return BuildWorld();
            var s = Root.Session;
            s.Wallet.TryAdd(ResourceKind.Credits, 50_000);
            s.DebugAddComponents("energy_core", 2);
            var lang = GameSettings.Language;
            foreach (var l in new[] { GameLanguage.Russian, GameLanguage.English })
            {
                GameSettings.Language = l;
                foreach (PdaTab tab in System.Enum.GetValues(typeof(PdaTab)))
                {
                    Root.SetPdaOpen(true, tab);
                    yield return null;
                    yield return null;
                    Assert.That(Root.PdaOpen, Is.True, tab + " " + l);
                    Assert.That(Root.PdaTab, Is.EqualTo(tab));
                }
            }

            GameSettings.Language = lang;
            Root.SetPdaOpen(false);
        }
    }
}
