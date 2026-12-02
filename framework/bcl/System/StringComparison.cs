// System.StringComparison (.NET values), for the String overloads the runtime implements in C
// (MgrtString.c, IL2C fix 62); mgrtlink points their parameter at this copy so the generated
// code declares the enum.

namespace System
{
    public enum StringComparison
    {
        CurrentCulture = 0,
        CurrentCultureIgnoreCase = 1,
        InvariantCulture = 2,
        InvariantCultureIgnoreCase = 3,
        Ordinal = 4,
        OrdinalIgnoreCase = 5,
    }
}
