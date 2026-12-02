////////////////////////////////////////////////////////////////////////////
//
// IL2C - A translator for ECMA-335 CIL/MSIL to C language.
// Copyright (c) Kouji Matsui (@kozy_kekyo, @kekyo@mastodon.cloud)
//
// Licensed under Apache-v2: https://opensource.org/licenses/Apache-2.0
//
////////////////////////////////////////////////////////////////////////////

#ifndef System_Double_H__
#define System_Double_H__

#pragma once

#include <il2c.h>

#ifdef __cplusplus
extern "C" {
#endif

/////////////////////////////////////////////////////////////
// System.Double

typedef double System_Double;

typedef System_ValueType_VTABLE_DECL__ System_Double_VTABLE_DECL__;

extern System_Double_VTABLE_DECL__ System_Double_VTABLE__;

IL2C_DECLARE_RUNTIME_TYPE(System_Double);

extern /* virtual */ System_String* System_Double_ToString(double* this__);
extern System_String* System_Double_ToString__System_String(double* this__, System_String* format);
extern System_String* System_Double_ToString__System_IFormatProvider(double* this__, System_IFormatProvider* provider);
extern System_String* System_Double_ToString__System_String_System_IFormatProvider(double* this__, System_String* format, System_IFormatProvider* provider);
extern /* static */ double System_Double_Parse__System_String_System_IFormatProvider(System_String* s, System_IFormatProvider* provider);
extern /* static */ double System_Double_Parse__System_String(System_String* s);
extern System_String* il2c_mgrt_double_to_string(double value);
extern /* virtual */ int32_t System_Double_GetHashCode(double* this__);
extern bool System_Double_Equals__System_Double(double* this__, double obj);
extern /* virtual */ bool System_Double_Equals__System_Object(double* this__, System_Object* obj);
extern /* static */ bool System_Double_TryParse__System_String_System_Double_REF(System_String* s, double* result);
// MonoGame Homebrew Toolkit (src/System/MgrtNumbers.c)
extern /* static */ bool System_Double_IsNaN__System_Double(double d);
extern /* static */ bool System_Double_IsInfinity__System_Double(double d);
extern /* static */ bool System_Double_IsPositiveInfinity__System_Double(double d);
extern /* static */ bool System_Double_IsNegativeInfinity__System_Double(double d);
extern /* static */ bool System_Double_IsFinite__System_Double(double d);

#ifdef __cplusplus
}
#endif

#endif
