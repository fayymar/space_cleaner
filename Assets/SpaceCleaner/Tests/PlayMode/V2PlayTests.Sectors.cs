using System.Collections;
using NUnit.Framework;
using SpaceCleaner.Core.V2;
using SpaceCleaner.Gameplay.V2;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace SpaceCleaner.Tests.PlayMode
{
    /// <summary>The three sectors in the running game: the course table, the closed sector, the flight, the save.</summary>
    public sealed partial class V2PlayTests
    {
        private void ClearSector(int sector, double share)
        {
            var g = _root.Game;
            int need = (int)System.Math.Ceiling(g.Sectors.Size[sector] * share) - g.SectorBurned(sector);
            for (int id = 0; id < g.Ledger.OriginalCount && need > 0; id++)
            {
                if (g.Sectors.SectorOf[id] == sector && g.Ledger.TryPickUp(id, 77) && g.Deliver(id, 77))
                {
                    need--;
                }
            }
        }

        [UnityTest]
        public IEnumerator Sectors_TheTableOpensTheMap_AndEscClosesIt()
        {
            yield return Build();
            var table = Object.FindAnyObjectByType<V2CourseTable>();
            Assert.IsNotNull(table);
            float end = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < end && !(_root.AimInteractable is V2CourseTable))
            {
                Place(table.transform.position + new Vector3(-1.7f, 1.6f, 0f), table.AimPoint);
                yield return null;
            }

            Assert.IsTrue(_root.AimInteractable is V2CourseTable, "the table can be reached with E");
            yield return new WaitForSecondsRealtime(0.6f);
            StringAssert.Contains(V2Text.SectorName(2), table.ListText);
            table.Interact(_root);
            Assert.IsTrue(_root.MapOpen && _root.IsModalOpen);
            _input.Press(new SpaceCleaner.Gameplay.PlayerInputFrame { PausePressed = true });
            yield return null;
            yield return null;
            Assert.IsFalse(_root.MapOpen);
            Assert.IsFalse(_root.Paused, "Esc closes the map only");
        }

        /// <summary>Owner, 02.01.2027: different junk in every sector.</summary>
        [UnityTest]
        public IEnumerator Sectors_EachHasItsOwnJunkModels()
        {
            yield return Build();
            var g = _root.Game;
            var art = SpaceCleaner.Gameplay.ArtLibrary.Active;
            var seen = new System.Collections.Generic.HashSet<Mesh>[V2SectorMap.Count, 5];
            for (int s = 0; s < V2SectorMap.Count; s++)
            {
                for (int c = 0; c < 5; c++)
                {
                    seen[s, c] = new System.Collections.Generic.HashSet<Mesh>();
                    Assert.IsNotEmpty(V2SectorLook.PoolOf(art, s, (V2Category)c), "sector " + s + " category " + (V2Category)c);
                }
            }

            for (int id = 0; id < g.Specs.Length; id++)
            {
                if (g.Specs[id].Rare == V2Rare.None && (int)g.Specs[id].Category < 5)
                {
                    seen[g.Sectors.SectorOf[id], (int)g.Specs[id].Category].Add(_root.FieldView.ModelOf(id));
                }
            }

            foreach (var c in new[] { V2Category.SmallDebris, V2Category.IndustrialScrap, V2Category.Electronics, V2Category.LargeWreckage })
            {
                for (int s = 1; s < V2SectorMap.Count; s++)
                {
                    Assert.IsFalse(seen[s, (int)c].Overlaps(seen[s - 1, (int)c]), c + ": sector " + s + " repeats the models of the one before");
                }
            }
        }

        [UnityTest]
        public IEnumerator Sectors_ClosedUntilSixtyPercent_ThenTheShipFliesAndTheFieldChanges()
        {
            yield return Build();
            yield return Until(() => _root.PlayerInAir, 5f, "the player in the ship");
            var g = _root.Game;
            Assert.IsFalse(_root.TryFlyTo(1), "closed");
            ClearSector(0, V2SectorMap.UnlockShare);
            Assert.IsTrue(g.IsSectorOpen(1));
            Assert.IsFalse(_root.TryFlyTo(2), "one after the other");
            int here = Nearest(id => true);
            Assert.AreEqual(0, _root.Field.SectorOf(here));

            _root.SetMapOpen(true);
            Assert.IsTrue(_root.TryFlyTo(1));
            Assert.IsTrue(_root.Flying && !_root.MapOpen);
            yield return Until(() => !_root.Flying, V2Root.FlightSeconds + 15f, "the arrival");
            Assert.AreEqual(1, g.CurrentSector);
            foreach (var e in _root.Messages.All)
            {
                Assert.AreNotEqual(V2Text.SectorOpened(1), e.Text, "the notice is outdated once the ship is there");
            }

            Assert.IsFalse(_root.IsVisible(here), "the landing zone stayed behind");
            int there = Nearest(id => true);
            Assert.AreEqual(1, _root.Field.SectorOf(there));
            Assert.IsTrue(_root.IsVisible(there));

            // the pieces of the new sector are real targets
            int small = Nearest(id => g.Ledger.SizeOf(id) == V2SizeClass.Small);
            yield return AimAt(small, 1.2f);
            Assert.AreEqual(small, _root.AimPiece);

            Assert.IsTrue(_root.Save());
            Destroy();
            yield return null;
            yield return Build();
            Assert.AreEqual(1, _root.Game.CurrentSector, "the save keeps the sector");
            Assert.AreEqual(1, _root.Field.Sector);
        }
    }
}
