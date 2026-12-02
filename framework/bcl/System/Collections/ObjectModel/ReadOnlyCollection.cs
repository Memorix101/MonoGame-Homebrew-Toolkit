// System.Collections.ObjectModel.ReadOnlyCollection<T>: a read-only view of a list.

using System.Collections.Generic;

namespace System.Collections.ObjectModel
{
    public class ReadOnlyCollection<T> : IList<T>, IReadOnlyList<T>
    {
        private readonly IList<T> list;

        public ReadOnlyCollection(IList<T> list)
        {
            if (list == null) ThrowHelper.ArgumentNull();
            this.list = list;
        }

        public int Count { get { return list.Count; } }
        public T this[int index] { get { return list[index]; } }
        T IList<T>.this[int index] { get { return list[index]; } set { ThrowHelper.NotSupported(); } }
        bool ICollection<T>.IsReadOnly { get { return true; } }
        protected IList<T> Items { get { return list; } }

        public bool Contains(T value) { return list.Contains(value); }
        public void CopyTo(T[] array, int index) { list.CopyTo(array, index); }
        public IEnumerator<T> GetEnumerator() { return list.GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return list.GetEnumerator(); }
        public int IndexOf(T value) { return list.IndexOf(value); }

        void ICollection<T>.Add(T value) { ThrowHelper.NotSupported(); }
        void ICollection<T>.Clear() { ThrowHelper.NotSupported(); }
        void IList<T>.Insert(int index, T value) { ThrowHelper.NotSupported(); }
        bool ICollection<T>.Remove(T value) { ThrowHelper.NotSupported(); return false; }
        void IList<T>.RemoveAt(int index) { ThrowHelper.NotSupported(); }
    }
}
