// System.Collections.Generic.Queue<T> and Stack<T> for the MonoGame Homebrew Toolkit, as .NET:
// Queue is a circular buffer that grows to max(2 x capacity, capacity + 4); Stack starts with
// 4 slots and doubles, and enumerates from the top. Both throw InvalidOperationException when
// empty and when modified during enumeration.

namespace System.Collections.Generic
{
    public class Queue<T> : IEnumerable<T>, IReadOnlyCollection<T>
    {
        private T[] _array;
        private int _head;
        private int _tail;
        private int _size;
        private int _version;

        public Queue() { _array = new T[0]; }

        public Queue(int capacity)
        {
            if (capacity < 0) ThrowHelper.ArgumentOutOfRange();
            _array = new T[capacity];
        }

        public Queue(IEnumerable<T> collection) : this()
        {
            if (collection == null) ThrowHelper.ArgumentNull();
            foreach (T item in collection) Enqueue(item);
        }

        public int Count { get { return _size; } }

        public void Clear()
        {
            for (int i = 0; i < _array.Length; i++) _array[i] = default(T);
            _head = _tail = _size = 0;
            _version++;
        }

        public void Enqueue(T item)
        {
            if (_size == _array.Length)
            {
                int capacity = _array.Length * 2;
                if (capacity < _array.Length + 4) capacity = _array.Length + 4;
                SetCapacity(capacity);
            }
            _array[_tail] = item;
            _tail = (_tail + 1) % _array.Length;
            _size++;
            _version++;
        }

        public T Dequeue()
        {
            if (_size == 0) throw new InvalidOperationException("Queue empty.");
            T item = _array[_head];
            _array[_head] = default(T);
            _head = (_head + 1) % _array.Length;
            _size--;
            _version++;
            return item;
        }

        public bool TryDequeue(out T result)
        {
            if (_size == 0)
            {
                result = default(T);
                return false;
            }
            result = Dequeue();
            return true;
        }

        public T Peek()
        {
            if (_size == 0) throw new InvalidOperationException("Queue empty.");
            return _array[_head];
        }

        public bool TryPeek(out T result)
        {
            if (_size == 0)
            {
                result = default(T);
                return false;
            }
            result = _array[_head];
            return true;
        }

        public bool Contains(T item)
        {
            var comparer = EqualityComparer<T>.Default;
            for (int i = 0; i < _size; i++)
                if (comparer.Equals(_array[(_head + i) % _array.Length], item)) return true;
            return false;
        }

        public T[] ToArray()
        {
            T[] result = new T[_size];
            for (int i = 0; i < _size; i++) result[i] = _array[(_head + i) % _array.Length];
            return result;
        }

        public void TrimExcess()
        {
            if (_size < (int)(_array.Length * 0.9)) SetCapacity(_size);
        }

        private void SetCapacity(int capacity)
        {
            T[] array = new T[capacity];
            for (int i = 0; i < _size; i++) array[i] = _array[(_head + i) % _array.Length];
            _array = array;
            _head = 0;
            _tail = _size == capacity ? 0 : _size;
            _version++;
        }

        internal T GetElement(int i) { return _array[(_head + i) % _array.Length]; }

        public Enumerator GetEnumerator() { return new Enumerator(this); }
        IEnumerator<T> IEnumerable<T>.GetEnumerator() { return new Enumerator(this); }
        IEnumerator IEnumerable.GetEnumerator() { return new Enumerator(this); }

        public struct Enumerator : IEnumerator<T>
        {
            private readonly Queue<T> _q;
            private readonly int _version;
            private int _index;   // -1 before the start, -2 after the end
            private T _current;

            internal Enumerator(Queue<T> q)
            {
                _q = q;
                _version = q._version;
                _index = -1;
                _current = default(T);
            }

            public T Current { get { return _current; } }
            object IEnumerator.Current { get { return _current; } }

            public bool MoveNext()
            {
                if (_version != _q._version) ThrowHelper.CollectionModified();
                if (_index == -2) return false;
                _index++;
                if (_index == _q._size)
                {
                    _index = -2;
                    _current = default(T);
                    return false;
                }
                _current = _q.GetElement(_index);
                return true;
            }

