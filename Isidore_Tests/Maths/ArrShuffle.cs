using System;
using System.Diagnostics;
using System.Linq;
using Isidore.Maths;

namespace Isidore_Tests
{
    public class ArrSuffle
    {
        public static bool Run()
        {
            /////////////////////////
            // Permutation table
            ////////////////////////

            // Random seed
            int seed = 123;

            // Table size
            int length = 256;

            // Permutation table
            Stopwatch watch = new Stopwatch();
            watch.Start();
            System.Collections.Generic.IEnumerable<int> pArr = Arr.Permutation(length, new Random(seed));
            watch.Stop();

            Console.WriteLine("Array Permutation Table time: {0}ms", watch.ElapsedMilliseconds);

            // Checks that all the values are present
            int[] pArrSort = pArr.OrderBy(x => x).ToArray();

            if (!pArrSort.SequenceEqual(Enumerable.Range(0, length)))
                return false;

            Console.WriteLine("Arr.Shuffle & Arr.Perutation Passed.");
            return true;
        }
    }
}
