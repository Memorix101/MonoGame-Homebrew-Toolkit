// System.Collections.Generic.Dictionary<TKey, TValue> for the MonoGame Homebrew Toolkit.
//
// Separate chaining over an entry array with a free list, like .NET's implementation, so
// enumeration order matches .NET as long as no entries are removed (insertion order) and
// removed slots are reused first afterwards. Capacities are primes as in .NET.

namespace System.Collections.Generic
{
    public struct KeyValuePair<TKey, TValue>
    {
        private readonly TKey key;
        private readonly TValue value;

        public KeyValuePair(TKey key, TValue value)
        {
            this.key = key;
            this.value = value;
        }

        public TKey Key { get { return key; } }
        public TValue Value { get { return value; } }
    }

    public class Dictionary<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>>
    {
        private struct Entry
        {
            public int hashCode;   // lower 31 bits of the hash, -1 if the slot is free
            public int next;       // index of the next entry in the chain, -1 at the end
            public TKey key;
            public TValue value;
        }

        private int[] _buckets;   // 1-based index into _entries, 0 = empty
        private Entry[] _entries;
        private int _count;
        private int _freeList;
        private int _freeCount;
        private int _version;
        private readonly IEqualityComparer<TKey> _comparer;

        public Dictionary() : this(0, null) { }
        public Dictionary(int capacity) : this(capacity, null) { }
        public Dictionary(IEqualityComparer<TKey> comparer) : this(0, comparer) { }

        public Dictionary(int capacity, IEqualityComparer<TKey> comparer)
        {
            if (capacity < 0) ThrowHelper.ArgumentOutOfRange();
            if (capacity > 0) Initialize(capacity);
            _comparer = comparer != null ? comparer : EqualityComparer<TKey>.Default;
            _freeList = -1;
        }

        public int Count { get { return _count - _freeCount; } }

        public TValue this[TKey key]
        {
            get
            {
                int i = FindEntry(key);
                if (i < 0) ThrowHelper.KeyNotFound();
                return _entries[i].value;
            }
            set { Insert(key, value, false); }
        }

        public void Add(TKey key, TValue value) { Insert(key, value, true); }

        public bool ContainsKey(TKey key) { return FindEntry(key) >= 0; }

        public bool ContainsValue(TValue value)
        {
            EqualityComparer<TValue> c = EqualityComparer<TValue>.Default;
            for (int i = 0; i < _count; i++)
                if (_entries[i].hashCode >= 0 && c.Equals(_entries[i].value, value)) return true;
            return false;
        }

        public bool TryGetValue(TKey key, out TValue value)
        {
            int i = FindEntry(key);
            if (i >= 0)
            {
                value = _entries[i].value;
                return true;
            }
            value = default(TValue);
            return false;
        }

        public bool Remove(TKey key)
        {
            if (key == null) ThrowHelper.ArgumentNull();
            if (_buckets == null) return false;
            int hashCode = _comparer.GetHashCode(key) & 0x7FFFFFFF;
            int bucket = hashCode % _buckets.Length;
            int last = -1;
            for (int i = _buckets[bucket] - 1; i >= 0; last = i, i = _entries[i].next)
            {
                if (_entries[i].hashCode == hashCode && _comparer.Equals(_entries[i].key, key))
                {
                    if (last < 0) _buckets[bucket] = _entries[i].next + 1;
                    else _entries[last].next = _entries[i].next;
                    _entries[i].hashCode = -1;
                    _entries[i].next = _freeList;
                    _entries[i].key = default(TKey);
                    _entries[i].value = default(TValue);
                    _freeList = i;
                    _freeCount++;
                    _version++;
                    return true;
                }
            }
            return false;
        }

        public void Clear()
        {
            if (_count == 0) return;
            for (int i = 0; i < _buckets.Length; i++) _buckets[i] = 0;
            for (int i = 0; i < _count; i++) _entries[i] = default(Entry);
            _count = 0;
            _freeList = -1;
            _freeCount = 0;
            _version++;
        }

