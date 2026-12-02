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
// System.Single

// mgrt fix 55: .NET 8 shortest round-trip formatting (MgrtFloat.c)
System_String* System_Single_ToString(float* this__)
{
    il2c_assert(this__ != NULL);
    return il2c_mgrt_single_to_string(*this__);
}

int32_t System_Single_GetHashCode(float* this__)
{
    il2c_assert(this__ != NULL);

    il2c_assert(sizeof(float) == sizeof(int32_t));
    return *(int32_t*)this__;
}

bool System_Single_Equals__System_Single(float* this__, float obj)
{
    il2c_assert(this__ != NULL);

    return *this__ == obj;
}

bool System_Single_Equals__System_Object(float* this__, System_Object* obj)
{
    il2c_assert(this__ != NULL);

    if (obj == NULL)
    {
        return false;
    }

    float rhs = *il2c_unbox(obj, System_Single);
    return *this__ == rhs;
}

// mgrt fix 58: .NET's parsing rules (MgrtNumbers.c mgrt_parse_double).
extern bool mgrt_parse_double(System_String* s, double* result);
bool System_Single_TryParse__System_String_System_Single_REF(System_String* s, float* result)
{
    double value;
    il2c_assert(result != NULL);
    if (!mgrt_parse_double(s, &value)) { *result = 0.0f; return false; }
    *result = (float)value;   // out of range: +-Infinity, as .NET Core 3.0+
    return true;
}

/////////////////////////////////////////////////
// VTable and runtime type info declarations

IL2C_DECLARE_TRAMPOLINE_VFUNC_FOR_VALUE_TYPE(System_Single);
IL2C_DECLARE_TRAMPOLINE_VTABLE_FOR_VALUE_TYPE(System_Single);

IL2C_RUNTIME_TYPE_BEGIN(
    System_Single,
    "System.Single",
    IL2C_TYPE_VALUE,
    sizeof(System_Single),
    System_ValueType,
    0, 0)
IL2C_RUNTIME_TYPE_END();
