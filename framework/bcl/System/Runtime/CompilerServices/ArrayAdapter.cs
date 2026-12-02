// T[] as IList<T> / IReadOnlyList<T> / IEnumerable<T>. The IL2C runtime has one array type
// without interface slots, so an array cannot be an interface reference itself. mgrtlink
// (ArrayInterfaces.cs) inserts ArrayAdapter<T>.Wrap(array) wherever the game hands a T[] to a
// place that expects one of the interfaces (an argument, a field, a return value, a cast).
//
// The adapter works on the array itself: writes through IList<T> change the array, as in .NET.
// Like .NET's arrays it is fixed size (Add, Insert, Remove, Clear throw NotSupportedException)
// and its enumerator does not detect modification. One difference: the adapter is not the
// array, so casting it back to T[] or `is T[]` fails.

using System.Collections;
using System.Collections.Generic;

namespace System.Runtime.CompilerServices
{
    public sealed class ArrayAdapter<T> : IList<T>, IReadOnlyList<T>
    {
        private readonly T[] _array;

        private ArrayAdapter(T[] array) { _array = array; }

        // null stays null (passing a null array to an IEnumerable<T> parameter).
        public static ArrayAdapter<T> Wrap(T[] array)
        {
            return array == null ? null : new ArrayAdapter<T>(array);
        }

        public T[] Array { get { return _array; } }

        public int Count { get { return _array.Length; } }
        public bool IsReadOnly { get { return false; } }

        public T this[int index]
        {
            get { return _array[index]; }
            set { _array[index] = value; }
        }

        public int IndexOf(T item)
        {
            var comparer = EqualityComparer<T>.Default;
            for (int i = 0; i < _array.Length; i++)
                if (comparer.Equals(_array[i], item)) return i;
            return -1;
        }

        public bool Contains(T item) { return IndexOf(item) >= 0; }

        public void CopyTo(T[] array, int arrayIndex)
        {
            if (array == null) ThrowHelper.ArgumentNull();
            if (arrayIndex < 0 || array.Length - arrayIndex < _array.Length) ThrowHelper.ArgumentOutOfRange();
            for (int i = 0; i < _array.Length; i++) array[arrayIndex + i] = _array[i];
        }

        public void Add(T item) { throw new NotSupportedException("Collection was of a fixed size."); }
        public void Clear() { throw new NotSupportedException("Collection was of a fixed size."); }
        public void Insert(int index, T item) { throw new NotSupportedException("Collection was of a fixed size."); }
        public bool Remove(T item) { throw new NotSupportedException("Collection was of a fixed size."); }
        public void RemoveAt(int index) { throw new NotSupportedException("Collection was of a fixed size."); }

        public Enumerator GetEnumerator() { return new Enumerator(_array); }
        IEnumerator<T> IEnumerable<T>.GetEnumerator() { return new Enumerator(_array); }
        IEnumerator IEnumerable.GetEnumerator() { return new Enumerator(_array); }

        public struct Enumerator : IEnumerator<T>
        {
            private readonly T[] _array;
            private int _index;

            internal Enumerator(T[] array)
            {
                _array = array;
                _index = -1;
            }

            public T Current { get { return _array[_index]; } }
            object IEnumerator.Current { get { return _array[_index]; } }

            public bool MoveNext()
            {
                if (_index < _array.Length) _index++;
                return _index < _array.Length;
            }

            public void Reset() { _index = -1; }
            public void Dispose() { }
        }
    }
}
