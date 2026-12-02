// System.StringSplitOptions (.NET 8 values), for String.Split, which the runtime implements in
// C (runtime/third_party/il2c/src/System/MgrtString.c).

namespace System
{
    [Flags]
    public enum StringSplitOptions
    {
        None = 0,
        RemoveEmptyEntries = 1,
        TrimEntries = 2,
    }
}
