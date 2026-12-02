// System.Collections.Generic.HashSet<T> for the MonoGame Homebrew Toolkit.
//
// Built like Dictionary<TKey, TValue> here (and .NET's HashSet): chains over an entry array
// with a free list, prime capacities, so enumeration order is insertion order as long as
// nothing is removed, and removed slots are reused first. null is a valid item, as in .NET.

namespace System.Collections.Generic
{
    public class HashSet<T> : ICollection<T>, IReadOnlyCollection<T>
    {
        private struct Entry
        {
            public int hashCode;   // lower 31 bits of the hash, -1 if the slot is free
            public int next;
            public T value;
        }

        private int[] _buckets;   // 1-based index into _entries, 0 = empty
        private Entry[] _entries;
        private int _count;
        private int _freeList = -1;
        private int _freeCount;
        private int _version;
        private readonly IEqualityComparer<T> _comparer;

        public HashSet() : this((IEqualityComparer<T>)null) { }

        public HashSet(IEqualityComparer<T> comparer)
        {
            _comparer = comparer != null ? comparer : EqualityComparer<T>.Default;
        }

        public HashSet(int capacity) : this(capacity, null) { }

        public HashSet(int capacity, IEqualityComparer<T> comparer) : this(comparer)
        {
            if (capacity < 0) ThrowHelper.ArgumentOutOfRange();
            if (capacity > 0) Initialize(capacity);
        }

        public HashSet(IEnumerable<T> collection) : this(collection, null) { }

        public HashSet(IEnumerable<T> collection, IEqualityComparer<T> comparer) : this(comparer)
        {
            if (collection == null) ThrowHelper.ArgumentNull();
            UnionWith(collection);
        }

        public int Count { get { return _count - _freeCount; } }
        public bool IsReadOnly { get { return false; } }
        public IEqualityComparer<T> Comparer { get { return _comparer; } }

        private int Hash(T item)
        {
            return item == null ? 0 : (_comparer.GetHashCode(item) & 0x7FFFFFFF);
        }

        private int FindItemIndex(T item)
        {
            if (_buckets == null) return -1;
            int hashCode = Hash(item);
            for (int i = _buckets[hashCode % _buckets.Length] - 1; i >= 0; i = _entries[i].next)
                if (_entries[i].hashCode == hashCode && _comparer.Equals(_entries[i].value, item)) return i;
            return -1;
        }

        public bool Contains(T item) { return FindItemIndex(item) >= 0; }

        public bool Add(T item)
        {
            if (_buckets == null) Initialize(0);
            int hashCode = Hash(item);
            int bucket = hashCode % _buckets.Length;
            for (int i = _buckets[bucket] - 1; i >= 0; i = _entries[i].next)
                if (_entries[i].hashCode == hashCode && _comparer.Equals(_entries[i].value, item)) return false;

            int index;
            if (_freeCount > 0)
            {
                index = _freeList;
                _freeList = _entries[index].next;
                _freeCount--;
            }
            else
            {
                if (_count == _entries.Length)
                {
                    Resize();
                    bucket = hashCode % _buckets.Length;
                }
                index = _count;
                _count++;
            }
            _entries[index].hashCode = hashCode;
            _entries[index].next = _buckets[bucket] - 1;
            _entries[index].value = item;
            _buckets[bucket] = index + 1;
            _version++;
            return true;
        }

        void ICollection<T>.Add(T item) { Add(item); }

        public bool Remove(T item)
        {
            if (_buckets == null) return false;
            int hashCode = Hash(item);
            int bucket = hashCode % _buckets.Length;
            int last = -1;
            for (int i = _buckets[bucket] - 1; i >= 0; last = i, i = _entries[i].next)
            {
                if (_entries[i].hashCode == hashCode && _comparer.Equals(_entries[i].value, item))
                {
                    if (last < 0) _buckets[bucket] = _entries[i].next + 1;
                    else _entries[last].next = _entries[i].next;
                    _entries[i].hashCode = -1;
                    _entries[i].next = _freeList;
                    _entries[i].value = default(T);
                    _freeList = i;
                    _freeCount++;
                    _version++;
                    return true;
                }
            }
            return false;
        }

        public int RemoveWhere(Predicate<T> match)
        {
            if (match == null) ThrowHelper.ArgumentNull();
            int removed = 0;
            for (int i = 0; i < _count; i++)
            {
                if (_entries[i].hashCode >= 0)
                {
                    T value = _entries[i].value;
                    if (match(value) && Remove(value)) removed++;
                }
            }
            return removed;
        }

        public void Clear()
        {
            if (_count > 0)
            {
                for (int i = 0; i < _buckets.Length; i++) _buckets[i] = 0;
                for (int i = 0; i < _count; i++) _entries[i] = default(Entry);
                _count = 0;
                _freeList = -1;
                _freeCount = 0;
            }
            _version++;
        }

