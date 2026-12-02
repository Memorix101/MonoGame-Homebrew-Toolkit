////////////////////////////////////////////////////////////////////////////
//
// IL2C - A translator for ECMA-335 CIL/MSIL to C language.
// Copyright (c) Kouji Matsui (@kozy_kekyo, @kekyo@mastodon.cloud)
//
// Licensed under Apache-v2: https://opensource.org/licenses/Apache-2.0
//
////////////////////////////////////////////////////////////////////////////

#ifndef System_Single_H__
#define System_Single_H__

#pragma once

#include <il2c.h>

#ifdef __cplusplus
extern "C" {
#endif

/////////////////////////////////////////////////////////////
// System.Single

typedef float System_Single;

typedef System_ValueType_VTABLE_DECL__ System_Single_VTABLE_DECL__;

extern System_Single_VTABLE_DECL__ System_Single_VTABLE__;

IL2C_DECLARE_RUNTIME_TYPE(System_Single);

extern /* virtual */ System_String* System_Single_ToString(float* this__);
extern System_String* System_Single_ToString__System_String(float* this__, System_String* format);
extern System_String* System_Single_ToString__System_IFormatProvider(float* this__, System_IFormatProvider* provider);
extern System_String* System_Single_ToString__System_String_System_IFormatProvider(float* this__, System_String* format, System_IFormatProvider* provider);
extern /* static */ float System_Single_Parse__System_String_System_IFormatProvider(System_String* s, System_IFormatProvider* provider);
extern System_String* il2c_mgrt_single_to_string(float value);
extern /* virtual */ int32_t System_Single_GetHashCode(float* this__);
extern bool System_Single_Equals__System_Single(float* this__, float obj);
extern /* virtual */ bool System_Single_Equals__System_Object(float* this__, System_Object* obj);
extern /* static */ bool System_Single_TryParse__System_String_System_Single_REF(System_String* s, float* result);
// MonoGame Homebrew Toolkit (src/System/MgrtNumbers.c)
extern /* static */ bool System_Single_IsNaN__System_Single(float f);
extern /* static */ bool System_Single_IsInfinity__System_Single(float f);
extern /* static */ bool System_Single_IsPositiveInfinity__System_Single(float f);
extern /* static */ bool System_Single_IsNegativeInfinity__System_Single(float f);
extern /* static */ bool System_Single_IsFinite__System_Single(float f);
extern /* static */ float System_Single_Parse__System_String(System_String* s);

#ifdef __cplusplus
}
#endif

#endif
