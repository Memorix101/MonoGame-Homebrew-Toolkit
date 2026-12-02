// System.Collections.ObjectModel.Collection<T>: a list with protected virtual hooks
// (InsertItem, RemoveItem, SetItem, ClearItems), as in .NET. MonoGame's
// GameComponentCollection derives from it.

using System.Collections.Generic;

namespace System.Collections.ObjectModel
{
    public class Collection<T> : IList<T>, IReadOnlyList<T>
    {
        private readonly IList<T> items;

        public Collection() { items = new List<T>(); }

        public Collection(IList<T> list)
        {
            if (list == null) ThrowHelper.ArgumentNull();
            items = list;
        }

        public int Count { get { return items.Count; } }
        protected IList<T> Items { get { return items; } }
        bool ICollection<T>.IsReadOnly { get { return items.IsReadOnly; } }

        public T this[int index]
        {
            get { return items[index]; }
            set
            {
                if ((uint)index >= (uint)items.Count) ThrowHelper.ArgumentOutOfRange();
                SetItem(index, value);
            }
        }

        public void Add(T item) { InsertItem(items.Count, item); }
        public void Clear() { ClearItems(); }
        public bool Contains(T item) { return items.Contains(item); }
        public void CopyTo(T[] array, int index) { items.CopyTo(array, index); }
        public IEnumerator<T> GetEnumerator() { return items.GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return items.GetEnumerator(); }
        public int IndexOf(T item) { return items.IndexOf(item); }

        public void Insert(int index, T item)
        {
            if ((uint)index > (uint)items.Count) ThrowHelper.ArgumentOutOfRange();
            InsertItem(index, item);
        }

        public bool Remove(T item)
        {
            int index = items.IndexOf(item);
            if (index < 0) return false;
            RemoveItem(index);
            return true;
        }

        public void RemoveAt(int index)
        {
            if ((uint)index >= (uint)items.Count) ThrowHelper.ArgumentOutOfRange();
            RemoveItem(index);
        }

        protected virtual void ClearItems() { items.Clear(); }
        protected virtual void InsertItem(int index, T item) { items.Insert(index, item); }
        protected virtual void RemoveItem(int index) { items.RemoveAt(index); }
        protected virtual void SetItem(int index, T item) { items[index] = item; }
    }
}
