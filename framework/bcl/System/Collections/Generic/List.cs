// System.Collections.Generic.List<T> for the MonoGame Homebrew Toolkit.
//
// Same observable behavior as .NET for the members provided: growth by doubling (initial
// capacity 4), Remove keeps order, Sort is .NET's introsort (ArraySortHelper, same order as .NET, not stable), the enumerator
// throws when the list is modified during enumeration.
// Element copies use loops for now; a native memmove can replace them once measured.

namespace System.Collections.Generic
{
    public class List<T> : IList<T>, IReadOnlyList<T>
    {
        private const int DefaultCapacity = 4;

        private T[] _items;
        private int _size;
        private int _version;

        private static readonly T[] s_empty = new T[0];

        public List() { _items = s_empty; }

        public List(int capacity)
        {
            if (capacity < 0) ThrowHelper.ArgumentOutOfRange();
            _items = capacity == 0 ? s_empty : new T[capacity];
        }

        public List(IEnumerable<T> collection)
        {
            _items = s_empty;
            IEnumerator<T> e = collection.GetEnumerator();
            try
            {
                while (e.MoveNext()) Add(e.Current);
            }
            finally
            {
                e.Dispose();
            }
        }

        public int Count { get { return _size; } }

        bool ICollection<T>.IsReadOnly { get { return false; } }

        public int Capacity
        {
            get { return _items.Length; }
            set
            {
                if (value < _size) ThrowHelper.ArgumentOutOfRange();
                if (value == _items.Length) return;
                if (value == 0) { _items = s_empty; return; }
                T[] newItems = new T[value];
                for (int i = 0; i < _size; i++) newItems[i] = _items[i];
                _items = newItems;
            }
        }

