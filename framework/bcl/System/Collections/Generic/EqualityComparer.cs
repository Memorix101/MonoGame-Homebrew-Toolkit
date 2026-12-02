// EqualityComparer<T>.Default and Comparer<T>.Default.
//
// .NET picks a specialized comparer through reflection. Here both delegate to
// RuntimeIntrinsics, whose body mgrtlink generates for primitives and enums (no boxing).
// TODO: structs still box in Equals(object); add an IEquatable<T> path in mgrtlink.

namespace System.Collections.Generic
{
    public class EqualityComparer<T> : IEqualityComparer<T>
    {
        private static readonly EqualityComparer<T> s_default = new EqualityComparer<T>();
        public static EqualityComparer<T> Default { get { return s_default; } }

        public virtual bool Equals(T x, T y) { return System.Runtime.CompilerServices.RuntimeIntrinsics.Equals(x, y); }

        public virtual int GetHashCode(T obj) { return System.Runtime.CompilerServices.RuntimeIntrinsics.GetHashCode(obj); }
    }

    public class Comparer<T> : IComparer<T>
    {
        private static readonly Comparer<T> s_default = new Comparer<T>();
        public static Comparer<T> Default { get { return s_default; } }

        public virtual int Compare(T x, T y) { return System.Runtime.CompilerServices.RuntimeIntrinsics.Compare(x, y); }
    }
}
