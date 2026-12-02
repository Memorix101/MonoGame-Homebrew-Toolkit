// Operations whose body mgrtlink generates per type argument.
//
// For primitive types and enums mgrtlink replaces the C# body below by direct IL (clt/cgt/ceq),
// because primitives do not implement our copies of IComparable<T> / IEquatable<T>, and the
// generic path would box on every call. For all other types the C# body is used.

namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class MgrtIntrinsicAttribute : Attribute { }

    internal static class RuntimeIntrinsics
    {
        [MgrtIntrinsic]
        public static int Compare<T>(T x, T y)
        {
            if (x == null) return y == null ? 0 : -1;
            if (y == null) return 1;
            // .NET throws ArgumentException when T has no IComparable<T>; the cast throws InvalidCastException.
            return ((IComparable<T>)x).CompareTo(y);
        }

        [MgrtIntrinsic]
        public static bool Equals<T>(T x, T y)
        {
            if (x == null) return y == null;
            if (y == null) return false;
            return x.Equals(y);
        }

        [MgrtIntrinsic]
        public static int GetHashCode<T>(T obj)
        {
            return obj == null ? 0 : obj.GetHashCode();
        }
    }
}