        public T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_size) ThrowHelper.ArgumentOutOfRange();
                return _items[index];
            }
            set
            {
                if ((uint)index >= (uint)_size) ThrowHelper.ArgumentOutOfRange();
                _items[index] = value;
                _version++;
            }
        }

        public void Add(T item)
        {
            if (_size == _items.Length) Grow(_size + 1);
            _items[_size++] = item;
            _version++;
        }

        public void AddRange(IEnumerable<T> collection)
        {
            IEnumerator<T> e = collection.GetEnumerator();
            try
            {
                while (e.MoveNext()) Add(e.Current);
            }
            finally
            {
                e.Dispose();
            }
        }

        public void Insert(int index, T item)
        {
            if ((uint)index > (uint)_size) ThrowHelper.ArgumentOutOfRange();
            if (_size == _items.Length) Grow(_size + 1);
            for (int i = _size; i > index; i--) _items[i] = _items[i - 1];
            _items[index] = item;
            _size++;
            _version++;
        }

        public bool Remove(T item)
        {
            int index = IndexOf(item);
            if (index < 0) return false;
            RemoveAt(index);
            return true;
        }

        public void RemoveAt(int index)
        {
            if ((uint)index >= (uint)_size) ThrowHelper.ArgumentOutOfRange();
            _size--;
            for (int i = index; i < _size; i++) _items[i] = _items[i + 1];
            _items[_size] = default(T);
            _version++;
        }

        public void RemoveRange(int index, int count)
        {
            if (index < 0 || count < 0 || _size - index < count) ThrowHelper.ArgumentOutOfRange();
            if (count == 0) return;
            _size -= count;
            for (int i = index; i < _size; i++) _items[i] = _items[i + count];
            for (int i = _size; i < _size + count; i++) _items[i] = default(T);
            _version++;
        }

        public int RemoveAll(Predicate<T> match)
        {
            int free = 0;
            while (free < _size && !match(_items[free])) free++;
            if (free >= _size) return 0;
            int current = free + 1;
            while (current < _size)
            {
                while (current < _size && match(_items[current])) current++;
                if (current < _size) _items[free++] = _items[current++];
            }
            for (int i = free; i < _size; i++) _items[i] = default(T);
            int result = _size - free;
            _size = free;
            _version++;
            return result;
        }

        public void Clear()
        {
            for (int i = 0; i < _size; i++) _items[i] = default(T);
            _size = 0;
            _version++;
        }

        public bool Contains(T item) { return IndexOf(item) >= 0; }

        public int IndexOf(T item)
        {
            EqualityComparer<T> c = EqualityComparer<T>.Default;
            for (int i = 0; i < _size; i++)
                if (c.Equals(_items[i], item)) return i;
            return -1;
        }

        public T Find(Predicate<T> match)
        {
            for (int i = 0; i < _size; i++)
                if (match(_items[i])) return _items[i];
            return default(T);
        }

        public int FindIndex(Predicate<T> match)
        {
            for (int i = 0; i < _size; i++)
                if (match(_items[i])) return i;
            return -1;
        }

        public bool Exists(Predicate<T> match) { return FindIndex(match) >= 0; }

        public void ForEach(Action<T> action)
        {
            int version = _version;
            for (int i = 0; i < _size; i++)
            {
                if (version != _version) break;
                action(_items[i]);
            }
            if (version != _version) ThrowHelper.CollectionModified();
        }

        public void Reverse()
        {
            int i = 0, j = _size - 1;
            while (i < j)
            {
                T t = _items[i]; _items[i] = _items[j]; _items[j] = t;
                i++; j--;
            }
            _version++;
        }

        public void Sort() { Sort(Comparer<T>.Default); }

        public void Sort(IComparer<T> comparer)
        {
            Sort(0, _size, comparer);
        }

        public void Sort(int index, int count, IComparer<T> comparer)
        {
            if (index < 0 || count < 0 || _size - index < count) ThrowHelper.ArgumentOutOfRange();
            if (count > 1) System.Runtime.CompilerServices.ArraySortHelper<T>.Sort(_items, index, count, comparer);
            _version++;
        }

        public void Sort(Comparison<T> comparison)
        {
            if (comparison == null) ThrowHelper.ArgumentNull();
            if (_size > 1) System.Runtime.CompilerServices.ArraySortHelper<T>.IntrospectiveSort(_items, 0, _size, comparison);
            _version++;
        }

        public T[] ToArray()
        {
            T[] array = new T[_size];
            for (int i = 0; i < _size; i++) array[i] = _items[i];
            return array;
        }

        public void CopyTo(T[] array) { CopyTo(array, 0); }

        public void CopyTo(T[] array, int arrayIndex)
        {
            if (arrayIndex < 0 || array.Length - arrayIndex < _size) ThrowHelper.Argument();
            for (int i = 0; i < _size; i++) array[arrayIndex + i] = _items[i];
        }

        public Enumerator GetEnumerator() { return new Enumerator(this); }
        IEnumerator<T> IEnumerable<T>.GetEnumerator() { return new Enumerator(this); }
        IEnumerator IEnumerable.GetEnumerator() { return new Enumerator(this); }

        private void Grow(int min)
        {
            int newCapacity = _items.Length == 0 ? DefaultCapacity : _items.Length * 2;
            if (newCapacity < min) newCapacity = min;
            Capacity = newCapacity;
        }

        public struct Enumerator : IEnumerator<T>
        {
            private readonly List<T> _list;
            private int _index;
            private readonly int _version;
            private T _current;

            internal Enumerator(List<T> list)
            {
                _list = list;
                _index = 0;
                _version = list._version;
                _current = default(T);
            }

            public T Current { get { return _current; } }

            object IEnumerator.Current { get { return _current; } }

            public bool MoveNext()
            {
                if (_version != _list._version) ThrowHelper.CollectionModified();
                if (_index < _list._size)
                {
                    _current = _list._items[_index];
                    _index++;
                    return true;
                }
                _current = default(T);
                _index = _list._size + 1;
                return false;
            }

            public void Reset()
            {
                if (_version != _list._version) ThrowHelper.CollectionModified();
                _index = 0;
                _current = default(T);
            }

            public void Dispose() { }
        }
    }
}
