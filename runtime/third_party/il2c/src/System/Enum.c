////////////////////////////////////////////////////////////////////////////
//
// IL2C - A translator for ECMA-335 CIL/MSIL to C language.
// Copyright (c) Kouji Matsui (@kozy_kekyo, @kekyo@mastodon.cloud)
//
// Licensed under Apache-v2: https://opensource.org/licenses/Apache-2.0
//
////////////////////////////////////////////////////////////////////////////

#include "il2c_private.h"
#include <stdio.h>

/////////////////////////////////////////////////////////////
// System.Enum

// MonoGame Homebrew Toolkit (fix 66): the names. The translator writes them after the enum's
// runtime type information (TypeHelperWriter): a count (bit 31: [Flags]), then pairs of value
// and UTF-8 name in declaration order. The boxed value follows the System_ValueType header.

static const uintptr_t* mgrt_enum_table(IL2C_RUNTIME_TYPE type, uintptr_t* pCount, bool* pFlags)
{
    const uintptr_t* words = (const uintptr_t*)type;
    const uintptr_t* table = words + 7 + 2 * type->markTarget + 2 * type->interfaceCount;
    *pCount = table[0] & 0x7fffffffU;
    *pFlags = (table[0] & 0x80000000U) != 0;
    return table + 1;
}

static int64_t mgrt_enum_value(System_Enum* this__, IL2C_RUNTIME_TYPE type)
{
    const uint8_t* p = ((const uint8_t*)this__) + sizeof(System_ValueType);
    bool isUnsigned = (type->flags & IL2C_TYPE_UNSIGNED_INTEGER) == IL2C_TYPE_UNSIGNED_INTEGER;
    switch (type->bodySize)
    {
    case 1: return isUnsigned ? (int64_t)*(const uint8_t*)p : (int64_t)*(const int8_t*)p;
    case 2: return isUnsigned ? (int64_t)*(const uint16_t*)p : (int64_t)*(const int16_t*)p;
    case 4: return isUnsigned ? (int64_t)*(const uint32_t*)p : (int64_t)*(const int32_t*)p;
    default: return *(const int64_t*)p;
    }
}

System_String* System_Enum_ToString(System_Enum* this__)
{
    IL2C_RUNTIME_TYPE type = il2c_get_header__(this__)->type;
    int64_t value = mgrt_enum_value(this__, type);
    bool isUnsigned = (type->flags & IL2C_TYPE_UNSIGNED_INTEGER) == IL2C_TYPE_UNSIGNED_INTEGER;
    uintptr_t count;
    bool flags;
    const uintptr_t* entries = mgrt_enum_table(type, &count, &flags);

    for (uintptr_t i = 0; i < count; i++)
        if ((intptr_t)entries[2 * i] == (intptr_t)value)
            return il2c_new_string_from_utf8((const char*)entries[2 * i + 1]);

    if (flags && value != 0)
    {
        // As .NET: the largest flags first, named in ascending order, "A, B".
        uint64_t rest = (uint64_t)value;
        bool used[64] = { false };
        uintptr_t limit = count < 64 ? count : 64;
        for (;;)
        {
            intptr_t best = -1;
            for (uintptr_t i = 0; i < limit; i++)
            {
                uint64_t e = (uint64_t)(int64_t)(intptr_t)entries[2 * i];
                if (used[i] || e == 0 || (e & rest) != e) continue;
                if (best < 0 || e > (uint64_t)(int64_t)(intptr_t)entries[2 * best]) best = (intptr_t)i;
            }
            if (best < 0) break;
            used[best] = true;
            rest &= ~(uint64_t)(int64_t)(intptr_t)entries[2 * best];
        }
        if (rest == 0)
        {
            char text[512];
            size_t length = 0;
            text[0] = '\0';
            uint64_t last = 0;
            bool first = true;
            for (;;)
            {
                intptr_t next = -1;
                for (uintptr_t i = 0; i < limit; i++)
                {
                    uint64_t e = (uint64_t)(int64_t)(intptr_t)entries[2 * i];
                    if (!used[i] || (!first && e <= last)) continue;
                    if (next < 0 || e < (uint64_t)(int64_t)(intptr_t)entries[2 * next]) next = (intptr_t)i;
                }
                if (next < 0) break;
                last = (uint64_t)(int64_t)(intptr_t)entries[2 * next];
                length += (size_t)snprintf(text + length, length < sizeof(text) ? sizeof(text) - length : 0,
                    first ? "%s" : ", %s", (const char*)entries[2 * next + 1]);
                first = false;
                if (length >= sizeof(text)) break;
            }
            if (length < sizeof(text)) return il2c_new_string_from_utf8(text);
        }
    }

    char number[24];
    if (isUnsigned) snprintf(number, sizeof(number), "%llu", (unsigned long long)(uint64_t)value);
    else snprintf(number, sizeof(number), "%lld", (long long)value);
    return il2c_new_string_from_utf8(number);
}

int32_t System_Enum_GetHashCode(System_Enum* this__)
{
    int64_t value = mgrt_enum_value(this__, il2c_get_header__(this__)->type);
    return (int32_t)value ^ (int32_t)(value >> 32);
}

bool System_Enum_Equals__System_Object(System_Enum* this__, System_Object* obj)
{
    if (obj == NULL) return false;
    IL2C_RUNTIME_TYPE type = il2c_get_header__(this__)->type;
    if (il2c_get_header__(obj)->type != type) return false;
    return mgrt_enum_value(this__, type) == mgrt_enum_value((System_Enum*)obj, type);
}

/////////////////////////////////////////////////
// VTable and runtime type info declarations

System_Enum_VTABLE_DECL__ System_Enum_VTABLE__ = {
    0, // Adjustor offset
    (bool(*)(void*, System_Object*))System_Enum_Equals__System_Object,
    (void(*)(void*))System_Object_Finalize,
    (int32_t(*)(void*))System_Enum_GetHashCode,
    (System_String* (*)(void*))System_Enum_ToString
};

IL2C_RUNTIME_TYPE_ABSTRACT_BEGIN(
    System_Enum,
    "System.Enum",
    sizeof(System_Enum),
    System_ValueType,
    0, 0)
IL2C_RUNTIME_TYPE_END();
