using System;
using System.Collections.Generic;

namespace SpaceCleaner.Gameplay
{
    /// <summary>
    /// Full pass D (CPU): partial selection. Moves the <c>k</c> smallest elements (by <c>cmp</c>) to the front of the
    /// list in O(n) on average (Hoare quickselect), in no particular order. Used where only the nearest k of thousands
    /// of candidates are drawn and their order does not matter. No allocation.
    /// </summary>
    public static class ListSelect
    {
        public static void Smallest<T>(List<T> list, int k, Comparison<T> cmp)
        {
            int n = list.Count;
            if (k <= 0 || k >= n)
            {
                return;
            }

            int lo = 0, hi = n - 1, target = k - 1;
            while (lo < hi)
            {
                T pivot = list[(lo + hi) >> 1];
                int i = lo, j = hi;
                while (i <= j)
                {
                    while (cmp(list[i], pivot) < 0)
                    {
                        i++;
                    }

                    while (cmp(list[j], pivot) > 0)
                    {
                        j--;
                    }

                    if (i <= j)
                    {
                        (list[i], list[j]) = (list[j], list[i]);
                        i++;
                        j--;
                    }
                }

                if (target <= j)
                {
                    hi = j;
                }
                else if (target >= i)
                {
                    lo = i;
                }
                else
                {
                    break;
                }
            }
        }
    }
}
