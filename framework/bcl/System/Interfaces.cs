// Generic interfaces of System.

namespace System
{
    public interface IComparable<in T>
    {
        int CompareTo(T other);
    }

    public interface IEquatable<T>
    {
        bool Equals(T other);
    }
}

namespace System
{
    public interface IServiceProvider
    {
        object GetService(Type serviceType);
    }
}
