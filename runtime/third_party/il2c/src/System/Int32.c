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
// System.Int32

System_String* System_Int32_ToString(int32_t* this__)
{
    il2c_assert(this__ != NULL);

    wchar_t buffer[14];
    
    il2c_i32tow(*this__, buffer, 10);
    return il2c_new_string(buffer);
}

int32_t System_Int32_GetHashCode(int32_t* this__)
{
    il2c_assert(this__ != NULL);

    return *this__;
}

bool System_Int32_Equals__System_Int32(int32_t* this__, int32_t obj)
{
    il2c_assert(this__ != NULL);

    return *this__ == obj;
}

bool System_Int32_Equals__System_Object(int32_t* this__, System_Object* obj)
{
    il2c_assert(this__ != NULL);

    if (obj == NULL)
    {
        return false;
    }

    int32_t rhs = *il2c_unbox(obj, System_Int32);
    return *this__ == rhs;
}

// mgrt fix 58: .NET's parsing rules (MgrtNumbers.c mgrt_parse_int64).
extern bool mgrt_parse_int64(System_String* s, int64_t* result);
bool System_Int32_TryParse__System_String_System_Int32_REF(System_String* s, int32_t* result)
{
    int64_t value;
    il2c_assert(result != NULL);
    if (!mgrt_parse_int64(s, &value) || value < INT32_MIN || value > INT32_MAX) { *result = 0; return false; }
    *result = (int32_t)value;
    return true;
}

/////////////////////////////////////////////////
// VTable and runtime type info declarations

IL2C_DECLARE_TRAMPOLINE_VFUNC_FOR_VALUE_TYPE(System_Int32);
IL2C_DECLARE_TRAMPOLINE_VTABLE_FOR_VALUE_TYPE(System_Int32);

IL2C_RUNTIME_TYPE_BEGIN(
    System_Int32,
    "System.Int32",
    IL2C_TYPE_INTEGER,
    sizeof(System_Int32),
    System_ValueType,
    0, 0)
IL2C_RUNTIME_TYPE_END();
