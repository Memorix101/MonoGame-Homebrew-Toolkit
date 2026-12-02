////////////////////////////////////////////////////////////////////////////
//
// IL2C - A translator for ECMA-335 CIL/MSIL to C language.
// Copyright (c) Kouji Matsui (@kozy_kekyo, @kekyo@mastodon.cloud)
//
// Licensed under Apache-v2: https://opensource.org/licenses/Apache-2.0
//
////////////////////////////////////////////////////////////////////////////

#include "il2c_private.h"

/////////////////////////////////////////////////////////////
// System.Double

// mgrt fix 55: .NET 8 shortest round-trip formatting (MgrtFloat.c)
System_String* System_Double_ToString(double* this__)
{
    il2c_assert(this__ != NULL);
    return il2c_mgrt_double_to_string(*this__);
}

int32_t System_Double_GetHashCode(double* this__)
{
    il2c_assert(this__ != NULL);

    il2c_assert(sizeof(double) == sizeof(int64_t));
    return (int32_t)*(int64_t*)this__ ^ (int32_t)(*(int64_t*)this__ >> 32);
}

bool System_Double_Equals__System_Double(double* this__, double obj)
{
    il2c_assert(this__ != NULL);

    return *this__ == obj;
}

bool System_Double_Equals__System_Object(double* this__, System_Object* obj)
{
    il2c_assert(this__ != NULL);

    if (obj == NULL)
    {
        return false;
    }

    double rhs = *il2c_unbox(obj, System_Double);
    return *this__ == rhs;
}

// mgrt fix 58: .NET's parsing rules (MgrtNumbers.c mgrt_parse_double).
extern bool mgrt_parse_double(System_String* s, double* result);
bool System_Double_TryParse__System_String_System_Double_REF(System_String* s, double* result)
{
    il2c_assert(result != NULL);
    if (!mgrt_parse_double(s, result)) { *result = 0.0; return false; }
    return true;
}

/////////////////////////////////////////////////
// VTable and runtime type info declarations

IL2C_DECLARE_TRAMPOLINE_VFUNC_FOR_VALUE_TYPE(System_Double);
IL2C_DECLARE_TRAMPOLINE_VTABLE_FOR_VALUE_TYPE(System_Double);

IL2C_RUNTIME_TYPE_BEGIN(
    System_Double,
    "System.Double",
    IL2C_TYPE_VALUE,
    sizeof(System_Double),
    System_ValueType,
    0, 0)
IL2C_RUNTIME_TYPE_END();
