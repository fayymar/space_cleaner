using System.Collections;
using System.IO;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Gameplay.V2;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>The developer menu in the running game: the player's save stays byte for byte, the jumps work, the way back works.</summary>
    public sealed partial class V2PlayTests
    {
        [UnityTest]
        public IEnumerator DevMenu_NeverTouchesThePlayersSave_AndLeadsBackToIt()
        {
            yield return Build();
            Assert.IsNotNull(Object.FindAnyObjectByType<V2DevMenu>(), "the Editor always has the menu");
            _root.SetDevMenuOpen(true);
            yield return null;
            Assert.IsTrue(_root.DevMenuOpen);
            Assert.IsFalse(_root.DevRun, "opening the menu changes nothing");
            Assert.AreEqual(0f, Time.timeScale);

            _root.DevAddCredits(1_000_000);
            Assert.IsTrue(_root.DevRun);
            string own = Path.Combine(_dir, V2SaveStore.DefaultFileName);
            byte[] before = File.ReadAllBytes(own);

            _root.DevGrantTools();
            Assert.IsTrue(_root.DevJumpTo(0.10));
            Assert.AreEqual(10_000, _root.Game.Ledger.BurnedOriginals);
            Assert.IsFalse(_root.DevJumpTo(0.10), "never back or twice");
            _root.DevSetSpeed(4f);
            _root.DevSetEndlessOxygen(true);
            _root.SetDevMenuOpen(false);
            Assert.AreEqual(4f, Time.timeScale);
            yield return null;
            yield return null;
            Assert.IsTrue(_root.Save());
            CollectionAssert.AreEqual(before, File.ReadAllBytes(own), "the player's save is untouched");
            Assert.IsTrue(_root.DevSaveExists);

            Assert.IsTrue(_root.LeaveDevRun());
            Assert.IsFalse(_root.DevRun);
            Assert.AreEqual(0, _root.Game.Ledger.BurnedOriginals);
            Assert.AreEqual(0, _root.Game.Wallet.CreditsCents);
            Assert.AreEqual(1f, Time.timeScale);

            Assert.IsTrue(_root.DevContinue());
            Assert.AreEqual(10_000, _root.Game.Ledger.BurnedOriginals);
        }

        [UnityTest]
        public IEnumerator DevMenu_JumpToTheEnd_StartsTheFlightHome()
        {
            yield return Build();
            _root.SetDevMenuOpen(true);
            Assert.IsFalse(_root.DevLaunchHome(), "not won yet");
            Assert.IsTrue(_root.DevJumpTo(1.0));
            yield return null;
            Assert.IsTrue(_root.DevLaunchHome());
            Assert.IsFalse(_root.DevMenuOpen);
            yield return Until(() => _root.ResultOpen, 90f, "the result screen after the flight home");
            Assert.AreEqual(100_000, _root.Result.IdsBurned);
        }
    }
}
