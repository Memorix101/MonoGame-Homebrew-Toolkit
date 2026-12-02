// The sort of Array.Sort and List<T>.Sort: .NET 8's ArraySortHelper<T> (introspective sort:
// insertion sort up to 16 elements, median-of-three quicksort, heapsort when the recursion
// gets too deep), ported from spans to array + offset. Same algorithm, so the same order as
// .NET also for elements that compare equal (the sort is not stable).
// .NET's ArraySortHelper is MIT licensed (.NET Foundation).

using System.Collections.Generic;

namespace System.Runtime.CompilerServices
{
    internal static class ArraySortHelper<T>
    {
        private const int IntrosortSizeThreshold = 16;

        public static void Sort(T[] keys, int index, int length, IComparer<T> comparer)
        {
            if (comparer == null) comparer = Comparer<T>.Default;
            IntrospectiveSort(keys, index, length, comparer.Compare);
        }

        public static void IntrospectiveSort(T[] keys, int index, int length, Comparison<T> comparer)
        {
            if (length > 1)
                IntroSort(keys, index, length, 2 * (Log2((uint)length) + 1), comparer);
        }

        private static int Log2(uint value)
        {
            int log = 0;
            while ((value >>= 1) != 0) log++;
            return log;
        }

        private static void SwapIfGreater(T[] keys, Comparison<T> comparer, int i, int j)
        {
            if (comparer(keys[i], keys[j]) > 0)
            {
                T key = keys[i];
                keys[i] = keys[j];
                keys[j] = key;
            }
        }

        private static void Swap(T[] a, int i, int j)
        {
            T t = a[i];
            a[i] = a[j];
            a[j] = t;
        }

        // keys[lo .. lo + length)
        private static void IntroSort(T[] keys, int lo, int length, int depthLimit, Comparison<T> comparer)
        {
            int partitionSize = length;
            while (partitionSize > 1)
            {
                if (partitionSize <= IntrosortSizeThreshold)
                {
                    if (partitionSize == 2)
                    {
                        SwapIfGreater(keys, comparer, lo, lo + 1);
                        return;
                    }
                    if (partitionSize == 3)
                    {
                        SwapIfGreater(keys, comparer, lo, lo + 1);
                        SwapIfGreater(keys, comparer, lo, lo + 2);
                        SwapIfGreater(keys, comparer, lo + 1, lo + 2);
                        return;
                    }
                    InsertionSort(keys, lo, partitionSize, comparer);
                    return;
                }
                if (depthLimit == 0)
                {
                    HeapSort(keys, lo, partitionSize, comparer);
                    return;
                }
                depthLimit--;
                int p = PickPivotAndPartition(keys, lo, partitionSize, comparer);
                // The pivot is in place; sort the right part recursively, loop over the left one.
                IntroSort(keys, lo + p + 1, partitionSize - (p + 1), depthLimit, comparer);
                partitionSize = p;
            }
        }

        private static int PickPivotAndPartition(T[] keys, int lo, int length, Comparison<T> comparer)
        {
            int hi = length - 1;
            int middle = hi >> 1;
            SwapIfGreater(keys, comparer, lo, lo + middle);
            SwapIfGreater(keys, comparer, lo, lo + hi);
            SwapIfGreater(keys, comparer, lo + middle, lo + hi);

            T pivot = keys[lo + middle];
            Swap(keys, lo + middle, lo + hi - 1);
            int left = 0, right = hi - 1;
            while (left < right)
            {
                while (comparer(keys[lo + ++left], pivot) < 0) { }
                while (comparer(pivot, keys[lo + --right]) < 0) { }
                if (left >= right) break;
                Swap(keys, lo + left, lo + right);
            }
            if (left != hi - 1) Swap(keys, lo + left, lo + hi - 1);
            return left;
        }

        private static void HeapSort(T[] keys, int lo, int n, Comparison<T> comparer)
        {
            for (int i = n >> 1; i >= 1; i--) DownHeap(keys, lo, i, n, comparer);
            for (int i = n; i > 1; i--)
            {
                Swap(keys, lo, lo + i - 1);
                DownHeap(keys, lo, 1, i - 1, comparer);
            }
        }

