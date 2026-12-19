using System.Collections.Generic;
using NUnit.Framework;
using SpaceCleaner.Gameplay;

namespace SpaceCleaner.Tests.EditorTools
{
    /// <summary>
    /// Full pass D (CPU optimisation of the debris highlighter): the quickselect picks exactly the same k smallest
    /// elements as a full sort would (ties included), for every k, on random, sorted, reversed and constant lists.
    /// </summary>
    public class ListSelectTests
    {
        private static void Check(List<int> source, int k)
        {
            var sorted = new List<int>(source);
            sorted.Sort();
            var picked = new List<int>(source);
            ListSelect.Smallest(picked, k, (a, b) => a.CompareTo(b));
            Assert.AreEqual(source.Count, picked.Count, "no element lost");
            int take = System.Math.Min(System.Math.Max(k, 0), source.Count);
            var head = picked.GetRange(0, take);
            head.Sort();
            CollectionAssert.AreEqual(sorted.GetRange(0, take), head, "k = " + k);
            var all = new List<int>(picked);
            all.Sort();
            CollectionAssert.AreEqual(sorted, all, "the list is only permuted");
        }

        [Test]
        public void PicksTheSameSetAsAFullSort()
        {
            var rnd = new System.Random(20261219);
            foreach (int n in new[] { 0, 1, 2, 3, 10, 161, 700, 3700 })
            {
                var random = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    random.Add(rnd.Next(0, n / 3 + 1)); // many ties
                }

                var ascending = new List<int>(random);
                ascending.Sort();
                var descending = new List<int>(ascending);
                descending.Reverse();
                var constant = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    constant.Add(7);
                }

                foreach (var list in new[] { random, ascending, descending, constant })
                {
                    foreach (int k in new[] { -1, 0, 1, n / 2, n - 1, n, n + 5, 160, 700 })
                    {
                        Check(list, k);
                    }
                }
            }
        }
    }
}