        public void UnionWith(IEnumerable<T> other)
        {
            if (other == null) ThrowHelper.ArgumentNull();
            foreach (T item in other) Add(item);
        }

        public void ExceptWith(IEnumerable<T> other)
        {
            if (other == null) ThrowHelper.ArgumentNull();
            foreach (T item in other) Remove(item);
        }

        public void IntersectWith(IEnumerable<T> other)
        {
            if (other == null) ThrowHelper.ArgumentNull();
            var keep = new HashSet<T>(other, _comparer);
            for (int i = 0; i < _count; i++)
                if (_entries[i].hashCode >= 0 && !keep.Contains(_entries[i].value))
                    Remove(_entries[i].value);
        }

        public bool Overlaps(IEnumerable<T> other)
        {
            if (other == null) ThrowHelper.ArgumentNull();
            foreach (T item in other)
                if (Contains(item)) return true;
            return false;
        }

        public bool SetEquals(IEnumerable<T> other)
        {
            if (other == null) ThrowHelper.ArgumentNull();
            var set = new HashSet<T>(other, _comparer);
            if (set.Count != Count) return false;
            foreach (T item in set)
                if (!Contains(item)) return false;
            return true;
        }

        public void CopyTo(T[] array) { CopyTo(array, 0); }

        public void CopyTo(T[] array, int arrayIndex)
        {
            if (array == null) ThrowHelper.ArgumentNull();
            if (arrayIndex < 0 || array.Length - arrayIndex < Count) ThrowHelper.ArgumentOutOfRange();
            for (int i = 0; i < _count; i++)
                if (_entries[i].hashCode >= 0) array[arrayIndex++] = _entries[i].value;
        }

        public Enumerator GetEnumerator() { return new Enumerator(this); }
        IEnumerator<T> IEnumerable<T>.GetEnumerator() { return new Enumerator(this); }
        IEnumerator IEnumerable.GetEnumerator() { return new Enumerator(this); }

        private void Initialize(int capacity)
        {
            int size = Primes.Get(capacity);
            _buckets = new int[size];
            _entries = new Entry[size];
            _freeList = -1;
        }

        private void Resize()
        {
            int newSize = Primes.Get(_count * 2);
            int[] buckets = new int[newSize];
            Entry[] entries = new Entry[newSize];
            for (int i = 0; i < _count; i++) entries[i] = _entries[i];
            for (int i = 0; i < _count; i++)
            {
                if (entries[i].hashCode >= 0)
                {
                    int bucket = entries[i].hashCode % newSize;
                    entries[i].next = buckets[bucket] - 1;
                    buckets[bucket] = i + 1;
                }
            }
            _buckets = buckets;
            _entries = entries;
        }

        public struct Enumerator : IEnumerator<T>
        {
            private readonly HashSet<T> _set;
            private readonly int _version;
            private int _index;
            private T _current;

            internal Enumerator(HashSet<T> set)
            {
                _set = set;
                _version = set._version;
                _index = 0;
                _current = default(T);
            }

            public T Current { get { return _current; } }
            object IEnumerator.Current { get { return _current; } }

            public bool MoveNext()
            {
                if (_version != _set._version) ThrowHelper.CollectionModified();
                while ((uint)_index < (uint)_set._count)
                {
                    if (_set._entries[_index].hashCode >= 0)
                    {
                        _current = _set._entries[_index].value;
                        _index++;
                        return true;
                    }
                    _index++;
                }
                _index = _set._count + 1;
                _current = default(T);
                return false;
            }

            public void Reset()
            {
                if (_version != _set._version) ThrowHelper.CollectionModified();
                _index = 0;
                _current = default(T);
            }

            public void Dispose() { }
        }
    }

    // Prime capacities of the hash based collections (as in .NET).
    internal static class Primes
    {
        private static readonly int[] s_primes = {
            3, 7, 11, 17, 23, 29, 37, 47, 59, 71, 89, 107, 131, 163, 197, 239, 293, 353, 431, 521, 631,
            761, 919, 1103, 1327, 1597, 1931, 2333, 2801, 3371, 4049, 4861, 5839, 7013, 8419, 10103,
            12143, 14591, 17519, 21023, 25229, 30293, 36353, 43627, 52361, 62851, 75431, 90523,
        };

        public static int Get(int min)
        {
            for (int i = 0; i < s_primes.Length; i++)
                if (s_primes[i] >= min) return s_primes[i];
            for (int i = min | 1; ; i += 2)
            {
                bool prime = true;
                for (int d = 3; d * d <= i; d += 2)
                    if (i % d == 0) { prime = false; break; }
                if (prime) return i;
            }
        }
    }
}
