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
// System.EventArgs

// EventArgs.Empty (MonoGame Homebrew Toolkit addition): a static object with the header of a const
// string, so the GC never collects or marks it.
static const struct
{
    void* pNext;
    IL2C_RUNTIME_TYPE type;
    interlock_t characteristic;
    System_EventArgs_VTABLE_DECL__* vptr0__;
} System_EventArgs_Empty_OBJECT__ = {
    NULL, il2c_typeof(System_EventArgs), (interlock_t)0xc0000000UL, &System_EventArgs_VTABLE__ };
static System_EventArgs* System_EventArgs_Empty__ = (System_EventArgs*)&System_EventArgs_Empty_OBJECT__.vptr0__;
System_EventArgs** System_EventArgs_Empty_REF__ = &System_EventArgs_Empty__;

/////////////////////////////////////////////////
// VTable and runtime type info declarations

IL2C_RUNTIME_TYPE_BEGIN(
    System_EventArgs,
    "System.EventArgs",
    IL2C_TYPE_REFERENCE,
    sizeof(System_EventArgs),
    System_Object,
    0, 0)
IL2C_RUNTIME_TYPE_END();
