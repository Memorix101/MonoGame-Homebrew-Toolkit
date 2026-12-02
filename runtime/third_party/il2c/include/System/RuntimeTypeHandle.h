////////////////////////////////////////////////////////////////////////////
//
// MonoGame Homebrew Toolkit addition to the IL2C runtime (fix 41): System.RuntimeTypeHandle, what
// "ldtoken <type>" pushes (typeof). It holds the runtime type; Type.GetTypeFromHandle makes the
// System.Type of it, as Object.GetType does.
//
////////////////////////////////////////////////////////////////////////////

#ifndef System_RuntimeTypeHandle_H__
#define System_RuntimeTypeHandle_H__

#pragma once

#include <il2c.h>

#ifdef __cplusplus
extern "C" {
#endif

typedef struct System_RuntimeTypeHandle System_RuntimeTypeHandle;

struct System_RuntimeTypeHandle
{
    IL2C_RUNTIME_TYPE type__;
};

IL2C_DECLARE_RUNTIME_TYPE(System_RuntimeTypeHandle);

extern /* static */ System_Type* System_Type_GetTypeFromHandle__System_RuntimeTypeHandle(System_RuntimeTypeHandle handle);

#ifdef __cplusplus
}
#endif

#endif
