////////////////////////////////////////////////////////////////////////////
//
// MonoGame Homebrew Toolkit addition to the IL2C runtime (fix 50): System.OverflowException,
// thrown by checked arithmetic (add.ovf, conv.ovf.*) and by the runtime.
//
////////////////////////////////////////////////////////////////////////////

#ifndef System_OverflowException_H__
#define System_OverflowException_H__

#pragma once

#include <il2c.h>

#ifdef __cplusplus
extern "C" {
#endif

typedef System_Exception System_OverflowException;

typedef System_Exception_VTABLE_DECL__ System_OverflowException_VTABLE_DECL__;

#define System_OverflowException_VTABLE__ System_Exception_VTABLE__

IL2C_DECLARE_RUNTIME_TYPE(System_OverflowException);

static inline void System_OverflowException__ctor(System_OverflowException* this__)
{
    System_Exception__ctor((System_Exception*)this__);
}

static inline void System_OverflowException__ctor__System_String(System_OverflowException* this__, System_String* message)
{
    System_Exception__ctor__System_String((System_Exception*)this__, message);
}

extern il2c_noreturn__ void il2c_throw_overflowexception__(void);

#ifdef __cplusplus
}
#endif

#endif