        public Enumerator GetEnumerator() { return new Enumerator(this); }
        IEnumerator<KeyValuePair<TKey, TValue>> IEnumerable<KeyValuePair<TKey, TValue>>.GetEnumerator() { return new Enumerator(this); }
        IEnumerator IEnumerable.GetEnumerator() { return new Enumerator(this); }

        private int FindEntry(TKey key)
        {
            if (key == null) ThrowHelper.ArgumentNull();
            if (_buckets == null) return -1;
            int hashCode = _comparer.GetHashCode(key) & 0x7FFFFFFF;
            for (int i = _buckets[hashCode % _buckets.Length] - 1; i >= 0; i = _entries[i].next)
                if (_entries[i].hashCode == hashCode && _comparer.Equals(_entries[i].key, key)) return i;
            return -1;
        }

        private void Initialize(int capacity)
        {
            int size = GetPrime(capacity);
            _buckets = new int[size];
            _entries = new Entry[size];
            _freeList = -1;
        }

        private void Insert(TKey key, TValue value, bool add)
        {
            if (key == null) ThrowHelper.ArgumentNull();
            if (_buckets == null) Initialize(0);
            int hashCode = _comparer.GetHashCode(key) & 0x7FFFFFFF;
            int bucket = hashCode % _buckets.Length;

            for (int i = _buckets[bucket] - 1; i >= 0; i = _entries[i].next)
            {
                if (_entries[i].hashCode == hashCode && _comparer.Equals(_entries[i].key, key))
                {
                    if (add) ThrowHelper.DuplicateKey();
                    _entries[i].value = value;
                    _version++;
                    return;
                }
            }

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
            _entries[index].key = key;
            _entries[index].value = value;
            _buckets[bucket] = index + 1;
            _version++;
        }

        private void Resize()
        {
            int newSize = GetPrime(_count * 2);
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

        private static readonly int[] s_primes = {
            3, 7, 11, 17, 23, 29, 37, 47, 59, 71, 89, 107, 131, 163, 197, 239, 293, 353, 431, 521, 631,
            761, 919, 1103, 1327, 1597, 1931, 2333, 2801, 3371, 4049, 4861, 5839, 7013, 8419, 10103,
            12143, 14591, 17519, 21023, 25229, 30293, 36353, 43627, 52361, 62851, 75431, 90523,
        };

        private static int GetPrime(int min)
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

        public struct Enumerator : IEnumerator<KeyValuePair<TKey, TValue>>
        {
            private readonly Dictionary<TKey, TValue> _dictionary;
            private readonly int _version;
            private int _index;
            private KeyValuePair<TKey, TValue> _current;

            internal Enumerator(Dictionary<TKey, TValue> dictionary)
            {
                _dictionary = dictionary;
                _version = dictionary._version;
                _index = 0;
                _current = default(KeyValuePair<TKey, TValue>);
            }

            public KeyValuePair<TKey, TValue> Current { get { return _current; } }

            object IEnumerator.Current { get { return _current; } }

            public bool MoveNext()
            {
                if (_version != _dictionary._version) ThrowHelper.CollectionModified();
                while ((uint)_index < (uint)_dictionary._count)
                {
                    if (_dictionary._entries[_index].hashCode >= 0)
                    {
                        _current = new KeyValuePair<TKey, TValue>(
                            _dictionary._entries[_index].key, _dictionary._entries[_index].value);
                        _index++;
                        return true;
                    }
                    _index++;
                }
                _index = _dictionary._count + 1;
                _current = default(KeyValuePair<TKey, TValue>);
                return false;
            }

            public void Reset()
            {
                if (_version != _dictionary._version) ThrowHelper.CollectionModified();
                _index = 0;
                _current = default(KeyValuePair<TKey, TValue>);
            }

            public void Dispose() { }
        }
    }
}