            public void Reset()
            {
                if (_version != _q._version) ThrowHelper.CollectionModified();
                _index = -1;
                _current = default(T);
            }

            public void Dispose() { _index = -2; _current = default(T); }
        }
    }

    public class Stack<T> : IEnumerable<T>, IReadOnlyCollection<T>
    {
        private T[] _array;
        private int _size;
        private int _version;

        public Stack() { _array = new T[0]; }

        public Stack(int capacity)
        {
            if (capacity < 0) ThrowHelper.ArgumentOutOfRange();
            _array = new T[capacity];
        }

        public Stack(IEnumerable<T> collection) : this()
        {
            if (collection == null) ThrowHelper.ArgumentNull();
            foreach (T item in collection) Push(item);
        }

        public int Count { get { return _size; } }

        public void Clear()
        {
            for (int i = 0; i < _size; i++) _array[i] = default(T);
            _size = 0;
            _version++;
        }

        public bool Contains(T item)
        {
            var comparer = EqualityComparer<T>.Default;
            for (int i = 0; i < _size; i++)
                if (comparer.Equals(_array[i], item)) return true;
            return false;
        }

        public void Push(T item)
        {
            if (_size == _array.Length)
            {
                T[] bigger = new T[_array.Length == 0 ? 4 : 2 * _array.Length];
                for (int i = 0; i < _size; i++) bigger[i] = _array[i];
                _array = bigger;
            }
            _array[_size++] = item;
            _version++;
        }

        public T Pop()
        {
            if (_size == 0) throw new InvalidOperationException("Stack empty.");
            _version++;
            T item = _array[--_size];
            _array[_size] = default(T);
            return item;
        }

        public bool TryPop(out T result)
        {
            if (_size == 0)
            {
                result = default(T);
                return false;
            }
            result = Pop();
            return true;
        }

        public T Peek()
        {
            if (_size == 0) throw new InvalidOperationException("Stack empty.");
            return _array[_size - 1];
        }

        public bool TryPeek(out T result)
        {
            if (_size == 0)
            {
                result = default(T);
                return false;
            }
            result = _array[_size - 1];
            return true;
        }

        public T[] ToArray()
        {
            T[] result = new T[_size];
            for (int i = 0; i < _size; i++) result[i] = _array[_size - 1 - i];
            return result;
        }

        public void TrimExcess()
        {
            if (_size < (int)(_array.Length * 0.9))
            {
                T[] array = new T[_size];
                for (int i = 0; i < _size; i++) array[i] = _array[i];
                _array = array;
                _version++;
            }
        }

        internal T GetElement(int i) { return _array[i]; }

        public Enumerator GetEnumerator() { return new Enumerator(this); }
        IEnumerator<T> IEnumerable<T>.GetEnumerator() { return new Enumerator(this); }
        IEnumerator IEnumerable.GetEnumerator() { return new Enumerator(this); }

        public struct Enumerator : IEnumerator<T>
        {
            private readonly Stack<T> _stack;
            private readonly int _version;
            private int _index;   // -2 before the start, -1 after the end
            private T _current;

            internal Enumerator(Stack<T> stack)
            {
                _stack = stack;
                _version = stack._version;
                _index = -2;
                _current = default(T);
            }

            public T Current { get { return _current; } }
            object IEnumerator.Current { get { return _current; } }

            public bool MoveNext()
            {
                if (_version != _stack._version) ThrowHelper.CollectionModified();
                if (_index == -2)
                {
                    _index = _stack._size - 1;
                }
                else if (_index == -1)
                {
                    return false;
                }
                else
                {
                    _index--;
                }
                if (_index >= 0)
                {
                    _current = _stack.GetElement(_index);
                    return true;
                }
                _index = -1;
                _current = default(T);
                return false;
            }

            public void Reset()
            {
                if (_version != _stack._version) ThrowHelper.CollectionModified();
                _index = -2;
                _current = default(T);
            }

            public void Dispose() { _index = -1; }
        }
    }
}