        private static void DownHeap(T[] keys, int lo, int i, int n, Comparison<T> comparer)
        {
            T d = keys[lo + i - 1];
            while (i <= n >> 1)
            {
                int child = 2 * i;
                if (child < n && comparer(keys[lo + child - 1], keys[lo + child]) < 0) child++;
                if (!(comparer(d, keys[lo + child - 1]) < 0)) break;
                keys[lo + i - 1] = keys[lo + child - 1];
                i = child;
            }
            keys[lo + i - 1] = d;
        }

        private static void InsertionSort(T[] keys, int lo, int length, Comparison<T> comparer)
        {
            for (int i = 0; i < length - 1; i++)
            {
                T t = keys[lo + i + 1];
                int j = i;
                while (j >= 0 && comparer(t, keys[lo + j]) < 0)
                {
                    keys[lo + j + 1] = keys[lo + j];
                    j--;
                }
                keys[lo + j + 1] = t;
            }
        }
    }

    // Generic static methods of System.Array the IL2C runtime cannot have (generic): mgrtlink
    // redirects calls of System.Array.<name> with the same signature here (MgrtRedirect).
    [MgrtRedirect("System.Array")]
    public static class MgrtArrayMethods
    {
        public static void Sort<T>(T[] array)
        {
            if (array == null) ThrowHelper.ArgumentNull();
            ArraySortHelper<T>.Sort(array, 0, array.Length, null);
        }

        public static void Sort<T>(T[] array, int index, int length)
        {
            Sort(array, index, length, null);
        }

        public static void Sort<T>(T[] array, IComparer<T> comparer)
        {
            if (array == null) ThrowHelper.ArgumentNull();
            ArraySortHelper<T>.Sort(array, 0, array.Length, comparer);
        }

        public static void Sort<T>(T[] array, int index, int length, IComparer<T> comparer)
        {
            if (array == null) ThrowHelper.ArgumentNull();
            if (index < 0 || length < 0 || array.Length - index < length) ThrowHelper.ArgumentOutOfRange();
            ArraySortHelper<T>.Sort(array, index, length, comparer);
        }

        public static void Sort<T>(T[] array, Comparison<T> comparison)
        {
            if (array == null || comparison == null) ThrowHelper.ArgumentNull();
            ArraySortHelper<T>.IntrospectiveSort(array, 0, array.Length, comparison);
        }

        public static int IndexOf<T>(T[] array, T value)
        {
            if (array == null) ThrowHelper.ArgumentNull();
            var comparer = EqualityComparer<T>.Default;
            for (int i = 0; i < array.Length; i++)
                if (comparer.Equals(array[i], value)) return i;
            return -1;
        }

        public static void Resize<T>(ref T[] array, int newSize)
        {
            if (newSize < 0) ThrowHelper.ArgumentOutOfRange();
            T[] larray = array;
            if (larray == null)
            {
                array = new T[newSize];
                return;
            }
            if (larray.Length != newSize)
            {
                T[] newArray = new T[newSize];
                int n = larray.Length < newSize ? larray.Length : newSize;
                for (int i = 0; i < n; i++) newArray[i] = larray[i];
                array = newArray;
            }
        }

        public static void Fill<T>(T[] array, T value)
        {
            if (array == null) ThrowHelper.ArgumentNull();
            for (int i = 0; i < array.Length; i++) array[i] = value;
        }

        public static void Reverse<T>(T[] array)
        {
            if (array == null) ThrowHelper.ArgumentNull();
            for (int i = 0, j = array.Length - 1; i < j; i++, j--)
            {
                T t = array[i];
                array[i] = array[j];
                array[j] = t;
            }
        }

        public static T[] Empty<T>() { return new T[0]; }
    }

    // Marks a class whose static methods stand in for members of a runtime type (mgrtlink).
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class MgrtRedirectAttribute : Attribute
    {
        public MgrtRedirectAttribute(string typeName) { TypeName = typeName; }
        public string TypeName { get; private set; }
    }
}
