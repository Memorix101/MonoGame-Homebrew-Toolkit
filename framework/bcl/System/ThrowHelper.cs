// Central place for the exceptions the mini BCL throws (same types as .NET).

namespace System
{
    internal static class ThrowHelper
    {
        public static void ArgumentOutOfRange() { throw new ArgumentOutOfRangeException(); }

        public static void ArgumentNull() { throw new ArgumentNullException(); }

        public static void Argument() { throw new ArgumentException(); }

        public static void DuplicateKey() { throw new ArgumentException("An item with the same key has already been added."); }

        public static void KeyNotFound() { throw new System.Collections.Generic.KeyNotFoundException(); }

        public static void InvalidOperation() { throw new InvalidOperationException(); }

        public static void NotSupported() { throw new NotSupportedException("Collection is read-only."); }

        public static void CollectionModified() { throw new InvalidOperationException("Collection was modified; enumeration operation may not execute."); }
    }
}
