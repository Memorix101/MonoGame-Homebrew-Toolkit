////////////////////////////////////////////////////////////////////////////
//
// IL2C - A translator for ECMA-335 CIL/MSIL to C language.
// Copyright (c) Kouji Matsui (@kozy_kekyo, @kekyo@mastodon.cloud)
//
// Licensed under Apache-v2: https://opensource.org/licenses/Apache-2.0
//
////////////////////////////////////////////////////////////////////////////

#ifndef System_String_H__
#define System_String_H__

#pragma once

#include <il2c.h>

#ifdef __cplusplus
extern "C" {
#endif

/////////////////////////////////////////////////////////////
// System.String

typedef struct System_String System_String;

typedef System_Object_VTABLE_DECL__ System_String_VTABLE_DECL__;

struct System_String
{
    System_String_VTABLE_DECL__* vptr0__;
    const wchar_t* string_body__;
};

extern System_String_VTABLE_DECL__ System_String_VTABLE__;

IL2C_DECLARE_RUNTIME_TYPE(System_String);

extern System_String** System_String_Empty_REF__;

typedef struct System_IFormatProvider System_IFormatProvider;

extern /* virtual */ System_String* System_String_ToString(System_String* this__);
extern bool System_String_Equals__System_String(System_String* this__, System_String* obj);
extern /* virtual */ bool System_String_Equals__System_Object(System_String* this__, System_Object* obj);
extern /* virtual */ int32_t System_String_GetHashCode(System_String* this__);
extern /* static */ System_String* System_String_Concat__System_String_System_String(System_String* str0, System_String* str1);
extern /* static */ System_String* System_String_Concat__System_Object_System_Object(System_Object* arg0, System_Object* arg1);
extern /* static */ System_String* System_String_Concat__System_String_System_String_System_String(System_String* str0, System_String* str1, System_String* str2);
// MonoGame Homebrew Toolkit additions (null counts as "", as in .NET):
extern /* static */ System_String* System_String_Concat__System_String_System_String_System_String_System_String(System_String* str0, System_String* str1, System_String* str2, System_String* str3);
extern /* static */ System_String* System_String_Concat__System_Array__System_String(il2c_arraytype(System_String)* values);
extern System_String* System_String_Substring__System_Int32(System_String* this__, int32_t startIndex);
extern System_String* System_String_Substring__System_Int32_System_Int32(System_String* this__, int32_t startIndex, int32_t length);
extern wchar_t System_String_get_Chars__System_Int32(System_String* this__, int32_t index);
extern int32_t System_String_get_Length(System_String* this__);
extern /* static */ bool System_String_IsNullOrWhiteSpace__System_String(System_String* value);
// MonoGame Homebrew Toolkit addition:
extern /* static */ bool System_String_IsNullOrEmpty__System_String(System_String* value);
extern /* static */ System_String* System_String_Format__System_String_System_Object(System_String* format, System_Object* arg0);
extern /* static */ System_String* System_String_Format__System_String_System_Object_System_Object(System_String* format, System_Object* arg0, System_Object* arg1);
extern /* static */ System_String* System_String_Format__System_String_System_Object_System_Object_System_Object(System_String* format, System_Object* arg0, System_Object* arg1, System_Object* arg2);
extern System_String* System_String_Format__System_String_System_Array__System_Object(System_String* format, /* params */ il2c_arraytype(System_Object)* args);
    
// MonoGame Homebrew Toolkit: members the IL2C runtime lacks (src/System/MgrtString.c).
extern int32_t System_String_IndexOf__System_Char(System_String* this__, wchar_t value);
extern int32_t System_String_IndexOf__System_Char_System_Int32(System_String* this__, wchar_t value, int32_t startIndex);
extern int32_t System_String_IndexOf__System_String(System_String* this__, System_String* value);
extern int32_t System_String_IndexOf__System_String_System_Int32(System_String* this__, System_String* value, int32_t startIndex);
extern int32_t System_String_LastIndexOf__System_Char(System_String* this__, wchar_t value);
extern int32_t System_String_LastIndexOf__System_String(System_String* this__, System_String* value);
extern bool System_String_Contains__System_String(System_String* this__, System_String* value);
extern bool System_String_Contains__System_Char(System_String* this__, wchar_t value);
extern bool System_String_StartsWith__System_String(System_String* this__, System_String* value);
extern bool System_String_StartsWith__System_Char(System_String* this__, wchar_t value);
extern bool System_String_EndsWith__System_String(System_String* this__, System_String* value);
extern bool System_String_EndsWith__System_Char(System_String* this__, wchar_t value);
extern System_String* System_String_Replace__System_Char_System_Char(System_String* this__, wchar_t oldChar, wchar_t newChar);
extern System_String* System_String_Replace__System_String_System_String(System_String* this__, System_String* oldValue, System_String* newValue);
extern System_String* System_String_ToLower(System_String* this__);
extern System_String* System_String_ToUpper(System_String* this__);
extern System_String* System_String_ToLowerInvariant(System_String* this__);
extern System_String* System_String_ToUpperInvariant(System_String* this__);
extern System_String* System_String_Trim(System_String* this__);
extern System_String* System_String_TrimStart(System_String* this__);
extern System_String* System_String_TrimEnd(System_String* this__);
extern System_String* System_String_Trim__System_Char(System_String* this__, wchar_t trimChar);
// mgrt fix 63: these were defined in MgrtString.c without a declaration (the PC build's -w
// hid it; their results were truncated to int)
extern System_String* System_String_Trim__System_Array__System_Char(System_String* this__, il2c_arraytype(System_Char)* trimChars);
extern System_String* System_String_TrimStart__System_Array__System_Char(System_String* this__, il2c_arraytype(System_Char)* trimChars);
extern System_String* System_String_TrimEnd__System_Array__System_Char(System_String* this__, il2c_arraytype(System_Char)* trimChars);
extern System_String* System_String_Join__System_String_System_Array__System_String(System_String* separator, il2c_arraytype(System_String)* value);
extern System_String* System_String_TrimStart__System_Char(System_String* this__, wchar_t trimChar);
extern System_String* System_String_TrimEnd__System_Char(System_String* this__, wchar_t trimChar);
extern System_String* System_String_PadLeft__System_Int32(System_String* this__, int32_t totalWidth);
extern System_String* System_String_PadLeft__System_Int32_System_Char(System_String* this__, int32_t totalWidth, wchar_t c);
extern System_String* System_String_PadRight__System_Int32(System_String* this__, int32_t totalWidth);
extern System_String* System_String_PadRight__System_Int32_System_Char(System_String* this__, int32_t totalWidth, wchar_t c);
extern il2c_arraytype(System_String)* System_String_Split__System_Char_System_StringSplitOptions(System_String* this__, wchar_t separator, int32_t options);
extern il2c_arraytype(System_String)* System_String_Split__System_String_System_StringSplitOptions(System_String* this__, System_String* separator, int32_t options);
extern /* static */ int32_t System_String_Compare__System_String_System_String(System_String* strA, System_String* strB);
extern /* static */ int32_t System_String_CompareOrdinal__System_String_System_String(System_String* strA, System_String* strB);
extern int32_t System_String_CompareTo__System_String(System_String* this__, System_String* strB);
// MonoGame Homebrew Toolkit: the constructors return the new string (src/System/MgrtString.c).
extern System_String* System_String__ctor__System_Array__System_Char_System_Int32_System_Int32(il2c_arraytype(System_Char)* value, int32_t startIndex, int32_t length);
extern System_String* System_String__ctor__System_Array__System_Char(il2c_arraytype(System_Char)* value);
extern System_String* System_String__ctor__System_Char_System_Int32(wchar_t c, int32_t count);
extern /* static */ bool System_String_op_Equality__System_String_System_String(System_String* lhs, System_String* rhs);
extern /* static */ bool System_String_op_Inequality__System_String_System_String(System_String* lhs, System_String* rhs);

/////////////////////////////////////////////////
// String special functions

#if defined(IL2C_USE_LINE_INFORMATION)
extern System_String* il2c_new_string__(const wchar_t* pString, const char* pFile, int line);
extern System_String* il2c_new_string_with_length__(const wchar_t* pString, uint32_t length, const char* pFile, int line);
extern System_String* il2c_new_string_from_utf8__(const char* pUtf8String, const char* pFile, int line);
#define il2c_new_string(pString) il2c_new_string__(pString, __FILE__, __LINE__)
#define il2c_new_string_with_length(pString, length) il2c_new_string_with_length__(pString, length, __FILE__, __LINE__)
#define il2c_new_string_from_utf8(pUtf8String) il2c_new_string_from_utf8__(pUtf8String, __FILE__, __LINE__)
#else
extern System_String* il2c_new_string__(const wchar_t* pString);
extern System_String* il2c_new_string_with_length__(const wchar_t* pString, uint32_t length);
extern System_String* il2c_new_string_from_utf8__(const char* pUtf8String);
#define il2c_new_string(pString) il2c_new_string__(pString)
#define il2c_new_string_with_length(pString, length) il2c_new_string_with_length__(pString, length)
#define il2c_new_string_from_utf8(pUtf8String) il2c_new_string_from_utf8__(pUtf8String)
#endif

extern const wchar_t* il2c_c_str(System_String* str);

extern int32_t il2c_get_utf8_length(const char* pUtf8String, bool detectInvalidChars);
extern wchar_t* il2c_utf16_from_utf8_and_get_last(wchar_t* pDest, const char* pUtf8String);

#define IL2C_STRING_FORMAT_SUCCEEDED (0)
#define IL2C_STRING_FORMAT_INVALID (-1)
#define IL2C_STRING_FORMAT_ARGUMENT_ABSOLUTE_LIMIT (-2)

typedef int8_t (*IL2C_FORMAT_TOKEN_WRITER)(
    const wchar_t* pTokenFrom, uint32_t tokenLength, void* pState);
typedef int8_t(*IL2C_FORMAT_ARGUMENT_WRITER)(
    uint16_t argumentIndex, const wchar_t* pFormatFrom, uint32_t formatLength, void* pState);
extern int8_t il2c_format_string__(
    const wchar_t* pFormat,
    IL2C_FORMAT_TOKEN_WRITER pWriter, IL2C_FORMAT_ARGUMENT_WRITER pArgumentWriter,
    void* pState);

/////////////////////////////////////////////////
// Literal string generator macro.

typedef const struct
{
    // IL2C_REF_HEADER
    void* pNext;                  // Const string will not collect by GC, so this link is always NULL.
    IL2C_RUNTIME_TYPE type;       // Const string always fixed runtime type pointer from "System_String_RUNTIME_TYPE__."
    interlock_t characteristic;   // Const string always marked (IL2C_CHARACTERISTIC_CONST | IL2C_CHARACTERISTIC_INITIALIZED)

    // Instance's vptr
    System_String_VTABLE_DECL__* vptr0__;   // Const string always fixed VTable pointer from "System_String_VTABLE__."

    wchar_t* string_body__;
} IL2C_CONST_STRING_DECL;

#define IL2C_CONST_STRING(name, string_body) \
    static IL2C_CONST_STRING_DECL name##_CONST_STRING__ = { \
        NULL, il2c_typeof(System_String), /* IL2C_CHARACTERISTIC_CONST | IL2C_CHARACTERISTIC_INITIALIZED */ (interlock_t)0xc0000000UL, &System_String_VTABLE__, string_body }; \
    System_String* const name = ((System_String*)&(name##_CONST_STRING__.vptr0__))

// C4197: "top-level volatile in cast is ignored" is caused by IL2C_CONST_STRING()
#if defined(_MSC_VER)
#pragma warning(disable:4197)
#endif

#ifdef __cplusplus
}
#endif


// MonoGame Homebrew Toolkit (fix 62): StringComparison overloads (the enum as int32_t)
extern int32_t System_String_Compare__System_String_System_String_System_StringComparison(System_String* strA, System_String* strB, int32_t comparison);
extern int32_t System_String_Compare__System_String_System_String_System_Boolean(System_String* strA, System_String* strB, bool ignoreCase);
extern bool System_String_Equals__System_String_System_String_System_StringComparison(System_String* a, System_String* b, int32_t comparison);
extern bool System_String_Equals__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison);
extern int32_t System_String_IndexOf__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison);
extern int32_t System_String_IndexOf__System_String_System_Int32_System_StringComparison(System_String* this__, System_String* value, int32_t startIndex, int32_t comparison);
extern int32_t System_String_LastIndexOf__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison);
extern bool System_String_Contains__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison);
extern bool System_String_StartsWith__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison);
extern bool System_String_EndsWith__System_String_System_StringComparison(System_String* this__, System_String* value, int32_t comparison);

#endif
